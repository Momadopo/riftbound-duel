using System.Numerics;

namespace Riftbound
{
    internal sealed class ComputerDuel
    {
        private const int DecisionTicks = DuelRules.TicksPerSecond / 6;
        private int nextStrike;
        private int nextLink;
        private int nextDodge;
        private int rivalFreeAt;
        // After a hitstun ends, the bot will not open a fresh chain for this long, so it cannot stun-lock.
        private const int RespectTicks = 22;

        public DuelMatch Match { get; } = new DuelMatch();
        public bool Paused { get; set; }

        private static readonly System.Random opponents = new System.Random();
        private readonly System.Random random;

        public ComputerDuel(System.Random random = null)
        {
            this.random = random ?? opponents;
            Select(Hero.Gravity);
        }

        public void Select(Hero hero)
        {
            if (Match.Phase != DuelPhase.Lobby || !DuelRules.IsHero(hero))
                return;

            Match.SelectHero(0, hero);
            if ((Match.Snapshot().ReadyMask & 2) == 0)
                Match.ToggleReady(1);
        }

        public void Begin()
        {
            if (Match.Phase != DuelPhase.Lobby)
                return;

            // Draw once at confirmation. Skip the human's roster index without rerolling.
            int player = (int)Match.Snapshot().PlayerOne.Hero;
            int opponent = random.Next(DuelRules.HeroCount - 1);
            Match.SelectHero(1, (Hero)(opponent < player ? opponent : opponent + 1));
            if ((Match.Snapshot().ReadyMask & 2) == 0)
                Match.ToggleReady(1);
            Match.ToggleReady(0);
            Match.Start();
        }

        public void Rematch()
        {
            if (Match.Phase != DuelPhase.Results)
                return;

            nextStrike = nextDodge = rivalFreeAt = nextLink = 0;
            Match.VoteRematch(0);
            Match.VoteRematch(1);
        }

        public void Step()
        {
            if (Paused || Match.Phase == DuelPhase.Lobby || Match.Phase == DuelPhase.Results)
                return;

            if (Match.Phase == DuelPhase.Fighting && Match.Tick % DecisionTicks == 0)
                Decide(Match.Snapshot());
            Match.Step();
        }

        private void Decide(DuelSnapshot state)
        {
            var rival = state.PlayerOne;
            var bot = state.PlayerTwo;
            var offset = rival.Position - bot.Position;
            var aim = Vector2.Normalize(offset);
            var distance = offset.Length();
            if (rival.StunTicks > 0) rivalFreeAt = state.Tick + rival.StunTicks;
            var move = distance > 1.5f ? ArenaRoute.Toward(bot.Position, rival.Position, DecisionTicks) : Vector2.Zero;
            CombatAction? action = ChooseAction(bot, rival, distance);
            if (action == CombatAction.Dodge)
                move = new Vector2(-aim.Y, aim.X);

            // Use the same input and cooldown checks as the human player.
            uint sequence = (uint)state.Tick + 1;
            Match.Movement(1, state.Round, sequence, (move, aim, distance > 4.5f || (rival.Sprinting && distance > 2.8f)));
            if (action.HasValue)
                Match.Action(1, state.Round, sequence, (action.Value, aim));
        }

        private CombatAction? ChooseAction(FighterSnapshot bot, FighterSnapshot rival, float distance)
        {
            if (bot.Dodging || bot.Cue != AttackCue.None)
                return null;
            if (Match.Tick >= nextDodge && Threatened(bot, rival))
            {
                nextDodge = Match.Tick + DuelRules.DodgeCooldown;
                return CombatAction.Dodge;
            }
            if (bot.Height < ArenaLayout.CoverHeight && rival.Height >= ArenaLayout.CoverHeight &&
                bot.Jumps == 0 && distance < 3.6f)
                return CombatAction.Jump;
            if (bot.Height < ArenaLayout.CoverHeight && rival.Height < ArenaLayout.CoverHeight &&
                !float.IsPositiveInfinity(ArenaLayout.CoverContact(bot.Position, rival.Position, 0.12f)))
                return null;
            bool opening = bot.Chain == 0 && Match.Tick < rivalFreeAt + RespectTicks;
            if (distance < DuelRules.StrikeRange && Match.Tick >= nextStrike && !opening)
            {
                if (bot.Chain == 1 && bot.FollowUp == Link.None && bot.Jumps == 0 && Match.Tick <= nextStrike + 6)
                {
                    nextStrike = Match.Tick + 30;
                    return (CombatAction)((int)CombatAction.Rise + nextLink++ % 3);
                }
                bool finisher = bot.Chain == 2;
                nextStrike = Match.Tick + (finisher ? 70 : 20);
                return finisher ? CombatAction.Heavy : CombatAction.Strike;
            }

            const float range = DuelRules.PulseRange;
            if(!opening && bot.Element.Charge==100) return CombatAction.Ultimate;
            if(!opening && distance>4 && distance<17 && bot.Element.Energy>=20 &&
                bot.Element.Seconds(0)==0 && Match.Tick%120<DecisionTicks) return CombatAction.ElementAttack;
            if (bot.SkillTicks == 0 && distance < range && !rival.Dodging)
                return CombatAction.Skill;
            return null;
        }

        private static bool Threatened(FighterSnapshot bot, FighterSnapshot rival)
        {
            return rival.Cue==AttackCue.Pulse && rival.CueTicks<=DuelRules.DodgeTicks &&
                Vector2.Distance(bot.Position,rival.CuePoint)<DuelRules.PulseRadius;
        }
    }
}
