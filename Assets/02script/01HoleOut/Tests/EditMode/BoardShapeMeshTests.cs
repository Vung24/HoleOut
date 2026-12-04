using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    public class BoardShapeMeshTests
    {
        static bool[,] Mask(int w, int h, params (int x, int y)[] blocked)
        {
            var mask = new bool[w, h];
            foreach (var (x, y) in blocked) mask[x, y] = true;
            return mask;
        }

        static void AssertValidMesh(Mesh mesh, bool verifyWindingAgainstNormals = false)
        {
            Assert.IsNotNull(mesh);
            Assert.Greater(mesh.vertexCount, 0, mesh.name + " has no vertices");
            var tris = mesh.triangles;
            Assert.Greater(tris.Length, 0, mesh.name + " has no triangles");
            Assert.AreEqual(0, tris.Length % 3);
            var verts = mesh.vertices;
            var norms = mesh.normals;
            for (int i = 0; i < verts.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(verts[i].x) || float.IsNaN(verts[i].y) || float.IsNaN(verts[i].z), $"{mesh.name} NaN vertex {i}");
                Assert.IsFalse(float.IsInfinity(verts[i].x) || float.IsInfinity(verts[i].y) || float.IsInfinity(verts[i].z), $"{mesh.name} Inf vertex {i}");
            }
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                Assert.That(a, Is.InRange(0, verts.Length - 1));
                Assert.That(b, Is.InRange(0, verts.Length - 1));
                Assert.That(c, Is.InRange(0, verts.Length - 1));
                if (!verifyWindingAgainstNormals) continue;
                var face = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                if (face.sqrMagnitude < 1e-10f) continue;
                var avgNormal = norms[a] + norms[b] + norms[c];
                Assert.Greater(Vector3.Dot(face, avgNormal), 0f, $"{mesh.name} triangle {i / 3} winding flipped");
            }
        }

        [Test]
        public void CrossBoard_FourBlockedCorners_ProducesRoundedBaseSurfaceAndThick3DWall()
        {
            var mask = Mask(7, 6, (0, 0), (6, 0), (0, 5), (6, 5));
            var contours = BoardShapeMesh.ExtractContours(7, 6, mask, BoardSpace.BoardCell);
            Assert.AreEqual(1, contours.Count);
            Assert.IsFalse(contours[0].IsHole);
            Assert.AreEqual(12, contours[0].Points.Count, "Chữ thập bo 4 góc có 12 đỉnh vuông góc.");

            var gates = new[]
            {
                new GateData { color = "R", side = GateSide.Top, start = 2, len = 2 },
                new GateData { color = "B", side = GateSide.Left, start = 1, len = 2 }
            };
            var baseMesh = BoardShapeMesh.BuildBeveledPanel(contours, BoardRig.Margin, -0.118f, -0.001f, 0.035f, "Base");
            var surfaceMesh = BoardShapeMesh.BuildBeveledPanel(contours, BoardShapeMesh.SurfaceOffset, -0.008f, 0.001f, 0.004f, "Surface");
            var wallMesh = BoardShapeMesh.BuildRimWall(contours, gates, 7, 6, BoardSpace.BoardCell);
            try
            {
                AssertValidMesh(baseMesh);
                AssertValidMesh(surfaceMesh);
                AssertValidMesh(wallMesh, verifyWindingAgainstNormals: true);
                Assert.AreEqual(7 * BoardSpace.BoardCell + 2 * BoardRig.Margin, baseMesh.bounds.size.x, 0.01f);
                Assert.AreEqual(6 * BoardSpace.BoardCell + 2 * BoardRig.Margin, baseMesh.bounds.size.z, 0.01f);
                Assert.AreEqual(BoardRig.WallTop, wallMesh.bounds.max.y, 0.005f);
            }
            finally
            {
                Object.DestroyImmediate(baseMesh);
                Object.DestroyImmediate(surfaceMesh);
                Object.DestroyImmediate(wallMesh);
            }
        }

        [Test]
        public void InteriorHoleBoard_ProducesOuterAndHole3DWallsWithOutwardWinding()
        {
            var mask = Mask(6, 5, (2, 2), (3, 2));
            var contours = BoardShapeMesh.ExtractContours(6, 5, mask, BoardSpace.BoardCell);
            Assert.AreEqual(2, contours.Count);
            Assert.AreEqual(1, contours.Count(c => !c.IsHole));
            Assert.AreEqual(1, contours.Count(c => c.IsHole));

            var baseMesh = BoardShapeMesh.BuildBeveledPanel(contours, BoardRig.Margin, -0.118f, -0.001f, 0.035f, "Base");
            var wallMesh = BoardShapeMesh.BuildRimWall(contours, null, 6, 5, BoardSpace.BoardCell);
            try
            {
                AssertValidMesh(baseMesh);
                AssertValidMesh(wallMesh, verifyWindingAgainstNormals: true);
            }
            finally
            {
                Object.DestroyImmediate(baseMesh);
                Object.DestroyImmediate(wallMesh);
            }
        }

        [Test]
        public void AllCampaignLevels_BuildValidThick3DWallsMatchingGates()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            Assert.IsNotNull(campaign);
            Assert.GreaterOrEqual(campaign.levels.Count, 40);
            foreach (var level in campaign.levels)
            {
                var d = level.data;
                bool[,] mask = null;
                if (d.blockedCells != null && d.blockedCells.Count > 0)
                {
                    mask = new bool[d.boardWidth, d.boardHeight];
                    foreach (var p in d.blockedCells)
                        if (p.x >= 0 && p.x < d.boardWidth && p.y >= 0 && p.y < d.boardHeight) mask[p.x, p.y] = true;
                }

                var contours = BoardShapeMesh.ExtractContours(d.boardWidth, d.boardHeight, mask, BoardSpace.BoardCell);
                Assert.GreaterOrEqual(contours.Count, 1, level.name);

                var wallMesh = BoardShapeMesh.BuildRimWall(contours, d.gates, d.boardWidth, d.boardHeight, BoardSpace.BoardCell);
                Mesh baseMesh = null, surfaceMesh = null;
                try
                {
                    AssertValidMesh(wallMesh, verifyWindingAgainstNormals: true);
                    if (mask != null)
                    {
                        baseMesh = BoardShapeMesh.BuildBeveledPanel(contours, BoardRig.Margin, -0.118f, -0.001f, 0.035f, "Base");
                        surfaceMesh = BoardShapeMesh.BuildBeveledPanel(contours, BoardShapeMesh.SurfaceOffset, -0.008f, 0.001f, 0.004f, "Surface");
                        AssertValidMesh(baseMesh);
                        AssertValidMesh(surfaceMesh);
                    }
                }
                finally
                {
                    Object.DestroyImmediate(wallMesh);
                    if (baseMesh) Object.DestroyImmediate(baseMesh);
                    if (surfaceMesh) Object.DestroyImmediate(surfaceMesh);
                }
            }
        }

        [Test]
        public void BoardRig_UsesThick3DShapedFrameForBothBlockedAndRectangularBoards()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03prefab/Gameplay/HoleOutBoard.prefab").GetComponent<BoardRig>();
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>("Assets/07data/HoleOutVisuals.asset");
            var board = Object.Instantiate(prefab);
            try
            {
                board.SetSize(7, 6);
                board.ApplyBlockedCells(new List<GridPoint>
                {
                    new GridPoint { x = 0, y = 0 },
                    new GridPoint { x = 6, y = 0 },
                    new GridPoint { x = 0, y = 5 },
                    new GridPoint { x = 6, y = 5 }
                });
                board.ApplyGates(new[] { new GateData { color = "R", side = GateSide.Top, start = 2, len = 2 } }, new ColorPalette(visuals));
                Assert.IsFalse(board.frameArt.gameObject.activeSelf);
                var frame = board.trayRoot.Find("ShapedFrame");
                Assert.IsNotNull(frame);
                Assert.AreEqual(Vector3.zero, frame.localPosition);
                Assert.IsNull(board.transform.Find("InnerWalls"));
                Assert.IsFalse(board.cells[0].gameObject.activeSelf);

                board.ApplyBlockedCells(null);
                Assert.IsNotNull(board.trayRoot.Find("ShapedFrame"));
                Assert.IsFalse(board.frameArt.gameObject.activeSelf);
                Assert.IsTrue(board.cells[0].gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(board.gameObject);
            }
        }
    }
}
