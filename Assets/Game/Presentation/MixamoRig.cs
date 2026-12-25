using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Riftbound
{
    /// <summary>What FighterView needs from a fighter body: the procedural FighterRig or a Mixamo MixamoRig.</summary>
    internal interface IFighterRig
    {
        Hero Hero { get; }
        Vector3 StrikeTip { get; }
        float StrikeTipWeight { get; }
        Vector3 ChestPosition { get; }
        void Animate(RigFrame frame);
        void Dispose();
    }

    /// <summary>
    /// A motion-captured Mixamo body (Resources/Characters/&lt;Hero&gt;) driven by shared Humanoid clips
    /// (Resources/Characters/Anims) through a manually evaluated PlayableGraph. Everything is derived from the
    /// snapshot each frame: locomotion blends by avatar-space velocity, the air pose by height, and one-shot
    /// actions (strikes, hits, dodge roll, skill casts, landings, knockout) are timed so a strike's contact frame
    /// lands exactly on the simulation's contact tick.
    /// </summary>
    internal sealed class MixamoRig : IFighterRig
    {
        private enum Clip
        {
            Idle, Jog, JogBack, StrafeLeft, StrafeRight, Sprint, JumpUp, Fall, Land, HardLand,
            Jab, Cross, Roundhouse, Hammer, Uppercut, Sweep, Dive,
            HitLight, HitMedium, HitHeavy, KnockedOut, Roll,
            CastPull, CastThrow, CastGround, CastUp, CastGuard, DashAdvance, Victory, Defeated
        }

        private struct Action
        {
            public bool Live;
            public Clip Clip;
            public bool RenderClock;   // strikes run on the render tick clock; everything else on animation time
            public float Start;        // seconds on its clock
            public float Contact;      // seconds on its clock when Tc is reached
            public float T0, Tc;       // clip time at Start and at Contact
            public float Rate1, Rate2; // playback rate before and after Contact
            public float End;          // clip time at which the action starts fading out
            public bool Hold;          // freeze on the last frame instead of fading (knockout)
            public float FadeIn;
            public int Priority;       // a live action is only replaced by one of equal or higher priority
            public bool Fading;
        }

        private const int ClipCount = (int)Clip.Defeated + 1;
        private const float TargetHeadHeight = 1.63f;
        private static readonly Dictionary<(Hero, Clip), (float Time, int Limb)> contactCache = new Dictionary<(Hero, Clip), (float, int)>();
        private static readonly HumanBodyBones[] limbs =
            { HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };
        private readonly Dictionary<Clip, (float Time, int Limb)> contactFallback = new Dictionary<Clip, (float, int)>();
        private static AnimationClip[] sharedClips;
        private readonly AnimationClip[] clips;
        internal int UniqueStrikes { get; private set; }

        private readonly GameObject model;
        private readonly Animator animator;
        private readonly Transform chest;
        private readonly Transform[] limbBones = new Transform[4];
        private readonly List<Material> materials = new List<Material>();
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private readonly AnimationClipPlayable[] playables = new AnimationClipPlayable[ClipCount];
        private readonly float[] weights = new float[ClipCount];
        private readonly float[] targets = new float[ClipCount];

        private Action action;
        private float actionWeight;
        private float time;
        private float phase;
        private float moveBlend;
        private float airBlend;
        private float airTime;
        private float fallSpeed;
        private bool wasAir;
        private bool wasDodging;
        private int lastSkillTicks = -1;
        private float strikeContact = float.NaN;
        private StrikeStyle strikeStyle;
        private int strikeLimb = 1;
        private bool knockedOut;
        private byte lastJumps;
        private float torsoYaw;
        private int appliedSkin=-1;

        public Hero Hero { get; }
        public Vector3 StrikeTip { get; private set; }
        public float StrikeTipWeight { get; private set; }
        public Vector3 ChestPosition => chest != null ? chest.position : model.transform.position + Vector3.up * 1.3f;

        /// <summary>Builds the Mixamo body for a hero, or returns null when its model or clips are missing.</summary>
        public static MixamoRig TryCreate(Transform parent, Hero hero)
        {
            if (!LoadClips())
                return null;
            var prefab = Resources.Load<GameObject>("Characters/" + hero);
            if (prefab == null)
                return null;
            var source = prefab.GetComponentInChildren<Animator>();
            if (source == null || source.avatar == null || !source.avatar.isHuman)
                return null;
            return new MixamoRig(parent, hero, prefab, source.avatar);
        }

        private static bool LoadClips()
        {
            if (sharedClips != null)
                return true;
            var loaded = new AnimationClip[ClipCount];
            for (int i = 0; i < ClipCount; i++)
            {
                foreach (var candidate in Resources.LoadAll<AnimationClip>("Characters/Anims/" + (Clip)i))
                    if (!candidate.name.StartsWith("__preview__"))
                    {
                        loaded[i] = candidate;
                        break;
                    }
                if (loaded[i] == null)
                {
                    Debug.LogWarning($"Mixamo clip {(Clip)i} is missing; using the procedural fighters.");
                    return false;
                }
            }
            sharedClips = loaded;
            return true;
        }

        private MixamoRig(Transform parent, Hero hero, GameObject prefab, Avatar avatar)
        {
            Hero = hero;
            clips = (AnimationClip[])sharedClips.Clone();
            foreach (var candidate in Resources.LoadAll<AnimationClip>("Characters/Anims/" + hero))
            {
                if (!candidate.humanMotion || !System.Enum.TryParse(candidate.name, out Clip slot) ||
                    slot < Clip.Jab || slot > Clip.Dive) continue;
                clips[(int)slot] = candidate;
                UniqueStrikes++;
            }
            model = Object.Instantiate(prefab, parent, false);
            model.name = hero + " (Mixamo)";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            animator = model.GetComponentInChildren<Animator>();
            animator.avatar = avatar;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.runtimeAnimatorController = null;
            Restyle();

            graph = PlayableGraph.Create(hero + " body");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, ClipCount);
            for (int i = 0; i < ClipCount; i++)
            {
                playables[i] = AnimationClipPlayable.Create(graph, clips[i]);
                playables[i].SetApplyFootIK(true);
                graph.Connect(playables[i], 0, mixer, i);
            }
            AnimationPlayableOutput.Create(graph, "Body", animator).SetSourcePlayable(mixer);

            chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            for (int i = 0; i < limbs.Length; i++)
                limbBones[i] = animator.GetBoneTransform(limbs[i]);

            Calibrate();
            weights[(int)Clip.Idle] = 1f;
            Pose(Clip.Idle, 0f);
            // Normalise the body to a ~1.78 m fighter, whatever the source character's proportions.
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
            {
                float headHeight = model.transform.InverseTransformPoint(head.position).y;
                if (headHeight > 0.2f)
                    model.transform.localScale = Vector3.one * (TargetHeadHeight / headHeight);
            }
        }

        // Unity can import the FBX materials without resolving Mixamo's export-machine paths.
        private void Restyle()
        {
            var template = Resources.Load<Material>("DuelLit");
            var path = "Characters/Maps/" + Hero;
            var color = Resources.Load<Texture2D>(path + "Color");
            var normal = Resources.Load<Texture2D>(path + "Normal");
            bool split = Hero == Hero.Malik || Hero == Hero.Noura;
            var body = split ? Resources.Load<Texture2D>(path + "Body") : null;
            var cutout = split ? Resources.Load<Material>("DuelLitCutout") : null;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (renderer is SkinnedMeshRenderer skinned)
                    skinned.updateWhenOffscreen = true;
                var shared = renderer.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                {
                    var original = shared[i];
                    bool skin = split && original != null &&
                        (original.name == "BattalionLeader_MAT" || original.name == "kachujin_MAT");
                    var basis = !skin && cutout != null ? cutout : template;
                    var mat = basis != null ? new Material(basis) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    mat.SetTexture("_BaseMap", skin ? body : color);
                    mat.SetColor("_BaseColor", Color.white);
                    if (normal != null)
                    {
                        mat.SetTexture("_BumpMap", normal);
                        mat.EnableKeyword("_NORMALMAP");
                    }
                    mat.SetFloat("_Metallic", Hero == Hero.MirrorMimic || Hero == Hero.Malik ? 0.35f : 0.05f);
                    mat.SetFloat("_Smoothness", Hero == Hero.MirrorMimic ? 0.6f : 0.3f);
                    mat.SetColor("_EmissionColor", Color.black);
                    materials.Add(mat);
                    shared[i] = mat;
                }
                renderer.sharedMaterials = shared;
            }
        }

        /// <summary>
        /// Finds, once per strike clip, the frame where a hand or foot reaches furthest forward: that is the
        /// contact frame the simulation's contact tick is lined up with, and that limb becomes the strike tip.
        /// </summary>
        private void Calibrate()
        {
            for (var c = Clip.Jab; c <= Clip.Dive; c++)
            {
                if (contactCache.ContainsKey((Hero, c)))
                    continue;
                float length = clips[(int)c].length;
                float bestReach = float.MinValue, bestTime = length * 0.35f;
                int bestLimb = 1;
                var start = new float[4];
                const int samples = 40;
                for (int s = 0; s <= samples; s++)
                {
                    float t = length * 0.9f * s / samples;
                    Pose(c, t);
                    for (int l = 0; l < 4; l++)
                    {
                        bool kick = c == Clip.Roundhouse || c == Clip.Sweep || c == Clip.Dive;
                        if (limbBones[l] == null || kick != (l >= 2)) continue;
                        float z = model.transform.InverseTransformPoint(limbBones[l].position).z;
                        if (s == 0) start[l] = z;
                        float reach = z - start[l];
                        if (reach > bestReach)
                        {
                            bestReach = reach;
                            bestTime = t;
                            bestLimb = l;
                        }
                    }
                }
                // An inactive body cannot be posed: fall back to a typical contact frame and measure next time.
                if (bestReach < 0.05f)
                {
                    contactFallback[c] = (length * 0.35f, 1);
                    continue;
                }
                contactCache[(Hero, c)] = (bestTime, bestLimb);
            }
        }

        private void Pose(Clip only, float clipTime)
        {
            for (int i = 0; i < ClipCount; i++)
                mixer.SetInputWeight(i, i == (int)only ? 1f : 0f);
            playables[(int)only].SetTime(clipTime);
            graph.Evaluate(0f);
        }

        public void Animate(RigFrame frame)
        {
            var state = frame.State;
            if (appliedSkin!=state.Element.Skin)
            {
                appliedSkin=state.Element.Skin;
                Color color=appliedSkin==1?new Color(0.55f,1.15f,1.5f):appliedSkin==2?new Color(1.5f,0.62f,0.46f):Color.white;
                foreach(var mat in materials) mat.SetColor("_BaseColor",color);
            }
            float dt = Mathf.Max(0f, frame.Dt);
            time += dt;
            float renderSec = frame.RenderTick / DuelRules.TicksPerSecond;
            System.Array.Clear(targets, 0, ClipCount);

            Triggers(frame, renderSec);
            if (state.Sprinting && !state.Dodging && state.StunTicks == 0 && state.Cue == AttackCue.None && !action.Hold)
                action.Fading = true;
            Locomotion(frame, dt);
            UpdateAction(renderSec, dt);

            float sum = 0f;
            float rate = action.Live && (action.Clip >= Clip.Jab && action.Clip <= Clip.Dive) ? 18f : 9f;
            for (int i = 0; i < ClipCount; i++)
            {
                weights[i] = Mathf.MoveTowards(weights[i], targets[i], dt * rate);
                sum += weights[i];
            }
            if (sum < 0.0001f)
            {
                weights[(int)Clip.Idle] = 1f;
                sum = 1f;
            }
            for (int i = 0; i < ClipCount; i++)
                mixer.SetInputWeight(i, weights[i] / sum);
            graph.Evaluate(0f);

            // The legs steer the run. The upper body can track a nearby rival without turning the feet back.
            float twist = 0f;
            if (state.Health > 0 && !action.Live && !state.Sprinting && frame.Opponent.sqrMagnitude < 36f)
                twist = Mathf.Clamp(Mathf.Atan2(frame.Opponent.x, frame.Opponent.z) * Mathf.Rad2Deg, -26f, 26f)
                    * moveBlend * (1f - airBlend);
            torsoYaw = Mathf.MoveTowards(torsoYaw, twist, dt * 190f);
            if (chest != null && Mathf.Abs(torsoYaw) > 0.01f)
                chest.rotation = Quaternion.AngleAxis(torsoYaw, Vector3.up) * chest.rotation;
            StrikeTip = limbBones[strikeLimb] != null ? limbBones[strikeLimb].position : ChestPosition;
        }

        private void Triggers(RigFrame frame, float renderSec)
        {
            var state = frame.State;

            if (state.Health <= 0)
            {
                if (!knockedOut)
                {
                    knockedOut = true;
                    Begin(Clip.KnockedOut, 0f, 1f, clips[(int)Clip.KnockedOut].length, hold: true, fadeIn: 8f, priority: 3);
                }
                return;
            }
            knockedOut = false;

            // A timeout can leave both fighters standing. Preserve the KO above for a finishing hit.
            if (frame.Outcome == DuelOutcome.PlayerOne || frame.Outcome == DuelOutcome.PlayerTwo)
            {
                var winner = frame.Outcome == DuelOutcome.PlayerOne ? 0 : 1;
                var pose = winner == (frame.Seat & 1) ? Clip.Victory : Clip.Defeated;
                if (!action.Live || action.Clip != pose)
                {
                    actionWeight = 0f;
                    Begin(pose, 0f, 1f, clips[(int)pose].length, hold: true, priority: 3);
                }
                return;
            }

            // Strikes: contact frame of the clip on the simulation's contact tick.
            if (state.Cue == AttackCue.Strike)
            {
                float contact = (frame.SnapshotTick + state.CueTicks) / (float)DuelRules.TicksPerSecond;
                if (float.IsNaN(strikeContact) || Mathf.Abs(contact - strikeContact) > 0.5f / DuelRules.TicksPerSecond || state.Style != strikeStyle)
                {
                    strikeContact = contact;
                    strikeStyle = state.Style;
                }
            }
            if (!float.IsNaN(strikeContact))
            {
                var profile = StrikeBook.Profile(state.Profile);
                float windup = FightingStyles.Windup(state.Profile, state.FollowUp) / (float)DuelRules.TicksPerSecond;
                float start = strikeContact - windup;
                if (renderSec >= start)
                {
                    BeginStrike(strikeStyle, start, strikeContact, profile.Cycle);
                    strikeContact = float.NaN;
                }
            }

            if (frame.Hit)
            {
                float w = frame.HitWeight;
                bool launched = state.HitStyle == (byte)StrikeStyle.Uppercut || state.HitStyle == (byte)StrikeStyle.Sweep;
                Clip clip = launched || w > 0.7f ? Clip.HitHeavy : w > 0.35f || state.StunTicks > 18 ? Clip.HitMedium : Clip.HitLight;
                Begin(clip, 0f, 1.15f, clips[(int)clip].length * 0.85f, fadeIn: 14f, priority: 2);
            }

            if (state.Dodging && !wasDodging)
            {
                float len = clips[(int)Clip.Roll].length;
                Begin(Clip.Roll, len * 0.12f, 1.7f, len * 0.85f, fadeIn: 14f, priority: 1);
            }
            wasDodging = state.Dodging;

            if (lastSkillTicks >= 0 && state.SkillTicks > lastSkillTicks + 1)
            {
                Clip cast = CastFor(Hero, frame.OpponentHero);
                float len = clips[(int)cast].length;
                Begin(cast, 0f, cast == Clip.DashAdvance ? 1.6f : 1.25f, len * 0.9f, fadeIn: 10f, priority: 1);
            }
            lastSkillTicks = state.SkillTicks;
        }

        private static Clip CastFor(Hero hero, Hero rival) => hero switch
        {
            Hero.Gravity => Clip.CastPull,
            Hero.Malik => Clip.CastThrow,
            Hero.Noura => Clip.CastGround,
            Hero.Layla => Clip.DashAdvance,
            Hero.EchoWraith => Clip.CastUp,
            _ => Clip.CastGuard
        };

        private void BeginStrike(StrikeStyle style, float start, float contact, int cycleTicks)
        {
            if (action.Live && !action.Fading && action.Priority > 1)
                return;
            var clip = Clip.Jab + (int)style;
            if (!contactCache.TryGetValue((Hero, clip), out var timing))
                timing = contactFallback[clip];
            var (tc, limb) = timing;
            float windup = Mathf.Max(0.05f, contact - start);
            // Start part-way into the clip's own wind-up so it reaches contact on time without looking sped up.
            float pre = Mathf.Min(tc, windup * 1.8f);
            float recovery = Mathf.Max(0.3f, (cycleTicks / (float)DuelRules.TicksPerSecond) - windup + 0.15f);
            action = new Action
            {
                Live = true, Clip = clip, RenderClock = true, Start = start, Contact = contact,
                T0 = tc - pre, Tc = tc, Rate1 = pre / windup, Rate2 = 1.1f,
                End = Mathf.Min(clips[(int)clip].length * 0.97f, tc + recovery * 1.1f), FadeIn = 18f, Priority = 1
            };
            strikeLimb = limb;
        }

        private void Begin(Clip clip, float from, float rate, float end, bool hold = false, float fadeIn = 10f, int priority = 0)
        {
            if (action.Live && !action.Fading && action.Priority > priority)
                return;
            action = new Action
            {
                Live = true, Clip = clip, RenderClock = false, Start = time, Contact = time, T0 = from, Tc = from,
                Rate1 = rate, Rate2 = rate, End = end, Hold = hold, FadeIn = fadeIn, Priority = priority
            };
        }

        private void Locomotion(RigFrame frame, float dt)
        {
            var state = frame.State;
            Vector3 v = frame.Velocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            bool air = frame.Height - frame.Floor > 0.06f;

            if (state.Jumps > lastJumps)
            {
                airTime = 0f;
                if (action.Live && !action.Hold && state.StunTicks == 0 && state.Cue == AttackCue.None)
                    action.Fading = true;
            }
            lastJumps = state.Jumps;
            if (air)
            {
                airTime += dt;
                fallSpeed = Mathf.Max(fallSpeed, -state.VerticalSpeed);
            }
            else if (wasAir)
            {
                bool hard = fallSpeed > DuelRules.HardLandingSpeed;
                if (hard)
                {
                    float len = clips[(int)Clip.HardLand].length;
                    Begin(Clip.HardLand, len * 0.3f, 1.3f, len * 0.75f, fadeIn: 16f);
                }
                else if (speed < 1.5f && airTime > 0.25f)
                {
                    float len = clips[(int)Clip.Land].length;
                    Begin(Clip.Land, len * 0.5f, 1.4f, len * 0.85f, fadeIn: 16f);
                }
                airTime = 0f;
                fallSpeed = 0f;
            }
            wasAir = air;

            airBlend = Mathf.MoveTowards(airBlend, air ? 1f : 0f, dt * 8f);
            moveBlend = Mathf.MoveTowards(moveBlend, Mathf.Clamp01(speed / 1.4f), dt * 6f);

            // Direction weights around the body: forward, back, left, right.
            float angle = Mathf.Atan2(v.x, v.z);
            float fwd = Mathf.Max(0f, Mathf.Cos(angle));
            float back = Mathf.Max(0f, -Mathf.Cos(angle));
            float right = Mathf.Max(0f, Mathf.Sin(angle));
            float left = Mathf.Max(0f, -Mathf.Sin(angle));
            float dirSum = Mathf.Max(0.0001f, fwd + back + left + right);
            fwd /= dirSum; back /= dirSum; left /= dirSum; right /= dirSum;
            float sprint = Mathf.Clamp01((speed - DuelRules.MoveSpeed) / (DuelRules.SprintSpeed - DuelRules.MoveSpeed) * 1.4f);
            if (state.Sprinting) sprint = Mathf.Max(sprint, Mathf.Clamp01(speed / DuelRules.SprintSpeed));

            // One shared stride phase keeps the feet in step while the blend shifts between clips.
            float natural = Mathf.Lerp(3.6f, 6.6f, sprint * fwd);
            float rate = Mathf.Clamp(speed / natural, 0.7f, 1.6f);
            float cycle = Mathf.Lerp(clips[(int)Clip.Jog].length, clips[(int)Clip.Sprint].length, sprint * fwd);
            phase = Mathf.Repeat(phase + dt * rate / Mathf.Max(0.2f, cycle), 1f);
            SetLoop(Clip.Jog, phase);
            SetLoop(Clip.Sprint, phase);
            SetLoop(Clip.JogBack, phase);
            SetLoop(Clip.StrafeLeft, phase);
            SetLoop(Clip.StrafeRight, phase);
            SetLoop(Clip.Idle, Mathf.Repeat(time / clips[(int)Clip.Idle].length, 1f));
            SetLoop(Clip.Fall, Mathf.Repeat(time / clips[(int)Clip.Fall].length, 1f));
            float jumpLen = clips[(int)Clip.JumpUp].length;
            playables[(int)Clip.JumpUp].SetTime(Mathf.Min(jumpLen * 0.95f, jumpLen * 0.4f + airTime * 1.1f));

            float ground = 1f - airBlend;
            targets[(int)Clip.Idle] = ground * (1f - moveBlend);
            targets[(int)Clip.Jog] = ground * moveBlend * fwd * (1f - sprint);
            targets[(int)Clip.Sprint] = ground * moveBlend * fwd * sprint;
            targets[(int)Clip.JogBack] = ground * moveBlend * back;
            targets[(int)Clip.StrafeLeft] = ground * moveBlend * left;
            targets[(int)Clip.StrafeRight] = ground * moveBlend * right;
            bool rising = state.VerticalSpeed > 0.5f && airTime < 0.45f;
            targets[(int)Clip.JumpUp] = airBlend * (rising ? 1f : 0f);
            targets[(int)Clip.Fall] = airBlend * (rising ? 0f : 1f);
        }

        private void SetLoop(Clip clip, float normalized) =>
            playables[(int)clip].SetTime(normalized * clips[(int)clip].length);

        private void UpdateAction(float renderSec, float dt)
        {
            StrikeTipWeight = 0f;
            if (!action.Live)
            {
                actionWeight = 0f;
                return;
            }
            float now = action.RenderClock ? renderSec : time;
            float t = now < action.Contact
                ? action.T0 + (now - action.Start) * action.Rate1
                : action.Tc + (now - action.Contact) * action.Rate2;
            float length = clips[(int)action.Clip].length;
            bool done = action.Fading || t >= action.End;
            if (action.Hold)
                t = Mathf.Min(t, length - 0.01f);
            playables[(int)action.Clip].SetTime(Mathf.Clamp(t, 0f, length));

            if (done && !action.Hold)
            {
                action.Fading = true;
                actionWeight = Mathf.MoveTowards(actionWeight, 0f, dt * 5f);
                if (actionWeight <= 0f)
                    action.Live = false;
            }
            else
                actionWeight = Mathf.MoveTowards(actionWeight, 1f, dt * action.FadeIn);

            for (int i = 0; i < ClipCount; i++)
                targets[i] *= 1f - actionWeight;
            targets[(int)action.Clip] += actionWeight;

            if (action.RenderClock)
            {
                float u = now - action.Contact;
                float envelope = u < -0.15f ? 0f : u < -0.06f ? (u + 0.15f) / 0.09f : u < 0.07f ? 1f : u < 0.2f ? 1f - (u - 0.07f) / 0.13f : 0f;
                StrikeTipWeight = envelope * actionWeight;
            }
        }

        public void Dispose()
        {
            if (graph.IsValid())
                graph.Destroy();
            if (model != null)
                Object.Destroy(model);
            foreach (var mat in materials)
                Object.Destroy(mat);
        }
    }
}
