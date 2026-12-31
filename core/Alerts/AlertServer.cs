using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace OstrichFarm.Core.Alerts;

/// <summary>A window or OBS source that shows the page.</summary>
public sealed class AlertScreenClient(int id, bool obs, string view) { public int Id { get; } = id; public bool Obs { get; } = obs;
    /// <summary>What it shows: "overlays", "farm" or "bottom".</summary>
    public string View { get; } = view; internal int Flying; 
    internal readonly Channel<(byte[] Data, bool Text)> Out = Channel.CreateBounded<(byte[], bool)>(new BoundedChannelOptions(256) { SingleReader = true }); internal volatile bool Drawing; }

/// <summary>
/// A tiny web server for the events page. It listens on this computer only, serves only what it was given, and
/// answers only requests that were addressed to it, so other web pages cannot talk to it.
/// </summary>
public sealed class AlertServer : IDisposable
{
    public sealed record Asset(byte[] Data, string Type);
    private const string Csp = "default-src 'self'; script-src 'self' https://www.youtube.com; frame-src https://www.youtube.com https://www.youtube-nocookie.com; media-src 'self' https: http:; img-src 'self' https: http: data: blob:; style-src 'self' 'unsafe-inline'; font-src 'self'; connect-src 'self' ws://localhost:* ws://127.0.0.1:*; frame-ancestors 'none'; base-uri 'none'";
    private readonly List<TcpListener> _listeners = new(); private readonly CancellationTokenSource _stop = new(); private readonly ConcurrentDictionary<int, AlertScreenClient> _clients = new(); private int _ids; private volatile int _speaker;
    private readonly Func<string, Asset?> _assets; private volatile Dictionary<string, string> _files = new();
    public int Port { get; }
    /// <summary>Everything a new screen has to know. Called on a background thread.</summary>
    public Func<IEnumerable<string>> Greeting { get; set; } = () => [];
    /// <summary>Raised on a background thread: kind, alert id, text.</summary>
    public event Action<string, int, string>? Reported; public event Action? ScreensChanged;
    /// <summary>Screens that show alerts.</summary>
    public IReadOnlyCollection<AlertScreenClient> Screens => Watching(Overlays);
    public const string Overlays = "overlays", Farm = "farm", Bottom = "bottom";
    public AlertScreenClient[] Watching(string view) => [.. _clients.Values.Where(c => c.View == view)];

    public AlertServer(int port, Func<string, Asset?> assets)
    {
        _assets = assets; var v4 = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true }; v4.Start(); Port = ((IPEndPoint)v4.LocalEndpoint).Port; _listeners.Add(v4);
        // Browsers may try the newer kind of address for "localhost" first.
        try { var v6 = new TcpListener(IPAddress.IPv6Loopback, Port) { ExclusiveAddressUse = true }; v6.Start(); _listeners.Add(v6); } catch (SocketException) { }
        foreach (var l in _listeners) _ = Task.Run(() => Accept(l));
    }

    /// <summary>Makes a file on this computer available and returns its address. Files outside this list cannot be read.</summary>
    public static string Key(string path) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..24].ToLowerInvariant() + Path.GetExtension(path).ToLowerInvariant();
    public void Share(IEnumerable<string> paths) => _files = paths.Distinct().ToDictionary(Key);

    private async Task Accept(TcpListener l) { while (!_stop.IsCancellationRequested) { try { var c = await l.AcceptTcpClientAsync(_stop.Token); _ = Task.Run(() => Serve(c)); } catch (Exception) when (_stop.IsCancellationRequested) { return; } catch (SocketException) { } } }

    private async Task Serve(TcpClient tcp)
    {
        using (tcp)
        {
            try
            {
                tcp.NoDelay = true; var s = tcp.GetStream();
                while (!_stop.IsCancellationRequested)
                {
                    if (await Head(s) is not { } r) return;
                    string host = r.Headers.GetValueOrDefault("host", ""); if (host != $"localhost:{Port}" && host != $"127.0.0.1:{Port}" && host != $"[::1]:{Port}") { await Plain(s, 403, "Not for you."); return; }
                    if (r.Path == "/live") { await Live(s, r, host); return; }
                    if (r.Method is not ("GET" or "HEAD")) { await Plain(s, 405, "Only reading is possible."); return; }
                    if (r.Path.StartsWith("/media/")) { if (_files.TryGetValue(r.Path[7..], out var file) && File.Exists(file)) { if (!await Media(s, r, file)) return; } else await Plain(s, 404, "Not found"); continue; }
                    if (_assets(r.Path) is { } a) { await Write(s, 200, a.Type, a.Data.Length, "Cache-Control: no-cache\r\n"); if (r.Method == "GET") await s.WriteAsync(a.Data, _stop.Token); } else await Plain(s, 404, "Not found");
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or WebSocketException or ObjectDisposedException or FormatException or UnauthorizedAccessException) { /* the browser went away */ }
        }
    }

    private sealed record Request(string Method, string Path, string Query, Dictionary<string, string> Headers);
    private async Task<Request?> Head(NetworkStream s)
    {
        var b = new byte[8192]; int n = 0; using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token); limit.CancelAfter(TimeSpan.FromMinutes(2));
        while (n < b.Length)
        {
            // Byte by byte near the end would be slow; requests here have no body, so nothing after the head is lost.
            int k = await s.ReadAsync(b.AsMemory(n), limit.Token); if (k == 0) return null; n += k; if (b.AsSpan(0, n).IndexOf("\r\n\r\n"u8) >= 0) break;
        }
        if (b.AsSpan(0, n).IndexOf("\r\n\r\n"u8) < 0) return null;
        var lines = Encoding.ASCII.GetString(b, 0, n).Split("\r\n"); var first = lines[0].Split(' '); if (first.Length != 3) return null; var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var l in lines.Skip(1)) if (l.IndexOf(':') is > 0 and var i) h[l[..i]] = l[(i + 1)..].Trim();
        var parts = first[1].Split('?', 2); return new(first[0], Uri.UnescapeDataString(parts[0]), parts.Length > 1 ? parts[1] : "", h);
    }

    private static string Reason(int code) => code switch { 200 => "OK", 206 => "Partial Content", 403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed", 416 => "Range Not Satisfiable", _ => "OK" };
    private Task Write(NetworkStream s, int code, string type, long length, string extra = "") => s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {Reason(code)}\r\nContent-Type: {type}\r\nContent-Length: {length}\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: strict-origin-when-cross-origin\r\nContent-Security-Policy: {Csp}\r\n{extra}\r\n"), _stop.Token).AsTask();
    /// <summary>After a refusal the connection ends. The browser has to know, or it would send its next request into a closed one.</summary>
    private async Task Plain(NetworkStream s, int code, string text) { var b = Encoding.UTF8.GetBytes(text); await Write(s, code, "text/plain; charset=utf-8", b.Length, code is 403 or 405 ? "Connection: close\r\n" : ""); await s.WriteAsync(b, _stop.Token); }

    private static string TypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch { ".mp4" or ".m4v" or ".mov" => "video/mp4", ".webm" => "video/webm", ".ogv" => "video/ogg", ".mp3" => "audio/mpeg", ".ogg" or ".oga" or ".opus" => "audio/ogg", ".wav" => "audio/wav", ".m4a" => "audio/mp4", ".aac" => "audio/aac", ".flac" => "audio/flac", ".gif" => "image/gif", ".png" or ".apng" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".webp" => "image/webp", ".svg" => "image/svg+xml", _ => "application/octet-stream" };

    /// <summary>Sends a file, or the part of it a player asks for when it jumps to a later moment.</summary>
    private async Task<bool> Media(NetworkStream s, Request r, string path)
    {
        await using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, true); long size = f.Length, from = 0, to = size - 1; bool part = false;
        if (r.Headers.TryGetValue("range", out var range) && range.StartsWith("bytes=") && !range.Contains(','))
        {
            var p = range[6..].Split('-', 2); if (p.Length == 2) { bool a = long.TryParse(p[0], out var x), b = long.TryParse(p[1], out var y); if (a) { from = x; if (b) to = Math.Min(to, y); part = true; } else if (b) { from = Math.Max(0, size - y); part = true; } }
            if (part && (from > to || from < 0)) { await Write(s, 416, "text/plain", 0, $"Content-Range: bytes */{size}\r\n"); return true; }
        }
        await Write(s, part ? 206 : 200, TypeOf(path), to - from + 1, "Accept-Ranges: bytes\r\n" + (part ? $"Content-Range: bytes {from}-{to}/{size}\r\n" : "")); if (r.Method == "HEAD") return true;
        f.Position = from; var buffer = new byte[65536]; for (long left = to - from + 1; left > 0;) { int k = await f.ReadAsync(buffer.AsMemory(0, (int)Math.Min(left, buffer.Length)), _stop.Token); if (k == 0) return false; await s.WriteAsync(buffer.AsMemory(0, k), _stop.Token); left -= k; } return true;
    }

    // ---- Live connection -------------------------------------------------------------------------

    private async Task Live(NetworkStream s, Request r, string host)
    {
        // Another website may open connections to this computer, but it cannot hide where it comes from.
        if (r.Headers.GetValueOrDefault("origin") != "http://" + host || !r.Headers.TryGetValue("sec-websocket-key", out var key)) { await Plain(s, 403, "Not for you."); return; }
        string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"))); await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), _stop.Token);
        using var ws = WebSocket.CreateFromStream(s, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(15) }); var c = new AlertScreenClient(Interlocked.Increment(ref _ids), r.Query.Split('&').Contains("obs=1"), r.Query.Split('&').FirstOrDefault(p => p.StartsWith("view=")) is { } v && (v[5..] is Farm or Bottom) ? v[5..] : Overlays); if (c.View == Overlays) foreach (var g in Greeting()) Queue(c, g); _clients[c.Id] = c; Speaker(); ScreensChanged?.Invoke();
        using var done = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token); var sending = Task.Run(async () => { try { await foreach (var (data, text) in c.Out.Reader.ReadAllAsync(done.Token)) { await ws.SendAsync(data, text ? WebSocketMessageType.Text : WebSocketMessageType.Binary, true, done.Token); if (!text) c.Drawing = false; } } catch (Exception) { done.Cancel(); } });
        try
        {
            var b = new byte[4096]; while (true)
            {
                int n = 0; ValueWebSocketReceiveResult m; do { m = await ws.ReceiveAsync(b.AsMemory(n), done.Token); n += m.Count; } while (!m.EndOfMessage && n < b.Length); if (m.MessageType == WebSocketMessageType.Close || !m.EndOfMessage) break;
                try { using var d = JsonDocument.Parse(b.AsMemory(0, n)); var e = d.RootElement; string kind = e.GetProperty("type").GetString() ?? "", text = e.TryGetProperty("text", out var t) ? t.GetString() ?? "" : ""; int id = e.TryGetProperty("id", out var i) ? i.GetInt32() : 0;
                    // Only the screen that plays the sound knows when it is over.
                    if (kind == "drawn") { if (Interlocked.Decrement(ref c.Flying) < 0) Interlocked.Exchange(ref c.Flying, 0); continue; } if (c.View != Overlays) continue;
                    if (kind == "problem" || kind == "ended" && c.Id == _speaker) Reported?.Invoke(kind, id, text.Length > 200 ? text[..200] : text); }
                catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { }
            }
        }
        finally { _clients.TryRemove(c.Id, out _); done.Cancel(); c.Out.Writer.TryComplete(); Speaker(); ScreensChanged?.Invoke(); }
    }

    /// <summary>With the window open and OBS connected, only one of them makes sound. OBS comes first.</summary>
    private void Speaker() { var s = Screens.OrderByDescending(c => c.Obs).ThenBy(c => c.Id).FirstOrDefault(); _speaker = s?.Id ?? 0; foreach (var c in Screens) Queue(c, $$"""{"type":"sound","on":{{(c == s ? "true" : "false")}}}"""); }
    private static void Queue(AlertScreenClient c, string json) => c.Out.Writer.TryWrite((Encoding.UTF8.GetBytes(json), true));
    public void Send(string json) { foreach (var c in Screens) Queue(c, json); }
    /// <summary>One picture of the talking head. A screen that has not finished the last one skips this one.</summary>
    public void SendPicture(byte[] webp) { foreach (var c in Screens) if (!c.Drawing) { c.Drawing = true; if (!c.Out.Writer.TryWrite((webp, false))) c.Drawing = false; } }

    /// <summary>
    /// One picture of the farm. A browser that still has two to draw is skipped, so it can never fall behind.
    /// Returns false if nobody was ready.
    /// </summary>
    public bool SendFrame(string view, byte[] frame) { bool any = false; foreach (var c in Watching(view)) if (Volatile.Read(ref c.Flying) < 2) { Interlocked.Increment(ref c.Flying); if (c.Out.Writer.TryWrite((frame, false))) any = true; else Interlocked.Decrement(ref c.Flying); } return any; }
    public bool Ready(string view) => _clients.Values.Any(c => c.View == view && Volatile.Read(ref c.Flying) < 2);

    public void Dispose() { _stop.Cancel(); foreach (var l in _listeners) l.Stop(); }
}
