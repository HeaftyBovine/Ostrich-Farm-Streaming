using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// Stands in for Twitch. It posts the same events the Twitch connection posts, so everything
/// behind the bus is exercised for real. Ids are prefixed "sim:" and can never collide with Twitch ids.
/// </summary>
public sealed partial class SimulatedAudience : Node
{
    private static readonly string[] First = ["Turbo", "Sir", "Captain", "Dizzy", "Salty", "Cosmic", "Lazy", "Fuzzy", "Pixel", "Grumpy", "Neon", "Sneaky", "Mellow", "Rusty", "Jolly", "Soggy", "Quantum", "Feral", "Toasty", "Wobbly"];
    private static readonly string[] Last = ["Noodle", "Beak", "Waffle", "Goblin", "Pigeon", "Biscuit", "Legs", "Pickle", "Badger", "Comet", "Turnip", "Moose", "Feather", "Bandit", "Muffin", "Kazoo"];
    private static readonly string[] Lines = ["hello!", "LUL", "nice", "what is that bird doing", "gg", "is that me?", "go go go", "good evening everyone", "??", "that was close"];

    private EventBus _bus = null!;
    private readonly Rng _rng = new((ulong)DateTime.Now.Ticks);
    private int _created, _raids;
    private double _nextLine;

    public int AudienceSize => _created;
    /// <summary>Random chat lines per minute from the simulated audience. 0 turns chatter off.</summary>
    public float ChatPerMinute { get; set; }

    public void Setup(EventBus bus) { _bus = bus; Name = "SimulatedAudience"; }

    public static ViewerRef Viewer(int i)
    {
        int n = First.Length * Last.Length, k = i * 137 % n;
        string name = First[k % First.Length] + Last[k / First.Length] + (i >= n ? $"{i / n + 1}" : "");
        return new ViewerRef($"sim:{i:0000}", name);
    }

    public ViewerRef Named(int i) => Viewer(i);
    public void AddViewers(int count) { for (int i = 0; i < count; i++) Say(Viewer(_created++), "hello!"); }
    public void ReturningViewers(int count) { _created = Math.Max(_created, count); for (int i = 0; i < count; i++) Say(Viewer(i), "I'm back"); }
    public void Say(ViewerRef v, string text) => _bus.Post(new ViewerChatted(Guid.NewGuid().ToString(), v, text, EventOrigin.Simulated) { Parts = Marked(text) });

    private static readonly Dictionary<string, string> Emotes = new() { ["Kappa"] = "25", ["LUL"] = "425618", ["PogChamp"] = "305954156", ["HeyGuys"] = "30259" };
    /// <summary>Marks emotes the way Twitch does. Null without any: an @ is found in the text.</summary>
    private static List<ChatPart>? Marked(string text) => !text.Split(' ').Any(Emotes.ContainsKey) ? null : System.Text.RegularExpressions.Regex.Split(text, "( )").Where(w => w != "").Select(w => new ChatPart(w) { Emote = Emotes.GetValueOrDefault(w) ?? "", Login = w.Length > 2 && w[0] == '@' ? w[1..] : "" }).ToList();

    public void SayAs(ViewerRef v, string text, ViewerRoles roles) => _bus.Post(new ViewerChatted(Guid.NewGuid().ToString(), v, text, EventOrigin.Simulated) { Roles = roles, Parts = Marked(text) });

    /// <summary>A raid by an invented channel. The raiders then say hello one after another, as real ones would.</summary>
    public void Raid(string raider, int viewers)
    {
        int n = ++_raids; long stamp = DateTime.Now.Ticks; raider = raider.Trim(); if (raider == "") raider = Last[_rng.Int(Last.Length)] + "TV" + n;
        _bus.Post(new RaidReceived($"sim:{stamp}", new ViewerRef("sim:named:" + raider.ToLowerInvariant(), raider), viewers, EventOrigin.Simulated));
        for (int i = 0; i < viewers; i++)
        {
            var v = new ViewerRef($"sim:raid:{stamp}:{i}", First[_rng.Int(First.Length)] + Last[_rng.Int(Last.Length)] + (10 + _rng.Int(90)));
            GetTree().CreateTimer(0.3 + i * 0.35).Timeout += () => Say(v, $"{raider} raid!");
        }
    }

    public void Subscribe(ViewerRef v, SubscriptionKind kind, int count, string message) => _bus.Post(new SubscriptionReceived("sim:" + Guid.NewGuid(), v, kind, count, message, EventOrigin.Simulated));

    public void Follow(ViewerRef v) => _bus.Post(new FollowReceived("sim:" + Guid.NewGuid(), v, EventOrigin.Simulated));
    public void Cheer(ViewerRef v, int bits, string message) { Say(v, message); _bus.Post(new CheerReceived("sim:" + Guid.NewGuid(), v, bits, message, EventOrigin.Simulated)); }

    public void Redeem(ViewerRef v, string rewardId, string input) => _bus.Post(new RewardRedeemed("sim:" + Guid.NewGuid(), v, rewardId, input, EventOrigin.Simulated));

    public override void _Process(double delta)
    {
        if (ChatPerMinute <= 0 || _created == 0 || (_nextLine -= delta) > 0) return;
        _nextLine = 60 / ChatPerMinute * _rng.Range(0.4f, 1.6f);
        Say(Viewer(_rng.Int(_created)), Lines[_rng.Int(Lines.Length)]);
    }
}
