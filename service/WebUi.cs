using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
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

    // WebView2 lets the environment change what a program asks of it: another browser program, another profile
    // folder, more browser switches (remote debugging among them), another release channel. Two more variables are
    // for a script debugger. The settings window runs as the administrator and takes none of this from whoever set
    // the variables: a release build removes them from its own process before it asks WebView2 for anything.
    // A Debug build keeps them, as it keeps GUARDIANGATE_DEVTOOLS.
    internal static readonly string[] OverrideVariables =
    {
        "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER", "WEBVIEW2_USER_DATA_FOLDER",
        "WEBVIEW2_RELEASE_CHANNELS", "WEBVIEW2_CHANNEL_SEARCH_KIND",
        "WEBVIEW2_WAIT_FOR_SCRIPT_DEBUGGER", "WEBVIEW2_PIPE_FOR_SCRIPT_DEBUGGER",
    };

    internal static void DropOverrides()
    {
        foreach (var name in OverrideVariables) Environment.SetEnvironmentVariable(name, null);
    }

    // True when Windows has the WebView2 runtime (Windows 11 always; Windows 10 with a current Edge).
    // Without it, or without the page files in this build, the older windows are used.
    public static bool Available
    {
        get
        {
            if (Assembly.GetExecutingAssembly().GetManifestResourceInfo("webui/index.html") == null) return false;
#if !DEBUG
            DropOverrides(); // the runtime that is looked for is Windows' own, not one the environment names
#endif
            try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
            catch (Exception) { return false; }
        }
    }

    // For the picture of the relay's start page: tools/render-status-page.mjs writes the page to a file, this
    // variable names the file, and a picture run (only then) shows it under this path. The page gets no link to PcBridge.
    internal const string RelayPageVariable = "GG_SHOT_RELAY_PAGE", RelayPagePath = "_shots/relay.html";
    // The relay serves the app, and with it the two fonts, under /app/. In a picture run that page gets the fonts
    // from the program's own copy, so its picture shows them.
    internal const string RelayFontsPath = "app/fonts/";

    internal static Stream? File(string path)
    {
        path = path.TrimStart('/');
        if (path.Length == 0) path = "index.html";
        if (path.Contains("..") || path.Contains('\\')) return null;
        if (path == RelayPagePath)
            return Preview.Shooting && Environment.GetEnvironmentVariable(RelayPageVariable) is { Length: > 0 } file && System.IO.File.Exists(file)
                ? System.IO.File.OpenRead(file) : null;
        if (Preview.Shooting && path.StartsWith(RelayFontsPath, StringComparison.Ordinal)) path = path["app/".Length..];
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
    // the page's own background (design/gg.css, --bg) behind the page and around it, so nothing flashes while it loads
    private readonly WebView2 _view = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = DesignTokens.Bg };
    private readonly PcBridge _bridge;
    private readonly string _page;

    // WebView2 could not start in this window.
    public event Action? StartFailed;

    // "GuardianGate settings · 0.6.0", like the older window's title bar.
    internal static string TitleWithVersion(string title) => $"{title} \u00b7 {SetupActions.Version}";

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

    // For picture and measuring runs: the window is made off the desktop, has no taskbar button, never takes the
    // keyboard and is never on top. Its size is not held to the screen's, so a phone-size page fits on a small screen.
    private readonly bool _quiet;
    public bool Quiet
    {
        get => _quiet;
        init
        {
            _quiet = value;
            if (!value) return;
            ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Location = Preview.OffScreen;
            MaximumSize = new Size(10000, 10000);
            ClientSize = ClientSize; // the frame of a quiet window is thinner: keep the page's size
        }
    }

    // A script the page runs before its own (the measuring run counts the page's timers with it).
    public string? FirstScript { get; init; }

    protected override bool ShowWithoutActivation => _quiet;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (_quiet) cp.ExStyle = Preview.QuietStyle(cp.ExStyle);
            return cp;
        }
    }

    // page: "#phone" opens the app with that hash; "/path" opens another page of this program.
    public WebWindow(string title, string page = "")
    {
        _page = page;
        Text = TitleWithVersion(title); Icon = Logo.Icon; BackColor = DesignTokens.Bg;
        StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(1080, 760); MinimumSize = new Size(720, 520);
        _bridge = new PcBridge(this);
        Controls.Add(_view);
        // WebView2 is a child window here and hears nothing when the window around it is minimised or restored: its
        // page would count as seen and go on asking this program for the state (app/src/pcBridge.js stops while
        // the page is hidden). So the window says it.
        Resize += (_, _) => SeeView(WindowState != FormWindowState.Minimized);
        HandleCreated += (_, _) =>
        {
            // a dark title bar (Windows 10 2004+) in the page's black (Windows 11)
            try { var on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); var black = ColorTranslator.ToWin32(DesignTokens.Bg); DwmSetWindowAttribute(Handle, 35, ref black, 4); } catch (Exception) { }
        };
        Load += async (_, _) => await Start();
    }

    private async Task Start()
    {
        try
        {
            // A preview keeps its own profile and draws its page also when the window cannot be seen.
            var data = Preview.On ? Preview.WebFolder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GuardianGate", "WebView2");
            // Ensure the folder exists with permissions for the current user.
            if (!Preview.On)
            {
                Directory.CreateDirectory(data);
                try
                {
                    var di = new DirectoryInfo(data);
                    var security = di.GetAccessControl();
                    // Add full control for the current user (this account is running the child window)
                    var user = WindowsIdentity.GetCurrent().Name;
                    security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, 
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, 
                        PropagationFlags.None, AccessControlType.Allow));
                    di.SetAccessControl(security);
                }
                catch { } // best effort: if this fails, WebView2 may still work or fail with its own error
            }
            var options = Preview.On
                ? new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--disable-features=CalculateNativeWinOcclusion --disable-backgrounding-occluded-windows --disable-renderer-backgrounding" }
                : null;
#if !DEBUG
            WebUi.DropOverrides(); // a release build takes no WebView2 switches from the environment
#endif
            var env = await CoreWebView2Environment.CreateAsync(null, data, options);
            await _view.EnsureCoreWebView2Async(env);
            if (Preview.Shooting) await _view.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(Preview.ClockScript(Preview.SampleNow));
            if (FirstScript != null) await _view.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(FirstScript);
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
            if (e.Source.StartsWith(WebUi.Origin + WebUi.RelayPagePath, StringComparison.Ordinal)) return; // a page shown for its picture
            Asked++;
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
        web.Navigate(WebUi.Origin + (_page.StartsWith('/') ? _page[1..] : "index.html" + _page));
    }

    // How many messages the page has sent to this program. The measuring run reads it: a page nobody sees asks nothing.
    internal int Asked { get; private set; }

    // Hides the page's view while the window is minimised and shows it again when the window is back. WebView2
    // passes that on to the page (CoreWebView2Controller.IsVisible follows the control), so the page knows that
    // nobody sees it, asks nothing meanwhile, and asks at once when it is seen again.
    private bool _seen = true;
    internal void SeeView(bool seen)
    {
        if (_seen == seen) return;
        _seen = seen;
        _view.Visible = seen;
        if (seen) ActiveControl = _view; // typing goes to the page again, as before the window was minimised
    }

    // For the preview screenshots (no message loop there): every step runs here on the window's thread,
    // waiting with DoEvents, so nothing touches WebView2 from another thread.
    public readonly TaskCompletionSource Loaded = new();

    internal static void Wait(Func<bool> until, int ms)
    {
        var end = Environment.TickCount64 + ms;
        while (!until() && Environment.TickCount64 < end) { Application.DoEvents(); Thread.Sleep(15); }
    }

    // Runs a script in the page and waits for its value (as JSON); null when the page does not answer in time.
    internal string? Eval(string script, int ms = 5000)
    {
        if (_view.CoreWebView2 == null) return null;
        var run = _view.CoreWebView2.ExecuteScriptAsync(script);
        Wait(() => run.IsCompleted, ms);
        return run.IsCompletedSuccessfully ? run.Result : null;
    }

    // One call of the browser's developer protocol (a picture, the page's size); null when it fails.
    internal string? DevTools(string method, string parameters, int ms = 10000)
    {
        if (_view.CoreWebView2 == null) return null;
        var call = _view.CoreWebView2.CallDevToolsProtocolMethodAsync(method, parameters);
        Wait(() => call.IsCompleted, ms);
        return call.IsCompletedSuccessfully ? call.Result : null;
    }

    // A picture with fewer than 50 different colours is no picture of a page (one flat colour: nothing was drawn).
    internal const int FewColours = 50;

    internal static bool Blank(Bitmap picture)
    {
        var seen = new HashSet<int>();
        var data = picture.LockBits(new Rectangle(0, 0, picture.Width, picture.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var row = new int[picture.Width];
            for (var y = 0; y < picture.Height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                foreach (var colour in row) if (seen.Add(colour) && seen.Count >= FewColours) return false;
            }
        }
        finally { picture.UnlockBits(data); }
        return true;
    }

    private static bool Blank(byte[]? png)
    {
        if (png == null || png.Length == 0) return true;
        try { using var picture = new Bitmap(new MemoryStream(png)); return Blank(picture); }
        catch (ArgumentException) { return true; }
    }

    // How the page's picture is taken. The ways are tried in this order and the first that gives a real picture
    // is kept for the rest of the run:
    //   preview    WebView2's own picture, with the window off the desktop
    //   devtools   the browser's developer protocol (Page.captureScreenshot), with the window off the desktop
    //   on-screen  the window on the desktop behind every other window, then WebView2's own picture
    internal static readonly string[] CaptureSteps = { "preview", "devtools", "on-screen" };
    private static int _captureStep;
    private bool _onScreen;
    public static string? CaptureStep { get; private set; }
    public static bool WasOnScreen { get; private set; }

    private byte[]? Picture(int step)
    {
        if (step == 1)
        {
            var answer = DevTools("Page.captureScreenshot", "{\"format\":\"png\",\"fromSurface\":true}");
            try { return answer == null ? null : Convert.FromBase64String(JsonNode.Parse(answer)?["data"]?.GetValue<string>() ?? ""); }
            catch (Exception ex) when (ex is JsonException or FormatException) { return null; }
        }
        if (step == 2 && !_onScreen)
        {
            const uint noSize = 0x0001, noActivate = 0x0010;
            SetWindowPos(Handle, new IntPtr(1) /* at the bottom */, 0, 0, 0, 0, noSize | noActivate);
            _onScreen = true;
            WasOnScreen = true;
            Wait(() => false, 800);
        }
        var png = new MemoryStream();
        var capture = _view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, png);
        Wait(() => capture.IsCompleted, 10000);
        return capture.IsCompletedSuccessfully ? png.ToArray() : null;
    }

    public bool Shot(string file, string? click = null, string? then = null)
    {
        Wait(() => Loaded.Task.IsCompleted, 20000);
        if (!Loaded.Task.IsCompleted || _view.CoreWebView2 == null) return false;
        if (click != null) Eval($"[...document.querySelectorAll('.ph-tabs button')].find(b => b.textContent.includes({JsonSerializer.Serialize(click)}))?.click()");
        if (then != null)
        {
            Wait(() => false, 800);
            Eval(then);
        }
        Wait(() => false, 1800);
        if (Environment.GetEnvironmentVariable("GG_SHOT_TRACE") == "1")
            Console.WriteLine("probe " + Eval("JSON.stringify({w: innerWidth, h: innerHeight, dpr: devicePixelRatio, nav: document.querySelector('.ph-tabs')?.getBoundingClientRect().width, cls: document.body.className, now: new Date().toString()})", 3000));
        for (; _captureStep < CaptureSteps.Length; _captureStep++)
        {
            var png = Picture(_captureStep);
            if (Blank(png)) { Console.WriteLine($"web pictures: \"{CaptureSteps[_captureStep]}\" gave an empty picture, trying the next way"); continue; }
            File.WriteAllBytes(file, png!);
            CaptureStep = CaptureSteps[_captureStep];
            return true;
        }
        return false;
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
