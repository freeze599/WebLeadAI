
using System.Collections.Concurrent;

namespace WebLeadAI.Services;

public sealed class MemberEmailThrottle
{
    private readonly ConcurrentDictionary<string, Entry>
        _entries = new(StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan MinimumInterval =
        TimeSpan.FromMinutes(1);

    private static readonly TimeSpan Window =
        TimeSpan.FromHours(1);

    private const int MaxRequests = 5;

    private sealed class Entry
    {
        public DateTime WindowStartUtc { get; set; }
        public DateTime? LastRequestUtc { get; set; }
        public int Count { get; set; }
    }

    public bool TryAcquire(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        var key = email.Trim();

        var entry = _entries.GetOrAdd(
            key, _ => new Entry
            {
                WindowStartUtc = DateTime.UtcNow
            });

        lock (entry)
        {
            var now = DateTime.UtcNow;

            if (now - entry.WindowStartUtc >= Window)
            {
                entry.WindowStartUtc = now;
                entry.Count = 0;
            }

            if (entry.LastRequestUtc.HasValue &&
                now - entry.LastRequestUtc.Value < MinimumInterval)
            {
                return false;
            }

            if (entry.Count >= MaxRequests)
                return false;

            entry.Count++;
            entry.LastRequestUtc = now;

            return true;
        }
    }
}
