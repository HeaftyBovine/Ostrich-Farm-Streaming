using OstrichFarm.Core.Events;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Core.Persistence;

/// <summary>
/// Local persistence. Reads are synchronous. Writes are collected and flushed as one transaction on a
/// worker thread, so the simulation never waits for the disk.
/// </summary>
public sealed class Database : IProfileStore, IRedemptionLog, IRaidLog, IRelationStore, IDisposable
{
    private readonly object _gate = new();   // guards the connection; may be held during disk writes
    private readonly object _memory = new(); // guards the in-memory profiles; never held during disk access
    private readonly SqliteConnection _db;
    private readonly Action<string> _log;
    private readonly HashSet<OstrichProfile> _dirty = new();
    private readonly Dictionary<string, OstrichProfile> _cache = new();
    private readonly BlockingCollection<Action> _work = new();
    private readonly Thread _worker;
    private bool _disposed;

    public string FilePath { get; }
    public string BackupDirectory { get; }
    public int BackupsToKeep { get; set; } = 7;
    public DateTime? LastSave { get; private set; }
    public string? LastError { get; private set; }
    public string? RecoveryNote { get; private set; }

    public Database(string path, Action<string>? log = null)
    {
        FilePath = path; _log = log ?? (_ => { });
        BackupDirectory = Path.Combine(Path.GetDirectoryName(path)!, "backups");
        Directory.CreateDirectory(BackupDirectory);
        _db = OpenOrRecover();
        _worker = new Thread(Run) { IsBackground = true, Name = "Persistence" };
        _worker.Start();
    }

    // ---- Opening, migration, recovery ------------------------------------------------------------

    private SqliteConnection OpenOrRecover()
    {
        try { return Open(FilePath); }
        catch (SqliteException e) when (e.IsCorruption)
        {
            // The damaged file is set aside, never deleted.
            string aside = $"{FilePath}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(FilePath, aside, true);
            foreach (var s in new[] { "-wal", "-shm" }) File.Delete(FilePath + s);
            foreach (var b in Backups())
            {
                try
                {
                    File.Copy(b, FilePath, true);
                    var db = Open(FilePath);
                    Note($"The database was damaged and has been restored from {Path.GetFileName(b)}. The damaged file was kept as {Path.GetFileName(aside)}.");
                    return db;
                }
                catch (SqliteException x) { _log($"Backup {Path.GetFileName(b)} is not usable: {x.Message}"); File.Delete(FilePath); }
            }
            Note($"The database was damaged and no usable backup exists. A new one was created; the damaged file was kept as {Path.GetFileName(aside)}.");
            return Open(FilePath);
        }
    }

    private void Note(string s) { RecoveryNote = s; _log(s); }

    private SqliteConnection Open(string path)
    {
        var db = new SqliteConnection(path);
        try
        {
            db.Script("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON;");
            var check = db.Query("PRAGMA quick_check", r => r.Text(0));
            if (check is not ["ok"]) throw new SqliteException(11, check.FirstOrDefault() ?? "integrity check failed");
            Migrate(db);
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    private void Migrate(SqliteConnection db)
    {
        int version = (int)db.Query("PRAGMA user_version", r => r.Long(0))[0];
        if (version > Migrations.All.Length)
            throw new InvalidOperationException($"This database was created by a newer version of Ostrich Farm (schema {version}, this version supports {Migrations.All.Length}).");
        if (version == Migrations.All.Length) return;
        if (version > 0) BackupTo(db, $"before-schema-{version + 1}");
        for (int v = version; v < Migrations.All.Length; v++)
        {
            int target = v + 1;
            // DDL is transactional in SQLite: a failed migration leaves the previous schema untouched.
            db.Transaction(() => { db.Script(Migrations.All[target - 1]); db.Script($"PRAGMA user_version={target}"); });
            _log($"Database schema is now version {target}.");
        }
    }

    // ---- Profiles --------------------------------------------------------------------------------

    public OstrichProfile? Find(string viewerId)
    {
        lock (_memory) if (_cache.TryGetValue(viewerId, out var cached)) return cached;
        lock (_gate)
        {
            var p = _db.Query("""
                SELECT v.viewer_id, v.display_name, v.first_seen, v.last_seen, o.appearance, o.personality,
                       s.visits, s.active_s, s.rest_s, s.distance_m, s.meals, s.drinks, s.dances
                FROM viewers v JOIN ostriches o USING (viewer_id) JOIN statistics s USING (viewer_id) WHERE v.viewer_id = ?
                """, r => new OstrichProfile
            {
                ViewerId = r.Text(0), DisplayName = r.Text(1), FirstSeen = Time(r.Text(2)), LastSeen = Time(r.Text(3)),
                Appearance = Json.Saved<Appearance>(r.Text(4), "appearance"),
                Personality = ValueSet<Trait>.FromMap(Json.Saved<Dictionary<string, float>>(r.Text(5), "personality")),
                Stats = new OstrichStats { Visits = (int)r.Long(6), ActiveSeconds = r.Double(7), RestSeconds = r.Double(8), DistanceMeters = r.Double(9), Meals = (int)r.Long(10), Drinks = (int)r.Long(11), Dances = (int)r.Long(12) },
            }, viewerId).FirstOrDefault();
            if (p != null)
            {
                foreach (var (item, slot, at, source) in _db.Query("SELECT item_id, coalesce(worn_in,''), unlocked_at, source FROM cosmetics WHERE viewer_id=?", r => (r.Text(0), r.Text(1), r.Text(2), r.Text(3)), viewerId))
                {
                    p.Wardrobe.Unlock(item, source, Time(at));
                    if (Enum.TryParse<CosmeticSlot>(slot, true, out var s)) p.Wardrobe.Wear(s, item);
                }
                p.Wardrobe.SavedVersion = p.Wardrobe.Version;
                foreach (var (id, o) in _db.Query("SELECT plate_id, at, source, detail FROM nameplates WHERE viewer_id=?", r => (r.Text(0), new OwnedPlate(Time(r.Text(1)), r.Text(2), r.Text(3))), viewerId)) p.Plates.Grant(id, o);
                foreach (var (chosen, roles) in _db.Query("SELECT coalesce(chosen_plate,''), roles FROM viewer_display WHERE viewer_id=?", r => (r.Text(0), (ViewerRoles)r.Long(1)), viewerId)) { p.Plates.Chosen = chosen == "" ? null : chosen; p.Plates.Roles = roles; }
                p.Plates.SavedVersion = p.Plates.Version;
            }
            if (p != null) lock (_memory) _cache[viewerId] = p;
            return p;
        }
    }

    public void MarkDirty(OstrichProfile p) { lock (_memory) { _cache[p.ViewerId] = p; _dirty.Add(p); } }

    /// <summary>Copies changed profiles now and writes them in the background.</summary>
    public void SaveAsync()
    {
        List<object?[][]> rows; List<OstrichProfile> saving; var wardrobes = new List<(string Viewer, List<object?[]> Items)>();
        var plates = new List<(object?[] Display, List<object?[]> Owned)>();
        lock (_memory)
        {
            if (_dirty.Count == 0) return;
            saving = _dirty.ToList(); rows = _dirty.Select(ToRows).ToList();
            foreach (var p in _dirty.Where(p => p.Wardrobe.Version != p.Wardrobe.SavedVersion))
            {
                var worn = p.Wardrobe.Worn.ToDictionary(w => w.Value, w => w.Key);
                wardrobes.Add((p.ViewerId, p.Wardrobe.Unlocked.Select(u => new object?[] { p.ViewerId, u.Key, worn.TryGetValue(u.Key, out var s) ? s.ToString() : null, Time(u.Value.At), u.Value.Source }).ToList()));
                p.Wardrobe.SavedVersion = p.Wardrobe.Version;
            }
            foreach (var p in _dirty.Where(p => p.Plates.Version != p.Plates.SavedVersion))
            {
                plates.Add(([p.ViewerId, p.Plates.Chosen, (int)p.Plates.Roles], p.Plates.Owned.Select(o => new object?[] { p.ViewerId, o.Key, Time(o.Value.At), o.Value.Source, o.Value.Detail }).ToList()));
                p.Plates.SavedVersion = p.Plates.Version;
            }
            _dirty.Clear();
        }
        Enqueue(() => _db.Transaction(() =>
        {
            foreach (var r in rows)
            {
                _db.Execute("INSERT INTO viewers VALUES (?,?,?,?) ON CONFLICT(viewer_id) DO UPDATE SET display_name=excluded.display_name, last_seen=excluded.last_seen", r[0]);
                _db.Execute("INSERT INTO ostriches VALUES (?,?,?) ON CONFLICT(viewer_id) DO UPDATE SET appearance=excluded.appearance, personality=excluded.personality", r[1]);
                _db.Execute("INSERT OR REPLACE INTO statistics VALUES (?,?,?,?,?,?,?,?)", r[2]);
            }
            foreach (var (display, owned) in plates)
            {
                _db.Execute("INSERT OR REPLACE INTO viewer_display VALUES (?,?,?)", display);
                _db.Execute("DELETE FROM nameplates WHERE viewer_id=?", display[0]);
                foreach (var o in owned) _db.Execute("INSERT INTO nameplates VALUES (?,?,?,?,?)", o);
            }
            foreach (var (viewer, items) in wardrobes)
            {
                _db.Execute("DELETE FROM cosmetics WHERE viewer_id=?", viewer);
                foreach (var i in items) _db.Execute("INSERT INTO cosmetics(viewer_id,item_id,worn_in,unlocked_at,source) VALUES (?,?,?,?,?)", i);
            }
        }), () => LastSave = DateTime.Now, () =>
        {
            // A full disk or a locked file: everything is tried again with the next save.
            lock (_memory) foreach (var p in saving) { p.Wardrobe.SavedVersion = p.Plates.SavedVersion = -1; _dirty.Add(p); }
        });
    }

    private static object?[][] ToRows(OstrichProfile p) =>
    [
        [p.ViewerId, p.DisplayName, Time(p.FirstSeen), Time(p.LastSeen)],
        [p.ViewerId, JsonSerializer.Serialize(p.Appearance, Json.Options), JsonSerializer.Serialize(p.Personality.ToMap(), Json.Options)],
        [p.ViewerId, p.Stats.Visits, p.Stats.ActiveSeconds, p.Stats.RestSeconds, p.Stats.DistanceMeters, p.Stats.Meals, p.Stats.Drinks, p.Stats.Dances],
    ];

    /// <summary>Known viewers, most recent first. Names are matched as plain text.</summary>
    public List<(string Id, string Name)> Viewers(string search, int limit)
    {
        // Saved names may be a few seconds behind, which does not matter for a list.
        lock (_gate) return _db.Query("SELECT viewer_id, display_name FROM viewers WHERE instr(lower(display_name), lower(?)) > 0 ORDER BY last_seen DESC LIMIT ?", r => (r.Text(0), r.Text(1)), search, limit);
    }

    public bool Seen(string redemptionId) { lock (_gate) return _db.Query("SELECT 1 FROM redemptions WHERE redemption_id=?", r => r.Long(0), redemptionId).Count > 0; }
    public void Record(RedemptionRecord r)
    {
        SaveAsync();
        Enqueue(() => _db.Execute("INSERT OR IGNORE INTO redemptions VALUES (?,?,?,?,?,?,?,?)", r.RedemptionId, r.Viewer.UserId, r.RewardId, r.Input, r.Accepted, r.ItemId, r.Message, Time(r.At)));
    }
    public int RaidCount() { lock (_gate) return (int)_db.Query("SELECT count(*) FROM raids", r => r.Long(0))[0]; }
    public bool RaidSeen(string raidId) { lock (_gate) return _db.Query("SELECT 1 FROM raids WHERE raid_id=?", r => r.Long(0), raidId).Count > 0; }
    public void RecordRaid(RaidRecord r) => Enqueue(() => _db.Execute("INSERT OR IGNORE INTO raids VALUES (?,?,?,?,?,?)", r.RaidId, r.Raider.UserId, r.Raider.DisplayName, r.Viewers, r.PlateId, Time(r.At)));
    public List<(string Raider, int Viewers, string PlateId)> RecentRaids(int limit) { lock (_gate) return _db.Query("SELECT raider_name, viewers, plate_id FROM raids ORDER BY at DESC LIMIT ?", r => (r.Text(0), (int)r.Long(1), r.Text(2)), limit); }

    public List<(string At, string Message, bool Accepted)> RecentRedemptions(int limit) { lock (_gate) return _db.Query("SELECT at, message, accepted FROM redemptions ORDER BY at DESC LIMIT ?", r => (r.Text(0), r.Text(1), r.Long(2) != 0), limit); }

    public List<Relation> Relations(string id) { lock (_gate) return _db.Query("SELECT viewer_a, viewer_b, points, at FROM relationships WHERE viewer_a=?1 UNION ALL SELECT viewer_a, viewer_b, points, at FROM relationships WHERE viewer_b=?2", r => new Relation(r.Text(0), r.Text(1), (int)r.Long(2), Time(r.Text(3))), id, id); }
    public void Save(Relation r) { if (r.A != r.B) Enqueue(() => _db.Execute("INSERT OR REPLACE INTO relationships VALUES (?,?,?,?)", r.A, r.B, r.Points, Time(r.At))); }
    public void Forget(string a, string b) => Enqueue(() => _db.Execute("DELETE FROM relationships WHERE viewer_a=? AND viewer_b=?", a, b));

    public int ViewerCount() { lock (_gate) return (int)_db.Query("SELECT count(*) FROM viewers", r => r.Long(0))[0]; }

    // ---- Settings, camera presets, history -------------------------------------------------------

    public string? GetSetting(string key) { lock (_gate) return _db.Query("SELECT value FROM settings WHERE key=?", r => r.Text(0), key).FirstOrDefault(); }
    public void SetSetting(string key, string json) => Enqueue(() => _db.Execute("INSERT OR REPLACE INTO settings VALUES (?,?)", key, json));

    public List<CameraPresetConfig> CameraPresets(string scene)
    {
        lock (_gate) return _db.Query("SELECT value FROM camera_presets WHERE scene_id=? ORDER BY name", r => Json.Saved<CameraPresetConfig>(r.Text(0), "camera preset"), scene);
    }
    public void SaveCameraPreset(string scene, CameraPresetConfig p) => Enqueue(() => _db.Execute("INSERT OR REPLACE INTO camera_presets VALUES (?,?,?)", scene, p.Name, JsonSerializer.Serialize(p, Json.Options)));
    public void DeleteCameraPreset(string scene, string name) => Enqueue(() => _db.Execute("DELETE FROM camera_presets WHERE scene_id=? AND name=?", scene, name));

    public void AddHistory(string kind, string? viewerId, string? sceneId, string summary)
    {
        string at = Time(DateTimeOffset.UtcNow);
        Enqueue(() => _db.Execute("INSERT INTO event_history(at,kind,viewer_id,scene_id,summary) VALUES (?,?,?,?,?)", at, kind, viewerId, sceneId, summary));
    }

    /// <summary>Real viewers whose ostrich arrived since then and has not left, the latest first.</summary>
    public List<ViewerRef> PresentSince(DateTimeOffset since, int limit)
    {
        Flush();
        lock (_gate) return _db.Query("SELECT h.viewer_id, v.display_name FROM event_history h JOIN viewers v ON v.viewer_id = h.viewer_id WHERE h.id IN (SELECT max(id) FROM event_history WHERE at >= ? AND viewer_id IS NOT NULL AND kind IN ('first_arrival','arrival','departure','abducted') GROUP BY viewer_id) AND h.kind IN ('first_arrival','arrival') AND h.viewer_id NOT LIKE 'sim:%' ORDER BY h.id DESC LIMIT ?", r => new ViewerRef(r.Text(0), r.Text(1)), Time(since), limit);
    }

    // ---- Backups ---------------------------------------------------------------------------------

    public IEnumerable<string> Backups() => Directory.GetFiles(BackupDirectory, "*.db").OrderByDescending(File.GetLastWriteTimeUtc);

    public void BackupAsync(string label = "auto") => Enqueue(() =>
    {
        BackupTo(_db, label);
        foreach (var old in Backups().Skip(BackupsToKeep).ToList()) File.Delete(old);
    });

    private void BackupTo(SqliteConnection db, string label)
    {
        // VACUUM INTO writes a consistent copy even while the database is in use.
        string file = Path.Combine(BackupDirectory, $"ostrich-farm-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{label}.db");
        db.Execute("VACUUM INTO ?", file);
        _log($"Backup written: {Path.GetFileName(file)}");
    }

    public string Check() { lock (_gate) return string.Join("; ", _db.Query("PRAGMA quick_check", r => r.Text(0))); }

    // ---- Worker ----------------------------------------------------------------------------------

    private void Enqueue(Action work, Action? done = null, Action? failed = null)
    {
        if (_disposed) return;
        _work.Add(() =>
        {
            for (int tries = 1; ; tries++)
            {
                try { lock (_gate) work(); done?.Invoke(); return; }
                // Another program, such as a virus scanner or a backup, may hold the file for a moment.
                catch (Exception) when (tries < 3) { Thread.Sleep(150); }
                catch (Exception) { failed?.Invoke(); throw; }
            }
        });
    }

    private void Run()
    {
        foreach (var w in _work.GetConsumingEnumerable())
        {
            try { w(); LastError = null; }
            catch (Exception e) { LastError = e.Message; _log($"Saving failed: {e.Message}"); }
        }
    }

    /// <summary>Blocks until everything queued so far is on disk.</summary>
    public void Flush() { if (_disposed) return; using var done = new ManualResetEventSlim(); _work.Add(done.Set); done.Wait(TimeSpan.FromSeconds(10)); }

    public void Dispose()
    {
        if (_disposed) return;
        SaveAsync();
        _disposed = true;
        _work.CompleteAdding();
        _worker.Join(TimeSpan.FromSeconds(10));
        lock (_gate) _db.Dispose();
    }

    private static string Time(DateTimeOffset t) => t.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
    private static DateTimeOffset Time(string s) => DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
