using System.Collections.Concurrent;

namespace MensajesGateway.Infrastructure;

public sealed class IngestionActivity
{
    private readonly ConcurrentDictionary<string, SourceActivity> bySource = new(StringComparer.OrdinalIgnoreCase);
    private long publishedSinceStart;
    private long lastPublishedAtUtcTicks;

    public void RecordPublished(string? source)
    {
        var normalizedSource = source?.ToLowerInvariant() switch
        {
            "mobile" => "mobile",
            "generator" => "generator",
            _ => "other"
        };
        var now = DateTimeOffset.UtcNow;
        Interlocked.Increment(ref publishedSinceStart);
        Interlocked.Exchange(ref lastPublishedAtUtcTicks, now.UtcTicks);
        bySource.AddOrUpdate(normalizedSource, _ => new(1, now), (_, current) => new(current.Count + 1, now));
    }

    public IngestionActivitySnapshot Snapshot() => new(
        Interlocked.Read(ref publishedSinceStart),
        ReadTimestamp(Interlocked.Read(ref lastPublishedAtUtcTicks)),
        bySource.OrderBy(pair => pair.Key).Select(pair => new SourceIngestionActivity(pair.Key, pair.Value.Count, pair.Value.LastPublishedAtUtc)).ToArray());

    private static DateTimeOffset? ReadTimestamp(long ticks) => ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);

    private sealed record SourceActivity(long Count, DateTimeOffset LastPublishedAtUtc);
}

public sealed record IngestionActivitySnapshot(long PublishedSinceStart, DateTimeOffset? LastPublishedAtUtc, IReadOnlyList<SourceIngestionActivity> BySource);
public sealed record SourceIngestionActivity(string Source, long PublishedCount, DateTimeOffset LastPublishedAtUtc);
