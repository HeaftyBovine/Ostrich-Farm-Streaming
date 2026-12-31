using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Simulation;

/// <summary>Decides which chat messages float beside which ostriches. Drawing them is somebody else's job.</summary>
public sealed class ChatBubbles
{
    public sealed record Line(string ViewerId, string MessageId, string Text, double At);
    private readonly FarmSimulation _sim; private readonly CelebrationDirector _shows; private readonly RoofDirector? _roof; private readonly GameSettings _settings; private readonly Dictionary<string, Line> _lines = new(); private readonly List<Line> _shown = new();

    /// <summary>What to draw right now, the newest message first.</summary>
    public IReadOnlyList<Line> Shown => _shown;
    /// <summary>The message of the ostrich that has the fence, if it replaces the bubble of the show.</summary>
    public Line? OnFence { get; private set; }

    public ChatBubbles(EventBus bus, FarmSimulation sim, CelebrationDirector shows, GameSettings settings, RoofDirector? roof = null)
    {
        (_sim, _shows, _settings, _roof) = (sim, shows, settings, roof);
        bus.Subscribe<ViewerChatted>(e =>
        {
            var c = _settings.Chat; if (!c.Background && !c.Fence) return;
            // Commands are for programs, not for the audience.
            string raw = e.Text.TrimStart(); if (raw.StartsWith('!') || LurkCommand.Is(raw)) { _lines.Remove(e.Viewer.UserId); return; }
            string text = SpeechText.Clean(raw, c.Length, _settings.Events.BlockedWords); if (text == "" || _sim.Get(e.Viewer.UserId) is not { } o) return;
            _lines[o.Id] = new Line(o.Id, e.MessageId, text, _sim.Time);
        });
        // What a moderator removes must not stay on the stream.
        bus.Subscribe<ChatRemoved>(e => { foreach (var l in _lines.Values.Where(l => e is { MessageId: null, ViewerId: null } || l.ViewerId == e.ViewerId || l.MessageId == e.MessageId).ToArray()) _lines.Remove(l.ViewerId); });
        bus.Subscribe<ViewerBanned>(e => _lines.Remove(e.Viewer.UserId)); bus.Subscribe<OstrichRemoved>(e => _lines.Remove(e.ViewerId));
    }

    public void Clear() => _lines.Clear();

    /// <summary>Call after the simulation has ticked.</summary>
    public void Tick()
    {
        _shown.Clear(); OnFence = null; if (_lines.Count == 0) return; var c = _settings.Chat; string? star = _shows.OnStage;
        foreach (var l in _lines.Values.ToArray())
            if (c.Stay == ChatStay.ForTime && _sim.Time - l.At > c.Seconds || _sim.Get(l.ViewerId) is not { Leaving: false, Abducted: false } o || o.Behavior.Current?.Definition.Id == FarmSimulation.Bed) _lines.Remove(l.ViewerId);
        foreach (var l in _lines.Values.OrderByDescending(l => l.At))
        {
            if (l.ViewerId == star)
            {
                // A subscriber's own message keeps its place. Everybody else on the fence can go on talking.
                if (c.Fence && _shows.Now is { Event.Count: 0 } show && l.At >= show.OnStageAt - 1) { OnFence = l; _shown.Insert(0, l); }
            }
            else if (_shown.Count < c.MaxAtOnce && (c.Background || c.Fence && l.ViewerId == _roof?.Holder && _roof.OnTop)) _shown.Add(l);
        }
    }
}
