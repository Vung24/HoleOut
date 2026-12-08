using System;
using System.Collections.Generic;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;

namespace HoleOut.EditorTools
{
    /// <summary>Tạo mặt, vai bo và thành khối từ cùng một tiết diện cong liên tục.</summary>
    public static class SoftBlockMeshBuilder
    {
        [Serializable]
        public class Settings
        {
            public float cornerRadius = 0.19f;
            public float shoulderWidth = 0.10f;
            public float shoulderHeight = 0.14f;
            public float smallHoleRadius = 0.324f;
            public float wideHoleRadius = 0.4536f;
            public float junctionHoleRadius = 0.3996f;
            public float tHoleRadius = 0.3564f;
            [Tooltip("Số góc chia đều quanh tâm hố (giữ miệng hố tròn). Góc bo của đường bao được thêm điểm riêng.")]
            public int radialSegments = 64;
        }

        const int FaceRows = 1;
        /// <summary>Độ lệch tối đa giữa đường bao cong và cạnh mesh (đơn vị mesh, một ô = 1).</summary>
        const float OutlineTolerance = 0.0015f;

        struct Edge
        {
            public Vector2 a, b;
            public Edge(Vector2 a, Vector2 b) { this.a = a; this.b = b; }
        }

        [MenuItem("Tools/HoleOut/Build Soft Block Meshes")]
        static void BuildMenu() => BakeAll(new Settings());

        public static void BakeAll(Settings settings)
        {
            var targets = new List<Mesh>();
            var prepared = new List<Mesh>();
            try
            {
                // Chuẩn bị đủ các hình trước khi ghi; 2×1 dùng chung mesh với 1×2, 3×1 với 1×3, 4×1 với 1×4.
                foreach (var shape in new[] { "1x1", "1x2", "1x3", "1x4", "2x2", "L", "T", "Plus" })
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03prefab/Gameplay/BoardBlock_" + shape + ".prefab");
                    if (!prefab) throw new InvalidOperationException("Thiếu prefab khối: " + shape);
                    var rig = prefab.GetComponent<BoardBlockRig>();
                    targets.Add(rig.solid.sharedMesh);
                    prepared.Add(Create(rig, settings));
                }
                for (int i = 0; i < targets.Count; i++)
                {
                    Undo.RecordObject(targets[i], "Update rounded block surface");
                    // Gán qua API Mesh để cập nhật cả dữ liệu và bộ đệm đang vẽ, giữ nguyên asset/GUID.
                    var target = targets[i]; var source = prepared[i];
                    target.Clear();
                    target.indexFormat = source.indexFormat;
                    target.vertices = source.vertices;
                    target.normals = source.normals;
                    target.colors = source.colors;
                    target.triangles = source.triangles;
                    target.bounds = source.bounds;
                    target.UploadMeshData(false);
                    EditorUtility.SetDirty(targets[i]);
                    AssetDatabase.SaveAssetIfDirty(targets[i]);
                }
            }
            finally
            {
                foreach (var mesh in prepared) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        public static Mesh Create(BoardBlockRig rig, Settings settings, float? heightOverride = null)
        {
            var source = rig.solid.sharedMesh;
            var serialized = new SerializedObject(rig);
            var center = rig.solid.transform.InverseTransformPoint(rig.visual.TransformPoint(serialized.FindProperty("holeCenter").vector3Value));
            var origin = new Vector2(center.x, center.z);
            var cells = new List<Vector2>();
            // Editor: các collider của prefab là dữ liệu ô để tạo đường bao; không tìm object trong scene.
            foreach (var box in rig.GetComponents<BoxCollider>())
            {
                var c = new Vector3(Mathf.Round(box.center.x * 2) * 0.5f, 0, Mathf.Round(box.center.z * 2) * 0.5f);
                var local = rig.solid.transform.InverseTransformPoint(rig.transform.TransformPoint(c));
                cells.Add(new Vector2(Mathf.Round(local.x * 2) * 0.5f, Mathf.Round(local.z * 2) * 0.5f));
            }
            var contour = Contour(cells);
            float height = heightOverride ?? (source.bounds.max.y - 0.035f);
            float holeRadius = settings.smallHoleRadius;
            if (cells.Count == 5) holeRadius = settings.junctionHoleRadius;
            else if (rig.size.x == 2 && rig.size.y == 2 && cells.Count == 4) holeRadius = settings.wideHoleRadius;
            else if (cells.Count == 4 && Mathf.Min(rig.size.x, rig.size.y) >= 2) holeRadius = settings.tHoleRadius;
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            // Góc chia đều giữ miệng hố tròn; chỗ đường bao cong (góc bo) được chia thêm tới khi lệch dưới ngưỡng,
            // cạnh thẳng không thừa điểm. Kiểm tra ở mép đáy và mép trong của vai (hai đường bao xa nhau nhất).
            float[] angles = SampleAngles(origin, Mathf.Max(32, settings.radialSegments), OutlineTolerance,
                Rounded(contour, 0.04f, settings.cornerRadius),
                Rounded(contour, 0.048f + settings.shoulderWidth, settings.cornerRadius));
            int segments = angles.Length;
            var bodyColor = Color.white;
            float bodyAlpha = -1;
            foreach (var color in source.colors)
                if (color.a > bodyAlpha) { bodyAlpha = color.a; bodyColor = color; }
            bodyColor.a = 1;
            float[] radii = new float[segments];

            void Connect(int first)
            {
                if (first == 0) return;
                int previous = first - segments;
                for (int i = 0; i < segments; i++)
                {
                    int j = (i + 1) % segments;
                    triangles.Add(previous + i); triangles.Add(first + i); triangles.Add(first + j);
                    triangles.Add(previous + i); triangles.Add(first + j); triangles.Add(previous + j);
                }
            }

            void BoundaryRing(float inset, float y, float outwardWeight, float upWeight)
            {
                var path = Rounded(contour, 0.04f + inset, settings.cornerRadius);
                int first = vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    float angle = angles[i];
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    float radius = Intersect(origin, direction, path, out Vector2 outward);
                    radii[i] = radius;
                    var q = origin + direction * radius;
                    vertices.Add(new Vector3(q.x, y, q.y)); colors.Add(bodyColor);
                    normals.Add(new Vector3(outward.x * outwardWeight, upWeight, outward.y * outwardWeight).normalized);
                }
                Connect(first);
            }

            void CircleRing(float radius, float y, float alpha, float shade, float heightSlope)
            {
                int first = vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    float angle = angles[i];
                    vertices.Add(new Vector3(origin.x + Mathf.Cos(angle) * radius, y, origin.y + Mathf.Sin(angle) * radius));
                    normals.Add(new Vector3(-heightSlope * Mathf.Cos(angle), 1, -heightSlope * Mathf.Sin(angle)).normalized);
                    var color = bodyColor * shade; color.a = alpha;
                    colors.Add(color);
                }
                Connect(first);
            }

            BoundaryRing(0.025f, 0, 0, -1);
            BoundaryRing(0.005f, 0.025f, 0.7071f, -0.7071f);
            BoundaryRing(0, 0.05f, 1, 0);
            float shoulderStart = height - settings.shoulderHeight;
            BoundaryRing(0.008f, shoulderStart, 1, 0);
            for (int step = 1; step <= 8; step++)
            {
                float angle = step * Mathf.PI * 0.5f / 8;
                BoundaryRing(0.008f + settings.shoulderWidth * (1 - Mathf.Cos(angle)),
                    shoulderStart + settings.shoulderHeight * Mathf.Sin(angle),
                    settings.shoulderHeight * Mathf.Cos(angle), settings.shoulderWidth * Mathf.Sin(angle));
            }
            var faceRadii = (float[])radii.Clone();
            // Mặt khối phẳng, cùng normal và màu: một dải từ vai tới miệng hố là đủ.
            for (int row = 1; row <= FaceRows; row++)
            {
                float t = row / (float)FaceRows;
                int first = vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    if (faceRadii[i] < holeRadius + 0.005f) throw new InvalidOperationException("Miệng hố vượt vai khối: " + rig.name);
                    float angle = angles[i];
                    float radius = Mathf.Lerp(faceRadii[i], holeRadius, t);
                    // Giữ mặt giữa phẳng: độ vồng theo tỉ lệ khoảng hẹp quanh hố tạo thành gợn vòng.
                    float y = height;
                    vertices.Add(new Vector3(origin.x + Mathf.Cos(angle) * radius, y, origin.y + Mathf.Sin(angle) * radius));
                    colors.Add(bodyColor); normals.Add(Vector3.up);
                }
                Connect(first);
            }
            // Cùng vòng đỉnh nối mặt khối với vành, thành hố và đáy để không có khe sáng.
            // Đường cong có tiếp tuyến và độ cong liên tục tại mặt, đỉnh và đáy vành.
            float rise = 0.035f, depth = 0.15f;
            for (int step = 1; step <= 8; step++)
            {
                float t = step / 8f;
                float smooth = t * t * t * (t * (t * 6 - 15) + 10);
                float derivative = 30 * t * t * (1 - t) * (1 - t);
                CircleRing(holeRadius * (1 - 0.10f * t), height + rise * smooth,
                    Mathf.Lerp(1, 0.8f, t), Mathf.Lerp(1, 1.04f, smooth), -rise * derivative / (holeRadius * 0.10f));
            }
            for (int step = 1; step <= 12; step++)
            {
                float t = step / 12f;
                float smooth = t * t * t * (t * (t * 6 - 15) + 10);
                float derivative = 30 * t * t * (1 - t) * (1 - t);
                CircleRing(holeRadius * (0.90f - 0.21f * t), height + rise - (rise + depth) * smooth,
                    Mathf.Lerp(0.8f, 0.03f, smooth), Mathf.Lerp(1.04f, 0.4f, smooth), (rise + depth) * derivative / (holeRadius * 0.21f));
            }
            CircleRing(holeRadius * 0.4f, height - depth, 0.02f, 0.45f, 0);
            CircleRing(0, height - depth, 0.02f, 0.45f, 0);
            int bottomCenter = vertices.Count;
            vertices.Add(new Vector3(origin.x, 0, origin.y)); colors.Add(bodyColor); normals.Add(Vector3.down);
            for (int i = 0; i < segments; i++)
            {
                triangles.Add(bottomCenter); triangles.Add(i); triangles.Add((i + 1) % segments);
            }
            var mesh = new Mesh { name = source.name };
            mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0);
            mesh.SetNormals(normals); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Các góc quanh tâm hố: bắt đầu chia đều, rồi chia đôi khoảng nào mà đường bao giữa hai tia
        /// lệch khỏi dây cung quá <paramref name="tolerance"/> (đơn vị mesh).
        /// </summary>
        static float[] SampleAngles(Vector2 origin, int uniform, float tolerance, params List<Vector2>[] outlines)
        {
            const float twoPi = Mathf.PI * 2;
            const float minGap = 0.002f;
            var result = new List<float>();
            for (int i = 0; i < uniform; i++) result.Add(i * twoPi / uniform);
            for (int pass = 0; pass < 8; pass++)
            {
                var next = new List<float>(result.Count * 2);
                bool added = false;
                for (int i = 0; i < result.Count; i++)
                {
                    float a = result[i];
                    float b = i + 1 < result.Count ? result[i + 1] : result[0] + twoPi;
                    next.Add(a);
                    float mid = (a + b) * 0.5f;
                    if (b - a > minGap && ChordError(origin, a, mid, b, outlines) > tolerance)
                    {
                        next.Add(mid);
                        added = true;
                    }
                }
                result = next;
                if (!added) break;
            }
            return result.ToArray();
        }

        static float ChordError(Vector2 origin, float a, float mid, float b, List<Vector2>[] outlines)
        {
            float worst = 0;
            foreach (var path in outlines)
            {
                Vector2 Point(float angle)
                {
                    var d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    return origin + d * Intersect(origin, d, path, out _);
                }
                var pa = Point(a); var pb = Point(b); var pm = Point(mid);
                var ab = pb - pa;
                float u = Mathf.Clamp01(Vector2.Dot(pm - pa, ab) / Mathf.Max(1e-9f, ab.sqrMagnitude));
                worst = Mathf.Max(worst, (pa + ab * u - pm).magnitude);
            }
            return worst;
        }

        static List<Vector2> Contour(List<Vector2> cells)
        {
            var edges = new List<Edge>();
            foreach (var c in cells)
            {
                bool Has(Vector2 offset) => cells.Exists(other => (other - c - offset).sqrMagnitude < 0.001f);
                if (!Has(Vector2.down)) edges.Add(new Edge(c + new Vector2(-0.5f, -0.5f), c + new Vector2(0.5f, -0.5f)));
                if (!Has(Vector2.right)) edges.Add(new Edge(c + new Vector2(0.5f, -0.5f), c + new Vector2(0.5f, 0.5f)));
                if (!Has(Vector2.up)) edges.Add(new Edge(c + new Vector2(0.5f, 0.5f), c + new Vector2(-0.5f, 0.5f)));
                if (!Has(Vector2.left)) edges.Add(new Edge(c + new Vector2(-0.5f, 0.5f), c + new Vector2(-0.5f, -0.5f)));
            }
            if (edges.Count == 0) throw new InvalidOperationException("Khối không có dữ liệu ô.");
            var result = new List<Vector2>();
            var edge = edges[0]; edges.RemoveAt(0); result.Add(edge.a);
            while (edges.Count > 0)
            {
                result.Add(edge.b);
                int next = edges.FindIndex(e => (e.a - edge.b).sqrMagnitude < 0.001f);
                if (next < 0) throw new InvalidOperationException("Đường bao khối không liên tục.");
                edge = edges[next]; edges.RemoveAt(next);
            }
            for (int i = result.Count - 1; i >= 0; i--)
            {
                var a = result[(i + result.Count - 1) % result.Count];
                var b = result[i]; var c = result[(i + 1) % result.Count];
                if (Vector2.Dot((b - a).normalized, (c - b).normalized) > 0.999f) result.RemoveAt(i);
            }
            return result;
        }

        static List<Vector2> Rounded(List<Vector2> contour, float inset, float radius)
        {
            var result = new List<Vector2>();
            for (int i = 0; i < contour.Count; i++)
            {
                var corner = contour[i];
                var incoming = (corner - contour[(i + contour.Count - 1) % contour.Count]).normalized;
                var outgoing = (contour[(i + 1) % contour.Count] - corner).normalized;
                corner += new Vector2(-incoming.y - outgoing.y, incoming.x + outgoing.x) * inset;
                float cross = incoming.x * outgoing.y - incoming.y * outgoing.x;
                float r = cross > 0 ? Mathf.Max(0.06f, radius - inset * 0.4f) : radius + inset * 0.25f;
                var start = corner - incoming * r; var end = corner + outgoing * r;
                for (int step = 0; step <= 8; step++)
                {
                    float t = step / 8f;
                    result.Add((1 - t) * (1 - t) * start + 2 * t * (1 - t) * corner + t * t * end);
                }
            }
            return result;
        }

        static float Intersect(Vector2 origin, Vector2 direction, List<Vector2> path, out Vector2 outward)
        {
            float nearest = float.PositiveInfinity;
            outward = Vector2.zero;
            for (int i = 0; i < path.Count; i++)
            {
                var a = path[i]; var span = path[(i + 1) % path.Count] - a;
                float cross = direction.x * span.y - direction.y * span.x;
                if (Mathf.Abs(cross) < 0.000001f) continue;
                var offset = a - origin;
                float t = (offset.x * span.y - offset.y * span.x) / cross;
                float u = (offset.x * direction.y - offset.y * direction.x) / cross;
                // Dung sai nhỏ: tia đi đúng qua điểm nối hai đoạn vẫn trúng một trong hai đoạn.
                const float uTolerance = 1e-4f;
                if (t <= 0 || u < -uTolerance || u > 1 + uTolerance || t >= nearest) continue;
                u = Mathf.Clamp01(u);
                nearest = t;
                var tangentA = (path[(i + 1) % path.Count] - path[(i + path.Count - 1) % path.Count]).normalized;
                var tangentB = (path[(i + 2) % path.Count] - path[i]).normalized;
                var tangent = Vector2.Lerp(tangentA, tangentB, u).normalized;
                outward = new Vector2(tangent.y, -tangent.x);
            }
            if (float.IsInfinity(nearest)) throw new InvalidOperationException("Không lấy được đường bao theo hướng mặt khối.");
            return nearest;
        }
    }
}
