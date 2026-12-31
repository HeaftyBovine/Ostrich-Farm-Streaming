using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Simulation;

/// <summary>Chooses the sound for everybody who comes onto the farm. A crowd does not become a wall of noise: the sounds follow one another, and those that would come too late are left out.</summary>
public sealed class EntrySounds
{
    public const int MostWaiting = 4; public const double Apart = 0.9;
    private readonly GameSettings _settings; private readonly FarmSimulation _sim; private readonly NameplateService _plates; private readonly List<string> _new = new(); private readonly Queue<string> _line = new(); private double _next;
    /// <summary>Play this source now: "builtin:…", "jingle:…", a file or a link.</summary>
    public event Action<string>? Play;
    public EntrySounds(EventBus bus, FarmSimulation sim, NameplateService plates, GameSettings settings) { (_sim, _plates, _settings) = (sim, plates, settings); bus.Subscribe<OstrichSpawned>(e => { if (_new.Count < 50) _new.Add(e.ViewerId); }); }

    /// <summary>Which sound this ostrich has. Empty for none.</summary>
    public string SoundOf(Model.OstrichProfile p) => p.Appearance.EntrySound is { Length: > 0 } own ? own : _settings.Events.EntrySound switch { EntrySound.Same => _settings.Events.EntryFile, EntrySound.Own => Jingle.For(p.ViewerId), _ => "" };

    /// <summary>Call after the simulation has ticked. The plate is decided by the same chat message, so it is looked up here.</summary>
    public void Tick()
    {
        foreach (var id in _new) if (_settings.Events.EntrySound != EntrySound.Off && _line.Count < MostWaiting && _sim.Get(id) is { } o && (!_settings.Events.EntryOnlyPlates || _plates.Resolve(o.Profile.Plates) != null) && SoundOf(o.Profile) is { Length: > 0 } s) _line.Enqueue(s);
        _new.Clear(); if (_line.Count == 0 || _sim.Time < _next) return; _next = _sim.Time + Apart; Play?.Invoke(_line.Dequeue());
    }
    public void Clear() { _new.Clear(); _line.Clear(); }
}
