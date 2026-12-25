using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class OneAtATimeTests
{
    [Fact]
    public void ASecondStartWhileOneRunsIsRefused()
    {
        var gate = new OneAtATime();
        Assert.True(gate.TryBegin());
        Assert.True(gate.Busy);
        Assert.False(gate.TryBegin()); // double Enter or double click
        gate.End();
        Assert.False(gate.Busy);
        Assert.True(gate.TryBegin());  // allowed again once the first is done
    }

    [Fact]
    public void EndWithoutBeginDoesNoHarm()
    {
        var gate = new OneAtATime();
        gate.End();
        Assert.True(gate.TryBegin());
        Assert.False(gate.TryBegin());
    }
}
