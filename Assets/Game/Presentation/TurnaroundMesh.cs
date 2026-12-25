using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Riftbound
{
    internal sealed class TurnaroundMesh : IDisposable
    {
        public sealed class PartData
        {
            public string Name;
            public Vector3 Pivot;
            public float RestZDeg;
            public bool AlphaClip;
            public bool Glow;            // emissive eye (flag bit 1)
            public float Metallic;
            public Mesh Mesh;
        }

        private readonly Dictionary<string, PartData> parts = new Dictionary<string, PartData>(StringComparer.Ordinal);
        private readonly List<Mesh> meshes = new List<Mesh>();

        public TurnaroundMesh(Hero hero)
        {
            var asset = Resources.Load<TextAsset>($"Fighters/H{(int)hero + 1:00}");
            if (asset == null)
                throw new InvalidOperationException($"Missing fighter mesh resource for {hero}.");
            LoadBinary(asset.bytes);
        }

        public static Texture2D Atlas(Hero hero) => Resources.Load<Texture2D>($"Fighters/H{(int)hero + 1:00}_Atlas");
        public static Texture2D Portrait(Hero hero) => Resources.Load<Texture2D>($"Fighters/H{(int)hero + 1:00}_Portrait");

        public bool TryGetPart(string name, out PartData part) => parts.TryGetValue(name, out part);

        public void Attach(Transform bone, string partName, Material solidMat, Material cutoutMat, Material metalMat,
            Material glowMat = null)
        {
            if (!parts.TryGetValue(partName, out var part))
                return;

            var filter = bone.gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = part.Mesh;
            var renderer = bone.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = part.Glow && glowMat != null ? glowMat
                : part.AlphaClip ? cutoutMat : (part.Metallic > 0.1f ? metalMat : solidMat);
            // Small facial detail parts (lids, brows, irises, eyes) never need to cast shadows.
            bool detail = part.Glow || IsFaceDetail(part.Name);
            renderer.shadowCastingMode = detail ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        public static bool IsFaceDetail(string name) =>
            name.StartsWith("Lid", StringComparison.Ordinal) || name.StartsWith("Brow", StringComparison.Ordinal)
            || name.StartsWith("Iris", StringComparison.Ordinal) || name == "Jaw" || name.StartsWith("EyeGlow", StringComparison.Ordinal);

        private void LoadBinary(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            byte[] magic = reader.ReadBytes(4);
            if (magic.Length != 4 || magic[0] != 'R' || magic[1] != 'B' || magic[2] != 'M' || magic[3] != '2')
                throw new InvalidDataException("Invalid Riftbound character mesh header.");

            int partCount = reader.ReadInt32();
            for (int p = 0; p < partCount; p++)
            {
                int nameLen = reader.ReadByte();
                string name = Encoding.UTF8.GetString(reader.ReadBytes(nameLen));
                Vector3 pivot = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                float restZDeg = reader.ReadSingle();
                byte flags = reader.ReadByte();
                float metallic = reader.ReadSingle();

                int vCount = reader.ReadInt32();
                var verts = ReadVector3Array(reader, vCount);
                var normals = ReadVector3Array(reader, vCount);
                var uvs = ReadVector2Array(reader, vCount);

                int iCount = reader.ReadInt32();
                var tris = new int[iCount];
                for (int i = 0; i < iCount; i++)
                    tris[i] = reader.ReadInt32();

                var mesh = new Mesh { name = name };
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                meshes.Add(mesh);

                parts[name] = new PartData
                {
                    Name = name,
                    Pivot = pivot,
                    RestZDeg = restZDeg,
                    AlphaClip = (flags & 1) != 0,
                    Glow = (flags & 2) != 0,
                    Metallic = metallic,
                    Mesh = mesh
                };
            }
        }

        private static Vector3[] ReadVector3Array(BinaryReader reader, int count)
        {
            var result = new Vector3[count];
            for (int i = 0; i < count; i++)
                result[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            return result;
        }

        private static Vector2[] ReadVector2Array(BinaryReader reader, int count)
        {
            var result = new Vector2[count];
            for (int i = 0; i < count; i++)
                result[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            return result;
        }

        public void Dispose()
        {
            foreach (var mesh in meshes)
                UnityEngine.Object.Destroy(mesh);
        }
    }
}
