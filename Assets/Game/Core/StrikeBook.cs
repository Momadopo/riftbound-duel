namespace Riftbound
{
    public static class StrikeBook
    {
        public static StrikeStyle Select(CombatAction button, int step, bool airborne)
        {
            if (airborne) return StrikeStyle.Dive;
            if (button == CombatAction.Heavy)
                return step == 1 ? StrikeStyle.Hammer : step == 2 ? StrikeStyle.Uppercut : StrikeStyle.Sweep;
            return step == 1 ? StrikeStyle.Jab : step == 2 ? StrikeStyle.Cross : StrikeStyle.Roundhouse;
        }

        public static (int Windup, int Cycle, int Damage, float Range) Profile(StrikeStyle style) => style switch
        {
            StrikeStyle.Cross => (9, 19, 40, 2.15f),
            StrikeStyle.Roundhouse => (13, 32, 58, 2.55f),
            StrikeStyle.Hammer => (20, 34, 66, 2.25f),
            StrikeStyle.Uppercut => (14, 26, 54, 2.05f),
            StrikeStyle.Sweep => (17, 39, 76, 2.65f),
            StrikeStyle.Dive => (11, 28, 58, 2.4f),
            _ => (DuelRules.StrikeWindup, 18, DuelRules.StrikeDamage, DuelRules.StrikeRange)
        };

        /// <summary>
        /// How the strike moves bodies. Lunge is the attacker's step-in during windup (metres).
        /// Knockback is the target's initial slide speed (m/s), Launch its upward speed, Stun the ticks of lost control.
        /// </summary>
        public static (float Lunge, float Knockback, float Launch, int Stun) Reaction(StrikeStyle style) => style switch
        {
            StrikeStyle.Cross => (0.40f, 2.9f, 0f, 16),
            StrikeStyle.Roundhouse => (0.35f, 6.4f, 0f, 24),
            StrikeStyle.Hammer => (0.55f, 5.0f, 0f, 22),
            StrikeStyle.Uppercut => (0.35f, 2.4f, 4.2f, 24),
            StrikeStyle.Sweep => (0.45f, 3.6f, 2.6f, 28),
            StrikeStyle.Dive => (0f, 4.8f, 0f, 18),
            _ => (0.30f, 2.0f, 0f, 14)
        };
    }
}
