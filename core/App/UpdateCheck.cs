using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace OstrichFarm.Core.App;

public enum UpdateState { Off, Idle, Checking, Current, Available, Downloading, Ready }
/// <summary>A newer version. File is empty when the release has no installer that can be checked; the page is offered then.</summary>
public sealed record UpdateOffer(AppVersion Version, string Page, string File, string Url, long Size, string Sha256);

/// <summary>
/// Asks GitHub whether there is a newer version, and downloads it only when the person says so. A download counts only if it has
/// exactly the size and the SHA-256 that GitHub states for it. Nothing is ever started from here. All public members belong to the main thread.
/// </summary>
public sealed class UpdateCheck : IDisposable
{
    public const string Installer = "OstrichFarm-Setup-"; private const long Largest = 1L << 30;
    private readonly HttpClient _http; private readonly string _api, _folder, _repository; private readonly Func<bool> _wanted; private readonly Func<string> _skipped; private readonly Action<string> _log; private readonly bool _loopback;
    private double _next = 5; private CancellationTokenSource? _stop; private Task? _task; private Action? _done; private readonly object _gate = new(); private long _got;
    public AppVersion Current { get; } public UpdateState State { get; private set; } public UpdateOffer? Offer { get; private set; } public string Problem { get; private set; } = ""; public DateTimeOffset? Checked { get; private set; }
    /// <summary>The finished installer.</summary>
    public string Path { get; private set; } = "";
    public double Progress => Offer is { Size: > 0 } o ? Math.Clamp(Interlocked.Read(ref _got) / (double)o.Size, 0, 1) : 0;
    /// <summary>True while there is something to show without being asked.</summary>
    public bool Prompt => State is UpdateState.Downloading or UpdateState.Ready || State == UpdateState.Available && Offer!.Version.ToString() != _skipped();

    /// <param name="api">Only for tests on this computer.</param>
    public UpdateCheck(AppVersion current, string repository, string folder, Func<bool> wanted, Func<string> skipped, Action<string> log, HttpMessageHandler? handler = null, string? api = null)
    {
        (Current, _repository, _folder, _wanted, _skipped, _log) = (current, repository, folder, wanted, skipped, log); _api = api ?? "https://api.github.com"; _loopback = api != null && new Uri(api).IsLoopback; State = repository == "" ? UpdateState.Off : UpdateState.Idle;
        _http = new HttpClient(handler ?? new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10) }) { Timeout = Timeout.InfiniteTimeSpan }; _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OstrichFarm", current.ToString()));
    }

    /// <summary>Looks shortly after the start and then once a day, if that is wanted.</summary>
    public void Tick(double dt)
    {
        Action? done; lock (_gate) { done = _done; _done = null; } done?.Invoke(); if (State == UpdateState.Off || (_next -= dt) > 0) return; _next = 60; if (_wanted() && State is UpdateState.Idle or UpdateState.Current) Look();
    }

    public void Look()
    {
        if (State is UpdateState.Off or UpdateState.Checking or UpdateState.Downloading or UpdateState.Ready) return; State = UpdateState.Checking; Problem = ""; _next = 86400;
        Run(async stop =>
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop); limit.CancelAfter(TimeSpan.FromSeconds(20)); using var ask = new HttpRequestMessage(HttpMethod.Get, $"{_api}/repos/{_repository}/releases/latest"); ask.Headers.Accept.ParseAdd("application/vnd.github+json"); ask.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            using var got = await _http.SendAsync(ask, limit.Token).ConfigureAwait(false); if (got.StatusCode == HttpStatusCode.NotFound) return () => Found(null); got.EnsureSuccessStatusCode(); var offer = Read(await got.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false)); return () => Found(offer);
        }, "Could not look for updates.", UpdateState.Idle);
    }
    private void Found(UpdateOffer? o) { Checked = DateTimeOffset.UtcNow; bool newer = o != null && o.Version.CompareTo(Current) > 0; Offer = newer ? o : null; State = newer ? UpdateState.Available : UpdateState.Current; if (newer) { _log($"Version {o!.Version} is available."); if (File.Exists(Target(o))) Verify(o); } }

    /// <summary>What GitHub says about the newest release. Only its own download address and a stated SHA-256 are accepted.</summary>
    public UpdateOffer? Read(string json)
    {
        using var d = JsonDocument.Parse(json); var r = d.RootElement; string S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : ""; if (AppVersion.Parse(S(r, "tag_name")) is not { } v) return null; string page = $"https://github.com/{_repository}/releases/tag/{Uri.EscapeDataString(S(r, "tag_name"))}", name = $"{Installer}{v}.exe";
        if (r.TryGetProperty("assets", out var all) && all.ValueKind == JsonValueKind.Array) foreach (var a in all.EnumerateArray())
        {
            if (S(a, "name") != name) continue; string url = S(a, "browser_download_url"), sum = S(a, "digest"); long size = a.TryGetProperty("size", out var z) && z.TryGetInt64(out long n) ? n : 0; bool from = Uri.TryCreate(url, UriKind.Absolute, out var u) && (_loopback ? u.IsLoopback : u.Scheme == "https" && u.Host == "github.com" && u.AbsolutePath.StartsWith($"/{_repository}/releases/download/", StringComparison.OrdinalIgnoreCase));
            if (from && size is > 0 and <= Largest && sum.Length == 71 && sum.StartsWith("sha256:") && sum[7..].All(char.IsAsciiHexDigit)) return new(v, page, name, url, size, sum[7..].ToLowerInvariant());
        }
        return new(v, page, "", "", 0, "");
    }

    private string Target(UpdateOffer o) => System.IO.Path.Combine(_folder, o.File);
    private static async Task<bool> Right(string file, UpdateOffer o, CancellationToken stop) { if (new FileInfo(file).Length != o.Size) return false; await using var f = File.OpenRead(file); return Convert.ToHexString(await SHA256.HashDataAsync(f, stop).ConfigureAwait(false)).Equals(o.Sha256, StringComparison.OrdinalIgnoreCase); }
    /// <summary>An installer from an earlier evening is used again if it is still the right one.</summary>
    private void Verify(UpdateOffer o) { if (o.File == "") return; State = UpdateState.Downloading; Interlocked.Exchange(ref _got, o.Size); Run(async stop => { bool ok = await Right(Target(o), o, stop).ConfigureAwait(false); return () => { if (ok) { Path = Target(o); State = UpdateState.Ready; } else State = UpdateState.Available; }; }, "", UpdateState.Available); }

    /// <summary>Only ever called because somebody pressed Download.</summary>
    public void Download()
    {
        if (State != UpdateState.Available || Offer is not { File: not "" } o) return; State = UpdateState.Downloading; Problem = ""; Interlocked.Exchange(ref _got, 0);
        Run(async stop =>
        {
            Directory.CreateDirectory(_folder); foreach (var old in Directory.GetFiles(_folder, Installer + "*")) try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { } string part = Target(o) + ".part";
            using (var got = await _http.GetAsync(o.Url, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false))
            {
                got.EnsureSuccessStatusCode(); await using var from = await got.Content.ReadAsStreamAsync(stop).ConfigureAwait(false); await using var to = File.Create(part); var b = new byte[1 << 16]; long sum = 0; using var idle = CancellationTokenSource.CreateLinkedTokenSource(stop);
                while (true) { idle.CancelAfter(TimeSpan.FromSeconds(60)); int n = await from.ReadAsync(b, idle.Token).ConfigureAwait(false); if (n == 0) break; if ((sum += n) > o.Size) throw new IOException("the file is larger than announced"); await to.WriteAsync(b.AsMemory(0, n), stop).ConfigureAwait(false); Interlocked.Exchange(ref _got, sum); }
            }
            if (!await Right(part, o, stop).ConfigureAwait(false)) { File.Delete(part); throw new IOException("the file is not the one that was announced, so it was deleted"); } File.Move(part, Target(o), true); return () => { Path = Target(o); State = UpdateState.Ready; _log($"Version {o.Version} is downloaded."); };
        }, "The download did not work.", UpdateState.Available);
    }
    public void Cancel() { if (State == UpdateState.Downloading) _stop?.Cancel(); }

    private void Run(Func<CancellationToken, Task<Action>> work, string wrong, UpdateState back)
    {
        var stop = _stop = new CancellationTokenSource(); _task = Task.Run(async () =>
        {
            Action done; try { done = await work(stop.Token).ConfigureAwait(false); }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or JsonException or UnauthorizedAccessException or InvalidOperationException) { bool asked = stop.IsCancellationRequested; done = () => { State = back; Problem = asked || wrong == "" ? "" : $"{wrong} {(e is OperationCanceledException ? "There was no answer." : e is HttpRequestException ? "Is the internet connection working?" : char.ToUpper(e.Message[0]) + e.Message[1..].TrimEnd('.') + ".")}"; if (!asked) { _log($"{wrong} {e.Message}"); _next = 3600; } }; }
            lock (_gate) _done = done;
        });
    }
    public void Dispose() { _stop?.Cancel(); try { _task?.Wait(2000); } catch (AggregateException) { } _http.Dispose(); }
}
