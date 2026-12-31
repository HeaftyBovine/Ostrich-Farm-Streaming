using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OstrichFarm.Core.App;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Tests;

public class ReleaseTests
{
    private const string Repo = "Owner/farm"; private static readonly byte[] Setup = Encoding.ASCII.GetBytes("MZ" + new string('x', 300000)); private static string Sum(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    private sealed class Web(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler { public readonly List<string> Asked = new(); protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken t) { lock (Asked) Asked.Add(r.RequestUri!.AbsoluteUri); return Task.FromResult(answer(r)); } }
    private static string Json(string tag, byte[] file, string? digest = null, string? url = null, long? size = null) { string v = tag.TrimStart('v'); return JsonSerializer.Serialize(new { tag_name = tag, assets = new object[] { new { name = "other.zip", browser_download_url = "https://github.com/x", size = 5, digest = "sha256:" + new string('0', 64) }, new { name = $"OstrichFarm-Setup-{v}.exe", browser_download_url = url ?? $"https://github.com/{Repo}/releases/download/{tag}/OstrichFarm-Setup-{v}.exe", size = size ?? file.Length, digest = digest ?? "sha256:" + Sum(file) } } }); }
    private static HttpResponseMessage Text(string s) => new(HttpStatusCode.OK) { Content = new StringContent(s) }; private static HttpResponseMessage Bytes(byte[] b) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(b) };
    private bool _wanted = true; private string _skip = "", _dir = Directory.CreateTempSubdirectory("farm-update").FullName;
    private (UpdateCheck, Web) Make(string json, Func<HttpResponseMessage>? file = null, string now = "1.0.0", string repo = Repo) { var w = new Web(r => r.RequestUri!.Host == "api.github.com" ? Text(json) : file?.Invoke() ?? Bytes(Setup)); return (new(AppVersion.Parse(now)!, repo, _dir, () => _wanted, () => _skip, _ => { }, w), w); }
    private static void Until(UpdateCheck u, UpdateState s) { for (int i = 0; i < 400; i++) { u.Tick(0); if (u.State == s) return; Thread.Sleep(10); } Check.True(false, $"{s} expected, but {u.State}: {u.Problem}"); }

    public void Versions_are_compared_correctly()
    {
        string[] up = ["0.9.2", "0.10.0", "1.0.0-alpha", "1.0.0-rc.1", "1.0.0-rc.2", "1.0.0-rc.10", "1.0.0", "1.0.1", "1.10.0", "2.0.0"]; for (int i = 0; i < up.Length; i++) for (int j = 0; j < up.Length; j++) Check.Equal(Math.Sign(i - j), Math.Sign(AppVersion.Parse("v" + up[i])!.CompareTo(AppVersion.Parse(up[j]))), $"{up[i]} and {up[j]}");
        foreach (var bad in new[] { "", "1", "1.2", "1.2.3.4", "1.2.x", "1.2.3-", "1.2.3-a/b", "-1.2.3", "1.2.99999999", null }) Check.Equal(null, AppVersion.Parse(bad), $"'{bad}'");
    }
    public void It_asks_before_it_downloads()
    {
        var (u, w) = Make(Json("v1.1.0", Setup)); u.Tick(1); Check.True(w.Asked.Count == 0, "not at once"); u.Tick(10); Until(u, UpdateState.Available); Check.True(u.Prompt && u.Offer!.Version.ToString() == "1.1.0", "offered"); for (int i = 0; i < 50; i++) u.Tick(100000); Check.Equal(1, w.Asked.Count, "nothing is downloaded by itself");
        u.Download(); Until(u, UpdateState.Ready); Check.True(File.ReadAllBytes(u.Path).SequenceEqual(Setup) && Path.GetFileName(u.Path) == "OstrichFarm-Setup-1.1.0.exe", u.Path); u.Dispose(); var (again, w2) = Make(Json("v1.1.0", Setup)); again.Look(); Until(again, UpdateState.Ready); Check.Equal(1, w2.Asked.Count, "the finished download is used again"); again.Dispose();
    }
    public void Skipped_older_and_same_versions_stay_quiet()
    {
        foreach (var (now, there) in new[] { ("1.1.0", "v1.1.0"), ("1.2.0", "v1.1.0"), ("1.1.0", "v1.1.0-rc.2") }) { var (u, _) = Make(Json(there, Setup), now: now); u.Look(); Until(u, UpdateState.Current); Check.True(!u.Prompt, there); } _skip = "1.1.0"; var (s, _) = Make(Json("v1.1.0", Setup)); s.Look(); Until(s, UpdateState.Available); Check.True(!s.Prompt, "skipped"); var (n, _) = Make(Json("v1.1.1", Setup)); n.Look(); Until(n, UpdateState.Available); Check.True(n.Prompt, "but not the next one");
        _wanted = false; var (off, w) = Make(Json("v1.1.0", Setup)); for (int i = 0; i < 9; i++) off.Tick(100000); Check.Equal(0, w.Asked.Count, "switched off"); var (none, w3) = Make("", repo: ""); none.Look(); none.Tick(99); Check.True(none.State == UpdateState.Off && w3.Asked.Count == 0, "no repository"); var (rc, _) = Make(Json("v1.0.0", Setup), now: "1.0.0-rc.1"); rc.Look(); Until(rc, UpdateState.Available); var (next, _) = Make(Json("v1.0.0-rc.2", Setup), now: "1.0.0-rc.1"); next.Look(); Until(next, UpdateState.Available); Check.True(next.Prompt && next.Offer!.File == "OstrichFarm-Setup-1.0.0-rc.2.exe", "one test version to the next"); next.Download(); Until(next, UpdateState.Ready);
    }
    public void Only_the_announced_file_counts()
    {
        var wrong = Setup.ToArray(); wrong[500] = 7; foreach (var bad in new[] { wrong, Setup[..1000], Setup.Concat(new byte[9]).ToArray() }) { var (u, _) = Make(Json("v1.1.0", Setup), () => Bytes(bad)); u.Look(); Until(u, UpdateState.Available); u.Download(); Until(u, UpdateState.Available); Check.True(u.Problem != "" && u.Path == "" && Directory.GetFiles(_dir, "*.exe").Length == 0, $"{bad.Length}: {u.Problem}"); }
        foreach (var j in new[] { Json("v1.1.0", Setup, digest: ""), Json("v1.1.0", Setup, digest: "sha256:12"), Json("v1.1.0", Setup, url: "https://evil.example/a.exe"), Json("v1.1.0", Setup, url: "http://github.com/Owner/farm/releases/download/v1.1.0/a.exe"), Json("v1.1.0", Setup, url: "https://github.com/Other/farm/releases/download/v1.1.0/a.exe"), Json("v1.1.0", Setup, size: 1L << 40) }) { var (u, w) = Make(j); u.Look(); Until(u, UpdateState.Available); Check.Equal("", u.Offer!.File, j); u.Download(); Check.True(u.State == UpdateState.Available && w.Asked.Count == 1, "only its page is offered"); Check.True(u.Offer.Page.StartsWith("https://github.com/Owner/farm/releases/tag/"), u.Offer.Page); }
        var (t, _) = Make(Json("v1.1.0/../../evil", Setup)); t.Look(); Until(t, UpdateState.Current);
    }
    public void Without_internet_it_says_so_and_tries_later() { var u = new UpdateCheck(new(1, 0, 0), Repo, _dir, () => true, () => "", _ => { }, new Web(_ => throw new HttpRequestException("no"))); u.Look(); Until(u, UpdateState.Idle); Check.True(u.Problem.Contains("internet") && !u.Prompt, u.Problem); var n = new UpdateCheck(new(1, 0, 0), Repo, _dir, () => true, () => "", _ => { }, new Web(_ => new(HttpStatusCode.NotFound))); n.Look(); Until(n, UpdateState.Current); Check.Equal("", n.Problem, "no release yet is no error"); }

    public void Reports_fill_in_the_form()
    {
        const string form = "https://docs.google.com/forms/d/e/x/viewform?usp=pp_url&entry.1=Problem&entry.2=MESSAGE&entry.3=DETAILS"; var (url, all) = Feedback.Link(form, false, "A & B = 100% \u00fc DETAILS", "x\ny"); Check.True(all && url == "https://docs.google.com/forms/d/e/x/viewform?usp=pp_url&entry.1=Suggestion&entry.2=A%20%26%20B%20%3D%20100%25%20%C3%BC%20DETAILS&entry.3=x%0Ay", url);
        Check.True(Feedback.Link("https://x/?a=Problem&b=MESSAGE", true, "m", "d").Url == "https://x/?a=Problem&b=m%0A%0Ad", "without a field for details"); var (cut, whole) = Feedback.Link(form, true, "short", new string('d', 9000)); Check.True(!whole && cut.Length <= Feedback.LongestLink && cut.Contains("entry.2=short&") && cut.Contains("ddd"), "details give way"); (cut, whole) = Feedback.Link(form, true, string.Concat(Enumerable.Repeat("\ud83d\ude00", 4000)), "d"); Check.True(!whole && cut.Length <= Feedback.LongestLink && !cut.Contains("%EF%BF%BD"), $"whole characters: {cut.Length} {cut[^60..]} {cut[..160]}");
    }
    public void The_release_file_is_checked()
    {
        var real = ReleaseInfo.Load(File.ReadAllText(Path.Combine(Files.Root, "config/release.json"))); Check.True(real.Fills && Feedback.Link(real.FeedbackForm, false, "an idea", "v1").Url.EndsWith("=Suggestion&entry.2029672184=an%20idea%0A%0Av1"), "the real form"); foreach (var bad in new[] { "{\"repository\":\"x\"}", "{\"repository\":\"a/b/c\"}", "{\"repository\":\"../b\"}", "{\"feedbackForm\":\"http://x/MESSAGE\"}", "{\"feedbackForm\":\"javascript:x\"}" }) Check.Throws<ConfigException>(() => ReleaseInfo.Load(bad), bad);
    }
    public void The_update_log_belongs_to_this_version()
    {
        string version = Regex.Match(File.ReadAllText(Path.Combine(Files.Root, "project.godot")), "config/version=\"(.+)\"").Groups[1].Value; Check.True(AppVersion.Parse(version) != null, version); var log = LogVersion.Read(File.ReadAllText(Path.Combine(Files.Root, "config/changelog.md"))); Check.True(log[0].Title.StartsWith(version + ",") && log.All(v => v.Points.Count > 0 && v.Points.All(p => p.Group is "" or "New" or "Changed" or "Fixed")), log[0].Title);
    }
    public void Name_distance_is_converted() { var s = Core.Config.Json.Parse<GameSettings>("{\"nameplates\":{\"maxDistance\":45}}", "x"); s.Normalize(); Check.Equal(0.9f, s.Nameplates.Range, "as before"); Check.Equal(null, s.Nameplates.MaxDistance, "gone"); s = Core.Config.Json.Parse<GameSettings>("{\"nameplates\":{\"maxDistance\":5}}", "x"); s.Normalize(); Check.Equal(0f, s.Nameplates.Range, "near"); }
}
