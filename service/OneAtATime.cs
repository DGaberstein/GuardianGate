namespace GuardianGate.Service;

// Lets one action run at a time: a second click or Enter while the first is on its way is ignored.
// Used on the UI thread only, so no lock is needed.
internal sealed class OneAtATime
{
    public bool Busy { get; private set; }

    public bool TryBegin()
    {
        if (Busy) return false;
        Busy = true;
        return true;
    }

    public void End() => Busy = false;
}
