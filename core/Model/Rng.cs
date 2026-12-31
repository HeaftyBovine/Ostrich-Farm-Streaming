namespace OstrichFarm.Core.Model;

/// <summary>
/// Small seedable generator (SplitMix64). Used instead of System.Random so a viewer's generated
/// characteristics can never change because of a runtime upgrade.
/// </summary>
public sealed class Rng(ulong seed)
{
    private ulong _s = seed;

    public ulong NextULong()
    {
        ulong z = _s += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public float Unit() => (NextULong() >> 40) / (float)(1UL << 24);
    public float Range(float a, float b) => a + (b - a) * Unit();
    public int Int(int maxExclusive) => (int)(NextULong() % (ulong)Math.Max(1, maxExclusive));

    /// <summary>Bell-ish value in 0..1, so most ostriches are ordinary and a few are extreme.</summary>
    public float Bell() => (Unit() + Unit() + Unit()) / 3f;

    /// <summary>FNV-1a: stable across processes, unlike string.GetHashCode.</summary>
    public static ulong StableHash(string s)
    {
        ulong h = 14695981039346656037UL;
        foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
        return h;
    }
}
