using System;
using System.Numerics;

namespace Riftbound
{
    internal static class Combat
    {
        private const int SkillStun = 10;

        public static (int Damage, Vector2? PullCenter) Resolve(Fighter attacker, Fighter target, int tick)
        {
            bool strike = attacker.PendingAttack == AttackCue.Strike;
            var melee = ResolveScheduled(attacker, target, tick);
            int total = melee.Damage;
            if (total > 0 && target.PendingAttack == AttackCue.Counter && tick < target.AttackTick)
            {
                target.CounterTriggered = true;
                target.AttackTick = tick;
                return (0, null);
            }
            if (total <= 0)
                return (0, melee.PullCenter);

            // Combo scaling: later hits in an unbroken combo deal less damage and shorter hitstun.
            if (tick >= target.ComboResetAt)
                target.ComboHits = 0;
            int chain = target.ComboHits;
            float damageScale = MathF.Max(DuelRules.ComboDamageFloor, 1f - DuelRules.ComboDamageStep * chain);
            float stunScale = MathF.Max(DuelRules.ComboStunFloor, 1f - DuelRules.ComboStunStep * chain);
            total = Math.Max(1, (int)MathF.Round(total * damageScale));
            int stun = strike && melee.Damage > 0 ? StrikeBook.Reaction(attacker.Style).Stun : SkillStun;
            stun = Math.Max(4, (int)MathF.Round(stun * stunScale));

            if (strike && melee.Damage > 0)
            {
                var push = DuelRules.Facing(target.Position - attacker.Position, attacker.AttackAim);
                float closing = Vector2.Dot(attacker.Motion.Velocity, push);
                target.Motion.Impact(push, attacker.Style, DuelRules.Weight(target.Hero), closing,
                    FightingStyles.Push(attacker.Hero, attacker.FollowUp),
                    attacker.FollowUp == Link.Rise ? 4.5f : 0f);
                target.LastHit = (byte)attacker.Style;
            }
            else
                target.LastHit = DuelRules.SkillHit;
            target.Stagger(tick, stun);
            target.ComboHits = chain + 1;
            target.LastHitCombo = (byte)target.ComboHits;
            target.ComboResetAt = tick + stun + DuelRules.ComboResetTicks;
            if (target.ComboHits >= DuelRules.ComboBreakHits)
            {
                // Breakaway: control returns quickly and the next hits cannot land, so no combo is infinite.
                target.ComboHits = 0;
                target.StunUntil = Math.Min(target.StunUntil, tick + 8);
                target.ProtectedUntil = tick + DuelRules.BreakawayTicks;
            }
            return (total, melee.PullCenter);
        }

        private static (int Damage, Vector2? PullCenter) ResolveScheduled(Fighter attacker, Fighter target, int tick)
        {
            if (attacker.PendingAttack == AttackCue.None || tick < attacker.AttackTick)
                return (0, null);

            var cue = attacker.PendingAttack;
            bool countered = attacker.CounterTriggered;
            attacker.PendingAttack = AttackCue.None;
            attacker.CounterTriggered = false;
            if (tick < target.DodgeUntil || tick < target.ProtectedUntil || (attacker.Motion.Height < ArenaLayout.CoverHeight &&
                target.Motion.Height < ArenaLayout.CoverHeight && !ClearSight(attacker.Position, target.Position)))
                return (0, null);
            if ((cue == AttackCue.Crystal || cue == AttackCue.Echo) && target.Motion.Height > 0.95f)
                return (0, null);

            switch (cue)
            {
                case AttackCue.Pulse:
                    if (Vector2.DistanceSquared(attacker.Position,target.Position)>DuelRules.PulseRange*DuelRules.PulseRange ||
                        target.Motion.Height>1.6f) return (0,null);
                    var point=attacker.AttackPoint;
                    if(!attacker.PulseLocked)
                    {
                        float along=Math.Clamp(Vector2.Dot(target.Position-attacker.Position,attacker.AttackAim),0,DuelRules.PulseRange);
                        point=attacker.Position+attacker.AttackAim*along;
                    }
                    return AreaHit(point,target.Position,DuelRules.PulseRadius)?(DuelRules.PulseDamage,null):(0,null);
                case AttackCue.Strike:
                    return (StrikeDamage(attacker, target, tick), null);
                case AttackCue.Collapse:
                    return AreaHit(attacker.AttackPoint, target.Position, DuelRules.CollapseRadius)
                        ? (DuelRules.CollapseDamage, attacker.AttackPoint)
                        : (0, null);
                case AttackCue.Crystal:
                    return AreaHit(attacker.AttackPoint, target.Position, DuelRules.CrystalRadius)
                        ? (DuelRules.CrystalDamage, null)
                        : (0, null);
                case AttackCue.Shadow:
                    return AreaHit(attacker.Position, target.Position, DuelRules.ShadowRadius)
                        ? (DuelRules.ShadowDamage, null)
                        : (0, null);
                case AttackCue.Echo:
                    return AreaHit(attacker.AttackPoint, target.Position, DuelRules.EchoRadius)
                        ? (DuelRules.EchoDamage, null)
                        : (0, null);
                case AttackCue.Counter:
                    int dmg = countered ? DuelRules.CounterDamage : DuelRules.CounterReleaseDamage;
                    return AreaHit(attacker.Position, target.Position, DuelRules.CounterRadius)
                        ? (dmg, null)
                        : (0, null);
                default:
                    return (0, null);
            }
        }

        private static bool AreaHit(Vector2 center, Vector2 target, float radius) =>
            Vector2.DistanceSquared(center, target) <= radius * radius && ClearSight(center, target);

        private static int StrikeDamage(Fighter attacker, Fighter target, int tick)
        {
            Vector2 offset = target.Position - attacker.Position;
            var profile = StrikeBook.Profile(attacker.Style);
            bool wide = attacker.Style == StrikeStyle.Sweep || attacker.Style == StrikeStyle.Roundhouse;
            float difference = target.Motion.Height - attacker.Motion.Height;
            float above = attacker.Style == StrikeStyle.Uppercut ? 1.95f : attacker.Style == StrikeStyle.Sweep ? 0.45f : 1.15f;
            float below = attacker.Style == StrikeStyle.Dive ? 1.95f : 1.15f;
            if (difference > above || difference < -below ||
                offset.LengthSquared() > profile.Range * profile.Range ||
                Vector2.Dot(Vector2.Normalize(offset), attacker.AttackAim) < (wide ? -0.2f : 0.25f))
                return 0;

            return FightingStyles.Damage(attacker.Style,attacker.FollowUp);
        }

        private static bool ClearSight(Vector2 from, Vector2 to) =>
            float.IsPositiveInfinity(ArenaLayout.CoverContact(from, to, 0f));


    }
}
