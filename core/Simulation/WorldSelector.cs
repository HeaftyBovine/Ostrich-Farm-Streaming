using OstrichFarm.Core.Config;

namespace OstrichFarm.Core.Simulation;

/// <summary>
/// Chooses the world from the running programs. The program in front decides; when none of the listed ones is in
/// front (you are looking at OBS, for example), the last one stays in charge until it is closed.
/// </summary>
public sealed class WorldSelector(Func<WorldSettings> settings)
{
    private string? _active, _candidate, _override; private double _since;

    /// <summary>"C:\Games\Witcher3.EXE" and "witcher3" both become "witcher3".</summary>
    public static string Normalize(string program)
    {
        string s = program.Trim().Trim('"'); s = s[(s.LastIndexOfAny(['\\', '/']) + 1)..];
        return (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s[..^4] : s).ToLowerInvariant();
    }

    /// <summary>The program that is currently in charge, or null.</summary>
    public string? ActiveProgram => _active;

    /// <summary>The streamer picked a world by hand. It holds until a different program takes over or the current one closes.</summary>
    public void Choose(string world) { if (_active != null) _override = world; else settings().Current = world; }

    /// <param name="running">Normalised names of running programs.</param>
    /// <returns>The id of the world to show.</returns>
    public string Decide(IReadOnlySet<string> running, string? foreground, double now)
    {
        var s = settings();
        var rules = s.AutoSwitch ? s.Rules.Where(r => r.Enabled).Select(r => (Program: Normalize(r.Program), r.World)).Where(r => r.Program != "").ToList() : [];
        string? want = null;
        if (foreground != null && rules.Any(r => r.Program == foreground)) want = foreground;
        else if (_active != null && running.Contains(_active) && rules.Any(r => r.Program == _active)) want = _active;
        else want = rules.Where(r => running.Contains(r.Program)).Select(r => r.Program).FirstOrDefault();

        if (want != _active)
        {
            // Launchers and splash screens come and go: wait until the change has lasted a moment.
            if (want != _candidate) { _candidate = want; _since = now; }
            if (now - _since >= s.Delay) { _active = want; _override = null; }
        }
        else _candidate = want;
        if (_active == null) return s.Current;
        return _override ?? rules.Where(r => r.Program == _active).Select(r => r.World).FirstOrDefault() ?? s.Current;
    }
}
