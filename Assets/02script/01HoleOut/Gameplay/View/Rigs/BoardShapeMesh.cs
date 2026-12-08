using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Dựng mesh 3D cho bàn khối theo hình thật của các ô chơi được (chữ nhật, bo góc khuyết, hình chữ T/H/Z, hoặc khoét lỗ giữa):
    /// khay đáy vát cạnh (<see cref="BuildBeveledPanel"/>) và thành viền 3D dày vát tròn (<see cref="BuildRimWall"/>)
    /// dùng đúng tiết diện của các bệ cổng màu nên nối khít không khe hở tại mọi vị trí cổng, góc lồi và góc lõm.
    /// </summary>
    public static class BoardShapeMesh
    {
        /// <summary>Tâm cung góc lồi nằm ngay tại đỉnh ô biên để mép ngoài tường có bán kính đúng <see cref="BoardRig.CornerRadius"/> và không chạm cổng ở ô đầu.</summary>
        public const float ConvexCornerRadius = 0f;
        public const float ConcaveCornerRadius = 0.44f;
        public const float SurfaceOffset = 0.14f;
        const int ArcSteps = 12;

        // Tiết diện thành tường 3D trùng khớp tuyệt đối với BoardRimMesh của bệ cổng (LevelPrefabBuilder).
        const float WallBottom = -0.025f;
        const float WallBevel = 0.065f;
        const int BevelSteps = 4;

        /// <summary>Vòng biên lưới đã rút gọn (đỉnh vuông góc luân phiên); diện tích dương = biên ngoài (CCW), âm = lỗ bên trong (CW).</summary>
        public sealed class Contour
        {
            public readonly List<Vector2> Points;
            public readonly bool IsHole;

            public Contour(List<Vector2> points, float signedArea)
            {
                Points = points;
                IsHole = signedArea < 0f;
            }
        }

        /// <summary>Trích mọi vòng biên (ngoài và lỗ) từ lưới ô <paramref name="blocked"/> (null hoặc toàn false = bàn chữ nhật).</summary>
        public static List<Contour> ExtractContours(int width, int height, bool[,] blocked, float cellSize)
        {
            // Cạnh có hướng sao cho phần chơi được nằm bên TRÁI khi nhìn từ +Y (X phải, Z lên = -gy).
            int stride = width + 1;
            var outgoing = new Dictionary<int, List<(int to, int dir)>>();

            void AddEdge(int x0, int y0, int x1, int y1, int dir)
            {
                int k0 = x0 + y0 * stride, k1 = x1 + y1 * stride;
                if (!outgoing.TryGetValue(k0, out var list)) outgoing[k0] = list = new List<(int, int)>(2);
                list.Add((k1, dir));
            }

            bool Playable(int x, int y) =>
                x >= 0 && x < width && y >= 0 && y < height && (blocked == null || !blocked[x, y]);

            // Mã hướng trong mặt phẳng XZ: 0 = +X, 1 = +Z (gy giảm), 2 = -X, 3 = -Z (gy tăng).
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!Playable(x, y)) continue;
                    if (!Playable(x, y + 1)) AddEdge(x, y + 1, x + 1, y + 1, 0);     // Cạnh dưới: +X
                    if (!Playable(x + 1, y)) AddEdge(x + 1, y + 1, x + 1, y, 1);     // Cạnh phải: +Z
                    if (!Playable(x, y - 1)) AddEdge(x + 1, y, x, y, 2);             // Cạnh trên: -X
                    if (!Playable(x - 1, y)) AddEdge(x, y, x, y + 1, 3);             // Cạnh trái: -Z
                }
            }

            var contours = new List<Contour>();
            var used = new HashSet<(int from, int to)>();
            float halfW = width * 0.5f, halfH = height * 0.5f;

            foreach (var kv in outgoing)
            {
                int startKey = kv.Key;
                foreach (var first in kv.Value)
                {
                    if (!used.Add((startKey, first.to))) continue;
                    var raw = new List<Vector2>();
                    int cur = startKey, next = first.to, dir = first.dir;
                    raw.Add(GridToLocal(cur % stride, cur / stride, halfW, halfH, cellSize));

                    while (next != startKey)
                    {
                        cur = next;
                        raw.Add(GridToLocal(cur % stride, cur / stride, halfW, halfH, cellSize));
                        var cands = outgoing[cur];
                        // Tại đỉnh yên ngựa (2 cạnh đi ra), rẽ phải ưu tiên ((dir + 3) % 4) để giữ các vòng không tự cắt.
                        int chosenTo = -1, chosenDir = -1, bestRank = 99;
                        for (int i = 0; i < cands.Count; i++)
                        {
                            var c = cands[i];
                            if (used.Contains((cur, c.to))) continue;
                            int turn = (c.dir - dir + 4) & 3; // 3 = phải, 0 = thẳng, 1 = trái
                            int rank = turn == 3 ? 0 : turn == 0 ? 1 : 2;
                            if (rank < bestRank) { bestRank = rank; chosenTo = c.to; chosenDir = c.dir; }
                        }
                        if (chosenTo < 0) break;
                        used.Add((cur, chosenTo));
                        next = chosenTo;
                        dir = chosenDir;
                    }

                    var simplified = SimplifyCollinear(raw);
                    if (simplified.Count >= 4) contours.Add(new Contour(simplified, SignedArea(simplified)));
                }
            }
            return contours;
        }

        /// <summary>Dựng mesh khối đáy/mặt vát cạnh khớp chính xác hình các ô chơi được (gồm cả lỗ khoét bên trong).</summary>
        public static Mesh BuildBeveledPanel(IReadOnlyList<Contour> contours, float offset, float bottom, float top, float bevel, string name)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            var outerTopLoops = new List<List<Vector2>>();
            var holeTopLoops = new List<List<Vector2>>();

            for (int c = 0; c < contours.Count; c++)
            {
                var contour = contours[c];
                var outerRing = SampleOffsetLoop(contour.Points, offset);
                var topRing = SampleOffsetLoop(contour.Points, offset - bevel);
                int n = outerRing.Count;
                if (n < 3) continue;

                // Thành bên 3 vòng: đáy → vai vát → mép trên (giống tiết diện TrayRig.Panel).
                int baseIdx = vertices.Count;
                for (int i = 0; i < n; i++) vertices.Add(new Vector3(outerRing[i].x, bottom, outerRing[i].y));
                for (int i = 0; i < n; i++) vertices.Add(new Vector3(outerRing[i].x, top - bevel, outerRing[i].y));
                for (int i = 0; i < n; i++) vertices.Add(new Vector3(topRing[i].x, top, topRing[i].y));

                for (int ring = 0; ring < 2; ring++)
                {
                    int r0 = baseIdx + ring * n, r1 = r0 + n;
                    for (int i = 0; i < n; i++)
                    {
                        int ni = (i + 1) % n;
                        int a = r0 + i, b = r0 + ni, d = r1 + ni, e = r1 + i;
                        triangles.Add(a); triangles.Add(e); triangles.Add(b);
                        triangles.Add(b); triangles.Add(e); triangles.Add(d);
                    }
                }

                var dedupTop = DeduplicateLoop(topRing);
                if (dedupTop.Count >= 3)
                {
                    if (contour.IsHole) holeTopLoops.Add(dedupTop);
                    else outerTopLoops.Add(dedupTop);
                }
            }

            // Gắn từng lỗ vào vòng ngoài chứa nó rồi cắt tai (ear-clipping) cho mặt trên.
            var holesPerOuter = new List<List<Vector2>>[outerTopLoops.Count];
            for (int i = 0; i < outerTopLoops.Count; i++) holesPerOuter[i] = new List<List<Vector2>>();
            for (int h = 0; h < holeTopLoops.Count; h++)
            {
                var hole = holeTopLoops[h];
                int owner = -1;
                float bestArea = float.MaxValue;
                for (int o = 0; o < outerTopLoops.Count; o++)
                {
                    if (!PointInPolygon(hole[0], outerTopLoops[o])) continue;
                    float a = Mathf.Abs(SignedArea(outerTopLoops[o]));
                    if (a < bestArea) { bestArea = a; owner = o; }
                }
                if (owner >= 0) holesPerOuter[owner].Add(hole);
            }

            for (int o = 0; o < outerTopLoops.Count; o++)
            {
                var merged = MergeHoles(outerTopLoops[o], holesPerOuter[o]);
                int capStart = vertices.Count;
                for (int i = 0; i < merged.Count; i++)
                    vertices.Add(new Vector3(merged[i].x, top, merged[i].y));
                TriangulatePolygon(merged, capStart, triangles);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Dựng thành viền 3D dày vát tròn quanh mọi biên ngoài và lỗ khoét của bàn, tự chừa đúng khoảng trống tại các bệ cổng
        /// trong <paramref name="gates"/> để bệ cổng màu gắn liền mạch cùng tiết diện với thành tường.
        /// </summary>
        /// <param name="convexRadius">Bán kính bo góc lồi tính tại mép ô chơi được (cùng đơn vị với <paramref name="cellSize"/>); khay dùng để bo tròn cả mép trong.</param>
        public static Mesh BuildRimWall(IReadOnlyList<Contour> contours, IReadOnlyList<GateData> gates,
            int boardWidth, int boardHeight, float cellSize, string name = "ShapedBoardWall", float convexRadius = ConvexCornerRadius)
        {
            BuildWallProfile(out var profile, out var profileNormals);
            int stride = profile.Length;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            var spans = new List<(float a, float b)>();

            float halfW = boardWidth * 0.5f * cellSize;
            float halfH = boardHeight * 0.5f * cellSize;

            for (int c = 0; c < contours.Count; c++)
            {
                var corners = contours[c].Points;
                int n = corners.Count;
                if (n < 4) continue;
                ComputeCornerGeometry(corners, out var dirs, out var lengths, out var convex, out var radii, convexRadius);

                for (int i = 0; i < n; i++)
                {
                    // 1. Cung bo góc tại đỉnh i (góc lồi bán kính ngoài = Margin; góc lõm bo mượt vào ô bị khóa).
                    var p = corners[i];
                    var dPrev = dirs[(i + n - 1) % n];
                    var dNext = dirs[i];
                    var nPrev = new Vector2(dPrev.y, -dPrev.x);
                    float r = radii[i];
                    var center = p - dPrev * r + dNext * r;

                    int arcStart = vertices.Count;
                    if (convex[i])
                    {
                        float a0 = Mathf.Atan2(nPrev.y, nPrev.x);
                        for (int s = 0; s <= ArcSteps; s++)
                        {
                            float a = a0 + (Mathf.PI * 0.5f) * s / ArcSteps;
                            var nOut = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                            for (int j = 0; j < stride; j++)
                            {
                                float arcR = Mathf.Max(0.002f, r + profile[j].x);
                                var pt = center + nOut * arcR;
                                vertices.Add(new Vector3(pt.x, profile[j].y, pt.y));
                                var pn = profileNormals[j];
                                normals.Add(new Vector3(nOut.x * pn.x, pn.y, nOut.y * pn.x).normalized);
                            }
                        }
                    }
                    else
                    {
                        float a0 = Mathf.Atan2(-nPrev.y, -nPrev.x);
                        for (int s = 0; s <= ArcSteps; s++)
                        {
                            float a = a0 - (Mathf.PI * 0.5f) * s / ArcSteps;
                            var radial = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                            var nOut = -radial;
                            for (int j = 0; j < stride; j++)
                            {
                                float arcR = Mathf.Max(0.002f, r - profile[j].x);
                                var pt = center + radial * arcR;
                                vertices.Add(new Vector3(pt.x, profile[j].y, pt.y));
                                var pn = profileNormals[j];
                                normals.Add(new Vector3(nOut.x * pn.x, pn.y, nOut.y * pn.x).normalized);
                            }
                        }
                    }
                    EmitSweepQuads(arcStart, ArcSteps + 1, stride, triangles);

                    // 2. Các đoạn tường thẳng dọc cạnh i (từ sau góc i đến trước góc i+1), trừ khoảng cổng nếu nằm trên mép ngoài.
                    float t0 = radii[i];
                    float t1 = lengths[i] - radii[(i + 1) % n];
                    if (t1 - t0 <= 1e-4f) continue;

                    var dir = dirs[i];
                    var edgeOut = new Vector2(dir.y, -dir.x);
                    spans.Clear();
                    spans.Add((t0, t1));
                    if (gates != null && gates.Count > 0)
                        SubtractGateSpans(spans, p, dir, edgeOut, gates, boardWidth, boardHeight, halfW, halfH, cellSize);

                    for (int k = 0; k < spans.Count; k++)
                    {
                        var (sa, sb) = spans[k];
                        if (sb - sa <= 1e-4f) continue;
                        int segStart = vertices.Count;
                        for (int end = 0; end < 2; end++)
                        {
                            var basePt = p + dir * (end == 0 ? sa : sb);
                            for (int j = 0; j < stride; j++)
                            {
                                var pt = basePt + edgeOut * profile[j].x;
                                vertices.Add(new Vector3(pt.x, profile[j].y, pt.y));
                                var pn = profileNormals[j];
                                normals.Add(new Vector3(edgeOut.x * pn.x, pn.y, edgeOut.y * pn.x).normalized);
                            }
                        }
                        EmitSweepQuads(segStart, 2, stride, triangles);
                    }
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ───────────── Tiết diện tường & tách khoảng cổng ─────────────

        /// <summary>Tiết diện 12 điểm (x = khoảng dịch ra ngoài từ mép ô chơi được, y = độ cao) khớp bệ cổng.</summary>
        static void BuildWallProfile(out Vector2[] profile, out Vector2[] normals)
        {
            float inner = BoardRig.WallGap;
            float outer = BoardRig.Margin;
            float top = BoardRig.WallTop;
            float shoulder = top - WallBevel;
            var pts = new List<Vector2>(2 + (BevelSteps + 1) * 2) { new Vector2(inner, WallBottom) };
            var nms = new List<Vector2>(2 + (BevelSteps + 1) * 2) { Vector2.left };
            for (int i = 0; i <= BevelSteps; i++)
            {
                float a = i * Mathf.PI / (2 * BevelSteps);
                pts.Add(new Vector2(inner + WallBevel * (1f - Mathf.Cos(a)), shoulder + WallBevel * Mathf.Sin(a)));
                nms.Add(new Vector2(-Mathf.Cos(a), Mathf.Sin(a)));
            }
            for (int i = 0; i <= BevelSteps; i++)
            {
                float a = i * Mathf.PI / (2 * BevelSteps);
                pts.Add(new Vector2(outer - WallBevel * (1f - Mathf.Sin(a)), shoulder + WallBevel * Mathf.Cos(a)));
                nms.Add(new Vector2(Mathf.Sin(a), Mathf.Cos(a)));
            }
            pts.Add(new Vector2(outer, WallBottom));
            nms.Add(Vector2.right);
            profile = pts.ToArray();
            normals = nms.ToArray();
        }

        static void EmitSweepQuads(int startVertex, int ringCount, int stride, List<int> triangles)
        {
            for (int r = 0; r < ringCount - 1; r++)
            {
                int r0 = startVertex + r * stride;
                int r1 = r0 + stride;
                for (int j = 0; j < stride - 1; j++)
                {
                    int a = r0 + j, b = a + 1;
                    int c = r1 + j, d = c + 1;
                    triangles.Add(a); triangles.Add(c); triangles.Add(d);
                    triangles.Add(a); triangles.Add(d); triangles.Add(b);
                }
            }
        }

        static void SubtractGateSpans(List<(float a, float b)> spans, Vector2 edgeStart, Vector2 dir, Vector2 edgeOut,
            IReadOnlyList<GateData> gates, int boardWidth, int boardHeight, float halfW, float halfH, float cellSize)
        {
            const float eps = 1e-3f;
            GateSide? side = null;
            if (edgeOut.y > 0.5f && Mathf.Abs(edgeStart.y - halfH) < eps) side = GateSide.Top;
            else if (edgeOut.y < -0.5f && Mathf.Abs(edgeStart.y + halfH) < eps) side = GateSide.Bottom;
            else if (edgeOut.x < -0.5f && Mathf.Abs(edgeStart.x + halfW) < eps) side = GateSide.Left;
            else if (edgeOut.x > 0.5f && Mathf.Abs(edgeStart.x - halfW) < eps) side = GateSide.Right;
            if (!side.HasValue) return;

            for (int g = 0; g < gates.Count; g++)
            {
                var gate = gates[g];
                if (gate.side != side.Value || gate.len <= 0) continue;
                int limit = BoardRig.IsHorizontal(gate.side) ? boardWidth : boardHeight;
                int len = Mathf.Clamp(gate.len, 0, limit - gate.start);
                if (len <= 0) continue;

                float ga, gb;
                if (side.Value == GateSide.Top)
                {
                    float x0 = (gate.start - boardWidth * 0.5f) * cellSize;
                    float x1 = (gate.start + len - boardWidth * 0.5f) * cellSize;
                    ga = edgeStart.x - x1;
                    gb = edgeStart.x - x0;
                }
                else if (side.Value == GateSide.Bottom)
                {
                    float x0 = (gate.start - boardWidth * 0.5f) * cellSize;
                    float x1 = (gate.start + len - boardWidth * 0.5f) * cellSize;
                    ga = x0 - edgeStart.x;
                    gb = x1 - edgeStart.x;
                }
                else if (side.Value == GateSide.Left)
                {
                    float zTop = (boardHeight * 0.5f - gate.start) * cellSize;
                    float zBot = (boardHeight * 0.5f - (gate.start + len)) * cellSize;
                    ga = edgeStart.y - zTop;
                    gb = edgeStart.y - zBot;
                }
                else
                {
                    float zTop = (boardHeight * 0.5f - gate.start) * cellSize;
                    float zBot = (boardHeight * 0.5f - (gate.start + len)) * cellSize;
                    ga = zBot - edgeStart.y;
                    gb = zTop - edgeStart.y;
                }

                for (int i = spans.Count - 1; i >= 0; i--)
                {
                    var (sa, sb) = spans[i];
                    if (gb <= sa + 1e-4f || ga >= sb - 1e-4f) continue;
                    spans.RemoveAt(i);
                    if (ga > sa + 1e-4f) spans.Add((sa, ga));
                    if (gb < sb - 1e-4f) spans.Add((gb, sb));
                }
            }
        }

        // ───────────── Lấy mẫu đường bo góc đồng tâm ─────────────

        static void ComputeCornerGeometry(IReadOnlyList<Vector2> corners, out Vector2[] dirs, out float[] lengths,
            out bool[] convex, out float[] radii, float convexRadius = ConvexCornerRadius)
        {
            int n = corners.Count;
            dirs = new Vector2[n];
            lengths = new float[n];
            convex = new bool[n];
            radii = new float[n];

            for (int i = 0; i < n; i++)
            {
                var edge = corners[(i + 1) % n] - corners[i];
                lengths[i] = edge.magnitude;
                dirs[i] = lengths[i] > 1e-5f ? edge / lengths[i] : Vector2.right;
            }
            for (int i = 0; i < n; i++)
            {
                var dPrev = dirs[(i + n - 1) % n];
                var dNext = dirs[i];
                convex[i] = dPrev.x * dNext.y - dPrev.y * dNext.x > 0f;
                radii[i] = convex[i] ? convexRadius : ConcaveCornerRadius;
            }
            // Kẹp bán kính nếu hai góc cạnh nhau trên cùng một đoạn ngắn vượt chiều dài đoạn.
            for (int i = 0; i < n; i++)
            {
                int ni = (i + 1) % n;
                float sum = radii[i] + radii[ni];
                float maxSum = lengths[i] - 0.002f;
                if (sum > maxSum && sum > 1e-5f)
                {
                    float scale = Mathf.Max(0f, maxSum / sum);
                    radii[i] *= scale;
                    radii[ni] *= scale;
                }
            }
        }

        static List<Vector2> SampleOffsetLoop(IReadOnlyList<Vector2> corners, float offset)
        {
            int n = corners.Count;
            ComputeCornerGeometry(corners, out var dirs, out _, out var convex, out var radii);

            var result = new List<Vector2>(n * (ArcSteps + 1));
            for (int i = 0; i < n; i++)
            {
                var p = corners[i];
                var dPrev = dirs[(i + n - 1) % n];
                var dNext = dirs[i];
                var nPrev = new Vector2(dPrev.y, -dPrev.x);
                float r = radii[i];
                var center = p - dPrev * r + dNext * r;

                if (convex[i])
                {
                    float arcR = Mathf.Max(0.002f, r + offset);
                    float a0 = Mathf.Atan2(nPrev.y, nPrev.x);
                    for (int s = 0; s <= ArcSteps; s++)
                    {
                        float a = a0 + (Mathf.PI * 0.5f) * s / ArcSteps;
                        result.Add(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * arcR);
                    }
                }
                else
                {
                    float arcR = Mathf.Max(0.002f, r - offset);
                    float a0 = Mathf.Atan2(-nPrev.y, -nPrev.x);
                    for (int s = 0; s <= ArcSteps; s++)
                    {
                        float a = a0 - (Mathf.PI * 0.5f) * s / ArcSteps;
                        result.Add(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * arcR);
                    }
                }
            }
            return result;
        }

        // ───────────── Gộp lỗ & chia tam giác Ear-Clipping ─────────────

        static List<Vector2> MergeHoles(List<Vector2> outer, List<List<Vector2>> holes)
        {
            var poly = new List<Vector2>(outer);
            if (holes == null || holes.Count == 0) return poly;

            // Nối lỗ có đỉnh phải nhất lớn nhất trước để tia +X không cắt lỗ chưa nối.
            var ordered = new List<(List<Vector2> hole, int maxIdx, float maxX)>(holes.Count);
            for (int h = 0; h < holes.Count; h++)
            {
                var hole = holes[h];
                int m = 0;
                for (int i = 1; i < hole.Count; i++) if (hole[i].x > hole[m].x) m = i;
                ordered.Add((hole, m, hole[m].x));
            }
            ordered.Sort((a, b) => b.maxX.CompareTo(a.maxX));

            for (int h = 0; h < ordered.Count; h++)
            {
                var (hole, mIdx, _) = ordered[h];
                var m = hole[mIdx];
                int bridgeIdx = FindVisibleBridgeVertex(poly, m);
                if (bridgeIdx < 0) continue;

                var merged = new List<Vector2>(poly.Count + hole.Count + 2);
                for (int i = 0; i <= bridgeIdx; i++) merged.Add(poly[i]);
                for (int i = 0; i < hole.Count; i++) merged.Add(hole[(mIdx + i) % hole.Count]);
                merged.Add(hole[mIdx]);
                merged.Add(poly[bridgeIdx]);
                for (int i = bridgeIdx + 1; i < poly.Count; i++) merged.Add(poly[i]);
                poly = merged;
            }
            return poly;
        }

        static int FindVisibleBridgeVertex(List<Vector2> poly, Vector2 m)
        {
            int n = poly.Count;
            float bestX = float.MaxValue;
            int hitEdge = -1;
            int exactVert = -1;
            const float eps = 1e-5f;

            for (int i = 0; i < n; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % n];
                if (Mathf.Abs(a.y - m.y) <= eps && a.x >= m.x - eps && a.x < bestX)
                {
                    bestX = a.x;
                    hitEdge = i;
                    exactVert = i;
                    continue;
                }
                bool crosses = (a.y <= m.y && b.y > m.y) || (b.y <= m.y && a.y > m.y);
                if (!crosses) continue;
                float t = (m.y - a.y) / (b.y - a.y);
                float ix = a.x + t * (b.x - a.x);
                if (ix < m.x - eps || ix >= bestX) continue;
                bestX = ix;
                hitEdge = i;
                exactVert = t < eps ? i : t > 1f - eps ? (i + 1) % n : -1;
            }
            if (exactVert >= 0) return exactVert;
            if (hitEdge < 0)
            {
                int fallback = 0;
                float bestDist = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    float d = (poly[i] - m).sqrMagnitude;
                    if (d < bestDist) { bestDist = d; fallback = i; }
                }
                return fallback;
            }

            var ea = poly[hitEdge];
            var eb = poly[(hitEdge + 1) % n];
            int pIdx = ea.x >= eb.x ? hitEdge : (hitEdge + 1) % n;
            var p = poly[pIdx];
            var inter = new Vector2(bestX, m.y);

            int bestIdx = pIdx;
            float bestAngle = float.MaxValue;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (i == pIdx) continue;
                var r = poly[i];
                if (r.x < m.x - eps) continue;
                if (!PointInTriangle(r, m, inter, p)) continue;
                float angle = Mathf.Abs(Mathf.Atan2(r.y - m.y, r.x - m.x));
                float distSq = (r - m).sqrMagnitude;
                if (angle < bestAngle - 1e-5f || (Mathf.Abs(angle - bestAngle) <= 1e-5f && distSq < bestDistSq))
                {
                    bestAngle = angle;
                    bestDistSq = distSq;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        static void TriangulatePolygon(List<Vector2> poly, int vertexOffset, List<int> triangles)
        {
            int n = poly.Count;
            if (n < 3) return;
            var ring = new List<int>(n);
            for (int i = 0; i < n; i++) ring.Add(i);

            int guard = n * n + 16;
            while (ring.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                int count = ring.Count;
                for (int i = 0; i < count; i++)
                {
                    int iPrev = ring[(i + count - 1) % count];
                    int iCurr = ring[i];
                    int iNext = ring[(i + 1) % count];
                    var a = poly[iPrev];
                    var b = poly[iCurr];
                    var c = poly[iNext];
                    if (Cross(b - a, c - b) <= 1e-6f) continue;

                    bool hasInside = false;
                    for (int j = 0; j < count; j++)
                    {
                        int k = ring[j];
                        if (k == iPrev || k == iCurr || k == iNext) continue;
                        var pt = poly[k];
                        if ((pt - a).sqrMagnitude < 1e-8f || (pt - b).sqrMagnitude < 1e-8f || (pt - c).sqrMagnitude < 1e-8f) continue;
                        if (PointInTriangle(pt, a, b, c)) { hasInside = true; break; }
                    }
                    if (hasInside) continue;

                    triangles.Add(vertexOffset + iPrev);
                    triangles.Add(vertexOffset + iNext);
                    triangles.Add(vertexOffset + iCurr);
                    ring.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (clipped) continue;

                bool removedDegenerate = false;
                for (int i = 0; i < ring.Count; i++)
                {
                    var a = poly[ring[(i + ring.Count - 1) % ring.Count]];
                    var b = poly[ring[i]];
                    var c = poly[ring[(i + 1) % ring.Count]];
                    if (Mathf.Abs(Cross(b - a, c - b)) <= 1e-5f)
                    {
                        ring.RemoveAt(i);
                        removedDegenerate = true;
                        break;
                    }
                }
                if (!removedDegenerate) break;
            }

            if (ring.Count == 3)
            {
                triangles.Add(vertexOffset + ring[0]);
                triangles.Add(vertexOffset + ring[2]);
                triangles.Add(vertexOffset + ring[1]);
            }
        }

        // ───────────── Tiện ích hình học 2D ─────────────

        static Vector2 GridToLocal(int gx, int gy, float halfW, float halfH, float cellSize) =>
            new Vector2((gx - halfW) * cellSize, (halfH - gy) * cellSize);

        static List<Vector2> SimplifyCollinear(List<Vector2> raw)
        {
            var outPts = new List<Vector2>(raw.Count);
            int n = raw.Count;
            for (int i = 0; i < n; i++)
            {
                var prev = raw[(i + n - 1) % n];
                var curr = raw[i];
                var next = raw[(i + 1) % n];
                if (Mathf.Abs(Cross(curr - prev, next - curr)) > 1e-4f) outPts.Add(curr);
            }
            return outPts;
        }

        static List<Vector2> DeduplicateLoop(List<Vector2> pts)
        {
            var res = new List<Vector2>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (res.Count == 0 || (p - res[res.Count - 1]).sqrMagnitude > 1e-6f) res.Add(p);
            }
            while (res.Count > 1 && (res[0] - res[res.Count - 1]).sqrMagnitude <= 1e-6f) res.RemoveAt(res.Count - 1);
            return res;
        }

        static float SignedArea(IReadOnlyList<Vector2> pts)
        {
            float sum = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Count];
                sum += a.x * b.y - b.x * a.y;
            }
            return sum * 0.5f;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static bool PointInPolygon(Vector2 p, IReadOnlyList<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i];
                var b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float s1 = Cross(b - a, p - a);
            float s2 = Cross(c - b, p - b);
            float s3 = Cross(a - c, p - c);
            bool hasNeg = s1 < -1e-6f || s2 < -1e-6f || s3 < -1e-6f;
            bool hasPos = s1 > 1e-6f || s2 > 1e-6f || s3 > 1e-6f;
            return !(hasNeg && hasPos);
        }
    }
}
