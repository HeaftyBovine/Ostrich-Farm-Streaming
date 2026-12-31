using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Alerts;

/// <summary>
/// A short melody made from a number, always the same for the same one. Every chatter can have a sound of their own without a single file:
/// instrument, key, rhythm and notes all follow from their id.
/// </summary>
public static class Jingle
{
    public const int Rate = 32000; private const string Scheme = "jingle:";
    public static string For(string viewerId) => Scheme + Rng.StableHash(viewerId).ToString("x16");
    /// <summary>The number in a source such as "jingle:00ff…", or null when it is none.</summary>
    public static ulong? Read(string source) => source.StartsWith(Scheme) && source.Length == Scheme.Length + 16 && ulong.TryParse(source.AsSpan(Scheme.Length), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;

    public sealed record Note(double At, double Length, double Pitch);
    public static List<Note> Notes(ulong seed)
    {
        var r = new Rng(seed); int[][] scales = [[0, 2, 4, 7, 9], [0, 3, 5, 7, 10], [0, 2, 4, 5, 7, 9, 11], [0, 2, 3, 7, 8]]; var scale = scales[(int)(r.Unit() * 3.999f)]; double root = 261.63 * Math.Pow(2, (int)(r.Unit() * 11.999f) / 12.0), beat = 0.11 + 0.07 * r.Unit(); int count = 4 + (int)(r.Unit() * 3.999f), step = (int)(r.Unit() * scale.Length); double at = 0; var l = new List<Note>();
        double[] lengths = [1, 1, 0.5, 1.5];
        for (int i = 0; i < count; i++)
        {
            double len = beat * (i == count - 1 ? 2.6 : lengths[(int)(r.Unit() * 3.999f)]); int s = i == count - 1 ? r.Unit() < 0.6f ? scale.Length : 0 : step; int octave = s >= scale.Length ? 1 : 0; l.Add(new(at, len, root * Math.Pow(2, octave + scale[s % scale.Length] / 12.0))); at += len;
            step = Math.Clamp(step + (r.Unit() < 0.5f ? -1 : 1) * (1 + (int)(r.Unit() * 2.999f)), 0, scale.Length * 2 - 2);
        }
        return l;
    }

    /// <summary>The melody as a sound file: 16 bit, one channel. About a second long.</summary>
    public static byte[] Wav(ulong seed)
    {
        var notes = Notes(seed); int voice = (int)((seed >> 56) % 5); double end = notes[^1].At + notes[^1].Length + 0.35; var mix = new double[(int)(end * Rate)];
        // Bell, marimba, flute, plucked string and toy piano: overtones with their strength and how fast they fade.
        (double Ratio, double Level, double Fade)[] tones = voice switch { 0 => [(1, 1, 3.5), (2.76, .45, 6), (5.4, .2, 10)], 1 => [(1, 1, 9), (3.93, .3, 22)], 2 => [(1, 1, 1.2), (2, .22, 1.6), (3, .07, 2.2)], 3 => [(1, 1, 5), (2, .5, 7), (3, .3, 9), (4, .16, 12)], _ => [(1, 1, 6), (2.01, .5, 8), (4.98, .14, 16)] };
        foreach (var n in notes)
        {
            int from = (int)(n.At * Rate), to = Math.Min(mix.Length, (int)((n.At + n.Length + 0.33) * Rate)); double attack = voice == 2 ? 0.04 : 0.004;
            for (int i = from; i < to; i++)
            {
                double t = (i - from) / (double)Rate, left = (to - i) / (double)Rate, env = Math.Min(1, t / attack) * Math.Min(1, left / 0.08) * (voice == 2 && t > n.Length ? Math.Exp(-(t - n.Length) * 14) : 1), v = 0;
                foreach (var (ratio, level, fade) in tones) if (n.Pitch * ratio < Rate * 0.45) v += level * Math.Exp(-t * fade) * Math.Sin(2 * Math.PI * n.Pitch * ratio * t); mix[i] += v * env;
            }
        }
        double peak = mix.Max(Math.Abs); var b = new MemoryStream(); var w = new BinaryWriter(b); int bytes = mix.Length * 2; w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
        foreach (double v in mix) w.Write((short)(v / Math.Max(peak, 1e-9) * 0.8 * short.MaxValue)); w.Flush(); return b.ToArray();
    }
}
