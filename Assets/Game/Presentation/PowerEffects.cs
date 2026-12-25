using UnityEngine;
using UnityEngine.Rendering;

namespace Riftbound
{
    /// <summary>Per-frame strike data from the rig: the striking limb's tip, and an impact on this fighter.</summary>
    internal struct StrikeTrace
    {
        public Vector3 Tip;          // world position of the striking hand/foot
        public float Weight;         // 0..1 active part of the swing
        public float Heft;           // 0..1 strike damage class (trail width)
        public bool HasImpact;       // a hit on this fighter became visible this frame
        public Vector3 Impact;       // world contact point
        public float ImpactWeight;   // 0..1 impact size
    }

    // Positions and timings come from the same snapshots on the host and the client.
    internal sealed class PowerEffects
    {
        private readonly DuelArena arena;
        private readonly Transform root;
        private readonly LineRenderer[] strokes = new LineRenderer[100];
        private readonly Transform[] shards = new Transform[10];
        private int used;
        private readonly GameObject wall, orb;
        private int hitTick;
        private int castTick;
        private int releaseTick;
        private int lastCooldown;
        private Vector3 origin;
        private Vector3 center;
        private Vector3 boltStart;
        private Vector3 airStep;
        private bool secondJump;
        private AttackCue previous;
        private Color tint;
        private const int TrailLength = 14;
        private readonly Vector3[] trail = new Vector3[TrailLength];
        private readonly float[] trailWidth = new float[TrailLength];
        private int trailCount;
        private float trailHeft;
        private Vector3 impactPoint;
        private float impactTime = -10f;
        private float impactWeight;
        private Vector3 impactNormal = Vector3.forward;
        private static readonly Color Hot = new Color32(255, 214, 140, 255);

        public PowerEffects(DuelArena arena, Transform parent)
        {
            this.arena = arena;
            root = parent;
            wall=arena.Shape(parent,"Terrain",PrimitiveType.Cylinder,(Vector3.zero,new Vector3(2.7f,1.15f,2.7f)));
            wall.GetComponent<Renderer>().sharedMaterial=arena.Palette(new Color32(126,89,61,255),false);
            orb=arena.Shape(parent,"Element",PrimitiveType.Sphere,(Vector3.zero,Vector3.one*0.44f));
            wall.SetActive(false); orb.SetActive(false);
            for (int i = 0; i < strokes.Length; i++)
            {
                var line = new GameObject("Spell ribbon").AddComponent<LineRenderer>();
                line.transform.SetParent(parent, false);
                line.useWorldSpace = true;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                strokes[i] = line;
            }
            for (int i = 0; i < shards.Length; i++)
            {
                var shard = arena.Shape(root, "Crystal", PrimitiveType.Cube, (Vector3.zero, Vector3.one));
                shard.GetComponent<Renderer>().sharedMaterial = arena.Palette(i % 2 == 0 ? DuelArena.Noura : new Color32(28,157,112,255), false);
                shard.SetActive(false);
                shards[i] = shard.transform;
            }
            Reset();
        }

        public void Reset()
        {
            secondJump = false;
            lastCooldown = 0;
            previous = AttackCue.None;
            hitTick = castTick = releaseTick = -1000;
            trailCount = 0;
            impactTime = -10f;
        }

        public void Show(FighterSnapshot state, int tick, StrikeTrace trace)
        {
            bool hit = trace.HasImpact;
            int oldCount = used;
            used = 0;
            tint = DuelArena.HeroAccent(state.Hero);
            var position = DuelArena.ToWorld(state.Position, state.Height + 0.07f);
            TrackCast(state, position, tick);
            ShowElement(state.Element,position,tick);
            if (state.Jumps == 2)
            {
                if (!secondJump) airStep = position;
                float age = (DuelRules.DoubleJumpSpeed - state.VerticalSpeed) / DuelRules.Gravity;
                if (age < 0.3f) Ring(airStep, 0.3f + 3 * age, 0.07f * (1 - age / 0.3f), tint);
            }
            secondJump = state.Jumps == 2;
            if (hit)
            {
                hitTick = tick;
                impactTime = Time.unscaledTime;
                impactPoint = trace.Impact;
                impactWeight = trace.ImpactWeight;
                impactNormal = (trace.Impact - (position + Vector3.up)).normalized;
            }
            if (state.FollowUp != Link.None && state.Cue == AttackCue.Strike)
            {
                float pulse = 1 - Mathf.Clamp01(state.CueTicks / (float)FightingStyles.Windup(state.Profile, state.FollowUp));
                var forward = DuelArena.ToWorld(state.Aim);
                var side = Vector3.Cross(Vector3.up, forward);
                for (int i = 0; i < 3; i++)
                {
                    var offset = side * (i - 1) * 0.32f;
                    var point = position + offset + forward * 0.8f;
                    switch (state.Hero)
                    {
                        case Hero.Gravity:
                            Ring(position + Vector3.up * (i * 0.28f + pulse), 1.1f - pulse * 0.68f, 0.03f, tint);
                            break;
                        case Hero.Malik:
                            var arc = position + Vector3.up + side * (i - 1) * 0.25f;
                            var bend = arc + forward * 0.54f + Vector3.up * (0.21f * Mathf.Sin(tick * 2f + i));
                            Segment(arc, bend, 0.035f, tint);
                            Segment(bend, arc + forward * (0.8f + pulse), 0.025f, Color.white);
                            break;
                        case Hero.Noura:
                            var tip = point + (Vector3.up + forward * 0.3f) * (pulse + 0.15f);
                            Segment(point - side * 0.13f, tip, 0.06f, tint);
                            Segment(point + side * 0.13f, tip, 0.035f, Color.white);
                            break;
                        case Hero.Layla:
                            var streak = position + offset + Vector3.up * (0.5f + i * 0.3f);
                            Segment(streak, streak - forward * (0.5f + pulse), 0.05f, tint);
                            break;
                        case Hero.EchoWraith:
                            Ring(position + forward * (i * 0.49f + pulse), 0.4f + pulse * 0.45f, 0.03f, tint);
                            break;
                        case Hero.MirrorMimic:
                            Star(position + Vector3.up + Radial(tick * 0.24f + i * 2.094f) * 0.75f, tick * 0.12f);
                            break;
                    }
                }
                if (trace.Weight > 0.05f) Star(trace.Tip, tick * 0.38f);
            }
            Trail(trace);
            Impact(position);
            Spell(state, tick, position);
            if (state.MarkTicks > 0)
                Star(position + Vector3.up * 2.04f, tick * 0.05f);
            for (int i = used; i < oldCount; i++)
                strokes[i].enabled = false;
        }

        private static readonly Color[] colors={new Color32(55,200,255,255),new Color32(255,92,31,255),
            new Color32(232,169,82,255),new Color32(124,255,187,255),new Color32(185,132,255,255)};

        private void ShowElement(ElementView e,Vector3 at,int tick)
        {
            Color color=colors[(int)e.Type];
            if(e.Skin!=0) color=Color.Lerp(color,e.Skin==1?Color.cyan:Color.red,0.36f);
            orb.SetActive(e.Has(Effect.Shot));
            if(orb.activeSelf)
            {
                orb.transform.position=DuelArena.ToWorld(e.Orb,1);
                orb.transform.localScale=Vector3.one*(e.Has(Effect.Smash)?1.05f:e.Type==Element.Earth?0.85f:0.44f);
                orb.GetComponent<Renderer>().sharedMaterial=arena.Palette(color,true);
                Ring(orb.transform.position,0.4f,0.04f,Color.white);
            }
            var centerPoint=DuelArena.ToWorld(e.Center,0.08f);
            wall.SetActive(e.Zone==Zone.Rock || e.Zone==Zone.Pillar);
            if(wall.activeSelf) wall.transform.position=centerPoint+Vector3.up*1.05f;
            if(e.Zone!=Zone.None)
            {
                float radius=e.Zone==Zone.Storm?4:e.Zone==Zone.Rock?1.35f:1.65f;
                Ring(centerPoint,radius,0.1f,e.Zone==Zone.Mud?colors[2]:color);
                for(int i=0;i<9;i++)
                {
                    var p=centerPoint+Radial(i*0.698f+tick*0.02f)*radius;
                    if(e.Zone==Zone.Storm) Segment(p+Vector3.up*4,p+Vector3.up*3.5f,0.28f,color);
                    else if(e.Zone==Zone.Flame) Segment(p,p+Vector3.up*(1.2f+Mathf.Sin(tick*0.3f+i)*0.45f),0.28f,color);
                    else if(e.Zone==Zone.Trap) Segment(p,centerPoint,0.038f,color);
                }
            }
            if(e.Has(Effect.Guard))
                for(int i=0;i<5;i++) Ring(at+Vector3.up*(0.2f+0.36f*i),1.04f-0.07f*(i-2)*(i-2),0.045f,color);
            if(e.Has(Effect.Avatar) || e.Has(Effect.Overcharge))
                for(int i=0;i<6;i++)
                {
                    var p=at+Radial(tick*0.12f+i*1.047f);
                    Segment(p,p+Vector3.up*1.85f+Radial(i)*0.3f,0.05f,color);
                    Star(p+Vector3.up*1.8f,tick*0.17f);
                }
            if(e.Has(Effect.Beam))
            {
                var start=at+Vector3.up;
                var end=DuelArena.ToWorld(e.End,1);
                if(e.Has(Effect.Chain))
                {
                    var junction=DuelArena.ToWorld(e.Via,1);
                    Segment(start,junction,0.08f,color);
                    Star(junction,tick*0.11f);
                    start=junction;
                }
                var prior=start;
                for(int i=1;i<=8;i++)
                {
                    var p=Vector3.Lerp(start,end,i/8f);
                    if(i<8 && e.Type==Element.Electricity) p+=Vector3.up*Mathf.Sin(i*2+tick)*0.29f;
                    Segment(prior,p,0.075f,color);
                    prior=p;
                }
                Star(end,tick*0.1f);
            }
        }

        private void TrackCast(FighterSnapshot state, Vector3 position, int tick)
        {
            if (state.SkillTicks > lastCooldown)
            {
                castTick = tick;
                origin = position;
                boltStart = position + Vector3.up;
                center = DuelArena.ToWorld(state.CuePoint, 0.08f);
            }
            if (previous != state.Cue && previous != AttackCue.Strike && previous != AttackCue.None)
                releaseTick = tick;
            previous = state.Cue;
            lastCooldown = state.SkillTicks;
        }

        private void Spell(FighterSnapshot state, int tick, Vector3 position)
        {
            bool active = state.Cue != AttackCue.None && state.Cue != AttackCue.Strike;
            float fade = (tick - releaseTick) / 24f;
            if (state.Hero == Hero.Noura || shards[0].gameObject.activeSelf)
                Crystals(state.Hero == Hero.Noura && !active ? fade : 1f);
            if (!active && fade >= 1) return;
            float radius = DuelRules.PulseRadius;
            if(active) center=DuelArena.ToWorld(state.CuePoint,0.08f);
            float progress = (tick - castTick) / (float)Mathf.Max(1, tick - castTick + state.CueTicks);
            if (active)
            {
                Ring(center, radius, 0.055f, tint);
                Ring(center,radius*(1-progress),0.035f,Color.white);
            }
            else
                Ring(center, radius * (0.45f + fade * 0.65f), 0.14f * (1 - fade), tint);
            if(!active && fade<0.4f)
                Segment(origin+Vector3.up,center+Vector3.up,0.11f*(1-fade),tint);
            DrawSignature(state.Hero, active ? progress : 1 - fade, tick, radius);
        }


        private void DrawSignature(Hero hero, float phase, int tick, float radius)
        {
            if(hero==Hero.Malik)
            {
                var from=origin+Vector3.up;
                var to=center+Vector3.up;
                for(int i=1;i<=14;i++)
                {
                    var next=Vector3.Lerp(origin+Vector3.up,to,i/14f);
                    if(i<14) next+=Radial(tick*0.8f+i*3.3f)*0.16f+Vector3.up*Mathf.Sin(i*7f+tick)*0.19f;
                    Segment(from,next,0.055f*phase,tint);
                    from=next;
                }
                return;
            }
            if (hero == Hero.Layla)
            {
                for (int i = 0; i < 5; i++)
                {
                    var offset = Vector3.up * (0.15f + i * 0.31f);
                    Segment(origin + offset, center + offset, 0.08f * phase, tint);
                }
                return;
            }
            if (hero == Hero.MirrorMimic)
            {
                for (int i = 0; i < 6; i++)
                    Star(center + Vector3.up + Radial(i * Mathf.PI / 3 + tick * 0.08f), tick * 0.08f);
                return;
            }
            for (int i = 0; i < 3; i++)
            {
                float wave = Mathf.Repeat(phase + i / 3f, 1);
                float size = radius * (hero == Hero.Gravity ? 1 - wave : wave);
                Ring(center + Vector3.up * (wave * (hero == Hero.Gravity ? 1.3f : 0.45f)), size, 0.046f, i == 0 ? Color.white : tint);
            }
            if (hero == Hero.Gravity)
                Vortex(tick);
        }

        private void Vortex(int tick)
        {
            for (int arm = 0; arm < 4; arm++)
            {
                var line = Stroke(19, 0.057f, tint);
                for (int i = 0; i <= 18; i++)
                {
                    float t = i / 18f;
                    float angle = arm * Mathf.PI * 0.5f + t * 3 + tick * 0.11f;
                    line.SetPosition(i, center + Radial(angle) * (1 - t) * DuelRules.CollapseRadius + Vector3.up * t * 1.45f);
                }
            }
        }

        private void Crystals(float fade)
        {
            for (int i = 0; i < shards.Length; i++)
            {
                var shard = shards[i];
                bool visible = fade < 1;
                if (shard.gameObject.activeSelf != visible) shard.gameObject.SetActive(visible);
                if (!visible) continue;
                float angle = i * 2.4f;
                float height = Mathf.Sin(Mathf.Sqrt(fade) * Mathf.PI) * (1.2f + 0.3f * (i % 4));
                shard.position = center + Radial(angle) * (0.2f * i) + Vector3.up * (height * 0.45f);
                shard.rotation = Quaternion.Euler(0, angle * Mathf.Rad2Deg, 22);
                shard.localScale = new Vector3(0.22f, height, 0.22f);
            }
        }

        private void Lightning(FighterSnapshot state, int tick, Vector3 position)
        {
            if (state.HasBolt)
            {
                var end = DuelArena.ToWorld(state.BoltPosition, 0.99f);
                for (int arm = 0; arm < 3; arm++)
                {
                    var line = Stroke(17, arm == 0 ? 0.064f : 0.027f, arm == 0 ? Color.white : tint);
                    for (int i = 0; i <= 16; i++)
                    {
                        float t = i / 16f;
                        float noise = i * 71.1f + tick * 2.3f + arm * 19.2f;
                        Vector3 jitter = new Vector3(Mathf.Sin(noise), Mathf.Cos(noise * 7), Mathf.Sin(noise * 5));
                        line.SetPosition(i, Vector3.Lerp(boltStart, end, t) + jitter * (Mathf.Sin(t * Mathf.PI) * (0.09f + arm * 0.09f)));
                    }
                }
                center = end;
                releaseTick = tick;
            }
            else if (tick - releaseTick < 12)
                Burst(center, (tick - releaseTick) / 12f, tint);
            if (tick - castTick < 15) Ring(position + Vector3.up, 0.56f, 0.047f, tint);
        }

        private void Burst(Vector3 point, float progress, Color color)
        {
            for (int i = 0; i < 7; i++)
            {
                var dir = Radial(i * 2.4f) + Vector3.up * Mathf.Sin(i * 4f);
                Segment(point + dir * progress, point + dir * (progress + 0.38f), 0.06f * (1 - progress), color);
            }
        }

        /// <summary>A tapered ribbon that follows the striking hand or foot through the fast part of the swing.</summary>
        private void Trail(StrikeTrace trace)
        {
            if (trace.Weight > 0.02f)
            {
                if (trailCount == 0 || (trail[trailCount - 1] - trace.Tip).sqrMagnitude > 0.0004f)
                {
                    if (trailCount == TrailLength)
                    {
                        System.Array.Copy(trail, 1, trail, 0, TrailLength - 1);
                        System.Array.Copy(trailWidth, 1, trailWidth, 0, TrailLength - 1);
                        trailCount--;
                    }
                    trail[trailCount] = trace.Tip;
                    trailWidth[trailCount] = trace.Weight;
                    trailCount++;
                }
                trailHeft = trace.Heft;
            }
            else if (trailCount > 0)
            {
                // Swing over: the ribbon shrinks from its tail.
                System.Array.Copy(trail, 1, trail, 0, TrailLength - 1);
                System.Array.Copy(trailWidth, 1, trailWidth, 0, TrailLength - 1);
                trailCount = Mathf.Max(0, trailCount - 2);
            }
            if (trailCount < 2)
                return;
            float width = (0.05f + 0.09f * trailHeft) * trailWidth[trailCount - 1];
            var glow = Stroke(trailCount, width, tint);
            var core = Stroke(trailCount, width * 0.35f, Color.white);
            for (int i = 0; i < trailCount; i++)
            {
                glow.SetPosition(i, trail[i]);
                core.SetPosition(i, trail[i]);
            }
            glow.startWidth = 0f;
            core.startWidth = 0f;
        }

        /// <summary>Contact flash: camera-facing star of sparks, an expanding ring, and a ground shock for heavy blows.</summary>
        private void Impact(Vector3 feet)
        {
            float duration = 0.22f + 0.16f * impactWeight;
            float age = (Time.unscaledTime - impactTime) / duration;
            if (age < 0f || age >= 1f)
                return;
            var cam = Camera.main;
            Vector3 right = cam != null ? cam.transform.right : Vector3.right;
            Vector3 up = cam != null ? cam.transform.up : Vector3.up;
            float grow = 1f - (1f - age) * (1f - age);
            int sparks = 6 + Mathf.RoundToInt(8f * impactWeight);
            float length = 0.22f + 0.5f * impactWeight;
            for (int i = 0; i < sparks; i++)
            {
                float angle = i * 2.39996f + impactWeight * 3f;
                Vector3 dir = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle) + impactNormal * 0.6f).normalized;
                float reach = length * (0.6f + 0.4f * Mathf.Sin(i * 7.1f + 1f));
                Segment(impactPoint + dir * reach * grow * 0.7f, impactPoint + dir * reach * (0.25f + grow),
                    0.045f * (1f - age) * (0.6f + impactWeight), i % 3 == 0 ? Color.white : Hot);
            }
            var ring = Stroke(25, 0.05f * (1f - age) * (0.5f + impactWeight), RingColor(age));
            float radius = 0.12f + (0.35f + 0.55f * impactWeight) * grow;
            for (int i = 0; i <= 24; i++)
            {
                float a = i * Mathf.PI / 12f;
                ring.SetPosition(i, impactPoint + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius);
            }
            if (impactWeight > 0.55f)
                Ring(new Vector3(feet.x, feet.y - 0.05f, feet.z), 0.4f + 2.2f * grow * impactWeight, 0.06f * (1f - age), tint);
        }

        private Color RingColor(float age) => age < 0.35f ? Color.white : Hot;

        private void Star(Vector3 point, float angle)
        {
            var line = Stroke(5, 0.019f, Color.white);
            for (int i = 0; i < 5; i++)
                line.SetPosition(i, point + Radial(angle) * (0.11f * Mathf.Sin(i * Mathf.PI / 2)) + Vector3.up * (0.18f * Mathf.Cos(i * Mathf.PI / 2)));
        }

        private static Vector3 Radial(float angle) => new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));

        private void Ring(Vector3 point, float radius, float width, Color color)
        {
            var line = Stroke(49, width, color);
            for (int i = 0; i <= 48; i++)
                line.SetPosition(i, point + Radial(i * Mathf.PI / 24) * radius);
        }

        private void Segment(Vector3 a, Vector3 b, float width, Color color)
        {
            var line = Stroke(2, width, color);
            line.SetPosition(0, a);
            line.SetPosition(1, b);
        }

        private LineRenderer Stroke(int count, float width, Color color)
        {
            var line = strokes[Mathf.Min(used++,strokes.Length-1)];
            used=Mathf.Min(used,strokes.Length);
            line.enabled = true;
            line.sharedMaterial = arena.Palette(color, true);
            line.positionCount = count;
            line.widthMultiplier = 1f;
            line.startWidth = line.endWidth = width;
            return line;
        }
    }
}
