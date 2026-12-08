using System;
using System.Collections.Generic;

namespace HoleOut.Core
{
    public struct DragResult
    {
        /// <summary>Vị trí liên tục hợp lệ của khối (ô lưới, có phần lẻ).</summary>
        public double X, Y;
        /// <summary>Vị trí hiển thị, có thể nhô qua cổng tối đa 0,56 ô.</summary>
        public double VisualX, VisualY;
        public int SnapX, SnapY;
        /// <summary>Cổng khối vừa vượt qua đủ 0,52 ô; null nếu chưa thoát.</summary>
        public GateData Exit;
        /// <summary>Cổng cùng màu khối đang thò vào (chưa cần đủ 0,52 ô); null nếu không thò vào cổng nào.</summary>
        public GateData Entering;
        public bool Blocked;
        /// <summary>Khối đã lọt cổng cùng màu nhưng khay chờ đầy nên bị chặn lại.</summary>
        public bool DockFull;
    }

    /// <summary>
    /// Kéo tự do 2D trên bàn (khối một trục chỉ theo trục của nó): khối theo ngón tay, trượt dọc tường/khối khác,
    /// hỗ trợ vào làn ở góc và không xuyên vật cản dù con trỏ dịch xa trong một lần cập nhật.
    /// </summary>
    public static class DragSolver
    {
        public const int BoardWidth = 8;
        public const int BoardHeight = 6;
        public const double ExitThreshold = 0.52;
        public const double ExitExtension = 0.56;
        /// <summary>Khối được kéo tới cách ô sát cổng cùng màu không quá chừng này (theo mỗi trục) thì bị hút ra ngay.</summary>
        public const double GateSnapTolerance = 0.3;

        const double Step = 0.08;
        const int MaxIterations = 200;

        /// <summary>Kiểm tra vị trí nguyên ô theo kích thước bàn của màn, ô tường và hình ô thật của các khối.</summary>
        public static bool Free(BlockData b, int x, int y, IReadOnlyList<BlockData> blocks, int width = BoardWidth, int height = BoardHeight,
            IReadOnlyList<GridPoint> blocked = null)
        {
            if (x < 0 || y < 0 || x + b.w > width || y + b.h > height) return false;
            if (OverlapsBlocked(b, x, y, blocked)) return false;
            for (int i = 0; i < blocks.Count; i++)
            {
                var o = blocks[i];
                if (o.id == b.id) continue;
                if (Overlaps(b, x, y, o)) return false;
            }
            return true;
        }

        /// <summary>Chỉ các ô thuộc thân khối mới va vào tường; phần khuyết của hình L/T/Plus vẫn để trống.</summary>
        public static bool OverlapsBlocked(BlockData b, int x, int y, IReadOnlyList<GridPoint> blocked)
        {
            if (blocked == null || blocked.Count == 0) return false;
            for (int i = 0; i < blocked.Count; i++)
            {
                var p = blocked[i];
                if (b.ContainsCell(p.x - x, p.y - y)) return true;
            }
            return false;
        }

        public static bool Overlaps(BlockData b, int x, int y, BlockData other)
        {
            int left = Math.Max(x, other.gx), right = Math.Min(x + b.w, other.gx + other.w);
            int top = Math.Max(y, other.gy), bottom = Math.Min(y + b.h, other.gy + other.h);
            if (left >= right || top >= bottom) return false;
            if (b.shape == BlockShape.Rectangle && other.shape == BlockShape.Rectangle) return true;

            for (int row = top; row < bottom; row++)
                for (int col = left; col < right; col++)
                    if (b.ContainsCell(col - x, row - y) && other.ContainsCell(col - other.gx, row - other.gy))
                        return true;
            return false;
        }

        /// <summary>Bề ngang cổng đo vuông góc với hướng thoát.</summary>
        public static bool Fits(BlockData b, GateData d)
        {
            if (d == null) return false;
            int span = d.side == GateSide.Top || d.side == GateSide.Bottom ? b.w : b.h;
            return span <= d.len;
        }

        /// <param name="blocks">Khối trên bàn; khi có, cả thân khối phải trượt ra qua cổng mà không vướng khối khác.</param>
        public static GateData FindGate(BlockData b, double x, double y, IReadOnlyList<GateData> gates, GateSide side,
            IReadOnlyList<BlockData> blocks = null, int width = BoardWidth, int height = BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            const double eps = 1e-6;
            if (b.mystery || b.Frozen || !b.CanExitThrough(side)) return null;
            bool vertical = side == GateSide.Top || side == GateSide.Bottom;
            double edge = side == GateSide.Top ? y
                : side == GateSide.Bottom ? y + b.h - height
                : side == GateSide.Left ? x
                : x + b.w - width;
            if (Math.Abs(edge) >= eps) return null;
            double start = vertical ? x : y;
            int span = vertical ? b.w : b.h;
            if (blocked != null && blocked.Count > 0)
            {
                int s0 = (int)Math.Floor(start + eps), s1 = (int)Math.Ceiling(start + span - eps);
                for (int k = 0; k < blocked.Count; k++)
                {
                    var p = blocked[k];
                    bool onEdge = side == GateSide.Top ? p.y == 0
                        : side == GateSide.Bottom ? p.y == height - 1
                        : side == GateSide.Left ? p.x == 0
                        : p.x == width - 1;
                    int coord = vertical ? p.x : p.y;
                    if (onEdge && coord >= s0 && coord < s1) return null;
                }
            }
            bool checkSweep = blocks != null || (blocked != null && blocked.Count > 0);
            for (int i = 0; i < gates.Count; i++)
            {
                var d = gates[i];
                if (d.side != side || d.color != b.color || d.Locked || !Fits(b, d)) continue;
                // Khối nhỏ dùng được mọi làn hợp lệ của cổng rộng.
                if (start >= d.start - eps && start + span <= d.start + d.len + eps)
                    return !checkSweep || ExitClear(b, x, y, side, blocks, width: width, height: height, blocked: blocked) ? d : null;
            }
            return null;
        }

        /// <summary>
        /// Cổng cùng màu mà khối đứng ở ô (x, y) nằm khớp vào (sát mép, đúng làn, đường ra thông).
        /// Đây là luật "đặt khớp cổng thì bị hút ra": dùng chung cho lúc chơi và lúc máy tìm đường.
        /// </summary>
        public static GateData FlushGate(BlockData b, int x, int y, IReadOnlyList<GateData> gates, IReadOnlyList<BlockData> blocks,
            int width = BoardWidth, int height = BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            for (int s = 0; s < 4; s++)
            {
                var g = FindGate(b, x, y, gates, (GateSide)s, blocks, width: width, height: height, blocked: blocked);
                if (g != null) return g;
            }
            return null;
        }

        /// <summary>
        /// Trượt khối thẳng ra ngoài qua cạnh <paramref name="side"/> từng ô cho tới khi rời hẳn bàn:
        /// mọi vị trí trên đường đi không được chồng lên khối khác hay ô tường.
        /// </summary>
        public static bool ExitClear(BlockData b, double x, double y, GateSide side, IReadOnlyList<BlockData> blocks,
            int width = BoardWidth, int height = BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            const double e = 1e-4;
            int dx = side == GateSide.Left ? -1 : side == GateSide.Right ? 1 : 0;
            int dy = side == GateSide.Top ? -1 : side == GateSide.Bottom ? 1 : 0;
            int length = dx != 0 ? b.w : b.h;
            for (int k = 1; k <= length; k++)
            {
                double px = x + dx * k, py = y + dy * k;
                int x0 = (int)Math.Floor(px + e), x1 = (int)Math.Ceiling(px - e);
                int y0 = (int)Math.Floor(py + e), y1 = (int)Math.Ceiling(py - e);
                if (OverlapsBlocked(b, x0, y0, blocked) || OverlapsBlocked(b, x0, y1, blocked)
                    || OverlapsBlocked(b, x1, y0, blocked) || OverlapsBlocked(b, x1, y1, blocked))
                    return false;
                if (blocks == null) continue;
                for (int i = 0; i < blocks.Count; i++)
                {
                    var o = blocks[i];
                    if (o.id == b.id) continue;
                    if (Overlaps(b, x0, y0, o) || Overlaps(b, x0, y1, o) || Overlaps(b, x1, y0, o) || Overlaps(b, x1, y1, o))
                        return false;
                }
            }
            return true;
        }

        public static bool FreeAt(BlockData b, double x, double y, IReadOnlyList<BlockData> blocks,
            int width = BoardWidth, int height = BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            const double e = 1e-4;
            int x0 = (int)Math.Floor(x + e), x1 = (int)Math.Ceiling(x - e);
            int y0 = (int)Math.Floor(y + e), y1 = (int)Math.Ceiling(y - e);
            return Free(b, x0, y0, blocks, width: width, height: height, blocked: blocked)
                && Free(b, x0, y1, blocks, width: width, height: height, blocked: blocked)
                && Free(b, x1, y0, blocks, width: width, height: height, blocked: blocked)
                && Free(b, x1, y1, blocks, width: width, height: height, blocked: blocked);
        }

        /// <param name="full">Khay hết chỗ: cổng chặn như tường.</param>
        public static DragResult Drag(BlockData b, IReadOnlyList<BlockData> blocks, IReadOnlyList<GateData> gates,
            double fromX, double fromY, double targetX, double targetY, bool full,
            int width = BoardWidth, int height = BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            // Khối một trục bỏ qua thành phần kéo của trục bị khóa.
            if (b.axis == BlockAxis.Horizontal) targetY = fromY;
            else if (b.axis == BlockAxis.Vertical) targetX = fromX;
            double x = fromX, y = fromY;
            double tx = Clamp(targetX, 0, width - b.w), ty = Clamp(targetY, 0, height - b.h);

            for (int i = 0; i < MaxIterations; i++)
            {
                double rx = tx - x, ry = ty - y, dist = Math.Sqrt(rx * rx + ry * ry);
                if (dist < 1e-4) break;
                double k = Math.Min(1, Step / dist), sx = rx * k, sy = ry * k;
                if (FreeAt(b, x + sx, y + sy, blocks, width: width, height: height, blocked: blocked)) { x += sx; y += sy; continue; }

                // Khi trượt dọc vật cản, bước trên trục còn đi được không phụ thuộc vào khoảng cách trên trục bị chặn.
                double stepX = Clamp(rx, -Step, Step), stepY = Clamp(ry, -Step, Step);
                bool xFirst = Math.Abs(rx) >= Math.Abs(ry);
                double ax = xFirst ? stepX : 0, ay = xFirst ? 0 : stepY;
                double bx = xFirst ? 0 : stepX, by = xFirst ? stepY : 0;
                if ((ax != 0 || ay != 0) && FreeAt(b, x + ax, y + ay, blocks, width: width, height: height, blocked: blocked)) { x += ax; y += ay; continue; }
                if ((bx != 0 || by != 0) && FreeAt(b, x + bx, y + by, blocks, width: width, height: height, blocked: blocked)) { x += bx; y += by; continue; }

                // Chỉ căn làn khi khối đi tiếp được trên trục chính và tiến gần điểm kéo hơn.
                // Mỗi đoạn đi tối đa nửa ô trên một trục, nên FreeAt ở hai đầu bao phủ các ô đi qua.
                if (b.axis != BlockAxis.Free) break;
                double laneX = xFirst ? x : RoundJs(x), laneY = xFirst ? RoundJs(y) : y;
                double correction = xFirst ? Math.Abs(laneY - y) : Math.Abs(laneX - x);
                // Giữa hai làn thì giữ vị trí cho đến khi người chơi nghiêng về một làn.
                if (correction <= 1e-4 || correction >= 0.5 - 1e-4) break;

                double advance = Math.Max(Step, correction);
                double nextX = laneX + (xFirst ? Clamp(rx, -advance, advance) : 0);
                double nextY = laneY + (xFirst ? 0 : Clamp(ry, -advance, advance));
                double dx = tx - nextX, dy = ty - nextY;
                if (dx * dx + dy * dy >= rx * rx + ry * ry - 1e-8) break;
                if (!FreeAt(b, laneX, laneY, blocks, width: width, height: height, blocked: blocked)
                    || !FreeAt(b, nextX, nextY, blocks, width: width, height: height, blocked: blocked)) break;
                x = nextX;
                y = nextY;
            }

            x = Clamp(x, 0, width - b.w);
            y = Clamp(y, 0, height - b.h);

            var r = new DragResult
            {
                X = x, Y = y, VisualX = x, VisualY = y,
                SnapX = RoundJs(x), SnapY = RoundJs(y),
                Blocked = Hypot(targetX - x, targetY - y) > 0.6
            };

            if (x <= 1e-6) TryGate(ref r, b, blocks, gates, GateSide.Left, -targetX, full, width: width, height: height, blocked: blocked);
            if (r.Exit == null && x >= width - b.w - 1e-6) TryGate(ref r, b, blocks, gates, GateSide.Right, targetX - (width - b.w), full, width: width, height: height, blocked: blocked);
            if (r.Exit == null && y <= 1e-6) TryGate(ref r, b, blocks, gates, GateSide.Top, -targetY, full, width: width, height: height, blocked: blocked);
            if (r.Exit == null && y >= height - b.h - 1e-6) TryGate(ref r, b, blocks, gates, GateSide.Bottom, targetY - (height - b.h), full, width: width, height: height, blocked: blocked);
            return r;
        }

        static void TryGate(ref DragResult r, BlockData b, IReadOnlyList<BlockData> blocks, IReadOnlyList<GateData> gates,
            GateSide side, double over, bool full, int width, int height, IReadOnlyList<GridPoint> blocked)
        {
            if (over <= 0.02) return;
            bool horizontal = side == GateSide.Left || side == GateSide.Right;
            double x = r.X, y = r.Y;
            double gx = x, gy = y;
            var door = FindGate(b, gx, gy, gates, side, blocks, width: width, height: height, blocked: blocked);
            // Giữ vị trí kéo tự do khi khối nằm lọt trong cửa; chỉ căn ô nếu lệch nhẹ ở mép.
            if (door == null && Aligned(horizontal ? y : x))
            {
                gx = horizontal ? x : RoundJs(x);
                gy = horizontal ? RoundJs(y) : y;
                door = FindGate(b, gx, gy, gates, side, blocks, width: width, height: height, blocked: blocked);
            }
            if (door == null || full) { r.Blocked = true; r.DockFull = door != null; return; }
            r.Blocked = false;
            r.Entering = door;
            double ext = Math.Min(ExitExtension, over);
            switch (side)
            {
                case GateSide.Left: r.VisualX = x - ext; r.VisualY = gy; break;
                case GateSide.Right: r.VisualX = x + ext; r.VisualY = gy; break;
                case GateSide.Top: r.VisualY = y - ext; r.VisualX = gx; break;
                default: r.VisualY = y + ext; r.VisualX = gx; break;
            }
            if (over >= ExitThreshold) r.Exit = door;
        }

        static bool Aligned(double v) => Math.Abs(v - RoundJs(v)) < 0.22;
        static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));
        static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);

        public static int RoundJs(double v) => (int)Math.Floor(v + 0.5);
    }
}
