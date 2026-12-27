namespace GuardianGate.Service;

// A JSON file that another program writes. The service keeps the used time and the activity in files; the settings
// window is a program of its own and reads them. The file is read again only when its write time or its length
// changed, so a page that asks every few seconds costs one look at the folder and not a read each time.
public sealed class FreshFile<T> where T : class
{
    private readonly Func<string> _path; // asked each time: the tests and the preview use another folder
    private readonly object _gate = new();
    private string? _read;                           // the path that was read last
    private (DateTime Written, long Length)? _stamp; // of that file at that moment; null when it was missing
    private T? _value;

    public FreshFile(Func<string> path) { _path = path; }

    // The content as it is now, or null when the file and its .bak are missing or cannot be read.
    public T? Read() => Read(out _);

    // writtenUtc: when the file was last written (DateTime.MinValue when there is none).
    public T? Read(out DateTime writtenUtc)
    {
        lock (_gate)
        {
            var path = _path();
            var info = new FileInfo(path);
            (DateTime Written, long Length)? stamp = info.Exists ? (info.LastWriteTimeUtc, info.Length) : null;
            writtenUtc = stamp?.Written ?? DateTime.MinValue;
            if (path == _read && Nullable.Equals(stamp, _stamp)) return _value;
            var value = AtomicFile.ReadJson<T>(path);
            // There, but not readable at this moment: keep what was read before and look again next time.
            if (value == null && stamp != null && path == _read) return _value;
            _read = path; _stamp = stamp; _value = value;
            return value;
        }
    }
}
