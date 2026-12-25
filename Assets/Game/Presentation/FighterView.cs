using UnityEngine;
using UnityEngine.Rendering;

namespace Riftbound
{
    /// <summary>
    /// Presents one fighter. Snapshots (60 Hz on the host, 20 Hz on a LAN client) are buffered and
    /// interpolated on a render clock that runs slightly behind the newest tick, so motion is smooth at
    /// any frame rate. The clock slows briefly on impact (hitstop) and then catches up.
    /// </summary>
    internal sealed class FighterView
    {
        private struct Sample
        {
            public int Tick;
            public Vector2 Position;
            public float Height;
            public Vector2 Facing;
        }

        private const int History = 16;
        // Shared between the two views so each can see its rival's hero (mirror mimicry) and striking limb (impact point).
        private static readonly Hero[] seatHero = { Hero.Gravity, Hero.Malik, Hero.Noura, Hero.Layla };
        private static readonly Vector3[] seatTip = new Vector3[4];
        private static readonly float[] seatTipWeight = new float[4];
        private static readonly float[] seatTipTime = new float[4];
        private readonly int seat;
        private readonly DuelArena arena;
        private readonly GameObject root;
        private readonly Transform avatar;
        private IFighterRig rig;
        /// <summary>Motion-captured Mixamo bodies when their assets are present; the procedural rig otherwise or with -classic-fighters.</summary>
        private static readonly bool classicBodies = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-classic-fighters") >= 0;
        private readonly GameObject strikeTrail;
        private readonly PowerEffects effects;
        private readonly LineRenderer mark;
        private readonly LineRenderer footprint;
        private readonly Transform bolt;
        private readonly Sample[] samples = new Sample[History];
        private int sampleCount;
        private double renderTick;
        private float interval = 1f;
        private int lastRound = -1;
        private int lastHit;
        private int pendingHitTick = -1;
        private float lastYaw;
        private bool predicted;
        private Vector2 predictedPosition;
        private float predictedHeight;
        private Vector2 predictedFacing;

        /// <summary>
        /// For this frame, place the fighter at a locally predicted pose instead of the interpolated host pose
        /// (the guest's own fighter during online/LAN play). Animation state still comes from the snapshot.
        /// </summary>
        public void Predict(Vector2 position, float height, Vector2 facing)
        {
            predicted = true;
            predictedPosition = position;
            predictedHeight = height;
            predictedFacing = facing;
        }

        public FighterView(DuelArena arena, Transform parent, int seat)
        {
            this.arena = arena;
            this.seat = seat;
            root = new GameObject($"Player {seat + 1} presentation");
            root.transform.SetParent(parent);
            avatar = new GameObject("Avatar").transform;
            avatar.SetParent(root.transform);
            Color identity = (seat & 1) == 0 ? DuelArena.PlayerOne : DuelArena.PlayerTwo;
            footprint = AddSeatShape(seat, identity);
            strikeTrail = CreateStrikeTrail(identity);
            effects = new PowerEffects(arena, root.transform);
            mark = Circle(avatar, "Lightning mark ring", DuelArena.Malik, 0.05f);
            mark.transform.localPosition = Vector3.up * 0.04f;
            mark.transform.localScale = Vector3.one * 0.67f;
            bolt = arena.Shape(root.transform, "Lightning bolt", PrimitiveType.Sphere,
                (Vector3.zero, new Vector3(0.31f, 0.31f, 0.31f))).transform;
            bolt.GetComponent<Renderer>().sharedMaterial = arena.Palette(DuelArena.Malik, true);
            root.SetActive(false);
        }

        public Vector3 Position => avatar.position;

        public void SetVisible(bool visible)
        {
            if (root.activeSelf == visible)
                return;

            root.SetActive(visible);
            lastRound = -1;
        }

        public void Dispose() => rig?.Dispose();

        /// <summary>Returns true on the frame a hit on this fighter becomes visible.</summary>
        public bool Present(FighterSnapshot state, int round, int tick, Vector3 opponent, (float Scale, float Weight) clock, DuelOutcome outcome)
        {
            bool freshRound = round != lastRound;
            if (!freshRound && state.HitsTaken > lastHit)
                pendingHitTick = tick;
            lastRound = round;
            lastHit = state.HitsTaken;
            if (freshRound || rig == null || rig.Hero != state.Hero)
            {
                rig?.Dispose();
                rig = (classicBodies ? null : MixamoRig.TryCreate(avatar, state.Hero)) ?? (IFighterRig)new FighterRig(avatar, state.Hero);
                effects.Reset();
                sampleCount = 0;
                pendingHitTick = -1;
            }

            seatHero[seat] = state.Hero;
            Record(state, tick);
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float advanced = AdvanceClock(freshRound, dt, clock.Scale);
            var (position, height, facing) = Interpolate();
            bool usePrediction = predicted && !freshRound;
            if (usePrediction)
            {
                position = predictedPosition;
                height = predictedHeight;
                facing = state.Cue==AttackCue.None ? predictedFacing : new Vector2(state.Aim.X,state.Aim.Y);
            }
            predicted = false;

            Vector3 previous = avatar.position;
            avatar.position = DuelArena.ToWorld(Sim(position), height);
            Vector3 forward = DuelArena.ToWorld(Sim(facing));
            if (forward.sqrMagnitude > 0.0001f)
                avatar.rotation = Quaternion.LookRotation(forward);
            float yaw = avatar.eulerAngles.y;
            // Velocities are measured in simulation time; idle motion (breathing, KO fall) runs on real time
            // slowed by hitstop, so it keeps playing while the match is paused or showing results.
            // A predicted pose moves in real time; an interpolated one in render-clock (simulation) time.
            float simDt = usePrediction ? dt : advanced / DuelRules.TicksPerSecond;
            float animDt = dt * clock.Scale;
            float yawRate = freshRound || simDt <= 0.0001f ? 0f : Mathf.DeltaAngle(lastYaw, yaw) / simDt;
            lastYaw = yaw;

            Vector3 travel = freshRound ? Vector3.zero : avatar.position - previous;
            travel.y = 0f;
            Vector3 velocity = simDt > 0.0001f ? avatar.InverseTransformDirection(travel) / simDt : Vector3.zero;

            bool hitNow = pendingHitTick >= 0 && renderTick >= pendingHitTick;
            if (hitNow) pendingHitTick = -1;
            Vector3 hitFrom = avatar.InverseTransformDirection(opponent - avatar.position);
            hitFrom.y = 0f;
            hitFrom = hitFrom.sqrMagnitude > 0.0001f ? hitFrom.normalized : Vector3.forward;

            rig.Animate(new RigFrame
            {
                State = state,
                Outcome = outcome,
                Seat = seat & 1,
                SnapshotTick = tick,
                RenderTick = (float)renderTick,
                Dt = animDt,
                Velocity = velocity,
                Height = height,
                Floor = ArenaLayout.Floor(Sim(position)),
                YawRate = yawRate,
                Opponent = avatar.InverseTransformPoint(opponent),
                OpponentHero = seatHero[state.Element.Target],
                Hit = hitNow,
                HitFrom = hitFrom,
                HitWeight = clock.Weight
            });
            if (rig.StrikeTipWeight > 0.02f)
            {
                seatTip[seat] = rig.StrikeTip;
                seatTipWeight[seat] = rig.StrikeTipWeight;
                seatTipTime[seat] = Time.unscaledTime;
            }
            var trace = new StrikeTrace
            {
                Tip = rig.StrikeTip,
                Weight = rig.StrikeTipWeight,
                Heft = Mathf.Clamp01((FightingStyles.Damage(state.Profile, state.FollowUp) - 28f) / 45f)
            };
            if (hitNow)
            {
                // Sparks at the rival's fist or foot if it was just swinging; otherwise on our chest.
                int rival = state.Element.Target;
                bool fresh = Time.unscaledTime - seatTipTime[rival] < 0.25f;
                trace.Impact = fresh ? Vector3.Lerp(rig.ChestPosition, seatTip[rival], 0.8f) : rig.ChestPosition;
                trace.ImpactWeight = 0.35f + 0.65f * clock.Weight;
                trace.HasImpact = true;
            }
            effects.Show(state, tick, trace);
            SetCues(state, position);
            return hitNow;
        }

        private void Record(FighterSnapshot state, int tick)
        {
            if (sampleCount > 0)
            {
                int newest = samples[sampleCount - 1].Tick;
                if (tick <= newest)
                    return;
                interval = Mathf.Lerp(interval, Mathf.Clamp(tick - newest, 1, 12), 0.15f);
            }
            if (sampleCount == History)
            {
                System.Array.Copy(samples, 1, samples, 0, History - 1);
                sampleCount--;
            }
            samples[sampleCount++] = new Sample
            {
                Tick = tick, Position = new Vector2(state.Position.X, state.Position.Y),
                Height = state.Height, Facing = new Vector2(state.Aim.X, state.Aim.Y)
            };
        }

        /// <summary>Advances the render clock toward (newest tick − delay). Returns ticks advanced.</summary>
        private float AdvanceClock(bool snap, float dt, float scale)
        {
            int newest = samples[sampleCount - 1].Tick;
            float delay = interval * 1.5f + 0.25f;
            double target = newest - delay;
            double before = renderTick;
            double error = target - renderTick;
            if (snap || error > 24 || error < -24)
            {
                renderTick = target;
                return 0f;
            }
            float rate = 1f + Mathf.Clamp((float)error * 0.12f, -0.5f, 0.6f);
            // Never run past the newest sample: when the simulation stops (pause, results) the clock waits.
            renderTick = System.Math.Min(renderTick + dt * DuelRules.TicksPerSecond * rate * scale, newest);
            return (float)System.Math.Max(0.0, renderTick - before);
        }

        private (Vector2 Position, float Height, Vector2 Facing) Interpolate()
        {
            var first = samples[0];
            if (sampleCount == 1 || renderTick <= first.Tick)
                return (first.Position, first.Height, first.Facing);
            for (int i = 1; i < sampleCount; i++)
            {
                var b = samples[i];
                if (renderTick > b.Tick)
                    continue;
                var a = samples[i - 1];
                float t = (float)((renderTick - a.Tick) / (b.Tick - a.Tick));
                // Teleports (shadow step, respawn) are not smeared across the gap.
                if ((b.Position - a.Position).sqrMagnitude > 9f)
                    t = t < 0.5f ? 0f : 1f;
                return (Vector2.Lerp(a.Position, b.Position, t), Mathf.Lerp(a.Height, b.Height, t),
                    Slerp(a.Facing, b.Facing, t));
            }
            var last = samples[sampleCount - 1];
            return (last.Position, last.Height, last.Facing);
        }

        private static System.Numerics.Vector2 Sim(Vector2 v) => new System.Numerics.Vector2(v.x, v.y);

        private static Vector2 Slerp(Vector2 a, Vector2 b, float t)
        {
            float from = Mathf.Atan2(a.y, a.x);
            float to = from + Mathf.DeltaAngle(from * Mathf.Rad2Deg, Mathf.Atan2(b.y, b.x) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            float angle = Mathf.Lerp(from, to, t);
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        private void SetCues(FighterSnapshot state, Vector2 position)
        {
            footprint.transform.localPosition = Vector3.up * (ArenaLayout.Floor(Sim(position)) - avatar.position.y);
            strikeTrail.SetActive(state.Cue == AttackCue.Strike && state.CueTicks > 2);
            strikeTrail.transform.localScale = Vector3.one * (StrikeBook.Profile(state.Profile).Range / DuelRules.StrikeRange);
            mark.enabled = state.MarkTicks > 0;
            bolt.gameObject.SetActive(state.HasBolt);
            if (state.HasBolt)
                bolt.position = DuelArena.ToWorld(state.BoltPosition, 0.92f);
        }

        private LineRenderer AddSeatShape(int seat, Color color)
        {
            var outline = Line(avatar, "Seat symbol", color, 0.021f);
            Vector3[] shape = (seat & 1) == 0
                ? new[] { new Vector3(0, 0.031f, 0.85f), new Vector3(0.69f, 0.031f, -0.5f), new Vector3(-0.69f, 0.031f, -0.5f) }
                : new[] { new Vector3(0, 0.031f, 0.80f), new Vector3(0.72f, 0.031f, 0), new Vector3(0, 0.031f, -0.80f), new Vector3(-0.72f, 0.031f, 0) };
            outline.positionCount = shape.Length;
            outline.SetPositions(shape);
            return outline;
        }

        private GameObject CreateStrikeTrail(Color color)
        {
            var indicator = Line(avatar, "Strike wind-up", color, 0.025f);
            indicator.loop = false;
            indicator.positionCount = 15;
            for (int i = 0; i < indicator.positionCount; i++)
            {
                float angle = Mathf.Lerp(-0.95f, 0.95f, i / 14f);
                indicator.SetPosition(i, new Vector3(Mathf.Sin(angle) * DuelRules.StrikeRange, 0.055f,
                    Mathf.Cos(angle) * DuelRules.StrikeRange));
            }
            return indicator.gameObject;
        }

        private LineRenderer Circle(Transform parent, string name, Color color, float width)
        {
            var line = Line(parent, name, color, width);
            line.positionCount = 48;
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2 / line.positionCount;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)));
            }
            return line;
        }

        private LineRenderer Line(Transform parent, string name, Color color, float width)
        {
            var line = new GameObject(name, typeof(LineRenderer)).GetComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = width;
            line.sharedMaterial = arena.Palette(color, true);
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }
    }
}
