using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Twitch;

namespace OstrichFarm.Game.Systems;

/// <summary>Stores the Twitch token in a file that only this Windows account can decrypt (Windows Data Protection).</summary>
public sealed class WindowsVault(string path) : ITokenVault
{
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Size; public nint Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CryptProtectData(ref Blob input, string? about, nint entropy, nint reserved, nint prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CryptUnprotectData(ref Blob input, nint about, nint entropy, nint reserved, nint prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint p);
    private const int NoPrompt = 1;

    /// <summary>Elsewhere there is no such protection, so the token is only kept until the app closes.</summary>
    public static ITokenVault ForThisComputer(string folder) => OperatingSystem.IsWindows() ? new WindowsVault(Path.Combine(folder, "twitch.dat")) : new MemoryVault();

    private static byte[] Convert(byte[] data, bool protect)
    {
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var input = new Blob { Size = data.Length, Data = pin.AddrOfPinnedObject() }; bool ok = protect ? CryptProtectData(ref input, "Ostrich Farm", 0, 0, 0, NoPrompt, out var output) : CryptUnprotectData(ref input, 0, 0, 0, 0, NoPrompt, out output);
            if (!ok) throw new IOException($"Windows data protection failed ({Marshal.GetLastWin32Error()})."); var result = new byte[output.Size]; Marshal.Copy(output.Data, result, 0, output.Size); LocalFree(output.Data); return result;
        }
        finally { pin.Free(); Array.Clear(data); }
    }
    public TwitchToken? Load() { try { return File.Exists(path) ? JsonSerializer.Deserialize<TwitchToken>(Convert(File.ReadAllBytes(path), false)) : null; } catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { GameLog.Warn("Twitch", $"The saved sign-in could not be read. {e.Message}"); return null; } }
    public void Save(TwitchToken t) { try { string tmp = path + ".new"; File.WriteAllBytes(tmp, Convert(JsonSerializer.SerializeToUtf8Bytes(t), true)); File.Move(tmp, path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GameLog.Warn("Twitch", $"The sign-in could not be saved, so you will have to sign in again next time. {e.Message}"); } }
    public void Clear() { try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GameLog.Warn("Twitch", e.Message); } }
}
