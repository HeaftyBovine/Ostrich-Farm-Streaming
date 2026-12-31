using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Twitch;

namespace OstrichFarm.Core.Simulation;

/// <summary>
/// One stream from start to end. Only viewers of this stream have an ostrich in the farm. If the app is closed and opened again
/// during the same stream, those who were there come back.
/// </summary>
public sealed class StreamSession(EventBus bus, FarmSimulation sim, Func<string?> load, Action<string> save, Func<DateTimeOffset, IReadOnlyList<ViewerRef>> present, Func<DateTimeOffset>? clock = null)
{
    public sealed record Saved { public DateTimeOffset Stream { get; init; } public DateTimeOffset Began { get; init; } }
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);

    /// <summary>When the stream began, or null while the farm was opened without one.</summary>
    public DateTimeOffset? Stream { get; private set; }
    /// <summary>Only messages after this moment count.</summary>
    public DateTimeOffset Began { get; private set; }
    /// <summary>How many came back from before a restart.</summary>
    public int Returned { get; private set; }

    public void Open(LiveInfo? live)
    {
        Began = _clock(); Stream = null; Returned = 0; if (live is not { Live: true, Started: { } start }) return;
        Stream = start; Began = start; Saved? old = null; try { if (load() is { } json) old = Json.Parse<Saved>(json, "saved session"); } catch (ConfigException) { }
        if (old != null && Same(old.Stream, start)) { if (old.Began > Began) Began = old.Began; foreach (var v in present(Began).Reverse()) if (sim.EnsureOstrich(v) != null) Returned++; }
        Save();
    }

    /// <summary>The stream has begun while the farm was already open. Whoever has not written since then goes home.</summary>
    public void WentLive(LiveInfo live)
    {
        if (live.Started is not { } start || Stream is { } s && Same(s, start)) return; Stream = start; Began = start; Save(); var now = _clock();
        foreach (var o in sim.Flock.ToArray()) if (now - TimeSpan.FromSeconds(sim.Time - o.LastActive) < start) sim.SendHome(o.Id, "a new stream has begun");
    }

    /// <summary>Everyone goes home until they chat again.</summary>
    public void Reset() { Began = _clock(); if (Stream != null) Save(); bus.Publish(new SessionReset(sim.SendEveryoneHome("the session was reset"))); }

    private static bool Same(DateTimeOffset a, DateTimeOffset b) => (a - b).Duration() < TimeSpan.FromMinutes(1);
    private void Save() => save(JsonSerializer.Serialize(new Saved { Stream = Stream!.Value, Began = Began }, Json.Options));
}
