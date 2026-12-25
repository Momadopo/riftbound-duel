using System;
using System.Numerics;

namespace Riftbound
{
    public enum Hero : byte { Gravity, Malik, Noura, Layla, EchoWraith, MirrorMimic }
    public enum DuelPhase : byte { Lobby, Countdown, Fighting, Results }
    public enum DuelOutcome : byte { None, PlayerOne, PlayerTwo, Draw }
    public enum CombatAction : byte { Dodge, Strike, Skill, Jump, Heavy, Rise, Force, Slip, ElementAttack, Defense, Special, Mobility, Utility, Extra, Ultimate }
    public enum StrikeStyle : byte { Jab, Cross, Roundhouse, Hammer, Uppercut, Sweep, Dive }
    public enum AttackCue : byte { None, Strike, Collapse, Lightning, Crystal, Shadow, Echo, Counter, Pulse }

    public static class DuelRules
    {
        public static Element Power(Hero hero) => hero switch
        {
            Hero.Gravity => Element.Earth,
            Hero.Malik => Element.Electricity,
            Hero.Noura => Element.Water,
            Hero.Layla => Element.Fire,
            Hero.EchoWraith => Element.Air,
            _ => throw new ArgumentOutOfRangeException(nameof(hero))
        };

        public const int TicksPerSecond = 60;
        public const int RoundSeconds = 180;
        public const int CountdownTicks = 3 * TicksPerSecond;
        public const int RoundTicks = RoundSeconds * TicksPerSecond;
        // Health and damage use a 1500-point scale. Rounds are paced for ~20 s minimum against a defenceless
        // target and roughly a minute between real players: see "Round length" in DuelCoreChecks.
        public const int MaxHealth = 1500;

        // Combo scaling (proration): each further hit while the target has not recovered deals less damage and
        // shorter hitstun; after ComboBreakHits the target breaks free with a short invulnerable recovery.
        public const float ComboDamageStep = 0.1f;
        public const float ComboDamageFloor = 0.4f;
        public const float ComboStunStep = 0.11f;
        public const float ComboStunFloor = 0.45f;
        public const int ComboResetTicks = 24;
        public const int ComboBreakHits = 5;
        public const int BreakawayTicks = 48;
        public const int InputTimeout = 15;
        public const float FighterRadius = 0.43f;
        // Realistic human pace: a jog of 4.4 m/s and a full sprint of 7.2 m/s (a fit adult, like GTA / CoD).
        public const float MoveSpeed = 4.4f;
        public const float SprintSpeed = 7.2f;

        // Ground locomotion (m/s²). A body has mass: it takes about a quarter second to reach a jog, about a
        // second more to wind up to a full sprint, and stops and turns plant the feet rather than snapping.
        public const float GroundAcceleration = 18f;
        public const float SprintAcceleration = 6.5f;
        public const float GroundBraking = 24f;
        public const float TurnBraking = 34f;
        public const float GroundGrip = 28f;
        // Almost no steering once airborne: a jump commits to the momentum it left the ground with.
        public const float AirAcceleration = 2.2f;
        public const float StrikeMoveScale = 0.25f;

        // Body mechanics. A fighter facing a rival moves slower sideways and slowest backwards (guarded
        // footwork); a sprint has momentum, so a full reversal skids instead of snapping around.
        public const float StrafeSpeedScale = 0.86f;
        public const float BackpedalSpeedScale = 0.68f;
        public const float SprintPivotBraking = 11f;
        // Share of the attacker's closing speed that is carried into the target's knockback, and its cap (m/s).
        public const float MomentumTransfer = 0.35f;
        public const float MomentumCap = 2.4f;

        /// <summary>Body weight relative to an average fighter: heavier bodies are pushed and launched less.</summary>
        public static float Weight(Hero hero) => 1f;
        public const int PulseDamage = 80;
        public const int PulseWindup = 18;
        public const int PulseCooldown = 6 * TicksPerSecond;
        public const float PulseRange = 28f;
        public const float PulseRadius = 1.65f;

        // Real-world ballistics: Earth gravity on the way up and down, no apex hang, and a single jump.
        // Take-off 4.6 m/s gives a peak of ≈ 1.08 m and ≈ 0.94 s of airtime, enough to vault the 1.2 m cover
        // with the ledge assist (a mantle), but not to float.
        public const float Gravity = 9.81f;
        public const float FallGravity = 9.81f;
        public const float ApexGravityScale = 1f;
        public const float ApexSpeedWindow = 0f;
        public const float TerminalSpeed = 53f;
        public const float JumpSpeed = 4.6f;
        public const float DoubleJumpSpeed = JumpSpeed;
        public const byte MaxJumps = 2;
        public const int CoyoteTicks = 6;
        public const int LandingBufferTicks = 7;
        // Dropping from the cover (≈ 6 m/s at touchdown) or higher buckles the knees: a short slowed recovery.
        public const float HardLandingSpeed = 5.8f;
        public const int HardLandingTicks = 14;
        // Every landing costs a little speed while the legs absorb it.
        public const int SoftLandingTicks = 6;
        public const float SoftLandingScale = 0.8f;
        public const float HardLandingScale = 0.45f;
        public const float LedgeAssist = 0.32f;

        // Hit reaction: knockback slides out under friction; hitstun suspends control.
        public const float KnockbackFriction = 26f;
        public const float AirKnockbackFriction = 9f;
        public const float FacingTurnRate = 16f;
        public const float AirFacingTurnRate = 9f;
        public const float LockOnRange = 8f;
        public const float StrikeAssistAngle = 0.70f;
        public const float StrikeAssistReach = 1.1f;
        public const float BoltAssistAngle = 0.94f;
        public const float BoltAssistRange = 14f;
        public const float LungeStopDistance = 1.2f;
        public const int ChainTicks = 46;
        public const float DodgeSpeed = 11.0f;
        // The dodge bursts out at 130% of DodgeSpeed and decays to 70% (same 2.2 m), then exits at run speed.
        public const float DodgeBurst = 0.3f;
        public const float DodgeExitSpeed = 4.6f;
        /// <summary>Snapshot value of FighterSnapshot.HitStyle for a skill hit (no strike style).</summary>
        public const byte SkillHit = 7;
        public const byte NoHit = 255;
        public const int DodgeTicks = 12;
        public const int DodgeCooldown = 120;
        public const int StrikeWindup = 10;
        public const int StrikeCooldown = 42;
        public const int StrikeDamage = 32;
        public const float StrikeRange = 2.1f;
        public const int CollapseWindup = 36;
        public const int CollapseCooldown = 12 * TicksPerSecond;
        public const int CollapseDamage = 85;
        public const float CollapseCastDistance = 4.5f;
        public const float CollapseRadius = 3.7f;
        public const float CollapsePull = 2f;
        public const int LightningCooldown = 6 * TicksPerSecond;
        public const int LightningDamage = 70;
        public const int MarkDuration = 5 * TicksPerSecond;
        public const int MarkBonus = 30;
        public const float LightningSpeed = 21f;
        public const int LightningLifetime = 45;
        public const int CrystalWindup = 24;
        public const int CrystalCooldown = 8 * TicksPerSecond;
        public const int CrystalDamage = 90;
        public const float CrystalCastDistance = 4.5f;
        public const float CrystalRadius = 2.5f;
        public const int ShadowWindup = 8;
        public const int ShadowCooldown = 8 * TicksPerSecond;
        public const int ShadowDamage = 75;
        public const float ShadowDashSpeed = 26f;
        public const float ShadowRadius = 2.4f;
        public const int EchoWindup = 60;
        public const int EchoCooldown = 9 * TicksPerSecond;
        public const int EchoDamage = 95;
        public const float EchoCastDistance = 7.5f;
        public const float EchoRadius = 3.1f;
        public const int CounterWindow = 30;
        public const int CounterCooldown = 9 * TicksPerSecond;
        public const int CounterDamage = 95;
        public const int CounterReleaseDamage = 60;
        public const float CounterRadius = 2.7f;

        public const int HeroCount = 5;
        public static bool IsHero(Hero hero) => (int)hero < HeroCount;

        public static Vector2 BoundedInput(Vector2 direction)
        {
            if (!IsFinite(direction))
                return Vector2.Zero;

            // Rescale both axes together. Clamping each axis turned offsets like (16,2) into (1,1).
            float scale=MathF.Max(1f,MathF.Max(MathF.Abs(direction.X),MathF.Abs(direction.Y)));
            var bounded=direction/scale;
            return bounded.LengthSquared() > 1f ? Vector2.Normalize(bounded) : bounded;
        }

        public static Vector2 Facing(Vector2 direction, Vector2 fallback)
        {
            var bounded = BoundedInput(direction);
            return bounded.LengthSquared() < 0.0001f ? fallback : Vector2.Normalize(bounded);
        }

        internal static bool IsFinite(Vector2 vector) =>
            !float.IsNaN(vector.X) && !float.IsInfinity(vector.X) &&
            !float.IsNaN(vector.Y) && !float.IsInfinity(vector.Y);
    }
}
