using System;
using System.Numerics;

namespace Riftbound
{
    public sealed class DuelMatch
    {
        private Fighter[] fighters = { new Fighter(Hero.Gravity, 0), new Fighter(Hero.Malik, 1) };
        private Elements elements;
        public byte Mode { get; private set; }
        public int Count => fighters.Length;
        private int Full => (1 << Count)-1;
        public void Configure(byte mode)
        {
            if(Phase!=DuelPhase.Lobby || mode>3) return;
            Mode=mode;
            Array.Resize(ref fighters,(mode&1)==1 ? 4 : 2);
            for(int i=2;i<Count;i++) fighters[i] ??= new Fighter((Hero)i,i);
            ready=0;
        }

        public void Customize(int seat, byte? skin=null, byte? assist=null)
        {
            if(!ValidSeat(seat)) return;
            var k=fighters[seat].Kit;
            if(assist.HasValue && assist.Value<=2) k.Assist=Mode>=2 && assist.Value>0?(byte)2:assist.Value;
            if(Phase!=DuelPhase.Lobby) return;
            if(skin.HasValue && skin.Value<=2) k.Skin=skin.Value;
            if(skin.HasValue) ready &= (byte)~(1<<seat);
        }

        internal void SetLatency(int seat,int ticks) => fighters[seat].Kit.Rewind=Math.Clamp(ticks,0,8);
        private byte ready;
        private byte rematch;
        private int deadline;

        public int Round { get; private set; }
        public int Tick { get; private set; }
        public DuelPhase Phase { get; private set; }
        public DuelOutcome Outcome { get; private set; }

        public void SelectHero(int seat, Hero hero)
        {
            if (!ValidSeat(seat) || Phase != DuelPhase.Lobby || !DuelRules.IsHero(hero))
                return;
            if (fighters[seat].Hero == hero)
                return;

            fighters[seat].Hero = hero;
            fighters[seat].Kit.Type=DuelRules.Power(hero);
            ready &= (byte)~(1 << seat);
        }

        public void ToggleReady(int seat)
        {
            if (ValidSeat(seat) && Phase == DuelPhase.Lobby)
                ready ^= (byte)(1 << seat);
        }

        public void Start()
        {
            if (Phase == DuelPhase.Lobby && ready == Full)
                BeginRound();
        }

        public void VoteRematch(int seat)
        {
            if (!ValidSeat(seat) || Phase != DuelPhase.Results)
                return;

            rematch ^= (byte)(1 << seat);
            if (rematch == Full)
                BeginRound();
        }

        public void Movement(int seat, int round, uint sequence, (Vector2 Move, Vector2 Aim) axes)
            => Movement(seat, round, sequence, (axes.Move, axes.Aim, false));

        public void Movement(int seat, int round, uint sequence, (Vector2 Move, Vector2 Aim, bool Sprint) axes)
        {
            if (CanAct(seat, round))
                fighters[seat].AcceptMovement(sequence, axes, Tick);
        }

        public void Action(int seat, int round, uint sequence, (CombatAction Kind, Vector2 Aim) action)
        {
            if (CanAct(seat, round))
                fighters[seat].AcceptAction(sequence, action.Kind, action.Aim);
        }

        public void Step()
        {
            Tick++;
            if (Phase == DuelPhase.Countdown && Tick >= deadline)
            {
                Phase = DuelPhase.Fighting;
                deadline = Tick + DuelRules.RoundTicks;
                return;
            }

            if (Phase == DuelPhase.Fighting)
                Fight();
        }

        public DuelSnapshot Snapshot() => new DuelSnapshot
        {
            Round = Round,
            Tick = Tick,
            Phase = Phase,
            PhaseTicks = Math.Max(0, deadline - Tick),
            Outcome = Outcome,
            ReadyMask = ready,
            RematchMask = rematch,
            PlayerOne = Project(fighters[0]),
            PlayerTwo = Project(fighters[1]), Mode=Mode,
            PlayerThree = Count==4 ? Project(fighters[2]) : default,
            PlayerFour = Count==4 ? Project(fighters[3]) : default
        };

        private bool CanAct(int seat, int round) =>
            ValidSeat(seat) && round == Round && Phase == DuelPhase.Fighting && fighters[seat].Health>0;

        private bool ValidSeat(int seat) => seat>=0 && seat<Count;

        private void BeginRound()
        {
            Round++;
            for (int i=0;i<Count;i++)
            {
                var old=fighters[i];
                var f=fighters[i]=new Fighter(old.Hero,i);
                f.Kit.Skin=old.Kit.Skin; f.Kit.Assist=Mode>=2 && old.Kit.Assist>0?(byte)2:old.Kit.Assist;
            }
            elements=new Elements(fighters);
            ready = 0;
            rematch = 0;
            Outcome = DuelOutcome.None;
            Phase = DuelPhase.Countdown;
            deadline = Tick + DuelRules.CountdownTicks;
        }

        private int Rival(int i)
        {
            int r=i^1;
            if(Count==2) return r;
            int other=r^2;
            var a=fighters[i];
            float Score(Fighter b)
            {
                if (b.Health<=0) return float.PositiveInfinity;
                var d=b.Position-a.Position;
                return d.Length()*(1.4f-0.65f*Vector2.Dot(a.Aim,DuelRules.Facing(d,a.Aim)));
            }
            return Score(fighters[r])<=Score(fighters[other]) ? r : other;
        }

        private ElementView View(Fighter f)
        {
            var view=f.Kit.View(Tick);
            if(Phase==DuelPhase.Fighting)
            {
                var rival=fighters[Rival(Array.IndexOf(fighters,f))];
                elements.Aim(f,rival,f.Aim,out bool locked);
                if(locked && f.Health>0) view.Effects|=Effect.Locked;
                view.Target=(byte)Array.IndexOf(fighters,rival);
            }
            return view;
        }

        private void Fight()
        {
            elements.StartTick(Tick);
            Span<int> targets=stackalloc int[4];
            Span<int> damage=stackalloc int[4];
            Span<Vector2> pull=stackalloc Vector2[4];
            Span<bool> pulls=stackalloc bool[4];
            for(int i=0;i<Count;i++) targets[i]=Rival(i);
            for(int n=0;n<Count;n++)
            {
                int i=(Tick+n)%Count;
                var f=fighters[i]; var b=fighters[targets[i]];
                if(f.Health<=0) continue;
                elements.Advance(f,b);
                var before=f.Position;
                bool visible=elements.CanTrack(f,b);
                f.AdvanceAction(Tick,visible?b.Position:(Vector2?)null);
                if(visible && f.PendingAttack==AttackCue.Pulse && f.AttackTick-Tick>=6)
                    f.TrackAttack(b.Position);
                f.Move(Tick,b.Position);
                elements.BlockRocks(f,before);
            }
            damage.Clear(); pulls.Clear();
            for(int i=0;i<Count;i++)
            {
                var f=fighters[i]; var b=fighters[targets[i]];
                if(f.Health<=0 || b.Health<=0) continue;
                if(f.PendingAttack==AttackCue.Strike && elements.CanTrack(f,b)) f.TrackAttack(b.Position);
                if(f.PendingAttack==AttackCue.Pulse && !f.PulseLocked)
                {
                    float along=Math.Clamp(Vector2.Dot(b.Position-f.Position,f.AttackAim),0,DuelRules.PulseRange);
                    f.AttackPoint=ArenaLayout.ClampToCourt(f.Position+f.AttackAim*along,0);
                }
                if (!elements.Clear(f.Position,b.Position) && (f.PendingAttack==AttackCue.Strike || f.PendingAttack==AttackCue.Pulse) &&
                    f.AttackTick<=Tick && f.Motion.Height<1.2f && b.Motion.Height<1.2f) f.PendingAttack=AttackCue.None;

                bool pulse=f.PendingAttack==AttackCue.Pulse;
                var hit=Combat.Resolve(f,b,Tick);
                damage[i]=elements.Damage(f,b,pulse ? hit.Damage : (int)MathF.Round(hit.Damage*0.88f));
                if(hit.PullCenter.HasValue) { pulls[i]=true; pull[i]=hit.PullCenter.Value; }
            }
            for(int i=0;i<Count;i++)
            {
                var b=fighters[targets[i]];
                b.TakeDamage(damage[i]);
                if(pulls[i]) b.PullToward(pull[i],fighters[i].Position);
            }
            int left=fighters[0].Health+(Count==4?fighters[2].Health:0);
            int right=fighters[1].Health+(Count==4?fighters[3].Health:0);
            if(left>0 && right>0 && Tick<deadline) return;
            Outcome=left==right?DuelOutcome.Draw:left>right?DuelOutcome.PlayerOne:DuelOutcome.PlayerTwo;
            Phase=DuelPhase.Results; deadline=Tick;
            foreach(var f in fighters) f.Halt();
        }

        private FighterSnapshot Project(Fighter fighter) => new FighterSnapshot
        {
            Hero = fighter.Hero,
            Element = View(fighter),
            Height = fighter.Motion.Height,
            VerticalSpeed = fighter.Motion.VerticalSpeed,
            Jumps = fighter.Motion.Jumps,
            Sprinting = fighter.Motion.Sprinting,
            Style = fighter.Animation, Profile = fighter.Style,
            Chain = fighter.ChainAt(Tick),
            Health = fighter.Health,
            Position = fighter.Position,
            Aim = fighter.Facing,
            HitsTaken = fighter.HitsTaken,
            LastHitCombo = fighter.LastHitCombo,
            FollowUp = fighter.FollowUp,
            SkillTicks = Math.Max(0, fighter.SkillReady - Tick),
            Dodging = Tick < fighter.DodgeUntil,
            DodgeTicks = (byte)Math.Clamp(fighter.DodgeUntil - Tick, 0, 255),
            StunTicks = (byte)Math.Clamp(fighter.StunUntil - Tick, 0, 255),
            HitStyle = fighter.LastHit,
            Cue = fighter.PendingAttack,
            CuePoint = fighter.AttackPoint,
            CueTicks = fighter.PendingAttack == AttackCue.None ? 0 : fighter.AttackTick - Tick,
            MoveAck = fighter.MovementSequence
        };
    }
}
