using System;
using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Persistence;

namespace OstrichFarm.Game.Systems;

/// <summary>Holds the live settings object, validates every change and saves it. Consumers react to Changed.</summary>
public sealed class SettingsService
{
    private readonly Database _db;
    private readonly string _defaults;
    private double _saveIn = -1;
    public GameSettings Current { get; }
    public event Action? Changed;
    /// <summary>Remembers who listens now. The result removes everybody who came later.</summary>
    public Action Scope() { var c = Changed; return () => Changed = c; }

    public SettingsService(Database db, string defaultsJson)
    {
        _db = db; _defaults = defaultsJson;
        Current = Json.Parse<GameSettings>(defaultsJson, "settings.default.json");
        if (db.GetSetting("app") is { } saved)
        {
            try { Copy(Json.Parse<GameSettings>(saved, "saved settings")); }
            catch (ConfigException e) { GameLog.Warn("Settings", $"Saved settings could not be read, using defaults. {e.Message}"); }
        }
        foreach (var f in Current.Normalize()) GameLog.Warn("Settings", $"{f} was out of range and has been corrected.");
    }

    public void Change(Action<GameSettings> edit)
    {
        edit(Current);
        Current.Normalize();
        _saveIn = 0.5; // a dragged slider produces one write, not hundreds
        Changed?.Invoke();
    }

    /// <summary>Back to the defaults. Lists the streamer typed in are kept.</summary>
    public void Reset() { var fresh = Json.Parse<GameSettings>(_defaults, "settings.default.json"); fresh.Worlds.Rules = Current.Worlds.Rules; fresh.Activity = Current.Activity; fresh.Hotkeys = Current.Hotkeys; fresh.Layout = Current.Layout; fresh.Updates = Current.Updates; fresh.Twitch = Current.Twitch; fresh.Overlay.Active = Current.Overlay.Active; fresh.Broadcast.WasOpen = Current.Broadcast.WasOpen; fresh.Alerts.WasOpen = Current.Alerts.WasOpen; fresh.Events.BlockedWords = Current.Events.BlockedWords; Copy(fresh); Change(_ => { }); }

    public void Tick(double dt) { if (_saveIn > 0 && (_saveIn -= dt) <= 0) Save(); }
    public void Save() { _saveIn = -1; _db.SetSetting("app", JsonSerializer.Serialize(Current, Json.Options)); }

    // The simulation keeps a reference to Current, so sections are replaced inside the same object.
    private void Copy(GameSettings s)
    {
        Current.Graphics = s.Graphics; Current.Alerts = s.Alerts; Current.Sources = s.Sources; Current.Layout = s.Layout; Current.Overlay = s.Overlay; Current.Broadcast = s.Broadcast; Current.Population = s.Population; Current.Performance = s.Performance;
        Current.Nameplates = s.Nameplates; Current.Storage = s.Storage; Current.Camera = s.Camera; Current.Events = s.Events; Current.Worlds = s.Worlds;
        Current.Fonts = s.Fonts; Current.Activity = s.Activity; Current.Hotkeys = s.Hotkeys; Current.Vehicle = s.Vehicle; Current.Twitch = s.Twitch; Current.Roof = s.Roof; Current.Chat = s.Chat; Current.Session = s.Session; Current.Updates = s.Updates;
    }
}
