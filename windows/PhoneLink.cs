using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;

namespace MirrorDesk;

// Report mode only. No boot reports, global input hook, remote commands or background control.
internal sealed class PhoneLink
{
    private static Guid Uuid(int shortId) => new($"{shortId:x8}-0000-1000-8000-00805f9b34fb");
    private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    private GattServiceProvider? provider;
    private GattLocalCharacteristic? mouse, keyboard;
    private readonly List<GattLocalCharacteristic> writes = new();
    private readonly List<Peer> peers = new();
    public IReadOnlyList<Peer> Peers => peers;
    public sealed record Peer(string Id, BluetoothLEDevice Device, GattSubscribedClient Mouse,
        GattSubscribedClient Keyboard)
    {
        public string Name => $"{Device.Name}  ·  {Device.BluetoothAddress & 0xffff:X4}";
        public override string ToString() => Name;
    }

    public event Action? Changed;
    public event Action<string>? Stopped;
    public string Status { get; private set; } = "蓝牙服务未开启";
    public int Subscribed { get; private set; }
    public int Bonded { get; private set; }
    public int Peak { get; private set; }
    public int PeakReady { get; private set; }
    public bool Checking { get; private set; }
    public bool Open => provider != null;
    public bool Active => selected != null;
    private Peer? selected;
    private int revision;
    private readonly Queue<(bool Keyboard, byte[] Data)> pending = new();
    private bool sending;
    private bool releasing;
    private Task drain = Task.CompletedTask;

    public static async Task<string> Probe()
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync();
        if (adapter == null) throw new InvalidOperationException("未找到默认蓝牙适配器。");
        if (!adapter.IsLowEnergySupported || !adapter.IsPeripheralRoleSupported)
            throw new InvalidOperationException("此适配器或驱动不支持 BLE 外设模式。");
        var radio = await adapter.GetRadioAsync();
        if (radio != null && radio.State != RadioState.On)
            throw new InvalidOperationException("请在 Windows 中打开蓝牙。");
        return "支持 BLE 外设模式 · 仍需验证 iPhone 识别";
    }

    public async Task OpenAsync()
    {
        if (Open) return;
        await Probe();
        var service = await GattServiceProvider.CreateAsync(Uuid(0x1812));
        if (service.Error != BluetoothError.Success)
            throw new InvalidOperationException("系统未允许创建 HID 服务 · " + service.Error);
        provider = service.ServiceProvider;
        try
        {
            await Add(0x2A4A, [0x11, 0x01, 0, 2]); // HID information, normally connectable
            await Add(0x2A4B, InputReports.Map);
            await Add(0x2A4C, null, write:true);
            mouse = await Add(0x2A4D, new byte[4], 1);
            keyboard = await Add(0x2A4D, new byte[8], 2);
            await Add(0x2A4D, [0], 2, write:true);
            provider.AdvertisementStatusChanged += Advertising;
            Status = "正在启动蓝牙广播…";
            provider.StartAdvertising(new GattServiceProviderAdvertisingParameters {
                IsConnectable = true, IsDiscoverable = true
            });
            Changed?.Invoke();
        }
        catch { await CloseAsync(); throw; }
    }
    private async Task<GattLocalCharacteristic> Add(int uuid, byte[]? data, byte report = 0, bool write = false)
    {
        var flags = data == null ? GattCharacteristicProperties.None : GattCharacteristicProperties.Read;
        if (write) flags |= GattCharacteristicProperties.WriteWithoutResponse;
        if (report != 0) flags |= write ? GattCharacteristicProperties.Write : GattCharacteristicProperties.Notify;
        var parameters = new GattLocalCharacteristicParameters {
            CharacteristicProperties = flags,
            ReadProtectionLevel = GattProtectionLevel.EncryptionRequired,
            WriteProtectionLevel = GattProtectionLevel.EncryptionRequired
        };
        if (data != null && !write) parameters.StaticValue = data.AsBuffer();
        var result = await provider!.Service.CreateCharacteristicAsync(Uuid(uuid), parameters);
        if (result.Error != BluetoothError.Success)
            throw new InvalidOperationException($"创建 HID 特征 {uuid:X4} 失败 · {result.Error}");
        var ch = result.Characteristic;
        if (report != 0)
        {
            var descriptor = await ch.CreateDescriptorAsync(Uuid(0x2908), new GattLocalDescriptorParameters {
                ReadProtectionLevel = GattProtectionLevel.EncryptionRequired,
                StaticValue = new byte[]{report, (byte)(write ? 2 : 1)}.AsBuffer()
            });
            if (descriptor.Error != BluetoothError.Success)
                throw new InvalidOperationException("创建报告描述符失败 · " + descriptor.Error);
            if (!write) ch.SubscribedClientsChanged += ClientsChanged;
        }
        if (write)
        {
            writes.Add(ch);
            ch.WriteRequested += Receive;
            if (report != 0) ch.ReadRequested += ReadLeds;
        }
        return ch;
    }
    private static async void ReadLeds(GattLocalCharacteristic sender, GattReadRequestedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try { (await args.GetRequestAsync())?.RespondWithValue(new byte[1].AsBuffer()); }
        catch (Exception) { /* peer left before response */ }
        finally { deferral.Complete(); }
    }
    private async void Receive(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            var request = await args.GetRequestAsync();
            if (request == null) return;
            if (sender.Uuid == Uuid(0x2A4C) && request.Value.Length == 1 && request.Value.ToArray()[0] == 0)
                _ = ui.InvokeAsync(() => Stop("手机请求暂停，已停止控制"));
            if (request.Option == GattWriteOption.WriteWithResponse) request.Respond();
        }
        catch (Exception) { /* peer left before response */ }
        finally { deferral.Complete(); }
    }
    private void Advertising(GattServiceProvider sender, GattServiceProviderAdvertisementStatusChangedEventArgs args)
    {
        _ = ui.InvokeAsync(() => {
            if (provider != sender) return;
            Status = args.Status == GattServiceProviderAdvertisementStatus.Started
                ? "蓝牙广播中 · " + Environment.MachineName : $"广播状态 · {args.Status} / {args.Error}";
            if (args.Status != GattServiceProviderAdvertisementStatus.Started) Stop(Status);
            Changed?.Invoke();
        });
    }
    private void ClientsChanged(GattLocalCharacteristic sender, object args)
    {
        _ = ui.InvokeAsync(async () => {
            if (sender != mouse && sender != keyboard) return;
            await RefreshSafely();
        });
    }
    private static string Id(GattSubscribedClient c) => c.Session.DeviceId.Id;
    private static bool Connected(Peer p) => p.Device.DeviceInformation.Pairing.IsPaired &&
        p.Device.ConnectionStatus == BluetoothConnectionStatus.Connected &&
        p.Mouse.Session.SessionStatus == GattSessionStatus.Active &&
        p.Keyboard.Session.SessionStatus == GattSessionStatus.Active;
    private void Disconnected(BluetoothLEDevice sender, object args)
    {
        _ = ui.InvokeAsync(() => {
            if (selected?.Device == sender) Stop("连接状态变化，已停止");
            if (Open) _ = RefreshSafely();
        });
    }
    private async Task RefreshSafely()
    {
        try { await RefreshAsync(); }
        catch (Exception ex) { Stop("订阅发生变化"); Status = ex.Message; Changed?.Invoke(); }
    }

    public async Task RefreshAsync()
    {
        if (!Open || mouse == null || keyboard == null) return;
        var version = ++revision;
        Checking = true;
        try
        {
            Stop("正在核对设备，请重新选择");
            await drain;
            if (version != revision) return;
            ClearPeers();
            var left = mouse.SubscribedClients.ToArray();
            var right = keyboard.SubscribedClients.ToArray();
            var ids = left.Concat(right).Select(Id).Distinct().ToArray();
            Subscribed = ids.Length;
            Peak = Math.Max(Peak,Subscribed);
            Changed?.Invoke();
            foreach (var id in ids)
            {
                var device = await BluetoothLEDevice.FromIdAsync(id);
                if (device == null) continue;
                if (version != revision) { device.Dispose(); return; }
                var m = left.FirstOrDefault(c => Id(c)==id);
                var k = right.FirstOrDefault(c => Id(c)==id);
                if (device.DeviceInformation.Pairing.IsPaired) Bonded++;
                if (m != null && k != null)
                {
                    var peer = new Peer(id,device,m,k);
                    if (Connected(peer))
                    {
                        device.ConnectionStatusChanged += Disconnected;
                        peers.Add(peer);
                        continue;
                    }
                }
                device.Dispose();
            }
            PeakReady = Math.Max(PeakReady,peers.Count);
        }
        catch
        {
            if (version == revision) ClearPeers();
            throw;
        }
        finally
        {
            if (version == revision)
            {
                Checking = false;
                Changed?.Invoke();
            }
        }
    }
    private void ClearPeers()
    {
        foreach (var p in peers)
        {
            p.Device.ConnectionStatusChanged -= Disconnected;
            p.Device.Dispose();
        }
        Subscribed = Bonded = 0;
        peers.Clear();
    }
    public bool Begin(Peer peer)
    {
        if (!Open || Checking || Active || sending || releasing || !peers.Contains(peer) || !Connected(peer)) return false;
        selected = peer;
        return true;
    }

    // Serialized, bounded, per-peer writes. Stop discards queued events, including movement.
    public void Send(bool keys, byte[] data)
    {
        if (!Active) return;
        if (pending.Count >= 12) { Stop("链路拥堵，已停止。"); return; }
        pending.Enqueue((keys,data));
        if (!sending) drain = DrainAsync(selected!);
    }
    private async Task Notify(Peer p, bool keys, byte[] report)
    {
        var ch = (keys ? keyboard : mouse)!;
        var client = keys ? p.Keyboard : p.Mouse;
        if (!Connected(p) || Id(client) != p.Id) throw new InvalidOperationException("连接已失效");
        var result = await ch.NotifyValueAsync(report.AsBuffer(),client).AsTask().WaitAsync(TimeSpan.FromSeconds(1));
        if (result.Status != GattCommunicationStatus.Success) throw new InvalidOperationException(result.Status.ToString());
    }
    private async Task DrainAsync(Peer target)
    {
        sending = true;
        try
        {
            while (target == selected && pending.TryDequeue(out var item))
                await Notify(target,item.Keyboard,item.Data);
        }
        catch (Exception ex) { Stop("发送失败，已停止 · " + ex.Message); }
        finally
        {
            if (releasing)
            {
                try { await Notify(target,false,new byte[4]); } catch { }
                try { await Notify(target,true,new byte[8]); } catch { }
                releasing = false;
            }
            sending = false;
        }
    }
    public void Stop(string reason)
    {
        var target = selected;
        if (target == null) return;
        selected = null;
        pending.Clear();
        releasing = true;
        if (!sending) drain = DrainAsync(target);
        Stopped?.Invoke(reason);
    }
    public async Task CloseAsync()
    {
        ++revision;
        Checking = false;
        Stop("蓝牙服务已关闭");
        var service = provider;
        provider = null;
        if (service != null)
        {
            service.AdvertisementStatusChanged -= Advertising;
            try { service.StopAdvertising(); } catch { }
        }
        if (mouse != null) mouse.SubscribedClientsChanged -= ClientsChanged;
        if (keyboard != null) keyboard.SubscribedClientsChanged -= ClientsChanged;
        await drain;
        ClearPeers();
        foreach (var ch in writes)
        {
            ch.WriteRequested -= Receive;
            if (ch.Uuid == Uuid(0x2A4D)) ch.ReadRequested -= ReadLeds;
        }
        writes.Clear();
        mouse = keyboard = null;
        Status = "蓝牙服务未开启";
        Changed?.Invoke();
    }
}
