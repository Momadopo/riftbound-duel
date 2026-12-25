using UnityEngine;

namespace Riftbound
{
    /// <summary>What a fighter does with the second (air) jump.</summary>
    internal enum AirTrick : byte { Twist, FrontFlip, Cannonball, Swirl }

    /// <summary>How a fighter's dodge looks.</summary>
    internal enum DodgeForm : byte { Roll, Charge, Pirouette, Phase }

    /// <summary>
    /// A hero's fighting personality: stance, guard, idle rhythm, strike tempo and flourishes.
    /// Lengths are in hip heights (h) for the body and arm lengths (A) for hands, so every rig scales.
    /// Hand positions are relative to the shoulder centre in chest space, x toward the lead side.
    /// </summary>
    internal sealed class HeroStyle
    {
        public bool Southpaw;              // lead with the right side
        public float StanceWidth = 1f;     // multiplier on the hip joint width
        public float StanceDepth = 0.16f;  // lead foot forward (h); the rear foot goes back 85% of this
        public float Crouch = 0.04f;       // hip drop in guard (h)
        public float Blade = 22f;          // stance hip yaw turning the lead side forward (deg)
        public float Hunch = 4f;           // chest pitch in guard (deg)
        public Vector3 LeadGuard = new Vector3(0.22f, 0.22f, 0.5f);
        public Vector3 RearGuard = new Vector3(-0.12f, 0.3f, 0.36f);
        public float Bounce = 0.008f;      // idle vertical bob (h)
        public float BounceRate = 1.2f;    // Hz
        public float Sway = 0.01f;         // idle lateral weight shift (h)
        public float SwayRate = 0.7f;      // Hz
        public float Weave;                // idle head/upper-body slip (deg)
        public float Breath = 1f;          // breathing amplitude multiplier
        public float Snap = 3f;            // ease-in exponent into contact (higher = whippier)
        public float Power = 1f;           // scales body rotation and weight transfer of strikes
        public float SpinExtra;            // extra full turns added to the roundhouse (deg)
        public float KickHop;              // the roundhouse leaves the ground (h)
        public float KickHeight = 1f;      // roundhouse target height multiplier
        public float Cadence = 1f;         // stepping rate multiplier
        public float Flow;                 // flourish of the free arm through strikes
        public float Glitch;               // mirror jitter
        public float HeadTilt;             // eerie head roll in idle (deg)
        public bool SpinningBackfist;      // third light strike becomes a spinning backfist
        public bool Floats;                // legless hover
        public AirTrick Air;
        public DodgeForm Dodge;

        public static HeroStyle For(Hero hero)
        {
            switch (hero)
            {
                case Hero.Gravity:
                    // Juggernaut: wide, low, heavy shoulders, big wind-ups, cannonball jumps, shoulder charge.
                    return new HeroStyle
                    {
                        StanceWidth = 1.3f, StanceDepth = 0.17f, Crouch = 0.075f, Blade = 16f, Hunch = 9f,
                        LeadGuard = new Vector3(0.2f, 0.16f, 0.55f), RearGuard = new Vector3(-0.1f, 0.24f, 0.42f),
                        Bounce = 0.006f, BounceRate = 0.8f, Sway = 0.012f, SwayRate = 0.45f, Breath = 1.8f,
                        Snap = 2.4f, Power = 1.2f, KickHeight = 0.82f, Cadence = 0.92f,
                        Air = AirTrick.Cannonball, Dodge = DodgeForm.Charge
                    };
                case Hero.Malik:
                    // Boxer: narrow bladed stance, high tight guard, bouncing on the toes, head movement, snappy hands.
                    return new HeroStyle
                    {
                        StanceWidth = 0.95f, StanceDepth = 0.2f, Crouch = 0.05f, Blade = 32f, Hunch = 7f,
                        LeadGuard = new Vector3(0.16f, 0.32f, 0.44f), RearGuard = new Vector3(-0.1f, 0.34f, 0.3f),
                        Bounce = 0.022f, BounceRate = 2.4f, Sway = 0.012f, SwayRate = 1.2f, Weave = 7f,
                        Snap = 3.6f, Power = 1f, Cadence = 1.08f, SpinningBackfist = true,
                        Air = AirTrick.Twist, Dodge = DodgeForm.Roll
                    };
                case Hero.Noura:
                    // Crystal dancer: upright, open guard with an extended lead palm, slow figure-eight sway, high kicks.
                    return new HeroStyle
                    {
                        StanceWidth = 1f, StanceDepth = 0.22f, Crouch = 0.02f, Blade = 36f, Hunch = -3f,
                        LeadGuard = new Vector3(0.34f, 0.12f, 0.66f), RearGuard = new Vector3(-0.04f, 0.42f, 0.24f),
                        Bounce = 0.007f, BounceRate = 0.8f, Sway = 0.028f, SwayRate = 0.55f, Breath = 0.8f,
                        Snap = 2.7f, Power = 0.95f, KickHeight = 1.15f, Cadence = 0.98f, Flow = 1f,
                        Air = AirTrick.Twist, Dodge = DodgeForm.Pirouette
                    };
                case Hero.Layla:
                    // Acrobat: southpaw, low wide crouch, loose low hands, tornado kicks, front flips.
                    return new HeroStyle
                    {
                        Southpaw = true, StanceWidth = 1.35f, StanceDepth = 0.24f, Crouch = 0.13f, Blade = 26f, Hunch = 14f,
                        LeadGuard = new Vector3(0.3f, -0.04f, 0.58f), RearGuard = new Vector3(-0.16f, 0.08f, 0.32f),
                        Bounce = 0.012f, BounceRate = 1.8f, Sway = 0.02f, SwayRate = 0.9f,
                        Snap = 3.3f, Power = 1.05f, SpinExtra = 360f, KickHop = 0.22f, KickHeight = 1.1f, Cadence = 1.06f,
                        Air = AirTrick.FrontFlip, Dodge = DodgeForm.Roll
                    };
                case Hero.EchoWraith:
                    // Spectre: hovers with no legs, claws hanging forward, slow eerie bob, spinning claw swipes.
                    return new HeroStyle
                    {
                        StanceWidth = 1f, StanceDepth = 0.1f, Crouch = 0f, Blade = 12f, Hunch = 12f,
                        LeadGuard = new Vector3(0.32f, -0.22f, 0.62f), RearGuard = new Vector3(-0.28f, -0.28f, 0.48f),
                        Bounce = 0.05f, BounceRate = 0.45f, Sway = 0.03f, SwayRate = 0.35f, HeadTilt = 14f, Breath = 0.6f,
                        Snap = 2.2f, Power = 1.15f, Flow = 0.6f, SpinningBackfist = true, Floats = true,
                        Air = AirTrick.Swirl, Dodge = DodgeForm.Phase
                    };
                default:
                    // Mirror Mimic copies the opponent (see Mimic); this neutral style is used against another mirror.
                    return new HeroStyle
                    {
                        StanceWidth = 1.1f, StanceDepth = 0.18f, Crouch = 0.06f, Blade = 24f, Hunch = 6f,
                        Bounce = 0.01f, BounceRate = 1.4f, Glitch = 1f, Snap = 3f,
                        Air = AirTrick.Twist, Dodge = DodgeForm.Roll
                    };
            }
        }

        /// <summary>Mirror Mimic: the opponent's style, mirrored to the other lead side, with a glitchy jitter.</summary>
        public static HeroStyle Mimic(Hero opponent)
        {
            if (opponent == Hero.MirrorMimic)
                return For(Hero.MirrorMimic);
            var copy = For(opponent);
            copy.Southpaw = !copy.Southpaw;
            copy.Glitch = 1f;
            copy.Floats = false;          // the mimic has legs even when copying the wraith
            copy.Bounce = Mathf.Min(copy.Bounce, 0.02f);
            if (copy.Dodge == DodgeForm.Phase) copy.Dodge = DodgeForm.Roll;
            if (copy.Air == AirTrick.Swirl) copy.Air = AirTrick.Twist;
            return copy;
        }
    }
}
