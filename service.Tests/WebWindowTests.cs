using System.Text.RegularExpressions;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// The settings window asks this program for the state every few seconds, and stops while nobody sees it. The page
// stops when the browser engine says it is hidden. WebView2 is a child window of the settings window and hears
// nothing when that window is minimised, so the window has to say it: it hides the view, and WebView2 passes that
// on to the page. The measuring run (--preview-perf) hides the view the same way and counts what the page asks.
public class WebWindowTests
{
    private static string Repo(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { AppContext.BaseDirectory, "..", "..", "..", ".." }.Concat(parts).ToArray())).Replace("\r\n", "\n");

    [Fact]
    public void AMinimisedSettingsWindowHidesItsViewAndARestoredOneShowsItAgain()
    {
        var window = Repo("service", "WebUi.cs");
        // the window follows its own state, whatever minimises it: the taskbar, the title bar, the keyboard
        Assert.Contains("Resize += (_, _) => SeeView(WindowState != FormWindowState.Minimized);", window);
        var seeView = Regex.Match(window, @"internal void SeeView\(bool seen\)\n    \{\n(.*?)\n    \}", RegexOptions.Singleline);
        Assert.True(seeView.Success, "WebWindow.SeeView");
        var body = seeView.Groups[1].Value;
        // hiding the control is what tells WebView2 (its controller's IsVisible follows the control)
        Assert.Contains("_view.Visible = seen;", body);
        // and the page gets the keyboard back with the window
        Assert.Contains("if (seen) ActiveControl = _view;", body);
        // the view is hidden for no other reason: one place sets it, and the window's size change is the one caller
        Assert.Single(Regex.Matches(window, @"_view\.Visible\s*="));
        Assert.Equal(2, Regex.Matches(window, @"\bSeeView\(").Count);
    }

    [Fact]
    public void ThePageAsksNothingWhileItIsHiddenAndAsksAtOnceWhenItIsSeenAgain()
    {
        var page = Repo("app", "src", "pcBridge.js");
        var watch = Regex.Match(page, @"this\.watch = \(\) => \{\n(.*?)\n    \};", RegexOptions.Singleline);
        Assert.True(watch.Success, "PcConnection.watch");
        var body = watch.Groups[1].Value;
        // hidden: the timer is cleared and none is started
        Assert.Matches(@"clearInterval\(this\.timer\);\s*this\.timer = null;\s*if \(this\.closed \|\| globalThis\.document\?\.hidden\) return;", body);
        // seen: one question at once, then one every few seconds
        Assert.Matches(@"this\.ask\(\);\s*this\.timer = setInterval\(this\.ask, ASK_MS\);", body);
        Assert.Contains("globalThis.document?.addEventListener(\"visibilitychange\", this.watch);", page);
    }

    [Fact]
    public void TheMeasuringRunHidesTheViewAsAMinimisedWindowDoesAndCountsWhatThePageAsks()
    {
        var perf = Repo("service", "PreviewPerf.cs");
        var hidden = perf.IndexOf("w.SeeView(false);", StringComparison.Ordinal);
        var idle = perf.IndexOf("Idle(s, \"webSettingsMinimised\", w);", StringComparison.Ordinal);
        var seen = perf.IndexOf("w.SeeView(true);", StringComparison.Ordinal);
        Assert.True(hidden > 0 && hidden < idle && idle < seen, "hidden, measured, shown again");
        Assert.Contains("s.Add(\"idle/webSettingsMinimised/pageHidden\", w.Eval(\"document.hidden\") == \"true\" ? 1 : 0);", perf);
        Assert.Contains("s.Add(\"idle/webSettingsMinimised/pageSeenAgain\", w.Eval(\"document.hidden\") == \"false\" ? 1 : 0);", perf);
        Assert.Contains("s.Add(\"idle/webSettingsMinimised/asksWhenSeenAgain\", w.Asked - asked);", perf);
        // what the page asks is counted where its messages arrive, in the window itself
        Assert.Contains("s.Add($\"idle/{key}/asksPerMinute\", (web.Asked - asked) / minutes);", perf);
        var window = Repo("service", "WebUi.cs");
        Assert.Contains("internal int Asked { get; private set; }", window);
        Assert.Single(Regex.Matches(window, @"\bAsked\+\+;"));
    }
}
