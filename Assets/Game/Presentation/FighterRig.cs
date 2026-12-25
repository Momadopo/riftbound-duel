using UnityEngine;
using UnityEngine.Rendering;

namespace Riftbound
{
    /// <summary>Everything the rig needs for one rendered frame, already interpolated to the render clock.</summary>
    internal struct RigFrame
    {
        public FighterSnapshot State;
        public DuelOutcome Outcome;
        public int Seat;
        public int SnapshotTick;      // simulation tick the State belongs to
        public float RenderTick;      // fractional simulation tick being displayed
        public float Dt;              // animation seconds this frame (slowed during hitstop)
        public Vector3 Velocity;      // horizontal velocity in avatar space, m/s
        public float Height;          // displayed height above world floor
        public float Floor;           // floor height under the fighter
        public float YawRate;         // degrees per second of body turn
        public Vector3 Opponent;      // opponent position in avatar space
        public Hero OpponentHero;     // used by Mirror Mimic to copy the rival's style
        public bool Hit;              // a hit lands on this frame
        public Vector3 HitFrom;       // unit direction toward the attacker, avatar space
        public float HitWeight;       // 0..1 strength of that hit
    }

    /// <summary>
    /// A full-body target pose. Hips/feet are in avatar space, hands in chest space, kick targets and knee hints in
    /// hip space. Layers (locomotion, strike, reaction, dodge, air tricks) produce and blend these.
    /// </summary>
    internal struct BodyPose
    {
        public Vector3 Hip, HipRot, Chest, Head;
        public Vector3 Hand0, Hand1, Elbow0, Elbow1;
        public float Aim0, Aim1;
        public Vector3 Foot0, Foot1, Kick0, Kick1, Knee0, Knee1;
        public float Free0, Free1, KickAim;

        public static BodyPose Lerp(in BodyPose a, in BodyPose b, float t)
        {
            t = Mathf.Clamp01(t);
            return new BodyPose
            {
                Hip = Vector3.Lerp(a.Hip, b.Hip, t),
                HipRot = LerpEuler(a.HipRot, b.HipRot, t),
                Chest = LerpEuler(a.Chest, b.Chest, t),
                Head = LerpEuler(a.Head, b.Head, t),
                Hand0 = Vector3.Lerp(a.Hand0, b.Hand0, t),
                Hand1 = Vector3.Lerp(a.Hand1, b.Hand1, t),
                Elbow0 = Vector3.Slerp(a.Elbow0, b.Elbow0, t),
                Elbow1 = Vector3.Slerp(a.Elbow1, b.Elbow1, t),
                Aim0 = Mathf.Lerp(a.Aim0, b.Aim0, t),
                Aim1 = Mathf.Lerp(a.Aim1, b.Aim1, t),
                Foot0 = Vector3.Lerp(a.Foot0, b.Foot0, t),
                Foot1 = Vector3.Lerp(a.Foot1, b.Foot1, t),
                Kick0 = Vector3.Lerp(a.Kick0, b.Kick0, t),
                Kick1 = Vector3.Lerp(a.Kick1, b.Kick1, t),
                Knee0 = Vector3.Slerp(a.Knee0, b.Knee0, t),
                Knee1 = Vector3.Slerp(a.Knee1, b.Knee1, t),
                Free0 = Mathf.Lerp(a.Free0, b.Free0, t),
                Free1 = Mathf.Lerp(a.Free1, b.Free1, t),
                KickAim = Mathf.Lerp(a.KickAim, b.KickAim, t)
            };
        }

        private static Vector3 LerpEuler(Vector3 a, Vector3 b, float t) =>
            new Vector3(Mathf.LerpAngle(a.x, b.x, t), Mathf.LerpAngle(a.y, b.y, t), Mathf.LerpAngle(a.z, b.z, t));

        public Vector3 Hand(int i) => i == 0 ? Hand0 : Hand1;
        public void SetHand(int i, Vector3 v) { if (i == 0) Hand0 = v; else Hand1 = v; }
        public Vector3 Elbow(int i) => i == 0 ? Elbow0 : Elbow1;
        public void SetElbow(int i, Vector3 v) { if (i == 0) Elbow0 = v; else Elbow1 = v; }
        public float Aim(int i) => i == 0 ? Aim0 : Aim1;
        public void SetAim(int i, float v) { if (i == 0) Aim0 = v; else Aim1 = v; }
        public Vector3 Foot(int i) => i == 0 ? Foot0 : Foot1;
        public void SetFoot(int i, Vector3 v) { if (i == 0) Foot0 = v; else Foot1 = v; }
        public Vector3 Kick(int i) => i == 0 ? Kick0 : Kick1;
        public void SetKick(int i, Vector3 v) { if (i == 0) Kick0 = v; else Kick1 = v; }
        public Vector3 Knee(int i) => i == 0 ? Knee0 : Knee1;
        public void SetKnee(int i, Vector3 v) { if (i == 0) Knee0 = v; else Knee1 = v; }
        public float Free(int i) => i == 0 ? Free0 : Free1;
        public void SetFree(int i, float v) { if (i == 0) Free0 = v; else Free1 = v; }
    }

    /// <summary>
    /// Procedural fighter animation built from layered full-body poses:
    /// locomotion (planted-foot gait, hero stance and idle) → keyed strike choreography (crossfaded chain to chain)
    /// → hit reactions → dodge and air tricks → knockout. Arms and legs are solved with two-bone IK so punches and
    /// kicks reach toward the real opponent and planted feet never slide.
    /// </summary>
    internal sealed class FighterRig : IFighterRig
    {
        private readonly Material solidMat;
        private readonly Material cutoutMat;
        private readonly Material metalMat;
        private readonly Material shadowMat;
        private readonly Material glowMat;
        private readonly FaceRig face;
        private readonly Transform torsoSkin;
        private readonly Transform[] feet = new Transform[2];
        private readonly float[] ankleHeight = new float[2];
        private readonly float[] heelZ = new float[2];
        private readonly float[] ballZ = new float[2];
        private readonly float[] footPitch = new float[2];
        private readonly float[] stanceAmt = new float[2];
        private readonly TurnaroundMesh mesh;
        private readonly Transform root;
        private readonly Transform hips;
        private readonly Transform chest;
        private readonly Transform head;
        private readonly Transform braid;
        private readonly Transform cape;
        private readonly Transform skirtL;
        private readonly Transform skirtR;
        private readonly Transform coatBack;
        private readonly Transform wraithBody;
        private readonly Transform shadowDisc;
        private readonly Transform[] arms = new Transform[2];
        private readonly Transform[] forearms = new Transform[2];
        private readonly Transform[] thighs = new Transform[2];
        private readonly Transform[] shins = new Transform[2];
        private readonly float[] upperLength = new float[2];
        private readonly float[] foreLength = new float[2];
        private readonly float[] thighLength = new float[2];
        private readonly float[] shinLength = new float[2];
        private readonly float[] thighPitch = new float[2];
        private readonly float[] footYaw = new float[2];
        private readonly Vector3[] restHang = { new Vector3(-0.17f, -0.98f, 0f), new Vector3(0.17f, -0.98f, 0f) };
        private readonly Vector3 hipPivot;
        private readonly Vector3 shoulderCenter;
        private readonly Bounds torsoBounds;
        private readonly bool hasTorsoBounds;
        private readonly float armLength;
        private readonly float h;              // hip height: unit for body offsets
        private readonly float headHeight;
        private readonly bool hasLegs;
        private readonly HeroStyle ownStyle;
        private HeroStyle hs;
        private Move[] moves;
        private Hero mimicking = (Hero)255;

        // Locomotion state
        private Vector3 velocity;
        private Vector3 acceleration;
        private float gaitPhase;
        private float gait;
        private float speed01;
        private float sprint01;
        private float bank;
        private float airborne;
        private float verticalSpeed;
        private float lastHeight;
        private bool wasAirborne;
        private bool initialised;
        private float shuffle;
        private float shufflePhase;

        // Springs (value, velocity)
        private float landX, landV;
        private Vector2 recoil, recoilV;
        private float clothX, clothV;
        private float tailLag, tailV, lastHipYaw;
        private Vector2 lookAngles;

        // Secondary motion (overlapping action / follow-through) and life
        private Vector3 chestLag, chestLagV, headLag, headLagV;
        private readonly Vector3[] handLag = new Vector3[2];
        private readonly Vector3[] handLagV = new Vector3[2];
        private bool lagInit;
        private float lean, leanV, roll, rollV;
        private float weightShift, weightShiftV, weightTarget, nextWeightShift = 2f;
        private float fidgetStart = -100f, nextFidget = 6f;
        private int fidgetKind;
        private float exertion;
        private float breathPhase;
        private float stumble = 1f;
        private Vector3 stumbleDir;
        private float stumbleAmp;
        private readonly float seed;
        private readonly System.Random random;

        // Strike layer
        private bool strikeLive;
        private StrikeStyle strikeStyle;
        private float strikeContact = -1000f;
        private float strikeWeight;
        private float strikeU = 2f;
        private float strikeTravel;
        private int strikeLead = -1;
        private int mirrorFlip = 1;
        private bool prevLive;
        private StrikeStyle prevStyle;
        private float prevContact;
        private int prevLead = -1;
        private float prevTravel;
        private BodyPose strikePose;
        private BodyPose strikeFrom;
        private BodyPose lastPose;
        private bool hasLastPose;
        private Vector3 aimPoint;

        // Reaction / other layers
        private byte hitStyle = DuelRules.NoHit;
        private float hitStart = -1000f;
        private float hitTotal = 1f;
        private float hitSide = 1f;
        private float reaction;
        private float casting;
        private int lastSkill;
        private float flinch;
        private float fall;
        private float spin;
        private float tuck;
        private float guard;
        private float dodge;
        private float dodgeProgress;
        private Vector3 dodgeDir = Vector3.forward;
        private float time;

        public Hero Hero { get; }

        /// <summary>World position of the striking hand or foot (for trails and impact sparks).</summary>
        public Vector3 StrikeTip { get; private set; }
        /// <summary>0..1: how strongly the strike limb is in its active, fast part of the swing.</summary>
        public float StrikeTipWeight { get; private set; }
        public Vector3 ChestPosition => chest.position;

        public FighterRig(Transform parent, Hero hero)
        {
            Hero = hero;
            root = parent;
            ownStyle = HeroStyle.For(hero);
            hs = ownStyle;
            moves = StrikeChoreography.Build(hs);
            Texture2D atlas = TurnaroundMesh.Atlas(hero);
            solidMat = CreateBodyMaterial("DuelLit", atlas, false, 0f);
            metalMat = CreateBodyMaterial("DuelLit", atlas, false, 0.45f);
            cutoutMat = CreateBodyMaterial("DuelLitCutout", atlas, true, hero == Hero.MirrorMimic ? 0.25f : 0f);
            shadowMat = new Material(Resources.Load<Shader>("Contact"));
            Color glowColor = hero == Hero.EchoWraith ? new Color(1f, 0.55f, 0.12f) : new Color(0.72f, 0.45f, 1f);
            glowMat = CreateBodyMaterial("DuelLit", null, false, 0f);
            glowMat.SetColor("_BaseColor", glowColor);
            glowMat.SetColor("_EmissionColor", glowColor * 2.2f);
            seed = ((int)hero * 7919 + System.Environment.TickCount % 1000) * 0.6180339f;
            random = new System.Random((int)hero * 131 + System.Environment.TickCount);

            mesh = new TurnaroundMesh(hero);
            hipPivot = ResolveHipPivot();
            h = Mathf.Max(0.5f, hipPivot.y);

            hips = Joint(parent, hero.ToString(), hipPivot);
            shadowDisc = CreateShadowDisc(parent);

            Vector3 torsoPivot = mesh.TryGetPart("Torso", out var torsoPart) ? torsoPart.Pivot : hipPivot + Vector3.up * 0.2f;
            if (torsoPart != null && torsoPart.Mesh != null)
            {
                torsoBounds = torsoPart.Mesh.bounds;
                hasTorsoBounds = true;
            }
            chest = Joint(hips, "Torso", torsoPivot - hipPivot);
            // The torso mesh hangs on its own child so breathing can expand the ribcage without scaling the arms.
            torsoSkin = Joint(chest, "Ribcage", Vector3.zero);
            Attach("Torso", torsoSkin);
            AttachOffset("Collar", chest, torsoPivot);
            AttachOffset("Cowl", chest, torsoPivot);
            cape = AttachOffset("Cape", chest, torsoPivot);
            AttachOffset("PauldronL", chest, torsoPivot);
            AttachOffset("PauldronR", chest, torsoPivot);

            Vector3 headPivot = mesh.TryGetPart("Head", out var headPart) ? headPart.Pivot : torsoPivot + Vector3.up * 0.4f;
            head = Joint(chest, "Head", headPivot - torsoPivot);
            Attach("Head", head);
            braid = AttachOffset("HairTail", head, headPivot);
            headHeight = headPivot.y + 0.1f;
            face = new FaceRig(head, mesh, headPivot, solidMat, cutoutMat, metalMat, glowMat, glowColor, (int)hero * 977 + System.Environment.TickCount);

            skirtL = AttachOffset("SkirtL", hips, hipPivot);
            skirtR = AttachOffset("SkirtR", hips, hipPivot);
            coatBack = AttachOffset("CoatBack", hips, hipPivot);
            wraithBody = AttachOffset("LowerBody", hips, hipPivot);

            for (int i = 0; i < 2; i++)
            {
                BuildArm(i, torsoPivot);
                if (hero != Hero.EchoWraith)
                    BuildLeg(i);
            }
            hasLegs = thighs[0] != null && thighs[1] != null && shins[0] != null && shins[1] != null;

            Vector3 left = arms[0] != null ? arms[0].localPosition : new Vector3(-0.2f, 0.35f, 0f);
            Vector3 right = arms[1] != null ? arms[1].localPosition : new Vector3(0.2f, 0.35f, 0f);
            shoulderCenter = (left + right) * 0.5f;
            float a = 0f;
            int count = 0;
            for (int i = 0; i < 2; i++)
                if (arms[i] != null) { a += upperLength[i] + foreLength[i]; count++; }
            armLength = count > 0 ? a / count : 0.6f;
        }

        private Vector3 ResolveHipPivot()
        {
            if (mesh.TryGetPart("LowerBody", out var wraith))
                return wraith.Pivot;
            if (mesh.TryGetPart("ThighL", out var thL))
                return new Vector3(0f, thL.Pivot.y, 0f);
            return new Vector3(0f, 1.0f, 0f);
        }

        private static Material CreateBodyMaterial(string resourceName, Texture2D atlas, bool cutout, float metallic)
        {
            var template = Resources.Load<Material>(resourceName) ?? Resources.Load<Material>("DuelLit");
            var mat = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (atlas != null) mat.SetTexture("_BaseMap", atlas);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", metallic > 0.1f ? 0.62f : 0.22f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
            if (cutout)
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", 0.42f);
                mat.SetFloat("_Cull", 0f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            return mat;
        }

        private Transform CreateShadowDisc(Transform parent)
        {
            var disc = GameObject.CreatePrimitive(PrimitiveType.Quad);
            disc.name = "Ground contact";
            Object.Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = new Vector3(0f, 0.014f, 0f);
            disc.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var renderer = disc.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = shadowMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return disc.transform;
        }

        private static Transform Joint(Transform parent, string name, Vector3 local)
        {
            var bone = new GameObject(name).transform;
            bone.SetParent(parent, false);
            bone.localPosition = local;
            return bone;
        }

        private void Attach(string partName, Transform bone) =>
            mesh.Attach(bone, partName, solidMat, cutoutMat, metalMat);

        private Transform AttachOffset(string partName, Transform parentBone, Vector3 parentPivot)
        {
            if (!mesh.TryGetPart(partName, out var part))
                return null;
            var child = Joint(parentBone, partName, part.Pivot - parentPivot);
            mesh.Attach(child, partName, solidMat, cutoutMat, metalMat);
            return child;
        }

        private void BuildArm(int index, Vector3 torsoPivot)
        {
            string suffix = index == 0 ? "L" : "R";
            if (!mesh.TryGetPart($"UpperArm{suffix}", out var upper) || !mesh.TryGetPart($"Forearm{suffix}", out var fore))
                return;

            arms[index] = Joint(chest, $"Shoulder{suffix}", upper.Pivot - torsoPivot);
            arms[index].localRotation = Quaternion.Euler(0f, 0f, upper.RestZDeg);
            // The authored rest angle tells how far the arm must hang out to clear the body.
            Vector3 hang = Quaternion.Euler(0f, 0f, upper.RestZDeg) * Vector3.down;
            float side = index == 0 ? -1f : 1f;
            hang.x = side * Mathf.Max(Mathf.Abs(hang.x), 0.1f);
            restHang[index] = hang.normalized;
            Attach($"UpperArm{suffix}", arms[index]);

            upperLength[index] = Mathf.Max(0.12f, Vector3.Distance(fore.Pivot, upper.Pivot));
            forearms[index] = Joint(arms[index], $"Elbow{suffix}", new Vector3(0f, -upperLength[index], 0f));
            forearms[index].localRotation = Quaternion.Euler(0f, 0f, fore.RestZDeg - upper.RestZDeg);
            Attach($"Forearm{suffix}", forearms[index]);
            // The forearm mesh hangs along -Y and includes the hand: the fist sits a little above its lowest vertex.
            float reach = fore.Mesh != null ? -fore.Mesh.bounds.min.y * 0.9f : upperLength[index];
            foreLength[index] = Mathf.Clamp(reach, 0.12f, 0.9f);
        }

        private void BuildLeg(int index)
        {
            string suffix = index == 0 ? "L" : "R";
            if (!mesh.TryGetPart($"Thigh{suffix}", out var thigh) || !mesh.TryGetPart($"Shin{suffix}", out var shin))
                return;

            thighs[index] = Joint(hips, $"Thigh{suffix}", thigh.Pivot - hipPivot);
            thighs[index].localRotation = Quaternion.Euler(0f, 0f, thigh.RestZDeg);
            Attach($"Thigh{suffix}", thighs[index]);

            thighLength[index] = Vector3.Distance(shin.Pivot, thigh.Pivot);
            bool hasFoot = mesh.TryGetPart($"Foot{suffix}", out var foot) && foot.Mesh != null;
            if (hasFoot)
            {
                // Separate foot hinged at the ankle: the leg IK reaches the ankle, the foot rolls heel-to-toe.
                shinLength[index] = Mathf.Clamp(Vector3.Distance(foot.Pivot, shin.Pivot), 0.15f, 1.1f);
                ankleHeight[index] = Mathf.Max(0.02f, foot.Pivot.y);
                Bounds fb = foot.Mesh.bounds;
                heelZ[index] = Mathf.Min(-0.03f, fb.min.z * 0.85f);
                ballZ[index] = Mathf.Max(0.05f, fb.max.z * 0.62f);
            }
            else
            {
                // Legacy mesh: the shin includes the foot, so its lowest vertex is the sole.
                float sole = shin.Mesh != null ? -shin.Mesh.bounds.min.y : shin.Pivot.y;
                shinLength[index] = Mathf.Clamp(sole, 0.2f, 1.2f);
            }
            shins[index] = Joint(thighs[index], $"Knee{suffix}", new Vector3(0f, -thighLength[index], 0f));
            shins[index].localRotation = Quaternion.Euler(0f, 0f, shin.RestZDeg - thigh.RestZDeg);
            Attach($"Shin{suffix}", shins[index]);
            if (hasFoot)
            {
                feet[index] = Joint(shins[index], $"Ankle{suffix}", new Vector3(0f, -shinLength[index], 0f));
                Attach($"Foot{suffix}", feet[index]);
            }
        }

        // ------------------------------------------------------------------ per-frame

        public void Animate(RigFrame frame)
        {
            var state = frame.State;
            float dt = Mathf.Clamp(frame.Dt, 0f, 0.1f);
            time += dt;
            if (Hero == Hero.MirrorMimic && frame.OpponentHero != mimicking && DuelRules.IsHero(frame.OpponentHero))
            {
                mimicking = frame.OpponentHero;
                hs = HeroStyle.Mimic(mimicking);
                moves = StrikeChoreography.Build(hs);
            }

            Locomotion(frame, dt);
            UpdateStrike(frame, dt);
            UpdateReaction(frame, dt);
            if (state.SkillTicks > lastSkill) casting = 1f;
            lastSkill = state.SkillTicks;
            casting = Mathf.Max(0f, casting - dt * 1.7f);
            flinch = Mathf.Max(0f, flinch - dt * 4.2f);
            fall = Mathf.MoveTowards(fall, state.Health == 0 ? 1f : 0f, dt * 2.8f);
            UpdateDodge(frame, dt);

            float gap = new Vector2(frame.Opponent.x, frame.Opponent.z).magnitude;
            float wantGuard = Mathf.Clamp01((4.6f - gap) / 1.6f) * (1 - sprint01) * (1 - airborne);
            guard = Damp(guard, Mathf.Max(wantGuard, state.StunTicks > 0 ? 0.7f : 0f), 6f, dt);

            Integrate(ref landX, ref landV, 0f, 15f, 0.45f, dt);
            Integrate(ref recoil.x, ref recoilV.x, 0f, 16f, 0.32f, dt);
            Integrate(ref recoil.y, ref recoilV.y, 0f, 16f, 0.32f, dt);
            float clothTarget = 16f * speed01 + 12f * sprint01 - Mathf.Clamp(acceleration.z * 1.4f, -18f, 18f)
                + Mathf.Clamp(-verticalSpeed * 4f, -10f, 26f);
            Integrate(ref clothX, ref clothV, clothTarget, 9f, 0.3f, dt);

            var pose = LocomotionPose(frame);
            if (strikeWeight > 0.001f)
                pose = BodyPose.Lerp(pose, strikePose, strikeWeight);
            ApplyReaction(ref pose);
            ApplyCast(ref pose);
            ApplyGlitch(ref pose);
            Quaternion body = Quaternion.identity;
            ApplyDodge(ref pose, ref body);
            ApplyAirTrick(ref pose, ref body);
            float sinceHit = frame.RenderTick - hitStart;
            if (hitStyle == (byte)StrikeStyle.Uppercut && sinceHit >= 0f && sinceHit < hitTotal + 8f)
            {
                // Launched by an uppercut: a full turn while airborne that ends facing forward again.
                float t = Mathf.Clamp01(sinceHit / Mathf.Max(1f, hitTotal));
                body = Quaternion.Euler(0f, 360f * Mathf.SmoothStep(0f, 1f, t) * hitSide, 0f) * body;
            }
            ApplyKnockout(ref pose);
            lastPose = pose;
            hasLastPose = true;

            Apply(pose, body, frame, dt);
            UpdateFace(frame, dt);
        }

        private void UpdateFace(RigFrame frame, float dt)
        {
            if (!face.HasFace)
                return;
            float u = strikeU;
            float effort = strikeWeight * Mathf.Clamp01(1f - Mathf.Abs(u + 0.15f) / 0.65f);
            bool heavyMove = strikeStyle == StrikeStyle.Hammer || strikeStyle == StrikeStyle.Uppercut
                || strikeStyle == StrikeStyle.Sweep || strikeStyle == StrikeStyle.Dive;
            float heavy = heavyMove ? strikeWeight * Mathf.Clamp01(1f - Mathf.Abs(u - 0.05f) / 0.35f) : 0f;
            Vector3 opp = root.TransformPoint(frame.Opponent + Vector3.up * headHeight);
            Vector3 dir = head.InverseTransformDirection(opp - head.position);
            float gap = new Vector2(frame.Opponent.x, frame.Opponent.z).magnitude;
            face.Update(new FaceInput
            {
                Dt = dt,
                Effort = Mathf.Max(effort, casting * 0.6f),
                Heavy = heavy,
                Wince = reaction,
                Hit = frame.Hit,
                HitWeight = frame.HitWeight,
                Knockout = fall,
                Breath = Mathf.Sin(breathPhase),
                Exertion = exertion,
                Gaze = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward,
                HasGaze = gap > 0.3f && gap < 14f && dir.z > 0.2f
            });
        }

        private int Lead => (hs.Southpaw ? 1 : -1) * (Hero == Hero.MirrorMimic ? mirrorFlip : 1);
        private static int LeadIndex(int lead) => lead < 0 ? 0 : 1;
        private static Vector3 Side(Vector3 v, int lead) => new Vector3(v.x * lead, v.y, v.z);
        private static Vector3 Rot(Vector3 v, int lead) => new Vector3(v.x, -lead * v.y, -lead * v.z);
        private float Cadence(float speed) => (1.8f + 0.42f * speed) * hs.Cadence;

        private void Locomotion(RigFrame frame, float dt)
        {
            var state = frame.State;
            Vector3 flat = new Vector3(frame.Velocity.x, 0f, frame.Velocity.z);
            if (!initialised)
            {
                velocity = flat;
                lastHeight = frame.Height;
                initialised = true;
            }

            Vector3 previous = velocity;
            velocity = Vector3.Lerp(velocity, flat, 1f - Mathf.Exp(-18f * dt));
            Vector3 rawAcceleration = dt > 0.0001f ? (velocity - previous) / dt : Vector3.zero;
            acceleration = Vector3.Lerp(acceleration, rawAcceleration, 1f - Mathf.Exp(-10f * dt));

            float speed = velocity.magnitude;
            speed01 = Mathf.Clamp01(speed / DuelRules.MoveSpeed);
            sprint01 = Damp(sprint01, Mathf.Clamp01((speed - DuelRules.MoveSpeed) / (DuelRules.SprintSpeed - DuelRules.MoveSpeed)), 8f, dt);

            if (dt > 0.0001f)
                verticalSpeed = Mathf.Lerp(verticalSpeed, (frame.Height - lastHeight) / dt, 1f - Mathf.Exp(-25f * dt));
            lastHeight = frame.Height;

            bool flying = frame.Height > frame.Floor + 0.03f;
            if (wasAirborne && !flying)
            {
                // Touchdown: compress the pelvis in proportion to the impact speed (heavier heroes sink deeper).
                float impact = Mathf.Clamp(-verticalSpeed, 0f, 16f);
                landV -= (0.09f * impact + 0.25f) * (hs.Power > 1.1f ? 1.3f : 1f);
            }
            wasAirborne = flying;
            airborne = Mathf.MoveTowards(airborne, flying ? 1 : 0, dt * (flying ? 7f : 14f));

            // Cadence rises with speed (steps per second); one gait cycle is two steps.
            float wantGait = Mathf.Clamp01(speed / 0.7f) * (1 - airborne) * (1 - strikeWeight);
            gait = Damp(gait, wantGait, 9f, dt);
            if (!flying)
                gaitPhase = Mathf.Repeat(gaitPhase + Cadence(speed) * 0.5f * dt * Mathf.Max(gait, 0.15f * wantGait), 1f);

            // Turning on the spot: the planted feet keep their world heading, then step around (shuffle).
            float wantShuffle = Mathf.Clamp01((Mathf.Abs(frame.YawRate) - 80f) / 300f) * (1 - gait) * (1 - airborne) * (1 - strikeWeight);
            shuffle = Damp(shuffle, wantShuffle, 10f, dt);
            shufflePhase = Mathf.Repeat(shufflePhase + dt * 3.2f * Mathf.Max(shuffle, 0.02f), 1f);
            for (int i = 0; i < 2; i++)
            {
                bool lifted = ShuffleLift(i) > 0.004f || gait > 0.3f;
                if (lifted) footYaw[i] = Damp(footYaw[i], 0f, 18f, dt);
                else footYaw[i] = Mathf.Clamp(footYaw[i] - frame.YawRate * dt, -35f, 35f);
                footYaw[i] = Damp(footYaw[i], 0f, 1.5f, dt);
            }

            bank = Damp(bank, Mathf.Clamp(-frame.YawRate * 0.045f * (0.3f + speed01), -14f, 14f), 8f, dt);

            float airTime = (DuelRules.DoubleJumpSpeed - state.VerticalSpeed) / DuelRules.Gravity;
            if (state.Jumps == 2)
                spin = Mathf.Max(spin, Mathf.SmoothStep(0, 1, airTime / 0.6f));
            else if (spin > 0f)
            {
                // Finish an interrupted flip forward (never unwind it), then reset.
                spin = Mathf.MoveTowards(spin, 1f, dt * 4f);
                if (spin >= 1f) spin = 0f;
            }
            tuck = Mathf.Sin(spin * Mathf.PI);

            Integrate(ref lean, ref leanV, Mathf.Clamp(acceleration.z * 0.9f, -12f, 12f), 9f, 0.42f, dt);
            Integrate(ref roll, ref rollV, Mathf.Clamp(-acceleration.x * 0.8f, -10f, 10f), 9f, 0.5f, dt);
            // Exertion builds with sprinting and strikes and fades at rest: faster, deeper breathing.
            exertion = Mathf.Clamp01(exertion + dt * (0.1f * sprint01 + 0.3f * strikeWeight - 0.07f));
            breathPhase = Mathf.Repeat(breathPhase + dt * (hs.Breath > 1.2f ? 1.9f : 2.4f) * (1f + 0.9f * exertion), 2f * Mathf.PI);
            if (time > nextWeightShift)
            {
                weightTarget = Rand(-1f, 1f);
                nextWeightShift = time + Rand(2.5f, 6.5f) / Mathf.Max(0.5f, hs.SwayRate + 0.3f);
            }
            Integrate(ref weightShift, ref weightShiftV, weightTarget * (1f - gait), 3.2f, 0.75f, dt);
            if (time > nextFidget)
            {
                fidgetStart = time;
                fidgetKind = random.Next(3);
                nextFidget = time + Rand(7f, 15f);
            }
            stumble = Mathf.Min(1f, stumble + dt * 2.2f);
        }

        private float Rand(float a, float b) => a + (b - a) * (float)random.NextDouble();

        /// <summary>Occasional idle fidgets: a neck roll, shaking out and re-gripping the guard, a shoulder roll.</summary>
        private void ApplyFidget(ref BodyPose p, float still)
        {
            const float duration = 1.5f;
            float t = time - fidgetStart;
            if (t < 0f || t > duration)
                return;
            float e = Mathf.Sin(t / duration * Mathf.PI) * still * (1f - strikeWeight) * (1f - reaction);
            if (e <= 0.001f)
                return;
            float w = t / duration * 2f * Mathf.PI;
            switch ((fidgetKind + (int)Hero) % 3)
            {
                case 0:
                    p.Head += new Vector3(5f * Mathf.Sin(w), 8f * Mathf.Sin(w * 0.5f), 14f * Mathf.Sin(w)) * e;
                    break;
                case 1:
                    for (int i = 0; i < 2; i++)
                        p.SetHand(i, p.Hand(i) + new Vector3(0f, -0.16f + 0.03f * Mathf.Sin(t * 28f + i), -0.06f) * (armLength * e));
                    p.Chest += new Vector3(4f, 0f, 0f) * e;
                    break;
                default:
                    p.Chest += new Vector3(-6f * Mathf.Sin(w), 0f, 4f * Mathf.Cos(w)) * e;
                    p.Hip += new Vector3(0f, 0.012f * h * Mathf.Sin(w), 0f) * e;
                    break;
            }
        }

        private float ShuffleLift(int i) =>
            Mathf.Max(0f, Mathf.Sin((shufflePhase + (i == 0 ? 0f : 0.5f)) * 2f * Mathf.PI)) * 0.07f * h * shuffle;

        // ------------------------------------------------------------------ strike layer

        private void UpdateStrike(RigFrame frame, float dt)
        {
            var state = frame.State;
            if (state.Cue == AttackCue.Strike)
            {
                float contact = frame.SnapshotTick + state.CueTicks;
                if (!strikeLive || Mathf.Abs(contact - strikeContact) > 0.5f || state.Style != strikeStyle)
                    BeginStrike(state, contact);
            }
            else if (strikeLive && strikeContact > frame.SnapshotTick + 0.5f)
            {
                // The windup was interrupted by a hit: abandon the swing and let it fade.
                EndStrike();
            }

            var move = moves[(int)strikeStyle];
            if (strikeLive)
            {
                float windup = Mathf.Max(1f, StrikeBook.Profile(strikeStyle).Windup);
                float start = strikeContact - windup;
                if (frame.RenderTick < start)
                {
                    // The snapshot runs ahead of the render clock: until the new swing is due, keep showing the
                    // previous swing (chains) or plain locomotion, and keep capturing the pose to blend from.
                    if (prevLive)
                    {
                        strikePose = SampleStrike(prevStyle, prevContact, prevLead, prevTravel, frame.RenderTick, out float u, out strikeWeight);
                        strikeU = u;
                    }
                    else
                        strikeWeight = Mathf.MoveTowards(strikeWeight, 0f, dt * 8f);
                    if (hasLastPose) strikeFrom = lastPose;
                    StrikeTipWeight = 0f;
                }
                else
                {
                    prevLive = false;
                    if (strikeU > -1f && strikeU < 1f)
                        strikeTravel = Mathf.Clamp(strikeTravel + frame.Velocity.z * dt, -0.3f, 0.9f);
                    strikePose = SampleStrike(strikeStyle, strikeContact, strikeLead, strikeTravel, frame.RenderTick, out strikeU, out strikeWeight);
                    float blendIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((frame.RenderTick - start) / (windup * 0.4f)));
                    if (blendIn < 1f)
                        strikePose = BodyPose.Lerp(strikeFrom, strikePose, blendIn);
                    float u = strikeU;
                    float envelope = u < -0.4f ? 0f : u < -0.1f ? (u + 0.4f) / 0.3f : u < 0.12f ? 1f : u < 0.38f ? 1f - (u - 0.12f) / 0.26f : 0f;
                    StrikeTipWeight = envelope * strikeWeight;
                    if (strikeU >= 1f) EndStrike();
                }
            }
            else
            {
                strikeWeight = Mathf.MoveTowards(strikeWeight, 0f, dt * 8f);
                strikeU = Mathf.Max(strikeU, 1f);
                StrikeTipWeight = 0f;
            }

            // Strike target: the opponent's head, chest or shins depending on the move; straight ahead if far away.
            Vector3 opp = frame.Opponent;
            float gap = new Vector2(opp.x, opp.z).magnitude;
            float aimHeight = headHeight * move.Height;
            aimPoint = gap < 4f && opp.z > 0.1f && Mathf.Abs(Mathf.Atan2(opp.x, opp.z)) < 1.2f
                ? new Vector3(opp.x, opp.y + aimHeight, opp.z)
                : new Vector3(0f, aimHeight - (move.Aerial ? frame.Height - frame.Floor : 0f), 1.6f);
        }

        /// <summary>Samples a move at the render clock: u runs -1..0 through the windup and 0..1 through recovery.</summary>
        private BodyPose SampleStrike(StrikeStyle style, float contact, int lead, float travel, float renderTick, out float u, out float weight)
        {
            var move = moves[(int)style];
            var profile = StrikeBook.Profile(style);
            float windup = Mathf.Max(1f, profile.Windup);
            float recovery = Mathf.Max(1f, profile.Cycle - profile.Windup);
            float elapsed = renderTick - contact;
            u = elapsed < 0f ? elapsed / windup : elapsed / recovery;
            // Blend back to locomotion through the last 30% of recovery (the keys are back in guard by then).
            weight = u > 0.7f ? 1f - Mathf.SmoothStep(0f, 1f, (u - 0.7f) / 0.3f) : 1f;
            // Kinetic chain: hips lead, the chest follows, the arms arrive last and the head trails (follow-through).
            var key = move.Sample(Mathf.Min(u, 1f), hs.Snap);
            var hipKey = move.Sample(Mathf.Min(u + 0.09f, 1f), hs.Snap);
            var chestKey = move.Sample(Mathf.Min(u + 0.04f, 1f), hs.Snap);
            var headKey = move.Sample(Mathf.Min(u - 0.06f, 1f), hs.Snap);
            key.Hip = hipKey.Hip;
            key.HipRot = hipKey.HipRot;
            key.Chest = chestKey.Chest;
            key.Head = headKey.Head;
            return Resolve(key, lead, travel, move.Aerial);
        }

        private void BeginStrike(FighterSnapshot state, float contact)
        {
            // A chain step arriving while the previous swing is still on screen: keep that one until the new one is due.
            prevLive = strikeLive && strikeU < 1f;
            prevStyle = strikeStyle;
            prevContact = strikeContact;
            prevLead = strikeLead;
            prevTravel = strikeTravel;

            int lead = Lead;
            if (Hero == Hero.MirrorMimic && state.Chain <= 1 && state.Style != StrikeStyle.Dive)
                lead = -lead;   // the mimic switches stance at the start of every combo
            strikeFrom = hasLastPose ? lastPose : LocomotionPoseCached();
            strikeLive = true;
            strikeStyle = state.Style;
            strikeContact = contact;
            strikeTravel = 0f;
            strikeLead = lead;
            strikeU = -1f;
        }

        private void EndStrike()
        {
            strikeLive = false;
            prevLive = false;
            if (Hero == Hero.MirrorMimic)
                mirrorFlip = strikeLead * (hs.Southpaw ? 1 : -1);
        }

        private BodyPose LocomotionPoseCached() => Resolve(moves[0].Keys[0], Lead, 0f, false);

        /// <summary>Turns a lead-relative key into an absolute body pose on this rig.</summary>
        private BodyPose Resolve(in Key k, int lead, float travel, bool aerial)
        {
            var p = new BodyPose();
            int li = LeadIndex(lead), ri = 1 - li;
            float hipBase = hs.Floats ? h + 0.08f : h * (1f - 0.03f - hs.Crouch);
            Vector3 hipDelta = Side(k.Hip, lead) * h;
            if (hs.Floats) hipDelta.y *= 0.3f;
            p.Hip = new Vector3(hipPivot.x, hipBase, hipPivot.z) + hipDelta;
            p.HipRot = new Vector3(0f, -lead * hs.Blade, 0f) + Rot(k.HipRot, lead);
            p.Chest = new Vector3(hs.Hunch, lead * hs.Blade * 0.55f, 0f) + Rot(k.Chest, lead);
            p.Head = Rot(k.Head, lead);

            p.SetHand(li, shoulderCenter + Side(k.LeadHand, lead) * armLength);
            p.SetHand(ri, shoulderCenter + Side(k.RearHand, lead) * armLength);
            p.SetElbow(li, Side(k.LeadElbow, lead));
            p.SetElbow(ri, Side(k.RearElbow, lead));
            p.SetAim(li, k.LeadAim);
            p.SetAim(ri, k.RearAim);
            if (hs.Flow > 0f)
            {
                // Flourish: the free hand traces an arc through the strike.
                float arc = Mathf.Sin(Mathf.Clamp01((k.T + 0.6f) / 1.4f) * Mathf.PI) * hs.Flow;
                int free = k.LeadAim >= k.RearAim ? ri : li;
                p.SetHand(free, p.Hand(free) + new Vector3(lead * (free == li ? 1 : -1) * 0.12f, 0.16f, -0.08f) * arc * armLength);
            }

            FootFrom(ref p, li, lead, k.LeadFoot, k.LeadSettle, travel);
            FootFrom(ref p, ri, lead, k.RearFoot, k.RearSettle, travel);
            float air = aerial ? airborne : 1f;
            p.SetFree(li, k.LeadFree * air);
            p.SetFree(ri, k.RearFree * air);
            p.SetKick(li, JointOf(li) + Side(k.LeadKick, lead) * h);
            p.SetKick(ri, JointOf(ri) + Side(k.RearKick, lead) * h);
            p.SetKnee(li, Side(k.LeadKnee, lead));
            p.SetKnee(ri, Side(k.RearKnee, lead));
            p.KickAim = k.KickAim;
            return p;
        }

        private void FootFrom(ref BodyPose p, int i, int lead, Vector3 offset, float settle, float travel)
        {
            // A planted foot stays where the strike began while the body lunges; it catches up (with a small
            // lifted step) as the key's settle value reaches 1.
            Vector3 foot = StanceFoot(i, lead, 1f) + Side(offset, lead) * h;
            foot.z -= travel * (1f - settle);
            foot.y += 0.07f * h * Mathf.Sin(settle * Mathf.PI) * Mathf.Clamp01(Mathf.Abs(travel) / 0.15f);
            p.SetFoot(i, foot);
        }

        private Vector3 JointOf(int i) => thighs[i] != null ? thighs[i].localPosition : new Vector3(i == 0 ? -0.1f : 0.1f, 0f, 0f);

        private Vector3 StanceFoot(int i, int lead, float fight)
        {
            float side = i == 0 ? -1f : 1f;
            bool isLead = i == LeadIndex(lead);
            float width = Mathf.Abs(JointOf(i).x);
            Vector3 relaxed = new Vector3(side * (width + 0.02f), 0f, isLead ? 0.03f : -0.03f);
            Vector3 stance = new Vector3(side * (width * hs.StanceWidth + 0.05f), 0f,
                isLead ? hs.StanceDepth * h : -hs.StanceDepth * 0.85f * h);
            return Vector3.Lerp(relaxed, stance, fight);
        }

        // ------------------------------------------------------------------ locomotion pose

        private BodyPose LocomotionPose(RigFrame frame)
        {
            var state = frame.State;
            int lead = Lead;
            var p = new BodyPose();
            float breath = Mathf.Sin(breathPhase);
            float run = speed01 * gait;
            float swingL = Mathf.Cos(gaitPhase * 2f * Mathf.PI) * gait;   // +1 when the left foot is forward
            float still = (1f - gait) * (1f - airborne);

            // Lean into acceleration through an under-damped spring: starts tip forward, stops rock back and settle.
            float leanPitch = lean + 3f * run + 7f * sprint01;
            float leanRoll = roll + bank;
            float pelvisTwist = 9f * swingL * (0.4f + 0.6f * speed01);
            float blade = -lead * hs.Blade * guard * (1f - gait);

            // Idle rhythm: bounce on the knees, side-to-side weight shift (figure-eight for swaying styles).
            float bounce = hs.Bounce * h * (0.5f - 0.5f * Mathf.Cos(time * 2f * Mathf.PI * hs.BounceRate)) * still;
            float swayPhase = time * 2f * Mathf.PI * hs.SwayRate;
            Vector3 sway = new Vector3(Mathf.Sin(swayPhase), 0f, 0.4f * Mathf.Sin(2f * swayPhase)) * (hs.Sway * h * still);
            // Organic noise so no two idles loop identically, plus slow weight transfers from leg to leg.
            float n1 = Mathf.PerlinNoise(seed, time * 0.35f) - 0.5f, n2 = Mathf.PerlinNoise(seed + 17.3f, time * 0.5f) - 0.5f;
            sway += new Vector3(n1 * 0.02f * h, 0f, n2 * 0.012f * h) * still + new Vector3(weightShift * 0.028f * h, 0f, 0f) * still;

            float hipY;
            if (hasLegs)
            {
                float compressMax = 0f;
                for (int i = 0; i < 2; i++)
                {
                    p.SetFoot(i, FootTarget(i, lead, out float compress));
                    compressMax = Mathf.Max(compressMax, compress);
                }
                float bob = (0.012f + 0.03f * speed01 + 0.025f * sprint01) * compressMax * gait;
                hipY = h * (1f - 0.03f - hs.Crouch * guard) - bob - bounce + landX;
            }
            else
            {
                hipY = h + 0.08f + Mathf.Sin(time * 2f * Mathf.PI * hs.BounceRate) * hs.Bounce * h + landX * 0.5f;
            }
            // Walking: the pelvis drops on the swing side and shifts over the stance foot.
            float support = (stanceAmt[1] - stanceAmt[0]) * gait;
            float walkish = 1f - 0.6f * sprint01;
            sway.x += support * 0.022f * h * walkish;
            p.Hip = new Vector3(hipPivot.x, hipY, hipPivot.z) + sway;
            p.HipRot = new Vector3(leanPitch * 0.6f, pelvisTwist + blade, leanRoll * 0.6f - sway.x * 60f + support * 5f * walkish);

            float weave = hs.Weave * Mathf.Sin(time * 1.7f + 2f * n1) * guard * still;
            p.Chest = new Vector3(leanPitch * 0.5f + hs.Hunch * guard + breath * 1.5f * hs.Breath * (1f + exertion),
                -1.6f * pelvisTwist - blade * 0.55f, leanRoll * 0.4f + weave + sway.x * 40f - support * 3.5f * walkish + n2 * 2.5f * still);
            float tilt = hs.HeadTilt * (0.6f + 0.4f * Mathf.Sin(time * 0.5f));
            // The head stays level against the pelvis roll and chest sway (eyes on the horizon).
            p.Head = new Vector3(breath * 2f * hs.Breath - 4f * speed01 - leanPitch * 0.3f, n1 * 6f * still,
                tilt - weave * 1.4f - support * 2f * walkish - n2 * 2f * still);
            ApplyFidget(ref p, still);

            // Arms: run swing (pumping at chest height when sprinting) blended into the hero's guard.
            int li = LeadIndex(lead);
            float g = guard * (1f - 0.6f * sprint01);
            // Arms swing a little behind the legs (shoulder drives, forearm trails).
            float swingArm = Mathf.Cos((gaitPhase - 0.06f) * 2f * Mathf.PI) * gait;
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                Vector3 shoulder = arms[i] != null ? arms[i].localPosition : shoulderCenter;
                float armFwd = -(i == 0 ? swingArm : -swingArm);
                Vector3 swing = shoulder + restHang[i] * ((0.95f - 0.34f * sprint01 - 0.1f * speed01) * armLength)
                    + new Vector3(side * 0.04f * sprint01, 0.012f * breath,
                        armFwd * (0.14f + 0.24f * speed01 + 0.22f * sprint01) + 0.06f + 0.12f * sprint01) * armLength;
                Vector3 guardHand = shoulderCenter + Side(i == li ? hs.LeadGuard : hs.RearGuard, lead) * armLength
                    + new Vector3(0f, 0.012f * breath, 0f);
                // Arms flung up on take-off, spread for balance while falling.
                float rise = Mathf.Clamp01(state.VerticalSpeed / 5f);
                Vector3 airHand = shoulder + Vector3.Lerp(new Vector3(side * 0.72f, 0.05f, 0.14f), new Vector3(side * 0.3f, 0.35f, 0.4f), rise) * armLength;
                Vector3 hand = Vector3.Lerp(Vector3.Lerp(swing, guardHand, g), airHand, airborne * (1f - 0.6f * guard));
                hand.y -= landX * 0.4f;
                p.SetHand(i, hand);
                p.SetElbow(i, Vector3.Slerp(new Vector3(side * 0.25f, -0.4f, -1f).normalized,
                    new Vector3(side * 0.45f, -1f, -0.25f).normalized, g));
            }

            // Legs: free (hip-space) targets while airborne: knee drive on the way up, tuck at the apex, reach on the way down.
            if (hasLegs)
            {
                float vs = state.VerticalSpeed;
                float rise = Mathf.Clamp01(vs / 5f), drop = Mathf.Clamp01(-vs / 6f);
                for (int i = 0; i < 2; i++)
                {
                    bool isLead = i == li;
                    float out_ = isLead ? 0.07f : -0.07f;
                    Vector3 apex = new Vector3(out_, -0.5f, isLead ? 0.32f : 0.2f);
                    Vector3 up = isLead ? new Vector3(out_, -0.5f, 0.38f) : new Vector3(out_, -0.84f, -0.18f);
                    Vector3 down = isLead ? new Vector3(out_, -0.85f, 0.14f) : new Vector3(out_, -0.8f, -0.06f);
                    Vector3 air = Vector3.Lerp(Vector3.Lerp(apex, up, rise), down, drop);
                    p.SetKick(i, JointOf(i) + Side(air, lead) * h);
                    p.SetKnee(i, new Vector3(0f, 0.3f, 1f).normalized);
                    p.SetFree(i, airborne);
                }
            }
            return p;
        }

        /// <summary>
        /// Where a foot should be in avatar space. Stance feet slide back at exactly body speed (planted);
        /// swing feet arc forward. Walking direction comes from velocity, so strafing and backpedalling work.
        /// </summary>
        private Vector3 FootTarget(int i, int lead, out float compression)
        {
            float speed = velocity.magnitude;
            Vector3 direction = speed > 0.05f ? velocity / speed : Vector3.forward;
            float cycle = 2f * speed / Cadence(speed);
            float duty = Mathf.Lerp(0.62f, 0.34f, Mathf.Clamp01(speed / DuelRules.SprintSpeed));
            float reach = duty * cycle * 0.5f;
            float liftHeight = 0.07f + 0.1f * speed01 + 0.08f * sprint01;

            float phase = Mathf.Repeat(gaitPhase + (i == 0 ? 0f : 0.5f), 1f);
            float along, lift = 0f, pitch;
            // Heel strike (toes up) -> flat -> heel peel and toe-off; sprinting lands on the forefoot.
            float heelStrike = Mathf.Lerp(16f, 3f, sprint01);
            float toeOff = 24f + 16f * sprint01;
            if (phase < duty)
            {
                float s = phase / duty;
                along = reach * (1f - 2f * s);
                compression = Mathf.Sin(s * Mathf.PI);
                pitch = heelStrike * (1f - Mathf.SmoothStep(0f, 0.22f, s)) - toeOff * Mathf.SmoothStep(0.55f, 1f, s);
                stanceAmt[i] = Mathf.Sin(Mathf.Clamp01(s * 1.3f) * Mathf.PI * 0.5f) * (1f - Mathf.SmoothStep(0.8f, 1f, s));
            }
            else
            {
                float s = (phase - duty) / (1f - duty);
                // Swing: the foot trails behind the knee (late), then swings through fast and reaches out.
                float swing = Mathf.SmoothStep(0f, 1f, s);
                swing = swing * swing * (3f - 2f * swing);
                along = -reach + 2f * reach * swing;
                lift = liftHeight * Mathf.Sin(Mathf.Pow(s, 0.8f) * Mathf.PI);
                compression = 0f;
                pitch = -toeOff * (1f - Mathf.SmoothStep(0f, 0.4f, s)) + (heelStrike + 4f) * Mathf.SmoothStep(0.55f, 1f, s);
                stanceAmt[i] = 0f;
            }
            footPitch[i] = pitch * gait;

            Vector3 stance = StanceFoot(i, lead, guard);
            Vector3 runBase = new Vector3((i == 0 ? -1f : 1f) * Mathf.Abs(JointOf(i).x) * Mathf.Lerp(0.9f, 0.55f, speed01), 0f, 0f);
            Vector3 basePos = Vector3.Lerp(stance, runBase, gait);
            basePos = Quaternion.Euler(0f, footYaw[i], 0f) * basePos;
            return basePos + direction * (along * gait) + Vector3.up * (lift * gait + ShuffleLift(i));
        }

        // ------------------------------------------------------------------ reactions, casts, dodges

        private void UpdateReaction(RigFrame frame, float dt)
        {
            var state = frame.State;
            if (frame.Hit)
            {
                hitStyle = state.HitStyle;
                hitStart = frame.RenderTick;
                hitTotal = hitStyle < 7 ? StrikeBook.Reaction((StrikeStyle)hitStyle).Stun : 10f;
                hitSide = frame.HitFrom.x >= 0f ? 1f : -1f;
                flinch = 1f;
                float strength = 260f + 420f * frame.HitWeight;
                // Recoil away from the attacker: pitch back when struck from the front, roll away from the side.
                recoilV.x += -frame.HitFrom.z * strength;
                recoilV.y += frame.HitFrom.x * strength;
                landV -= 0.25f * frame.HitWeight;
                // Whiplash: the head and chest springs get an impulse away from the blow.
                chestLagV += new Vector3(-frame.HitFrom.z, 0f, frame.HitFrom.x) * (120f + 260f * frame.HitWeight);
                headLagV += new Vector3(-frame.HitFrom.z, -frame.HitFrom.x * 0.6f, frame.HitFrom.x) * (220f + 420f * frame.HitWeight);
                if (frame.HitWeight > 0.3f && !state.Dodging)
                {
                    stumble = 0f;
                    stumbleDir = -frame.HitFrom;
                    stumbleAmp = 0.06f + 0.12f * frame.HitWeight;
                }
            }
            float t = frame.RenderTick - hitStart;
            float hold = hitStyle == (byte)StrikeStyle.Sweep ? 0.65f : 0.4f;
            float w;
            if (t < 0f || t > hitTotal + 8f) w = 0f;
            else if (t < 2.5f) w = 1f - (1f - t / 2.5f) * (1f - t / 2.5f);
            else if (t < hitTotal * hold) w = 1f;
            else w = 1f - Mathf.SmoothStep(0f, 1f, (t - hitTotal * hold) / (hitTotal * (1f - hold) + 8f));
            reaction = w * (1f - strikeWeight * 0.8f);
        }

        private void ApplyReaction(ref BodyPose p)
        {
            if (stumble < 1f && hasLegs && airborne < 0.5f)
            {
                // Stumble steps: the body is shoved away, the feet lag behind and step to catch it, back foot first.
                float a = stumbleAmp * h;
                int first = Vector3.Dot(p.Foot0 - p.Foot1, stumbleDir) > 0f ? 0 : 1;
                for (int k = 0; k < 2; k++)
                {
                    int i = k == 0 ? first : 1 - first;
                    float st = Mathf.Clamp01((stumble - 0.3f * k) / 0.6f);
                    float lag = Mathf.Sin(st * Mathf.PI) * (k == 0 ? 1.1f : 0.7f);
                    float lift = st > 0.35f ? Mathf.Sin((st - 0.35f) / 0.65f * Mathf.PI) * 0.06f * h : 0f;
                    p.SetFoot(i, p.Foot(i) - stumbleDir * (a * lag) + Vector3.up * lift);
                }
                float bodyLean = Mathf.Sin(Mathf.Clamp01(stumble) * Mathf.PI);
                p.HipRot += new Vector3(-stumbleDir.z * 8f, 0f, stumbleDir.x * 8f) * bodyLean * stumbleAmp * 6f;
            }
            float w = reaction;
            if (w <= 0.001f)
                return;
            float s = hitSide;   // +1: the attacker is on our right; we turn and tilt away to the left
            switch (hitStyle)
            {
                case (byte)StrikeStyle.Jab:
                    // Head snaps back and away.
                    p.Head += new Vector3(-26f, -s * 14f, s * 10f) * w;
                    p.Chest += new Vector3(-9f, -s * 6f, s * 4f) * w;
                    p.Hip += new Vector3(0f, -0.01f, -0.03f) * (h * w);
                    break;
                case (byte)StrikeStyle.Cross:
                    // Body blow: doubled over, hips back, hands clutching the stomach.
                    p.Chest += new Vector3(32f, -s * 6f, 0f) * w;
                    p.Head += new Vector3(14f, 0f, 0f) * w;
                    p.HipRot += new Vector3(-10f, 0f, 0f) * w;
                    p.Hip += new Vector3(0f, -0.08f, -0.08f) * (h * w);
                    HandsTo(ref p, new Vector3(0.12f, -0.42f, 0.34f), 0.8f * w, inward: true);
                    StepBack(ref p, 0.05f * w);
                    break;
                case (byte)StrikeStyle.Roundhouse:
                    // Twisted sideways, a stagger step away from the kick.
                    p.Chest += new Vector3(-4f, -s * 36f, s * 16f) * w;
                    p.HipRot += new Vector3(0f, -s * 18f, s * 6f) * w;
                    p.Head += new Vector3(-10f, -s * 28f, s * 16f) * w;
                    p.Hip += new Vector3(-s * 0.05f, -0.04f, 0f) * (h * w);
                    p.SetFoot(s > 0 ? 0 : 1, p.Foot(s > 0 ? 0 : 1) + new Vector3(-s * 0.08f, 0.05f * Mathf.Sin(w * Mathf.PI), 0f) * h * w);
                    break;
                case (byte)StrikeStyle.Hammer:
                case (byte)StrikeStyle.Dive:
                    // Crushed: knees buckle, head down, forearms up over the head.
                    float depth = hitStyle == (byte)StrikeStyle.Dive ? 0.3f : 0.24f;
                    p.Hip += new Vector3(0f, -depth, -0.02f) * (h * w);
                    p.Chest += new Vector3(26f, 0f, 0f) * w;
                    p.Head += new Vector3(22f, 0f, 0f) * w;
                    HandsTo(ref p, new Vector3(0.16f, 0.62f, 0.32f), 0.85f * w, inward: false);
                    break;
                case (byte)StrikeStyle.Uppercut:
                    // Launched: arched back, arms flung out, legs dangling (the spin is added to the body rotation).
                    p.Chest += new Vector3(-34f, 0f, 0f) * w;
                    p.Head += new Vector3(-32f, 0f, 0f) * w;
                    p.HipRot += new Vector3(-18f, 0f, 0f) * w;
                    HandsTo(ref p, new Vector3(0.8f, 0.35f, -0.1f), w, inward: false);
                    DangleLegs(ref p, new Vector3(0.1f, -0.9f, -0.12f), w * airborne);
                    break;
                case (byte)StrikeStyle.Sweep:
                    // Tripped: legs out from under, dropped onto the seat, hands behind, then up again.
                    p.Hip += new Vector3(0f, -0.5f, -0.12f) * (h * w);
                    p.HipRot += new Vector3(-38f, 0f, s * 6f) * w;
                    p.Chest += new Vector3(20f, 0f, 0f) * w;
                    p.Head += new Vector3(22f, 0f, 0f) * w;
                    HandsTo(ref p, new Vector3(0.45f, -0.95f, -0.35f), 0.9f * w, inward: false);
                    DangleLegs(ref p, new Vector3(0.1f, -0.55f, 0.62f), w);
                    break;
                default:
                    // Spell hit: a sharp flinch.
                    p.Chest += new Vector3(-14f, -s * 8f, s * 8f) * w;
                    p.Head += new Vector3(-12f, 0f, 0f) * w;
                    p.Hip += new Vector3(0f, -0.04f, -0.04f) * (h * w);
                    HandsTo(ref p, new Vector3(0.25f, 0.35f, 0.35f), 0.5f * w, inward: false);
                    break;
            }
        }

        /// <summary>Moves both hands toward a symmetric chest-space target (x = outward distance).</summary>
        private void HandsTo(ref BodyPose p, Vector3 target, float weight, bool inward)
        {
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                Vector3 t = shoulderCenter + new Vector3(side * target.x, target.y, target.z) * armLength;
                p.SetHand(i, Vector3.Lerp(p.Hand(i), t, weight));
                p.SetAim(i, p.Aim(i) * (1f - weight));
                if (!inward)
                    p.SetElbow(i, Vector3.Slerp(p.Elbow(i), new Vector3(side, -0.3f, 0f).normalized, weight));
            }
        }

        private void DangleLegs(ref BodyPose p, Vector3 target, float weight)
        {
            if (!hasLegs) return;
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                p.SetKick(i, Vector3.Lerp(p.Kick(i), JointOf(i) + new Vector3(side * target.x, target.y, target.z) * h, weight));
                p.SetKnee(i, Vector3.Slerp(p.Knee(i), new Vector3(0f, 0.4f, 1f).normalized, weight));
                p.SetFree(i, Mathf.Max(p.Free(i), weight));
            }
        }

        private void StepBack(ref BodyPose p, float amount)
        {
            for (int i = 0; i < 2; i++)
                p.SetFoot(i, p.Foot(i) - new Vector3(0f, 0f, amount * h));
        }

        private void ApplyCast(ref BodyPose p)
        {
            float spell = Mathf.Sin(casting * Mathf.PI);
            if (spell <= 0.001f)
                return;
            int lead = Lead, li = LeadIndex(lead);
            Vector3 a, b;   // lead / rear hand, lead-relative, A units from the shoulder centre
            switch (Hero)
            {
                case Hero.Gravity: a = new Vector3(0.22f, 0.95f, 0.3f); b = new Vector3(-0.22f, 0.95f, 0.3f); break;
                case Hero.Malik: a = new Vector3(0.05f, 0.15f, 1f); b = new Vector3(-0.1f, 0.3f, 0.3f); break;
                case Hero.Noura: a = new Vector3(0.22f, -0.1f, 0.9f); b = new Vector3(-0.22f, -0.1f, 0.9f); break;
                case Hero.Layla: a = new Vector3(0.45f, -0.4f, -0.4f); b = new Vector3(-0.45f, -0.4f, -0.4f); break;
                case Hero.EchoWraith: a = new Vector3(0.9f, 0.3f, 0.3f); b = new Vector3(-0.9f, 0.3f, 0.3f); break;
                default: a = new Vector3(-0.15f, 0.32f, 0.42f); b = new Vector3(0.15f, 0.3f, 0.4f); break;
            }
            p.SetHand(li, Vector3.Lerp(p.Hand(li), shoulderCenter + Side(a, lead) * armLength, spell));
            p.SetHand(1 - li, Vector3.Lerp(p.Hand(1 - li), shoulderCenter + Side(b, lead) * armLength, spell));
            p.Chest += new Vector3(Hero == Hero.Gravity ? -14f : -6f, 0f, 0f) * spell;
            if (Hero == Hero.Layla) p.Chest += new Vector3(24f, 0f, 0f) * spell;
        }

        private void ApplyGlitch(ref BodyPose p)
        {
            if (hs.Glitch <= 0f)
                return;
            int step = Mathf.FloorToInt(time * 9f);
            uint hash = (uint)step * 2654435761u;
            if ((hash >> 28) % 5 != 0)
                return;
            float a = ((hash >> 8) & 255) / 127.5f - 1f, b = ((hash >> 16) & 255) / 127.5f - 1f;
            p.Chest += new Vector3(0f, 6f * a, 3f * b) * hs.Glitch;
            p.Head += new Vector3(4f * b, 0f, 8f * a) * hs.Glitch;
            p.Hip += new Vector3(0.015f * a, 0f, 0f) * hs.Glitch;
        }

        private void UpdateDodge(RigFrame frame, float dt)
        {
            var state = frame.State;
            if (state.Dodging && state.Cue != AttackCue.Shadow)
            {
                float end = frame.SnapshotTick + state.DodgeTicks;
                float progress = 1f - (end - frame.RenderTick) / DuelRules.DodgeTicks;
                if (dodge < 0.05f && frame.Velocity.sqrMagnitude > 1f)
                    dodgeDir = new Vector3(frame.Velocity.x, 0f, frame.Velocity.z).normalized;
                dodgeProgress = Mathf.Clamp01(progress);
                dodge = Mathf.MoveTowards(dodge, 1f, dt * 30f);
            }
            else
            {
                dodgeProgress = Mathf.MoveTowards(dodgeProgress, 1f, dt * 6f);
                dodge = Mathf.MoveTowards(dodge, 0f, dt * 9f);
            }
        }

        private void ApplyDodge(ref BodyPose p, ref Quaternion body)
        {
            if (dodge <= 0.001f)
                return;
            float w = dodge;
            float s = Mathf.SmoothStep(0f, 1f, dodgeProgress);
            Vector3 dir = dodgeDir;
            switch (hs.Dodge)
            {
                case DodgeForm.Roll:
                {
                    // Tucked combat roll along the dodge direction.
                    Vector3 axis = Vector3.Cross(Vector3.up, dir);
                    if (axis.sqrMagnitude < 0.01f) axis = Vector3.right;
                    body = Quaternion.AngleAxis(360f * s, axis.normalized) * body;
                    p.Hip.y = Mathf.Lerp(p.Hip.y, 0.42f * h, w);
                    p.Chest += new Vector3(35f, 0f, 0f) * w;
                    p.Head += new Vector3(25f, 0f, 0f) * w;
                    Tuck(ref p, w);
                    break;
                }
                case DodgeForm.Pirouette:
                    // Graceful spin out of the line, arms drawn in.
                    body = Quaternion.Euler(0f, 360f * s * (dir.x >= 0f ? -1f : 1f), 0f) * body;
                    p.Hip.y -= 0.06f * h * w;
                    p.HipRot += new Vector3(12f * dir.z, 0f, -12f * dir.x) * w;
                    HandsTo(ref p, new Vector3(0.12f, 0.15f, 0.28f), w, inward: true);
                    for (int i = 0; i < 2 && hasLegs; i++)
                    {
                        p.SetKick(i, JointOf(i) + new Vector3(0f, -0.9f, i == 0 ? 0.04f : -0.04f) * h);
                        p.SetFree(i, w);
                    }
                    break;
                case DodgeForm.Charge:
                    // Low shoulder charge driving through the dodge direction.
                    p.Hip.y -= 0.18f * h * w;
                    p.HipRot += new Vector3(22f * dir.z, 25f * dir.z, -22f * dir.x) * w;
                    p.Chest += new Vector3(24f * dir.z + 6f, 0f, -16f * dir.x) * w;
                    HandsTo(ref p, new Vector3(0.12f, 0.3f, 0.35f), 0.8f * w, inward: false);
                    break;
                default:
                    // Phase dash: the spectre stretches into the direction and its claws trail behind.
                    p.Hip.y += 0.05f * h * w;
                    p.HipRot += new Vector3(30f * dir.z, 0f, -30f * dir.x) * w;
                    p.Chest += new Vector3(25f * dir.z, 0f, -20f * dir.x) * w;
                    HandsTo(ref p, new Vector3(0.6f, 0f, -0.6f), w, inward: false);
                    break;
            }
        }

        private void Tuck(ref BodyPose p, float w)
        {
            HandsTo(ref p, new Vector3(0.2f, -0.45f, 0.55f), w, inward: true);
            DangleLegs(ref p, new Vector3(0.1f, -0.32f, 0.38f), w);
        }

        private void ApplyAirTrick(ref BodyPose p, ref Quaternion body)
        {
            if (tuck <= 0.001f && spin <= 0.001f)
                return;
            switch (hs.Air)
            {
                case AirTrick.FrontFlip:
                    body = Quaternion.AngleAxis(360f * spin, Vector3.right) * body;
                    Tuck(ref p, tuck);
                    p.Chest += new Vector3(25f, 0f, 0f) * tuck;
                    break;
                case AirTrick.Cannonball:
                    Tuck(ref p, Mathf.Min(1f, tuck * 1.3f));
                    p.Chest += new Vector3(30f, 0f, 0f) * tuck;
                    break;
                case AirTrick.Swirl:
                    body = Quaternion.Euler(0f, 540f * spin, 0f) * body;
                    HandsTo(ref p, new Vector3(0.85f, 0.2f, 0f), tuck, inward: false);
                    break;
                default:
                    body = Quaternion.Euler(0f, 360f * spin, 0f) * body;
                    p.HipRot += new Vector3(26f * tuck, 0f, 20f * tuck);
                    HandsTo(ref p, new Vector3(0.18f, 0.2f, 0.3f), tuck * 0.8f, inward: true);
                    DangleLegs(ref p, new Vector3(0.08f, -0.45f, 0.3f), tuck * 0.8f);
                    break;
            }
        }

        private void ApplyKnockout(ref BodyPose p)
        {
            if (fall <= 0.001f)
                return;
            float f = Mathf.SmoothStep(0f, 1f, fall);
            p.HipRot = Vector3.Lerp(p.HipRot, new Vector3(-84f, p.HipRot.y, 8f * hitSide), f);
            p.Hip.y = Mathf.Lerp(p.Hip.y, 0.14f + (hs.Floats ? 0.1f : 0f), f);
            p.Chest = Vector3.Lerp(p.Chest, new Vector3(-6f, 0f, 0f), f);
            p.Head = Vector3.Lerp(p.Head, new Vector3(-12f, 20f * hitSide, 0f), f);
            HandsTo(ref p, new Vector3(0.85f, 0.25f, -0.1f), f, inward: false);
            DangleLegs(ref p, new Vector3(0.14f, -0.9f, 0.12f), f);
        }

        // ------------------------------------------------------------------ apply to bones

        private void Apply(BodyPose pose, Quaternion body, RigFrame frame, float dt)
        {
            // Keep the pelvis low enough that planted feet can be reached.
            Vector3 hip = pose.Hip;
            if (hasLegs)
            {
                for (int i = 0; i < 2; i++)
                {
                    float planted = (1f - pose.Free(i)) * (1f - airborne);
                    if (planted > 0.001f)
                        hip.y = Mathf.Lerp(hip.y, Mathf.Min(hip.y, MaxHipHeight(pose.Foot(i), i, hip)), planted);
                }
            }

            Quaternion hipRotation = Quaternion.Euler(pose.HipRot);
            if (body != Quaternion.identity)
            {
                // Rotate the whole body about its centre of mass (above the pelvis), not about the hip joint.
                Vector3 centre = hip + Vector3.up * (0.3f * h);
                hip = centre + body * (hip - centre);
                hipRotation = body * hipRotation;
            }
            hips.localPosition = hip;
            hips.localRotation = hipRotation;

            // Overlapping action: the chest follows its target through a loose spring (lag + overshoot); strikes
            // keep most of their snap.
            if (!lagInit)
            {
                chestLag = pose.Chest;
                headLag = pose.Head;
                for (int i = 0; i < 2; i++) handLag[i] = pose.Hand(i);
                lagInit = true;
            }
            Integrate3(ref chestLag, ref chestLagV, pose.Chest, 13f, 0.48f, dt);
            Vector3 chestE = Vector3.LerpUnclamped(pose.Chest, chestLag, 0.6f * (1f - 0.6f * strikeWeight));
            chest.localRotation = Quaternion.Euler(chestE.x + recoil.x * 0.7f - 16f * flinch, chestE.y, chestE.z + recoil.y * 0.7f);
            float b = Mathf.Sin(breathPhase) * hs.Breath * (1f + exertion);
            torsoSkin.localScale = new Vector3(1f + 0.006f * b, 1f + 0.005f * b, 1f + 0.018f * b);

            LookAtOpponent(frame, dt, pose);
            SolveArms(pose, dt);
            if (hasLegs) SolveLegs(pose, frame);
            SecondaryMotion(pose, frame, dt);
            UpdateTip();
        }

        private float MaxHipHeight(Vector3 foot, int i, Vector3 hip)
        {
            // Lower the pelvis when a foot is far from under the hip so the leg can still reach it.
            float legReach = (thighLength[i] + shinLength[i]) * 0.97f;
            Vector3 joint = JointOf(i);
            float horizontal = new Vector2(foot.x - (hip.x + joint.x), foot.z - (hip.z + joint.z)).magnitude;
            float vertical = Mathf.Sqrt(Mathf.Max(0.01f, legReach * legReach - horizontal * horizontal));
            return foot.y + ankleHeight[i] + vertical - joint.y;
        }

        private void LookAtOpponent(RigFrame frame, float dt, BodyPose pose)
        {
            // Track the rival's head with limited yaw/pitch measured in chest space, so body twist is compensated.
            Vector3 world = root.TransformPoint(frame.Opponent + Vector3.up * headHeight);
            Vector3 to = chest.InverseTransformPoint(world) - head.localPosition;
            float distance = new Vector2(to.x, to.z).magnitude;
            Vector2 want = Vector2.zero;
            float gap = new Vector2(frame.Opponent.x, frame.Opponent.z).magnitude;
            if (gap > 0.3f && gap < 14f && fall < 0.5f && dodge < 0.5f)
            {
                float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(yaw) < 115f)
                    want = new Vector2(Mathf.Clamp(-Mathf.Atan2(to.y, distance) * Mathf.Rad2Deg, -30f, 30f), Mathf.Clamp(yaw, -75f, 75f));
            }
            lookAngles = Vector2.Lerp(lookAngles, want, 1f - Mathf.Exp(-9f * dt));
            Vector3 target = new Vector3(lookAngles.x + pose.Head.x, lookAngles.y + pose.Head.y, pose.Head.z);
            // The head rides on a softer spring: it trails body turns, bobs after landings and whips on impact.
            Integrate3(ref headLag, ref headLagV, target, 15f, 0.5f, dt);
            Vector3 headE = Vector3.LerpUnclamped(target, headLag, 0.8f * (1f - 0.45f * strikeWeight));
            head.localRotation = Quaternion.Euler(
                headE.x + 10f * flinch + recoil.x * 0.5f,
                headE.y,
                headE.z + recoil.y * 0.4f);
        }

        private void SolveArms(BodyPose pose, float dt)
        {
            float lagWeight = 0.75f * (1f - strikeWeight) * (1f - dodge) * (1f - fall);
            for (int i = 0; i < 2; i++)
            {
                if (arms[i] == null || forearms[i] == null)
                    continue;
                Vector3 shoulder = arms[i].localPosition;
                // Hands trail the body (elbow lag on arm swing, settle after a guard change).
                Integrate3(ref handLag[i], ref handLagV[i], pose.Hand(i), 17f, 0.55f, dt);
                Vector3 hand = Vector3.LerpUnclamped(pose.Hand(i), handLag[i], lagWeight);
                float aim = pose.Aim(i);
                if (aim > 0.001f)
                {
                    Vector3 target = chest.InverseTransformPoint(root.TransformPoint(aimPoint));
                    Vector3 dir = target - shoulder;
                    if (dir.sqrMagnitude > 0.0001f && dir.z > -0.2f)
                        hand = Vector3.Lerp(hand, shoulder + dir.normalized * (upperLength[i] + foreLength[i]) * 0.97f, aim);
                }
                hand = KeepOutOfTorso(hand);
                TwoBone(shoulder, hand, pose.Elbow(i), upperLength[i], foreLength[i], false, out var upper, out var lower);
                arms[i].localRotation = upper;
                forearms[i].localRotation = lower;
            }
        }

        /// <summary>Hands that would end inside the torso are pushed out in front of it.</summary>
        private Vector3 KeepOutOfTorso(Vector3 hand)
        {
            if (!hasTorsoBounds)
                return hand;
            var b = torsoBounds;
            float halfWidth = Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)) * 0.85f;
            if (Mathf.Abs(hand.x) < halfWidth && hand.y > b.min.y - 0.05f && hand.y < b.max.y + 0.06f && hand.z < b.max.z + 0.08f
                && hand.z > b.min.z - 0.02f)
                hand.z = b.max.z + 0.08f;
            return hand;
        }

        private void SolveLegs(BodyPose pose, RigFrame frame)
        {
            int strikeFoot = -1;
            var move = moves[(int)strikeStyle];
            if (strikeWeight > 0.01f && (move.Limb == Limb.LeadFoot || move.Limb == Limb.RearFoot))
                strikeFoot = move.Limb == Limb.LeadFoot ? LeadIndex(strikeLead) : 1 - LeadIndex(strikeLead);
            int lead = strikeWeight > 0.5f ? strikeLead : Lead;
            int li = LeadIndex(lead);
            // A hip turn during a punch pivots the rear foot up onto the ball (weight drives off the back heel).
            float hipTurn = Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(pose.HipRot.y, -lead * hs.Blade)) / 40f);
            float ground = frame.Floor - frame.Height + 0.04f;
            float gaitW = (1f - strikeWeight) * (1f - airborne);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                bool rear = i != li;
                // Stance toe-out: the rear foot turns out with the blade; walking feet point mostly forward.
                float outward = (rear ? hs.Blade * 0.9f : 7f) * guard * (1f - gait) + 6f * gait;
                float yaw = footYaw[i] + side * outward;
                float pitch = footPitch[i] * gaitW;
                if (rear && strikeFoot < 0) pitch -= 28f * strikeWeight * hipTurn;
                Vector3 ground0 = pose.Foot(i);
                Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
                Vector3 ankle = AnkleFrom(i, ground0, yawRot, pitch);
                if (feet[i] != null)
                {
                    // Out of reach (long stride, lunge): peel the heel up instead of over-straightening the knee.
                    float reach = (thighLength[i] + shinLength[i]) * 0.985f;
                    float dist = Vector3.Distance(root.TransformPoint(ankle), thighs[i].position);
                    if (dist > reach)
                    {
                        float lift = Mathf.Asin(Mathf.Clamp01((dist - reach) / ballZ[i])) * Mathf.Rad2Deg;
                        pitch = Mathf.Max(-55f, Mathf.Min(pitch, 0f) - lift);
                        ankle = AnkleFrom(i, ground0, yawRot, pitch);
                    }
                }

                Vector3 joint = thighs[i].localPosition;
                Vector3 planted = hips.InverseTransformPoint(root.TransformPoint(ankle));
                Vector3 kick = pose.Kick(i);
                float free = Mathf.Clamp01(pose.Free(i));
                if (i == strikeFoot && pose.KickAim > 0.001f)
                {
                    Vector3 aim = hips.InverseTransformPoint(root.TransformPoint(aimPoint)) - joint;
                    if (aim.sqrMagnitude > 0.0001f)
                        kick = Vector3.Lerp(kick, joint + aim.normalized * (thighLength[i] + shinLength[i]) * 0.97f, pose.KickAim);
                }
                Vector3 target = Vector3.Lerp(planted, kick, free);
                if (free > 0.001f)
                {
                    // Free feet never sink through the floor.
                    Vector3 avatar = root.InverseTransformPoint(hips.TransformPoint(target));
                    float floorY = ground + ankleHeight[i] * 0.6f;
                    if (avatar.y < floorY)
                    {
                        avatar.y = Mathf.Lerp(avatar.y, floorY, free);
                        target = hips.InverseTransformPoint(root.TransformPoint(avatar));
                    }
                }
                // Knee tracks over the toes, so legs never twist against the foot direction.
                Vector3 toes = yawRot * Vector3.forward;
                Vector3 kneeHint = hips.InverseTransformDirection(root.TransformDirection(new Vector3(toes.x + side * 0.12f, 0f, toes.z)));
                Vector3 hint = Vector3.Slerp(kneeHint.normalized, pose.Knee(i), free);
                TwoBone(joint, target, hint, thighLength[i], shinLength[i], true, out var upper, out var lower);
                thighs[i].localRotation = upper;
                shins[i].localRotation = lower;
                Vector3 knee = upper * Vector3.down;
                thighPitch[i] = -Mathf.Atan2(knee.z, -knee.y) * Mathf.Rad2Deg;

                if (feet[i] != null)
                {
                    // Planted: flat on the floor with the gait roll. Free: toes pointed along the shin (kicks, air).
                    Quaternion plantedRot = root.rotation * yawRot * Quaternion.Euler(-pitch, 0f, 0f);
                    float point = i == strikeFoot ? 55f : 22f + 18f * airborne;
                    Quaternion freeRot = shins[i].rotation * Quaternion.Euler(point, 0f, 0f);
                    Quaternion want = Quaternion.Slerp(plantedRot, freeRot, free);
                    feet[i].rotation = want;
                }
            }
        }

        /// <summary>Ankle position for a foot on the ground, rolled about the heel (toes up) or the ball (heel up).</summary>
        private Vector3 AnkleFrom(int i, Vector3 groundPoint, Quaternion yawRot, float pitch)
        {
            Vector3 pivot = new Vector3(0f, 0f, pitch > 0f ? heelZ[i] : ballZ[i]);
            Vector3 local = Quaternion.Euler(-pitch, 0f, 0f) * (new Vector3(0f, ankleHeight[i], 0f) - pivot) + pivot;
            return groundPoint + yawRot * local;
        }

        /// <summary>
        /// Analytic two-bone IK in the parent space of the upper bone. The middle joint bends toward the hint.
        /// Bones hang along local -Y; the limb's front (+Z) faces the hint for knees and away from it for elbows.
        /// </summary>
        private static void TwoBone(Vector3 rootJoint, Vector3 target, Vector3 hint, float a, float b, bool frontTowardHint,
            out Quaternion upper, out Quaternion lower)
        {
            Vector3 delta = target - rootJoint;
            float length = delta.magnitude;
            Vector3 direction = length > 0.0001f ? delta / length : Vector3.down;
            length = Mathf.Clamp(length, Mathf.Abs(a - b) + 0.02f, (a + b) * 0.999f);

            float cosRoot = Mathf.Clamp((a * a + length * length - b * b) / (2f * a * length), -1f, 1f);
            float angle = Mathf.Acos(cosRoot);
            Vector3 bendAxis = hint - Vector3.Dot(hint, direction) * direction;
            if (bendAxis.sqrMagnitude < 0.000001f)
            {
                bendAxis = Vector3.forward - Vector3.Dot(Vector3.forward, direction) * direction;
                if (bendAxis.sqrMagnitude < 0.000001f) bendAxis = Vector3.up;
            }
            bendAxis.Normalize();
            Vector3 mid = direction * Mathf.Cos(angle) + bendAxis * Mathf.Sin(angle);
            Vector3 elbow = rootJoint + mid * a;
            Vector3 end = rootJoint + direction * length;
            Vector3 lowerDir = (end - elbow).normalized;

            Vector3 front = frontTowardHint ? bendAxis : -bendAxis;
            upper = Frame(mid, front);
            Quaternion lowerWorld = Frame(lowerDir, front);
            lower = Quaternion.Inverse(upper) * lowerWorld;
        }

        /// <summary>Rotation whose -Y is the limb direction and whose +Z is as close to front as possible.</summary>
        private static Quaternion Frame(Vector3 limb, Vector3 front)
        {
            Vector3 up = -limb;
            Vector3 forward = front - Vector3.Dot(front, up) * up;
            if (forward.sqrMagnitude < 0.000001f)
                return Quaternion.FromToRotation(Vector3.down, limb);
            return Quaternion.LookRotation(forward.normalized, up);
        }

        private void SecondaryMotion(BodyPose pose, RigFrame frame, float dt)
        {
            float breath = Mathf.Sin(time * 2.4f);
            float swingL = Mathf.Cos(gaitPhase * 2f * Mathf.PI) * gait;
            float run = speed01 * gait;
            float crouch = Mathf.Clamp01((h - pose.Hip.y) / (0.5f * h));

            // Tail lag: loose parts trail the hips' turn (spins whip the cape, the wraith's tail swirls behind).
            float hipYaw = hips.localEulerAngles.y;
            float turn = Mathf.DeltaAngle(lastHipYaw, hipYaw);
            lastHipYaw = hipYaw;
            Integrate(ref tailLag, ref tailV, Mathf.Clamp(-turn * 2.5f, -40f, 40f), 10f, 0.4f, dt);

            if (braid != null)
                braid.localRotation = Quaternion.Euler(clothX * 0.8f + 5f * breath, tailLag * 0.6f, 5f * swingL - bank * 0.6f);
            if (cape != null)
                cape.localRotation = Quaternion.Euler(clothX + 3f * breath + 2f * Mathf.Sin(time * 7.3f) * speed01 + 10f * crouch, tailLag * 0.5f, 3f * swingL);
            if (coatBack != null)
                coatBack.localRotation = Quaternion.Euler(clothX * 1.1f + 12f * crouch + 3f * breath, tailLag * 0.4f, 3f * swingL);
            if (wraithBody != null)
                wraithBody.localRotation = Quaternion.Euler(10f * speed01 + clothX * 0.4f + 4f * breath + 18f * strikeWeight * StrikeTipWeight,
                    tailLag, 5f * Mathf.Sin(time * 2.1f));
            if (skirtL != null)
                skirtL.localRotation = Quaternion.Euler(Mathf.Min(0f, thighPitch[0]) * 0.55f + 4f * run, 0f, 0f);
            if (skirtR != null)
                skirtR.localRotation = Quaternion.Euler(Mathf.Min(0f, thighPitch[1]) * 0.55f + 4f * run, 0f, 0f);

            if (shadowDisc != null)
            {
                float above = Mathf.Max(0f, frame.Height - frame.Floor);
                float s = (1f + 0.35f * fall) / (1 + above * 0.35f);
                shadowDisc.localPosition = Vector3.up * (0.014f + frame.Floor - frame.Height);
                shadowDisc.localScale = new Vector3(1.52f * s, 1.08f * s, 1);
                shadowMat.SetFloat("_Strength", 0.61f - 0.37f * airborne);
            }

            Color flash = new Color(0.95f, 0.82f, 0.72f) * (flinch * flinch * 0.9f);
            solidMat.SetColor("_EmissionColor", flash);
            cutoutMat.SetColor("_EmissionColor", flash);
            metalMat.SetColor("_EmissionColor", flash);
        }

        private void UpdateTip()
        {
            var move = moves[(int)strikeStyle];
            int li = LeadIndex(strikeLead), ri = 1 - li;
            Vector3 tip;
            switch (move.Limb)
            {
                case Limb.LeadHand when strikeStyle == StrikeStyle.Hammer || (strikeStyle == StrikeStyle.Dive && hs.Floats):
                    tip = (HandTip(0) + HandTip(1)) * 0.5f;
                    break;
                case Limb.LeadHand: tip = HandTip(li); break;
                case Limb.RearHand: tip = HandTip(ri); break;
                case Limb.LeadFoot: tip = FootTip(li); break;
                default: tip = FootTip(ri); break;
            }
            StrikeTip = tip;
        }

        private Vector3 HandTip(int i) =>
            forearms[i] != null ? forearms[i].TransformPoint(0f, -foreLength[i], 0f) : chest.position;

        private Vector3 FootTip(int i)
        {
            if (feet[i] != null)
                return feet[i].TransformPoint(0f, -ankleHeight[i] * 0.5f, ballZ[i]);
            if (shins[i] != null)
                return shins[i].TransformPoint(0f, -shinLength[i] * 0.92f, 0.04f);
            // Legless: the swirling lower body is the "leg".
            return wraithBody != null ? wraithBody.TransformPoint(0f, -0.6f * h, 0.25f) : hips.position;
        }

        // ------------------------------------------------------------------ helpers

        private static float Damp(float current, float target, float rate, float dt) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * dt));

        /// <summary>Damped spring, sub-stepped for stability at low frame rates.</summary>
        private static void Integrate(ref float x, ref float v, float target, float omega, float zeta, float dt)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 240f));
            float hstep = dt / steps;
            for (int s = 0; s < steps; s++)
            {
                v += (-2f * zeta * omega * v - omega * omega * (x - target)) * hstep;
                x += v * hstep;
            }
        }

        private static void Integrate3(ref Vector3 x, ref Vector3 v, Vector3 target, float omega, float zeta, float dt)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 240f));
            float hstep = dt / steps;
            for (int s = 0; s < steps; s++)
            {
                v += (-2f * zeta * omega * v - omega * omega * (x - target)) * hstep;
                x += v * hstep;
            }
        }

        public void Dispose()
        {
            if (hips != null) Object.Destroy(hips.gameObject);
            if (shadowDisc != null) Object.Destroy(shadowDisc.gameObject);
            Object.Destroy(solidMat);
            Object.Destroy(cutoutMat);
            Object.Destroy(metalMat);
            Object.Destroy(shadowMat);
            Object.Destroy(glowMat);
            mesh.Dispose();
        }
    }
}
