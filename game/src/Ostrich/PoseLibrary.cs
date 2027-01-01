using System;
using static System.MathF;

namespace OstrichFarm.Game.Ostriches;

/// <summary>
/// Every animation as a function of time. Poses are computed, not clip playback, so each ostrich has its
/// own timing and variation and no two move in step. Unknown names fall back to idle.
/// t: seconds in this animation. s: a constant per ostrich (0..1).
/// </summary>
public static class PoseLibrary
{
    public static void Evaluate(string name, Pose p, float t, float s, int variant)
    {
        switch (name)
        {
            case "look_around": Stand(p, t, s); Glance(p, t * 1.1f, s + 0.3f, 1.25f); p.Neck(-.05f, -.05f, 0, 0, 0); break;
            case "rest": Sit(p); Glance(p, t * 0.6f, s, 0.7f); p.Neck(.05f, .1f, 0, 0, 0); Breathe(p, t, s, 1.2f); break;
            case "sleep": Sleep(p, t, s); break;
            case "eat": Feed(p, t, s, 0.62f, false); break;
            case "drink": Feed(p, t, s, 0.62f, true); break;
            case "peck": Feed(p, t, s, 1f, false); break;
            case "investigate": Investigate(p, t, s); break;
            case "stretch": Stretch(p, t); break;
            case "preen": Preen(p, t, s, variant); break;
            case "dust_bathe": DustBathe(p, t, s); break;
            case "dance": Dance(p, t, s, variant); break;
            case "socialize": Socialize(p, t, s, variant); break;
            case "observe": Observe(p, t, s); break;
            case "alert": Stand(p, t, s); p.Neck(-.12f, -.12f, -.05f, 0, .05f); Glance(p, t * 1.8f, s, 1.1f); p.Wings(.12f, .08f); break;
            case "flap": Stand(p, t, s); p.Neck(-.1f, -.1f, 0, 0, -.1f); p.Wings(1.15f, .25f + .75f * Sin(t * 13)); p[Ch.BodyY] += .03f * Sin(t * 13); p[Ch.Jaw] = .3f; break;
            case "perch": Perch(p, t, s, variant); break;
            case "twirl": Twirl(p, t); break;
            // Up a wall: running legs, and wings that help along.
            case "climb": Move(p, t * 1.9f, 3.4f, s); p.Wings(1.05f, .30f + .75f * Sin(t * 19)); p.Neck(-.10f, -.12f, 0, 0, -.12f); p[Ch.Jaw] = .25f; break;
            case "kick": Kick(p, t, variant); break;
            default: Stand(p, t, s); Glance(p, t, s, 0.8f); break;
        }
    }

    // ---- Building blocks -------------------------------------------------------------------------

    private static float Hash(float n) { float v = Sin(n * 127.1f + 311.7f) * 43758.547f; return v - Floor(v); }
    private static float Smooth(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>Birds move their heads in quick jumps between still poses, never in sweeps.</summary>
    private static float Saccade(float t, float seed)
    {
        float i = Floor(t), f = t - i;
        return (Hash(i + seed * 57) + (Hash(i + 1 + seed * 57) - Hash(i + seed * 57)) * Smooth((f - .82f) / .18f)) * 2 - 1;
    }

    private static void Breathe(Pose p, float t, float s, float k = 1)
    {
        float b = Sin(t * (1.6f + s * .5f) + s * 9);
        p[Ch.BodyY] += .007f * k * b; p[Ch.Neck1] += .012f * k * b; p[Ch.TailPitch] += .03f * b;
    }

    private static void Glance(Pose p, float t, float s, float amount)
    {
        float yaw = Saccade(t * .55f + s * 13, s) * amount;
        p[Ch.NeckYaw] += yaw * .55f; p[Ch.HeadYaw] += yaw * .6f;
        p[Ch.HeadPitch] += Saccade(t * .7f + s * 31, s + .5f) * .16f; p[Ch.HeadRoll] += Saccade(t * .4f + s * 7, s + .9f) * .16f * amount;
        // Blinking.
        float b = (t * .37f + s * 5) % 1f; if (b < .035f) p[Ch.Lid] = 1;
    }

    public static void Stand(Pose p, float t, float s)
    {
        Breathe(p, t, s);
        float sway = Sin(t * .5f + s * 20) * .035f;
        p[Ch.BodyX] += sway; p[Ch.BodyRoll] += -sway * .5f;
        p.Feet(Ch.FootLZ, 0); p[Ch.FootLZ] += .05f * (s - .5f); p[Ch.FootRZ] -= .05f * (s - .5f);
        p[Ch.TailYaw] += .08f * Sin(t * 1.1f + s * 4);
    }

    private static void Sit(Pose p, float k = 1)
    {
        p[Ch.BodyY] -= .83f * k; p[Ch.BodyPitch] += -.04f * k;
        p.Feet(Ch.FootLZ, .30f * k); p[Ch.FootLX] += .07f * k; p[Ch.FootRX] -= .07f * k;
        p[Ch.ThighL] -= .75f * k; p[Ch.ThighR] -= .75f * k;
        p[Ch.TailPitch] += .25f * k;
    }

    private static void Sleep(Pose p, float t, float s)
    {
        Sit(p); Breathe(p, t * .55f, s, 2.2f);
        // Neck laid forward along the ground, as wild ostriches do. Now and then the head comes up for a look.
        float cycle = (t * .045f + s) % 1f, up = Smooth((cycle - .90f) / .02f) * (1 - Smooth((cycle - .97f) / .02f));
        float d = 1 - up;
        p.Neck(1.45f * d, .62f * d, -.12f * d, -.38f * d, -.05f * d);
        p[Ch.NeckYaw] += (s - .5f) * .9f * d; p[Ch.Lid] = Math.Max(d, p[Ch.Lid]); p[Ch.HeadYaw] += up * Sin(t * 1.3f) * .6f;
    }

    private static void Feed(Pose p, float t, float s, float depth, bool drink)
    {
        Stand(p, t, s);
        float period = drink ? 3.4f : 2.6f + s, f = (t / period + s) % 1f, i = Floor(t / period + s);
        // Down for a few pecks, then up to swallow.
        float down = Smooth(f / .14f) * (1 - Smooth((f - .72f) / .13f));
        float peck = drink ? .03f * Sin(t * 9) : .16f * MathF.Pow(Math.Abs(Sin(t * 5.2f + s * 6)), 3);
        float d = down * (1 - peck * .55f);
        p[Ch.BodyPitch] += (.10f + .20f * depth) * d; p[Ch.BodyY] -= (.02f + .16f * (depth - .5f)) * d;
        p.Neck((1.02f + .32f * depth) * d, .50f * d * (.6f + .4f * depth), .30f * d * depth, .12f * d, (-.62f + .30f * depth) * d);
        p[Ch.NeckYaw] += (Hash(i + s * 9) - .5f) * .5f * down;
        p[Ch.TailPitch] += .25f * d;
        float swallow = Smooth((f - .84f) / .04f) * (1 - Smooth((f - .96f) / .04f));
        if (drink) { p.Neck(-.12f * swallow, -.1f * swallow, 0, 0, -.65f * swallow); p[Ch.Jaw] += .25f * swallow * Math.Abs(Sin(t * 10)); }
        else { p[Ch.HeadPitch] -= .15f * swallow; p[Ch.Jaw] += (.35f * peck * 6 * down) + .22f * swallow * Math.Abs(Sin(t * 11)); }
    }

    private static void Investigate(Pose p, float t, float s)
    {
        Stand(p, t, s);
        float k = Smooth(t / .6f), lean = .8f + .2f * Sin(t * .9f);
        p[Ch.BodyPitch] += .12f * k * lean; p.Neck(.62f * k * lean, .45f * k, -.05f, -.25f * k, -.35f * k);
        p[Ch.HeadRoll] += Saccade(t * .9f, s) * .7f * k; p[Ch.HeadYaw] += Saccade(t * .8f, s + .4f) * .5f * k; p[Ch.NeckYaw] += Saccade(t * .5f, s + .2f) * .3f;
    }

    private static void Stretch(Pose p, float t)
    {
        // One leg and the wing on the same side, then a tall neck stretch.
        float a = Smooth(t / .6f) * (1 - Smooth((t - 1.6f) / .5f)), b = Smooth((t - 1.9f) / .4f) * (1 - Smooth((t - 3.1f) / .4f));
        p[Ch.FootLZ] -= .52f * a; p[Ch.FootLY] += .20f * a; p[Ch.FootLPitch] += 1.0f * a; p[Ch.BodyPitch] += .16f * a; p[Ch.BodyX] -= .10f * a; p[Ch.BodyRoll] += .05f * a;
        p[Ch.WingOutL] += 1.25f * a; p[Ch.WingUpL] += .1f * a; p.Neck(.25f * a, .1f * a, 0, -.1f * a, -.1f * a);
        p.Neck(-.16f * b, -.16f * b, -.12f * b, 0, -.35f * b); p[Ch.BodyY] += .04f * b; p[Ch.BodyPitch] -= .08f * b; p[Ch.Jaw] += .8f * b; p[Ch.Lid] = b; p.Wings(.7f * b, .5f * b);
    }

    private static void Preen(Pose p, float t, float s, int variant)
    {
        Stand(p, t, s);
        float side = variant % 2 == 0 ? 1 : -1, k = Smooth(t / .7f), n = Math.Abs(Sin(t * 8)) * Smooth(Sin(t * 1.3f) + .6f);
        p[Ch.NeckYaw] += side * 2.9f * k; p[Ch.HeadYaw] += side * .35f * k;
        p.Neck(-.10f * k, .25f * k, .55f * k, .50f * k + .06f * n, .50f * k + .12f * n);
        p[side > 0 ? Ch.WingOutL : Ch.WingOutR] += .35f * k; p[side > 0 ? Ch.WingUpL : Ch.WingUpR] += .15f * k; p[Ch.Jaw] += .25f * n; p[Ch.BodyRoll] -= side * .03f * k;
    }

    private static void DustBathe(Pose p, float t, float s)
    {
        float k = Smooth(t / .9f); Sit(p, k);
        float w = t * 7 + s * 6, burst = Smooth(Sin(t * .9f + s * 3) + .55f);
        p[Ch.BodyRoll] += .20f * Sin(t * 2.3f) * k; p[Ch.BodyYaw] += .16f * Sin(t * 1.7f) * k;
        p[Ch.WingOutL] += 1.0f * k; p[Ch.WingOutR] += 1.0f * k; p[Ch.WingUpL] += (-.15f + .55f * Sin(w)) * burst * k; p[Ch.WingUpR] += (-.15f + .55f * Sin(w + 1.6f)) * burst * k;
        p.Neck((.35f + .25f * Sin(t * 2.1f)) * k, .35f * k, .1f, -.1f, -.3f * k); p[Ch.NeckYaw] += .9f * Sin(t * 1.9f) * k; p[Ch.TailYaw] += .3f * Sin(w) * k; p[Ch.Lid] = .6f * burst;
    }

    private static void Dance(Pose p, float t, float s, int variant)
    {
        float beat = t * 2 * PI * 1.05f;
        switch (variant % 3)
        {
            case 0: // Kantling: the real courtship dance. Crouched, wings rowing in turn, neck swinging.
                float k = Smooth(t / .6f); p[Ch.BodyY] -= .40f * k; p.Feet(Ch.FootLZ, .06f * k);
                float r = Sin(beat * .5f);
                p[Ch.BodyRoll] += .17f * r * k; p[Ch.BodyYaw] += .12f * r * k; p[Ch.WingOutL] += 1.25f * k; p[Ch.WingOutR] += 1.25f * k;
                p[Ch.WingUpL] += (.35f + .65f * r) * k; p[Ch.WingUpR] += (.35f - .65f * r) * k;
                p.Neck(-.25f * k, -.1f, 0, .1f, .1f); p[Ch.NeckRoll] += .55f * r * k; p[Ch.HeadRoll] -= .3f * r * k; p[Ch.TailPitch] += .5f * k; break;
            case 1: // Two-step: hips and feet on the beat.
                float l = Math.Max(0, Sin(beat)), q = Math.Max(0, -Sin(beat));
                p[Ch.BodyX] += .11f * Sin(beat); p[Ch.BodyRoll] -= .13f * Sin(beat); p[Ch.BodyY] += -.10f + .07f * Abs(Cos(beat));
                p[Ch.FootRY] += .30f * l; p[Ch.FootRZ] += .12f * l; p[Ch.FootRPitch] += .5f * l; p[Ch.FootLY] += .30f * q; p[Ch.FootLZ] += .12f * q; p[Ch.FootLPitch] += .5f * q;
                p.Neck(.16f * Sin(beat * 2), 0, -.16f * Sin(beat * 2), 0, .1f * Sin(beat * 2 + .5f)); p[Ch.NeckRoll] += .18f * Sin(beat); p.Wings(.5f + .2f * Sin(beat * 2), .3f + .2f * Sin(beat * 2)); p[Ch.TailYaw] += .55f * Sin(beat); break;
            default: // Head bang: the whole neck snaps down on the beat.
                float h = MathF.Pow(.5f + .5f * Sin(beat), 2);
                p[Ch.BodyY] -= .07f + .07f * h; p[Ch.BodyPitch] += .10f * h; p.Neck(-.10f + .55f * h, .40f * h, .25f * h, .1f * h, -.35f * h);
                p.Wings(.35f + .35f * h, .15f + .3f * h); p[Ch.TailPitch] += .6f * h; p[Ch.HeadRoll] += .15f * Sin(beat * .5f); break;
        }
    }

    private static void Socialize(Pose p, float t, float s, int variant)
    {
        Stand(p, t, s);
        // Take turns: half the birds start talking, the other half listening.
        float turn = Smooth(Sin(t * 1.5f + (variant % 2) * PI) * 2 + .5f);
        p[Ch.Jaw] += .5f * turn * Math.Abs(Sin(t * 9 + s)); p.Neck(.14f * Sin(t * 4.2f) * turn, 0, -.12f * Sin(t * 4.2f) * turn, 0, .14f * Sin(t * 4.2f + 1) * turn);
        p[Ch.HeadRoll] += (1 - turn) * .35f * Saccade(t * .8f, s); p.Wings(.18f * turn * Math.Abs(Sin(t * 3)), .1f * turn);
        Glance(p, t, s, .25f);
    }

    private static void Observe(Pose p, float t, float s)
    {
        Stand(p, t, s);
        float lean = Smooth(t / 1.2f);
        p[Ch.BodyPitch] += .08f * lean; p.Neck(.22f * lean, .05f, -.12f * lean, -.05f, .02f);
        p[Ch.HeadRoll] += Saccade(t * .75f, s) * .6f; p[Ch.HeadYaw] += Saccade(t * .5f, s + .3f) * .18f;
        float b = (t * .45f + s * 5) % 1f; if (b < .035f) p[Ch.Lid] = 1;
    }

    private static void Kick(Pose p, float t, int variant)
    {
        // Wind up, strike forward (ostriches kick forward, not back), recover.
        float wind = Smooth(t / .45f) * (1 - Smooth((t - .5f) / .1f)), hit = Smooth((t - .5f) / .1f) * (1 - Smooth((t - .85f) / .5f)); bool left = variant % 2 == 0;
        float z = -.22f * wind + .95f * hit, y = .42f * wind + .78f * hit;
        p[left ? Ch.FootLZ : Ch.FootRZ] += z; p[left ? Ch.FootLY : Ch.FootRY] += y; p[left ? Ch.FootLPitch : Ch.FootRPitch] += .6f * wind - .9f * hit; p[left ? Ch.ThighL : Ch.ThighR] -= .5f * wind + .8f * hit;
        p[Ch.BodyPitch] += .10f * wind - .22f * hit; p[Ch.BodyX] += (left ? -.11f : .11f) * Math.Max(wind, hit); p[Ch.BodyY] -= .05f * wind;
        p.Neck(.1f * wind - .25f * hit, .1f * wind, 0, -.1f * hit, .3f * hit); p.Wings(.9f * Math.Max(wind * .6f, hit), .2f + .5f * hit); p[Ch.Jaw] += .6f * hit;
    }

    /// <summary>u: 0 to 1 through the jump. Crouch, leap with beating wings and tucked legs, soft landing.</summary>
    /// <summary>Held up between two fingers: neck long, legs dangling and paddling, wings trying to help now and then.</summary>
    public static void Held(Pose p, float t, float s, float hurry)
    {
        float k = 4.5f + 5 * hurry, a = Sin(t * k + s * 6), b = Sin(t * k + s * 6 + PI), flap = Smooth(Sin(t * 1.3f + s * 9) * 3 - 1.2f) + hurry; flap = Math.Min(1, flap);
        p.Feet(Ch.FootLY, -.03f); p[Ch.FootLZ] += .20f * a; p[Ch.FootRZ] += .20f * b; p[Ch.FootLY] += .12f * Math.Max(0, a); p[Ch.FootRY] += .12f * Math.Max(0, b); p[Ch.FootLPitch] += .6f + .35f * a; p[Ch.FootRPitch] += .6f + .35f * b; p[Ch.ThighL] -= .15f * a; p[Ch.ThighR] -= .15f * b;
        p[Ch.BodyPitch] += .22f; p[Ch.BodyRoll] += .05f * Sin(t * 2.1f); p.Wings(.35f + .7f * flap, .1f + flap * (.3f + .8f * Sin(t * 20))); p.Neck(-.22f, -.12f, -.05f, 0, .22f + .08f * Sin(t * 2.4f)); p[Ch.HeadYaw] += .5f * Sin(t * 1.7f + s); p[Ch.TailPitch] += .25f; p[Ch.Jaw] += .25f + .2f * Sin(t * 6) * hurry; if ((t * .4f + s * 5) % 1f < .04f) p[Ch.Lid] = 1;
    }

    public static void Jump(Pose p, float u, float t)
    {
        float crouch = Smooth(u / .16f) * (1 - Smooth((u - .22f) / .08f)), air = Smooth((u - .24f) / .10f) * (1 - Smooth((u - .74f) / .10f)), land = Smooth((u - .80f) / .05f) * (1 - Smooth((u - .87f) / .13f));
        p[Ch.BodyY] -= .42f * crouch + .34f * land; p[Ch.BodyPitch] += .16f * crouch - .10f * air + .12f * land;
        p.Feet(Ch.FootLY, .34f * air); p.Feet(Ch.FootLZ, .10f * air); p.Feet(Ch.FootLPitch, .7f * air); p[Ch.ThighL] -= .45f * air; p[Ch.ThighR] -= .35f * air;
        p.Wings(.5f * crouch + 1.25f * air + .8f * land, -.1f * crouch + (.35f + .75f * Sin(t * 22)) * air + .4f * land);
        p.Neck(.20f * crouch - .12f * air + .15f * land, .15f * crouch, -.10f * crouch, -.10f * land, -.15f * crouch + .1f * air); p[Ch.TailPitch] += .5f * air; p[Ch.Jaw] += .5f * air;
    }

    /// <summary>Standing on the fence: finds its balance, then talks and celebrates with both feet in place.</summary>
    private static void Perch(Pose p, float t, float s, int variant)
    {
        Breathe(p, t, s); p[Ch.FootLX] -= .05f; p[Ch.FootRX] += .05f;
        // Wobbles strongly at first and again now and then.
        float wob = MathF.Exp(-t * .8f) + .22f + .35f * MathF.Pow(Math.Max(0, Sin(t * .55f + s * 6)), 6), r = Sin(t * 3.4f) * .16f * wob;
        p[Ch.BodyRoll] += r; p[Ch.BodyX] -= r * .45f; p[Ch.NeckRoll] -= r * 1.6f; p[Ch.WingOutL] += .35f + 1.1f * wob; p[Ch.WingOutR] += .35f + 1.1f * wob; p[Ch.WingUpL] += .10f + .5f * wob - r * 2.4f; p[Ch.WingUpR] += .10f + .5f * wob + r * 2.4f;
        // Turns between talking to the camera and a little dance.
        float cycle = (t / 7f + s) % 1f, dance = Smooth((cycle - .55f) / .06f) * (1 - Smooth((cycle - .94f) / .06f)) * Smooth(t - 1.5f), talk = 1 - dance, beat = t * 2 * PI * 1.05f;
        p[Ch.Jaw] += .55f * talk * Math.Abs(Sin(t * 9.5f + s)) * Smooth(Sin(t * 2.1f) * 3 + 1.6f); p.Neck(.05f * talk * Sin(t * 4.2f), 0, -.04f * talk * Sin(t * 4.2f), 0, .10f * talk * Sin(t * 4.2f + 1)); p[Ch.HeadRoll] += talk * Saccade(t * .8f, s) * .35f; p[Ch.HeadYaw] += talk * Saccade(t * .6f, s + .3f) * .3f;
        float b = .5f + .5f * Sin(beat); p[Ch.BodyY] -= dance * (.05f + .12f * b); p.Wings(dance * .7f, dance * (.1f + .7f * b));
        if (variant % 2 == 0) p.Neck(dance * .42f * b, dance * .3f * b, dance * .1f * b, 0, dance * -.35f * b); else { p[Ch.NeckRoll] += dance * .7f * Sin(beat * .5f); p[Ch.TailYaw] += dance * .5f * Sin(beat); }
        p[Ch.TailPitch] += .15f + dance * .4f * b; float k = (t * .37f + s * 5) % 1f; if (k < .035f) p[Ch.Lid] = 1;
    }

    /// <summary>A pirouette: up on one leg in the middle of the rail, wings wide, head high.</summary>
    private static void Twirl(Pose p, float t)
    {
        float wave = Sin(t * 9) * .06f;
        p[Ch.BodyY] += .05f; p[Ch.BodyPitch] -= .06f; p[Ch.FootLX] -= .21f; p[Ch.FootRX] += .05f; p[Ch.FootRY] += .52f; p[Ch.FootRZ] += .10f; p[Ch.FootRPitch] += .9f; p[Ch.ThighR] -= .35f;
        p.Wings(1.15f, .42f + wave); p.Neck(-.12f, -.14f, -.04f, .04f, -.10f); p[Ch.TailPitch] += .55f; p[Ch.Jaw] += .25f; p[Ch.HeadRoll] += .10f * Sin(t * 2.4f);
    }

    /// <summary>For the talking head. Syllables come in groups with short breaks, and the head stresses some of them.</summary>
    public static void Talk(Pose p, float t, float s, float talk)
    {
        Stand(p, t, s); Glance(p, t * .8f, s, .22f); p.Neck(-.10f, -.08f, 0, .02f, .02f);
        float beat = t * 6.2f + s * 9, n = Floor(beat), open = Sin(PI * (beat - n)), pause = Hash(Floor(n / 5) + s) < .22f ? .15f : 1, loud = .35f + .65f * Hash(n + s * 31), stress = Sin(t * 2.6f + s * 6) * .5f + .5f;
        p[Ch.Jaw] += talk * pause * loud * open * 1.15f; p[Ch.HeadPitch] += talk * (.05f * open * loud + .10f * Sin(t * 3.1f) * stress); p[Ch.HeadRoll] += talk * .09f * Sin(t * 1.7f + s * 4); p[Ch.Neck2] += talk * .05f * Sin(t * 3.1f + .6f); p[Ch.NeckYaw] += talk * .08f * Sin(t * 1.15f);
    }

    // ---- Locomotion ------------------------------------------------------------------------------

    /// <summary>Stride length in metres at a given speed. The gait phase advances by speed / stride, so planted feet do not slide.</summary>
    public static float Stride(float v) => 1.15f + .50f * Math.Min(v, 9);

    public static void Move(Pose p, float phase, float v, float s)
    {
        float run = Smooth((v - 1.6f) / 2.6f), stride = Stride(v), duty = .62f - .27f * run;
        Leg(p, Ch.FootLX, Ch.ThighL, phase, stride, duty, run, v); Leg(p, Ch.FootRX, Ch.ThighR, phase + .5f, stride, duty, run, v);
        float c = phase * 2 * PI;
        p[Ch.BodyY] += -.05f - .06f * run + (.022f + .05f * run) * Sin(c * 2 + .6f); p[Ch.BodyX] += .035f * (1 - run) * Sin(c); p[Ch.BodyRoll] += (.045f - .02f * run) * Sin(c); p[Ch.BodyYaw] += .05f * Cos(c);
        p[Ch.BodyPitch] += .03f + .05f * run;
        // Slow walkers bob the head; at speed the neck leans forward and steadies.
        p.Neck(.05f + .16f * run + .06f * (1 - run) * Sin(c * 2), .02f, -.10f * run - .05f * (1 - run) * Sin(c * 2 + .4f), -.04f * run, -.05f * run);
        p[Ch.NeckYaw] -= .05f * Cos(c);
        float sprint = Smooth((v - 5) / 2.5f);
        p.Wings(.10f * run + .55f * sprint, .05f * run + .22f * sprint + .10f * run * Sin(c * 2)); p[Ch.TailPitch] += .15f * run + .06f * Sin(c * 2); p[Ch.Jaw] += .35f * sprint;
        float b = (phase * .21f + s * 5) % 1f; if (b < .03f) p[Ch.Lid] = 1;
    }

    private static void Leg(Pose p, Ch foot, Ch thigh, float phase, float stride, float duty, float run, float v)
    {
        float f = phase - Floor(phase), reach = stride * duty * .5f;
        if (f < duty) { p[foot + 2] += reach - 2 * reach * (f / duty); p[foot + 3] += Smooth((f / duty - .75f) / .25f) * (.5f + .3f * run); return; }
        float u = (f - duty) / (1 - duty), e = Smooth(u);
        p[foot + 2] += -reach + 2 * reach * e; p[foot + 1] += Sin(PI * u) * (.20f + .34f * run) * Math.Min(1, v); p[foot + 3] += (.9f + .5f * run) * Sin(PI * Math.Min(1, u * 1.25f)) * (1 - u) - .25f * u * run;
        p[thigh] -= .35f * Sin(PI * u) * (.5f + run);
    }
}
