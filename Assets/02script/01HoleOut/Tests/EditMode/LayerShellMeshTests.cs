using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    public class LayerShellMeshTests
    {
        const string VisualsPath = "Assets/07data/HoleOutVisuals.asset";

        static void AssertValidMesh(Mesh mesh)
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
            for (int i = 0; i < tris.Length; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                var face = Vector3.Cross(b - a, c - a);
                if (face.sqrMagnitude < 1e-10f) continue;
                var avgNormal = norms[tris[i]] + norms[tris[i + 1]] + norms[tris[i + 2]];
                Assert.Greater(Vector3.Dot(face, avgNormal), 0f, $"{mesh.name} triangle {i / 3} winding flipped");
            }
        }

        [Test]
        public void BuildMesh_ConcaveShapes_ValidWindingAndOpenAroundHole()
        {
            // Ô đầu tiên của mỗi hình là ô chứa hố (góc L, giao điểm T, tâm dấu cộng): thân khối thu nhỏ quanh tâm hố
            // nên hình phải nhìn thấy hết viền từ điểm này, giống vị trí hố trong prefab khối.
            var shapes = new[]
            {
                new[] { Vector2.zero }, // 1x1
                new[] { new Vector2(-0.5f, -0.5f), new Vector2(-0.5f, 0.5f), new Vector2(0.5f, -0.5f) }, // L
                new[] { new Vector2(0f, -0.5f), new Vector2(-1f, -0.5f), new Vector2(1f, -0.5f), new Vector2(0f, 0.5f) }, // T
                new[] { Vector2.zero, Vector2.left, Vector2.right, Vector2.up, Vector2.down }, // Plus
            };
            foreach (var cells in shapes)
            {
                var mesh = LayerShell.BuildMesh(cells, 0.425f, cells[0]);
                try
                {
                    AssertValidMesh(mesh);
                    Assert.Less(mesh.bounds.max.y, 0.425f, "Vành phải thấp hơn thân khối để thân nhô lên giữa.");
                    foreach (var cell in cells)
                        Assert.IsFalse(HasTopTriangleCovering(mesh, cell), "Vành phải hở ở tâm ô " + cell + " để lộ thân khối.");
                }
                finally { Object.DestroyImmediate(mesh); }
            }
        }

        [Test]
        public void LayerPrefabs_WiredInVisualsWithAllSevenShapeMeshes()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            Assert.IsNotNull(visuals);
            Assert.IsNotNull(visuals.layer.shellPrefab, "HoleOutVisuals thiếu LayerShell prefab.");
            Assert.IsNotNull(visuals.layer.peelPrefab, "HoleOutVisuals thiếu LayerPeel prefab.");
            var shell = visuals.layer.shellPrefab;
            Assert.IsNotNull(shell.Renderer);
            Assert.IsNotNull(shell.Renderer.sharedMaterial);
            AssertValidMesh(shell.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(1, 1)));
            AssertValidMesh(shell.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(2, 1)));
            AssertValidMesh(shell.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(1, 3)));
            AssertValidMesh(shell.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(1, 4)));
            AssertValidMesh(shell.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(4, 1)));
            AssertValidMesh(shell.FindPresetMesh(BlockShape.Rectangle, new Vector2Int(2, 2)));
            AssertValidMesh(shell.FindPresetMesh(BlockShape.L, new Vector2Int(2, 2)));
            AssertValidMesh(shell.FindPresetMesh(BlockShape.T, new Vector2Int(3, 2)));
            AssertValidMesh(shell.FindPresetMesh(BlockShape.Plus, new Vector2Int(3, 3)));
        }

        [TestCase("1x1", BlockShape.Rectangle, 1, 1), TestCase("L", BlockShape.L, 2, 2), TestCase("T", BlockShape.T, 3, 2)]
        public void Attach_ShrinksBodyAroundHole_ThenPeelRestores(string prefabName, BlockShape shape, int w, int h)
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            var blockPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03prefab/Gameplay/BoardBlock_" + prefabName + ".prefab");
            var block = Object.Instantiate(blockPrefab).GetComponent<BoardBlockRig>();
            try
            {
                var solid = block.solid.transform;
                var scale = solid.localScale;
                var position = solid.localPosition;
                var hole = block.HoleWorldPosition;
                var holeOnBody = solid.InverseTransformPoint(hole);

                // Không gắn prefab/particle mảnh vỡ để test không để lại object trong scene.
                var settings = new LayerSettings { coreScale = visuals.layer.coreScale };
                var shell = Object.Instantiate(visuals.layer.shellPrefab, solid.parent);
                shell.Attach(shape, new Vector2Int(w, h), block.solid, hole, null, Color.red, null, settings);

                Assert.AreEqual(scale.x * settings.coreScale, solid.localScale.x, 1e-4f, "Thân khối phải thu nhỏ theo mặt ngang.");
                Assert.AreEqual(scale.y, solid.localScale.y, 1e-4f, "Thân khối giữ nguyên chiều cao.");
                var holeAfter = solid.TransformPoint(holeOnBody);
                Assert.AreEqual(hole.x, holeAfter.x, 1e-3f, "Hố phải giữ đúng chỗ khi thân thu nhỏ.");
                Assert.AreEqual(hole.z, holeAfter.z, 1e-3f, "Hố phải giữ đúng chỗ khi thân thu nhỏ.");

                shell.Peel();
                Assert.AreEqual(scale, solid.localScale, "Phá vành phải trả thân khối về kích thước gốc.");
                Assert.AreEqual(position, solid.localPosition);
                Assert.IsTrue(shell == null, "Vành phải bị hủy sau khi phá.");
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
