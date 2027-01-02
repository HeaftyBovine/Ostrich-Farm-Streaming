using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Simulation;

/// <summary>Decides which chat messages float beside which ostriches. Drawing them is somebody else's job.</summary>
public sealed class ChatBubbles
{
    public sealed record Line(string ViewerId, string MessageId, Said Said, double At, bool ToMe) { public string Text => Said.Plain; }
    private readonly FarmSimulation _sim; private readonly CelebrationDirector _shows; private readonly RoofDirector? _roof; private readonly GameSettings _settings; private readonly Dictionary<string, Line> _lines = new(); private readonly List<Line> _shown = new(), _stack = new(); private string? _star;

    /// <summary>What to draw right now, the newest message first.</summary>
    public IReadOnlyList<Line> Shown => _shown;
    /// <summary>The message of the ostrich that has the fence, if it replaces the bubble of the show.</summary>
    public Line? OnFence { get; private set; }
    /// <summary>With chat history: everything said on the fence in this turn, the oldest first.</summary>
    public IReadOnlyList<Line> Stack => _stack;

    public ChatBubbles(EventBus bus, FarmSimulation sim, CelebrationDirector shows, GameSettings settings, RoofDirector? roof = null)
    {
        (_sim, _shows, _settings, _roof) = (sim, shows, settings, roof);
        bus.Subscribe<ViewerChatted>(e =>
        {
            var c = _settings.Chat; if (!c.Background && !c.Fence) return;
            // Commands are for programs, not for the audience.
            string raw = e.Text.TrimStart(); if (raw.StartsWith('!') || LurkCommand.Is(raw) || OwnerCommands.Is(raw)) { _lines.Remove(e.Viewer.UserId); return; }
            if (_sim.Get(e.Viewer.UserId) is not { } o) return; bool toMe = Mentions.Of(e, _settings.Twitch.OwnListed), up = o.Id == _shows.OnStage || o.Id == _roof?.Holder;
            // What is not meant for the streamer does not push aside what is.
            if (c.OnlyToMe && !toMe && !up) return; var said = Said.From(e.Parts, raw, c.Length, _settings.Events.Blocked, c.Emotes); if (said.Text == "") return;
            var line = _lines[o.Id] = new Line(o.Id, e.MessageId, said, _sim.Time, toMe); if (c.History && c.Fence && o.Id == _shows.OnStage) { Turn(); _stack.Add(line); }
        });
        // What a moderator removes must not stay on the stream.
        bus.Subscribe<ChatRemoved>(e => { bool Gone(Line l) => e is { MessageId: null, ViewerId: null } || l.ViewerId == e.ViewerId || l.MessageId == e.MessageId; foreach (var l in _lines.Values.Where(Gone).ToArray()) _lines.Remove(l.ViewerId); _stack.RemoveAll(Gone); });
        bus.Subscribe<ViewerBanned>(e => Drop(e.Viewer.UserId)); bus.Subscribe<OstrichRemoved>(e => Drop(e.ViewerId));
    }

    private void Drop(string id) { _lines.Remove(id); _stack.RemoveAll(l => l.ViewerId == id); }
    public void Clear() { _lines.Clear(); _stack.Clear(); }
    /// <summary>Each turn on the fence starts with an empty history.</summary>
    private void Turn() { if (_star != _shows.OnStage) { _star = _shows.OnStage; _stack.Clear(); } }

    /// <summary>Call after the simulation has ticked.</summary>
    public void Tick()
    {
        _shown.Clear(); OnFence = null; var c = _settings.Chat; Turn(); if (!c.History || !c.Fence) _stack.Clear(); else if (_stack.Count > c.HistoryLines) _stack.RemoveRange(0, _stack.Count - c.HistoryLines); if (_lines.Count == 0 && _stack.Count == 0) return; string? star = _shows.OnStage;
        foreach (var l in _lines.Values.ToArray())
            if (c.Stay == ChatStay.ForTime && _sim.Time - l.At > c.Seconds || _sim.Get(l.ViewerId) is not { Leaving: false, Abducted: false } o || o.Behavior.Current?.Definition.Id == FarmSimulation.Bed) _lines.Remove(l.ViewerId);
        foreach (var l in _lines.Values.OrderByDescending(l => l.At))
        {
            if (l.ViewerId == star)
            {
                // A subscriber's own message keeps its place. Everybody else on the fence can go on talking.
                if (_stack.Count == 0 && c.Fence && _shows.Now is { Event.Count: 0 } show && l.At >= show.OnStageAt - 1) { OnFence = l; _shown.Insert(0, l); }
            }
            else if (_shown.Count < c.MaxAtOnce && (c.Background && (!c.OnlyToMe || l.ToMe) || c.Fence && l.ViewerId == _roof?.Holder && _roof.OnTop)) _shown.Add(l);
        }
        _shown.InsertRange(0, Enumerable.Reverse(_stack));
    }
}
