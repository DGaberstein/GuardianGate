using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// The measuring run (--preview-perf): how its numbers are put together and what its file holds.
public class PreviewPerfTests
{
    [Fact]
    public void TheMedianIsTheMiddleValue()
    {
        Assert.Equal(0, PreviewPerf.Median(Array.Empty<double>()));
        Assert.Equal(7, PreviewPerf.Median(new[] { 7.0 }));
        Assert.Equal(3, PreviewPerf.Median(new[] { 9.0, 1.0, 3.0 }));
        Assert.Equal(2.5, PreviewPerf.Median(new[] { 4.0, 1.0, 2.0, 3.0 }));
        Assert.Equal(5, PreviewPerf.Median(new[] { 5.0, 5.0, 5.0, 900.0, 1.0 })); // one slow run does not move it
    }

    [Fact]
    public void ANumberIsWrittenAsMedianSmallestLargestAndCount()
    {
        var stat = PreviewPerf.Stat(new[] { 12.345, 10.0, 30.5 });
        Assert.Equal(12.35, stat["median"]!.GetValue<double>(), 2);
        Assert.Equal(10, stat["min"]!.GetValue<double>());
        Assert.Equal(30.5, stat["max"]!.GetValue<double>());
        Assert.Equal(3, stat["n"]!.GetValue<int>());
    }

    [Fact]
    public void TheFileHasEverySectionInTheSameOrder()
    {
        var expected = new[] { "process", "windows", "screens", "idle", "serviceTick", "sizes", "resize", "machine" };
        Assert.Equal(expected, PreviewPerf.Sections);

        // also when nothing was measured: a reader finds every section
        var none = new PreviewPerf.Samples();
        Assert.Equal(expected, none.ToJson().Select(p => p.Key));
        Assert.Equal(expected, none.Empty());

        var s = new PreviewPerf.Samples();
        foreach (var ms in new[] { 30.0, 10.0, 20.0 }) s.Add("windows/notice/shownMs", ms);
        s.Add("process/helpMs", 200);
        s.Add("screens/pc/rules/tabMs", 16);
        s.Add("idle/notice/cpuMsPerMinute", 900);
        s.Fact("idle/seconds", PreviewPerf.IdleSeconds);
        s.Add("serviceTick/meanMs", 0.4);
        s.Fact("sizes/phone/320x568/today", new JsonObject { ["overflowPx"] = 0, ["minFontPx"] = 12 });
        s.Add("resize/web/stepMs", 33);
        s.Fact("machine/cores", 8);
        var json = s.ToJson();
        Assert.Equal(expected, json.Select(p => p.Key));
        Assert.Empty(s.Empty());
        Assert.Equal(20, json["windows"]!["notice"]!["shownMs"]!["median"]!.GetValue<double>());
        Assert.Equal(10, json["windows"]!["notice"]!["shownMs"]!["min"]!.GetValue<double>());
        Assert.Equal(30, json["windows"]!["notice"]!["shownMs"]!["max"]!.GetValue<double>());
        Assert.Equal(3, json["windows"]!["notice"]!["shownMs"]!["n"]!.GetValue<int>());
        Assert.Equal(16, json["screens"]!["pc"]!["rules"]!["tabMs"]!["median"]!.GetValue<double>());
        Assert.Equal(20, json["idle"]!["seconds"]!.GetValue<int>());
        Assert.Equal(12, json["sizes"]!["phone"]!["320x568"]!["today"]!["minFontPx"]!.GetValue<int>());
        Assert.Equal(8, json["machine"]!["cores"]!.GetValue<int>());
        // the text is valid JSON that reads back the same
        Assert.Equal(json.ToJsonString(), JsonNode.Parse(json.ToJsonString())!.ToJsonString());
    }

    [Fact]
    public void TheRunMeasuresEveryPageAtEverySizeOfThePlan()
    {
        Assert.Equal(5, PreviewPerf.DefaultRuns);
        Assert.Equal(new[] { "today", "rules", "web", "report", "family", "phones", "protection" }, PreviewPerf.PcTabs);
        Assert.Equal(new[] { "today", "rules", "web", "report", "family" }, PreviewPerf.PhoneTabs);
        Assert.Equal(new[] { "320x568", "360x640", "390x844", "430x932" }, PreviewPerf.PhoneSizes.Select(z => $"{z.Width}x{z.Height}"));
        Assert.Equal(new[] { "720x520", "820x600", "1080x760", "1366x768", "1920x1080", "2560x1440", "3840x2160" }, PreviewPerf.PcSizes.Select(z => $"{z.Width}x{z.Height}"));
        // the page's menus are in the same order (app/src/Live.jsx)
        var live = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "app", "src", "Live.jsx"));
        Assert.Contains("const TABS = [\"today\", \"rules\", \"web\", \"report\", \"family\"];", live);
        Assert.Contains("const PC_TABS = [\"today\", \"rules\", \"web\", \"report\", \"family\", \"phones\", \"protection\"];", live);
        Assert.Contains("performance.mark(\"gg-first-state\")", live);
    }

    [Fact]
    public void TheCommitIsReadFromTheSourceFolder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gg-commit-" + Guid.NewGuid().ToString("N"));
        try
        {
            var deep = Directory.CreateDirectory(Path.Combine(dir, "service", "bin")).FullName;
            Directory.CreateDirectory(Path.Combine(dir, ".git", "refs", "heads"));
            File.WriteAllText(Path.Combine(dir, ".git", "HEAD"), "ref: refs/heads/site-design\n");
            File.WriteAllText(Path.Combine(dir, ".git", "refs", "heads", "site-design"), "0123456789abcdef0123456789abcdef01234567\n");
            Assert.Equal("0123456", PreviewPerf.Commit(deep));
            File.Delete(Path.Combine(dir, ".git", "refs", "heads", "site-design"));
            File.WriteAllText(Path.Combine(dir, ".git", "packed-refs"), "# pack-refs\nfedcba9876543210fedcba9876543210fedcba98 refs/heads/site-design\n");
            Assert.Equal("fedcba9", PreviewPerf.Commit(deep));
            File.WriteAllText(Path.Combine(dir, ".git", "HEAD"), "89abcdef0123456789abcdef0123456789abcdef\n");
            Assert.Equal("89abcde", PreviewPerf.Commit(deep));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // The Phones page of the older settings window was the slowest page of the run. Almost all of its time went
    // after the page stood: with no relay yet, the one line of its list and the text under it were put in then, and
    // the whole page laid itself out and drew itself again. What is known at once is part of the page from the start.
    [Fact]
    public void TheOlderPhonesPageIsLaidOutOnceWhenThereIsNoRelayYet()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "SettingsUi.cs")).Replace("\r\n", "\n");
        var from = source.IndexOf("private async void PhonesPage()", StringComparison.Ordinal);
        var page = source[from..source.IndexOf("private Control LocalLinkBox()", from, StringComparison.Ordinal)];
        var known = page.IndexOf("if (cfg == null) NoRelayYet();", StringComparison.Ordinal);
        var shown = page.IndexOf("ShowPage(", StringComparison.Ordinal);
        Assert.True(known > 0 && known < shown, "what is known without a relay is put in before the page is shown");
        // nothing is asked of a relay that is not there, and nothing is put in a second time
        Assert.Contains("if (cfg != null) await Reload(); // the paired phones come from the relay", page);
        // after a first pairing the list is filled as before
        Assert.Contains("if (cfg == null) { NoRelayYet(); return; }", page);
        // the measuring run takes the look for the relay on its own, so the page's number is the page's
        var perf = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "PreviewPerf.cs")).Replace("\r\n", "\n");
        Assert.Matches(@"RelayHosts\.Failed\(\);\n\s*RelayHosts\.Pick\(RelayHosts\.Primary\);\n\s*s\.Add\(""screens/settingsForm/relayLookup/ms"", look\.Elapsed\.TotalMilliseconds\);", perf);
    }

    [Fact]
    public void TheRunIsAPreviewAndShowsNothingOnTheDesktop()
    {
        static string Source(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));
        var perf = Source("PreviewPerf.cs");
        Assert.Contains("Preview.BeginQuiet(\"GuardianGate-preview-perf\", shooting: false);", perf); // sample data; animations as a person sees them
        Assert.Contains("Preview.KeepInBackground();", perf);
        Assert.Contains("args.Contains(\"--preview-perf\") ? \"preview\"", Source("Program.cs"));
    }
}
