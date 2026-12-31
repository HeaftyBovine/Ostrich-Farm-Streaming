using System.Runtime.InteropServices;
using System.Text;

namespace OstrichFarm.Core.Persistence;

public sealed class SqliteException(int code, string message) : Exception($"SQLite {code}: {message}")
{
    public int Code { get; } = code;
    public bool IsCorruption => (Code & 0xff) is 11 or 26; // SQLITE_CORRUPT, SQLITE_NOTADB
}

/// <summary>
/// Minimal binding to the SQLite C library. Windows 10 and later ship it as winsqlite3.dll, so the
/// application needs no database package. Not thread-safe: Database serialises access.
/// </summary>
public sealed class SqliteConnection : IDisposable
{
    private IntPtr _db;

    static SqliteConnection()
    {
        NativeLibrary.SetDllImportResolver(typeof(SqliteConnection).Assembly, (name, asm, path) =>
        {
            if (name != "sqlite3") return IntPtr.Zero;
            string[] names = OperatingSystem.IsWindows() ? ["winsqlite3.dll", "sqlite3.dll"]
                : OperatingSystem.IsMacOS() ? ["libsqlite3.dylib"] : ["libsqlite3.so.0", "libsqlite3.so"];
            foreach (var n in names) if (NativeLibrary.TryLoad(n, out var h)) return h;
            throw new DllNotFoundException("SQLite was not found. On Windows it is part of the system (winsqlite3.dll).");
        });
    }

    public SqliteConnection(string path)
    {
        int rc = sqlite3_open_v2(Utf8(path), out _db, 0x2 | 0x4 | 0x10000, IntPtr.Zero); // READWRITE | CREATE | FULLMUTEX
        if (rc != 0) { var e = Error(rc); sqlite3_close_v2(_db); _db = IntPtr.Zero; throw e; }
        sqlite3_busy_timeout(_db, 3000);
    }

    public int Execute(string sql, params object?[] args)
    {
        using var s = new Statement(this, sql, args);
        while (s.Step()) { }
        return sqlite3_changes(_db);
    }

    /// <summary>Runs several statements separated by semicolons, without parameters.</summary>
    public void Script(string sql)
    {
        int rc = sqlite3_exec(_db, Utf8(sql), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (rc != 0) throw Error(rc);
    }

    public List<T> Query<T>(string sql, Func<Row, T> map, params object?[] args)
    {
        using var s = new Statement(this, sql, args);
        var list = new List<T>();
        while (s.Step()) list.Add(map(new Row(s.Handle)));
        return list;
    }

    public void Transaction(Action body)
    {
        Script("BEGIN IMMEDIATE");
        try { body(); Script("COMMIT"); }
        catch { try { Script("ROLLBACK"); } catch (SqliteException) { /* already rolled back */ } throw; }
    }

    public void Dispose() { if (_db != IntPtr.Zero) { sqlite3_close_v2(_db); _db = IntPtr.Zero; } }

    private SqliteException Error(int rc) => new(rc, Marshal.PtrToStringUTF8(_db == IntPtr.Zero ? IntPtr.Zero : sqlite3_errmsg(_db)) ?? "unknown error");
    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

    public readonly struct Row(IntPtr stmt)
    {
        public string Text(int i) => Marshal.PtrToStringUTF8(sqlite3_column_text(stmt, i)) ?? "";
        public long Long(int i) => sqlite3_column_int64(stmt, i);
        public double Double(int i) => sqlite3_column_double(stmt, i);
    }

    private sealed class Statement : IDisposable
    {
        private readonly SqliteConnection _c;
        public IntPtr Handle;

        public Statement(SqliteConnection c, string sql, object?[] args)
        {
            _c = c;
            Check(sqlite3_prepare_v2(c._db, Utf8(sql), -1, out Handle, IntPtr.Zero));
            for (int i = 0; i < args.Length; i++)
                Check(args[i] switch
                {
                    null => sqlite3_bind_null(Handle, i + 1),
                    string s => BindText(i + 1, s),
                    double d => sqlite3_bind_double(Handle, i + 1, d),
                    float f => sqlite3_bind_double(Handle, i + 1, f),
                    bool b => sqlite3_bind_int64(Handle, i + 1, b ? 1 : 0),
                    IConvertible n => sqlite3_bind_int64(Handle, i + 1, Convert.ToInt64(n)),
                    var o => throw new ArgumentException($"Unsupported parameter type {o.GetType()}"),
                });
        }

        private int BindText(int i, string s) { var b = Encoding.UTF8.GetBytes(s); return sqlite3_bind_text(Handle, i, b, b.Length, new IntPtr(-1)); }
        private void Check(int rc) { if (rc != 0) { var e = _c.Error(rc); Dispose(); throw e; } }

        public bool Step()
        {
            int rc = sqlite3_step(Handle);
            return rc switch { 100 => true, 101 => false, _ => throw _c.Error(rc) };
        }

        public void Dispose() { if (Handle != IntPtr.Zero) { sqlite3_finalize(Handle); Handle = IntPtr.Zero; } }
    }

    private const string L = "sqlite3";
    [DllImport(L)] private static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(L)] private static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(L)] private static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport(L)] private static extern int sqlite3_changes(IntPtr db);
    [DllImport(L)] private static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport(L)] private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr cb, IntPtr arg, IntPtr err);
    [DllImport(L)] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr stmt, IntPtr tail);
    [DllImport(L)] private static extern int sqlite3_step(IntPtr stmt);
    [DllImport(L)] private static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(L)] private static extern int sqlite3_bind_null(IntPtr stmt, int i);
    [DllImport(L)] private static extern int sqlite3_bind_int64(IntPtr stmt, int i, long v);
    [DllImport(L)] private static extern int sqlite3_bind_double(IntPtr stmt, int i, double v);
    [DllImport(L)] private static extern int sqlite3_bind_text(IntPtr stmt, int i, byte[] v, int n, IntPtr destructor);
    [DllImport(L)] private static extern IntPtr sqlite3_column_text(IntPtr stmt, int i);
    [DllImport(L)] private static extern long sqlite3_column_int64(IntPtr stmt, int i);
    [DllImport(L)] private static extern double sqlite3_column_double(IntPtr stmt, int i);
}
