using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    public class SelectionHighlightTests
    {
        const string VisualsPath = "Assets/07data/HoleOutVisuals.asset";

        static void AssertValidClosedHull(Mesh mesh)
        {
            Assert.IsNotNull(mesh);
            Assert.Greater(mesh.vertexCount, 0, mesh.name + " has no vertices");
            var tris = mesh.triangles;
            Assert.Greater(tris.Length, 0, mesh.name + " has no triangles");
            var verts = mesh.vertices;
            var norms = mesh.normals;
            for (int i = 0; i < verts.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(verts[i].x) || float.IsNaN(verts[i].y) || float.IsNaN(verts[i].z));
                Assert.Greater(norms[i].sqrMagnitude, 0.5f, $"{mesh.name} degenerate normal at {i}");
            }
            double signedVolume6 = 0;
            for (int i = 0; i < tris.Length; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                var face = Vector3.Cross(b - a, c - a);
                signedVolume6 += Vector3.Dot(a, face);
                if (face.sqrMagnitude < 1e-10f) continue;
                var avgNormal = norms[tris[i]] + norms[tris[i + 1]] + norms[tris[i + 2]];
                Assert.Greater(Vector3.Dot(face, avgNormal), 0f, $"{mesh.name} triangle {i / 3} winding flipped");
            }
            Assert.Greater(signedVolume6, 0.05, $"{mesh.name} must have positive outward volume");
        }

        [Test]
        public void BuildHullMesh_ConcaveAndConvexShapes_ClosedValidWindingWithoutNotchSpill()
        {
            var cases = new[]
            {
                (cells: new[] { Vector2.zero }, empty: new Vector2[0]),
                (cells: new[] { new Vector2(-0.5f, -0.5f), new Vector2(-0.5f, 0.5f), new Vector2(0.5f, -0.5f) },
                    empty: new[] { new Vector2(0.5f, 0.5f) }), // L
                (cells: new[] { new Vector2(-1f, -0.5f), new Vector2(0f, -0.5f), new Vector2(1f, -0.5f), new Vector2(0f, 0.5f) },
                    empty: new[] { new Vector2(-1f, 0.5f), new Vector2(1f, 0.5f) }), // T
                (cells: new[] { Vector2.zero, Vector2.left, Vector2.right, Vector2.up, Vector2.down },
                    empty: new[] { new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f) }), // Plus
            };

            foreach (var item in cases)
            {
                var mesh = BlockSelectionHighlight.BuildHullMesh(item.cells, 0.39f);
                try
                {
                    AssertValidClosedHull(mesh);
                    foreach (var cell in item.cells)
                        Assert.IsTrue(HasTopTriangleCovering(mesh, cell), "Nắp trên phải phủ tâm ô " + cell);
                    foreach (var outside in item.empty)
                        Assert.IsFalse(HasTopTriangleCovering(mesh, outside), "Nắp trên không được tràn ra góc lõm " + outside);
                }
                finally { Object.DestroyImmediate(mesh); }
            }
        }

        [Test]
        public void SelectionHighlightPrefab_WiredInVisualsWithAllSevenShapeMeshes()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            Assert.IsNotNull(visuals);
            Assert.IsNotNull(visuals.selectionHighlight, "HoleOutVisuals thiếu selectionHighlight settings.");
            Assert.IsNotNull(visuals.selectionHighlight.prefab, "HoleOutVisuals thiếu BlockSelectionHighlight prefab.");
            var hl = visuals.selectionHighlight.prefab;
            Assert.IsNotNull(hl.Renderer);
            Assert.IsNotNull(hl.Renderer.sharedMaterial);
            Assert.AreEqual("HoleOut/Block Highlight", hl.Renderer.sharedMaterial.shader.name);
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(1, 1)));
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(2, 1)));
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(1, 3)));
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(1, 4)));
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(4, 1)));
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(2, 2)));
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.L, new Vector2Int(2, 2)));
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.T, new Vector2Int(3, 2)));
            AssertValidClosedHull(hl.FindPresetMesh(BlockShape.Plus, new Vector2Int(3, 3)));
        }

        [TestCase("1x2", BlockShape.Rectangle, 2, 1, 1)]
        [TestCase("1x4", BlockShape.Rectangle, 4, 1, 1)]
        [TestCase("L", BlockShape.L, 2, 2, 2)]
        [TestCase("T", BlockShape.T, 3, 2, 3)]
        public void AttachAndHide_FollowsBlockOrientationAndReturnsToPool(string prefabName, BlockShape shape, int w, int h, int quarterTurns)
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            var blockPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03prefab/Gameplay/BoardBlock_" + prefabName + ".prefab");
            var pool = new GameObject("PoolRoot");
            var block = Object.Instantiate(blockPrefab).GetComponent<BoardBlockRig>();
            var hl = Object.Instantiate(visuals.selectionHighlight.prefab, pool.transform);
            try
            {
                block.ApplyOrientation(quarterTurns, new Vector2Int(w, h));
                hl.Init(pool.transform);
                Assert.IsFalse(hl.gameObject.activeSelf);

                hl.Attach(block, shape, new Vector2Int(w, h), visuals.selectionHighlight);
                hl.SetState(Color.red, 1f, 0.5f, visuals.selectionHighlight);

                Assert.IsTrue(hl.gameObject.activeSelf);
                Assert.AreEqual(block.visual, hl.transform.parent);
                Assert.Less(Quaternion.Angle(block.SolidLocalRotation, hl.transform.localRotation), 0.1f);

                var props = new MaterialPropertyBlock();
                hl.Renderer.GetPropertyBlock(props);
                Assert.Greater(props.GetFloat("_Intensity"), 0.5f);
                Assert.Greater(props.GetFloat("_OutlineWidth"), 0.01f);

                hl.SetState(Color.red, 0f, 0.6f, visuals.selectionHighlight);
                Assert.IsFalse(hl.gameObject.activeSelf);
                Assert.AreEqual(pool.transform, hl.transform.parent, "Khi tắt, highlight phải quay về gốc dùng chung.");
            }
            finally
            {
                Object.DestroyImmediate(block.gameObject);
                Object.DestroyImmediate(pool);
            }
        }

        [Test]
        public void BoardBlockRig_SetSelectGlow_UpdatesPropertyBlockAndSurvivesLookUpdate()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            var blockPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03prefab/Gameplay/BoardBlock_1x1.prefab");
            var block = Object.Instantiate(blockPrefab).GetComponent<BoardBlockRig>();
            try
            {
                var look = visuals.colors.Count > 0 ? visuals.colors[0] : new VisualsSO.ColorVisual { code = "R", color = Color.red };
                block.SetLook(look, false, 4);
                block.SetSelectGlow(0.55f);

                var renderer = block.solid.GetComponent<MeshRenderer>();
                var props = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(props);
                Assert.AreEqual(0.55f, props.GetFloat("_SelectGlow"), 1e-3f);

                // Cập nhật look mới vẫn giữ giá trị _SelectGlow hiện tại.
                var look2 = visuals.colors.Count > 1 ? visuals.colors[1] : new VisualsSO.ColorVisual { code = "B", color = Color.blue };
                block.SetLook(look2, false, 4);
                renderer.GetPropertyBlock(props);
                Assert.AreEqual(0.55f, props.GetFloat("_SelectGlow"), 1e-3f);

                block.SetSelectGlow(0f);
                renderer.GetPropertyBlock(props);
                Assert.AreEqual(0f, props.GetFloat("_SelectGlow"), 1e-5f);
            }
            finally { Object.DestroyImmediate(block.gameObject); }
        }

        static bool HasTopTriangleCovering(Mesh mesh, Vector2 pt)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                var a = v[t[i]]; var b = v[t[i + 1]]; var c = v[t[i + 2]];
                if (Vector3.Cross(b - a, c - a).y <= 1e-6f) continue;
                float Side(Vector3 p, Vector3 q) => (q.x - p.x) * (pt.y - p.z) - (q.z - p.z) * (pt.x - p.x);
                if (Side(a, b) <= 1e-6f && Side(b, c) <= 1e-6f && Side(c, a) <= 1e-6f) return true;
            }
            return false;
        }
    }
}
