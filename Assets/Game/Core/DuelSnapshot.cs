using System.Numerics;

namespace Riftbound
{
    public struct FighterSnapshot
    {
        public Hero Hero;
        public ElementView Element;
        public float Height;
        public float VerticalSpeed;
        public byte Jumps;
        public StrikeStyle Style, Profile;
        public byte Chain;
        public bool Sprinting;
        public Vector2 Position;
        public Vector2 Aim;
        public int Health;
        public int SkillTicks;
        public int MarkTicks;
        public int HitsTaken;
        public byte LastHitCombo;
        public Link FollowUp;
        public bool Dodging;
        public byte DodgeTicks;   // remaining dodge ticks (roll progress)
        public byte StunTicks;    // remaining hitstun ticks
        public byte HitStyle;     // StrikeStyle of the last hit taken, DuelRules.SkillHit, or DuelRules.NoHit
        public AttackCue Cue;
        public Vector2 CuePoint;
        public int CueTicks;
        public bool HasBolt;
        public Vector2 BoltPosition;
        /// <summary>Sequence of the newest movement intent the host has simulated for this fighter (client reconciliation).</summary>
        public uint MoveAck;
    }

    public struct DuelSnapshot
    {
        public int Round;
        public int Tick;
        public int PhaseTicks;
        public byte ReadyMask;
        public byte RematchMask;
        public DuelPhase Phase;
        public DuelOutcome Outcome;
        public FighterSnapshot PlayerOne;
        public FighterSnapshot PlayerTwo;

        public FighterSnapshot PlayerThree, PlayerFour;
        public int[] Ladder;
        public byte Viewer, Mode, Connected;
        public int Count => (Mode & 1) == 1 ? 4 : 2;
        public int Full => (1 << Count)-1;
        public FighterSnapshot FighterAt(int seat) => seat switch { 0=>PlayerOne,1=>PlayerTwo,2=>PlayerThree,_=>PlayerFour };
        public int Rival(int seat)
        {
            if(Phase==DuelPhase.Fighting) return FighterAt(seat).Element.Target;
            int first=seat^1;
            if(Count==2) return first;
            int second=first^2;
            var me=FighterAt(seat).Position;
            return FighterAt(second).Health>0 && (FighterAt(first).Health<=0 ||
                Vector2.DistanceSquared(me,FighterAt(second).Position)<Vector2.DistanceSquared(me,FighterAt(first).Position))?second:first;
        }
    }
}
