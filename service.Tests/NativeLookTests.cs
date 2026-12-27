using System.Drawing;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Xunit;

namespace GuardianGate.Service.Tests;

// The native windows have no look of their own. Every colour of their palette is a token of design/gg.css (it comes
// in through DesignTokens), no window writes a colour as numbers, labels are in plain letters, and the controls are
// the website's parts.
public class NativeLookTests
{
    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file)).Replace("\r\n", "\n");

    private static Color White(int strength) => Color.FromArgb(strength, Color.White);

    [Fact]
    public void EveryColourOfThePaletteIsAToken()
    {
        var tokens = new Dictionary<string, Color>
        {
            ["Bg"] = DesignTokens.Bg, ["Surface"] = DesignTokens.Surface, ["Raised"] = DesignTokens.Raised, ["RaisedHi"] = DesignTokens.RaisedHi,
            ["Panel"] = DesignTokens.Deep, ["Screen"] = DesignTokens.Screen,
            ["Border"] = White(DesignTokens.LineAlpha), ["BorderHover"] = White(DesignTokens.Line2Alpha), ["BorderStrong"] = White(DesignTokens.Line3Alpha),
            ["Edge"] = DesignTokens.Edge, ["EdgeHover"] = DesignTokens.EdgeHi, ["Divider"] = White(DesignTokens.LineAlpha),
            ["Fg"] = DesignTokens.Ink, ["BodyFg"] = DesignTokens.Text, ["Muted"] = DesignTokens.Soft,
            ["Accent"] = DesignTokens.Accent, ["AccentHi"] = DesignTokens.AccentHi,
            ["Good"] = DesignTokens.Good, ["Warm"] = DesignTokens.Warm, ["Danger"] = DesignTokens.Bad, ["OnDanger"] = DesignTokens.Deep,
            ["Dot"] = Color.White, // the stylesheet writes a lit dot as #fff
        };
        var palette = typeof(Ui).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(Color)).ToList();
        // every colour of the palette is in the list above: a new one cannot come without a token
        Assert.Equal(tokens.Keys.OrderBy(name => name, StringComparer.Ordinal), palette.Select(f => f.Name).OrderBy(name => name, StringComparer.Ordinal));
        if (Ui.HighContrast) return; // with the Windows contrast setting on, the palette is the system's
        foreach (var colour in palette)
            Assert.True(tokens[colour.Name].ToArgb() == ((Color)colour.GetValue(null)!).ToArgb(), $"Ui.{colour.Name} is not its token");
    }

    [Theory]
    [InlineData("UiKit.cs")] [InlineData("RulesEditor.cs")] [InlineData("ChildWindow.cs")]
    [InlineData("SetupUi.cs")] [InlineData("SettingsUi.cs")] [InlineData("InApp.cs")]
    public void NoWindowWritesAColourAsNumbers(string file)
    {
        var literal = Regex.Match(Source(file), @"Color\.FromArgb\(\s*\d+\s*,\s*\d+\s*,\s*\d+\s*(,\s*\d+\s*)?\)");
        Assert.False(literal.Success, $"{file}: {literal.Value}");
    }

    [Theory]
    [InlineData("public static Button Button(")] [InlineData("public static Label Caption(")] [InlineData("public static Label Tag(")]
    public void LabelsAreInPlainLettersInTheBodyFont(string factory)
    {
        var source = Source("RulesEditor.cs");
        var start = source.IndexOf(factory, StringComparison.Ordinal);
        Assert.True(start >= 0, factory);
        var body = source[start..source.IndexOf("\n\n", start, StringComparison.Ordinal)];
        Assert.DoesNotContain("ToUpper(", body);
        Assert.DoesNotContain("Mono(", body);
        Assert.Contains("Body(", body);
        Assert.Contains("FontStyle.Bold", body);
    }

    [Fact]
    public void ButtonsLabelsAndHeadingsKeepTheirLetters()
    {
        using var button = Ui.Button("Lock now");
        using var caption = Ui.Caption("This week");
        using var status = Ui.Tag("Online");
        using var heading = Ui.Heading("Weekly plan", 13f);
        using var childHeading = Look.Heading("Your rules", 12f);
        foreach (var (control, text) in new (Control, string)[] { (button, "Lock now"), (caption, "This week"), (status, "Online"), (heading, "Weekly plan"), (childHeading, "Your rules") })
        {
            Assert.Equal(text, control.Text);
            Assert.True(control.Font.Bold, text);
            Assert.True(control.Font.SizeInPoints >= 9.75f, $"{text}: {control.Font.SizeInPoints} pt");
            Assert.Equal(Ui.Family, control.Font.OriginalFontName);
        }
    }

    [Fact]
    public void TheFontsAreTheFirstOfTheLooksListsThatAreInstalled()
    {
        var list = new[] { "Atkinson Hyperlegible Next", "Segoe UI" };
        Assert.Equal("Atkinson Hyperlegible Next", Ui.FirstInstalled(list, _ => true));
        Assert.Equal("Segoe UI", Ui.FirstInstalled(list, name => name == "Segoe UI"));
        Assert.Equal("Segoe UI", Ui.FirstInstalled(list, _ => false)); // none of them: the last, which every Windows has
        Assert.Contains(Ui.Family, DesignTokens.BodyFonts);
        using var mono = Ui.Mono();
        Assert.Contains(mono.OriginalFontName, DesignTokens.MonoFonts);
    }

    [Fact]
    public void TheButtonIsTheWebsitesButton()
    {
        using var dark = (RoundButton)Ui.Button("Close");
        using var main = (RoundButton)Ui.Button("Save", primary: true);
        Assert.Equal(Ui.Panel, dark.BackColor);  // a dark panel
        Assert.Equal(Ui.Fg, main.BackColor);     // the one main action is the light panel,
        Assert.Equal(Ui.Panel, main.ForeColor);  // with dark letters
        Assert.Equal(DesignTokens.Radius, dark.Radius);
        Assert.False(dark.Quiet);
        Assert.True(Contrast.Ratio(dark.ForeColor, dark.BackColor) >= 4.5);
        Assert.True(Contrast.Ratio(main.ForeColor, main.BackColor) >= 4.5);
        // a whole number of dots fits in each direction, so the field has the same room around it on every side
        foreach (var b in new[] { dark, main })
        {
            Assert.Equal(0, b.MinimumSize.Height % RoundButton.Pitch);
            Assert.Equal(0, b.GetPreferredSize(Size.Empty).Width % RoundButton.Pitch);
        }
    }

    [Theory]
    [InlineData(0f, 0f)] [InlineData(0.1f, 0f)] [InlineData(0.12f, 1 / 9f)] [InlineData(0.5f, 4 / 9f)] [InlineData(0.99f, 8 / 9f)] [InlineData(1f, 1f)]
    public void TheDotsOfAButtonLightInTheLooksNineSteps(float time, float lit)
    {
        Assert.Equal(9, DesignTokens.SweepSteps);
        Assert.Equal(lit, Anim.Steps(time, DesignTokens.SweepSteps), 4);
    }

    [Theory]
    [InlineData(0f, 0)] [InlineData(0.001f, 1)] [InlineData(0.5f, 12)] [InlineData(1f, 24)] [InlineData(2f, 24)]
    public void TheBarLightsAtLeastOneOfItsDotsForAnyPart(float part, int lit) => Assert.Equal(lit, Anim.LitDots(part, Anim.BarDots));

    [Theory]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, false)]   // while pictures are taken
    [InlineData(false, false, true, false)] // Windows shows no effects
    [InlineData(false, true, false, false)] // "Animation effects" is off
    public void NothingMovesWhenWindowsAnimationsAreOff(bool shooting, bool effects, bool clientAnimation, bool moves) =>
        Assert.Equal(moves, Anim.MotionWhen(shooting, effects, clientAnimation));

    [Fact]
    public void WithoutMotionAChangeIsShownAtOnce()
    {
        using var owner = new Control();
        var steps = new List<float>();
        var done = false;
        Anim.Run(owner, 300, steps.Add, () => done = true, motion: false);
        Assert.Equal(new[] { 1f }, steps);
        Assert.True(done);
    }

    [Fact]
    public void NothingLoopsAndNothingGlows()
    {
        var kit = Source("UiKit.cs");
        // the clock that moved the glows, and the soft lights, are gone from every window
        foreach (var file in new[] { "UiKit.cs", "RulesEditor.cs", "SetupUi.cs", "SettingsUi.cs", "InApp.cs", "ChildWindow.cs", "Preview.cs", "CrashLog.cs" })
        {
            Assert.DoesNotContain("GlowClock", Source(file));
            Assert.DoesNotContain("PathGradientBrush", Source(file));
        }
        // the two timers of the kit stop themselves: the one of an animation at its end, the one of a hover when its value is reached
        Assert.Contains("if (t >= 1) { timer.Stop(); timer.Dispose(); done?.Invoke(); }", kit);
        Assert.Contains("if (Value == _target) _timer.Stop();", kit);
    }

    [Fact]
    public void OneMenuLookForEveryMenu()
    {
        var kit = Source("UiKit.cs");
        Assert.Matches(@"(?m)^internal sealed class MenuLook\b", kit); // on its own, not inside the choice box
        Assert.Contains("MenuLook.Apply(menu, Font);", kit);          // the list of a choice box uses it
        // and so do the menus of the two icons beside the clock: the parent's and the child's
        Assert.Contains("MenuLook.Apply(menu);", Source("ParentTray.cs"));
        Assert.Contains("MenuLook.Apply(_tray.ContextMenuStrip);", Source("ChildWindow.cs"));
        // no menu is left with Windows' look: wherever one is made, it gets this one
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service"), "*.cs"))
        {
            var text = File.ReadAllText(file);
            Assert.True(Regex.Matches(text, @"new ContextMenuStrip\b").Count == Regex.Matches(text, @"MenuLook\.Apply\(").Count, Path.GetFileName(file));
        }
    }

    // The page's scroll thumb in its strip: 4 px of room at each end, never shorter than 36 px.
    [Theory]
    [InlineData(568, 1675)]  // a long page
    [InlineData(568, 614)]   // a page that is only a little longer than the window
    [InlineData(568, 40000)] // a very long page: the thumb stays long enough to hold
    public void TheScrollThumbStaysInItsStripAndShowsWhereThePageIs(int view, int all)
    {
        var first = ParentWindow.ThumbPlace(view, all, 0)!.Value;
        var last = ParentWindow.ThumbPlace(view, all, all - view)!.Value;
        Assert.Equal(4, first.Top);                      // the top of the page: the top of the strip
        Assert.Equal(view - 4, last.Top + last.Length);  // its end: the bottom
        Assert.Equal(first.Length, last.Length);
        Assert.InRange(first.Length, 36, view - 8);
        Assert.Equal(last, ParentWindow.ThumbPlace(view, all, all + 500)); // never past the end
        // holding the thumb where it is leaves the page where it is (as near as whole pixels allow)
        var slack = (all - view) / (view - 8 - first.Length) + 1;
        foreach (var moved in new[] { 0, (all - view) / 3, all - view })
            Assert.InRange(ParentWindow.MovedFor(view, all, ParentWindow.ThumbPlace(view, all, moved)!.Value.Top), moved - slack, moved + slack);
        Assert.Equal(0, ParentWindow.MovedFor(view, all, -50));            // pulled above the strip: the top of the page
        Assert.Equal(all - view, ParentWindow.MovedFor(view, all, view));  // pulled below it: the end
    }

    [Fact]
    public void NoScrollThumbWhileTheWholePageIsSeen()
    {
        Assert.Null(ParentWindow.ThumbPlace(568, 568, 0));
        Assert.Null(ParentWindow.ThumbPlace(568, 300, 0));
        Assert.Equal(0, ParentWindow.MovedFor(568, 300, 120));
        // the strip counts the page's padding, as Windows' bar does: without it a page that is a little longer has no thumb
        Assert.Contains("Page.DisplayRectangle.Height + Page.Padding.Vertical", Source("SetupUi.cs"));
    }

    // An open window that is left alone does no work for what is behind its page: no timer asks where the pointer is.
    [Fact]
    public void TheDotGridFollowsThePointerWithoutATimer()
    {
        var window = Source("SetupUi.cs");
        Assert.DoesNotContain("Interval = 33", window);
        // Windows tells when the pointer moves; the window listens while it is the one in use, and no longer
        Assert.Contains("Activated += (_, _) => { Watch(true); FollowPointer(); };", window);
        Assert.Contains("Deactivate += (_, _) => { Watch(false); _pointer = null; PlaceSpot(); };", window);
        Assert.Contains("FormClosed += (_, _) => { Watch(false); _scrollEnd.Dispose(); };", window);
        Assert.Contains("if (on) Application.AddMessageFilter(this); else Application.RemoveMessageFilter(this);", window);
        // the one timer a parent window has for its page ends a scroll, and stops at its first tick
        Assert.Equal(new[] { "Timer _scrollEnd = new()" }, Regex.Matches(window, @"Timer \w+ = new\(\)").Select(m => m.Value));
        Assert.Contains("_scrollEnd.Tick += (_, _) => { _scrollEnd.Stop();", window);
    }

    // One class of a source file, from its first line to the first line of the class after it.
    private static string ClassSource(string file, string name, string next)
    {
        var source = Source(file);
        var start = source.IndexOf("\ninternal sealed class " + name, StringComparison.Ordinal);
        var end = source.IndexOf("\ninternal " + next, start + 1, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, $"{name} up to {next}");
        return source[start..end];
    }

    // The child's window tells the child what parents can see about apps: which ones, by name, and nothing more.
    [Fact]
    public void TheChildsWindowSaysThatParentsSeeOnlyTheNamesOfApps()
    {
        Assert.Contains("Txt.S(\"See your time and which apps you use (only their names)\", \"Deine Zeit sehen und welche Apps du nutzt (nur die Namen)\"),", Source("ChildWindow.cs"));
        using var window = new StatusForm(new ServiceLink(), () => { });
        var list = (Control)typeof(StatusForm).GetField("_can", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        Assert.Equal(Txt.S("What your parents can do", "Was deine Eltern können"), list.Controls[0].Text);
        Assert.Equal(Txt.S("See your time and which apps you use (only their names)", "Deine Zeit sehen und welche Apps du nutzt (nur die Namen)"), list.Controls[1].Text);
        // and the line that says what they cannot see is still the last one
        Assert.Equal(Txt.S("They cannot see your screen or messages", "Deinen Bildschirm und deine Nachrichten sehen sie nicht"), list.Controls[^1].Text);
    }

    // The bar of dots in the child's window is drawn again when the time it shows changes, and not in between.
    [Fact]
    public void TheTimeBarIsDrawnOnlyWhenItChanges()
    {
        var bar = ClassSource("ChildWindow.cs", "TimeBar", "sealed class ServiceLink");
        Assert.DoesNotContain("Timer", bar);
        Assert.DoesNotContain("Anim.Run(", bar);
        Assert.Contains("if (part == _part && low == _low) return;", bar);
        Assert.Single(Regex.Matches(bar, @"\bInvalidate\("));
    }

    // The warning note stands still. One timer takes it away after 10 seconds; nothing draws it again in between,
    // so nothing on it can blink or run down.
    [Fact]
    public void TheWarningNoteStandsStill()
    {
        Assert.DoesNotContain("Interval = 40", Source("ChildWindow.cs"));
        var note = ClassSource("ChildWindow.cs", "WarningToast", "sealed class LockForm");
        Assert.Equal(new[] { "Timer _end = new() { Interval = Life }" }, Regex.Matches(note, @"Timer \w+ = new\(\)[^;]*").Select(m => m.Value));
        Assert.Contains("private const int Life = 10000;", note);
        Assert.Contains("_end.Tick += (_, _) => { _end.Stop(); FadeOut(); };", note);
        Assert.DoesNotContain("TickCount64 / 500", note); // the blinking in the last minute
        Assert.DoesNotContain("Math.Cos", note);          // the ring of dots that ran down
        Assert.DoesNotContain("ToUpper(", note);          // the title is in plain letters
        // the pointer on the note holds it
        Assert.Contains("MouseEnter += (_, _) => { _hover = true; Hold(); Invalidate(); };", note);
        // it still does not take the keyboard, stays on top, comes on the screen in use, with its sound, and is read out
        Assert.Contains("protected override bool ShowWithoutActivation => true;", note);
        Assert.Contains("cp.ExStyle |= 0x00000008 /* topmost */ | 0x08000000 /* no activate */ | 0x00000080 /* not in Alt+Tab */;", note);
        Assert.Contains("Screen.FromPoint(Cursor.Position)", note);
        Assert.Contains("AccessibleName = $\"{title}. {body}\"; AccessibleRole = AccessibleRole.Alert;", note);
        Assert.Contains("if (!Preview.On) System.Media.SystemSounds.Exclamation.Play();", Source("ChildWindow.cs"));
    }

    // The colour of a note's number says how urgent it is: white, orange for the last minute, red for the last 30
    // seconds, green when a parent gave more time.
    [Fact]
    public void TheNumberOfANoteSaysHowUrgentItIs()
    {
        using var ten = WarningToast.ForStep(600, 600);
        using var five = WarningToast.TimeLeft(5);
        using var one = WarningToast.ForStep(60, 60);
        using var half = WarningToast.ForStep(30, 30);
        using var more = WarningToast.Answer(true, 30);
        using var no = WarningToast.Answer(false, 0);
        Assert.Equal(Ui.Dot, ten.Number);
        Assert.Equal(Ui.Dot, five.Number);
        Assert.Equal(Ui.Warm, one.Number);
        Assert.Equal(Ui.Danger, half.Number);
        Assert.Equal(Ui.Good, more.Number);
        Assert.Equal(Ui.Muted, no.Number);
        foreach (var note in new[] { ten, five, one, half, more, no })
        {
            Assert.Equal(Ui.Raised, note.BackColor);                    // the website's raised panel
            Assert.Equal(AccessibleRole.Alert, note.AccessibleRole);
            Assert.False(string.IsNullOrEmpty(note.AccessibleName));
            Assert.InRange(note.Width, 180, 460);                       // as wide as its words, never across the screen
            Assert.InRange(note.Height, 75, 130);
        }
    }

    // A picture shows a window as the screen does: what lies in front is in front. (Windows draws the controls of
    // one parent into a picture the other way round.)
    [Fact]
    public void APictureKeepsWhatLiesInFrontInFront()
    {
        using var window = new QuietWindow { FormBorderStyle = FormBorderStyle.None, Size = new Size(200, 200) };
        var behind = new Panel { BackColor = Color.Blue, Bounds = new Rectangle(0, 0, 150, 150) };
        var front = new Panel { BackColor = Color.Red, Bounds = new Rectangle(50, 50, 150, 150) };
        window.Controls.Add(behind);
        window.Controls.Add(front);
        front.BringToFront();
        Preview.Place(window); // off the desktop, as in a picture run
        window.Show();
        using var picture = Preview.Picture(window);
        Assert.Equal(Color.Red.ToArgb(), picture.GetPixel(100, 100).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), picture.GetPixel(25, 25).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), picture.GetPixel(175, 175).ToArgb());
    }

    // A window that does not take the keyboard and is not in Alt+Tab, like the windows of a picture run.
    private sealed class QuietWindow : Form
    {
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle = Preview.QuietStyle(cp.ExStyle); return cp; } }
    }
}
