using System.Net;

namespace HerdrBtServer;

/// <summary>
/// Blocks a remote IP address for a while after too many failed authentication attempts within
/// a time window, so the shared token cannot be guessed by trying many values over the network.
/// Thread-safe: each TCP connection is handled on its own task.
/// </summary>
internal sealed class AuthThrottle(int maxFailures, TimeSpan window, TimeSpan blockDuration)
{
    // Above this many tracked addresses, expired entries are dropped to bound memory.
    private const int PruneThreshold = 1024;

    private readonly Dictionary<IPAddress, Entry> _entries = new();
    private readonly Lock _lock = new();

    public TimeSpan BlockDuration => blockDuration;

    public bool IsBlocked(IPAddress address)
    {
        lock (_lock)
            return _entries.TryGetValue(address, out Entry? entry) && entry.BlockedUntil > DateTime.UtcNow;
    }

    /// <summary>Records a failed attempt and returns true when this failure blocks the address.</summary>
    public bool RecordFailure(IPAddress address)
    {
        DateTime now = DateTime.UtcNow;
        lock (_lock)
        {
            if (_entries.Count >= PruneThreshold)
                Prune(now);

            if (!_entries.TryGetValue(address, out Entry? entry))
            {
                entry = new Entry { WindowStart = now };
                _entries[address] = entry;
            }
            else if (entry.BlockedUntil <= now
                     && (entry.BlockedUntil != default || now - entry.WindowStart > window))
            {
                // The window or an earlier block is over: count again. An active block is never reset here.
                entry.Failures = 0;
                entry.WindowStart = now;
                entry.BlockedUntil = default;
            }

            entry.Failures++;
            if (entry.Failures < maxFailures)
                return false;

            entry.BlockedUntil = now + blockDuration;
            return true;
        }
    }

    /// <summary>A successful authentication clears the address's failure count.</summary>
    public void RecordSuccess(IPAddress address)
    {
        lock (_lock)
            _entries.Remove(address);
    }

    private void Prune(DateTime now)
    {
        foreach ((IPAddress address, Entry entry) in _entries)
        {
            if (entry.BlockedUntil <= now && now - entry.WindowStart > window)
                _entries.Remove(address);
        }
    }

    private sealed class Entry
    {
        public int Failures;
        public DateTime WindowStart;
        public DateTime BlockedUntil;
    }
}
