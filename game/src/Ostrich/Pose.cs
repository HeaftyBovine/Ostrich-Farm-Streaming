using System;

namespace OstrichFarm.Game.Ostriches;

/// <summary>Animation channels. A pose is one value per channel, so any two poses can be blended.</summary>
public enum Ch
{
    BodyX, BodyY, BodyZ, BodyPitch, BodyYaw, BodyRoll,
    Neck1, Neck2, Neck3, Neck4, HeadPitch, NeckYaw, NeckRoll, HeadYaw, HeadRoll, Jaw, Lid,
    WingOutL, WingOutR, WingUpL, WingUpR, TailPitch, TailYaw,
    FootLX, FootLY, FootLZ, FootLPitch, FootRX, FootRY, FootRZ, FootRPitch, ThighL, ThighR,
    Count,
}

public sealed class Pose
{
    public readonly float[] V = new float[(int)Ch.Count];
    public float this[Ch c] { get => V[(int)c]; set => V[(int)c] = value; }
    public void Clear() => Array.Clear(V);
    public void CopyFrom(Pose p) => Array.Copy(p.V, V, V.Length);
    public void BlendFrom(Pose from, float t) { for (int i = 0; i < V.Length; i++) V[i] = from.V[i] + (V[i] - from.V[i]) * t; }
    /// <summary>Bends the neck: positive leans forward and down. Head pitch is separate.</summary>
    public void Neck(float a, float b, float c, float d, float head) { this[Ch.Neck1] += a; this[Ch.Neck2] += b; this[Ch.Neck3] += c; this[Ch.Neck4] += d; this[Ch.HeadPitch] += head; }
    public void Wings(float outward, float up) { this[Ch.WingOutL] += outward; this[Ch.WingOutR] += outward; this[Ch.WingUpL] += up; this[Ch.WingUpR] += up; }
    public void Feet(Ch axis, float v) { this[axis] += v; this[axis + 4] += v; }
}
