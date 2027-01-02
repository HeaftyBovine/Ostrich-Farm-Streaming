using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Events;

public enum EventOrigin { Twitch, Simulated, Administrator }

/// <summary>A chatter. UserId is the permanent key; DisplayName may change at any time.</summary>
public readonly record struct ViewerRef(string UserId, string DisplayName)
{
    /// <summary>Names come from outside. Broken or invisible characters in one could even bring the text drawing down, so they never get any further than this.</summary>
    public string DisplayName { get; init; } = Simulation.SpeechText.Clean(DisplayName, 50, "") is { Length: > 0 } name ? name : Simulation.SpeechText.Clean(UserId, 50, "");
}

// Inbound: raised by an event source (simulator today, Twitch EventSub in Phase 2).
public sealed record ViewerChatted(string MessageId, ViewerRef Viewer, string Text, EventOrigin Origin) : IGameEvent
{
    /// <summary>From the chat badges on the message. Null when unknown.</summary>
    public ViewerRoles? Roles { get; init; }
    /// <summary>The message in pieces, with its emotes and mentions. Null when only the text is known.</summary>
    public IReadOnlyList<Simulation.ChatPart>? Parts { get; init; }
}
/// <summary>A message that begins like a command, from anybody, also from accounts without an ostrich. Login is the account name as Twitch states it.</summary>
public sealed record ChatCommand(string MessageId, ViewerRef Viewer, string Login, string Text, EventOrigin Origin) : IGameEvent { public IReadOnlyList<Simulation.ChatPart>? Parts { get; init; } }
/// <summary>What became of a command of the streamer.</summary>
public sealed record CommandDone(string By, string Text, bool Ok) : IGameEvent;
/// <summary>An incoming raid. Twitch reports the raider and a head count, not the names of the others.</summary>
public sealed record RaidReceived(string RaidId, ViewerRef Raider, int Viewers, EventOrigin Origin) : IGameEvent;
public enum SubscriptionKind { New, Resub, Gift }
/// <summary>Someone subscribed, resubscribed or gave subscriptions. Count: months for a resub, number of gifts for a gift.</summary>
public sealed record SubscriptionReceived(string EventId, ViewerRef Viewer, SubscriptionKind Kind, int Count, string? Message, EventOrigin Origin) : IGameEvent
{
    /// <summary>1 to 3, or 0 when unknown.</summary>
    public int Tier { get; init; } public bool Prime { get; init; }
    /// <summary>Months in a row, 0 when the viewer keeps it to themselves.</summary>
    public int Streak { get; init; }
    /// <summary>All gifts this viewer ever gave here, 0 when unknown. Recipient: for a single gift.</summary>
    public int TotalGifts { get; init; } public string Recipient { get; init; } = "";
    public IReadOnlyList<Simulation.ChatPart>? Parts { get; init; }
}
/// <summary>Gifts from somebody who does not want to be named. There is no ostrich to celebrate.</summary>
public sealed record AnonymousGift(string EventId, int Count, int Tier, string Recipient, EventOrigin Origin) : IGameEvent;
public sealed record FollowReceived(string EventId, ViewerRef Viewer, EventOrigin Origin) : IGameEvent;
/// <summary>A chat message with bits. The message itself also arrives as ViewerChatted.</summary>
public sealed record CheerReceived(string EventId, ViewerRef Viewer, int Bits, string Message, EventOrigin Origin) : IGameEvent;
/// <summary>Viewers known to be in chat already (Twitch Get Chatters, Phase 2). They are never mistaken for raiders.</summary>
public sealed record ViewersPresent(IReadOnlyCollection<string> UserIds) : IGameEvent;

/// <summary>A channel point redemption. RewardId is the id from cosmetics.json, not Twitch's own.</summary>
public sealed record RewardRedeemed(string RedemptionId, ViewerRef Viewer, string RewardId, string? Input, EventOrigin Origin) : IGameEvent;

/// <summary>A ban, or a timeout when Permanent is false.</summary>
public sealed record ViewerBanned(string EventId, ViewerRef Viewer, bool Permanent, string Reason, EventOrigin Origin) : IGameEvent
{
    /// <summary>When a timeout ends. Null for a ban, or when unknown.</summary>
    public DateTimeOffset? Until { get; init; }
}
public sealed record ViewerUnbanned(ViewerRef Viewer) : IGameEvent;

/// <summary>A moderator removed a message, or everything a viewer wrote. Both null: the whole chat was cleared.</summary>
public sealed record ChatRemoved(string? MessageId, string? ViewerId) : IGameEvent;
/// <summary>A redemption of a reward the streamer made on Twitch. The farm only shows an alert for it and never answers it.</summary>
public sealed record OtherRewardRedeemed(string RedemptionId, ViewerRef Viewer, string Title, string Input, EventOrigin Origin) : IGameEvent;
/// <summary>The channel went live or stopped, as Twitch reports it at that moment.</summary>
public sealed record StreamChanged(bool Live, DateTimeOffset? Started) : IGameEvent;
/// <summary>The account that is signed in with Twitch.</summary>
public sealed record AccountKnown(string Login) : IGameEvent;
/// <summary>A new session: everyone was sent home and only comes back by chatting.</summary>
public sealed record SessionReset(int Left) : IGameEvent;

/// <summary>A reward now exists on Twitch under this id.</summary>
public sealed record RewardLinked(string RewardId, string TwitchId) : IGameEvent;

// Outbound: raised by the simulation.
public sealed record OstrichAbducted(string ViewerId, string DisplayName) : IGameEvent;
/// <summary>Tells the Twitch adapter whether to fulfil a redemption or cancel it, which refunds the points.</summary>
public sealed record RewardResolved(string RedemptionId, string RewardId, ViewerRef Viewer, bool Accepted, string? ItemId, string Message) : IGameEvent;
/// <summary>A subscriber's ostrich sets off, reaches its stage, and is done.</summary>
public sealed record CelebrationStarted(string EventId, string ViewerId) : IGameEvent;
public sealed record CelebrationOnStage(string EventId, string ViewerId, string DisplayName, SubscriptionKind Kind, string Title, string Message) : IGameEvent { /** <summary>The message with its emotes.</summary> */ public Simulation.Said Said { get; init; } = Simulation.Said.Nothing; }
public sealed record CelebrationEnded(string EventId, string ViewerId) : IGameEvent;
/// <summary>An ostrich has reached the top of the barn.</summary>
public sealed record RoofReached(string ViewerId, string DisplayName) : IGameEvent;
public sealed record RaidStarted(string RaidId, string RaiderName, int Viewers, string PlateId, string PlateName) : IGameEvent;
/// <summary>The farm now has another look. Reason is empty when the streamer chose it.</summary>
public sealed record WorldChanged(string WorldId, string Name, string Reason) : IGameEvent;
public sealed record OstrichSpawned(string ViewerId, string DisplayName, bool IsNew) : IGameEvent;
public sealed record OstrichLeft(string ViewerId, string DisplayName, string Reason) : IGameEvent;
public sealed record OstrichRemoved(string ViewerId) : IGameEvent;
/// <summary>An aggressive ostrich has pushed another one out of its way.</summary>
public sealed record OstrichShoved(string By, string ByName, string Id, string Name) : IGameEvent;
/// <summary>Two chatters have talked so much that they reached the next level.</summary>
public sealed record FriendshipGrew(string A, string NameA, string B, string NameB, string Level) : IGameEvent;
public sealed record SpawnDeferred(string ViewerId, string DisplayName, string Reason) : IGameEvent;
public sealed record BehaviorChanged(string ViewerId, string DisplayName, string BehaviorId, BehaviorPriority Priority, string Reason) : IGameEvent;
public sealed record NavigationRecovered(string ViewerId, string DisplayName, string Method) : IGameEvent;
