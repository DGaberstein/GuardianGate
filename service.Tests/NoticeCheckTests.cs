using System.Drawing;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class NoticeCheckTests
{
    private static readonly NoticeWindowState Good = new(Visible: true, Minimized: false, CoversScreen: true, OnCurrentDesktop: true);

    [Fact]
    public void AllWindowsUpAndOursInFrontIsInFront()
    {
        Assert.True(NoticeCheck.InFront(new[] { Good, Good }, foregroundIsOurs: true, foregroundTopmost: true));
        Assert.True(NoticeCheck.InFront(new[] { Good }, foregroundIsOurs: false, foregroundTopmost: false)); // a normal window underneath
    }

    [Fact]
    public void AnotherTopmostWindowIsInFrontOfTheNotice() =>
        Assert.False(NoticeCheck.InFront(new[] { Good }, foregroundIsOurs: false, foregroundTopmost: true));

    [Fact]
    public void NoWindowsIsNotInFront() =>
        Assert.False(NoticeCheck.InFront(Array.Empty<NoticeWindowState>(), true, false));

    public static IEnumerable<object[]> Broken() => new[]
    {
        new object[] { Good with { Visible = false } },
        new object[] { Good with { Minimized = true } },
        new object[] { Good with { CoversScreen = false } },
        new object[] { Good with { OnCurrentDesktop = false } }, // Win+Ctrl+D: the child is on another virtual desktop
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void AnyNoticeWindowHiddenMinimisedMovedOrOnAnotherDesktopIsNotInFront(NoticeWindowState broken)
    {
        // Even with our own window holding the keyboard on the main screen.
        Assert.False(NoticeCheck.InFront(new[] { Good, broken }, foregroundIsOurs: true, foregroundTopmost: true));
        Assert.False(NoticeCheck.InFront(new[] { broken }, foregroundIsOurs: false, foregroundTopmost: false));
    }

    [Fact]
    public void AWindowCoversItsScreenOnlyWhenItSpansAllOfIt()
    {
        var screen = new Rectangle(1920, 0, 1920, 1080);
        Assert.True(NoticeCheck.Covers(screen, screen));
        Assert.False(NoticeCheck.Covers(new Rectangle(0, 0, 1920, 1080), screen));    // moved to another screen (Win+Shift+Arrow)
        Assert.False(NoticeCheck.Covers(new Rectangle(1920, 0, 1280, 720), screen));  // the resolution went up
    }

    [Fact]
    public void ANewScreenOrResolutionIsAChange()
    {
        var one = new[] { new Rectangle(0, 0, 1920, 1080) };
        var two = new[] { new Rectangle(0, 0, 1920, 1080), new Rectangle(1920, 0, 1920, 1080) };
        Assert.False(NoticeCheck.ScreensChanged(one, one));
        Assert.False(NoticeCheck.ScreensChanged(two, two.Reverse().ToArray()));
        Assert.True(NoticeCheck.ScreensChanged(one, two));                                  // plugged in, or Win+P "Extend"
        Assert.True(NoticeCheck.ScreensChanged(two, one));
        Assert.True(NoticeCheck.ScreensChanged(one, new[] { new Rectangle(0, 0, 2560, 1440) })); // new resolution
    }
}
