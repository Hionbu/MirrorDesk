using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MirrorDesk;

internal static class Program
{
    [STAThread]
    public static int Main()
    {
        SmokeTest.Log("Starting desktop host");
        return new Application().Run(new PhoneWindow());
    }
}

internal sealed class DeskWindow : Window
{
    // This address is handled entirely in-process, without a listening port.
    private const string Origin = "https://mirrordesk.invalid/";
    private const string Entry = Origin + "index.html";
    private readonly WebView2 view = new();
    private bool closed;
    private bool ready;

    public DeskWindow()
    {
        Title = "MirrorDesk  ·  iPhone 镜像工作台（模拟模式）";
        Width = Math.Min(1440, SystemParameters.WorkArea.Width);
        Height = Math.Min(960, SystemParameters.WorkArea.Height);
        MinWidth = 720;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(13, 16, 22));
        Content = view;
        Loaded += Initialize;
        Deactivated += (_, _) => {
            if (ready && !closed) view.CoreWebView2?.PostWebMessageAsString("deactivated");
        };
        Closed += (_, _) => { closed = true; view.Dispose(); };
    }

    private async void Initialize(object sender, RoutedEventArgs args)
    {
        Loaded -= Initialize;
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "MirrorDesk", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: folder);
            if (closed) return;
            await view.EnsureCoreWebView2Async(env);
            if (closed) return;
            var web = view.CoreWebView2;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.IsWebMessageEnabled = true;
            web.Settings.AreHostObjectsAllowed = false;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            web.DownloadStarting += (_, e) => e.Cancel = true;
            web.NavigationStarting += (_, e) => {
                if (e.Uri != Entry) { e.Cancel = true; return; }
                ready = false;
                Topmost = false;
            };
            web.NavigationCompleted += async (_, e) => {
                ready = e.IsSuccess;
                if (!ready && !closed) Fail("本地界面未能加载，请检查应用版本。");
                if (SmokeTest.Enabled && ready && !closed)
                {
                    try
                    {
                        await SmokeTest.Check(this, web);
                        SmokeTest.Log("PASS");
                        Application.Current.Shutdown(0);
                    }
                    catch (Exception error) { Fail(error.ToString()); }
                }
            };
            web.WebMessageReceived += (_, e) => {
                if (e.Source != Entry || !ready || closed) return;
                switch (e.WebMessageAsJson)
                {
                    case "\"pin\"": Topmost = true; break;
                    case "\"unpin\"": Topmost = false; break;
                }
            };
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.All);
            web.WebResourceRequested += (_, e) => {
                string uri = e.Request.Uri;
                string path = uri.StartsWith(Origin, StringComparison.Ordinal)
                    ? uri[Origin.Length..] : "";
                string? type = path switch {
                    "index.html" => "text/html",
                    "src/style.css" => "text/css",
                    "src/sessions.js" or "src/mock.js" or "src/art.js" or "src/ui.js" => "text/javascript",
                    _ => null
                };
                Stream? data = type == null || e.Request.Method != "GET" ? null :
                    typeof(DeskWindow).Assembly.GetManifestResourceStream("ui/" + path);
                e.Response = data is null
                    ? env.CreateWebResourceResponse(null, 404, "Not Found", "")
                    : env.CreateWebResourceResponse(data, 200, "OK",
                        $"Content-Type: {type}; charset=utf-8\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
            };
            web.ProcessFailed += (_, e) => {
                if (!closed && (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                    e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited))
                    Fail("界面进程已停止。请重新打开 MirrorDesk。");
            };
            web.Navigate(Entry);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Fail("本机没有可用的 Microsoft Edge WebView2 运行时。请参阅 README 中的离线准备说明。");
        }
        catch (Exception error)
        {
            Fail("启动失败，请检查 WebView2 运行时及本地用户目录。\n" + error.Message);
        }
    }

    private void Fail(string message)
    {
        if (closed) return;
        ready = false;
        Topmost = false;
        if (SmokeTest.Enabled)
        {
            SmokeTest.Log(message);
            Application.Current.Shutdown(1);
            return;
        }
        MessageBox.Show(this, message, "MirrorDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
        Close();
    }
}
