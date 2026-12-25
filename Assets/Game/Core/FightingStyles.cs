using System;

namespace Riftbound
{
    public enum Link : byte { None, Rise, Force, Slip }

    // A light opener accepts one follow-up. The host checks the window independently of the client.
    internal static class FightingStyles
    {
        public const int Window = 30;
        private static readonly (string Style, StrikeStyle First, StrikeStyle Second, StrikeStyle Third,
            StrikeStyle Heavy)[] forms =
        {
            ("Gravity boxing", StrikeStyle.Jab, StrikeStyle.Cross, StrikeStyle.Hammer, StrikeStyle.Hammer),
            ("Storm boxing", StrikeStyle.Cross, StrikeStyle.Jab, StrikeStyle.Uppercut, StrikeStyle.Hammer),
            ("Crystal kicks", StrikeStyle.Roundhouse, StrikeStyle.Jab, StrikeStyle.Sweep, StrikeStyle.Sweep),
            ("Shadow rush", StrikeStyle.Jab, StrikeStyle.Roundhouse, StrikeStyle.Roundhouse, StrikeStyle.Dive),
            ("Phantom lift", StrikeStyle.Uppercut, StrikeStyle.Cross, StrikeStyle.Dive, StrikeStyle.Roundhouse),
            ("Mirror reversal", StrikeStyle.Sweep, StrikeStyle.Jab, StrikeStyle.Cross, StrikeStyle.Uppercut)
        };

        // Columns follow Cross, Triangle, Circle on a PlayStation pad.
        private static readonly (string Name, StrikeStyle Motion)[,] moves =
        {
            { ("Orbit Break", StrikeStyle.Uppercut), ("Mass Crush", StrikeStyle.Hammer), ("Vortex", StrikeStyle.Sweep) },
            { ("Arc Kick", StrikeStyle.Dive), ("Thunder Cross", StrikeStyle.Cross), ("Flash Turn", StrikeStyle.Roundhouse) },
            { ("Spire Kick", StrikeStyle.Roundhouse), ("Shatter", StrikeStyle.Hammer), ("Shard Sweep", StrikeStyle.Sweep) },
            { ("Night Dive", StrikeStyle.Dive), ("Shadow Fang", StrikeStyle.Roundhouse), ("Ghost Step", StrikeStyle.Cross) },
            { ("Echo Rise", StrikeStyle.Uppercut), ("Aftershock", StrikeStyle.Dive), ("Reverb", StrikeStyle.Hammer) },
            { ("Prism Kick", StrikeStyle.Roundhouse), ("Reflect", StrikeStyle.Uppercut), ("Glass Slip", StrikeStyle.Jab) }
        };

        public static CombatAction Follow(CombatAction button) => button switch
        {
            CombatAction.Jump => CombatAction.Rise,
            CombatAction.Heavy => CombatAction.Force,
            CombatAction.Dodge => CombatAction.Slip,
            _ => button
        };

        public static string Style(Hero hero) => forms[(int)hero].Style;
        public static string Name(Hero hero, Link link) => moves[(int)hero, (int)link - 1].Name;
        public static StrikeStyle Select(Hero hero, CombatAction button, int chain, bool airborne, Link link)
        {
            if (link != Link.None) return moves[(int)hero, (int)link - 1].Motion;
            if (airborne) return StrikeStyle.Dive;
            var form = forms[(int)hero];
            if (button == CombatAction.Heavy)
                return chain == 1 ? form.Heavy : StrikeBook.Select(button, chain, false);
            return chain == 1 ? form.First : chain == 2 ? form.Second : form.Third;
        }

        public static float Push(Hero hero, Link link) => link == Link.Force ? 1.65f : link == Link.Rise ? 0.55f : 1f;
        public static float Step(Hero hero, Link link) => 1f;
        public static int Windup(StrikeStyle style, Link link)
        {
            int ticks = StrikeBook.Profile(style).Windup;
            return link == Link.None ? ticks : Math.Min(ticks, link == Link.Force ? 13 : 11);
        }

        public static int Damage(StrikeStyle style, Link link)
        {
            int normal = StrikeBook.Profile(style).Damage;
            return link switch
            {
                Link.Rise => 42 + normal / 5,
                Link.Force => 58 + normal / 4,
                Link.Slip => 28 + normal / 5,
                _ => normal
            };
        }


    }
}
