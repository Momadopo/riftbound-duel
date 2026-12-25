using System;
using System.Numerics;

namespace Riftbound
{
    public enum Element : byte { Water, Fire, Earth, Air, Electricity }
    public enum Zone : byte { None, Rock, Flame, Trap, Storm, Mud, Pillar }
    [Flags] public enum Effect : ushort
    {
        Wet=1, Burn=2, Frozen=4, Slow=8, Shock=16, Blind=32, Guard=64, Overcharge=128,
        Avatar=256, Flight=512, Shot=1024, Locked=2048, Beam=4096, Smash=8192, Down=16384, Chain=32768
    }

    public struct ElementView
    {
        public Element Type;
        public Zone Zone;
        public Effect Effects;
        public Vector2 Orb, Center, End, Via;
        public byte Energy, Charge, Shield, Skin, Stamina, Target;
        public ulong Cooldowns;
        public bool Has(Effect bit) => (Effects & bit) != 0;
        public int Seconds(int slot) => (int)((Cooldowns >> (8 * slot)) & 255);
    }

    internal sealed class ElementKit
    {
        public Element Type;
        public byte Skin, Assist = 1;
        public int Energy = 100, Charge, Shield, Stamina = 100;
        public int Wet, Burn, Frozen, Slow, Shock, Blind, Guard, Over, Avatar, Flight, Down;
        public int ZoneEnd, Beam, ShockUsed, ShockReady, NextContact, NextCast, Rewind;
        public Zone Zone;
        public Vector2 Center, Orb, End, Velocity, Via;
        public int Chain;
        public int Expires;
        public bool Smash;
        public readonly int[] Ready = new int[7];
        
        public int Request = -1;
        public Vector2 Aim;
        public float Speed(int tick) => Slow > tick ? 0.56f : 1f;

        public ElementView View(int t)
        {
            Effect bits = 0;
            if (Wet > t) bits |= Effect.Wet;
            if (Burn > t) bits |= Effect.Burn;
            if (Frozen > t) bits |= Effect.Frozen;
            if (Slow > t) bits |= Effect.Slow;
            if (Shock > t) bits |= Effect.Shock;
            if (Blind > t) bits |= Effect.Blind;
            if (Guard > t) bits |= Effect.Guard;
            if (Over > t) bits |= Effect.Overcharge;
            if (Avatar > t) bits |= Effect.Avatar;
            if (Flight > t) bits |= Effect.Flight;
            if (Beam > t) bits |= Effect.Beam;
            if (Chain > t && Beam > t) bits |= Effect.Chain;
            if (Down > t) bits |= Effect.Down;
            if (Expires > t) bits |= Effect.Shot;
            if (Smash && Expires > t) bits |= Effect.Smash;
            ulong timers = 0;
            for (int i=0; i<7; i++) timers |= (ulong)((Math.Max(0, Ready[i]-t)+59)/60) << (i*8);
            return new ElementView { Type=Type, Skin=Skin, Energy=(byte)Energy, Charge=(byte)Charge,
                Stamina=(byte)Stamina, Shield=(byte)Shield, Effects=bits, Cooldowns=timers,
                Zone=ZoneEnd>t ? Zone : Zone.None, Orb=Orb, Center=Center, End=End, Via=Via };
        }
    }

    internal sealed class Elements
    {
        private readonly Fighter[] roster;
        private readonly Random rng = new Random();
        private int now;
        private static readonly int[] cost = { 9, 22, 24, 16, 28, 20, 0 };
        private static readonly int[] cooldown = { 32, 360, 270, 180, 540, 320, 720 };
        public Elements(Fighter[] fighters) => roster = fighters;

        private static bool In(Vector2 a, Vector2 b, float radius) => Vector2.DistanceSquared(a,b) <= radius*radius;
        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab=b-a;
            float u=Math.Clamp(Vector2.Dot(p-a,ab)/Math.Max(0.0001f,ab.LengthSquared()),0,1);
            return Vector2.Distance(p,a+ab*u);
        }

        public bool Clear(Vector2 a, Vector2 b)
        {
            if (!float.IsPositiveInfinity(ArenaLayout.CoverContact(a,b,0.08f))) return false;
            foreach (var f in roster)
                if (f.Kit.Zone == Zone.Rock && f.Kit.ZoneEnd > now && Segment(f.Kit.Center,a,b)<1.35f) return false;
            return true;
        }

        public bool CanTrack(Fighter a,Fighter b)
        {
            if(a.Kit.Assist==0 || b.Health<=0 || now<b.DodgeUntil || now<b.ProtectedUntil ||
                now<b.Kit.Guard || now<a.Kit.Blind || !Clear(a.Position,b.Position)) return false;
            foreach(var other in roster)
                if(other!=a && other!=b && other.Health>0 && other.Kit.Guard>now &&
                    Segment(other.Position,a.Position,b.Position)<1.1f) return false;
            return true;
        }

        public Vector2 Aim(Fighter a,Fighter b,Vector2 input) => Aim(a,b,input,out _);
        public Vector2 Aim(Fighter a,Fighter b,Vector2 input,out bool locked)
        {
            var delta=b.Position-a.Position;
            locked=delta.LengthSquared()>0.0001f && In(a.Position,b.Position,DuelRules.PulseRange) && CanTrack(a,b);
            return locked ? Vector2.Normalize(delta) : input;
        }

        private const float ShotSpeed=0.55f;
        private Vector2 Launch(Fighter a,Fighter b,Vector2 input)
        {
            var aim=Aim(a,b,input,out bool locked);
            if(!locked) return aim;
            // Estimate the intercept once. The projectile stays dodgeable after launch.
            var delta=b.Position-a.Position;
            var velocity=b.Motion.Velocity/DuelRules.TicksPerSecond;
            float speed2=ShotSpeed*ShotSpeed-velocity.LengthSquared();
            if(speed2<=0) return aim;
            float along=Vector2.Dot(delta,velocity);
            float ticks=(along+MathF.Sqrt(along*along+speed2*delta.LengthSquared()))/speed2;
            var projected=b.Position+velocity*ticks;
            if(!Clear(a.Position,projected) || !In(a.Position,projected,DuelRules.PulseRange)) return aim;
            return DuelRules.Facing(projected-a.Position,aim);
        }

        public void StartTick(int tick)
        {
            now=tick;

        }

        public void Advance(Fighter a, Fighter b)
        {
            var k=a.Kit;
            if (a.Health<=0) return;
            if (now%6==0) k.Energy=Math.Min(100,k.Energy+1);
            if (now>=k.Guard) k.Shield=0;
            if (now<k.Flight && k.Stamina>0)
            {
                k.Stamina--;
                a.Motion.Correct(Math.Min(2.6f,a.Motion.Height+0.13f),0,1,now);
            }
            else if (now%3==0) k.Stamina=Math.Min(100,k.Stamina+1);
            if (k.Burn>now && now%30==0) { a.TakeDamage(6); if(a.Health<=0) return; }
            int slot=k.Request;
            k.Request=-1;
            if (slot>=0 && slot<7 && now>=a.StunUntil && now>=a.DodgeUntil && now>=k.NextCast &&
                now>=k.Ready[slot] && k.Energy>=cost[slot] && a.PendingAttack==AttackCue.None)
                Cast(a,b,slot);
            if (k.Expires>now) Travel(a);
            foreach(var target in roster)
            {
                if (target.Team==a.Team || target.Health==0) continue;
                if (now<k.Guard && now>=k.NextContact && Clear(a.Position,target.Position) && In(a.Position,target.Position,2.1f) &&
                    (k.Type==Element.Electricity || k.Type==Element.Fire))
                {
                    Hit(a,target,14);
                    k.NextContact=now+48;
                }
                if (k.ZoneEnd>now && In(target.Position,k.Center,k.Zone==Zone.Storm?4:1.65f))
                {
                    if (k.Zone==Zone.Trap) { Hit(a,target,19); k.ZoneEnd=now; }
                    if (k.Zone==Zone.Flame && now%24==0) Hit(a,target,10);
                    if (k.Zone==Zone.Mud) target.Kit.Slow=now+36;
                    if (k.Zone==Zone.Storm && now%36==0 && rng.Next(4)!=0) Hit(a,target,12);
                }
                if (k.Type==Element.Electricity && now<k.Avatar && now%27==0 &&
                    In(a.Position,target.Position,11) && Clear(a.Position,target.Position))
                {
                    var last=k.End;
                    bool chained=k.Beam==now+10;
                    if(Hit(a,target,13) && chained && Clear(last,target.Position))
                    { k.Via=last; k.Chain=k.Beam; }
                }
            }
        }

        private void Cast(Fighter a,Fighter b,int slot)
        {
            var k=a.Kit;
            var kind=k.Type;
            var aim=slot==0 || slot==2 || slot==4 && kind==Element.Water || slot==5 && (kind==Element.Water || kind==Element.Earth)
                ? Aim(a,b,k.Aim) : k.Aim;
            var at=a.Position;
            float distance=Vector2.Distance(at,b.Position);
            bool clear=Clear(at,b.Position);
            bool aimed=Vector2.Dot(aim,DuelRules.Facing(b.Position-at,aim))>0.88f;
            bool smash=kind==Element.Water && slot==2;
            if (smash && k.Shield<=0 || slot==6 && k.Charge<100 || (slot==0 || smash) && now<k.Expires) return;
            if(kind==Element.Electricity && slot==2 && (distance>18 || !clear)) return;
            if (kind==Element.Air && slot==3 && k.Stamina<30) return;
            k.Energy-=cost[slot];
            k.Ready[slot]=now+(int)(cooldown[slot]*(now<k.Over?0.6f:1f));
            k.NextCast=now+8;
            if (slot==6) { k.Charge=0; k.Avatar=now+420; return; }
            if (slot==0 || smash)
            {

                if(smash) { k.Shield=0; k.Guard=0; }
                k.Smash=smash; k.Orb=at;
                k.Velocity=Launch(a,b,aim)*ShotSpeed;
                a.Facing=DuelRules.Facing(k.Velocity,a.Facing);
                a.ShotFacingUntil=now+9;
                int advance=Math.Clamp(k.Rewind,0,4);
                k.Expires=now+(int)MathF.Ceiling(DuelRules.PulseRange/ShotSpeed)-advance;
                for(int i=0;i<advance && k.Expires>now;i++) Travel(a);
                return;
            }
            if(slot==1)
            {
                k.Guard=now+180;
                k.Shield=120;
                return;
            }
            if(slot==2)
            {
                if(kind==Element.Electricity)
                {
                    if (distance>18 || !clear) return;
                    if(!Hit(a,b,27)) return;
                    k.Via=b.Position;
                    foreach(var other in roster)
                    {
                        if(other!=b && other.Team!=a.Team && In(other.Position,b.Position,7) &&
                           Clear(b.Position,other.Position) && Hit(a,other,18)) k.Chain=k.Beam;
                        if(other.Team!=a.Team && other.Kit.ZoneEnd>now && In(b.Position,other.Kit.Center,6))
                        { k.End=other.Kit.Center; k.Chain=k.Beam; other.Kit.ZoneEnd=now; }
                    }
                    return;
                }
                foreach(var f in roster)
                {
                    if(a.Team==f.Team || !Clear(at,f.Position)) continue;
                    if(kind==Element.Fire && In(at,f.Position,5)) Hit(a,f,64);
                    if(kind==Element.Earth && f.Motion.Grounded && In(at,f.Position,7) && Hit(a,f,49))
                    { f.Kit.Down=now+26; f.Stagger(now,26); f.Motion.Shove(DuelRules.Facing(f.Position-at,aim)*7); }
                    if(kind==Element.Air && In(at,f.Position,10) && Hit(a,f,30))
                        f.Motion.Shove(DuelRules.Facing(f.Position-at,aim)*14);
                }
                return;
            }
            if(slot==3)
            {
                if(kind==Element.Air) { k.Flight=now+Math.Min(90,k.Stamina); return; }
                if(kind==Element.Water) { a.Health=Math.Min(DuelRules.MaxHealth,a.Health+75); k.Ready[3]=now+960; return; }
                if(kind==Element.Earth) { Pillar(a,a); return; }
                var end=ArenaLayout.ClampToCourt(at+aim*4.5f,DuelRules.FighterRadius);
                if (Clear(at,end) && !In(end,b.Position,1.05f))
                {
                    if(kind==Element.Fire && Segment(b.Position,at,end)<1) Hit(a,b,34);
                    a.Position=end; a.ProtectedUntil=Math.Max(a.ProtectedUntil,now+12);
                }
                return;
            }
            if(slot==4)
            {
                switch(kind)
                {
                    case Element.Electricity: k.Over=now+240; break;
                    case Element.Water:
                        if(clear && aimed && distance<12 && Hit(a,b,32)) b.PullToward(at,at);
                        break;
                    case Element.Fire: Place(k,Zone.Flame,at+aim*3,300); break;
                    case Element.Earth:
                        var center=ArenaLayout.ClampToCourt(at+aim*3.2f,2);
                        if(Array.TrueForAll(roster,f=>!In(f.Position,center,2))) Place(k,Zone.Rock,center,330);
                        break;
                    case Element.Air:
                        if(clear && distance<14 && Hit(a,b,21)) b.PullToward(at,at);
                        break;
                }
                return;
            }
            switch(kind)
            {
                case Element.Electricity: Place(k,Zone.Trap,at,480); break;
                case Element.Earth: if(clear && aimed && distance<9) Pillar(a,b); break;
                case Element.Fire: Place(k,Zone.Flame,at,240); break;
                case Element.Water: if(clear && aimed && distance<10 && Hit(a,b,16)) b.Kit.Slow=now+95; break;
                case Element.Air:
                    a.Position=ArenaLayout.Travel(at,aim*3.8f,(b.Position,a.Motion.Height));
                    a.DodgeUntil=now+5; a.DodgeDirection=aim; break;
            }
        }

        private void Pillar(Fighter a,Fighter f)
        {
            if (a!=f && !Hit(a,f,23)) return;
            Place(a.Kit,Zone.Pillar,f.Position,45);
            f.Motion.Correct(f.Motion.Height+0.15f,6.3f,1,now);
        }

        private void Place(ElementKit k, Zone zone, Vector2 point, int duration)
        {
            k.Center=ArenaLayout.ClampToCourt(point,1.4f);
            k.Zone=zone;
            k.ZoneEnd=now+duration;
        }

        public void BlockRocks(Fighter f,Vector2 previous)
        {
            foreach(var owner in roster)
                if(owner.Kit.Zone==Zone.Rock && owner.Kit.ZoneEnd>now &&
                   Segment(owner.Kit.Center,previous,f.Position)<1.7f && f.Motion.Height<2)
                    f.Position=previous;
        }

        private void Travel(Fighter a)
        {
            var k=a.Kit;
            var next=k.Orb+k.Velocity;
            if (!Clear(k.Orb,next) || next!=ArenaLayout.ClampToCourt(next,0))
            { k.Expires=now; return; }
            k.Orb=next;
            foreach(var b in roster)
            {
                if (b.Health==0 || b.Team==a.Team || !In(next,b.Position,0.85f) || b.Motion.Height>1.4f) continue;
                k.Expires=now;
                if (!k.Smash)
                {
                    if(now>=b.DodgeUntil && now>=b.ProtectedUntil)
                    {
                        b.LastHit=DuelRules.SkillHit; b.LastHitCombo=1;
                        b.TakeDamage(Damage(a,b,34));
                    }
                    return;
                }
                if (Hit(a,b,52))
                { b.Kit.Frozen=now+60; b.Stagger(now,60); }
                break;
            }
        }

        public int Damage(Fighter a,Fighter b,int amount)
        {
            if(amount<=0) return 0;
            var k=b.Kit;
            float scale=(a.Kit.Avatar>now?1.35f:1f)*(now<k.Over?1.25f:1f);
            int damage=Math.Max(1,(int)MathF.Round(amount*scale));
            if (k.Shield>0 && k.Guard>now)
            {
                int absorbed=Math.Min(k.Shield,damage);
                k.Shield-=absorbed; damage-=absorbed;
                if(k.Shield==0) k.Guard=0;
            }
            if(damage>0)
            {
                a.Kit.Charge=Math.Min(100,a.Kit.Charge+Math.Max(1,damage/6));
                k.Charge=Math.Min(100,k.Charge+Math.Max(1,damage/9));
            }
            return damage;
        }

        private bool Hit(Fighter a,Fighter b,int amount)
        {
            if (b.Health<=0 || now<b.DodgeUntil || now<b.ProtectedUntil) return false;
            var k=a.Kit; var v=b.Kit;
            k.Chain=0; k.End=b.Position; k.Beam=now+10;
            switch(k.Type)
            {
                case Element.Water:
                    v.Wet=now+200; v.Burn=0;
                    if(v.Type==Element.Earth) { Place(k,Zone.Mud,b.Position,175); v.Slow=now+90; }
                    break;
                case Element.Fire:
                    if(v.Frozen>now || v.Shield>0) v.Blind=now+55;
                    v.Burn=now+150;
                    break;
                case Element.Electricity:
                    if(v.Wet>now) amount+=13;
                    if(v.Type==Element.Air && (k.Zone!=Zone.Storm || k.ZoneEnd<=now)) Place(k,Zone.Storm,b.Position,190);
                    if(v.Type==Element.Fire)
                    {
                        amount+=10;
                        foreach(var nearby in roster)
                            if(nearby!=b && nearby.Team!=a.Team && nearby.Health>0 && now>=nearby.DodgeUntil && now>=nearby.ProtectedUntil && In(nearby.Position,b.Position,3) && Clear(b.Position,nearby.Position))
                                nearby.TakeDamage(Damage(a,nearby,12));
                    }
                    if(now>=v.ShockReady && v.ShockUsed<240)
                    {
                        int stun=Math.Min(30,240-v.ShockUsed);
                        v.ShockUsed+=stun; v.Shock=now+stun; v.ShockReady=now+105;
                        b.Stagger(now,stun);
                    }
                    break;
            }
            b.LastHit=DuelRules.SkillHit;
            b.LastHitCombo=1;
            b.TakeDamage(Damage(a,b,amount));
            return true;
        }
    }
}
