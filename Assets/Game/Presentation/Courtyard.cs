using System.Collections.Generic;
using UnityEngine;
using WorldPoint = System.Numerics.Vector2;

namespace Riftbound
{
    internal sealed class Courtyard
    {
        private readonly Masonry rock = new Masonry();
        private readonly Masonry limestone = new Masonry();
        private readonly Masonry brass = new Masonry();
        private readonly Masonry enamel = new Masonry();
        private readonly Masonry light = new Masonry();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly Transform root;
        private readonly Material granite;
        private readonly Material trim;
        private readonly Material sandstone;
        private readonly Material drapery;
        private Material floor;

        public Courtyard(DuelArena arena, Transform parent, ArenaAmbience ambience)
        {
            root = parent;
            granite = Resources.Load<Material>("BasaltSurface");
            sandstone = new Material(granite) { color = new Color(1.58f, 1.34f, 1.08f) };
            trim = new Material(Resources.Load<Material>("DuelLit")) { color = new Color32(222, 154, 73, 255) };
            trim.SetFloat("_Metallic", 0.29f);
            trim.SetFloat("_Smoothness", 0.43f);
            drapery = new Material(granite) { color = new Color32(70, 183, 201, 255) };
            BuildFloor(ambience);
            for (int i = 0; i < 4; i++) Side(i);
            Cover(ArenaLayout.NorthCover);
            Cover(ArenaLayout.SouthCover);
            Rubble();
            meshes.Add(rock.Finish(root, "Basalt galleries", granite));
            meshes.Add(limestone.Finish(root, "Carved lintels", sandstone));
            meshes.Add(brass.Finish(root, "Gilded edges", trim));
            meshes.Add(enamel.Finish(root, "Temple standards", drapery));
            // HDR so the pier beacons bloom; the Gate of the Rift itself lives in ArenaDressing.
            meshes.Add(light.Finish(root, "Rift filaments", arena.Palette(SkyDome.MaterialColor(new Color(0.55f, 2.4f, 2.9f)), true)));
        }

        private void BuildFloor(ArenaAmbience ambience)
        {
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            plane.name = "Inlaid flagstone court";
            plane.transform.SetParent(root, false);
            plane.layer = DuelArena.GeometryLayer;
            plane.transform.localScale = new Vector3(ArenaLayout.Width, 10, ArenaLayout.Width) / 10f;
            // A runtime copy, so the breathing inlay glow never writes back into the asset in the Editor.
            floor = new Material(Resources.Load<Material>("CourtInlaySurface")) { name = "Court floor" };
            var albedo = floor.GetTexture("_BaseMap");
            if (albedo != null) albedo.anisoLevel = 12;
            // Gold inlays stay dielectric: as full metal they mirrored the dim reflection probe and turned grey.
            // The build step may have assigned a metal map to the asset; clear it on the runtime copy.
            floor.DisableKeyword("_METALLICSPECGLOSSMAP");
            if (floor.HasProperty("_MetallicGlossMap")) floor.SetTexture("_MetallicGlossMap", null);
            floor.SetFloat("_Metallic", 0f);
            floor.SetFloat("_Smoothness", 0.32f);
            // Rift energy runs through the engraved channels of the ring and compass lines (CourtInlayGlow.png).
            var glow = Resources.Load<Texture2D>("CourtInlayGlow");
            if (glow != null && floor.HasProperty("_EmissionMap"))
            {
                var teal = SkyDome.MaterialColor(new Color(0.16f, 0.95f, 1.15f));
                floor.SetTexture("_EmissionMap", glow);
                floor.SetColor("_EmissionColor", teal);
                floor.EnableKeyword("_EMISSION");
                floor.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                ambience.Pulse(floor, "_EmissionColor", teal, 0.35f, 0.16f);
            }
            plane.GetComponent<MeshRenderer>().sharedMaterial = floor;
        }

        private void Side(int index)
        {
            var rotation = Quaternion.Euler(0, 90 * index, 0);
            float length = index % 2 == 0 ? ArenaLayout.Width : ArenaLayout.Depth;
            float edge = (index % 2 == 0 ? ArenaLayout.Depth : ArenaLayout.Width) / 2;
            var origin = rotation * new Vector3(0, 0, edge + 0.36f);
            ColliderBox(origin + Vector3.up * 0.65f, new Vector3(length + 0.72f, 1.3f, 0.72f), rotation);
            rock.Block(origin + Vector3.up * 0.59f, new Vector3(length + 0.6f, 1.18f, 0.72f), rotation);
            brass.Block(origin + Vector3.up * 1.14f, new Vector3(length + 0.68f, 0.07f, 0.78f), rotation);
            int sections = index % 2 == 0 ? 10 : 8;
            float span = length / sections;
            for (int i = 0; i < sections; i++)
            {
                var at = origin + rotation * Vector3.right * (i * span - length * 0.5f);
                limestone.Block(at + rotation * new Vector3(span / 2, 1.25f, 0), new Vector3(span - 0.025f, 0.16f, 0.88f), rotation);
                if (i % 2 == 0) Pier(at, rotation, i % 4 == 0);
            }
            Gallery(rotation, edge, index);
        }

        private void Pier(Vector3 at, Quaternion facing, bool beacon)
        {
            var basePoint = at + facing * Vector3.forward * 0.32f;
            rock.Block(basePoint + Vector3.up * 1.03f, new Vector3(1.12f, 2.06f, 1.12f), facing);
            limestone.Block(basePoint + Vector3.up * 2.08f, new Vector3(1.28f, 0.23f, 1.28f), facing);
            brass.Block(basePoint + Vector3.up * 1.85f, new Vector3(1.16f, 0.095f, 1.16f), facing);
            if (!beacon) return;
            brass.Block(basePoint + Vector3.up * 2.3f, new Vector3(0.74f, 0.2f, 0.74f), facing);
            var tip = basePoint + Vector3.up * 2.66f;
            light.Block(tip, Vector3.one * 0.38f, Quaternion.Euler(45, 0, 45));
            for (int i = 0; i < 4; i++)
                brass.Block(tip + Quaternion.Euler(0, i * 90, 0) * Vector3.forward * 0.36f, new Vector3(0.085f, 0.74f, 0.085f), facing);
        }

        private void Gallery(Quaternion facing, float edge, int side)
        {
            const float span = 7f;
            for (int i = -3; i <= 3; i++)
            {
                if (side % 2 == 1 && i == 0) continue;
                var at = facing * new Vector3(span * i, 0, edge + 6.8f);
                float height = side % 2 == 0 ? 6.7f : 4.9f;
                if (i == -3 || i == 3) height -= 1.4f;
                Pillar(at, facing, height);
                if (i >= -2 && i < 2 && (side % 2 == 0 || i == -2 || i == 1))
                    Arch(at + facing * new Vector3(span / 2, height, 0), facing);
                if (i % 2 != 0) Standard(at + facing * new Vector3(0, height - 0.72f, -0.85f), facing);
            }
        }

        private void Pillar(Vector3 at, Quaternion facing, float height)
        {
            rock.Block(at + Vector3.up * (height / 2 - 1), new Vector3(1.36f, height + 2, 1.36f), facing);
            for (int i = 0; i < 4; i++)
            {
                float size = 1.55f + i * 0.18f;
                limestone.Block(at + Vector3.up * (height - 0.62f + 0.18f * i), new Vector3(size, 0.17f, size), facing);
            }
            for (int i = -1; i <= 1; i++)
                brass.Block(at + facing * new Vector3(i * 0.46f, height / 2, -0.69f), new Vector3(0.045f, height - 1.34f, 0.07f), facing);
            brass.Block(at + Vector3.up * (height - 0.76f), new Vector3(1.51f, 0.13f, 1.51f), facing);
        }

        private void Arch(Vector3 center, Quaternion facing)
        {
            for (int i = 0; i < 17; i++)
            {
                var angle = facing * Quaternion.Euler(0, 0, (i - 8) * 180f / 17);
                var radial = angle * Vector3.up;
                var stone = i == 8 ? limestone : rock;
                stone.Block(center + radial * 3.48f, new Vector3(0.705f, i == 8 ? 1.58f : 1.1f, 1.24f), angle);
                brass.Block(center + radial * 2.9f, new Vector3(0.565f, 0.105f, 1.28f), angle);
            }
        }

        private void Standard(Vector3 top, Quaternion facing)
        {
            brass.Block(top, new Vector3(2.56f, 0.1f, 0.12f), facing);
            for (int i = -6; i <= 6; i++)
            {
                float height = 4.15f - Mathf.Abs(i) * 0.14f;
                var offset = new Vector3(i * 0.145f, -height / 2, 0.042f * Mathf.Sin(i * 1.7f));
                var cloth = Mathf.Abs(i) == 5 ? brass : enamel;
                cloth.Block(top + facing * offset, new Vector3(0.152f, height, 0.075f), facing);
            }
            var badge = top + facing * new Vector3(0, -1.64f, -0.11f);
            brass.Block(badge, new Vector3(0.83f, 0.83f, 0.05f), facing * Quaternion.Euler(0, 0, 45));
            enamel.Block(badge - facing * Vector3.forward * 0.04f, new Vector3(0.61f, 0.61f, 0.05f), facing * Quaternion.Euler(0, 0, 45));
        }

        private void Cover(WorldPoint point)
        {
            var basePoint = DuelArena.ToWorld(point);
            var facing = Quaternion.Euler(0, ArenaLayout.CoverAngle, 0);
            var size = new Vector3(ArenaLayout.CoverSize.X, ArenaLayout.CoverHeight, ArenaLayout.CoverSize.Y);
            var center = basePoint + Vector3.up * size.y / 2;
            ColliderBox(center, size, facing);
            rock.Block(center, size - new Vector3(0.08f, 0.06f, 0.08f), facing);
            for (int i = 0; i < 2; i++)
            {
                limestone.Block(basePoint + Vector3.up * (0.07f + i * 1.06f), new Vector3(size.x, 0.14f, size.z), facing);
                brass.Block(basePoint + Vector3.up * (0.17f + i * 0.86f), new Vector3(size.x, 0.05f, size.z), facing);
            }
            for (int side = -1; side <= 1; side += 2)
                for (int i = -1; i <= 1; i++)
                    brass.Block(center + facing * new Vector3(i, 0, side * 0.66f), new Vector3(0.38f, 0.38f, 0.06f), facing * Quaternion.Euler(0, 0, 45));
        }

        private void Rubble()
        {
            var random = new System.Random(73);
            for (int i = 0; i < 230; i++)
            {
                float scale = 0.025f + random.Next(100) * 0.0013f;
                var facing = Quaternion.Euler(0, 90 * (i % 4), 0);
                float edge = i % 2 == 0 ? ArenaLayout.Depth / 2 : ArenaLayout.Width / 2;
                var at = facing * new Vector3(random.Next(-143, 144) / 10f, 0, edge - random.Next(1, 85) / 100f);
                rock.Block(at, new Vector3(scale, scale * 0.48f, scale * 1.5f), Quaternion.Euler(18, i * 113, 7));
            }
        }

        private void ColliderBox(Vector3 center, Vector3 size, Quaternion orientation)
        {
            var wall = new GameObject("Court geometry", typeof(BoxCollider));
            wall.layer = DuelArena.GeometryLayer;
            wall.transform.SetParent(root, false);
            wall.transform.SetPositionAndRotation(center, orientation);
            wall.GetComponent<BoxCollider>().size = size;
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) Object.Destroy(mesh);
            Object.Destroy(trim);
            Object.Destroy(sandstone);
            Object.Destroy(drapery);
            Object.Destroy(floor);
        }
    }
}
