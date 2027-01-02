using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Godot;
using OstrichFarm.Core.Persistence;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// The word list as a text file the streamer can open and change. A new version of the app brings a new list, but never over one that was changed by hand.
/// </summary>
public sealed class WordFile
{
    private const string Key = "blocked_words_file"; private readonly Database _db; private DateTime _read; private double _in; private readonly string _shipped;
    public string Path { get; } public string Problem { get; private set; } = "";

    public WordFile(Database db, string folder, string shipped)
    {
        (_db, _shipped) = (db, shipped); Path = System.IO.Path.Combine(folder, "blocked-words.txt");
        try { if (!File.Exists(Path) || Mark(File.ReadAllText(Path)) is var now && now == db.GetSetting(Key) && now != Mark(shipped)) Restore(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Fail(e); } Read();
    }
    private static string Mark(string text) => "\"" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n"))))[..24] + "\"";
    private void Fail(Exception e) { Problem = $"The file could not be read: {e.Message}"; GameLog.Warn("Words", Problem); SpeechText.List = new WordList(_shipped); }

    /// <summary>Puts the original list back.</summary>
    public void Restore() { File.WriteAllText(Path, _shipped); _db.SetSetting(Key, Mark(_shipped)); _read = default; Read(); }

    private void Read()
    {
        try { var at = File.GetLastWriteTimeUtc(Path); if (at == _read) return; if (new FileInfo(Path).Length > 1 << 20) throw new IOException("it is larger than 1 MB"); SpeechText.List = new WordList(File.ReadAllText(Path)); _read = at; Problem = ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { if (Problem == "") Fail(e); }
    }
    /// <summary>Notices within a few seconds that the file was saved.</summary>
    public void Tick(double dt) { if ((_in -= dt) > 0) return; _in = 3; Read(); }
    public void Open() => OS.ShellOpen(Path);
}
