using System.Diagnostics;
using System.Reflection;
using OstrichFarm.Tests;

// Runs every public parameterless method of every *Tests class. Optional argument: name filter.
// "--twitch PORT FILE" plays Twitch for the real app and does what the lines added to FILE say: "stream JSON" or "event TYPE JSON".
if (args is ["--twitch", var at, var file])
{
    using var t = new FakeTwitch(int.Parse(at)) { Pending = 1 }; int done = 0; File.WriteAllText(file, ""); Console.WriteLine("ready");
    while (true)
    {
        await Task.Delay(200); var lines = File.ReadAllLines(file); for (; done < lines.Length; done++) { var w = lines[done].Split(' ', 3); try { if (w[0] == "stream") t.Stream = lines[done][7..]; else if (w[0] == "event") await t.Event(w[1], w[2]); else if (w[0] == "calls") { foreach (var c in t.Calls) Console.WriteLine(c); Console.WriteLine($"rewards {t.Rewards.Count}"); } } catch (Exception e) { Console.WriteLine(e.Message); } }
    }
}
string filter = args.FirstOrDefault() ?? "";
int passed = 0, failed = 0;
foreach (var type in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.Name.EndsWith("Tests")).OrderBy(t => t.Name))
    foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
    {
        string name = $"{type.Name}.{m.Name}";
        if (!name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
        var sw = Stopwatch.StartNew();
        try { m.Invoke(Activator.CreateInstance(type), null); passed++; Console.WriteLine($"PASS  {name}  ({sw.ElapsedMilliseconds} ms){(Check.Info == "" ? "" : "  " + Check.Info)}"); }
        catch (Exception e) { failed++; Console.WriteLine($"FAIL  {name}\n      {(e.InnerException ?? e).Message}"); }
        Check.Info = "";
    }
Console.WriteLine($"\n{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

namespace OstrichFarm.Tests
{
    public static class Check
    {
        public static string Info = "";
        public static void True(bool ok, string what) { if (!ok) throw new Exception(what); }
        public static void Equal<T>(T expected, T actual, string what) { if (!Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}"); }
        public static T Throws<T>(Action a, string what) where T : Exception { try { a(); } catch (T e) { return e; } throw new Exception($"{what}: expected {typeof(T).Name}"); }
    }
}
