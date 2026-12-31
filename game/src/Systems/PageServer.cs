using System;
using System.Collections.Generic;
using Godot;
using OstrichFarm.Core.Alerts;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// The addresses for OBS. They answer from the start of the program, also on the welcome screen, so a browser source that is loaded
/// before the farm opens finds its page and simply stays empty until then.
/// </summary>
public sealed class PageServer
{
    private readonly SettingsService _settings; private readonly Func<string, AlertServer.Asset?> _assets; private int _tried;
    public AlertServer? Server { get; private set; }
    /// <summary>Why the pages are not available. Empty when all is well.</summary>
    public string Problem { get; private set; } = "";
    /// <summary>Raised when another port was chosen.</summary>
    public event Action? Replaced;
    public Action Scope() { var c = Replaced; return () => Replaced = c; }

    public PageServer(SettingsService settings, Func<string, AlertServer.Asset?> assets) { (_settings, _assets) = (settings, assets); settings.Changed += Apply; Apply(); }

    private void Apply()
    {
        int port = _settings.Current.Alerts.Port; if (_tried == port) return; _tried = port; Server?.Dispose(); Server = null; Problem = "";
        try { Server = new AlertServer(port, _assets); }
        catch (System.Net.Sockets.SocketException e) { Problem = $"Port {port} is used by another program. Choose another number."; GameLog.Warn("Alerts", $"Port {port}: {e.Message}"); }
        Replaced?.Invoke();
    }

    /// <summary>The farm is closed: every page becomes empty and no files are shared any more.</summary>
    public void Rest()
    {
        if (Server is not { } s) return; s.Greeting = () => []; s.Share([]); s.Send("""{"type":"stop"}""");
        using var none = Image.CreateEmpty(16, 32, false, Image.Format.Rgb8); var jpg = none.SaveJpgToBuffer(0.9f); var data = new byte[8 + jpg.Length]; data[0] = data[2] = data[4] = 16; jpg.CopyTo(data, 8);
        foreach (var view in new[] { AlertServer.Farm, AlertServer.Bottom }) s.SendFrame(view, data);
    }
    public void Dispose() => Server?.Dispose();
}
