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
            try { foreach (var lost in Current.Restore(saved)) GameLog.Warn("Settings", $"The saved settings for {lost} could not be read. The standard ones are used."); }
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
    public void Save()
    {
        _saveIn = -1; try { _db.SetSetting("app", JsonSerializer.Serialize(Current, Json.Options)); }
        // Whatever it is, it must never keep the farm from closing.
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException) { GameLog.Error("Settings", $"The settings could not be saved. {e.Message}"); }
    }

    // The simulation keeps a reference to Current, so sections are replaced inside the same object. All of them: a list by hand once forgot a new one.
    private void Copy(GameSettings s) => s.CopyTo(Current);
}
