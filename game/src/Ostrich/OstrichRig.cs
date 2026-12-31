using System;
using Godot;

namespace OstrichFarm.Game.Ostriches;

/// <summary>Turns a Pose into bone rotations. Legs are solved with two-bone IK so feet stay where the pose puts them.</summary>
public sealed class OstrichRig
{
    private readonly Skeleton3D _sk;
    private readonly int _body, _head, _jaw, _lid, _tail;
    private readonly int[] _neck = new int[4], _wing = new int[2], _tip = new int[2], _thigh = new int[2], _shin = new int[2], _foot = new int[2], _toe = new int[2];
    private readonly Vector3 _bodyRest, _hip, _toeRest;
    private readonly float _thighLen, _shinLen, _footLen, _thighA, _shinA, _footA;

    public OstrichRig(Skeleton3D sk)
    {
        _sk = sk;
        _body = B("body"); _head = B("head"); _jaw = B("jaw"); _lid = B("lid"); _tail = B("tail");
        for (int i = 0; i < 4; i++) _neck[i] = B($"neck{i + 1}");
        for (int i = 0; i < 2; i++) { string s = i == 0 ? "L" : "R"; _wing[i] = B("wing" + s); _tip[i] = B("tip" + s); _thigh[i] = B("thigh" + s); _shin[i] = B("shin" + s); _foot[i] = B("foot" + s); _toe[i] = B("toe" + s); }
        _bodyRest = _sk.GetBoneRest(_body).Origin; _hip = _sk.GetBoneRest(_thigh[0]).Origin;
        var (k, a, t) = (_sk.GetBoneRest(_shin[0]).Origin, _sk.GetBoneRest(_foot[0]).Origin, _sk.GetBoneRest(_toe[0]).Origin);
        (_thighLen, _shinLen, _footLen) = (Len(k), Len(a), Len(t)); (_thighA, _shinA, _footA) = (Angle(k), Angle(a), Angle(t));
        _toeRest = _bodyRest + _hip + k + a + t;
    }

    private int B(string n) { int i = _sk.FindBone(n); return i >= 0 ? i : throw new InvalidOperationException($"ostrich.glb has no bone named '{n}'"); }
    private static float Len(Vector3 v) => Mathf.Sqrt(v.Y * v.Y + v.Z * v.Z);
    private static float Angle(Vector3 v) => Mathf.Atan2(v.Z, v.Y);
    private static float Wrap(float a) => Mathf.Wrap(a, -Mathf.Pi, Mathf.Pi);
    private static Quaternion Rx(float a) => new(Vector3.Right, a);
    private static Quaternion Ry(float a) => new(Vector3.Up, a);
    private static Quaternion Rz(float a) => new(Vector3.Back, a);

    public void Apply(Pose p)
    {
        float pitch = p[Ch.BodyPitch], roll = p[Ch.BodyRoll], yaw = p[Ch.BodyYaw];
        var bodyPos = _bodyRest + new Vector3(p[Ch.BodyX], p[Ch.BodyY], p[Ch.BodyZ]); var bodyRot = Ry(yaw) * Rx(pitch) * Rz(roll);
        _sk.SetBonePosePosition(_body, bodyPos); _sk.SetBonePoseRotation(_body, bodyRot);

        float ny = p[Ch.NeckYaw] / 4, nr = p[Ch.NeckRoll] / 4;
        // Yaw first, then pitch: a turned neck bends in the direction it is facing.
        for (int i = 0; i < 4; i++) _sk.SetBonePoseRotation(_neck[i], Ry(ny * (1.5f - .33f * i)) * Rx(p[Ch.Neck1 + i]) * Rz(nr));
        _sk.SetBonePoseRotation(_head, Ry(p[Ch.HeadYaw]) * Rx(p[Ch.HeadPitch]) * Rz(p[Ch.HeadRoll]));
        _sk.SetBonePoseRotation(_jaw, Rx(p[Ch.Jaw] * .55f));
        _sk.SetBonePoseScale(_lid, Vector3.One * (p[Ch.Lid] > .5f ? 1f : .001f));
        _sk.SetBonePoseRotation(_tail, Ry(p[Ch.TailYaw]) * Rx(p[Ch.TailPitch]));

        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? 1 : -1, open = p[Ch.WingOutL + i], up = p[Ch.WingUpL + i];
            _sk.SetBonePoseRotation(_wing[i], Rz(side * up) * Ry(-side * open)); _sk.SetBonePoseRotation(_tip[i], Rz(side * up * .5f) * Ry(-side * open * .35f));
            SolveLeg(i, side, bodyPos, pitch, roll, p);
        }
    }

    private void SolveLeg(int i, float side, Vector3 body, float pitch, float roll, Pose p)
    {
        Ch f = i == 0 ? Ch.FootLX : Ch.FootRX;
        float c = Mathf.Cos(pitch), s = Mathf.Sin(pitch), hx = _hip.X;
        float hipY = body.Y + _hip.Y * c - _hip.Z * s + side * hx * Mathf.Sin(roll), hipZ = body.Z + _hip.Y * s + _hip.Z * c;
        float tY = _toeRest.Y + p[f + 1], tZ = _toeRest.Z + p[f + 2];

        float thigh = Math.Clamp(-.38f * (tZ - _toeRest.Z) + p[i == 0 ? Ch.ThighL : Ch.ThighR], -1.5f, .7f);
        float kY = hipY + _thighLen * Mathf.Cos(_thighA + thigh), kZ = hipZ + _thighLen * Mathf.Sin(_thighA + thigh);
        float dY = tY - kY, dZ = tZ - kZ, d = Math.Clamp(Mathf.Sqrt(dY * dY + dZ * dZ), Math.Abs(_shinLen - _footLen) + .05f, (_shinLen + _footLen) * .998f);
        float dir = Mathf.Atan2(dZ, dY), bend = Mathf.Acos(Math.Clamp((_shinLen * _shinLen + d * d - _footLen * _footLen) / (2 * _shinLen * d), -1, 1));
        // The visible backward "knee" of a bird is its ankle, so the joint always folds towards the tail.
        float shin = dir + bend, aY = kY + _shinLen * Mathf.Cos(shin), aZ = kZ + _shinLen * Mathf.Sin(shin), foot = Mathf.Atan2(tZ - aZ, tY - aY);

        float gShin = Wrap(shin - _shinA), gFoot = Wrap(foot - _footA);
        // Keep the foot under its sideways target while the body sways or rolls above it.
        float legLen = Math.Max(.35f, hipY - tY), lateral = -roll + Mathf.Atan2(side * p[f] * side - p[Ch.BodyX], legLen);
        _sk.SetBonePoseRotation(_thigh[i], Rz(lateral) * Rx(thigh - pitch)); _sk.SetBonePoseRotation(_shin[i], Rx(gShin - thigh)); _sk.SetBonePoseRotation(_foot[i], Rx(gFoot - gShin));
        _sk.SetBonePoseRotation(_toe[i], Rx(p[f + 3] - gFoot) * Rz(-lateral - roll));
    }
}
