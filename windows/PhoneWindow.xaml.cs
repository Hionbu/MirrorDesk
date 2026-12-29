using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MirrorDesk;

public partial class PhoneWindow : Window
{
    private readonly PhoneLink link = new();
    private readonly HashSet<Key> pressed = new();
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private Point? last;
    private double dx,dy;
    private byte buttons;
    private bool busy, closing, readyToClose;

    public PhoneWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Steps.Text = $"1. 在电脑开启配对广播。\n2. 打开设置 → 辅助功能 → 触控 → 辅助触控 → 设备 → 蓝牙设备。\n3. 选择 {Environment.MachineName}，在两端核对配对提示。\n4. 返回电脑刷新并确认目标。若手机未识别为键鼠，请勿继续。";
        link.Changed += UpdateDevices;
        link.Stopped += Reset;
        Deactivated += (_,_) => link.Stop("窗口失焦，已停止");
        Closing += Shutdown;
        PreviewKeyDown += KeyInput;
        PreviewKeyUp += KeyInput;
        Pad.MouseMove += MovePointer;
        Pad.MouseDown += ButtonInput;
        Pad.MouseUp += ButtonInput;
        Pad.MouseWheel += (_,e) => {
            if (!CanSend) return;
            Flush(Math.Sign(e.Delta));
            e.Handled = true;
        };
        Pad.MouseLeave += (_,_) => {
            last = null;
            if (link.Active) link.Stop("指针已离开触控板，已停止");
        };
        Pad.LostKeyboardFocus += (_,_) => link.Stop("触控板失去焦点，已停止");
        tick.Tick += (_,_) => Flush();
        UpdateDevices();
        if (SmokeTest.Enabled) ContentRendered += TestWindow;
    }

    private void TestWindow(object? sender, EventArgs e)
    {
        ContentRendered -= TestWindow;
        try
        {
            if (link.Open || link.Active || Start.IsEnabled || !IsVisible || Pad.ActualWidth <= 0)
                throw new Exception("Unsafe or missing initial state");
            if (!InputReports.Pointer(1,-3,255,0).AsSpan().SequenceEqual(new byte[]{1,253,127,0}) ||
                !InputReports.Keyboard([Key.LeftShift,Key.A]).AsSpan().SequenceEqual(new byte[]{2,0,4,0,0,0,0,0}) ||
                InputReports.Usage(Key.Escape) != 0)
                throw new Exception("Invalid input report encoding");
            SmokeTest.Log("Single device window visible, radio off, input disabled, HID report fixtures passed");
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render((Visual)Content);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using (var stream = System.IO.File.Create(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"MirrorDesk-{Environment.ProcessId}.png")))
                encoder.Save(stream);
            var demo = new DeskWindow { Owner = this };
            demo.Show();
        }
        catch (Exception ex) { SmokeTest.Log(ex.ToString()); Application.Current.Shutdown(1); }
    }

    private void UpdateDevices()
    {
        Broadcast.Text = link.Status;
        Counts.Text = $"当前订阅 {link.Subscribed}   ·   其中已配对 {link.Bonded}\n键鼠就绪 {link.Peers.Count}   ·   本次就绪峰值 {link.PeakReady}\n同时订阅峰值 {link.Peak}   ·   仅限单台控制";
        if (!link.Active)
        {
            Targets.ItemsSource = null;
            Targets.ItemsSource = link.Peers;
            Targets.SelectedIndex = -1;
            Consent.IsChecked = false;
        }
        UpdateButtons();
    }
    private void UpdateButtons()
    {
        if (!IsInitialized) return;
        bool idle = !busy && !link.Active && !closing;
        Probe.IsEnabled = idle && !link.Open;
        Service.IsEnabled = idle;
        Service.Content = link.Open ? "关闭蓝牙服务" : "开启配对广播";
        Demo.IsEnabled = idle && !link.Open;
        Refresh.IsEnabled = idle && link.Open;
        Targets.IsEnabled = idle && !link.Checking && link.Peers.Count != 0;
        Consent.IsEnabled = idle && !link.Checking && Targets.SelectedItem != null;
        Speed.IsEnabled = Pin.IsEnabled = idle;
        Start.IsEnabled = Consent.IsEnabled && Consent.IsChecked == true;
        End.IsEnabled = link.Active;
    }
    private void TargetChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        Consent.IsChecked = false;
        UpdateButtons();
    }
    private void ConsentChanged(object sender, RoutedEventArgs e) => UpdateButtons();
    private async Task Run(Func<Task> action)
    {
        if (busy || closing || link.Active) return;
        busy = true;
        UpdateButtons();
        try { await action(); }
        catch (Exception ex)
        {
            Message.Text = $"操作未完成 · {ex.Message} (0x{ex.HResult:X8})";
            if (!link.Open) Radio.Text = "请检查 Windows 蓝牙、驱动和外设模式支持";
        }
        finally
        {
            busy = false;
            UpdateButtons();
            if (closing) await FinishClosing();
        }
    }
    private async void Detect(object sender, RoutedEventArgs e) => await Run(async () => {
        Radio.Text = await PhoneLink.Probe();
        Message.Text = "要尝试与 iPhone 配对，请开启广播并在手机上核对电脑名称。";
    });
    private async void ToggleService(object sender, RoutedEventArgs e) => await Run(async () => {
        if (link.Open)
        {
            await link.CloseAsync();
            Message.Text = "服务已关闭。不会删除系统配对记录。";
            return;
        }
        Radio.Text = await PhoneLink.Probe();
        await link.OpenAsync();
        Message.Text = "电脑将对附近设备可见。仅接受自己手机的配对请求，结束后关闭服务。";
    });
    private async void Reload(object sender, RoutedEventArgs e) => await Run(async () => {
        await link.RefreshAsync();
        Message.Text = link.Peers.Count == 0 ? "当前没有已配对且同时订阅鼠标和键盘的设备。" : "请核对名称和设备地址末四位，再确认目标。";
    });
    private void TogglePin(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        Pin.Content = Topmost ? "取消置顶" : "窗口置顶";
    }
    private void ShowDemo(object sender, RoutedEventArgs e)
    {
        if (!link.Open && !busy && !link.Active) new DeskWindow { Owner = this }.ShowDialog();
    }

    private void StartInput(object sender, RoutedEventArgs e)
    {
        if (!IsActive || busy || Consent.IsChecked != true || Targets.SelectedItem is not PhoneLink.Peer peer) return;
        try
        {
            if (!link.Begin(peer)) { Message.Text = "连接状态变化，请刷新后重新确认。"; return; }
            if (!Pad.Focus()) { link.Stop("无法获得触控板焦点"); return; }
            State.Text = "手动输入中  ·  " + peer.Name;
            Message.Text = "请看手机确认响应。Esc 或移出触控板即停止。";
            PadTitle.Text = "正在向选中设备发送键鼠输入";
            PadHint.Text = "手机端指针由 iOS 控制。按 Esc 立即停止。";
            Guide.Visibility = Visibility.Collapsed;
            Pad.BorderBrush = Brushes.MediumSpringGreen;
            UpdateButtons();
            tick.Start();
        }
        catch (Exception ex) { link.Stop("无法启动"); Message.Text = ex.Message; }
    }
    private void Reset(string reason)
    {
        tick.Stop();
        last = null;
        buttons = 0;
        pressed.Clear();
        dx = dy = 0;
        State.Text = "未控制任何设备";
        Message.Text = reason;
        PadTitle.Text = "手动触控板";
        PadHint.Text = "操作时请看手机屏幕。此区域传递相对位移，不显示手机画面。";
        Guide.Visibility = Visibility.Visible;
        Pad.ClearValue(System.Windows.Controls.Border.BorderBrushProperty);
        Consent.IsChecked = false;
        UpdateButtons();
    }
    private void StopInput(object sender, RoutedEventArgs e) => link.Stop("已手动停止");
    private bool CanSend => link.Active && IsActive && Pad.IsKeyboardFocused && !closing;
    private void KeyInput(object sender, KeyEventArgs e)
    {
        if (!CanSend) return;
        if (e.Key == Key.Escape || e.Key == Key.System || e.Key is Key.LWin or Key.RWin)
        {
            link.Stop("已停止控制");
            e.Handled = e.Key == Key.Escape;
            return;
        }
        e.Handled = true;
        if (e.IsRepeat || InputReports.Usage(e.Key)==0) return;
        if (e.IsDown ? pressed.Add(e.Key) : pressed.Remove(e.Key))
            link.Send(true,InputReports.Keyboard(pressed));
    }
    private void MovePointer(object sender, MouseEventArgs e)
    {
        if (!CanSend) return;
        var pos = e.GetPosition(Pad);
        if (last is Point origin)
        {
            dx += (pos.X-origin.X)*Speed.Value;
            dy += (pos.Y-origin.Y)*Speed.Value;
        }
        last = pos;
    }
    private void ButtonInput(object sender, MouseButtonEventArgs e)
    {
        if (!CanSend) return;
        int flag = e.ChangedButton switch { MouseButton.Left=>1, MouseButton.Right=>2, MouseButton.Middle=>4, _=>0 };
        if (flag == 0) return;
        Flush();
        buttons = (byte)(e.ButtonState == MouseButtonState.Pressed ? buttons | flag : buttons & ~flag);
        Flush(0,true);
        e.Handled = true;
    }
    private void Flush(int wheel=0, bool force=false)
    {
        if (!CanSend) return;
        int x=(int)dx, y=(int)dy;
        if (!force && x==0 && y==0 && wheel==0) return;
        dx-=x; dy-=y;
        link.Send(false,InputReports.Pointer(buttons,x,y,wheel));
    }
    private async void Shutdown(object? sender, CancelEventArgs e)
    {
        if (readyToClose || SmokeTest.Enabled) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        link.Stop("退出中");
        if (!busy) await FinishClosing();
    }
    private async Task FinishClosing()
    {
        await Task.Yield();
        await link.CloseAsync();
        readyToClose = true;
        Close();
    }
}
