using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace GuardianGate.Service;

// The new windows: the same app as on the phone (React, the dot-matrix look), shown in WebView2 and connected
// to this program instead of the relay. The page only shows things; every change goes through PcBridge here,
// which runs as the administrator and checks it. The page files are inside the program (embedded), served from
// https://gg.app/ which never leaves the PC.
public static class WebUi
{
    public const string Origin = "https://gg.app/";

    // The only pages a link from the settings window may open: this project on GitHub and the website.
    internal static bool MayOpen(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort || u.UserInfo.Length > 0)
            return false;
        var host = u.IdnHost.ToLowerInvariant();
        if (host == "guardiangate.gaberstein.dev") return true;
        var path = u.AbsolutePath.ToLowerInvariant();
        return host == "github.com" && (path == "/dgaberstein/guardiangate" || path.StartsWith("/dgaberstein/guardiangate/", StringComparison.Ordinal));
    }

    // explorer.exe hands the link to the signed-in user's shell, so the browser does not run as the administrator.
    internal static System.Diagnostics.ProcessStartInfo? OutsideStart(string url)
    {
        if (!MayOpen(url)) return null;
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
        psi.ArgumentList.Add(new Uri(url).AbsoluteUri);
        return psi;
    }

    internal static void OpenOutside(string url)
    {
        if (OutsideStart(url) is not { } psi) return;
        try { System.Diagnostics.Process.Start(psi)?.Dispose(); } catch (Exception) { }
    }

    // True when Windows has the WebView2 runtime (Windows 11 always; Windows 10 with a current Edge).
    // Without it, or without the page files in this build, the older windows are used.
    public static bool Available
    {
        get
        {
            if (Assembly.GetExecutingAssembly().GetManifestResourceInfo("webui/index.html") == null) return false;
            try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
            catch (Exception) { return false; }
        }
    }

    internal static Stream? File(string path)
    {
        path = path.TrimStart('/');
        if (path.Length == 0) path = "index.html";
        if (path.Contains("..") || path.Contains('\\')) return null;
        var asm = Assembly.GetExecutingAssembly();
        // Files in subfolders (fonts/) are embedded with the Windows folder separator.
        return asm.GetManifestResourceStream("webui/" + path) ?? asm.GetManifestResourceStream("webui/" + path.Replace('/', '\\'));
    }

    internal static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".css" => "text/css; charset=utf-8",
        ".svg" => "image/svg+xml", ".png" => "image/png", ".woff2" => "font/woff2", ".json" => "application/json", ".webmanifest" => "application/manifest+json",
        _ => "application/octet-stream",
    };
}

// A window with the web page in it: a black Windows title bar, no white flash while it loads.
internal sealed class WebWindow : Form
{
    private readonly WebView2 _view = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(6, 6, 7) };
    private readonly PcBridge _bridge;
    private readonly string _page;

    // WebView2 could not start in this window.
    public event Action? StartFailed;

    // "GuardianGate settings · 0.6.0", like the older window's title bar.
    internal static string TitleWithVersion(string title) => $"{title} \u00b7 {SetupActions.Version}";

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public WebWindow(string title, string page = "")
    {
        _page = page;
        Text = TitleWithVersion(title); Icon = Logo.Icon; BackColor = Color.FromArgb(6, 6, 7);
        StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(1080, 760); MinimumSize = new Size(720, 520);
        _bridge = new PcBridge(this);
        Controls.Add(_view);
        HandleCreated += (_, _) =>
        {
            // a dark title bar (Windows 10 2004+) in the page's black (Windows 11)
            try { var on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); var black = 0x00070606; DwmSetWindowAttribute(Handle, 35, ref black, 4); } catch (Exception) { }
        };
        Load += async (_, _) => await Start();
    }

    private async Task Start()
    {
        try
        {
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GuardianGate", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, data);
            await _view.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex)
        {
            // The problem report keeps the details; the older settings window opens instead (WindowSwap in SetupUi.cs).
            CrashLog.Write(ex, "web window");
            if (StartFailed != null) StartFailed(); else Close();
            return;
        }
        var web = _view.CoreWebView2;
        var s = web.Settings;
#if DEBUG
        s.AreDevToolsEnabled = Environment.GetEnvironmentVariable("GUARDIANGATE_DEVTOOLS") == "1";
#else
        s.AreDevToolsEnabled = false; // a release build has no developer tools
#endif
        s.AreDefaultContextMenusEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = s.AreDevToolsEnabled;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;

        // The page files come from inside the program; nothing else may be loaded into this window.
        web.AddWebResourceRequestedFilter(WebUi.Origin + "*", CoreWebView2WebResourceContext.All);
        web.WebResourceRequested += (_, e) =>
        {
            var path = new Uri(e.Request.Uri).AbsolutePath;
            var file = WebUi.File(path);
            e.Response = file == null
                ? web.Environment.CreateWebResourceResponse(null, 404, "Not found", "")
                : web.Environment.CreateWebResourceResponse(file, 200, "OK",
                    $"Content-Type: {WebUi.ContentType(path)}\nCache-Control: no-store\nX-Content-Type-Options: nosniff");
        };
        web.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith(WebUi.Origin, StringComparison.Ordinal)) e.Cancel = true; };
        web.NewWindowRequested += (_, e) =>
        {
            // Links to GuardianGate's own pages (GitHub, the website) open in the normal browser; nothing else opens.
            e.Handled = true;
            WebUi.OpenOutside(e.Uri);
        };
        web.WebMessageReceived += async (_, e) =>
        {
            if (!e.Source.StartsWith(WebUi.Origin, StringComparison.Ordinal)) return; // only our own page
            JsonObject? msg;
            try { msg = JsonNode.Parse(e.WebMessageAsJson) as JsonObject; } catch (JsonException) { return; }
            if (msg?["id"] is not JsonNode id) return;
            var reply = new JsonObject { ["id"] = id.DeepClone() };
            try { reply["result"] = await _bridge.Handle(msg["cmd"]?.GetValue<string>() ?? "", msg["args"] as JsonObject ?? new JsonObject()); }
            catch (Exception ex)
            {
                if (ex is not (InvalidOperationException or IOException or UnauthorizedAccessException or HttpRequestException or System.ComponentModel.Win32Exception))
                    CrashLog.Write(ex, "web window " + msg["cmd"]);
                reply["error"] = ex.Message;
            }
            var json = reply.ToJsonString();
            void Post() { if (!IsDisposed && _view.CoreWebView2 != null) _view.CoreWebView2.PostWebMessageAsJson(json); }
            if (InvokeRequired) BeginInvoke(Post); else Post(); // the answer may come back on another thread
        };
        web.NavigationCompleted += (_, e) => Loaded.TrySetResult();
        web.Navigate(WebUi.Origin + "index.html" + _page);
    }

    // For the preview screenshots (no message loop there): every step runs here on the window's thread,
    // waiting with DoEvents, so nothing touches WebView2 from another thread.
    public readonly TaskCompletionSource Loaded = new();
    public bool Shot(string file, string? click = null, string? then = null)
    {
        static void Wait(Func<bool> until, int ms)
        {
            var end = Environment.TickCount64 + ms;
            while (!until() && Environment.TickCount64 < end) { Application.DoEvents(); Thread.Sleep(15); }
        }
        Wait(() => Loaded.Task.IsCompleted, 20000);
        if (!Loaded.Task.IsCompleted || _view.CoreWebView2 == null) return false;
        if (click != null)
        {
            var js = _view.CoreWebView2.ExecuteScriptAsync($"[...document.querySelectorAll('.nav button')].find(b => b.textContent.includes({JsonSerializer.Serialize(click)}))?.click()");
            Wait(() => js.IsCompleted, 5000);
        }
        if (then != null)
        {
            Wait(() => false, 800);
            var more = _view.CoreWebView2.ExecuteScriptAsync(then);
            Wait(() => more.IsCompleted, 5000);
        }
        Wait(() => false, 1800);
        if (Environment.GetEnvironmentVariable("GG_SHOT_TRACE") == "1")
        {
            var probe = _view.CoreWebView2.ExecuteScriptAsync("JSON.stringify({w: innerWidth, dpr: devicePixelRatio, nav: document.querySelector('.nav')?.getBoundingClientRect().width, cls: document.body.className})");
            Wait(() => probe.IsCompleted, 3000);
            Console.WriteLine("probe " + probe.Result);
        }
        using var fs = File.Create(file);
        var cap = _view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
        Wait(() => cap.IsCompleted, 10000);
        return cap.IsCompletedSuccessfully;
    }
    // Window buttons from the page (if it has its own).
    public void Command(string what)
    {
        switch (what)
        {
            case "min": WindowState = FormWindowState.Minimized; break;
            case "max": WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; break;
            case "close": Close(); break;
        }
    }
}
