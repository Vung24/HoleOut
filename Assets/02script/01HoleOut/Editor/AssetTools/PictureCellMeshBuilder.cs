using System.Collections.Generic;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Dựng mesh ô màu trong tranh: mặt trên bo tròn rộng (cả mép lẫn góc) để mỗi ô nổi lên như một điểm ảnh,
    /// chân ô vuông dần để bốn ô gặp nhau vẫn kín, không lộ nền tối ở góc.
    /// Trục và kích thước giống mesh ngồi của prefab nhân vật (X/Y là mặt đáy, Z hướng lên, đáy tại Z = 0),
    /// khớp _HalfSize/_Height của shader "HoleOut/Picture Cell".
    /// </summary>
    public static class PictureCellMeshBuilder
    {
        const string MeshPath = "Assets/04art/Shared/Meshes/PictureCellTile.asset";
        const string VisualsPath = "Assets/07data/HoleOutVisuals.asset";

        /// <summary>Nửa bề ngang và chiều cao mesh, trùng giá trị mặc định của shader ô tranh.</summary>
        const float HalfSize = 0.39f;
        const float Height = 0.92f;
        /// <summary>Bán kính bo mép trên và góc, tính theo nửa bề ngang (0..1).</summary>
        const float RoundRatio = 0.6f;
        // Mỗi tranh vẽ vài trăm ô nhỏ trên màn hình: số đoạn giữ ở mức mắt không phân biệt được
        // để tổng tam giác của tranh không đè nặng GPU máy yếu.
        const int BevelSegments = 5;
        const int CornerSegments = 4;
        /// <summary>Số đoạn thân đứng: góc thân thu từ tròn (sát mép bo) về vuông (ở chân).</summary>
        const int WallSegments = 2;

        [MenuItem("Tools/HoleOut/Build Picture Cell Mesh")]
        static void BuildMenu()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (!mesh)
            {
                mesh = new Mesh { name = "PictureCellTile" };
                AssetDatabase.CreateAsset(mesh, MeshPath);
            }
            Fill(mesh);
            EditorUtility.SetDirty(mesh);

            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            if (visuals)
            {
                Undo.RecordObject(visuals, "Assign picture cell mesh");
                visuals.pictureCellMesh = mesh;
                EditorUtility.SetDirty(visuals);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Picture cell mesh built: " + MeshPath);
        }

        public static void Fill(Mesh mesh)
        {
            float r = HalfSize * RoundRatio;

            // Hướng pháp tuyến ngang quanh chu vi: mỗi góc một cung 90°, giữa các góc là cạnh thẳng.
            var dirs = new List<Vector2>();
            var signs = new List<Vector2>();
            var corners = new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(-1, -1), new Vector2(1, -1) };
            for (int c = 0; c < 4; c++)
            {
                float start = c * 90f;
                for (int i = 0; i <= CornerSegments; i++)
                {
                    float a = (start + 90f * i / CornerSegments) * Mathf.Deg2Rad;
                    dirs.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
                    signs.Add(corners[c]);
                }
            }
            int ringSize = dirs.Count;

            // Mỗi vòng: (nửa bề ngang ngoài, bán kính góc, độ cao, góc vát).
            var rings = new List<Vector4>();
            for (int i = 0; i <= WallSegments; i++)
            {
                float t = (float)i / WallSegments;
                rings.Add(new Vector4(HalfSize, r * t * t, (Height - r) * t, 0));
            }
            for (int i = 1; i <= BevelSegments; i++)
            {
                float a = i * Mathf.PI * 0.5f / BevelSegments;
                float k = r * Mathf.Cos(a);
                rings.Add(new Vector4(HalfSize - r + k, k, Height - r + r * Mathf.Sin(a), a));
            }

            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            foreach (var ring in rings)
            {
                float half = ring.x, radius = ring.y, z = ring.z, a = ring.w;
                for (int j = 0; j < ringSize; j++)
                {
                    var center = signs[j] * (half - radius);
                    var p = center + dirs[j] * radius;
                    verts.Add(new Vector3(p.x, p.y, z));
                    var n = new Vector3(dirs[j].x * Mathf.Cos(a), dirs[j].y * Mathf.Cos(a), Mathf.Sin(a));
                    normals.Add(n.normalized);
                    uvs.Add(new Vector2((float)j / ringSize, z / Height));
                }
            }

            var tris = new List<int>();
            for (int ri = 0; ri < rings.Count - 1; ri++)
            {
                int lo = ri * ringSize, hi = lo + ringSize;
                for (int j = 0; j < ringSize; j++)
                {
                    int jn = (j + 1) % ringSize;
                    AddTri(verts, normals, tris, lo + j, lo + jn, hi + jn);
                    AddTri(verts, normals, tris, lo + j, hi + jn, hi + j);
                }
            }

            // Nắp phẳng: quạt tam giác từ tâm tới vòng trên cùng.
            int capCenter = verts.Count;
            verts.Add(new Vector3(0, 0, Height));
            normals.Add(Vector3.forward);
            uvs.Add(new Vector2(0.5f, 1));
            int top = (rings.Count - 1) * ringSize;
            for (int j = 0; j < ringSize; j++)
                AddTri(verts, normals, tris, capCenter, top + j, top + (j + 1) % ringSize);

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
        }

        static void AddTri(List<Vector3> verts, List<Vector3> normals, List<int> tris, int a, int b, int c)
        {
            var cross = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
            if (cross.sqrMagnitude < 1e-12f) return; // bỏ tam giác suy biến ở góc vuông dưới chân
            // Unity coi mặt trước là mặt có Cross(b - a, c - a) cùng hướng pháp tuyến.
            if (Vector3.Dot(cross, normals[a] + normals[b] + normals[c]) < 0) { tris.Add(a); tris.Add(c); tris.Add(b); }
            else { tris.Add(a); tris.Add(b); tris.Add(c); }
        }
    }
}
