using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Twitch;

public enum LiveState { Unknown, SignedOut, Offline, Live }
/// <summary>What Twitch says about the channel.</summary>
public sealed record LiveInfo(bool Live, DateTimeOffset? Started = null, string Title = "", string Game = "", int Viewers = 0);

/// <summary>
/// Knows whether the channel is live. It asks Twitch every few minutes and also listens to the live connection. A failed question is
/// never taken for an answer, and an end is confirmed once, so a hiccup on the way does not empty the farm.
/// </summary>
public sealed class StreamWatch
{
    /// <summary>Seconds between the first sign of an end and the second look.</summary>
    public const double ConfirmAfter = 20;
    // Twitch's list of streams may still show a stream for some minutes after it has ended.
    private static readonly TimeSpan Lag = TimeSpan.FromMinutes(6);
    private readonly Func<CancellationToken, Task<LiveInfo>> _ask; private readonly Func<bool> _signedIn; private readonly Func<double> _minutes; private readonly Func<DateTimeOffset> _clock;
    private Task<LiveInfo>? _asking; private CancellationTokenSource? _stop; private double _next, _confirm = -1; private bool _again; private DateTimeOffset? _offlineEvent;

    public LiveState State { get; private set; }
    public LiveInfo? Info { get; private set; }
    /// <summary>When Twitch last answered.</summary>
    public DateTimeOffset? Checked { get; private set; }
    public bool Checking => _asking != null;
    /// <summary>The channel seems to have gone offline, and a second look is on its way.</summary>
    public bool Confirming => _confirm >= 0;
    public double NextIn => Math.Max(0, Confirming ? _confirm : _next);
    /// <summary>Why there is no answer. Empty when all is well.</summary>
    public string Problem { get; private set; } = "";
    /// <summary>Raised once when a stream is first seen, and once when its end is certain.</summary>
    public event Action<LiveInfo>? WentLive; public event Action? Ended;

    public StreamWatch(EventBus bus, Func<CancellationToken, Task<LiveInfo>> ask, Func<bool> signedIn, Func<double> minutes, Func<DateTimeOffset>? clock = null)
    {
        (_ask, _signedIn, _minutes, _clock) = (ask, signedIn, minutes, clock ?? (() => DateTimeOffset.UtcNow));
        bus.Subscribe<StreamChanged>(e =>
        {
            if (e.Live) { _offlineEvent = null; _confirm = -1; Answer(new LiveInfo(true, e.Started ?? _clock(), Info?.Title ?? "", Info?.Game ?? "", 0)); Refresh(); }
            else if (State == LiveState.Live) { _offlineEvent = _clock(); if (_confirm < 0) _confirm = ConfirmAfter; }
        });
    }

    /// <summary>Asks now. Pressing the button many times asks only once more.</summary>
    public void Refresh() { if (_asking != null) _again = true; else _next = 0; }
    public void Dispose() { _stop?.Cancel(); _asking = null; }

    public void Tick(double dt)
    {
        if (!_signedIn())
        {
            // The answer belongs to an account that is gone. A running session is left alone: signing out is not the end of a stream.
            if (State != LiveState.SignedOut) { State = LiveState.SignedOut; Info = null; Checked = null; _confirm = -1; } Problem = ""; _next = 0; return;
        }
        if (State == LiveState.SignedOut) State = LiveState.Unknown;
        if (_asking is { IsCompleted: true } done)
        {
            _asking = null; _next = Math.Clamp(_minutes(), 1, 10) * 60; if (_again) { _again = false; _next = 0; }
            if (done.IsCompletedSuccessfully) { Problem = ""; Checked = _clock(); Answer(done.Result); }
            else { Problem = done.Exception?.InnerException is TwitchException e ? e.Message : "Twitch could not be reached."; _next = Math.Min(_next, 30); if (_confirm >= 0) _confirm = ConfirmAfter; }
        }
        _next -= dt; if (_confirm > 0) _confirm = Math.Max(0, _confirm - dt);
        if (_asking == null && (Confirming ? _confirm <= 0 : _next <= 0)) { _stop?.Dispose(); _stop = new CancellationTokenSource(TimeSpan.FromSeconds(25)); var ct = _stop.Token; _asking = Task.Run(() => _ask(ct), ct); }
    }

    private void Answer(LiveInfo i)
    {
        // Still in the list although Twitch has just announced its end.
        if (i.Live && _offlineEvent is { } ended) { if (_clock() - ended < Lag && (i.Started ?? DateTimeOffset.MinValue) <= ended) i = new LiveInfo(false); else _offlineEvent = null; }
        if (i.Live) { bool first = State != LiveState.Live; _confirm = -1; Info = i; State = LiveState.Live; if (first) WentLive?.Invoke(i); return; }
        if (State == LiveState.Live && _confirm < 0) { _confirm = ConfirmAfter; return; }
        bool was = State == LiveState.Live; _confirm = -1; State = LiveState.Offline; Info = i; if (was) Ended?.Invoke();
    }
}
