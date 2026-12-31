using System;
using System.Collections.Generic;
using Godot;

namespace OstrichFarm.Game.Systems;

public enum LogLevel { Info, Warning, Error }
public readonly record struct LogEntry(DateTime At, LogLevel Level, string Source, string Message);

/// <summary>Diagnostics log. Safe to call from any thread; keeps the newest entries for the control window.</summary>
public static class GameLog
{
    private const int Capacity = 400;
    private static readonly LinkedList<LogEntry> Entries = new();
    /// <summary>May be raised on any thread.</summary>
    public static event Action<LogEntry>? Added;
    public static Action Scope() { var a = Added; return () => Added = a; }
    public static int Version { get; private set; }

    public static void Info(string source, string message) => Add(LogLevel.Info, source, message);
    public static void Warn(string source, string message) => Add(LogLevel.Warning, source, message);
    public static void Error(string source, string message) => Add(LogLevel.Error, source, message);

    private static void Add(LogLevel level, string source, string message)
    {
        lock (Entries)
        {
            Entries.AddLast(new LogEntry(DateTime.Now, level, source, message));
            if (Entries.Count > Capacity) Entries.RemoveFirst();
            Version++;
        }
        Added?.Invoke(new LogEntry(DateTime.Now, level, source, message));
        string line = $"[{source}] {message}";
        if (level == LogLevel.Error) GD.PushError(line); else if (level == LogLevel.Warning) GD.PushWarning(line); else GD.Print(line);
    }

    public static LogEntry[] Snapshot() { lock (Entries) { var a = new LogEntry[Entries.Count]; Entries.CopyTo(a, 0); return a; } }
}
