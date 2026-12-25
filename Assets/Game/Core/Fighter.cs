using System;
using System.Numerics;

namespace Riftbound
{
    internal sealed class Fighter
    {
        public Hero Hero;
        public readonly int Team;
        public readonly ElementKit Kit = new ElementKit();
        public int Health;
        public int HitsTaken;
        public int SkillReady;
        public int DodgeUntil;
        public int StunUntil;
        /// <summary>Hits taken in the current combo, and the tick after which the combo counter resets.</summary>
        public int ComboHits;
        public byte LastHitCombo;
        public Link FollowUp { get; private set; }
        private int linkUntil = -1;
        public int ComboResetAt;
        /// <summary>Breakaway invulnerability after a long combo.</summary>
        public int ProtectedUntil;
        /// <summary>Style of the last hit taken (StrikeStyle value, DuelRules.SkillHit or DuelRules.NoHit).</summary>
        public byte LastHit = DuelRules.NoHit;
        public Vector2 Position;
        public Vector2 Facing;
        public Vector2 Aim;
        public Vector2 DodgeDirection;
        public AttackCue PendingAttack;
        public Vector2 AttackPoint;
        public bool PulseLocked;
        public int ShotFacingUntil;
        public Vector2 AttackAim;
        public int AttackTick;
        public bool CounterTriggered;


        private Vector2 movement;
        private int lastMovementTick;
        private uint movementSequence;
        private uint actionSequence;
        private CombatAction? queuedAction;
        private Vector2 queuedAim;
        private int dodgeReady;
        private int strikeReady;
        private bool sprint;
        private bool jumpPressed;
        private int jumpDeadline = -1;
        private byte chain;
        private int chainDeadline;
        private int bufferDeadline;
        public readonly FighterMotion Motion = new FighterMotion();
        public StrikeStyle Animation { get; private set; }
        public StrikeStyle Style { get; private set; }
        public byte ChainAt(int tick) => tick < chainDeadline ? chain : (byte)0;
        public int RecoverUntil => strikeReady;
        public uint MovementSequence => movementSequence;

        public Fighter(Hero hero, int seat)
        {
            Hero = hero;
            if(DuelRules.IsHero(hero)) Kit.Type=DuelRules.Power(hero);
            Position = ArenaLayout.Spawn(seat);
            Team=seat & 1;
            Aim = Team == 0 ? Vector2.UnitX : -Vector2.UnitX;
            Facing = Aim;
            Health = DuelRules.MaxHealth;
        }

        public void AcceptMovement(uint sequence, (Vector2 Move, Vector2 Aim, bool Sprint) axes, int tick)
        {
            var (direction, facing, run) = axes;
            if (sequence <= movementSequence || !DuelRules.IsFinite(direction) || !DuelRules.IsFinite(facing))
                return;

            movementSequence = sequence;
            sprint = run;
            movement = DuelRules.BoundedInput(direction);
            Aim = DuelRules.Facing(facing, Aim);
            lastMovementTick = tick;
        }

        public void AcceptAction(uint sequence, CombatAction action, Vector2 facing)
        {
            if (sequence <= actionSequence || (byte)action > (byte)CombatAction.Ultimate ||
                !DuelRules.IsFinite(facing))
                return;

            actionSequence = sequence;
            if (action >= CombatAction.ElementAttack)
            {
                Kit.Request=(int)action-(int)CombatAction.ElementAttack;
                Kit.Aim=DuelRules.Facing(facing,Aim);
                return;
            }
            if (action == CombatAction.Jump)
            {
                jumpPressed = true;
                return;
            }

            queuedAction = action;
            bufferDeadline = 0;
            queuedAim = DuelRules.Facing(facing, Aim);
        }

        public void AdvanceAction(int tick, Vector2? rival = null)
        {
            if (jumpPressed) jumpDeadline = tick + 18;
            jumpPressed = false;
            if (tick <= jumpDeadline && tick >= DodgeUntil && tick >= StunUntil)
            {
                Motion.Jump(tick);
                jumpDeadline = -1;
            }
            if (!queuedAction.HasValue) return;
            CombatAction action = queuedAction.Value;
            bool link = action >= CombatAction.Rise;
            if (bufferDeadline == 0)
            {
                if (link && (tick > linkUntil || Motion.Jumps != 0))
                {
                    // A delayed packet or interrupted opener must not swallow an escape input.
                    if (action == CombatAction.Rise)
                    {
                        queuedAction = null;
                        if (tick >= DodgeUntil && tick >= StunUntil) Motion.Jump(tick);
                        else jumpDeadline = tick + 18;
                        return;
                    }
                    action = action == CombatAction.Slip ? CombatAction.Dodge : CombatAction.Heavy;
                    queuedAction = action;
                    link = false;
                }
                bufferDeadline = link ? Math.Max(tick + 12, strikeReady + 1) : tick + 12;
            }
            bool melee = link || action == CombatAction.Strike || action == CombatAction.Heavy;
            bool busy = tick < DodgeUntil || tick < StunUntil || PendingAttack != AttackCue.None ||
                (melee && tick < (link ? Math.Min(strikeReady, AttackTick + 3) : strikeReady));
            if (busy && tick <= bufferDeadline) return;
            queuedAction = null;
            if (busy || tick > bufferDeadline) return;

            switch (action)
            {
                case CombatAction.Dodge: StartDodge(tick); break;
                case CombatAction.Strike:
                case CombatAction.Rise:
                case CombatAction.Force:
                case CombatAction.Slip:
                case CombatAction.Heavy: StartStrike(action, tick, rival); break;
                case CombatAction.Skill: StartSkill(tick, rival); break;
            }
        }

        public void Move(int tick, Vector2 opponent)
        {
            Motion.Integrate(this, opponent, (CurrentMovement(tick), sprint), tick);
            TurnBody(tick, opponent);
        }

        /// <summary>Hitstun: control is suspended and an unfinished strike windup is interrupted.</summary>
        public void Stagger(int tick, int ticks)
        {
            StunUntil = Math.Max(StunUntil, tick + ticks);
            if ((PendingAttack == AttackCue.Strike || PendingAttack==AttackCue.Pulse) && AttackTick > tick)
            {
                PendingAttack = AttackCue.None;
                linkUntil = -1;
                if (queuedAction >= CombatAction.Rise) queuedAction = null;
            }
        }

        private void TurnBody(int tick, Vector2 opponent)
        {
            if (PendingAttack != AttackCue.None)
            {
                Facing = AttackAim;
                return;
            }
            if (tick < StunUntil || tick < DodgeUntil || tick<ShotFacingUntil)
                return;

            // Travel leads with the hips. Only settle into guard when the stick is released.
            Vector2 target = Facing;
            var toRival = opponent - Position;
            float gap = toRival.Length();
            var move = CurrentMovement(tick);
            if (move.LengthSquared() > 0.01f)
                target = Vector2.Normalize(move);
            else if (Motion.Velocity.LengthSquared() > 0.36f)
                target = Vector2.Normalize(Motion.Velocity);
            else if (gap > 0.05f && gap < DuelRules.LockOnRange)
                target = toRival / gap;

            float rate = Motion.Grounded ? DuelRules.FacingTurnRate : DuelRules.AirFacingTurnRate;
            Facing = RotateToward(Facing, target, rate / DuelRules.TicksPerSecond);
        }

        private static Vector2 RotateToward(Vector2 from, Vector2 to, float maxRadians)
        {
            float angle = MathF.Atan2(from.X * to.Y - from.Y * to.X, Vector2.Dot(from, to));
            if (MathF.Abs(angle) <= maxRadians)
                return to;
            float step = MathF.Sign(angle) * maxRadians;
            float cos = MathF.Cos(step), sin = MathF.Sin(step);
            return Vector2.Normalize(new Vector2(from.X * cos - from.Y * sin, from.X * sin + from.Y * cos));
        }


        public void PullToward(Vector2 center, Vector2 opponent)
        {
            var offset = center - Position;
            float distance = offset.Length();
            if (distance <= 0.001f)
                return;

            var displacement = offset * (MathF.Min(DuelRules.CollapsePull, distance) / distance);
            Position = ArenaLayout.Travel(Position, displacement, (opponent, Motion.Height));
        }

        public void TakeDamage(int damage)
        {
            if (damage <= 0)
                return;

            Health = Math.Max(0, Health - damage);
            HitsTaken++;
        }

        public void Halt()
        {
            PendingAttack = AttackCue.None;
            CounterTriggered = false;
            DodgeUntil = 0;
            ComboHits = 0;
            ProtectedUntil = 0;
            queuedAction = null;
            StunUntil = 0;
        }

        private Vector2 CurrentMovement(int tick) =>
            tick - lastMovementTick < DuelRules.InputTimeout ? movement : Vector2.Zero;

        private void StartDodge(int tick)
        {
            if (tick < dodgeReady)
                return;

            DodgeDirection = DuelRules.Facing(CurrentMovement(tick), queuedAim);
            Facing = DodgeDirection;
            DodgeUntil = tick + DuelRules.DodgeTicks;
            dodgeReady = tick + DuelRules.DodgeCooldown;
        }

        private void StartStrike(CombatAction button, int tick, Vector2? rival)
        {
            chain = (byte)(ChainAt(tick) % 3 + 1);
            FollowUp = button >= CombatAction.Rise ? (Link)((int)button - (int)CombatAction.Rise + 1) : Link.None;
            linkUntil = button == CombatAction.Strike && Motion.Jumps == 0 ? tick + FightingStyles.Window : -1;
            Animation = FightingStyles.Select(Hero, button, chain, Motion.Jumps > 0, FollowUp);
            Style = FollowUp switch
            {
                Link.Rise => StrikeStyle.Uppercut,
                Link.Force => StrikeStyle.Hammer,
                Link.Slip => StrikeStyle.Sweep,
                _ => StrikeBook.Select(button, chain, Motion.Jumps > 0)
            };
            var profile = StrikeBook.Profile(Style);
            chainDeadline = tick + DuelRules.ChainTicks;
            AttackAim = queuedAim;
            Facing = AttackAim;
            AttackTick = tick + FightingStyles.Windup(Style, FollowUp);
            PendingAttack = AttackCue.Strike;
            TrackAttack(rival);
            strikeReady = tick + (Kit.Over>tick ? Math.Max(profile.Windup+1,profile.Cycle*3/4) : profile.Cycle);
            if (FollowUp == Link.Slip)
                ProtectedUntil = Math.Max(ProtectedUntil, tick + Math.Min(7, profile.Windup));
        }

        private void StartSkill(int tick, Vector2? rival)
        {
            if (tick < SkillReady) return;
            AttackAim = queuedAim;
            AttackTick = tick + DuelRules.PulseWindup;
            PendingAttack = AttackCue.Pulse;
            SkillReady = tick + DuelRules.PulseCooldown;
            TrackAttack(rival);
        }

        // Simulation aim is independent of camera interpolation and of the direction of travel.
        public void TrackAttack(Vector2? rival)
        {
            if (PendingAttack!=AttackCue.Strike && PendingAttack!=AttackCue.Pulse) return;
            if (Kit.Assist!=0 && rival.HasValue)
                AttackAim=DuelRules.Facing(rival.Value-Position,AttackAim);
            Facing=AttackAim;
            if(PendingAttack==AttackCue.Pulse)
            {
                PulseLocked=Kit.Assist!=0 && rival.HasValue;
                float range=PulseLocked
                    ? Math.Min(DuelRules.PulseRange,Vector2.Distance(Position,rival.Value))
                    : DuelRules.PulseRange;
                AttackPoint=ArenaLayout.ClampToCourt(Position+AttackAim*range,0);
            }
        }
    }
}
