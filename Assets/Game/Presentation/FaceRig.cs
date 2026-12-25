using UnityEngine;

namespace Riftbound
{
    /// <summary>What drives the face this frame (all 0..1 unless noted).</summary>
    internal struct FaceInput
    {
        public float Dt;
        public float Effort;      // strike windup/contact: squint and set jaw
        public float Heavy;       // heavy strike effort: jaw opens on the shout
        public float Wince;       // hit reaction weight
        public bool Hit;          // a hit lands this frame (forced blink)
        public float HitWeight;
        public float Knockout;
        public float Breath;      // -1..1 breathing phase
        public float Exertion;    // heavy breathing after sprinting / chains
        public Vector3 Gaze;      // direction to look at, head-local (unit)
        public bool HasGaze;
    }

    /// <summary>
    /// Procedural facial life on top of the baked face: upper lids that blink on a natural random rhythm (faster
    /// after being hit), squint on effort and close on knockout; brows that frown on effort and lift at the inner
    /// ends when hurt; irises that track the opponent with small saccades; a jaw that drops on heavy effort, impact
    /// and knockout. Faceless heroes get emissive eyes that blink and flare. No allocations per frame.
    /// </summary>
    internal sealed class FaceRig
    {
        private readonly Transform[] lids = new Transform[2];
        private readonly Transform[] brows = new Transform[2];
        private readonly Transform[] irises = new Transform[2];
        private readonly Transform[] glows = new Transform[2];
        private readonly Vector3[] browRest = new Vector3[2];
        private readonly Vector3[] irisRest = new Vector3[2];
        private readonly Vector3[] glowScale = new Vector3[2];
        private readonly float[] browSide = new float[2];
        private readonly Transform jaw;
        private readonly Vector3 jawRest;
        private readonly Material glowMat;
        private readonly Color glowColor;
        private readonly System.Random random;

        private float time;
        private float nextBlink;
        private float blinkStart = -10f;
        private bool doubleBlink;
        private float blinkRate = 1f;
        private float squint, wince, jawOpen, jawV, browDown, browInner;
        private Vector2 saccade, gaze;
        private float nextSaccade;
        private float flare;

        public bool HasFace { get; }

        public FaceRig(Transform head, TurnaroundMesh mesh, Vector3 headPivot, Material solid, Material cutout,
            Material metal, Material glow, Color glowColor, int seed)
        {
            random = new System.Random(seed);
            glowMat = glow;
            this.glowColor = glowColor;
            string[] suffix = { "R", "L" };
            for (int i = 0; i < 2; i++)
            {
                lids[i] = Make(head, mesh, headPivot, "Lid" + suffix[i], solid, cutout, metal, glow);
                brows[i] = Make(head, mesh, headPivot, "Brow" + suffix[i], solid, cutout, metal, glow);
                irises[i] = Make(head, mesh, headPivot, "Iris" + suffix[i], solid, cutout, metal, glow);
                glows[i] = Make(head, mesh, headPivot, "EyeGlow" + suffix[i], solid, cutout, metal, glow);
                if (lids[i] != null) lids[i].localScale = new Vector3(1f, 0.02f, 1f);
                if (brows[i] != null)
                {
                    browRest[i] = brows[i].localPosition;
                    browSide[i] = brows[i].localPosition.x >= 0f ? 1f : -1f;
                }
                if (irises[i] != null) irisRest[i] = irises[i].localPosition;
                if (glows[i] != null) glowScale[i] = glows[i].localScale;
            }
            jaw = Make(head, mesh, headPivot, "Jaw", solid, cutout, metal, glow);
            if (jaw != null) jawRest = jaw.localPosition;
            HasFace = lids[0] != null || lids[1] != null || glows[0] != null || jaw != null;
            nextBlink = 0.5f + (float)random.NextDouble() * 2f;
            nextSaccade = 0.4f;
        }

        private static Transform Make(Transform head, TurnaroundMesh mesh, Vector3 headPivot, string name,
            Material solid, Material cutout, Material metal, Material glow)
        {
            if (!mesh.TryGetPart(name, out var part))
                return null;
            var t = new GameObject(name).transform;
            t.SetParent(head, false);
            t.localPosition = part.Pivot - headPivot;
            mesh.Attach(t, name, solid, cutout, metal, glow);
            return t;
        }

        private float Rand(float a, float b) => a + (b - a) * (float)random.NextDouble();

        public void Update(in FaceInput f)
        {
            float dt = f.Dt;
            time += dt;

            // ---- blinking: 2-6 s apart (log-normal-ish), 20% double blinks, a reflex blink on impact.
            blinkRate = Mathf.MoveTowards(blinkRate, 1f, dt * 0.25f);
            if (f.Hit)
            {
                blinkStart = time;
                doubleBlink = f.HitWeight > 0.5f;
                blinkRate = 2.6f;
                nextBlink = time + Rand(0.6f, 1.4f);
            }
            else if (time >= nextBlink)
            {
                blinkStart = time;
                doubleBlink = random.NextDouble() < 0.2;
                float gap = Mathf.Lerp(1.8f, 5.5f, Mathf.Pow((float)random.NextDouble(), 1.6f));
                nextBlink = time + gap / blinkRate;
            }
            float blink = BlinkCurve(time - blinkStart);
            if (doubleBlink) blink = Mathf.Max(blink, BlinkCurve(time - blinkStart - 0.24f));

            // ---- expression targets
            squint = Damp(squint, Mathf.Max(f.Effort * 0.85f, f.Exertion * 0.25f), f.Effort > squint ? 18f : 5f, dt);
            wince = Damp(wince, f.Wince, f.Wince > wince ? 30f : 4f, dt);
            float lid = Mathf.Max(blink, Mathf.Max(squint * 0.42f, wince * 0.7f));
            lid = Mathf.Max(lid, f.Knockout * 0.92f);

            browDown = Damp(browDown, f.Effort * 0.9f + 0.15f * f.Exertion - wince * 0.2f, 10f, dt);
            browInner = Damp(browInner, wince - f.Effort * 0.6f, 12f, dt);

            // Jaw: an under-damped spring so a shout or a hit snaps it open and it settles back.
            float jawTarget = Mathf.Clamp01(Mathf.Max(f.Heavy * 0.75f, Mathf.Max(wince * 0.45f, f.Knockout * 0.65f))
                + f.Exertion * 0.12f * (0.5f + 0.5f * f.Breath));
            if (f.Hit) jawV += 9f * f.HitWeight;
            float omega = 22f, zeta = 0.45f;
            jawV += (-2f * zeta * omega * jawV - omega * omega * (jawOpen - jawTarget)) * dt;
            jawOpen = Mathf.Clamp(jawOpen + jawV * dt, -0.05f, 1.1f);

            // ---- gaze: track the rival with quick saccades and tiny fixational drift.
            if (time >= nextSaccade)
            {
                saccade = new Vector2(Rand(-0.35f, 0.35f), Rand(-0.25f, 0.25f));
                nextSaccade = time + Rand(0.35f, 1.6f);
            }
            Vector2 want = saccade;
            if (f.HasGaze)
                want += new Vector2(Mathf.Clamp(f.Gaze.x * 3f, -1f, 1f), Mathf.Clamp(f.Gaze.y * 3f, -1f, 1f));
            want.x = Mathf.Clamp(want.x, -1f, 1f);
            want.y = Mathf.Clamp(want.y, -1f, 1f);
            gaze = Vector2.Lerp(gaze, want, 1f - Mathf.Exp(-30f * dt));

            // ---- apply
            for (int i = 0; i < 2; i++)
            {
                if (lids[i] != null)
                    lids[i].localScale = new Vector3(1f, Mathf.Max(0.02f, lid), 1f);
                if (brows[i] != null)
                {
                    brows[i].localPosition = browRest[i] + new Vector3(0f, -0.0022f * browDown + 0.0012f * Mathf.Max(0f, browInner), 0f);
                    // Positive inner = inner ends up (pain); negative = frown. The inner end points toward x = 0.
                    brows[i].localRotation = Quaternion.Euler(0f, 0f, -browSide[i] * 9f * browInner);
                }
                if (irises[i] != null)
                    irises[i].localPosition = irisRest[i] + new Vector3(gaze.x * 0.0011f, gaze.y * 0.0007f - 0.0005f * squint, 0f);
                if (glows[i] != null)
                {
                    float open = 1f - lid;
                    glows[i].localScale = new Vector3(glowScale[i].x * (1f + 0.15f * flare), glowScale[i].y * Mathf.Max(0.05f, open), glowScale[i].z);
                }
            }
            if (jaw != null)
            {
                float j = Mathf.Max(0f, jawOpen);
                jaw.localPosition = jawRest + new Vector3(0f, -0.011f * j, -0.002f * j);
                jaw.localRotation = Quaternion.Euler(5f * j, 0f, 0f);
            }
            if (glowMat != null && (glows[0] != null || glows[1] != null))
            {
                flare = Damp(flare, Mathf.Max(f.Effort, f.Wince), 10f, dt);
                float pulse = 1f + 0.12f * Mathf.Sin(time * 2.3f) + 1.6f * flare;
                glowMat.SetColor("_EmissionColor", glowColor * (2.2f * pulse * (1f - 0.8f * f.Knockout)));
            }
        }

        /// <summary>Fast close (70 ms), short hold, slower open (110 ms).</summary>
        private static float BlinkCurve(float t)
        {
            if (t < 0f || t > 0.22f) return 0f;
            if (t < 0.07f) { float s = t / 0.07f; return s * s; }
            if (t < 0.1f) return 1f;
            float o = (t - 0.1f) / 0.12f;
            return 1f - o * o * (3f - 2f * o);
        }

        private static float Damp(float current, float target, float rate, float dt) =>
            Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * dt));
    }
}
