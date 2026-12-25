using System;
using System.Numerics;

namespace Riftbound
{
    public static class DuelCoreChecks
    {
        public static void Run()
        {
            RunCase("Five fighters, ranked teams, element lock and rematch", TeamLobby);
            RunCase("Full tracking, cover, guard, manual aim and dodge", AimAssist);
            RunCase("Chain, shock cap, blink, field and conductive guard", Lightning);
            RunCase("Ice smash, air gust, burn, mud, armor and flight", ElementKits);
            RunCase("Ready, independent picks and countdown", Lobby);
            RunCase("Stale input, ownership bounds and input timeout", Input);
            RunCase("Swept movement against cover, players and perimeter", ArenaCollision);
            RunCase("R1 damage, timing, range and cooldown across all matchups", PulseParity);
            RunCase("Symmetric R1 duels and a missed cast in either seat", DuelSymmetry);
            RunCase("Five equal projectiles, predictive lead, cover and dodge", Shots);
            RunCase("Single-tick double knockout", SimultaneousKnockout);
            RunCase("Timed wins, draws and three clean rematches", TimeoutAndRematch);
            RunCase("IPv4 address parsing", Endpoints);
            RunCase("Every solo pick can face all four other heroes", RandomOpponents);
            RunCase("Offline picks, pause, combat and immediate rematch", OfflineDuel);
            RunCase("Computer navigates around both cover blocks", ComputerNavigation);
            RunCase("Turnaround tracking and melee parity", MeleeParity);
            RunCase("Sprint, braking, and analog input", Footwork);
            RunCase("Realistic jump arc, double jump, landing and cover vault", AirControl);
            RunCase("Contact impulse, range, dodge and counter", Impacts);
            RunCase("Repeatable momentum and fast second tap", RepeatMotion);
            RunCase("Hitstun, interrupt, lunge and aim assist", HitReaction);
            RunCase("Turn reversal, lock-on facing, coyote time and landing buffer", Responsiveness);
            RunCase("Buffered light, heavy and airborne attack chains", Combos);
            RunCase("Dodge roll burst, distance and exit momentum", DodgeRoll);
            RunCase("Snapshot hit style, hitstun and dodge progress", ReactionSnapshot);
            RunCase("Computer leaves openings after its hitstun", ComputerRespect);
            RunCase("Online guest prediction under latency, jitter and loss", GuestPrediction);
            RunCase("Round length: combos, scaling and comeback time", FightLength);
            RunCase("Footwork, sprint skid, body weight and momentum", BodyMechanics);
        }

        private static void RunCase(string name, Action check)
        {
            check();
            Console.WriteLine($"PASS  {name}");
        }

        private static void TeamLobby()
        {
            Expect(!DuelRules.IsHero((Hero)5) && DuelRules.HeroCount==5,"retired sixth hero");
            var m=new DuelMatch();
            m.Configure(3);
            for(int i=0;i<4;i++)
            {
                m.SelectHero(i,(Hero)(i+1));
                m.Customize(i,2,1);
                m.ToggleReady(i);
            }
            m.Start();
            m.Configure(0);
            m.SelectHero(3,Hero.Layla);
            for(int t=0;t<=DuelRules.CountdownTicks+DuelRules.RoundTicks;t++) m.Step();
            Expect(m.Phase==DuelPhase.Results && m.Count==4 && m.Outcome==DuelOutcome.Draw,"four seats");
            for(int i=0;i<4;i++) m.VoteRematch(i);
            var s=m.Snapshot();
            Expect(s.Round==2 && s.PlayerOne.Element.Type==Element.Electricity && s.PlayerTwo.Element.Type==Element.Water && s.PlayerThree.Element.Type==Element.Fire && s.PlayerFour.Element.Type==Element.Air && s.PlayerFour.Element.Skin==2,"lock");
        }

        private static Fighter Spawn(int seat,Element type,float x)
        {
            var f=new Fighter((Hero)seat,seat){Position=new Vector2(x,0)};
            f.Kit.Type=type;
            f.Kit.Aim=Vector2.UnitX;
            return f;
        }

        private static void AimAssist()
        {
            var a=Spawn(0,Element.Fire,0); var b=Spawn(1,Element.Water,8);
            var e=new Elements(new[]{a,b}); e.StartTick(1);
            var dir=Vector2.Normalize(new Vector2(1,0.13f));
            float light=e.Aim(a,b,dir).Y;
            a.Kit.Assist=2;
            Expect(e.Aim(a,b,dir).Y==light && light==0,"same automatic aim");
            Expect(e.Aim(a,b,-Vector2.UnitX)==Vector2.UnitX,"opponent behind");
            b.DodgeUntil=3;
            Expect(e.Aim(a,b,dir)==dir,"dodge");
            b.Kit.Guard=6; e.StartTick(4);
            Expect(e.Aim(a,b,dir)==dir,"guard");
            b.Kit.Zone=Zone.Rock; b.Kit.Center=new Vector2(4,0); b.Kit.ZoneEnd=10; e.StartTick(7);
            Expect(e.Aim(a,b,dir)==dir,"terrain");
            a.Kit.Assist=0; e.StartTick(11);
            Expect(e.Aim(a,b,dir)==dir,"disabled");
        }

        private static void Lightning()
        {
            var a=Spawn(0,Element.Electricity,0); var b=Spawn(1,Element.Water,3);
            var ally=Spawn(2,Element.Fire,4); var other=Spawn(3,Element.Earth,6);
            var e=new Elements(new[]{a,b,ally,other});
            e.StartTick(1); b.Kit.Request=1; e.Advance(b,a);
            a.Kit.Request=2; e.Advance(a,b);
            Expect(b.Kit.Shield==93 && b.StunUntil==31 && other.Health<DuelRules.MaxHealth &&
                other.StunUntil==31 && ally.Health==DuelRules.MaxHealth,"chain");
            for(int i=1;i<=9;i++) { e.StartTick(1+280*i); a.Kit.Energy=100; a.Kit.Request=2; e.Advance(a,b); }
            Expect(b.Kit.ShockUsed==240 && b.StunUntil<2520,"stun budget");
            e.StartTick(2620); a.Kit.Energy=100; a.Kit.Request=3; e.Advance(a,b);
            Expect(a.Position.X>4 && a.ProtectedUntil>2620,"blink");
            e.StartTick(2630); a.Kit.Request=1; int hp=b.Health; e.Advance(a,b);
            Expect(b.Health<hp,"field");
            a.Kit.Charge=100; e.StartTick(2640); a.Kit.Request=6; e.Advance(a,b);
            Expect(a.Kit.Avatar>2640 && a.Kit.Charge==0,"avatar");
        }

        private static void ElementKits()
        {
            var a=Spawn(0,Element.Water,0); var b=Spawn(1,Element.Earth,3);
            var e=new Elements(new[]{a,b});
            void Cast(int tick,int slot) { e.StartTick(tick); a.Kit.Request=slot; e.Advance(a,b); }
            Cast(1,1); Cast(10,2);
            for(int i=11;i<19;i++) Cast(i,-1);
            Expect(b.Kit.Slow>18 && b.Kit.Frozen>70 && a.Kit.Shield==0,"ice and mud");
            a.Kit.Type=Element.Fire; a.Kit.Ready[2]=0; Cast(20,2);
            for(int i=21;i<30;i++) Cast(i,-1);
            Expect(b.Kit.Burn>30 && b.Kit.Blind>30,"steam");
            b.Kit.Guard=140;
            b.Kit.Shield=120; Expect(e.Damage(a,b,100)==0 && b.Kit.Shield==20,"shield capacity");
            b.Kit.Shield=120;
            b.Kit.Type=Element.Air;
            int hp=b.Health; Cast(60,0);
            for(int i=61;i<70;i++) Cast(i,-1);
            Expect(b.Health==hp,"gust");
            a.Kit.Type=Element.Air; Cast(90,3); Cast(91,-1);
            Expect(a.Kit.Stamina==99 && a.Motion.Height>0,"flight");
        }

        private static void Lobby()
        {
            var match = new DuelMatch();
            match.ToggleReady(0);
            match.Start();
            Expect(match.Phase == DuelPhase.Lobby, "A solo player must not start.");
            match.SelectHero(0, Hero.Malik);
            match.SelectHero(1, (Hero)255);
            Expect(match.Snapshot().ReadyMask == 0, "A changed pick clears its owner's ready flag.");
            Expect(match.Snapshot().PlayerTwo.Hero == Hero.Malik, "Unknown picks must be rejected.");
            match.ToggleReady(0);
            match.ToggleReady(1);
            match.Start();
            Step(match, DuelRules.CountdownTicks - 1);
            Expect(match.Phase == DuelPhase.Countdown, "Count-in must last exactly three seconds.");
            match.Step();
            Expect(match.Phase == DuelPhase.Fighting, "Round must begin after the count-in.");
        }

        private static void Input()
        {
            var match = StartMatch();
            var from = match.Snapshot();
            match.Movement(2, match.Round, 1, (Vector2.UnitX, Vector2.UnitX));
            match.Movement(1, 0, 1, (-Vector2.UnitX, -Vector2.UnitX));
            match.Movement(1, match.Round, 2, (new Vector2(float.NaN, 0), -Vector2.UnitX));
            match.Movement(0, match.Round, 2, (Vector2.UnitX, Vector2.UnitX));
            match.Movement(0, match.Round, 1, (-Vector2.UnitX, -Vector2.UnitX));
            Step(match, 30);
            var settled = match.Snapshot();
            Expect(settled.PlayerOne.Position.X > from.PlayerOne.Position.X, "Old samples cannot replace newer input.");
            Expect(settled.PlayerTwo.Position == from.PlayerTwo.Position, "Bad seat, epoch and NaN must have no effect.");
            Step(match, 30);
            Expect(match.Snapshot().PlayerOne.Position == settled.PlayerOne.Position, "Lost input must neutralize.");
        }

        private static void PulseParity()
        {
            for(int i=0;i<5;i++)
            for(int j=0;j<5;j++)
            {
                var m=new DuelMatch();
                m.SelectHero(0,(Hero)i); m.SelectHero(1,(Hero)j);
                m.ToggleReady(0); m.ToggleReady(1); m.Start(); Step(m,DuelRules.CountdownTicks);
                m.Action(0,1,1,(CombatAction.Skill,-Vector2.UnitX));
                m.Step();
                var cast=m.Snapshot().PlayerOne;
                Expect(cast.Cue==AttackCue.Pulse && cast.SkillTicks==360 && cast.CueTicks==18,"R1 timing");
                Step(m,17);
                Expect(m.Snapshot().PlayerTwo.Health==1500,"premature pulse");
                m.Step();
                Expect(m.Snapshot().PlayerTwo.Health==1420,"R1 damage at 27 m");
                m.Action(0,1,2,(CombatAction.Skill,Vector2.UnitX)); Step(m,40);
                Expect(m.Snapshot().PlayerTwo.Health==1420,"R1 cooldown");
            }
            foreach(float gap in new[]{1.1f,8f,28f,29f})
            {
                var a=Spawn(0,Element.Earth,-14); var b=Spawn(1,Element.Fire,gap-14);
                a.AcceptAction(1,CombatAction.Skill,-Vector2.UnitX);
                a.AdvanceAction(1,b.Position);
                Expect(Combat.Resolve(a,b,19).Damage==(gap<=28?80:0),"pulse range");
            }
        }

        private static void ArenaCollision()
        {
            var start = new Vector2(-1, 0);
            var after = ArenaLayout.Walk(start, new Vector2(2, 0), Vector2.Zero);
            Expect(after.X < 0 && Vector2.Distance(after, Vector2.Zero) >= 2 * DuelRules.FighterRadius,
                "A pull or dash must not pass through an opponent.");
            var glance = ArenaLayout.Walk(new Vector2(-1.2f, 0.3f), new Vector2(1, 0), Vector2.Zero);
            Expect(glance.Y > 0.3f && Vector2.Distance(glance, Vector2.Zero) >= 2 * DuelRules.FighterRadius - 0.001f,
                "A glancing contact must slide around the opponent.");

            var coverStart = ArenaLayout.NorthCover - Vector2.UnitY * 2;
            var blocked = ArenaLayout.Walk(coverStart, Vector2.UnitY * 4, new Vector2(7, 7));
            Expect(blocked.Y < ArenaLayout.NorthCover.Y &&
                float.IsPositiveInfinity(ArenaLayout.CoverContact(blocked, blocked, DuelRules.FighterRadius)),
                "A long displacement must not tunnel through cover.");
            Expect(Vector2.Distance(blocked, coverStart) > 0.5f, "Contact with the angled cover must slide along it.");

            var edge = ArenaLayout.Walk(new Vector2(16, 0), Vector2.UnitX * 4, Vector2.Zero);
            Expect(edge.X <= ArenaLayout.Width / 2 - DuelRules.FighterRadius, "The capsule must stay inside the court.");
        }

        private static void DuelSymmetry()
        {
            // Identical casts give a draw. Missing a single window must cost either seat the round.
            for(int left=0;left<5;left++)
            for(int right=0;right<5;right++)
            for(int skip=-1;skip<2;skip++)
            {
                var match=new DuelMatch();
                match.SelectHero(0,(Hero)left); match.SelectHero(1,(Hero)right);
                match.ToggleReady(0); match.ToggleReady(1); match.Start();
                Step(match,DuelRules.CountdownTicks);
                for(uint cast=1;cast<=19;cast++)
                {
                    for(int seat=0;seat<2;seat++)
                        if(cast!=1 || seat!=skip)
                            match.Action(seat,1,cast,(CombatAction.Skill,Vector2.UnitY));
                    Step(match,DuelRules.PulseCooldown);
                }
                var expected=skip<0?DuelOutcome.Draw:skip==0?DuelOutcome.PlayerTwo:DuelOutcome.PlayerOne;
                Expect(match.Outcome==expected,$"Unexpected R1 winner {left} vs {right}, skip {skip}");
            }
        }

        private static void Shots()
        {
            for(int i=0;i<5;i++)
            foreach(float gap in new[]{1.15f,12f,27f})
            {
                var a=Spawn(0,(Element)i,-13); var b=Spawn(1,Element.Water,gap-13);
                var e=new Elements(new[]{a,b}); a.Kit.Request=0; a.Kit.Aim=-Vector2.UnitX;
                for(int t=1;t<=60;t++){e.StartTick(t);e.Advance(a,b);}
                Expect(b.Health==1466 && b.StunUntil<=0 && a.Kit.Ready[0]==33,"basic projectile parity");
            }
            var shooter=Spawn(0,Element.Earth,0); var runner=Spawn(1,Element.Fire,16);
            var rules=new Elements(new[]{shooter,runner});
            for(int t=1;t<=80;t++)
            {
                Drive(runner,t,Vector2.UnitY,false);
                if(t==31) shooter.Kit.Request=0;
                rules.StartTick(t); rules.Advance(shooter,runner);
            }
            Expect(runner.Health==1466,$"lead a strafing target {runner.Position} {runner.Health} {shooter.Kit.Orb} {shooter.Kit.Velocity} {shooter.Kit.Expires}");
            foreach(bool dodge in new[]{false,true})
            {
                shooter=Spawn(0,Element.Air,0); runner=Spawn(1,Element.Fire,6);
                rules=new Elements(new[]{shooter,runner});
                if(dodge) runner.DodgeUntil=40;
                else {runner.Kit.Zone=Zone.Rock; runner.Kit.Center=new Vector2(3,0); runner.Kit.ZoneEnd=90;}
                shooter.Kit.Request=0;
                for(int t=1;t<=60;t++){rules.StartTick(t);rules.Advance(shooter,runner);}
                Expect(runner.Health==1500,"protected shot");
            }
        }

        private static int Scaled(int damage, int chain) =>
            Math.Max(1, (int)MathF.Round(damage * MathF.Max(DuelRules.ComboDamageFloor, 1f - DuelRules.ComboDamageStep * chain)));


        private static void SimultaneousKnockout()
        {
            // Use identical fighters so both sides have the same contact tick and damage.
            var match = new DuelMatch();
            match.SelectHero(1, Hero.Gravity);
            match.ToggleReady(0);
            match.ToggleReady(1);
            match.Start();
            Step(match, DuelRules.CountdownTicks);
            Approach(match);
            for (uint attack = 1; attack <= 80 && match.Phase == DuelPhase.Fighting; attack++)
            {
                match.Action(0, match.Round, attack, (CombatAction.Strike, Vector2.UnitX));
                match.Action(1, match.Round, attack, (CombatAction.Strike, -Vector2.UnitX));
                for (uint frame = 0; frame < DuelRules.StrikeCooldown; frame++)
                {
                    uint sequence = 200 + attack * 100 + frame;
                    match.Movement(0, match.Round, sequence, (Vector2.UnitX, Vector2.UnitX));
                    match.Movement(1, match.Round, sequence, (-Vector2.UnitX, -Vector2.UnitX));
                    match.Step();
                }
            }

            var snapshot = match.Snapshot();
            Expect(snapshot.Phase == DuelPhase.Results && snapshot.Outcome == DuelOutcome.Draw, "Double KO must draw.");
            Expect(snapshot.PlayerOne.Health == 0 && snapshot.PlayerTwo.Health == 0, "Both final hits must resolve.");
        }

        private static void TimeoutAndRematch()
        {
            var match = StartMatch();
            Approach(match);
            match.Action(0, match.Round, 1, (CombatAction.Strike, Vector2.UnitX));
            Step(match, match.Snapshot().PhaseTicks);
            Expect(match.Outcome == DuelOutcome.PlayerOne, "Higher HP wins the timeout.");
            for (int round = 2; round <= 4; round++)
            {
                match.VoteRematch(1);
                Expect(match.Phase == DuelPhase.Results, "One vote cannot restart.");
                match.VoteRematch(0);
                VerifyReset(match.Snapshot(), round);
                Step(match, DuelRules.CountdownTicks);
                match.Action(0, round - 1, uint.MaxValue, (CombatAction.Skill, Vector2.UnitX));
                Step(match, DuelRules.RoundTicks);
                Expect(match.Outcome == DuelOutcome.Draw, "Tied timeout must draw.");
            }
        }

        private static void VerifyReset(DuelSnapshot snapshot, int round)
        {
            Expect(snapshot.Round == round && snapshot.Phase == DuelPhase.Countdown && snapshot.Outcome == DuelOutcome.None,
                "Rematch must start a fresh round.");
            for (int seat = 0; seat < 2; seat++)
            {
                var fighter = snapshot.FighterAt(seat);
                Expect(fighter.Health == DuelRules.MaxHealth && fighter.HitsTaken == 0 && fighter.SkillTicks == 0 &&
                    fighter.MarkTicks == 0 && fighter.Cue == AttackCue.None && !fighter.HasBolt &&
                    fighter.Position == ArenaLayout.Spawn(seat), "Rematch must reset all fighter state.");
            }
        }

        private static void RandomOpponents()
        {
            var random=new Random(93);
            for(int i=0;i<DuelRules.HeroCount;i++)
            {
                int seen=0;
                for(int n=0;n<100;n++)
                {
                    var game=new ComputerDuel(random);
                    game.Select((Hero)i);
                    game.Begin();
                    var state=game.Match.Snapshot();
                    Expect(state.Phase==DuelPhase.Countdown && state.PlayerOne.Hero==(Hero)i,"selection");
                    seen|=1<<(int)state.PlayerTwo.Hero;
                }
                Expect(seen==(((1<<DuelRules.HeroCount)-1)^(1<<i)),"uniform candidate set");
            }
        }

        private static void OfflineDuel()
        {
            for (Hero hero=0; (int)hero<DuelRules.HeroCount; hero++)
            {
                var duel = new ComputerDuel(new Random(37));
                duel.Select(hero);
                duel.Begin();
                var lobby = duel.Match.Snapshot();
                Expect(lobby.PlayerOne.Hero == hero && lobby.PlayerTwo.Hero != hero &&
                    lobby.PlayerTwo.Element.Type==DuelRules.Power(lobby.PlayerTwo.Hero), "Random opponent and power");
                duel.Paused = true;
                duel.Step();
                Expect(duel.Match.Tick == 0, "Paused countdown advanced.");
                duel.Paused = false;
                bool skill = false;
                // Give the bot 30 seconds of active fighting, excluding the countdown.
                for (int i = 0; i < DuelRules.CountdownTicks + 30 * DuelRules.TicksPerSecond; i++)
                {
                    duel.Step();
                    skill |= duel.Match.Snapshot().PlayerTwo.SkillTicks > 0;
                }
                Expect(skill && duel.Match.Outcome == DuelOutcome.PlayerTwo,
                    $"{lobby.PlayerTwo.Hero} failed vs idle {hero}, skill={skill} hp={duel.Match.Snapshot().PlayerOne.Health}.");
                duel.Rematch();
                var fresh = duel.Match.Snapshot();
                Expect(fresh.PlayerTwo.Hero==lobby.PlayerTwo.Hero && fresh.Round == 2 && fresh.Phase == DuelPhase.Countdown && fresh.PlayerOne.Health == DuelRules.MaxHealth,
                    "Solo replay must work without a second vote.");
            }
        }

        private static void MeleeParity()
        {
            foreach(var button in new[]{CombatAction.Strike,CombatAction.Heavy})
            for(int i=0;i<5;i++)
            {
                var a=new Fighter((Hero)i,0){Position=Vector2.Zero};
                var b=new Fighter((Hero)((i+1)%5),1){Position=Vector2.UnitX*1.6f};
                a.AcceptAction(1,button,-Vector2.UnitX);
                a.AdvanceAction(1,b.Position);
                b.Position=-b.Position;
                a.TrackAttack(b.Position);
                var stats=StrikeBook.Profile(button==CombatAction.Strike?StrikeStyle.Jab:StrikeStyle.Hammer);
                Expect(a.AttackTick==1+stats.Windup && a.RecoverUntil==1+stats.Cycle,"identical melee timing");
                Expect(a.Facing.X<-.99f && Combat.Resolve(a,b,a.AttackTick).Damage==stats.Damage,"cross-behind");
            }
        }

        private static void ComputerNavigation()
        {
            foreach (var cover in new[] { ArenaLayout.NorthCover, ArenaLayout.SouthCover })
            foreach (var axis in new[] { Vector2.UnitX, Vector2.UnitY, Vector2.Normalize(new Vector2(1, -1)) })
            {
                var target = cover + axis * 5;
                var position = cover - axis * 5;
                for (int i = 0; i < 60 && Vector2.Distance(position, target) > 1.5f; i++)
                {
                    var direction = ArenaRoute.Toward(position, target, 10);
                    for (int tick = 0; tick < 10; tick++)
                        position = ArenaLayout.Walk(position, direction * DuelRules.MoveSpeed / DuelRules.TicksPerSecond, target);
                }
                Expect(Vector2.Distance(position, target) <= 1.5f, $"Computer stuck near {cover} on {axis} at {position}");
            }
        }

        private static void Footwork()
        {
            var walker = new Fighter(Hero.Malik, 0);
            var runner = new Fighter(Hero.Malik, 0);
            var analog = new Fighter(Hero.Malik, 0);
            for (int tick = 1; tick <= 60; tick++)
            {
                Drive(walker, tick, Vector2.UnitX, false);
                Drive(runner, tick, Vector2.UnitX, true);
                Drive(analog, tick, Vector2.UnitX * 0.5f, false);
                if (tick == 1)
                    Expect(runner.Position.X - ArenaLayout.Spawn(0).X < 0.03f, "Instant acceleration.");
            }
            Expect(runner.Position.X > walker.Position.X + 1.2f && walker.Position.X > analog.Position.X + 1.5f,
                "Sprint and half stick must travel different distances.");
            float start = runner.Position.X;
            for (int t = 61; t <= 80; t++) Drive(runner, t, Vector2.Zero, false);
            float rest = runner.Position.X;
            Drive(runner, 81, Vector2.Zero, false);
            Expect(rest > start && rest < start + 1.25f && rest == runner.Position.X, "Braking failed.");
        }

        private static void Drive(Fighter fighter, int tick, Vector2 movement, bool sprint)
        {
            fighter.AcceptMovement((uint)tick, (movement, Vector2.UnitX, sprint), tick);
            fighter.AdvanceAction(tick);
            fighter.Move(tick, ArenaLayout.Spawn(1));
        }

        private static void AirControl()
        {
            var fighter = new Fighter(Hero.Gravity, 0);
            fighter.AcceptAction(1, CombatAction.Jump, Vector2.UnitX);
            for (int t = 1; t <= 28; t++) Drive(fighter, t, Vector2.Zero, false);
            // Earth gravity: 4.6 m/s take-off peaks at about 1.08 m after ~0.47 s.
            Expect(fighter.Motion.Height > 1.0f && fighter.Motion.Height < 1.12f, $"Jump apex changed ({fighter.Motion.Height:F2} m).");
            fighter.AcceptAction(2, CombatAction.Jump, Vector2.UnitX);
            Drive(fighter, 29, Vector2.Zero, false);
            Expect(fighter.Motion.Jumps == 2 && fighter.Motion.VerticalSpeed > 4, "Double jump failed.");
            fighter.AcceptAction(3, CombatAction.Jump, Vector2.UnitX);
            Drive(fighter, 30, Vector2.Zero, false);
            Expect(fighter.Motion.Jumps == 2 && fighter.Motion.VerticalSpeed < 4.4f, "Third jump was allowed.");
            int landed = 0;
            for (int t = 31; t <= 110 && landed == 0; t++)
            {
                Drive(fighter, t, Vector2.Zero, false);
                if (fighter.Motion.Grounded) landed = t;
            }
            Expect(landed >= 94 && landed <= 100 && fighter.Motion.Jumps == 0, $"Airtime or grounding changed (landed tick {landed}).");
            for (int t = landed + 1; t <= landed + 40; t++) Drive(fighter, t, Vector2.Zero, false);
            Expect(fighter.Motion.Height == 0, "A stale press fired after the landing buffer.");
            fighter = new Fighter(Hero.Gravity, 0) { Position = ArenaLayout.NorthCover - Vector2.UnitY * 2.6f };
            for (int t = 115; t <= 135; t++) Drive(fighter, t, Vector2.UnitY, false);
            fighter.AcceptAction(4, CombatAction.Jump, Vector2.UnitY);
            for (int t = 136; t <= 200; t++) Drive(fighter, t, t < 160 ? Vector2.UnitY : Vector2.Zero, false);
            Expect(fighter.Motion.Height == ArenaLayout.CoverHeight && fighter.Motion.Jumps == 0, $"Missed vault {fighter.Position}, height {fighter.Motion.Height}.");
            for (int t = 201; t < 300; t++) Drive(fighter, t, Vector2.UnitY, false);
            Expect(fighter.Motion.Height == 0 && fighter.Position.Y > ArenaLayout.NorthCover.Y + 1.5f, "Stuck on ledge.");
        }

        private static void Impacts()
        {
            float jab = Push(StrikeStyle.Jab, 1.6f);
            float hammer = Push(StrikeStyle.Hammer, 1.6f);
            Expect(MathF.Abs(jab-0.09444f)<0.001f && MathF.Abs(hammer-0.52333f)<0.001f, $"Impact distance changed {jab}, {hammer}.");
            Expect(Push(StrikeStyle.Hammer, 3f) == 0, "Miss applied recoil.");
            Expect(Push(StrikeStyle.Hammer, 1.6f, dodge: true) == 0, "Dodge applied recoil.");
            Expect(Push(StrikeStyle.Hammer, 1.6f, counter: true) == 0, "Counter applied recoil.");
        }

        private static float Push(StrikeStyle style, float distance, bool dodge = false, bool counter = false)
        {
            var attacker = new Fighter(Hero.Gravity, 0) { Position = Vector2.Zero };
            attacker.AcceptAction(1, style == StrikeStyle.Jab ? CombatAction.Strike : CombatAction.Heavy, Vector2.UnitX);
            attacker.AdvanceAction(1);
            int contact = attacker.AttackTick;
            var target = new Fighter(Hero.MirrorMimic, 1)
            {
                Position = Vector2.UnitX * distance, DodgeUntil = dodge ? contact + 1 : 0,
                PendingAttack = counter ? AttackCue.Counter : AttackCue.None, AttackTick = contact + 4
            };
            var hit = Combat.Resolve(attacker, target, contact);
            for (int i = contact + 1; i <= contact + 30; i++) target.Move(i, attacker.Position);
            Expect((hit.Damage > 0) == (target.Position.X > distance), "Damage and recoil disagree.");
            return target.Position.X - distance;
        }

        private static void RepeatMotion()
        {
            var a = new Fighter(Hero.Noura, 0);
            var b = new Fighter(Hero.Noura, 0);
            float atFifty = 0, airSpeed = 0;
            var players = new[] { a, b };
            for (int tick = 1; tick <= 120; tick++)
            {
                foreach (var player in players)
                {
                    if (tick == 32 || tick == 34)
                        player.AcceptAction((uint)tick, CombatAction.Jump, Vector2.UnitX);
                    Drive(player, tick, tick < 32 ? Vector2.UnitX : Vector2.Zero, true);
                }
                Expect(a.Position == b.Position && a.Motion.Height == b.Motion.Height, "Movement diverged.");
                if (tick == 38) Expect(a.Motion.Jumps == 2 && a.Motion.VerticalSpeed > 0, "A quick second press must be buffered.");
                if (tick == 50) { atFifty = a.Position.X; airSpeed = a.Motion.Velocity.X; }
                if (tick == 60) Expect(airSpeed > 4f && MathF.Abs(a.Position.X - atFifty - airSpeed / 6f) < 0.001f, "Airborne horizontal momentum must carry unchanged.");
            }
        }

        private static void HitReaction()
        {
            var attacker = new Fighter(Hero.Gravity, 0) { Position = Vector2.Zero };
            var target = new Fighter(Hero.Gravity, 1) { Position = new Vector2(1.6f, 0.5f) };
            // Aim 17° off the target: the assist bends the strike onto it.
            target.AcceptAction(1, CombatAction.Heavy, -Vector2.UnitX);
            target.AdvanceAction(1);
            attacker.AcceptAction(1, CombatAction.Strike, Vector2.UnitX);
            attacker.AdvanceAction(1, target.Position);
            Expect(Vector2.Dot(attacker.AttackAim, Vector2.Normalize(target.Position)) > 0.999f, "Strike aim assist failed.");
            int contact = attacker.AttackTick;
            var hit = Combat.Resolve(attacker, target, contact);
            Expect(hit.Damage == DuelRules.StrikeDamage, "Assisted jab missed.");
            Expect(target.StunUntil == contact + StrikeBook.Reaction(StrikeStyle.Jab).Stun, "Hitstun missing.");
            Expect(target.PendingAttack == AttackCue.None, "A slower strike must be interrupted by the hit.");

            var before = target.Position;
            for (int tick = contact + 1; tick <= contact + 6; tick++)
            {
                target.AcceptMovement((uint)tick, (-Vector2.UnitX, -Vector2.UnitX, true), tick);
                target.AdvanceAction(tick, attacker.Position);
                target.Move(tick, attacker.Position);
            }
            Expect(Vector2.Dot(target.Position - before, Vector2.Normalize(target.Position)) > 0,
                "Stick input must not cancel knockback during hitstun.");

            var lunger = new Fighter(Hero.Noura, 0) { Position = Vector2.Zero };
            lunger.AcceptAction(1, CombatAction.Heavy, Vector2.UnitX);
            lunger.AdvanceAction(1, new Vector2(6, 0));
            for (int tick = 1; tick < lunger.AttackTick; tick++) lunger.Move(tick, new Vector2(6, 0));
            Expect(MathF.Abs(lunger.Position.X - StrikeBook.Reaction(StrikeStyle.Hammer).Lunge) < 0.05f, "Shared heavy lunge distance changed.");
            var close = new Fighter(Hero.Noura, 0) { Position = Vector2.Zero };
            close.AcceptAction(1, CombatAction.Heavy, Vector2.UnitX);
            close.AdvanceAction(1, new Vector2(1.1f, 0));
            for (int tick = 1; tick < close.AttackTick; tick++) close.Move(tick, new Vector2(1.1f, 0));
            Expect(close.Position.X < 0.01f, "Lunge must stop at close range.");
        }

        private static void Responsiveness()
        {
            var runner = new Fighter(Hero.Layla, 0) { Position = Vector2.Zero };
            for (int tick = 1; tick <= 60; tick++) Drive(runner, tick, Vector2.UnitX, true);
            int reversed = 0;
            for (int tick = 61; tick <= 140 && reversed == 0; tick++)
            {
                Drive(runner, tick, -Vector2.UnitX, true);
                if (runner.Motion.Velocity.X <= -DuelRules.SprintSpeed + 0.01f) reversed = tick - 60;
            }
            // A full sprint has real momentum: plant, stop and wind back up to a sprint the other way in about a second.
            Expect(reversed > 0 && reversed <= 60, $"Sprint reversal took {reversed} ticks.");

            var duelist = new Fighter(Hero.Layla, 0) { Position = Vector2.Zero };
            var rival = new Vector2(0, 4);
            for (int tick = 1; tick <= 20; tick++)
            {
                duelist.AcceptMovement((uint)tick, (Vector2.Zero, Vector2.UnitX, false), tick);
                duelist.Move(tick, rival);
            }
            Expect(Vector2.Dot(duelist.Facing, Vector2.Normalize(rival - duelist.Position)) > 0.99f, "Must square up to a nearby rival.");
            duelist.Stagger(21, 12);
            duelist.AcceptAction(1, CombatAction.Jump, Vector2.UnitX);
            for (int tick = 21; tick <= 33; tick++) duelist.AdvanceAction(tick);
            Expect(duelist.Motion.Jumps == 1, "Jump during hitstun was lost.");
            var escape = new Fighter(Hero.Layla, 0) { Position = Vector2.Zero };
            for (int tick = 1; tick <= 31; tick++)
            {
                escape.AcceptMovement((uint)tick, (-Vector2.UnitX, Vector2.UnitX, true), tick);
                escape.Move(tick, Vector2.UnitX * 2);
            }
            Expect(escape.Facing.X < -0.98f && escape.Motion.Sprinting && escape.Position.X < -1.5f, "Could not run away at melee range.");
            var traveller = new Fighter(Hero.Layla, 0);
            for (int tick = 1; tick <= 20; tick++)
            {
                traveller.AcceptMovement((uint)tick, (Vector2.UnitY, Vector2.UnitX, false), tick);
                traveller.Move(tick, ArenaLayout.Spawn(1));
            }
            Expect(Vector2.Dot(traveller.Facing, Vector2.UnitY) > 0.99f, "Must face the direction of travel when far away.");

            // Standing on cover (placed there directly), then walking off its north edge.
            var ledge = new Fighter(Hero.Gravity, 0) { Position = ArenaLayout.NorthCover };
            int tickNow = 1;
            for (; tickNow <= 4; tickNow++) Drive(ledge, tickNow, Vector2.Zero, false);
            Expect(ledge.Motion.Height == ArenaLayout.CoverHeight, "Fighter must stand on cover.");
            int left = 0;
            for (; tickNow <= 200; tickNow++)
            {
                Drive(ledge, tickNow, Vector2.UnitY, false);
                if (ledge.Motion.Height < ArenaLayout.CoverHeight) { left = tickNow; break; }
            }
            ledge.AcceptAction(2, CombatAction.Jump, Vector2.UnitY);
            Drive(ledge, left + 3, Vector2.UnitY, false);
            Expect(ledge.Motion.VerticalSpeed > 0 && ledge.Motion.Jumps == 1, "Coyote jump after walking off a ledge failed.");

            var buffered = new Fighter(Hero.Gravity, 0);
            buffered.AcceptAction(1, CombatAction.Jump, Vector2.UnitX);
            int t = 1;
            for (; t <= 26; t++) Drive(buffered, t, Vector2.Zero, false);
            buffered.AcceptAction(2, CombatAction.Jump, Vector2.UnitX);
            Drive(buffered, t++, Vector2.Zero, false);
            while (buffered.Motion.Height > 0.3f || buffered.Motion.VerticalSpeed > 0) Drive(buffered, t++, Vector2.Zero, false);
            buffered.AcceptAction(3, CombatAction.Jump, Vector2.UnitX);
            for (int end = t + 12; t <= end && buffered.Motion.VerticalSpeed <= 0; t++) Drive(buffered, t, Vector2.Zero, false);
            Expect(buffered.Motion.Jumps == 1 && buffered.Motion.VerticalSpeed > 0, "Jump pressed just before landing was dropped.");
        }

        private static void Combos()
        {
            CheckFollowUps();
            var fighter = new Fighter(Hero.Malik, 0) { Position = Vector2.Zero };
            var target = new Fighter(Hero.Noura, 1) { Position = Vector2.UnitX * 1.65f };
            int damage = 0;
            for (int tick = 1; tick <= 80; tick++)
            {
                if (tick == 1 || tick == 9 || tick == 31)
                    fighter.AcceptAction((uint)tick, tick == 31 ? CombatAction.Heavy : CombatAction.Strike, Vector2.UnitX);
                fighter.AdvanceAction(tick);
                damage += Combat.Resolve(fighter, target, tick).Damage;
            }
            int expected = DuelRules.StrikeDamage + Scaled(StrikeBook.Profile(StrikeStyle.Cross).Damage, 1) +
                           Scaled(StrikeBook.Profile(StrikeStyle.Sweep).Damage, 2);
            Expect(damage == expected && fighter.Style == StrikeStyle.Sweep, $"Buffered three-step damage failed ({damage} vs {expected}).");
            Expect(fighter.ChainAt(90) == 0, "Combo never expired.");
            fighter.AcceptAction(91, CombatAction.Jump, Vector2.UnitX);
            fighter.AcceptAction(92, CombatAction.Strike, Vector2.UnitX);
            fighter.AdvanceAction(92);
            Expect(fighter.Style == StrikeStyle.Dive, "Air attack not selected.");
            Expect(StrikeBook.Select(CombatAction.Strike, 3, false) == StrikeStyle.Roundhouse &&
                StrikeBook.Select(CombatAction.Heavy, 2, false) == StrikeStyle.Uppercut, "Branching finishers missing.");
        }

        private static void CheckFollowUps()
        {
            int connected = 0;
            for (Hero hero=0; (int)hero<DuelRules.HeroCount; hero++)
            foreach (var button in new[] { CombatAction.Jump, CombatAction.Heavy, CombatAction.Dodge })
            {
                var a = new Fighter(hero, 0) { Position = Vector2.Zero };
                var b = new Fighter(Hero.Malik, 1) { Position = Vector2.UnitX * 1.65f };
                for (int t = 1; t <= 85; t++)
                {
                    if (t == 1) a.AcceptAction(1, CombatAction.Strike, Vector2.UnitX);
                    if (t == 8) a.AcceptAction(2, FightingStyles.Follow(button), Vector2.UnitX);
                    a.AdvanceAction(t, b.Position);
                    a.Move(t, b.Position);
                    b.Move(t, a.Position);
                    var hit = Combat.Resolve(a, b, t);
                    b.TakeDamage(hit.Damage);
                    if (hit.PullCenter.HasValue) b.PullToward(hit.PullCenter.Value, a.Position);
                    if (b.HitsTaken == 2 && hit.Damage > 0)
                    {
                        Expect(a.FollowUp != Link.None, "Missing follow-up");
                        if (a.FollowUp == Link.Rise) Expect(b.Motion.VerticalSpeed > 0, "Launcher missed");
                        Expect(!hit.PullCenter.HasValue, "Unfair extra pull");
                        if (b.LastHitCombo == 2) connected++;
                    }
                }
                Expect(b.HitsTaken==2,"Expected one opener and one follow-up");
                if (b.HitsTaken < 2 || b.LastHitCombo < 2)
                    Console.WriteLine($"      MISSED {hero} {button} hits {b.HitsTaken} combo {b.LastHitCombo} gap {b.Position.X - a.Position.X}");
            }
            Console.WriteLine($"      {connected}/15 signature follow-ups connected");
            Expect(connected == 15, $"Only {connected}/15 follow-ups connected.");
        }

        private static void DodgeRoll()
        {
            var roller = new Fighter(Hero.Layla, 0) { Position = Vector2.Zero };
            roller.AcceptAction(1, CombatAction.Dodge, Vector2.UnitX);
            float first = 0, last = 0;
            for (int tick = 1; tick <= DuelRules.DodgeTicks + 1; tick++)
            {
                float before = roller.Position.X;
                Drive(roller, tick, Vector2.UnitX, false);
                float step = roller.Position.X - before;
                if (tick == 2) first = step;
                if (tick == DuelRules.DodgeTicks) last = step;
            }
            Expect(first > last * 1.5f, "Dodge must burst out and decay.");
            float travelled = roller.Position.X;
            Expect(travelled > 2.0f && travelled < 2.7f, $"Dodge distance changed: {travelled}");
            Expect(roller.Motion.Velocity.X > DuelRules.MoveSpeed * 0.9f, "Dodge must exit at run speed when the stick holds.");
            var idle = new Fighter(Hero.Layla, 0) { Position = Vector2.Zero };
            idle.AcceptAction(1, CombatAction.Dodge, Vector2.UnitX);
            for (int tick = 1; tick <= 40; tick++) Drive(idle, tick, tick == 1 ? Vector2.UnitX : Vector2.Zero, false);
            Expect(idle.Motion.Velocity == Vector2.Zero && idle.Position.X < 3.0f, "Dodge exit momentum must brake out.");
        }

        private static void ReactionSnapshot()
        {
            var match = StartMatch();
            Approach(match);
            var before = match.Snapshot();
            Expect(before.PlayerTwo.HitStyle == DuelRules.NoHit && before.PlayerTwo.StunTicks == 0, "Fresh fighter has no hit.");
            match.Action(0, match.Round, 200, (CombatAction.Heavy, Vector2.UnitX));
            bool seen = false;
            for (int i = 0; i < 40 && !seen; i++)
            {
                match.Step();
                var s = match.Snapshot().PlayerTwo;
                if (s.HitsTaken > 0)
                {
                    seen = true;
                    Expect(s.LastHitCombo == 1, "First impact must start a new combo.");
                    Expect(s.HitStyle == (byte)StrikeStyle.Hammer, "Hit style not reported.");
                    Expect(s.StunTicks > 0 && s.StunTicks <= StrikeBook.Reaction(StrikeStyle.Hammer).Stun, "Hitstun not reported.");
                }
            }
            Expect(seen, "Hammer never landed in the snapshot check.");
            Step(match, match.Snapshot().PlayerTwo.StunTicks + 1);
            match.Action(1, match.Round, 300, (CombatAction.Dodge, -Vector2.UnitX));
            Step(match, 3);
            var rolling = match.Snapshot().PlayerTwo;
            Expect(rolling.Dodging && rolling.DodgeTicks > 0 && rolling.DodgeTicks < DuelRules.DodgeTicks, "Dodge progress not reported.");
        }

        private static void ComputerRespect()
        {
            var duel = new ComputerDuel(new Random(37));
            duel.Select(Hero.Malik);
            duel.Begin();
            int freeRun = 0, longestFree = 0, stunTicks = 0;
            uint sequence = 1;
            for (int i = 0; i < 25 * DuelRules.TicksPerSecond && duel.Match.Phase != DuelPhase.Results; i++)
            {
                var snap = duel.Match.Snapshot();
                if (snap.Phase == DuelPhase.Fighting)
                {
                    // An idle player standing still near the middle of the court.
                    duel.Match.Movement(0, snap.Round, sequence++, (Vector2.Zero, Vector2.UnitX));
                    if (snap.PlayerOne.StunTicks > 0) { stunTicks++; freeRun = 0; }
                    else longestFree = Math.Max(longestFree, ++freeRun);
                }
                duel.Step();
            }
            Expect(stunTicks > 0, "Bot never hit the idle player.");
            Expect(longestFree >= 12, "Bot stun-locked the idle player.");

            var chase = new ComputerDuel(new Random(12));
            chase.Begin();
            for (int t = 0; t < 600 && chase.Match.Snapshot().PlayerOne.HitsTaken == 0; t++) chase.Step();
            var start = chase.Match.Snapshot();
            Expect(start.PlayerOne.HitsTaken > 0, "Chase must start after a hit.");
            float gap = 0;
            bool pursued = false;
            for (int t = 0; t < 110; t++)
            {
                chase.Match.Movement(0, start.Round, sequence++, (Vector2.UnitY, Vector2.UnitX, true));
                chase.Step();
                var state = chase.Match.Snapshot();
                gap = MathF.Max(gap, Vector2.Distance(state.PlayerOne.Position, state.PlayerTwo.Position));
                pursued |= state.PlayerTwo.Sprinting && state.PlayerTwo.Position.Y > 1;
            }
            Console.WriteLine($"      sprint escape gap {gap:F2} m, pursuit {pursued}");
            Expect(gap > DuelRules.StrikeRange && pursued, "Sprint escape or pursuit failed.");
            for (int t = 0; t < 150; t++)
            {
                chase.Match.Movement(0, start.Round, sequence++, (Vector2.Zero, Vector2.UnitX, false));
                chase.Step();
            }
            var end = chase.Match.Snapshot();
            Expect(Vector2.Distance(end.PlayerOne.Position, end.PlayerTwo.Position) < DuelRules.StrikeRange,
                "The bot could not catch a player who stopped running.");
        }

        private static void Endpoints()
        {
            Expect(LanAddress.NormalizeIPv4(" 192.168.0.12 ") == "192.168.0.12", "Valid IPv4 was rejected.");
            Expect(LanAddress.NormalizeIPv4("127.0.0.1") == "127.0.0.1", "Loopback smoke tests must work.");
            foreach (string invalid in new[] { "", "1.2.3", "1.2.3.256", "1.2.3.-1", "::1", "0.0.0.0", "224.1.1.1" })
                Expect(LanAddress.NormalizeIPv4(invalid) == null, $"Invalid join address accepted: {invalid}");
        }

        private static DuelMatch StartMatch()
        {
            var match = new DuelMatch();
            match.ToggleReady(0);
            match.ToggleReady(1);
            match.Start();
            Step(match, DuelRules.CountdownTicks);
            return match;
        }

        private static void BodyMechanics()
        {
            float Speed(Vector2 stick)
            {
                var f = new Fighter(Hero.Malik, 0) { Position = Vector2.Zero };
                for (int t = 1; t <= 40; t++)
                {
                    // A nearby rival must not slow down sustained travel in any direction.
                    f.AcceptMovement((uint)t, (stick, Vector2.UnitX, false), t);
                    f.AdvanceAction(t);
                    f.Move(t, f.Position + Vector2.UnitX * 3f);
                }
                return f.Motion.Velocity.Length();
            }
            float forward = Speed(Vector2.UnitX), side = Speed(Vector2.UnitY), back = Speed(-Vector2.UnitX);
            Console.WriteLine($"      walk forward {forward:F2} m/s, strafe {side:F2}, backpedal {back:F2}");
            Expect(MathF.Abs(forward - DuelRules.MoveSpeed) < 0.01f, "Forward walking must reach full speed.");
            Expect(MathF.Abs(side - forward) < 0.01f && MathF.Abs(back - forward) < 0.01f, "Full speed must be available in every direction.");

            var runner = new Fighter(Hero.Malik, 0) { Position = new Vector2(-6f, 0f) };
            int tick = 1;
            for (; tick <= 70; tick++) Drive(runner, tick, Vector2.UnitX, true);
            Expect(runner.Motion.Velocity.X > DuelRules.SprintSpeed - 0.05f, "Sprint must reach top speed.");
            int start = tick;
            while (runner.Motion.Velocity.X > 0f && tick < start + 60) Drive(runner, tick++, -Vector2.UnitX, true);
            int skid = tick - start;
            Console.WriteLine($"      sprint reversal skid {skid} ticks ({skid * 1000 / DuelRules.TicksPerSecond} ms)");
            Expect(skid >= 11 && skid <= 24, "A full sprint must skid briefly before reversing, but not slide for long.");

            float Slide(Hero hero, float closing)
            {
                var f = new Fighter(hero, 1) { Position = Vector2.Zero };
                f.Motion.Impact(Vector2.UnitX, StrikeStyle.Roundhouse, DuelRules.Weight(hero), closing);
                for (int t = 1; t <= 40; t++) Drive(f, t, Vector2.Zero, false);
                return f.Position.X;
            }
            float heavy = Slide(Hero.Gravity, 0f), light = Slide(Hero.Layla, 0f), charged = Slide(Hero.Malik, DuelRules.SprintSpeed);
            float standing = Slide(Hero.Malik, 0f);
            Console.WriteLine($"      roundhouse slide: heavy {heavy:F2} m, average {standing:F2} m, light {light:F2} m, from a sprint {charged:F2} m");
            Expect(heavy == standing && standing == light, "Equal weight for every fighter.");
            Expect(charged > standing * 1.2f && charged < standing * 2f, "A running hit must carry momentum, within limits.");
        }

        private static void FightLength()
        {
            var dummy = new System.Collections.Generic.List<float>();
            var versus = new System.Collections.Generic.List<float>();
            for (int h = 0; h < DuelRules.HeroCount; h++)
            {
                dummy.Add(TimeToKill((Hero)h, defend: false));
                versus.Add(TimeToKill((Hero)h, defend: true));
            }
            dummy.Sort();
            versus.Sort();
            Console.WriteLine($"      vs idle dummy: fastest {dummy[0]:F1} s, median {dummy[dummy.Count / 2]:F1} s;  " +
                              $"aggressor vs computer: fastest {versus[0]:F1} s, median {versus[versus.Count / 2]:F1} s");
            LastFight = (dummy[0], dummy[dummy.Count / 2], versus[0], versus[versus.Count / 2]);
            Expect(dummy[0] >= 18f, "A defenceless fighter must survive at least ~18 s of perfect offence.");
            Expect(versus[dummy.Count / 2] < 60f, "Rounds must still end well inside the time limit.");
        }

        internal static (float DummyFastest, float DummyMedian, float VersusFastest, float VersusMedian) LastFight;

        /// <summary>
        /// Seat 0 plays like an aggressive expert: closes in, throws full light and heavy chains as fast as the
        /// rules allow, alternates them, and fires its skill on cooldown. Seat 1 either stands still or is the
        /// shipped computer opponent. Measure round duration including either side winning (cap 180 s).
        /// </summary>
        private static float TimeToKill(Hero hero, bool defend)
        {
            var bot = new ComputerDuel(new Random(70+(int)hero));
            bot.Select(hero);
            var match = bot.Match;
            bot.Begin();
            for (int i = 0; i < DuelRules.CountdownTicks; i++) bot.Step();
            uint sequence = 1000;
            int start = match.Tick, step = 0;
            while (match.Phase == DuelPhase.Fighting && match.Tick - start < DuelRules.RoundTicks)
            {
                var state = match.Snapshot();
                var me = state.PlayerOne;
                var rival = state.PlayerTwo;
                Vector2 offset = rival.Position - me.Position;
                Vector2 aim = offset.LengthSquared() > 0.0001f ? Vector2.Normalize(offset) : Vector2.UnitX;
                float distance = offset.Length();
                match.Movement(0, match.Round, ++sequence, (distance > 1.4f ? aim : Vector2.Zero, aim, distance > 5f));
                if (match.Tick % 4 == 0 && distance < 2.3f)
                    match.Action(0, match.Round, ++sequence, (step++ % 6 < 3 ? CombatAction.Strike : CombatAction.Heavy, aim));
                if (me.SkillTicks == 0 && distance < 5f && match.Tick % 30 == 0)
                    match.Action(0, match.Round, ++sequence, (CombatAction.Skill, aim));
                if (defend)
                    bot.Step();
                else
                {
                    match.Movement(1, match.Round, ++sequence, (Vector2.Zero, -aim));
                    match.Step();
                }
            }
            var end = match.Snapshot();
            return end.PlayerTwo.Health > 0 && end.PlayerOne.Health > 0 ? 180f : (match.Tick - start) / (float)DuelRules.TicksPerSecond;
        }

        private static void GuestPrediction()
        {
            // (one-way delay ticks, jitter ticks, loss): LAN, ~130 ms, ~230 ms and ~400 ms round trips.
            foreach (var (delay, jitter, loss) in new[] { (0, 0, 0.0), (4, 1, 0.03), (7, 2, 0.05), (12, 3, 0.05) })
            {
                var stats = SimulateOnline(delay, jitter, loss);
                Console.WriteLine($"      rtt ~{(2 * delay + 1) * 1000 / 60} ms loss {loss:P0}: correction median {stats.Median * 100:F1} cm, " +
                                  $"p95 {stats.P95 * 100:F1} cm, snaps {stats.Snaps}, response {stats.Response} tick, settle {stats.Settle * 100:F1} cm");
                Expect(stats.Response <= 1, "Predicted movement must respond on the first tick.");
                Expect(stats.Snaps == 0, "Plain movement and jumps must never need a snap.");
                // Realistic landings slow the body briefly, so a jump the host applies a tick apart from the guest now costs a
                // few centimetres (smoothed over 0.1 s), where the old floaty landings cost almost nothing.
                Expect(stats.P95 < (delay <= 4 ? 0.035f : delay <= 7 ? 0.1f : 0.2f), "Prediction corrections must stay small.");
                
                Expect(stats.Settle < 0.03f, "Prediction must agree with the host once input stops.");
            }
        }

        private static (float Median, float P95, int Snaps, int Response, float Settle) SimulateOnline(int delay, int jitter, double loss)
        {
            var match = StartMatch();
            var random = new Random(17 + delay);
            var predictor = new GuestPredictor();
            var buffer = new GuestInputBuffer();
            var toHost = new System.Collections.Generic.List<(int Due, DuelIntent Intent)>();
            var toGuest = new System.Collections.Generic.List<(int Due, DuelSnapshot Snapshot)>();
            var corrections = new System.Collections.Generic.List<float>();
            int round = match.Round, newest = -1, response = -1;
            uint sequence = 100;
            var previous = default(DuelIntent);
            var view = match.Snapshot();
            predictor.Reset(view.PlayerTwo, 1);
            Vector2 startPredicted = predictor.Position;
            Action<DuelIntent> apply = intent =>
            {
                if (intent.Kind == IntentKind.Move)
                    match.Movement(1, intent.Round, intent.Sequence, (intent.Move, intent.Aim, intent.Choice == 1));
                else
                    match.Action(1, intent.Round, intent.Sequence, ((CombatAction)intent.Choice, intent.Aim));
            };
            const int Ticks = 1400, Quiet = 1250;
            for (int t = 0; t < Ticks; t++)
            {
                // Guest: scripted walk / strafe / sprint / stop / back-off with jumps, then silence to settle.
                int c = t % 360;
                Vector2 aim = -Vector2.UnitX;
                Vector2 move = t >= Quiet ? Vector2.Zero : c < 90 ? aim : c < 170 ? Vector2.UnitY : c < 240 ? Vector2.Normalize(-Vector2.UnitY + aim) : c < 280 ? Vector2.Zero : -aim * 0.6f;
                bool sprint = c >= 170 && c < 240;
                int Due() => t + Math.Max(0, delay + random.Next(-jitter, jitter + 1));
                if (t < Quiet && (c == 40 || c == 200 || c == 214))
                {
                    var jump = new DuelIntent { Kind = IntentKind.Action, Choice = (byte)CombatAction.Jump, Round = round, Sequence = ++sequence, Aim = aim };
                    toHost.Add((Due(), jump));                                       // reliable: never lost
                    predictor.Action(CombatAction.Jump, aim);
                }
                var step = new DuelIntent
                {
                    Kind = IntentKind.Move, Choice = (byte)(sprint ? 1 : 0), Round = round, Sequence = ++sequence, Move = move, Aim = aim,
                    PreviousSequence = previous.Sequence, PreviousChoice = previous.Choice, PreviousMove = previous.Move, PreviousAim = previous.Aim
                };
                previous = step;
                if (random.NextDouble() >= loss) toHost.Add((Due(), step));
                predictor.Step(step.Sequence, (move, aim, sprint), view.PlayerOne.Position);
                if (response < 0 && t == 0 && Vector2.Distance(predictor.Position, startPredicted) > 0.001f) response = 1;

                // Host: receive, consume one movement, simulate, send a snapshot every other tick.
                for (int i = toHost.Count - 1; i >= 0; i--)
                    if (toHost[i].Due <= t) { buffer.Add(toHost[i].Intent, apply); toHost.RemoveAt(i); }
                buffer.Drain(apply);
                match.Step();
                if (t % 2 == 0 && random.NextDouble() >= loss)
                    toGuest.Add((Due(), match.Snapshot()));

                // Guest: newest snapshot wins (unreliable sequenced).
                for (int i = 0; i < toGuest.Count; i++)
                {
                    if (toGuest[i].Due > t) continue;
                    var snapshot = toGuest[i].Snapshot;
                    toGuest.RemoveAt(i--);
                    if (snapshot.Tick <= newest) continue;
                    newest = snapshot.Tick;
                    view = snapshot;
                    predictor.Reconcile(snapshot.PlayerTwo);
                    if (t < Quiet) corrections.Add(predictor.LastCorrection);
                }
            }
            corrections.Sort();
            float settle = Vector2.Distance(predictor.Position, match.Snapshot().PlayerTwo.Position);
            return (corrections[corrections.Count / 2], corrections[(int)(corrections.Count * 0.95f)], predictor.Snaps,
                response < 0 ? 99 : response, settle);
        }

        private static void Approach(DuelMatch match)
        {
            for (uint step = 1; step <= 175; step++)
            {
                match.Movement(0, match.Round, step, (Vector2.UnitX, Vector2.UnitX));
                match.Movement(1, match.Round, step, (-Vector2.UnitX, -Vector2.UnitX));
                match.Step();
            }

            match.Movement(0, match.Round, 176, (Vector2.Zero, Vector2.UnitX));
            match.Movement(1, match.Round, 176, (Vector2.Zero, -Vector2.UnitX));
        }

        private static void Step(DuelMatch match, int ticks)
        {
            for (int i = 0; i < ticks; i++)
                match.Step();
        }

        private static void Expect(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException(description);
        }
    }
}
