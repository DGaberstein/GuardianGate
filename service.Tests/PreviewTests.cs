using System.Drawing;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// Picture runs (--preview-shots): which pictures are taken, that their windows stay off the desktop, and that the
// sample clock gives the same picture on every day.
public class PreviewTests
{
    private static readonly string[] Groups = { "web", "phone", "demo", "relay", "setup", "settings", "dialogs", "child", "notice", "notes", "tray" };

    [Fact]
    public void WithoutOnlyEveryPictureIsTaken()
    {
        Assert.Null(Preview.ParseOnly(null));
        Assert.Null(Preview.ParseOnly("  "));
        Assert.Equal(Preview.Pictures.Select(p => p.Name), Preview.Selected(null));
    }

    [Fact]
    public void OnlyTakesAPictureByItsName()
    {
        var only = Preview.ParseOnly("w1-settings-today, 7-child-time-is-up,8-child-warning");
        Assert.Equal(new[] { "w1-settings-today", "8-child-warning", "7-child-time-is-up" }, Preview.Selected(only));
        Assert.True(Preview.Wanted(only, "w1-settings-today", "web"));
        Assert.False(Preview.Wanted(only, "w2-settings-rules", "web"));
    }

    [Fact]
    public void OnlyTakesAWholeGroup()
    {
        Assert.Equal(new[] { "8-child-warning", "8b-child-last-minute", "8c-child-more-time", "8d-child-less-time" }, Preview.Selected(Preview.ParseOnly("notes")));
        var mixed = Preview.Selected(Preview.ParseOnly("notice,6-child-window"));
        Assert.Contains("6-child-window", mixed);
        Assert.DoesNotContain("6b-child-ask", mixed);
        Assert.Equal(5, mixed.Count(n => n.StartsWith("7")));
        Assert.Equal(9, Preview.Selected(Preview.ParseOnly("WEB")).Count);
    }

    [Fact]
    public void EveryPictureHasItsOwnNameAndAKnownGroup()
    {
        Assert.Equal(Preview.Pictures.Length, Preview.Pictures.Select(p => p.Name).Distinct().Count());
        Assert.All(Preview.Pictures, p => Assert.Contains(p.Group, Groups));
        // a group never has the name of a picture, so --only is never ambiguous
        Assert.DoesNotContain(Preview.Pictures, p => Groups.Contains(p.Name));
    }

    [Fact]
    public void ThePhoneAppAndTheRelayPageHaveTheirPictures()
    {
        Assert.Equal(new[] { "p1-phone-today", "p2-phone-rules", "p3-phone-web", "p4-phone-report", "p5-phone-family", "p6-phone-pairing" }, Preview.Selected(Preview.ParseOnly("phone")));
        Assert.Equal(new[] { "r1-relay-start" }, Preview.Selected(Preview.ParseOnly("relay")));
        Assert.Equal(Groups.OrderBy(g => g), Preview.Pictures.Select(p => p.Group).Distinct().OrderBy(g => g));
    }

    // The first screen a parent sees on a phone, and the page the relay's start page links to. Each is the app's
    // own page, opened in the program by its address (app/src/main.jsx).
    [Fact]
    public void ThePairingScreenOfThePhoneAppAndTheDemoHaveTheirPictures()
    {
        Assert.Equal(new[] { "d1-demo" }, Preview.Selected(Preview.ParseOnly("demo")));
        Assert.Contains("p6-phone-pairing", Preview.Selected(Preview.ParseOnly("phone")));
        var run = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "Preview.cs"));
        Assert.Contains("new WebWindow(\"GuardianGate\", \"#phone-pair\") { Quiet = true, MinimumSize = Size.Empty, ClientSize = new Size(390, 844) }", run);
        Assert.Contains("new WebWindow(\"GuardianGate\", \"#demo\") { Quiet = true,", run);
        var page = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "app", "src", "main.jsx"));
        Assert.Contains("if (location.hash === \"#phone-pair\") return <PairPreview />;", page);
        Assert.Contains("return demo ? <DemoPreview /> : <PcApp />;", page);
    }

    // The menus of the two icons beside the clock are screens too. Their pictures are made by the code that makes
    // the menus for the icons (TrayMenus), so a picture shows the menu a person gets.
    [Fact]
    public void TheMenusOfTheTwoIconsBesideTheClockHaveTheirPictures()
    {
        Assert.Equal(new[] { "t1-tray-parent", "t2-tray-child" }, Preview.Selected(Preview.ParseOnly("tray")));
        static string Source(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));
        var run = Source("Preview.cs");
        Assert.Contains("var (menu, state) = TrayMenus.Parent(() => { });", run);
        Assert.Contains("Menu(\"t2-tray-child\", () => TrayMenus.Child(() => { }, () => { }));", run);
        Assert.Contains("using var bmp = TrayMenus.Picture(menu);", run);
        // the icons make their menus in the same place, and nowhere else
        Assert.Contains("(_icon.ContextMenuStrip, _state) = TrayMenus.Parent(OpenSettings);", Source("ParentTray.cs"));
        Assert.Contains("_tray.ContextMenuStrip = TrayMenus.Child(ShowStatus, () => { ShowStatus(); _statusForm?.OpenAsk(); });", Source("ChildWindow.cs"));
        Assert.DoesNotContain("new ContextMenuStrip", Source("ParentTray.cs"));
        Assert.DoesNotContain("new ContextMenuStrip", Source("ChildWindow.cs"));
    }

    [Fact]
    public void ThePhonePicturesShowASamplePcName()
    {
        // the phone app's Family page names the PC; a picture must never show the real one
        Assert.NotEqual(Environment.MachineName, Preview.PcName, StringComparer.OrdinalIgnoreCase);
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "CommandHandler.cs"));
        Assert.Contains("[\"machine\"] = Preview.On ? Preview.PcName : Environment.MachineName", source);
    }

    [Fact]
    public void TheRelayPageIsShownOnlyWhilePicturesAreTaken()
    {
        // outside a picture run the path is like any other that is not in the program, also when the variable names a file
        var file = Path.GetTempFileName();
        var before = Environment.GetEnvironmentVariable(WebUi.RelayPageVariable);
        try
        {
            Environment.SetEnvironmentVariable(WebUi.RelayPageVariable, file);
            Assert.False(Preview.Shooting);
            Assert.Null(WebUi.File(WebUi.RelayPagePath));
            Assert.Null(WebUi.File("/" + WebUi.RelayPagePath));
        }
        finally
        {
            Environment.SetEnvironmentVariable(WebUi.RelayPageVariable, before);
            File.Delete(file);
        }
        static string Source(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", name));
        // the page shown for its picture cannot call PcBridge
        Assert.Contains("if (e.Source.StartsWith(WebUi.Origin + WebUi.RelayPagePath, StringComparison.Ordinal)) return;", Source("WebUi.cs"));
    }

    [Fact]
    public void TheRelayPagesFontsComeFromTheProgramOnlyWhilePicturesAreTaken()
    {
        // the relay serves the fonts under /app/fonts/; the program has no such folder, and only a picture run reads
        // them from its own fonts folder instead
        Assert.False(Preview.Shooting);
        Assert.Equal("app/fonts/", WebUi.RelayFontsPath);
        Assert.Null(WebUi.File(WebUi.RelayFontsPath + "atkinson-next-latin.woff2"));
        Assert.Null(WebUi.File("/" + WebUi.RelayFontsPath + "atkinson-mono-latin.woff2"));
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "WebUi.cs"));
        Assert.Contains("if (Preview.Shooting && path.StartsWith(RelayFontsPath, StringComparison.Ordinal)) path = path[\"app/\".Length..];", source);
        // the path is refused for ".." or a backslash before it is changed
        var refused = source.IndexOf("if (path.Contains(\"..\") || path.Contains('\\\\')) return null;", StringComparison.Ordinal);
        var changed = source.IndexOf("path.StartsWith(RelayFontsPath", StringComparison.Ordinal);
        Assert.True(refused >= 0 && refused < changed);
    }

    [Fact]
    public void ANameThatIsNoPictureAndNoGroupIsTold()
    {
        Assert.Empty(Preview.UnknownNames(null));
        Assert.Empty(Preview.UnknownNames(Preview.ParseOnly("web,8-child-warning")));
        Assert.Equal(new[] { "w1" }, Preview.UnknownNames(Preview.ParseOnly("web,w1")));
    }

    [Fact]
    public void AQuietWindowNeverTakesTheKeyboardAndIsNeverOnTop()
    {
        const int noActivate = 0x08000000, toolWindow = 0x00000080, topmost = 0x00000008, other = 0x00010000;
        foreach (var style in new[] { 0, topmost, other | topmost, noActivate | toolWindow | topmost })
        {
            var quiet = Preview.QuietStyle(style);
            Assert.Equal(noActivate, quiet & noActivate);
            Assert.Equal(toolWindow, quiet & toolWindow);
            Assert.Equal(0, quiet & topmost);
            Assert.Equal(style & other, quiet & other); // everything else stays
        }
        Assert.True(Preview.OffScreen.X <= -5000 && Preview.OffScreen.Y <= -5000);
    }

    [Fact]
    public void WhilePicturesAreTakenTheClockIsTheSampleWednesday()
    {
        var now = Preview.NowWhen(shooting: true);
        Assert.Equal(new DateTime(2026, 11, 11, 16, 5, 0), now);
        Assert.Equal(DayOfWeek.Wednesday, now.DayOfWeek);
        Assert.Equal(now, Preview.NowWhen(shooting: true)); // it stands still
        // outside a picture run it is the PC's clock
        Assert.InRange(Preview.NowWhen(shooting: false), DateTime.Now.AddSeconds(-5), DateTime.Now.AddSeconds(5));

        // on that afternoon Kai may use the PC and has 25 minutes left: what the Today pictures show
        var kai = Preview.SampleKai(DateOnly.FromDateTime(now));
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(kai, Preview.UsedToday * 60, now));
        Assert.Equal(25, RuleEngine.MinutesLeft(kai, Preview.UsedToday * 60, now));
        Assert.Contains("getTime()-R.now()", Preview.ClockScript(now));
        Assert.Contains("new R(2026,10,11,16,5,0)", Preview.ClockScript(now)); // months count from 0 in the page
    }

    [Fact]
    public void TheSampleProblemReportNamesTheSameLineWhateverIsAddedAboveIt()
    {
        // the picture 9-problem-report shows the line of the sample error; a new line further up must not change it
        Assert.Contains("Preview.cs:line 422", Preview.SampleReport());
    }

    [Fact]
    public void TheScreensAskThePreviewForTheTime()
    {
        static string Source(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));
        Assert.Contains("DateOnly.FromDateTime(Now)", Source("Preview.cs"));
        Assert.Contains("var now = Preview.Now;", Source("SettingsUi.cs"));
        Assert.Contains("now: () => Preview.Now", Source("SettingsUi.cs"));
        Assert.Contains("Preview.Now.Date", Source("RulesEditor.cs"));
        Assert.Contains("now: Preview.On ? () => Preview.Now : null", Source("PcBridge.cs"));
        Assert.Contains("Preview.ClockScript(Preview.SampleNow)", Source("WebUi.cs"));
    }

    [Fact]
    public void APictureOfOneColourCountsAsEmpty()
    {
        using var flat = new Bitmap(200, 100);
        using (var g = Graphics.FromImage(flat)) g.Clear(Color.FromArgb(6, 6, 7));
        Assert.True(WebWindow.Blank(flat));

        using var page = new Bitmap(200, 100);
        for (var x = 0; x < 200; x++) page.SetPixel(x, 50, Color.FromArgb(x, 255 - x, 40));
        Assert.False(WebWindow.Blank(page));

        using var few = new Bitmap(200, 100);
        for (var x = 0; x < WebWindow.FewColours - 2; x++) few.SetPixel(x, 0, Color.FromArgb(x, 0, 0));
        Assert.True(WebWindow.Blank(few)); // the background and 48 more colours: still fewer than 50
    }
}
