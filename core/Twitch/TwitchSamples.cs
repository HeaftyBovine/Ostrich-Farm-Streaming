using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Twitch;

/// <summary>
/// Invented events in exactly the form in which Twitch sends them. They take the same way as real ones, so a test in the app checks
/// everything except the connection itself. The user id begins with "sim:", so nothing is ever sent back to Twitch for it.
/// </summary>
public static class TwitchSamples
{
    public static readonly (string Id, string Name)[] All = [("chat", "Chat message"), ("lurk", "!lurk"), ("follow", "Follow"), ("sub", "Subscription"), ("resub", "Resub"), ("gift", "Gift subs"), ("anonymous", "Anonymous gift"), ("cheer", "Cheer"), ("raid", "Raid"), ("redeem", "One of your farm rewards"), ("other", "A reward you made on Twitch"), ("timeout", "Timeout for one minute"), ("ban", "Ban"), ("unban", "Ban lifted")];

    /// <summary>Type and content of the notification.</summary>
    public static (string Type, JsonElement Event)? Of(string id, ViewerRef v, string text, string? twitchReward, int number = 0)
    {
        string key = "sim:" + Guid.NewGuid().ToString("N"), login = v.DisplayName.ToLowerInvariant(); object none = new { };
        object Chat(string words, int bits = 0) => new { broadcaster_user_id = "sim:me", broadcaster_user_login = "me", broadcaster_user_name = "Me", chatter_user_id = v.UserId, chatter_user_login = login, chatter_user_name = v.DisplayName, message_id = key, message = new { text = words, fragments = Array.Empty<object>() }, color = "", badges = Array.Empty<object>(), message_type = "text", cheer = bits > 0 ? new { bits } : null, reply = (object?)null };
        Dictionary<string, object?> Notice(string kind, object detail, bool anonymous = false) => new() { ["broadcaster_user_id"] = "sim:me", ["chatter_user_id"] = anonymous ? "274598607" : v.UserId, ["chatter_user_login"] = login, ["chatter_user_name"] = v.DisplayName, ["chatter_is_anonymous"] = anonymous, ["message_id"] = key, ["system_message"] = "", ["message"] = new { text = kind is "sub" or "resub" ? text : "", fragments = Array.Empty<object>() }, ["notice_type"] = kind, [kind] = detail };
        object Redeem(string reward, string title) => new { id = key, broadcaster_user_id = "sim:me", user_id = v.UserId, user_login = login, user_name = v.DisplayName, user_input = text, status = "unfulfilled", reward = new { id = reward, title, cost = 100, prompt = "" }, redeemed_at = DateTimeOffset.UtcNow.ToString("O") };
        object Ban(bool forever) => new { user_id = v.UserId, user_login = login, user_name = v.DisplayName, broadcaster_user_id = "sim:me", moderator_user_id = "sim:me", reason = "test", banned_at = DateTimeOffset.UtcNow.ToString("O"), ends_at = forever ? null : DateTimeOffset.UtcNow.AddMinutes(1).ToString("O"), is_permanent = forever };
        (string, object)? e = id switch
        {
            "chat" => ("channel.chat.message", Chat(text == "" ? "Hello farm!" : text)), "lurk" => ("channel.chat.message", Chat("!Lurk")), "cheer" => ("channel.chat.message", Chat(text, Math.Max(1, number))),
            "follow" => ("channel.follow", new { user_id = v.UserId, user_login = login, user_name = v.DisplayName, broadcaster_user_id = "sim:me", followed_at = DateTimeOffset.UtcNow.ToString("O") }),
            "sub" => ("channel.chat.notification", Notice("sub", new { sub_tier = "1000", is_prime = false, duration_months = 1 })), "resub" => ("channel.chat.notification", Notice("resub", new { cumulative_months = Math.Max(2, number), duration_months = 1, streak_months = 3, sub_tier = "1000", is_prime = false, is_gift = false })),
            "gift" => ("channel.chat.notification", Notice("community_sub_gift", new { id = key, total = Math.Max(1, number), sub_tier = "1000", cumulative_total = Math.Max(1, number) + 5 })), "anonymous" => ("channel.chat.notification", Notice("community_sub_gift", new { id = key, total = Math.Max(1, number), sub_tier = "1000", cumulative_total = (int?)null }, true)),
            "raid" => ("channel.raid", new { from_broadcaster_user_id = v.UserId, from_broadcaster_user_login = login, from_broadcaster_user_name = v.DisplayName, to_broadcaster_user_id = "sim:me", viewers = Math.Max(1, number) }),
            "redeem" when twitchReward != null => ("channel.channel_points_custom_reward_redemption.add", Redeem(twitchReward, "")), "other" => ("channel.channel_points_custom_reward_redemption.add", Redeem("sim:other", "Hydrate")),
            "timeout" => ("channel.ban", Ban(false)), "ban" => ("channel.ban", Ban(true)), "unban" => ("channel.unban", new { user_id = v.UserId, user_login = login, user_name = v.DisplayName, broadcaster_user_id = "sim:me" }), _ => null,
        };
        return e is { } x ? (x.Item1, JsonSerializer.SerializeToElement(x.Item2)) : null;
    }

    /// <summary>Sends a sample on its way. False when the kind is unknown or a farm reward is missing.</summary>
    public static bool Post(EventBus bus, string id, ViewerRef v, string text, int number, TwitchSettings settings, RewardBook rewards, Reward? reward = null)
    {
        // A reward that is not on Twitch yet gets an address for the length of this test only.
        if (id == "redeem") { if (reward == null) return false; bus.Post(new RewardRedeemed("sim:" + Guid.NewGuid().ToString("N"), v, reward.Id, text, EventOrigin.Simulated)); return true; }
        if (Of(id, v, text, null, number) is not { } s) return false; bool any = false; foreach (var e in TwitchEvents.Translate(s.Type, "sim:" + Guid.NewGuid().ToString("N"), s.Event, settings, rewards)) { bus.Post(e); any = true; } return any;
    }
}
