using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftbound
{
    /// <summary>
    /// Everything beyond the playable court that turns the graybox into a mountain-summit arena: the paved terrace
    /// and its cliff, a broken aqueduct striding toward the sunset, floating ruin islands, the Gate of the Rift with
    /// its tear, sky beam and motes, four braziers, distant peaks and a two-layer sea of clouds.
    /// None of it has colliders or sits on DuelArena.GeometryLayer, so gameplay and the camera cast are unchanged.
    /// </summary>
    internal sealed class ArenaDressing
    {
        // Terrace extends from the court walls to a rounded rim, everything else hangs off that rim.
        private const float RimX = 27.6f;
        private const float RimZ = 25.9f;
        private const float RimCorner = 2.2f;
        public static readonly Vector3 GateCenter = new Vector3(47f, 11.5f, 0f);
        private const float GateRadius = 10.5f;

        private readonly Transform root;
        private readonly DuelArena arena;
        private readonly List<Object> owned = new List<Object>();
        private readonly ArenaAmbience ambience;
        private readonly Material rock;
        private readonly Material paving;
        private readonly Material sandstone;
        private readonly Material brass;
        private readonly Texture2D softDot;
        private readonly Texture2D beamShape;

        private readonly Masonry terraceStone = new Masonry();
        private readonly Masonry terraceTrim = new Masonry();
        private readonly Masonry terraceBrass = new Masonry();
        private readonly Masonry aqueduct = new Masonry();
        private readonly Masonry gateStone = new Masonry();
        private readonly Masonry gateBrass = new Masonry();
        private readonly Masonry gateLight = new Masonry();

        public ArenaDressing(DuelArena arena, Transform parent, ArenaAmbience ambience)
        {
            this.arena = arena;
            this.ambience = ambience;
            root = new GameObject("Summit dressing").transform;
            root.SetParent(parent, false);

            var basalt = Resources.Load<Material>("BasaltSurface") ?? Resources.Load<Material>("DuelLit");
            rock = Own(new Material(basalt) { name = "Cliff basalt", color = new Color(0.62f, 0.6f, 0.66f) });
            paving = Own(new Material(basalt) { name = "Terrace paving", color = new Color(1.12f, 1.02f, 0.92f) });
            sandstone = Own(new Material(basalt) { name = "Ruin sandstone", color = new Color(1.55f, 1.3f, 1.02f) });
            brass = Own(new Material(Resources.Load<Material>("DuelLit")) { name = "Aged bronze", color = new Color32(196, 138, 70, 255) });
            brass.SetFloat("_Metallic", 0.78f);
            brass.SetFloat("_Smoothness", 0.52f);

            softDot = Own(RadialTexture(64));
            beamShape = Own(BeamTexture(32, 128));

            Terrace();
            Cliff();
            Aqueduct();
            Gate();
            for (int i = 0; i < 4; i++)
                Brazier(new Vector3(i % 2 == 0 ? -22.2f : 22.2f, 0, i < 2 ? -19.6f : 19.6f), i);   // beyond the camera arm from any court corner
            Islands();
            // The painted RiftHorizon panorama already carries detailed peaks; low-poly cones in front of it
            // read as flat pyramids and hid the art, so they are no longer built.
            CloudSea();
            Dust();

            Finish(terraceStone, "Terrace paving", paving, true);
            Finish(terraceTrim, "Terrace balustrade", sandstone, true);
            Finish(terraceBrass, "Terrace bronze", brass, true);
            Finish(aqueduct, "Sunset aqueduct", sandstone, false);
            Finish(gateStone, "Gate of the Rift", rock, true);
            Finish(gateBrass, "Gate bronze", brass, true);
            Finish(gateLight, "Gate filaments", arena.Palette(SkyDome.MaterialColor(new Color(0.5f, 2.6f, 3.2f)), true), false);
        }

        public void Dispose()
        {
            foreach (var item in owned)
                if (item != null) Object.Destroy(item);
            owned.Clear();
        }

        private T Own<T>(T item) where T : Object
        {
            owned.Add(item);
            return item;
        }

        // ---------------------------------------------------------------- terrace, rim, cliff

        private void Terrace()
        {
            var random = new System.Random(211);
            for (float x = -27f; x < 27f; x += 3f)
            {
                for (float z = -25.5f; z < 25.5f; z += 3f)
                {
                    float cx = x + 1.5f, cz = z + 1.5f;
                    if (Mathf.Abs(cx) < 18.2f && Mathf.Abs(cz) < 15.4f) continue;
                    float top = -0.03f - random.Next(0, 15) * 0.001f;
                    terraceStone.Block(new Vector3(cx, top - 0.3f, cz), new Vector3(2.94f, 0.6f, 2.94f),
                        Quaternion.Euler(0, (random.Next(0, 3) - 1) * 0.4f, 0));
                }
            }

            // Balustrade on the rim: low wall, cap, posts with bronze finials. Gaps for the gate bridge (east)
            // and the aqueduct (south-west).
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side % 2 == 0;
                float half = alongX ? RimX - RimCorner : RimZ - RimCorner;
                float edge = alongX ? (side == 0 ? RimZ : -RimZ) : (side == 1 ? RimX : -RimX);
                for (float s = -half; s < half - 0.01f; s += 3f)
                {
                    float mid = s + 1.5f;
                    Vector3 at = alongX ? new Vector3(mid, 0, edge - Mathf.Sign(edge) * 0.35f) : new Vector3(edge - Mathf.Sign(edge) * 0.35f, 0, mid);
                    if (side == 1 && Mathf.Abs(mid) < 3f) continue;                     // gate bridge
                    if (side == 2 && mid > -25f && mid < -19f) continue;               // aqueduct head
                    var facing = Quaternion.Euler(0, alongX ? 0 : 90, 0);
                    terraceTrim.Block(at + Vector3.up * 0.38f, new Vector3(2.7f, 0.76f, 0.42f), facing);
                    terraceTrim.Block(at + Vector3.up * 0.82f, new Vector3(2.98f, 0.12f, 0.58f), facing);
                    Vector3 post = at + facing * Vector3.right * 1.5f;
                    terraceTrim.Block(post + Vector3.up * 0.5f, new Vector3(0.62f, 1.0f, 0.62f), facing);
                    terraceBrass.Block(post + Vector3.up * 1.06f, new Vector3(0.5f, 0.12f, 0.5f), facing);
                    terraceBrass.Block(post + Vector3.up * 1.22f, new Vector3(0.24f, 0.24f, 0.24f), Quaternion.Euler(45, 0, 45));
                }
            }
        }

        private static Vector3 RimPoint(float s, float inflateX, float inflateZ, float corner)
        {
            // Rounded rectangle walked by perimeter fraction s in [0, 1).
            float hx = RimX + inflateX - corner, hz = RimZ + inflateZ - corner;
            float straightX = 2 * hx, straightZ = 2 * hz, arc = 0.5f * Mathf.PI * corner;
            float total = 2 * (straightX + straightZ) + 4 * arc;
            float d = Mathf.Repeat(s, 1f) * total;
            float[] lengths = { straightX, arc, straightZ, arc, straightX, arc, straightZ, arc };
            Vector2[] starts = { new Vector2(-hx, hz + corner), Vector2.zero, new Vector2(hx + corner, hz), Vector2.zero,
                new Vector2(hx, -hz - corner), Vector2.zero, new Vector2(-hx - corner, -hz), Vector2.zero };
            Vector2[] dirs = { Vector2.right, Vector2.zero, Vector2.down, Vector2.zero, Vector2.left, Vector2.zero, Vector2.up, Vector2.zero };
            Vector2[] centres = { Vector2.zero, new Vector2(hx, hz), Vector2.zero, new Vector2(hx, -hz), Vector2.zero, new Vector2(-hx, -hz), Vector2.zero, new Vector2(-hx, hz) };
            float[] startAngles = { 0, 90, 0, 0, 0, -90, 0, 180 };
            for (int i = 0; i < 8; i++)
            {
                if (d <= lengths[i] || i == 7)
                {
                    Vector2 p;
                    if (i % 2 == 0)
                        p = starts[i] + dirs[i] * d;
                    else
                    {
                        float angle = (startAngles[i] - 90f * Mathf.Clamp01(d / arc)) * Mathf.Deg2Rad;
                        p = centres[i] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * corner;
                    }
                    return new Vector3(p.x, 0, p.y);
                }
                d -= lengths[i];
            }
            return Vector3.zero;
        }

        private void Cliff()
        {
            // Rows: (height, outward growth, noise amplitude). The flank widens as it falls into the cloud sea.
            float[,] rows = { { -0.05f, 0f, 0f }, { -0.7f, 0.15f, 0.12f }, { -2.4f, 0.9f, 0.5f }, { -6f, 2.6f, 1.2f },
                { -12f, 5.5f, 2.2f }, { -20f, 9.5f, 3.4f }, { -31f, 15f, 4.6f }, { -46f, 23f, 6f }, { -64f, 33f, 7f } };
            const int segments = 168;
            int rowCount = rows.GetLength(0) + 1;
            var mesh = new ProceduralMesh();
            // Flat lip tucked under the outer paving so the rim has no gap between slabs and cliff face.
            for (int i = 0; i <= segments; i++)
            {
                float s = (float)i / segments;
                var p = RimPoint(s, -1.6f, -1.6f, RimCorner) + Vector3.up * -0.07f;
                mesh.Add(p, new Vector2(p.x, p.z) / 5f, Color.white);
            }
            for (int r = 0; r < rowCount - 1; r++)
            {
                for (int i = 0; i <= segments; i++)
                {
                    float s = (float)i / segments;
                    Vector3 basePoint = RimPoint(s, 0, 0, RimCorner + rows[r, 1] * 0.6f);
                    Vector3 outward = new Vector3(basePoint.x / RimX, 0, basePoint.z / RimZ).normalized;
                    float n = Mathf.PerlinNoise(s * 31f, r * 0.73f) - 0.5f;
                    float n2 = Mathf.PerlinNoise(s * 97f + 3.1f, r * 1.7f) - 0.5f;
                    float grow = rows[r, 1] + rows[r, 2] * (n * 1.6f + n2 * 0.6f);
                    float y = rows[r, 0] + (r > 1 ? rows[r, 2] * 0.5f * n2 : 0f);
                    var p = basePoint + outward * grow + Vector3.up * y;
                    mesh.Add(p, new Vector2(s * 190f / 5f, y / 5f), Color.white);
                }
            }
            for (int r = 0; r < rowCount - 1; r++)
                for (int i = 0; i < segments; i++)
                {
                    int a = r * (segments + 1) + i, b = a + 1, c = a + segments + 1, d = c + 1;
                    mesh.Quad(a, c, d, b);
                }
            Place(mesh.Build("Summit cliff"), "Summit cliff", rock, Vector3.zero, false);
        }

        // ---------------------------------------------------------------- aqueduct toward the sunset

        private void Aqueduct()
        {
            Vector3 heading = Vector3.ProjectOnPlane(SkyDome.TowardSunDisc, Vector3.up).normalized;
            var facing = Quaternion.LookRotation(heading);
            Vector3 start = new Vector3(-22f, 0, -RimZ + 0.5f);
            const float span = 10f;
            const int spans = 12;
            var random = new System.Random(5);
            aqueduct.Block(start + heading * 2f + Vector3.up * -0.4f, new Vector3(3.7f, 0.7f, 4.2f), facing);
            for (int i = 0; i <= spans; i++)
            {
                Vector3 pier = start + heading * (i * span + 4f);
                float deck = -0.35f - i * 0.22f;
                bool broken = i >= 10;
                float pierTop = broken ? deck - 3f - (i - 9) * 7f : deck - 0.6f;
                aqueduct.Block(pier + Vector3.up * ((pierTop - 62f) / 2f), new Vector3(3.8f, pierTop + 62f, 2.4f), facing);
                aqueduct.Block(pier + Vector3.up * (deck - 14.6f), new Vector3(4.3f, 0.6f, 3.0f), facing);
                if (i == spans || broken) continue;

                Vector3 mid = pier + heading * (span / 2f);
                // Upper arcade, deck and parapets.
                Arch(mid + Vector3.up * (deck - 4.6f), facing, 3.8f, 13);
                Arch(mid + Vector3.up * (deck - 18.5f), facing, 3.8f, 13);
                aqueduct.Block(mid + Vector3.up * (deck - 0.35f), new Vector3(3.7f, 0.7f, span + 0.02f), facing);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (random.Next(0, 5) == 0) continue;
                    aqueduct.Block(mid + facing * new Vector3(side * 1.65f, deck + 0.35f, 0), new Vector3(0.36f, 0.7f, span - 0.6f), facing);
                }
            }
            // Fallen stones on the last standing pier.
            Vector3 end = start + heading * (10 * span + 4f);
            aqueduct.Block(end + Vector3.up * -3.2f, new Vector3(2.6f, 1.1f, 2.9f), facing * Quaternion.Euler(14, 22, 8));
        }

        private void Arch(Vector3 center, Quaternion facing, float radius, int stones)
        {
            for (int i = 0; i < stones; i++)
            {
                float angle = -90f + (i + 0.5f) * 180f / stones;
                var tilt = facing * Quaternion.Euler(-angle, 0, 0);
                Vector3 radial = tilt * Vector3.up;
                aqueduct.Block(center + radial * radius, new Vector3(3.3f, 0.75f, 2f * Mathf.PI * radius / (2 * stones) + 0.05f), tilt);
            }
        }

        // ---------------------------------------------------------------- the Gate of the Rift

        private void Gate()
        {
            // Spur of rock the gate stands on, with a broken bridge back to the terrace.
            var spur = Island(9.5f, 1.9f, 77);
            Place(spur, "Gate spur", rock, new Vector3(GateCenter.x, -0.4f, 0), false);
            var paveTop = Disc(8.6f, 24);
            Place(paveTop, "Gate dais", paving, new Vector3(GateCenter.x, -0.33f, 0), false);
            for (float x = RimX - 0.4f; x < GateCenter.x - 7.5f; x += 1.6f)
            {
                if (Mathf.Abs(x - 32.2f) < 0.9f) continue;                           // the broken gap
                gateStone.Block(new Vector3(x + 0.8f, -0.55f, 0), new Vector3(1.56f, 0.9f, 4.2f), Quaternion.identity);
                gateStone.Block(new Vector3(x + 0.8f, 0.05f, 2.0f), new Vector3(1.56f, 0.4f, 0.3f), Quaternion.identity);
                gateStone.Block(new Vector3(x + 0.8f, 0.05f, -2.0f), new Vector3(1.56f, 0.4f, 0.3f), Quaternion.identity);
            }

            // The ring itself: voussoirs with bronze bands, keystones, missing stones that float nearby.
            var plane = Quaternion.Euler(0, 90, 0);                                  // ring plane faces the court (-X)
            const int stones = 44;
            int[] missing = { 6, 7, 19, 30, 31 };
            var fragments = new List<(int index, float angle)>();
            for (int i = 0; i < stones; i++)
            {
                float angle = i * 360f / stones;
                var tilt = plane * Quaternion.Euler(0, 0, angle);
                Vector3 radial = tilt * Vector3.up;
                if (System.Array.IndexOf(missing, i) >= 0)
                {
                    fragments.Add((i, angle));
                    continue;
                }
                bool key = i % 11 == 0;
                gateStone.Block(GateCenter + radial * GateRadius, new Vector3(1.48f, key ? 2.3f : 1.7f, key ? 2.6f : 2.1f), tilt);
                gateBrass.Block(GateCenter + radial * (GateRadius - 0.9f), new Vector3(1.42f, 0.12f, 2.3f), tilt);
                gateBrass.Block(GateCenter + radial * (GateRadius + 0.92f), new Vector3(1.42f, 0.1f, 2.2f), tilt);
                gateLight.Block(GateCenter + radial * (GateRadius - 1.02f), new Vector3(1.2f, 0.05f, 0.5f), tilt);
                if (key)
                    gateBrass.Block(GateCenter + radial * (GateRadius + 1.35f), new Vector3(0.5f, 0.5f, 0.5f), tilt * Quaternion.Euler(0, 45, 0));
            }

            // Buttresses carry the ring down onto the dais.
            for (int side = -1; side <= 1; side += 2)
            {
                var lean = Quaternion.Euler(side * -16f, 0, 0);
                gateStone.Block(GateCenter + new Vector3(0, -8.2f, side * 6.4f), new Vector3(3.2f, 6.2f, 2.6f), lean);
                gateStone.Block(GateCenter + new Vector3(0, -11.2f, side * 7.4f), new Vector3(4.2f, 1.1f, 3.8f), Quaternion.identity);
                gateBrass.Block(GateCenter + new Vector3(0, -5.3f, side * 5.6f), new Vector3(3.3f, 0.16f, 2.7f), lean);
            }

            // Floating fragments: each its own transform so the ambience can drift it.
            foreach (var (index, angle) in fragments)
            {
                var piece = new Masonry();
                var tilt = Quaternion.Euler(0, 0, angle);
                piece.Block(Vector3.zero, new Vector3(1.48f, 1.7f, 2.1f), Quaternion.identity);
                piece.Block(Vector3.down * 0.9f, new Vector3(1.42f, 0.12f, 2.3f), Quaternion.identity);
                var go = new GameObject("Drifting voussoir " + index);
                go.transform.SetParent(root, false);
                Vector3 radial = plane * tilt * Vector3.up;
                go.transform.localPosition = GateCenter + radial * (GateRadius + 1.6f + index % 3) + Vector3.left * (1.5f + index % 2 * 2f);
                go.transform.localRotation = plane * tilt * Quaternion.Euler(index * 7f, index * 13f, 9f);
                Own(piece.Finish(go.transform, "Voussoir", rock));
                ambience.Drift(go.transform, 0.5f + index % 3 * 0.25f, 7f + index % 4, index * 0.7f, 6f);
            }

            // The tear, its halo and a beam of rift light that marks the gate from anywhere in the arena.
            var tear = Resources.Load<Shader>("Rift");
            if (tear != null)
            {
                var tearMat = Own(new Material(tear) { name = "Rift tear" });
                var disc = Quad(2f * (GateRadius - 0.95f), 2f * (GateRadius - 0.95f));
                Place(disc, "Rift tear", tearMat, GateCenter, false, plane);
                ambience.Pulse(tearMat, "_Intensity", 1f, 0.12f, 0.9f);
            }
            var halo = GlowMaterial(new Color(0.1f, 0.55f, 0.7f, 0.55f), softDot);
            Place(Quad(44f, 44f), "Rift halo", halo, GateCenter + Vector3.right * 1.2f, false, Quaternion.Euler(0, -90, 0));
            var beam = GlowMaterial(new Color(0.25f, 1.2f, 1.5f, 0.7f), beamShape);
            for (int i = 0; i < 2; i++)
                Place(Quad(3.4f, 170f), "Rift beam", beam, GateCenter + Vector3.up * 85f, false, Quaternion.Euler(0, -90 + 90 * i, 0));
            ambience.Pulse(beam, "_Color", new Color(0.25f, 1.2f, 1.5f, 0.7f), 0.25f, 0.35f, true);

            var light = new GameObject("Rift glow", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = GateCenter + new Vector3(-3.5f, -2f, 0);
            light.type = LightType.Point;
            light.color = new Color32(96, 226, 255, 255);
            light.range = 58f;
            light.intensity = 150f;
            light.shadows = LightShadows.None;
            ambience.Flicker(light, 0.12f, 0.8f);

            Motes(GateCenter, 13f, 160, new Color(0.35f, 0.9f, 1f, 1f), new Color(0.6f, 0.35f, 1f, 1f), true);
        }

        // ---------------------------------------------------------------- braziers

        private void Brazier(Vector3 at, int index)
        {
            terraceTrim.Block(at + Vector3.up * 0.08f, new Vector3(1.3f, 0.16f, 1.3f), Quaternion.identity);
            terraceStone.Block(at + Vector3.up * 0.62f, new Vector3(0.72f, 1.0f, 0.72f), Quaternion.Euler(0, 45, 0));
            terraceTrim.Block(at + Vector3.up * 1.16f, new Vector3(0.96f, 0.12f, 0.96f), Quaternion.Euler(0, 45, 0));
            for (int i = 0; i < 8; i++)
            {
                var around = Quaternion.Euler(0, i * 45f, 0);
                terraceBrass.Block(at + Vector3.up * 1.42f + around * Vector3.forward * 0.52f, new Vector3(0.44f, 0.36f, 0.08f), around * Quaternion.Euler(-24, 0, 0));
            }
            terraceBrass.Block(at + Vector3.up * 1.26f, new Vector3(0.72f, 0.1f, 0.72f), Quaternion.Euler(0, 22.5f, 0));
            var coals = Disc(0.42f, 10);
            Place(coals, "Embers bed", arena.Palette(SkyDome.MaterialColor(new Color(2.4f, 0.75f, 0.18f)), true), at + Vector3.up * 1.33f, false);

            var flame = new GameObject("Brazier flame", typeof(ParticleSystem));
            flame.transform.SetParent(root, false);
            flame.transform.localPosition = at + Vector3.up * 1.36f;
            flame.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var system = flame.GetComponent<ParticleSystem>();
            var main = system.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.62f, 0.22f), new Color(1f, 0.42f, 0.12f));
            main.maxParticles = 70;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.08f;
            var emission = system.emission;
            emission.rateOverTime = 46f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 0.24f;
            var colour = system.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.15f), 0.35f), new GradientColorKey(new Color(0.65f, 0.12f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.12f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(gradient);
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.15f));
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 1.6f;
            noise.scrollSpeed = 0.8f;
            var render = flame.GetComponent<ParticleSystemRenderer>();
            if (render == null) render = flame.AddComponent<ParticleSystemRenderer>();
            render.sharedMaterial = GlowMaterial(new Color(2.4f, 1.5f, 0.9f, 1f), softDot);
            render.shadowCastingMode = ShadowCastingMode.Off;
            render.receiveShadows = false;
            system.Play();

            var light = new GameObject("Brazier light", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = at + Vector3.up * 2.1f;
            light.type = LightType.Point;
            light.color = new Color32(255, 150, 72, 255);
            light.range = 13f;
            light.intensity = 9f;
            light.shadows = LightShadows.None;
            ambience.Flicker(light, 0.22f, 7f + index);
        }

        // ---------------------------------------------------------------- floating islands

        private void Islands()
        {
            // (centre, top radius, ruin type: 0 temple, 1 crystals, 2 arch)
            var list = new (Vector3 at, float radius, int kind)[]
            {
                (new Vector3(-34f, 7f, 41f), 7f, 0),
                (new Vector3(21f, 15f, 60f), 9f, 1),
                (new Vector3(66f, 6f, 30f), 5.5f, 2),
                (new Vector3(60f, 19f, -36f), 6.5f, 1),
                (new Vector3(-13f, 11f, -60f), 8f, 2),
                (new Vector3(-74f, 25f, 12f), 10f, 0),
                (new Vector3(9f, -5f, -42f), 4.2f, 1),
                (new Vector3(-48f, -3f, -30f), 5f, 0),
            };
            for (int i = 0; i < list.Length; i++)
            {
                var (at, radius, kind) = list[i];
                var holder = new GameObject("Floating island " + i).transform;
                holder.SetParent(root, false);
                holder.localPosition = at;
                holder.localRotation = Quaternion.Euler(0, i * 47f, 0);
                Place(Island(radius, 1.7f + (i % 3) * 0.2f, 100 + i), "Island rock", rock, Vector3.zero, false, Quaternion.identity, holder);
                Place(Disc(radius * 0.62f, 20), "Island plaza", paving, Vector3.up * 0.05f, false, Quaternion.identity, holder);

                var ruin = new Masonry();
                var random = new System.Random(31 + i);
                if (kind == 0)
                {
                    for (int p = 0; p < 5; p++)
                    {
                        float angle = p * 72f + random.Next(0, 20);
                        Vector3 spot = Quaternion.Euler(0, angle, 0) * Vector3.forward * radius * 0.55f;
                        float h = 1.5f + random.Next(0, 40) * 0.1f;
                        ruin.Block(spot + Vector3.up * h / 2f, new Vector3(0.9f, h, 0.9f), Quaternion.Euler(0, angle, 0));
                        if (p % 2 == 0)
                            ruin.Block(spot + Vector3.up * (h + 0.12f), new Vector3(1.2f, 0.24f, 1.2f), Quaternion.Euler(0, angle, 0));
                    }
                    ruin.Block(new Vector3(0.6f, 0.3f, -0.4f), new Vector3(3.4f, 0.6f, 1.2f), Quaternion.Euler(4, 30, 7));
                }
                else if (kind == 2)
                {
                    ruin.Block(new Vector3(-2.1f, 2.1f, 0), new Vector3(0.9f, 4.2f, 1.1f), Quaternion.identity);
                    ruin.Block(new Vector3(2.1f, 1.4f, 0), new Vector3(0.9f, 2.8f, 1.1f), Quaternion.Euler(0, 0, -4));
                    for (int s = 0; s < 6; s++)
                    {
                        float angle = 90f - s * 22f;
                        var tilt = Quaternion.Euler(0, 0, angle - 90f);
                        ruin.Block(new Vector3(0, 4.2f, 0) + tilt * Vector3.up * 2.1f, new Vector3(0.95f, 0.6f, 1.05f), tilt);
                    }
                }
                Own(ruin.Finish(holder, "Ruin", sandstone));

                if (kind == 1)
                {
                    Color crystal = i % 2 == 0 ? new Color(0.9f, 0.45f, 2.6f) : new Color(0.3f, 2.0f, 2.4f);
                    var cluster = new ProceduralMesh();
                    for (int c = 0; c < 6; c++)
                    {
                        float angle = c * 61f + random.Next(0, 30);
                        Vector3 spot = Quaternion.Euler(0, angle, 0) * Vector3.forward * (0.3f + c * 0.35f);
                        cluster.Crystal(spot, 0.35f + random.Next(0, 10) * 0.04f, 1.4f + random.Next(0, 25) * 0.1f,
                            Quaternion.Euler(random.Next(-18, 18), angle, random.Next(-18, 18)));
                    }
                    Place(cluster.Build("Crystals"), "Rift crystals", arena.Palette(SkyDome.MaterialColor(crystal), true), Vector3.zero, false, Quaternion.identity, holder);
                    Place(Quad(7f, 7f), "Crystal glow", GlowMaterial(new Color(crystal.r * 0.25f, crystal.g * 0.25f, crystal.b * 0.25f, 0.6f), softDot),
                        Vector3.up * 1.6f, false, Quaternion.Euler(0, 0, 0), holder).AddComponent<Billboard>();
                }
                ambience.Drift(holder, 0.35f + (i % 3) * 0.2f, 11f + i * 1.7f, i * 1.3f, 2.5f);
            }
        }

        // ---------------------------------------------------------------- distant world

        private void Peaks()
        {
            var shader = Resources.Load<Shader>("Distant");
            if (shader == null) return;
            var material = Own(new Material(shader) { name = "Distant peaks" });
            var mesh = new ProceduralMesh();
            var random = new System.Random(1234);
            float sunAngle = Mathf.Atan2(SkyDome.TowardSunDisc.x, SkyDome.TowardSunDisc.z) * Mathf.Rad2Deg;
            float gateAngle = 90f;
            // Far snowy range.
            for (int i = 0; i < 26; i++)
            {
                float angle = i * (360f / 26f) + random.Next(-6, 6);
                float distance = 260f + random.Next(0, 160);
                float height = 55f + random.Next(0, 95);
                float sunGap = Mathf.Abs(Mathf.DeltaAngle(angle, sunAngle));
                float gateGap = Mathf.Abs(Mathf.DeltaAngle(angle, gateAngle));
                if (sunGap < 10f) height *= 0.45f;                                  // keep the sunset open
                if (gateGap < 14f) height *= 0.55f;                                 // and the sky behind the gate
                Vector3 at = Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                mesh.Peak(at + Vector3.down * 70f, height + 70f, height * 1.05f + 40f, 26, random.Next(), random);
            }
            // Nearer mesas and needles rising from the cloud sea.
            for (int i = 0; i < 14; i++)
            {
                float angle = i * (360f / 14f) + 9f + random.Next(-8, 8);
                if (Mathf.Abs(Mathf.DeltaAngle(angle, gateAngle)) < 16f) continue;
                if (Mathf.Abs(Mathf.DeltaAngle(angle, sunAngle)) < 12f) continue;
                float distance = 115f + random.Next(0, 55);
                float height = 6f + random.Next(0, 26);
                Vector3 at = Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                mesh.Peak(at + Vector3.down * 60f, height + 60f, 14f + random.Next(0, 16), 18, random.Next(), random);
            }
            Place(mesh.Build("Distant peaks"), "Distant peaks", material, Vector3.zero, false);
        }

        private void CloudSea()
        {
            var shader = Resources.Load<Shader>("Mist");
            if (shader == null) return;
            var deep = Own(new Material(shader) { name = "Cloud sea" });
            deep.SetFloat("_Density", 0.94f);
            deep.SetFloat("_Scale", 0.011f);
            deep.SetVector("_Drift", new Vector4(1f, 0.3f, 0.016f, 0));      // ~1.5 m/s at this billow scale
            deep.renderQueue = (int)RenderQueue.Transparent - 61;
            var veil = Own(new Material(shader) { name = "Cloud veil" });
            veil.SetFloat("_Density", 0.5f);
            veil.SetFloat("_Scale", 0.022f);
            veil.SetVector("_Drift", new Vector4(-0.6f, 1f, 0.03f, 0));
            veil.SetVector("_Tint", new Vector4(1.06f, 1.02f, 1.04f, 1f));
            veil.renderQueue = (int)RenderQueue.Transparent - 60;
            Place(Ring(18f, 680f, 72, 7), "Cloud sea", deep, Vector3.up * -34f, false);
            Place(Ring(18f, 520f, 72, 7), "Cloud veil", veil, Vector3.up * -19f, false);
        }

        private void Dust()
        {
            Motes(new Vector3(0, 3.2f, 0), 22f, 90, new Color(1f, 0.78f, 0.5f, 0.75f), new Color(0.45f, 0.95f, 1f, 0.6f), false);
        }

        private void Motes(Vector3 center, float radius, int count, Color a, Color b, bool orbit)
        {
            // Particle colours are 8-bit, so the HDR boost that lets motes bloom lives on the material.
            float boost = orbit ? 2.6f : 1.25f;
            var material = GlowMaterial(new Color(boost, boost, boost, 1f), softDot);
            var go = new GameObject(orbit ? "Rift motes" : "Summit dust", typeof(ParticleSystem));
            go.transform.SetParent(root, false);
            go.transform.localPosition = center;
            go.transform.localRotation = orbit ? Quaternion.Euler(0, 90, 0) : Quaternion.identity;
            var system = go.GetComponent<ParticleSystem>();
            var main = system.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(orbit ? 5f : 7f, orbit ? 8f : 12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, orbit ? 0.4f : 0.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(orbit ? 0.12f : 0.035f, orbit ? 0.34f : 0.08f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.maxParticles = count;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = system.emission;
            emission.rateOverTime = count / (orbit ? 6.5f : 9.5f);
            var shape = system.shape;
            shape.shapeType = orbit ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Box;
            if (orbit)
                shape.radius = radius;
            else
                shape.scale = new Vector3(radius * 2f, 5.5f, radius * 1.7f);
            if (orbit)
            {
                var velocity = system.velocityOverLifetime;
                velocity.enabled = true;
                velocity.space = ParticleSystemSimulationSpace.Local;
                // Unity requires all three orbital axes in the same curve mode (two constants here);
                // a lone random-range Z axis logged an error every frame and disabled the orbit.
                velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
                velocity.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f);
                velocity.orbitalZ = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
                velocity.radial = new ParticleSystem.MinMaxCurve(-1.4f, -0.6f);
            }
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = orbit ? 0.6f : 0.25f;
            noise.frequency = 0.35f;
            var colour = system.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(gradient);
            var render = go.GetComponent<ParticleSystemRenderer>();
            if (render == null) render = go.AddComponent<ParticleSystemRenderer>();
            render.sharedMaterial = material;
            render.shadowCastingMode = ShadowCastingMode.Off;
            render.receiveShadows = false;
            system.Play();
        }

        // ---------------------------------------------------------------- helpers

        private void Finish(Masonry masonry, string name, Material material, bool shadows)
        {
            Own(masonry.Finish(root, name, material));
            var part = root.Find(name);
            if (part != null && !shadows)
                part.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private GameObject Place(Mesh mesh, string name, Material material, Vector3 position, bool shadows,
            Quaternion? rotation = null, Transform parent = null)
        {
            Own(mesh);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent != null ? parent : root, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        private Material GlowMaterial(Color color, Texture texture)
        {
            var shader = Resources.Load<Shader>("Glow");
            var material = Own(shader != null ? new Material(shader) : new Material(Resources.Load<Material>("DuelUnlit")));
            material.name = "Glow";
            material.SetTexture("_MainTex", texture);
            material.SetVector("_Color", color);              // vector: authored in linear HDR, no gamma decode
            return material;
        }

        private static Texture2D RadialTexture(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Soft dot", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (0.35f + 0.65f * a);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Texture2D BeamTexture(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, true) { name = "Beam", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float across = Mathf.Abs((x + 0.5f) / width * 2f - 1f);
                    float along = (y + 0.5f) / height;
                    float core = Mathf.Exp(-across * across * 9f) + 0.6f * Mathf.Exp(-across * 14f);
                    float fade = Mathf.SmoothStep(0f, 1f, along / 0.08f) * Mathf.Pow(1f - along, 1.6f);
                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(core * fade) * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Mesh Quad(float width, float height)
        {
            var mesh = new ProceduralMesh();
            mesh.Add(new Vector3(-width / 2, -height / 2, 0), new Vector2(0, 0), Color.white);
            mesh.Add(new Vector3(width / 2, -height / 2, 0), new Vector2(1, 0), Color.white);
            mesh.Add(new Vector3(width / 2, height / 2, 0), new Vector2(1, 1), Color.white);
            mesh.Add(new Vector3(-width / 2, height / 2, 0), new Vector2(0, 1), Color.white);
            mesh.Quad(0, 3, 2, 1);
            return mesh.Build("Quad");
        }

        private static Mesh Disc(float radius, int segments)
        {
            var mesh = new ProceduralMesh();
            mesh.Add(Vector3.zero, new Vector2(0, 0), Color.white);
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var p = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * radius * (0.92f + 0.08f * Mathf.PerlinNoise(i * 0.7f, radius));
                mesh.Add(p, new Vector2(p.x, p.z) / 3f, Color.white);
            }
            for (int i = 0; i < segments; i++)
                mesh.Triangle(0, i + 1, i + 2);
            return mesh.Build("Disc");
        }

        private static Mesh Ring(float inner, float outer, int segments, int rings)
        {
            var mesh = new ProceduralMesh();
            for (int r = 0; r <= rings; r++)
            {
                float t = (float)r / rings;
                float radius = Mathf.Lerp(inner, outer, t * t);
                for (int i = 0; i <= segments; i++)
                {
                    float a = i * Mathf.PI * 2f / segments;
                    mesh.Add(new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * radius, new Vector2(i, r), Color.white);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < segments; i++)
                {
                    int a = r * (segments + 1) + i, b = a + 1, c = a + segments + 1, d = c + 1;
                    mesh.Quad(a, c, d, b);
                }
            var built = mesh.Build("Cloud ring");
            built.bounds = new Bounds(Vector3.zero, new Vector3(outer * 2f, 10f, outer * 2f));
            return built;
        }

        /// <summary>Inverted rocky cone: flat top at y = 0, jagged underside tapering to a point.</summary>
        private static Mesh Island(float radius, float depthRatio, int seed)
        {
            var mesh = new ProceduralMesh();
            const int segments = 26;
            float[,] rows = { { 0f, 1f }, { -0.18f, 1.02f }, { -0.45f, 0.9f }, { -0.85f, 0.7f }, { -1.25f, 0.45f }, { -1.6f, 0.2f } };
            int count = rows.GetLength(0);
            for (int r = 0; r < count; r++)
                for (int i = 0; i <= segments; i++)
                {
                    float a = i * Mathf.PI * 2f / segments;
                    float n = Mathf.PerlinNoise(seed * 0.37f + i * 0.45f, r * 0.9f);
                    float rr = radius * rows[r, 1] * (0.82f + 0.36f * n);
                    float y = rows[r, 0] * radius * depthRatio / 1.6f * (r == 0 ? 0f : 1f) + (r > 0 ? (n - 0.5f) * radius * 0.18f : 0f);
                    var p = new Vector3(Mathf.Sin(a) * rr, y, Mathf.Cos(a) * rr);
                    mesh.Add(p, new Vector2(i * 2f * Mathf.PI * radius / segments / 5f, y / 5f), Color.white);
                }
            int tip = mesh.Add(new Vector3(0, -radius * depthRatio * 1.15f, 0), new Vector2(0, -radius / 2f), Color.white);
            int cap = mesh.Add(Vector3.zero, Vector2.zero, Color.white);
            for (int r = 0; r < count - 1; r++)
                for (int i = 0; i < segments; i++)
                {
                    int a = r * (segments + 1) + i, b = a + 1, c = a + segments + 1, d = c + 1;
                    mesh.Quad(a, c, d, b);
                }
            int last = (count - 1) * (segments + 1);
            for (int i = 0; i < segments; i++)
            {
                mesh.Triangle(last + i + 1, last + i, tip);
                mesh.Triangle(cap, i, i + 1);
            }
            return mesh.Build("Island");
        }
    }

    /// <summary>Minimal mesh accumulator for the procedural rock, peaks and cards.</summary>
    internal sealed class ProceduralMesh
    {
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> indices = new List<int>();

        public int Add(Vector3 point, Vector2 uv, Color color)
        {
            points.Add(point);
            uvs.Add(uv);
            colors.Add(color);
            return points.Count - 1;
        }

        public void Triangle(int a, int b, int c)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
        }

        public void Quad(int a, int b, int c, int d)
        {
            Triangle(a, b, c);
            Triangle(a, c, d);
        }

        /// <summary>Elongated hexagonal bipyramid.</summary>
        public void Crystal(Vector3 basePoint, float radius, float height, Quaternion rotation)
        {
            int bottom = Add(basePoint + rotation * Vector3.down * 0.15f, Vector2.zero, Color.white);
            int top = Add(basePoint + rotation * Vector3.up * height, Vector2.one, Color.white);
            int first = points.Count;
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                Add(basePoint + rotation * new Vector3(Mathf.Cos(a) * radius, height * 0.62f, Mathf.Sin(a) * radius), new Vector2(i / 6f, 0.6f), Color.white);
            }
            for (int i = 0; i < 6; i++)
            {
                int a = first + i, b = first + (i + 1) % 6;
                Triangle(b, a, top);
                Triangle(a, b, bottom);
            }
        }

        /// <summary>Ridged mountain: rings tapering to a slightly offset summit, vertex colour carries cavity and snow bias.</summary>
        public void Peak(Vector3 basePoint, float height, float baseRadius, int segments, int seed, System.Random random)
        {
            const int rings = 7;
            int start = points.Count;
            float ridgePhase = seed % 1000 * 0.013f;
            Vector3 summitShift = new Vector3((float)random.NextDouble() - 0.5f, 0, (float)random.NextDouble() - 0.5f) * baseRadius * 0.35f;
            for (int r = 0; r <= rings; r++)
            {
                float t = (float)r / rings;                                          // 0 base .. 1 summit
                float radius = baseRadius * Mathf.Pow(1f - t, 1.15f) + 0.4f;
                float y = height * Mathf.Pow(t, 0.85f);
                for (int i = 0; i <= segments; i++)
                {
                    float a = i * Mathf.PI * 2f / segments;
                    float ridge = Mathf.Abs(Mathf.Sin(a * 3f + ridgePhase)) * 0.35f + Mathf.PerlinNoise(a * 1.7f + ridgePhase, t * 3f + ridgePhase) * 0.55f;
                    float rr = radius * (0.65f + ridge);
                    Vector3 p = basePoint + summitShift * t + new Vector3(Mathf.Sin(a) * rr, y, Mathf.Cos(a) * rr);
                    float cavity = Mathf.Lerp(0.55f, 1f, ridge) * Mathf.Lerp(0.7f, 1f, t);
                    float snow = Mathf.PerlinNoise(a * 2.3f + ridgePhase, t * 5f) - 0.5f;
                    Add(p, new Vector2(i, r), new Color(cavity, snow, 0, 1));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < segments; i++)
                {
                    int a = start + r * (segments + 1) + i, b = a + 1, c = a + segments + 1, d = c + 1;
                    Quad(a, b, d, c);
                }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>Turns a quad to face the active camera around its local up axis.</summary>
    internal sealed class Billboard : MonoBehaviour
    {
        private static Camera viewer;

        private void LateUpdate()
        {
            if (viewer == null || !viewer.isActiveAndEnabled)
                viewer = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
            var camera = viewer;
            if (camera == null) return;
            Vector3 away = transform.position - camera.transform.position;
            if (away.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }
    }
}
