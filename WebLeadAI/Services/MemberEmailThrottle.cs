using Microsoft.Extensions.Configuration;

namespace WebLeadAI.Services;

public sealed class MemberEmailThrottle
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<DateTime> _globalRequests = new();
    private readonly int _globalMaxRequests;
    private readonly TimeProvider _timeProvider;
    private DateTime _nextCleanupUtc = DateTime.MinValue;

    private static readonly TimeSpan MinimumInterval =
        TimeSpan.FromMinutes(1);

    private static readonly TimeSpan Window =
        TimeSpan.FromHours(1);

    private const int MaxRequests = 5;

    public MemberEmailThrottle(IConfiguration configuration,
        TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;

        _globalMaxRequests = configuration.GetValue(
            "MemberEmail:GlobalHourlyLimit", 100);

        if (_globalMaxRequests <= 0)
            throw new InvalidOperationException(
                "MemberEmail:GlobalHourlyLimit must be positive.");
    }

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

        // Both limits are checked and consumed atomically.
        lock (_gate)
        {
            var now = _timeProvider.GetUtcNow().UtcDateTime;

            while (_globalRequests.Count > 0 &&
                   now - _globalRequests.Peek() >= Window)
            {
                _globalRequests.Dequeue();
            }

            // Remove inactive addresses to avoid indefinite growth.
            if (now >= _nextCleanupUtc)
            {
                foreach (var staleKey in _entries
                    .Where(pair => pair.Value.LastRequestUtc is DateTime last &&
                                   now - last >= Window)
                    .Select(pair => pair.Key)
                    .ToArray())
                {
                    _entries.Remove(staleKey);
                }

                _nextCleanupUtc = now.AddMinutes(15);
            }

            if (_globalRequests.Count >= _globalMaxRequests)
                return false;

            if (!_entries.TryGetValue(key, out var entry))
            {
                entry = new Entry { WindowStartUtc = now };
                _entries.Add(key, entry);
            }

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
            _globalRequests.Enqueue(now);

            return true;
        }
    }
}
