namespace CoreUI;

public sealed class CoreUiLogBuffer
{
    private const int MaxEntries = 30;
    private readonly Queue<CoreUiLogEntry> entries = new();

    public IReadOnlyList<CoreUiLogEntry> Entries => entries.ToArray();

    public void Add(string level, string message)
    {
        entries.Enqueue(new(DateTimeOffset.Now, level, message));
        while (entries.Count > MaxEntries) entries.Dequeue();
    }

    public void Clear() => entries.Clear();
}

public sealed record CoreUiLogEntry(DateTimeOffset Timestamp, string Level, string Message);
