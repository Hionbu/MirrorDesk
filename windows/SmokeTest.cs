using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace MirrorDesk;

// Exercised against the published single file on an isolated Windows runner.
// No access to the radio or a physical device.
internal static class SmokeTest
{
    public static readonly bool Enabled = Environment.GetCommandLineArgs() is [_, "--smoke-test"];
    private static readonly string LogPath = Path.Combine(Path.GetTempPath(), $"MirrorDesk-{Environment.ProcessId}.log");
    public static void Log(string text)
    {
        if (Enabled) File.AppendAllText(LogPath, text + Environment.NewLine);
    }

    public static async Task Check(DeskWindow window, CoreWebView2 web)
    {
        async Task CheckUi(string expression, string name)
        {
            var result = await web.ExecuteScriptAsync("Boolean((" + expression + "))");
            if (result != "true") throw new Exception("Failed: " + name + " (" + result + ")");
            Log(name);
        }
        Log("WebView2 " + web.Environment.BrowserVersionString);
        await CheckUi("document.querySelectorAll('.card').length===4 && document.querySelectorAll('.phone').length===3 && getComputedStyle(document.querySelector('#cards')).display==='grid'", "Four sessions and embedded CSS");
        await CheckUi("document.querySelector('[data-action=pin]').click(),document.body.classList.contains('focus')", "Focus view");
        for (int i=0; i<30 && !window.Topmost; ++i) await Task.Delay(100);
        if (!window.Topmost) throw new Exception("Native pin was not applied");
        await web.ExecuteScriptAsync("document.querySelector('#grid').click();document.querySelector('[data-action=connect]').click()");
        for (int i=0;i<50;i++)
        {
            if (!window.Topmost && await web.ExecuteScriptAsync("document.querySelectorAll('.card.online').length") == "4")
            {
                Log("Native pin, unpin and reconnect");
                return;
            }
            await Task.Delay(100);
        }
        throw new Exception("Unpin or reconnect timeout");
    }
}
