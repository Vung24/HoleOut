using System.Collections.Generic;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Dựng hốc trống trên khay chờ dạng vành nổi: mặt vành + thành ngoài (submesh 0, đổi màu cảnh báo),
    /// thành trong (submesh 1) và đáy hốc (submesh 2). Mesh đường kính 1; DockView co theo dockSocketFill.
    /// dockSocketFill giữ vành nhỏ hơn hố một chút để hố đậu xuống che kín vành.
    /// </summary>
    public static class DockRingBuilder
    {
        const string SlotPrefabPath = "Assets/03prefab/Gameplay/HoleOutDockSlot.prefab";
        const string MeshPath = "Assets/04art/Gameplay/Meshes/HoleOutDockRing.asset";
        const string MaterialFolder = "Assets/04art/Gameplay/Materials";

        // Kích thước theo đường kính ngoài = 1.
        const float OuterRadius = 0.5f;
        const float InnerRadius = 0.385f;
        const float RimHeight = 0.12f;
        const float FloorHeight = 0.004f;
        const int Segments = 64;

        // Màu nền trước khi nhân ánh sáng của HoleOut/Surface; mặt vành ra cùng tông với viền khung tranh.
        static readonly Color RimColor = new Color(0.29f, 0.275f, 0.535f);
        static readonly Color WallColor = new Color(0.165f, 0.145f, 0.42f);
        static readonly Color FloorColor = new Color(0.05f, 0.03f, 0.125f);

        [MenuItem("Tools/HoleOut/Build Dock Ring")]
        public static void Build()
        {
            var root = PrefabUtility.LoadPrefabContents(SlotPrefabPath);
            try
            {
                Apply(root);
                PrefabUtility.SaveAsPrefabAsset(root, SlotPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("[HoleOut] Đã dựng hốc vành cho khay chờ.");
        }

        /// <summary>Thay mesh/material của renderer hốc trong prefab chỗ chờ (gọi cả khi Build Visuals dựng lại prefab).</summary>
        public static void Apply(GameObject slotRoot)
        {
            var socket = slotRoot.GetComponent<DockSocket>();
            var renderer = socket ? socket.Socket : null;
            if (!renderer) { Debug.LogWarning("[HoleOut] HoleOutDockSlot chưa có renderer hốc."); return; }
            var filter = renderer.GetComponent<MeshFilter>();
            filter.sharedMesh = LoadOrCreateMesh();
            renderer.sharedMaterials = new[]
            {
                SurfaceMaterial("HoleOutDockRing", RimColor),
                SurfaceMaterial("HoleOutDockRingWall", WallColor),
                SurfaceMaterial("HoleOutDockRingFloor", FloorColor),
            };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var t = renderer.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
        }

        static Material SurfaceMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("HoleOut/Surface"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Mesh LoadOrCreateMesh()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool create = !mesh;
            if (create) mesh = new Mesh { name = "HoleOutDockRing" };
            Fill(mesh);
            if (create)
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(MeshPath));
                AssetDatabase.CreateAsset(mesh, MeshPath);
            }
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static void Fill(Mesh mesh)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var rim = new List<int>();
            var wall = new List<int>();
            var floor = new List<int>();

            for (int i = 0; i < Segments; i++)
            {
                Vector3 a = Dir(i), b = Dir(i + 1);
                // Mặt vành (hướng lên).
                Quad(v, n, rim, a * InnerRadius + Vector3.up * RimHeight, a * OuterRadius + Vector3.up * RimHeight,
                    b * OuterRadius + Vector3.up * RimHeight, b * InnerRadius + Vector3.up * RimHeight, Vector3.up, Vector3.up);
                // Thành ngoài (hướng ra).
                Quad(v, n, rim, a * OuterRadius + Vector3.up * RimHeight, a * OuterRadius, b * OuterRadius,
                    b * OuterRadius + Vector3.up * RimHeight, a, b);
                // Thành trong (hướng vào tâm).
                Quad(v, n, wall, a * InnerRadius + Vector3.up * FloorHeight, a * InnerRadius + Vector3.up * RimHeight,
                    b * InnerRadius + Vector3.up * RimHeight, b * InnerRadius + Vector3.up * FloorHeight, -a, -b);
                // Đáy hốc.
                Tri(v, n, floor, Vector3.up * FloorHeight, a * InnerRadius + Vector3.up * FloorHeight,
                    b * InnerRadius + Vector3.up * FloorHeight, Vector3.up);
            }

            mesh.Clear();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(rim, 0);
            mesh.SetTriangles(wall, 1);
            mesh.SetTriangles(floor, 2);
            mesh.RecalculateBounds();
        }

        static Vector3 Dir(int i)
        {
            float angle = i * Mathf.PI * 2 / Segments;
            return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        }

        /// <summary>Tứ giác p0..p3; pháp tuyến na cho cạnh p0-p1, nb cho cạnh p2-p3 (mặt cong mượt).</summary>
        static void Quad(List<Vector3> v, List<Vector3> n, List<int> tris, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 na, Vector3 nb)
        {
            int s = v.Count;
            v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
            n.Add(na); n.Add(na); n.Add(nb); n.Add(nb);
            AddFacing(v, tris, s, s + 1, s + 2, (na + nb).normalized);
            AddFacing(v, tris, s, s + 2, s + 3, (na + nb).normalized);
        }

        static void Tri(List<Vector3> v, List<Vector3> n, List<int> tris, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 normal)
        {
            int s = v.Count;
            v.Add(p0); v.Add(p1); v.Add(p2);
            n.Add(normal); n.Add(normal); n.Add(normal);
            AddFacing(v, tris, s, s + 1, s + 2, normal);
        }

        /// <summary>Thêm tam giác theo chiều để mặt trước quay cùng hướng pháp tuyến.</summary>
        static void AddFacing(List<Vector3> v, List<int> tris, int a, int b, int c, Vector3 normal)
        {
            var face = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(face, normal) >= 0) { tris.Add(a); tris.Add(b); tris.Add(c); }
            else { tris.Add(a); tris.Add(c); tris.Add(b); }
        }
    }
}
