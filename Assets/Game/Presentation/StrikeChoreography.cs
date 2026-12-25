using UnityEngine;

namespace Riftbound
{
    internal enum Ease : byte { Linear, In, Out, InOut, Snap, Back }

    /// <summary>The limb that delivers a move (drives trails and impact sparks).</summary>
    internal enum Limb : byte { LeadHand, RearHand, LeadFoot, RearFoot }

    /// <summary>
    /// One authored key pose of a move, in lead-relative terms: x points to the lead side, and positive yaw/roll
    /// turn or tilt the lead side forward/down. The rig mirrors it for the actual lead side (orthodox or southpaw).
    /// Hip offset and feet are in hip heights (h); hands are in arm lengths (A) from the shoulder centre in chest
    /// space; kick targets are in h from the thigh joint in hip space. Rotations are deltas on the guard stance.
    /// </summary>
    internal struct Key
    {
        public float T;           // -1 windup start, 0 contact, +1 recovery end
        public Ease Ease;         // easing used to arrive at this key
        public Vector3 Hip, HipRot, Chest, Head;
        public Vector3 LeadHand, RearHand, LeadElbow, RearElbow;
        public float LeadAim, RearAim;
        public Vector3 LeadFoot, RearFoot;
        public float LeadSettle, RearSettle;
        public float LeadFree, RearFree;
        public Vector3 LeadKick, RearKick, LeadKnee, RearKnee;
        public float KickAim;

        public static Key Lerp(in Key a, in Key b, float t) => new Key
        {
            T = Mathf.LerpUnclamped(a.T, b.T, t),
            Ease = b.Ease,
            Hip = Vector3.LerpUnclamped(a.Hip, b.Hip, t),
            HipRot = Vector3.LerpUnclamped(a.HipRot, b.HipRot, t),
            Chest = Vector3.LerpUnclamped(a.Chest, b.Chest, t),
            Head = Vector3.LerpUnclamped(a.Head, b.Head, t),
            LeadHand = Vector3.LerpUnclamped(a.LeadHand, b.LeadHand, t),
            RearHand = Vector3.LerpUnclamped(a.RearHand, b.RearHand, t),
            LeadElbow = Vector3.Lerp(a.LeadElbow, b.LeadElbow, t),
            RearElbow = Vector3.Lerp(a.RearElbow, b.RearElbow, t),
            LeadAim = Mathf.Clamp01(Mathf.LerpUnclamped(a.LeadAim, b.LeadAim, t)),
            RearAim = Mathf.Clamp01(Mathf.LerpUnclamped(a.RearAim, b.RearAim, t)),
            LeadFoot = Vector3.LerpUnclamped(a.LeadFoot, b.LeadFoot, t),
            RearFoot = Vector3.LerpUnclamped(a.RearFoot, b.RearFoot, t),
            LeadSettle = Mathf.Clamp01(Mathf.Lerp(a.LeadSettle, b.LeadSettle, t)),
            RearSettle = Mathf.Clamp01(Mathf.Lerp(a.RearSettle, b.RearSettle, t)),
            LeadFree = Mathf.Clamp01(Mathf.Lerp(a.LeadFree, b.LeadFree, t)),
            RearFree = Mathf.Clamp01(Mathf.Lerp(a.RearFree, b.RearFree, t)),
            LeadKick = Vector3.LerpUnclamped(a.LeadKick, b.LeadKick, t),
            RearKick = Vector3.LerpUnclamped(a.RearKick, b.RearKick, t),
            LeadKnee = Vector3.Lerp(a.LeadKnee, b.LeadKnee, t),
            RearKnee = Vector3.Lerp(a.RearKnee, b.RearKnee, t),
            KickAim = Mathf.Clamp01(Mathf.Lerp(a.KickAim, b.KickAim, t))
        };
    }

    /// <summary>A keyed move: chamber → strike → hold → recover.</summary>
    internal sealed class Move
    {
        public Key[] Keys;
        public Limb Limb;
        public float Height;    // aim height as a fraction of head height (1 = head, 0.7 = chest, 0.1 = shins)
        public bool Aerial;

        public Key Sample(float u, float snap)
        {
            var keys = Keys;
            if (u <= keys[0].T)
                return keys[0];
            for (int i = 1; i < keys.Length; i++)
            {
                if (u > keys[i].T)
                    continue;
                float span = Mathf.Max(0.0001f, keys[i].T - keys[i - 1].T);
                float s = Mathf.Clamp01((u - keys[i - 1].T) / span);
                return Key.Lerp(keys[i - 1], keys[i], Apply(keys[i].Ease, s, snap));
            }
            return keys[keys.Length - 1];
        }

        public static float Apply(Ease ease, float s, float snap)
        {
            switch (ease)
            {
                case Ease.In: return s * s * s;
                case Ease.Out: { float r = 1f - s; return 1f - r * r * r; }
                case Ease.InOut: return s * s * (3f - 2f * s);
                case Ease.Snap: return Mathf.Pow(s, snap);
                case Ease.Back:
                {
                    // Overshoot then settle: arrives past the key and springs back.
                    const float c = 1.9f;
                    float r = s - 1f;
                    return 1f + (c + 1f) * r * r * r + c * r * r;
                }
                default: return s;
            }
        }
    }

    /// <summary>
    /// The authored move library. Each hero gets its own copy built from its HeroStyle: guard hands, power,
    /// spin and hop flourishes are baked into the keys so the same move reads differently per fighter.
    /// </summary>
    internal static class StrikeChoreography
    {
        private static HeroStyle style;

        public static Move[] Build(HeroStyle s)
        {
            style = s;
            var moves = new Move[7];
            moves[(int)StrikeStyle.Jab] = Jab();
            moves[(int)StrikeStyle.Cross] = Cross();
            moves[(int)StrikeStyle.Roundhouse] = s.SpinningBackfist ? Backfist() : Roundhouse();
            moves[(int)StrikeStyle.Hammer] = Hammer(false);
            moves[(int)StrikeStyle.Uppercut] = Uppercut();
            moves[(int)StrikeStyle.Sweep] = Sweep();
            moves[(int)StrikeStyle.Dive] = s.Floats ? Hammer(true) : Dive();
            style = null;
            return moves;
        }

        private static readonly Vector3 LeadElbowGuard = new Vector3(0.45f, -1f, -0.25f);
        private static readonly Vector3 RearElbowGuard = new Vector3(-0.45f, -1f, -0.25f);

        /// <summary>Builds a key; anything left out is the hero's guard stance.</summary>
        private static Key K(float t, Ease e,
            Vector3? hip = null, Vector3? hipRot = null, Vector3? chest = null, Vector3? head = null,
            Vector3? lh = null, Vector3? rh = null, float lAim = 0f, float rAim = 0f,
            Vector3? lElbow = null, Vector3? rElbow = null,
            Vector3? lf = null, Vector3? rf = null, float? lSettle = null, float? rSettle = null,
            float lFree = 0f, float rFree = 0f, Vector3? lKick = null, Vector3? rKick = null,
            Vector3? lKnee = null, Vector3? rKnee = null, float kickAim = 0f)
        {
            float power = style.Power;
            float settle = t <= 0f ? 0f : Mathf.Clamp01(t / 0.7f);
            return new Key
            {
                T = t,
                Ease = e,
                Hip = (hip ?? Vector3.zero) * power,
                HipRot = Scale(hipRot ?? Vector3.zero, power),
                Chest = Scale(chest ?? Vector3.zero, power),
                Head = head ?? Vector3.zero,
                LeadHand = lh ?? style.LeadGuard,
                RearHand = rh ?? style.RearGuard,
                LeadAim = lAim,
                RearAim = rAim,
                LeadElbow = (lElbow ?? LeadElbowGuard).normalized,
                RearElbow = (rElbow ?? RearElbowGuard).normalized,
                LeadFoot = lf ?? Vector3.zero,
                RearFoot = rf ?? Vector3.zero,
                LeadSettle = lSettle ?? settle,
                RearSettle = rSettle ?? settle,
                LeadFree = lFree,
                RearFree = rFree,
                LeadKick = lKick ?? new Vector3(0.08f, -0.9f, 0.05f),
                RearKick = rKick ?? new Vector3(-0.08f, -0.9f, 0.05f),
                LeadKnee = (lKnee ?? Vector3.forward).normalized,
                RearKnee = (rKnee ?? Vector3.forward).normalized,
                KickAim = kickAim
            };
        }

        // Power exaggerates pitch and roll and ordinary twists, but never the full turns of spinning moves.
        private static Vector3 Scale(Vector3 euler, float power) =>
            new Vector3(euler.x * power, Mathf.Abs(euler.y) <= 130f ? euler.y * power : euler.y, euler.z * power);

        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        // ------------------------------------------------------------------ light chain

        /// <summary>Lead-hand jab: small step in, shoulder rolls over the chin, snaps out and back.</summary>
        private static Move Jab() => new Move
        {
            Limb = Limb.LeadHand, Height = 0.97f, Keys = new[]
            {
                K(-1f, Ease.Linear),
                K(-0.6f, Ease.Out, hip: V(0, -0.02f, -0.01f), hipRot: V(0, -6, 0), chest: V(5, -8, 0),
                    lh: style.LeadGuard + V(-0.04f, -0.04f, -0.08f), lf: V(0, 0.05f, 0.06f), lSettle: 0.35f),
                K(-0.18f, Ease.InOut, hip: V(0.01f, -0.035f, 0.04f), hipRot: V(0, 6, 0), chest: V(3, 12, -2),
                    lh: V(0.12f, 0.14f, 0.7f), lAim: 0.55f, lElbow: V(0.6f, -1f, 0f), lf: V(0, 0, 0.1f), lSettle: 1f),
                K(0f, Ease.Snap, hip: V(0.02f, -0.04f, 0.06f), hipRot: V(2, 14, 0), chest: V(2, 24, -5), head: V(0, -8, 3),
                    lh: V(0.04f, 0.1f, 1f), lAim: 1f, lElbow: V(0.7f, -1f, 0f), rh: style.RearGuard + V(0.04f, 0.02f, -0.04f),
                    lf: V(0, 0, 0.1f), lSettle: 1f),
                K(0.2f, Ease.Out, hip: V(0.02f, -0.04f, 0.06f), hipRot: V(2, 12, 0), chest: V(2, 20, -4), head: V(0, -6, 2),
                    lh: V(0.06f, 0.11f, 0.94f), lAim: 0.9f, lElbow: V(0.7f, -1f, 0f), lf: V(0, 0, 0.1f), lSettle: 1f),
                K(0.62f, Ease.InOut, hip: V(0, -0.02f, 0.02f), hipRot: V(0, 3, 0), chest: V(0, 5, 0),
                    lh: style.LeadGuard + V(0.02f, 0.02f, 0.06f), lf: V(0, 0, 0.05f), lSettle: 1f),
                K(1f, Ease.InOut)
            }
        };

        /// <summary>Rear-hand cross: hips and rear heel drive through, lead hand snaps back to the chin.</summary>
        private static Move Cross() => new Move
        {
            Limb = Limb.RearHand, Height = 0.95f, Keys = new[]
            {
                K(-1f, Ease.Linear),
                K(-0.6f, Ease.Out, hip: V(0.02f, -0.045f, -0.02f), hipRot: V(0, 16, 0), chest: V(5, 14, 2),
                    rh: V(-0.16f, 0.24f, 0.26f), lf: V(0, 0.05f, 0.05f), lSettle: 0.3f),
                K(-0.15f, Ease.In, hip: V(0, -0.05f, 0.05f), hipRot: V(0, -18, 0), chest: V(3, -18, 0),
                    rh: V(-0.06f, 0.14f, 0.72f), rAim: 0.6f, rElbow: V(-0.6f, -1f, 0f),
                    lf: V(0, 0, 0.12f), lSettle: 1f, rf: V(0.03f, 0, 0.04f)),
                K(0f, Ease.Snap, hip: V(-0.02f, -0.06f, 0.1f), hipRot: V(3, -40, 2), chest: V(5, -32, -4), head: V(0, 10, -3),
                    rh: V(0f, 0.08f, 1f), rAim: 1f, rElbow: V(-0.7f, -1f, 0.1f), lh: V(0.12f, 0.32f, 0.24f),
                    lf: V(0, 0, 0.12f), lSettle: 1f, rf: V(0.05f, 0.02f, 0.08f), rSettle: 0f),
                K(0.22f, Ease.Out, hip: V(-0.02f, -0.06f, 0.1f), hipRot: V(3, -36, 2), chest: V(4, -28, -3), head: V(0, 8, -2),
                    rh: V(0.01f, 0.09f, 0.95f), rAim: 0.9f, rElbow: V(-0.7f, -1f, 0.1f), lh: V(0.12f, 0.32f, 0.26f),
                    lf: V(0, 0, 0.12f), lSettle: 1f, rf: V(0.04f, 0.01f, 0.06f)),
                K(0.65f, Ease.InOut, hip: V(0, -0.03f, 0.04f), hipRot: V(0, -8, 0), chest: V(0, -6, 0),
                    lf: V(0, 0, 0.06f), lSettle: 1f, rf: V(0.01f, 0, 0.02f)),
                K(1f, Ease.InOut)
            }
        };

        /// <summary>
        /// Rear-leg turning kick: weight onto the lead leg, chamber the knee high, turn the hip over and whip the shin
        /// through the target while the torso leans away and the rear arm swings back for balance.
        /// </summary>
        private static Move Roundhouse()
        {
            float up = style.KickHeight;
            var keys = new[]
            {
                K(-1f, Ease.Linear),
                K(-0.55f, Ease.Out, hip: V(0.05f, -0.06f, 0f), hipRot: V(0, 16, 0), chest: V(2, 10, 0),
                    lf: V(-0.04f, 0, 0), lSettle: 0f, rf: V(0.02f, 0.06f, 0.06f), rSettle: 0f),
                K(-0.25f, Ease.InOut, hip: V(0.07f, 0f, 0.02f), hipRot: V(-4, -38, 8), chest: V(0, 26, -10), head: V(0, -6, 0),
                    rh: V(-0.3f, -0.3f, -0.15f), rElbow: V(-1f, -0.4f, -0.2f), lh: V(0.2f, 0.3f, 0.42f),
                    lf: V(-0.04f, 0, 0), lSettle: 0.5f, rFree: 1f, rKick: V(-0.42f, -0.28f * up, 0.38f), rKnee: V(-0.6f, 0.5f, 1f)),
                K(0f, Ease.Snap, hip: V(0.09f, 0.02f, 0.05f), hipRot: V(-8, -100, 20), chest: V(-6, 56, -24), head: V(0, 0, 8),
                    rh: V(-0.25f, -0.5f, -0.35f), rElbow: V(-1f, -0.3f, -0.4f), lh: V(0.22f, 0.26f, 0.45f),
                    lf: V(-0.04f, 0, 0), lSettle: 1f, rFree: 1f, rKick: V(-0.92f, 0.26f * up, 0.22f), rKnee: V(-0.2f, 1f, 0.2f), kickAim: 0.75f),
                K(0.18f, Ease.Out, hip: V(0.08f, 0.01f, 0.05f), hipRot: V(-6, -122, 16), chest: V(-4, 62, -18), head: V(0, 0, 6),
                    rh: V(-0.2f, -0.45f, -0.3f), lh: V(0.22f, 0.26f, 0.45f),
                    lf: V(-0.04f, 0, 0), lSettle: 1f, rFree: 1f, rKick: V(-0.86f, 0.12f * up, -0.18f), rKnee: V(-0.2f, 1f, 0f), kickAim: 0.2f),
                K(0.5f, Ease.InOut, hip: V(0.05f, -0.02f, 0.03f), hipRot: V(0, -60, 6), chest: V(0, 30, -6),
                    lf: V(-0.04f, 0, 0), lSettle: 1f, rFree: 1f, rKick: V(-0.36f, -0.36f, 0.12f), rKnee: V(-0.3f, 0.4f, 1f)),
                K(0.8f, Ease.InOut, hip: V(0.01f, -0.02f, 0f), hipRot: V(0, -12, 0), chest: V(0, 6, 0),
                    lSettle: 1f, rf: V(0, 0.03f, 0), rSettle: 1f, rFree: 0f),
                K(1f, Ease.InOut)
            };
            if (style.SpinExtra > 0f || style.KickHop > 0f)
            {
                // Tornado variant: a full extra turn through the chamber, and a hop that takes both feet off the floor.
                float[] spin = { 0, 0, 0.55f, 1, 1, 1, 1, 1 };
                float[] hop = { 0, 0, 0.7f, 1, 0.8f, 0.25f, 0, 0 };
                for (int i = 0; i < keys.Length; i++)
                {
                    keys[i].HipRot.y -= style.SpinExtra * spin[i];
                    keys[i].Hip.y += style.KickHop * hop[i];
                    keys[i].LeadFoot.y += style.KickHop * hop[i];
                }
            }
            return new Move { Limb = Limb.RearFoot, Height = 0.78f * up, Keys = keys };
        }

        /// <summary>Spinning backfist: turn the back to the target and whip the rear fist around at head height.</summary>
        private static Move Backfist() => new Move
        {
            Limb = Limb.RearHand, Height = 0.95f, Keys = new[]
            {
                K(-1f, Ease.Linear),
                K(-0.55f, Ease.Out, hip: V(-0.02f, -0.05f, 0f), hipRot: V(0, 40, 0), chest: V(4, 22, 0),
                    rh: V(0.2f, 0.18f, 0.3f), rElbow: V(-0.2f, -1f, 0.3f), lf: V(0, 0.04f, 0.04f), lSettle: 0.4f),
                K(-0.2f, Ease.InOut, hip: V(0, -0.04f, 0.03f), hipRot: V(-2, 175, 0), chest: V(2, 40, 0), head: V(0, 20, 0),
                    rh: V(0.28f, 0.22f, 0.2f), rElbow: V(0.2f, -0.6f, -1f), lh: V(0.22f, 0.3f, 0.36f),
                    lf: V(0, 0, 0.08f), lSettle: 1f, rf: V(0.05f, 0.05f, 0.04f), rSettle: 0.2f),
                K(0f, Ease.Snap, hip: V(0, -0.04f, 0.06f), hipRot: V(0, 292, 4), chest: V(-4, 30, -10), head: V(0, -10, 0),
                    rh: V(-1f, 0.16f, 0.2f), rAim: 0.85f, rElbow: V(-0.2f, 1f, -0.4f), lh: V(0.2f, 0.26f, 0.3f),
                    lf: V(0, 0, 0.08f), lSettle: 1f, rf: V(0.05f, 0, 0.04f), rSettle: 0.6f),
                K(0.22f, Ease.Out, hip: V(0, -0.04f, 0.05f), hipRot: V(0, 322, 2), chest: V(-2, 26, -6),
                    rh: V(-0.88f, 0.1f, -0.22f), rElbow: V(-0.2f, 0.6f, -1f), lh: V(0.2f, 0.26f, 0.3f), lf: V(0, 0, 0.07f), lSettle: 1f),
                K(0.6f, Ease.InOut, hip: V(0, -0.02f, 0.02f), hipRot: V(0, 350, 0), chest: V(0, 6, 0), lf: V(0, 0, 0.03f), lSettle: 1f),
                K(1f, Ease.InOut, hipRot: V(0, 360, 0))
            }
        };

        // ------------------------------------------------------------------ heavy chain

        /// <summary>Two-hand overhead smash: rise on the toes with the hands locked overhead, then crash down through the target.</summary>
        private static Move Hammer(bool aerial) => new Move
        {
            Limb = Limb.LeadHand, Height = aerial ? 0.6f : 0.82f, Aerial = aerial, Keys = new[]
            {
                K(-1f, Ease.Linear),
                K(-0.6f, Ease.Out, hip: V(0, aerial ? 0f : 0.03f, -0.03f), hipRot: V(-6, 0, 0), chest: V(-22, 0, 0), head: V(-8, 0, 0),
                    lh: V(0.1f, 0.95f, 0f), rh: V(-0.1f, 0.95f, -0.04f), lElbow: V(1f, 0.2f, 0f), rElbow: V(-1f, 0.2f, 0f),
                    lf: V(0, 0.06f, 0.08f), lSettle: 0f),
                K(-0.2f, Ease.InOut, hip: V(0, aerial ? 0f : 0.045f, -0.04f), hipRot: V(-8, 0, 0), chest: V(-30, 0, 0), head: V(-12, 0, 0),
                    lh: V(0.06f, 1.05f, -0.18f), rh: V(-0.06f, 1.05f, -0.22f), lElbow: V(1f, 0.3f, 0f), rElbow: V(-1f, 0.3f, 0f),
                    lf: V(0, 0.02f, 0.17f), lSettle: 1f, kickAim: 0f),
                K(0f, Ease.Snap, hip: V(0, aerial ? 0f : -0.16f, 0.12f), hipRot: V(16, 0, 0), chest: V(40, 0, 0), head: V(-18, 0, 0),
                    lh: V(0.05f, -0.08f, 0.95f), rh: V(-0.05f, -0.08f, 0.9f), lAim: 0.75f, rAim: 0.7f,
                    lElbow: V(0.8f, -0.4f, 0f), rElbow: V(-0.8f, -0.4f, 0f), lf: V(0, 0, 0.17f), lSettle: 1f),
                K(0.2f, Ease.Out, hip: V(0, aerial ? 0f : -0.19f, 0.12f), hipRot: V(18, 0, 0), chest: V(44, 0, 0), head: V(-18, 0, 0),
                    lh: V(0.04f, -0.38f, 0.84f), rh: V(-0.04f, -0.38f, 0.8f), lElbow: V(0.8f, -0.4f, 0f), rElbow: V(-0.8f, -0.4f, 0f),
                    lf: V(0, 0, 0.17f), lSettle: 1f),
                K(0.6f, Ease.InOut, hip: V(0, -0.06f, 0.05f), hipRot: V(4, 0, 0), chest: V(12, 0, 0), lf: V(0, 0, 0.08f), lSettle: 1f),
                K(1f, Ease.InOut)
            }
        };

        /// <summary>Uppercut: dip and load the rear hip, then drive up through the legs onto the toes.</summary>
        private static Move Uppercut() => new Move
        {
            Limb = Limb.RearHand, Height = 0.9f, Keys = new[]
            {
                K(-1f, Ease.Linear),
                K(-0.55f, Ease.Out, hip: V(-0.03f, -0.15f, 0.02f), hipRot: V(8, 18, -4), chest: V(18, 22, 8), head: V(10, -8, 0),
                    rh: V(-0.24f, -0.55f, 0.18f), rElbow: V(-0.4f, -0.6f, -1f), lf: V(0, 0.05f, 0.05f), lSettle: 0.3f),
                K(-0.15f, Ease.In, hip: V(-0.01f, -0.08f, 0.06f), hipRot: V(2, -8, -2), chest: V(6, -8, 4),
                    rh: V(-0.1f, -0.25f, 0.5f), rElbow: V(-0.3f, -1f, -0.3f), lf: V(0, 0, 0.12f), lSettle: 1f),
                K(0f, Ease.Snap, hip: V(0.01f, 0.07f, 0.1f), hipRot: V(-8, -32, 0), chest: V(-18, -26, -4), head: V(-12, 6, 0),
                    rh: V(0f, 0.55f, 0.56f), rAim: 0.45f, rElbow: V(-0.2f, -1f, 0.3f), lh: V(0.14f, 0.3f, 0.26f),
                    lf: V(0, 0, 0.12f), lSettle: 1f, rf: V(0.04f, 0.05f, 0.08f), rSettle: 0.3f),
                K(0.22f, Ease.Out, hip: V(0.01f, 0.06f, 0.1f), hipRot: V(-8, -34, 0), chest: V(-22, -26, -4), head: V(-14, 6, 0),
                    rh: V(0.02f, 0.78f, 0.38f), rElbow: V(-0.2f, -1f, 0.4f), lh: V(0.14f, 0.3f, 0.26f),
                    lf: V(0, 0, 0.12f), lSettle: 1f, rf: V(0.03f, 0.03f, 0.06f)),
                K(0.65f, Ease.InOut, hip: V(0, -0.02f, 0.04f), hipRot: V(0, -8, 0), chest: V(-4, -6, 0), lf: V(0, 0, 0.06f), lSettle: 1f),
                K(1f, Ease.InOut)
            }
        };

        /// <summary>
        /// Spinning back sweep: drop onto the lead leg with a hand on the floor, turn the back through and swing the
        /// straight rear leg around at ankle height, then rise out of the spin.
        /// </summary>
        private static Move Sweep() => new Move
        {
            Limb = Limb.RearFoot, Height = 0.08f, Keys = new[]
            {
                K(-1f, Ease.Linear),
                K(-0.6f, Ease.Out, hip: V(0.02f, -0.26f, 0f), hipRot: V(10, 55, 0), chest: V(24, 18, 0),
                    lh: V(0.35f, -0.55f, 0.45f), rh: V(-0.5f, -0.2f, 0.2f),
                    lf: V(-0.14f, 0, -0.08f), lSettle: 0.5f, rf: V(0, 0.04f, 0), rSettle: 0f),
                K(-0.3f, Ease.InOut, hip: V(0.02f, -0.5f, 0f), hipRot: V(14, 160, 0), chest: V(30, 10, -8), head: V(-10, 0, 0),
                    lh: V(0.42f, -1f, 0.32f), lElbow: V(0.6f, 0f, -1f), rh: V(-0.6f, -0.3f, 0.1f), rElbow: V(-1f, 0f, -0.3f),
                    lf: V(-0.16f, 0, -0.1f), lSettle: 1f, rFree: 1f, rKick: V(-0.72f, -0.46f, -0.32f), rKnee: V(0, 1f, 0.2f)),
                K(0f, Ease.Snap, hip: V(0.02f, -0.53f, 0.02f), hipRot: V(12, 270, 0), chest: V(28, -28, -10), head: V(-12, 0, 0),
                    lh: V(0.42f, -1f, 0.3f), lElbow: V(0.6f, 0f, -1f), rh: V(-0.6f, -0.2f, -0.1f), rElbow: V(-1f, 0f, -0.3f),
                    lf: V(-0.16f, 0, -0.1f), lSettle: 1f, rFree: 1f, rKick: V(-0.93f, -0.46f, 0f), rKnee: V(0, 1f, 0.3f), kickAim: 0.35f),
                K(0.25f, Ease.Out, hip: V(0.02f, -0.5f, 0.02f), hipRot: V(10, 328, 0), chest: V(24, -36, -8), head: V(-10, 0, 0),
                    lh: V(0.42f, -0.95f, 0.3f), rh: V(-0.55f, -0.2f, 0f),
                    lf: V(-0.16f, 0, -0.1f), lSettle: 1f, rFree: 1f, rKick: V(-0.9f, -0.46f, 0.16f), rKnee: V(0, 1f, 0.3f)),
                K(0.62f, Ease.InOut, hip: V(0.01f, -0.26f, 0f), hipRot: V(5, 356, 0), chest: V(10, -6, 0),
                    lf: V(-0.06f, 0, -0.04f), lSettle: 1f, rFree: 0.25f, rKick: V(-0.4f, -0.6f, 0.2f), rf: V(0, 0.04f, 0), rSettle: 1f),
                K(1f, Ease.InOut, hipRot: V(0, 360, 0))
            }
        };

        /// <summary>Aerial dive: tuck both knees, then drive the lead heel down and forward through the target.</summary>
        private static Move Dive() => new Move
        {
            Limb = Limb.LeadFoot, Height = 0.55f, Aerial = true, Keys = new[]
            {
                K(-1f, Ease.Linear, lFree: 1f, rFree: 1f, lKick: V(0.08f, -0.6f, 0.25f), rKick: V(-0.08f, -0.7f, 0.05f)),
                K(-0.5f, Ease.Out, hipRot: V(-14, 0, 0), chest: V(-10, 0, 0),
                    lh: V(0.4f, 0.55f, 0.15f), rh: V(-0.4f, 0.55f, 0.1f), lElbow: V(1f, 0f, 0f), rElbow: V(-1f, 0f, 0f),
                    lFree: 1f, rFree: 1f, lKick: V(0.12f, -0.32f, 0.38f), rKick: V(-0.12f, -0.28f, 0.18f),
                    lKnee: V(0.2f, 0.4f, 1f), rKnee: V(-0.2f, 0.4f, 1f)),
                K(0f, Ease.Snap, hipRot: V(-22, 14, 0), chest: V(12, -6, 0), head: V(14, 0, 0),
                    lh: V(0.45f, 0.25f, -0.35f), rh: V(-0.45f, 0.3f, -0.3f), lElbow: V(1f, 0f, -0.5f), rElbow: V(-1f, 0f, -0.5f),
                    lFree: 1f, rFree: 1f, lKick: V(0.08f, -0.86f, 0.46f), rKick: V(-0.14f, -0.3f, -0.26f), rKnee: V(0, 0, 1f), kickAim: 0.7f),
                K(0.3f, Ease.Out, hipRot: V(-20, 12, 0), chest: V(10, -4, 0),
                    lh: V(0.45f, 0.25f, -0.3f), rh: V(-0.45f, 0.3f, -0.26f),
                    lFree: 1f, rFree: 1f, lKick: V(0.08f, -0.84f, 0.4f), rKick: V(-0.14f, -0.32f, -0.22f), kickAim: 0.4f),
                K(0.7f, Ease.InOut, hipRot: V(-6, 0, 0), lFree: 1f, rFree: 1f,
                    lKick: V(0.08f, -0.72f, 0.2f), rKick: V(-0.1f, -0.75f, 0.05f)),
                K(1f, Ease.InOut, lFree: 1f, rFree: 1f, lKick: V(0.08f, -0.85f, 0.1f), rKick: V(-0.08f, -0.85f, 0.05f))
            }
        };
    }
}
