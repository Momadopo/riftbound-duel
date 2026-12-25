using System;
using System.Numerics;

namespace Riftbound
{
    /// <summary>
    /// Deterministic character motor for the 60 Hz authoritative simulation.
    /// Horizontal motion is split into player-driven velocity and external knockback so that
    /// hits slide the target under friction instead of being cancelled by stick input.
    /// </summary>
    internal sealed class FighterMotion
    {
        private const float Delta = 1f / DuelRules.TicksPerSecond;
        private Vector2 velocity;
        private Vector2 knockback;
        private Vector2 lastStick;
        private int lastGroundTick;
        private int nextJump;
        private int bufferedJump = -1;
        private int landingJump = -1;
        private int landingLagUntil;
        private float landingScale = 1f;

        public float Height { get; private set; }
        public float VerticalSpeed { get; private set; }
        public byte Jumps { get; private set; }
        public bool Sprinting { get; private set; }
        public bool Grounded { get; private set; } = true;

        /// <summary>Velocity the fighter is producing with its own legs (excludes knockback, dodge and dash).</summary>
        public Vector2 Velocity => velocity;

        public void Jump(int tick)
        {
            if (Jumps >= DuelRules.MaxJumps)
            {
                // Already airborne: remember the press briefly so it fires on touchdown.
                landingJump = tick + DuelRules.LandingBufferTicks;
                return;
            }
            if (tick < nextJump)
            {
                bufferedJump = nextJump;
                return;
            }

            bufferedJump = -1;
            landingJump = -1;
            bool fromGround = Jumps == 0;
            VerticalSpeed = fromGround ? DuelRules.JumpSpeed : DuelRules.DoubleJumpSpeed;
            if (!fromGround && lastStick.LengthSquared() > 0.04f)
            {
                // The second jump may redirect momentum toward the stick, keeping current speed.
                float keep = MathF.Max(velocity.Length(), DuelRules.MoveSpeed * lastStick.Length());
                velocity = Vector2.Lerp(velocity, Vector2.Normalize(lastStick) * keep, 0.6f);
            }
            Jumps++;
            Grounded = false;
            nextJump = tick + 5;
        }

        /// <summary>
        /// Client reconciliation: adopts the host's vertical state when a local replica has drifted
        /// (launched by a hit, or a jump the host resolved differently).
        /// </summary>
        public void Correct(float height, float verticalSpeed, byte jumps, int tick)
        {
            Height = height;
            VerticalSpeed = verticalSpeed;
            Jumps = jumps;
            Grounded = height <= 0.0001f && verticalSpeed <= 0f;
            if (Grounded) lastGroundTick = tick;
        }

        /// <summary>Client reconciliation: horizontal knockback the host applied, so the replica slides the same way.</summary>
        public void Shove(Vector2 push) => knockback = push;

        public void Impact(Vector2 direction, StrikeStyle style) => Impact(direction, style, 1f, 0f);

        /// <summary>
        /// Applies a strike: the push scales inversely with the target's weight and gains part of the attacker's
        /// closing speed (a running hit lands harder than a standing one). Launches scale with √weight.
        /// </summary>
        public void Impact(Vector2 direction, StrikeStyle style, float weight, float closingSpeed, float pushScale = 1f, float lift = 0f)
        {
            var reaction = StrikeBook.Reaction(style);
            float carried = MathF.Min(MathF.Max(closingSpeed, 0f) * DuelRules.MomentumTransfer, DuelRules.MomentumCap);
            knockback = direction * ((reaction.Knockback * pushScale + carried) / weight);
            velocity *= 0.25f;
            float launch = MathF.Max(lift, reaction.Launch) / MathF.Sqrt(weight);
            if (launch > 0 && VerticalSpeed < launch)
            {
                VerticalSpeed = launch;
                Grounded = false;
                if (Jumps == 0) Jumps = 1;
            }
        }

        public void Integrate(Fighter owner, Vector2 opponent, (Vector2 stick, bool sprint) drive, int tick)
        {
            if (bufferedJump >= 0 && tick >= bufferedJump && tick >= owner.DodgeUntil && tick >= owner.StunUntil)
            {
                if (tick <= bufferedJump + 18) Jump(tick);
                bufferedJump = -1;
            }

            bool stunned = tick < owner.StunUntil;
            if(tick<owner.Kit.Shock || tick<owner.Kit.Frozen) velocity=Vector2.Zero;
            Vector2 stick = stunned ? Vector2.Zero : drive.stick;
            bool striking = owner.PendingAttack == AttackCue.Strike || (!drive.sprint && tick < owner.RecoverUntil);
            Sprinting = !striking && !stunned && drive.sprint && stick.LengthSquared() > 0.04f;

            float top = Sprinting ? DuelRules.SprintSpeed : DuelRules.MoveSpeed;
            top *= owner.Kit.Speed(tick);
            if (owner.Kit.Flight > tick) knockback = Vector2.Zero;
            if (striking) top *= DuelRules.StrikeMoveScale;
            if (tick < landingLagUntil) top *= landingScale;
            Vector2 desired = stick * (top * Footwork(stick, owner.Facing, Sprinting));
            if (Grounded)
                velocity = GroundSteer(velocity, desired);
            else if (desired.LengthSquared() > 0.0001f)
                velocity = AirSteer(velocity, desired);
            lastStick = stick;

            Vector2 driveSpeed = velocity;
            if (owner.PendingAttack == AttackCue.Shadow) driveSpeed = owner.AttackAim * DuelRules.ShadowDashSpeed;
            else if (tick < owner.DodgeUntil)
            {
                driveSpeed = owner.DodgeDirection * DodgeSpeedAt(owner.DodgeUntil - tick);
                // Exit the roll already moving at run speed: steering takes over from there.
                velocity = owner.DodgeDirection * DuelRules.DodgeExitSpeed;
            }
            else if (owner.PendingAttack == AttackCue.Strike && Grounded && tick < owner.AttackTick)
                driveSpeed += Lunge(owner, opponent);

            var previous = owner.Position;
            var delta = (driveSpeed + knockback) * Delta;
            owner.Position = ArenaLayout.Travel(previous, delta, (opponent, Height));

            // Remove only the momentum that pushed into a surface; motion along it survives (wall slide).
            var blocked = delta - (owner.Position - previous);
            if (blocked.LengthSquared() > 1e-10f)
            {
                var into = Vector2.Normalize(blocked);
                velocity = RemoveInto(velocity, into);
                knockback = RemoveInto(knockback, into);
            }
            float friction = Grounded ? DuelRules.KnockbackFriction : DuelRules.AirKnockbackFriction;
            knockback = Approach(knockback, Vector2.Zero, friction * Delta);
            Fall(tick, ArenaLayout.Floor(owner.Position));
        }

        /// <summary>Burst-then-decay dodge speed; averages DodgeSpeed over DodgeTicks.</summary>
        public static float DodgeSpeedAt(int remaining)
        {
            int n = DuelRules.DodgeTicks;
            float k = n <= 1 ? 0f : Math.Clamp(n - remaining, 0, n - 1) / (float)(n - 1);
            return DuelRules.DodgeSpeed * (1f + DuelRules.DodgeBurst * (1f - 2f * k));
        }

        private static Vector2 Lunge(Fighter owner, Vector2 opponent)
        {
            float lunge = StrikeBook.Reaction(owner.Style).Lunge * FightingStyles.Step(owner.Hero, owner.FollowUp);
            if (lunge <= 0 || Vector2.DistanceSquared(owner.Position, opponent) <=
                DuelRules.LungeStopDistance * DuelRules.LungeStopDistance)
                return Vector2.Zero;
            int windup = FightingStyles.Windup(owner.Style, owner.FollowUp);
            return owner.AttackAim * (lunge * DuelRules.TicksPerSecond / windup);
        }

        /// <summary>
        /// Speed multiplier for moving relative to where the fighter faces: full forward, slower sideways,
        /// slowest backwards. Sprinting turns the body into the run, so it keeps full speed.
        /// </summary>
        private static float Footwork(Vector2 stick, Vector2 facing, bool sprinting)
        {
            float length = stick.Length();
            if (sprinting || length < 0.0001f || facing.LengthSquared() < 0.0001f)
                return 1f;
            float forward = Vector2.Dot(stick / length, facing);
            return forward >= 0f
                ? DuelRules.StrafeSpeedScale + (1f - DuelRules.StrafeSpeedScale) * forward
                : DuelRules.StrafeSpeedScale + (DuelRules.BackpedalSpeedScale - DuelRules.StrafeSpeedScale) * -forward;
        }

        private static Vector2 GroundSteer(Vector2 current, Vector2 desired)
        {
            float target = desired.Length();
            if (target < 0.01f)
                return Approach(current, Vector2.Zero, DuelRules.GroundBraking * Delta);

            var direction = desired / target;
            float along = Vector2.Dot(current, direction);
            var lateral = Approach(current - direction * along, Vector2.Zero, DuelRules.GroundGrip * Delta);
            // Reversing out of a sprint skids: the faster the body is moving, the weaker the braking grip.
            float speed = current.Length();
            float turn = speed > DuelRules.MoveSpeed
                ? DuelRules.SprintPivotBraking + (DuelRules.TurnBraking - DuelRules.SprintPivotBraking) *
                  MathF.Max(0f, (DuelRules.SprintSpeed - speed) / (DuelRules.SprintSpeed - DuelRules.MoveSpeed))
                : DuelRules.TurnBraking;
            float rate = along < 0 ? turn
                : along > target ? DuelRules.GroundBraking
                : along < DuelRules.MoveSpeed ? DuelRules.GroundAcceleration
                : DuelRules.SprintAcceleration;
            along = MoveTowards(along, target, rate * Delta);
            return direction * along + lateral;
        }

        private static Vector2 AirSteer(Vector2 current, Vector2 desired)
        {
            // Steering rotates momentum but never brakes it below the current speed.
            float speed = MathF.Min(MathF.Max(desired.Length(), current.Length()), DuelRules.SprintSpeed);
            return Approach(current, Vector2.Normalize(desired) * speed, DuelRules.AirAcceleration * Delta);
        }

        private void Fall(int tick, float floor)
        {
            if (Grounded && Height > floor + 0.001f)
                Grounded = false;

            if (Grounded)
            {
                Height = floor;
                lastGroundTick = tick;
                return;
            }

            float gravity = VerticalSpeed > 0 ? DuelRules.Gravity : DuelRules.FallGravity;
            if (MathF.Abs(VerticalSpeed) < DuelRules.ApexSpeedWindow) gravity *= DuelRules.ApexGravityScale;
            VerticalSpeed = MathF.Max(VerticalSpeed - gravity * Delta, -DuelRules.TerminalSpeed);
            Height += VerticalSpeed * Delta;
            if (Height > floor)
            {
                // Walking off a ledge preserves the first jump for a short grace period.
                if (Jumps == 0 && tick - lastGroundTick > DuelRules.CoyoteTicks) Jumps = 1;
                return;
            }

            bool hard = -VerticalSpeed > DuelRules.HardLandingSpeed;
            landingLagUntil = tick + (hard ? DuelRules.HardLandingTicks : DuelRules.SoftLandingTicks);
            landingScale = hard ? DuelRules.HardLandingScale : DuelRules.SoftLandingScale;
            // The legs soak up part of the horizontal momentum on touchdown.
            velocity *= hard ? 0.5f : 0.85f;
            Height = floor;
            VerticalSpeed = 0;
            Jumps = 0;
            Grounded = true;
            lastGroundTick = tick;
            if (tick <= landingJump)
            {
                landingJump = -1;
                Jump(tick);
            }
        }

        private static Vector2 RemoveInto(Vector2 vector, Vector2 into)
        {
            float push = Vector2.Dot(vector, into);
            return push > 0 ? vector - into * push : vector;
        }

        private static float MoveTowards(float from, float to, float limit) =>
            MathF.Abs(to - from) <= limit ? to : from + MathF.Sign(to - from) * limit;

        private static Vector2 Approach(Vector2 from, Vector2 to, float limit)
        {
            var delta = to - from;
            float distance = delta.Length();
            return distance <= limit ? to : from + delta * (limit / distance);
        }
    }
}
