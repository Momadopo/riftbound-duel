using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftbound
{
    // Batch the architecture by material, retaining a consistent stone grain across differently sized blocks.
    internal sealed class Masonry
    {
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> indices = new List<int>();

        public void Block(Vector3 center, Vector3 size, Quaternion rotation)
        {
            var x = rotation * Vector3.right * size.x / 2;
            var y = rotation * Vector3.up * size.y / 2;
            var z = rotation * Vector3.forward * size.z / 2;
            Face(center + x, -z, y);
            Face(center - x, z, y);
            Face(center + y, x, -z);
            Face(center - y, x, z);
            Face(center + z, x, y);
            Face(center - z, -x, y);
        }

        private void Face(Vector3 center, Vector3 across, Vector3 up)
        {
            int start = points.Count;
            points.Add(center - across - up);
            points.Add(center + across - up);
            points.Add(center + across + up);
            points.Add(center - across + up);
            float u = across.magnitude * 2 / 3f;
            float v = up.magnitude * 2 / 3f;
            var seed = new Vector2(center.x * 0.29f, center.z * 0.17f);
            uv.Add(seed);
            uv.Add(seed + new Vector2(u, 0));
            uv.Add(seed + new Vector2(u, v));
            uv.Add(seed + new Vector2(0, v));
            indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
            indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
        }

        public Mesh Finish(Transform root, string name, Material surface)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(root, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = surface;
            return mesh;
        }
    }
}
