using System.Collections.Concurrent;

namespace OstrichFarm.Core.Events;

/// <summary>Marker for everything that travels on the bus.</summary>
public interface IGameEvent { }

/// <summary>
/// Typed publish/subscribe hub and the only channel between subsystems.
/// Publish delivers immediately on the simulation thread. Post is thread-safe and defers delivery
/// to the next Drain, so network and device threads never touch simulation state directly.
/// </summary>
public sealed class EventBus
{
    private readonly Dictionary<Type, List<Action<IGameEvent>>> _handlers = new();
    private readonly ConcurrentQueue<IGameEvent> _inbox = new(); private Action<IGameEvent>[]? _spare;

    /// <summary>Called when a handler throws. One broken subscriber must not stop the others.</summary>
    public Action<Exception, IGameEvent>? OnHandlerError { get; set; }

    public int PendingCount => _inbox.Count;

    public IDisposable Subscribe<T>(Action<T> handler) where T : IGameEvent
    {
        if (!_handlers.TryGetValue(typeof(T), out var list))
            _handlers[typeof(T)] = list = new();
        Action<IGameEvent> wrapped = e => handler((T)e);
        list.Add(wrapped);
        return new Subscription(() => list.Remove(wrapped));
    }

    public void Publish(IGameEvent e)
    {
        if (!_handlers.TryGetValue(e.GetType(), out var list)) return;
        // By number, because a handler may add or end subscriptions while it runs.
        var now = list.Count <= 64 ? _spare ?? new Action<IGameEvent>[64] : new Action<IGameEvent>[list.Count]; _spare = null; int n = list.Count; list.CopyTo(now);
        for (int i = 0; i < n; i++)
        {
            try { now[i](e); }
            catch (Exception ex) { OnHandlerError?.Invoke(ex, e); }
        }
        if (now.Length == 64) { Array.Clear(now, 0, n); _spare = now; }
    }

    /// <summary>Everything subscribed from now on is forgotten again when the result is disposed, together with events that were not delivered yet.</summary>
    public IDisposable Scope()
    {
        var before = _handlers.ToDictionary(h => h.Key, h => h.Value.ToList());
        return new Subscription(() => { _inbox.Clear(); foreach (var (type, list) in _handlers.ToArray()) if (before.TryGetValue(type, out var old)) { list.Clear(); list.AddRange(old); } else _handlers.Remove(type); });
    }

    public void Post(IGameEvent e) => _inbox.Enqueue(e);

    /// <summary>Delivers at most <paramref name="max"/> posted events, bounding the cost of a chat flood per frame.</summary>
    public int Drain(int max = 200)
    {
        int n = 0;
        while (n < max && _inbox.TryDequeue(out var e)) { Publish(e); n++; }
        return n;
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;
        public void Dispose() { _dispose?.Invoke(); _dispose = null; }
    }
}

/// <summary>Remembers the last N message ids. Twitch EventSub delivers at least once, so duplicates are expected.</summary>
public sealed class EventDeduplicator(int capacity = 2048)
{
    private readonly HashSet<string> _seen = new();
    private readonly Queue<string> _order = new();

    /// <summary>True the first time an id is seen. Null or empty ids are always accepted.</summary>
    public bool Accept(string? id)
    {
        if (string.IsNullOrEmpty(id)) return true;
        if (!_seen.Add(id)) return false;
        _order.Enqueue(id);
        if (_order.Count > capacity) _seen.Remove(_order.Dequeue());
        return true;
    }
}
