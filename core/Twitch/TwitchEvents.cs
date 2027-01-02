using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Core.Twitch;

/// <summary>Turns EventSub notifications into the farm's own events. Pure: text in, events out.</summary>
public static class TwitchEvents
{
    private static string S(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    private static int I(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
    private static bool B(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
    private static JsonElement O(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) ? v : default;
    private static DateTimeOffset? When(JsonElement e, string n) => DateTimeOffset.TryParse(S(e, n), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;
    private static ViewerRef Who(JsonElement e, string prefix) { string name = S(e, prefix + "user_name"); return new ViewerRef(S(e, prefix + "user_id"), name != "" ? name : S(e, prefix + "user_login")); }

    public static ViewerRoles Roles(JsonElement badges)
    {
        var r = ViewerRoles.None; if (badges.ValueKind != JsonValueKind.Array) return r;
        foreach (var b in badges.EnumerateArray()) r |= S(b, "set_id") switch { "moderator" or "lead_moderator" => ViewerRoles.Moderator, "vip" => ViewerRoles.Vip, "broadcaster" => ViewerRoles.Broadcaster, _ => ViewerRoles.None };
        return r;
    }

    /// <summary>Twitch sends every message in pieces, so nothing has to be guessed from the text.</summary>
    private static List<ChatPart>? Parts(JsonElement message)
    {
        if (O(message, "fragments") is not { ValueKind: JsonValueKind.Array } f) return null;
        return f.EnumerateArray().Select(x => S(x, "type") switch { "emote" => new ChatPart(S(x, "text")) { Emote = S(O(x, "emote"), "id") }, "mention" => new ChatPart(S(x, "text")) { UserId = S(O(x, "mention"), "user_id"), Login = S(O(x, "mention"), "user_login") }, _ => new ChatPart(S(x, "text")) }).ToList();
    }

    /// <param name="id">The id of the EventSub message, used when the event has none of its own.</param>
    public static IEnumerable<IGameEvent> Translate(string type, string id, JsonElement e, TwitchSettings settings, RewardBook rewards)
    {
        switch (type)
        {
            case "channel.chat.message":
            {
                // In a shared chat the message may come from somebody else's viewer.
                string source = S(e, "source_broadcaster_user_id"); if (source != "" && source != S(e, "broadcaster_user_id") && !settings.SharedChat) yield break;
                string first = S(O(e, "message"), "text").TrimStart(); if (first.StartsWith('/') || first.StartsWith('!')) yield return new ChatCommand(S(e, "message_id"), Who(e, "chatter_"), S(e, "chatter_user_login"), first, EventOrigin.Twitch) { Parts = Parts(O(e, "message")) };
                if (settings.IgnoredChatters.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(S(e, "chatter_user_login"), StringComparer.OrdinalIgnoreCase)) yield break;
                var v = Who(e, "chatter_"); if (v.UserId == "") yield break;
                yield return new ViewerChatted(S(e, "message_id") is { Length: > 0 } m ? m : id, v, S(O(e, "message"), "text"), EventOrigin.Twitch) { Roles = Roles(O(e, "badges")), Parts = Parts(O(e, "message")) };
                if (I(O(e, "cheer"), "bits") is > 0 and var bits) yield return new CheerReceived(id, v, bits, S(O(e, "message"), "text"), EventOrigin.Twitch);
                break;
            }
            case "channel.chat.notification":
            {
                string notice = S(e, "notice_type"); var about = O(e, notice); int tier = int.TryParse(S(about, "sub_tier"), out var t) ? t / 1000 : 0;
                // An anonymous gift has no viewer, so there is no ostrich to send.
                if (B(e, "chatter_is_anonymous"))
                {
                    if (notice == "community_sub_gift" || notice == "sub_gift" && S(about, "community_gift_id") == "") yield return new AnonymousGift(id, Math.Max(1, I(about, "total")), tier, S(about, "recipient_user_name"), EventOrigin.Twitch); yield break;
                }
                var v = Who(e, "chatter_"); if (v.UserId == "") yield break; string text = S(O(e, "message"), "text"), key = S(e, "message_id") is { Length: > 0 } m ? m : id; string kind = S(e, "notice_type");
                SubscriptionReceived Sub(SubscriptionKind k, int n) => new(key, v, k, n, text, EventOrigin.Twitch) { Tier = tier, Prime = B(about, "is_prime"), Streak = I(about, "streak_months"), TotalGifts = I(about, "cumulative_total"), Parts = Parts(O(e, "message")), Recipient = notice == "sub_gift" ? S(about, "recipient_user_name") : "" };
                switch (kind)
                {
                    case "sub": yield return Sub(SubscriptionKind.New, 1); break;
                    case "resub": yield return Sub(SubscriptionKind.Resub, Math.Max(1, I(O(e, "resub"), "cumulative_months"))); break;
                    case "gift_paid_upgrade" or "prime_paid_upgrade": yield return Sub(SubscriptionKind.New, 1); break;
                    case "community_sub_gift": yield return Sub(SubscriptionKind.Gift, Math.Max(1, I(O(e, "community_sub_gift"), "total"))); break;
                    // Gifts to the community also arrive one by one for each recipient. The giver was already celebrated.
                    case "sub_gift": if (S(O(e, "sub_gift"), "community_gift_id") == "") yield return Sub(SubscriptionKind.Gift, 1); break;
                }
                break;
            }
            case "channel.follow":
                yield return new FollowReceived(id, Who(e, ""), EventOrigin.Twitch); break;
            case "channel.raid":
                yield return new RaidReceived(id, new ViewerRef(S(e, "from_broadcaster_user_id"), S(e, "from_broadcaster_user_name")), I(e, "viewers"), EventOrigin.Twitch); break;
            case "channel.ban":
                yield return new ViewerBanned(id, Who(e, ""), B(e, "is_permanent"), S(e, "reason"), EventOrigin.Twitch) { Until = B(e, "is_permanent") ? null : When(e, "ends_at") }; break;
            case "channel.chat.message_delete":
                if (S(e, "message_id") is { Length: > 0 } gone) yield return new ChatRemoved(gone, null); break;
            case "channel.chat.clear_user_messages":
                if (S(e, "target_user_id") is { Length: > 0 } hushed) yield return new ChatRemoved(null, hushed); break;
            case "channel.chat.clear":
                yield return new ChatRemoved(null, null); break;
            case "stream.online":
                yield return new StreamChanged(true, When(e, "started_at")); break;
            case "stream.offline":
                yield return new StreamChanged(false, null); break;
            case "channel.unban":
                yield return new ViewerUnbanned(Who(e, "")); break;
            case "channel.channel_points_custom_reward_redemption.add":
                if (Redemption(e, rewards) is { } red) yield return red;
                else if (S(e, "id") != "" && Who(e, "") is { UserId.Length: > 0 } fan) yield return new OtherRewardRedeemed(S(e, "id"), fan, S(O(e, "reward"), "title"), S(e, "user_input"), EventOrigin.Twitch);
                break;
        }
    }

    /// <summary>Null when the reward is not one of ours: it belongs to the streamer or another program.</summary>
    public static RewardRedeemed? Redemption(JsonElement e, RewardBook rewards) => rewards.ByTwitchId(S(O(e, "reward"), "id")) is { } r && S(e, "id") != "" ? new RewardRedeemed(S(e, "id"), Who(e, ""), r.Id, S(e, "user_input"), EventOrigin.Twitch) : null;
}
