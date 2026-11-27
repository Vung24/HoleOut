using HoleOut.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace HoleOut.Tests
{
    public class IceShellMeshTests
    {
        [Test]
        public void JoinedCells_HaveContinuousTopAndNoInternalWall()
        {
            var mesh = IceShell.BuildMesh(new[] { Vector2.zero, Vector2.right }, new Vector2(0.5f, 0), 0.015f, 0.5f);
            try
            {
                for (float x = -0.9f; x <= 0.9f; x += 0.1f)
                    Assert.IsTrue(HasTop(mesh, new Vector2(x, 0)), "Mặt băng bị hở ở x=" + x);
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i + 1]];
                    var c = vertices[triangles[i + 2]];
                    var normal = Vector3.Cross(b - a, c - a);
                    Assert.Greater(normal.sqrMagnitude, 1e-12f);
                    Assert.GreaterOrEqual(normal.y, -1e-6f, "Mặt vỏ phải hướng lên hoặc ra ngoài.");
                    if (Mathf.Abs(normal.y) > 1e-6f) continue;
                    Assert.IsFalse(Mathf.Abs(a.x) < 0.001f && Mathf.Abs(b.x) < 0.001f && Mathf.Abs(c.x) < 0.001f,
                        "Không dựng thành băng giữa hai ô liền nhau.");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void LShape_CoversOccupiedCellsAndLeavesEmptyCornerOpen()
        {
            var mesh = IceShell.BuildMesh(new[] { Vector2.zero, Vector2.up, Vector2.right }, Vector2.zero, 0.015f, 0.5f);
            try
            {
                Assert.IsTrue(HasTop(mesh, Vector2.zero));
                Assert.IsTrue(HasTop(mesh, Vector2.up));
                Assert.IsTrue(HasTop(mesh, Vector2.right));
                Assert.IsFalse(HasTop(mesh, Vector2.one));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void RoundedCorner_LeavesExtremeCornerEmpty()
        {
            var mesh = IceShell.BuildMesh(new[] { Vector2.zero }, Vector2.zero, 0.015f, 0.5f);
            try
            {
                Assert.IsTrue(HasTop(mesh, Vector2.zero));
                Assert.IsFalse(HasTop(mesh, new Vector2(0.51f, 0.51f)));
                Assert.IsTrue(HasTop(mesh, new Vector2(0.4f, 0.4f)));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        static bool HasTop(Mesh mesh, Vector2 point)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                var a = v[t[i]]; var b = v[t[i + 1]]; var c = v[t[i + 2]];
                if (Vector3.Cross(b - a, c - a).y <= 1e-6f) continue;
                float Side(Vector3 p, Vector3 q) => (q.x - p.x) * (point.y - p.z) - (q.z - p.z) * (point.x - p.x);
                if (Side(a, b) <= 1e-6f && Side(b, c) <= 1e-6f && Side(c, a) <= 1e-6f) return true;
            }
            return false;
        }
    }
}
