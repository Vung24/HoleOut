using System.Collections.Generic;

namespace HoleOut.Core
{
    public struct BoardMove
    {
        public int Block;
        public int X, Y;
    }

    /// <summary>
    /// Đường đi rời rạc trên bàn theo kích thước màn: khối dịch từng ô theo 4 hướng, khối một trục theo 2 hướng (dùng <see cref="DragSolver.Free"/>),
    /// thoát khi đứng sát cổng cùng màu đủ rộng (<see cref="DragSolver.FindGate"/>). Khối chắn không được dời vào ô khớp cổng
    /// cùng màu vì sẽ bị hút ra (<see cref="DragSolver.FlushGate"/>).
    /// Danh sách khối được sửa vị trí tại chỗ trong lúc tìm và trả lại như cũ.
    /// </summary>
    public static class BoardReach
    {
        static readonly int[] Dx = { 0, 1, 0, -1 };
        static readonly int[] Dy = { -1, 0, 1, 0 };

        /// <summary>Khối ra được cổng mà không dời khối khác.</summary>
        public static bool CanExit(BlockData b, List<BlockData> blocks, IReadOnlyList<GateData> gates,
            int width = DragSolver.BoardWidth, int height = DragSolver.BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            int ox = b.gx, oy = b.gy;
            var seen = new HashSet<int> { ox + oy * width };
            var queue = new Queue<int>();
            queue.Enqueue(ox + oy * width);
            bool found = false;
            while (queue.Count > 0 && !found)
            {
                int p = queue.Dequeue();
                int x = p % width, y = p / width;
                if (GateAt(b, x, y, gates, blocks, width: width, height: height, blocked: blocked).HasValue) { found = true; break; }
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + Dx[d], ny = y + Dy[d];
                    if (!b.MovesAlong(Dx[d], Dy[d]) || !DragSolver.Free(b, nx, ny, blocks, width: width, height: height, blocked: blocked)) continue;
                    if (seen.Add(nx + ny * width)) queue.Enqueue(nx + ny * width);
                }
            }
            return found;
        }

        static GateSide? GateAt(BlockData b, int x, int y, IReadOnlyList<GateData> gates, IReadOnlyList<BlockData> blocks,
            int width, int height, IReadOnlyList<GridPoint> blocked)
        {
            for (int s = 0; s < 4; s++)
                if (DragSolver.FindGate(b, x, y, gates, (GateSide)s, blocks, width: width, height: height, blocked: blocked) != null) return (GateSide)s;
            return null;
        }

        /// <summary>
        /// Đường ngắn nhất (từng ô, không gồm ô xuất phát) đưa khối tới sát cổng cùng màu, và cạnh cổng đó.
        /// null nếu không ra được mà không dời khối khác.
        /// </summary>
        public static (List<GridPoint> path, GateSide door)? ExitPath(BlockData b, List<BlockData> blocks, IReadOnlyList<GateData> gates,
            int width = DragSolver.BoardWidth, int height = DragSolver.BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            int W = width;
            int start = b.gx + b.gy * W;
            var prev = new Dictionary<int, int> { [start] = -1 };
            var queue = new Queue<int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int p = queue.Dequeue();
                int x = p % W, y = p / W;
                var door = GateAt(b, x, y, gates, blocks, width: width, height: height, blocked: blocked);
                if (door.HasValue)
                {
                    var path = new List<GridPoint>();
                    for (int k = p; k != start; k = prev[k]) path.Add(new GridPoint(k % W, k / W));
                    path.Reverse();
                    return (path, door.Value);
                }
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + Dx[d], ny = y + Dy[d], nk = nx + ny * W;
                    if (!b.MovesAlong(Dx[d], Dy[d]) || !DragSolver.Free(b, nx, ny, blocks, width: width, height: height, blocked: blocked) || prev.ContainsKey(nk)) continue;
                    prev[nk] = p;
                    queue.Enqueue(nk);
                }
            }
            return null;
        }

        /// <summary>
        /// Số lần dời ít nhất (mỗi lần một khối khác dịch một ô) để <paramref name="target"/> ra được cổng.
        /// Trả về danh sách bước dời (có thể rỗng), hoặc null nếu không tìm thấy trong giới hạn trạng thái.
        /// Khi thành công, vị trí các khối trong <paramref name="blocks"/> được đặt theo các bước dời đó.
        /// </summary>
        public static List<BoardMove> Unlock(BlockData target, List<BlockData> blocks, IReadOnlyList<GateData> gates, int stateLimit, int maxMoves = int.MaxValue,
            int width = DragSolver.BoardWidth, int height = DragSolver.BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            if (CanExit(target, blocks, gates, width: width, height: height, blocked: blocked)) return new List<BoardMove>();

            int n = blocks.Count;
            ulong radix = (ulong)(width * height + 1);
            int perPart = PartCapacity(radix);
            var start = Capture(blocks, width);
            var parent = new Dictionary<(ulong, ulong, ulong), ((ulong, ulong, ulong) prev, BoardMove move)>();
            var queue = new Queue<((ulong, ulong, ulong) key, int depth)>();
            var startKey = Pack(start, radix, perPart);
            parent[startKey] = (startKey, default);
            queue.Enqueue((startKey, 0));
            var pos = new int[n];

            while (queue.Count > 0 && parent.Count < stateLimit)
            {
                var (key, depth) = queue.Dequeue();
                if (depth >= maxMoves) continue;
                Unpack(key, pos, radix, perPart);
                for (int i = 0; i < n; i++)
                {
                    var b = blocks[i];
                    // Khối còn băng không dời được.
                    if (b == target || b.Frozen) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        Apply(blocks, pos, width);
                        int nx = b.gx + Dx[d], ny = b.gy + Dy[d];
                        if (!b.MovesAlong(Dx[d], Dy[d]) || !DragSolver.Free(b, nx, ny, blocks, width: width, height: height, blocked: blocked)) continue;
                        // Khối chắn đặt khớp vào cổng cùng màu sẽ bị hút ra: không dùng ô đó để dọn đường.
                        if (DragSolver.FlushGate(b, nx, ny, gates, blocks, width: width, height: height, blocked: blocked) != null) continue;
                        int saved = pos[i];
                        pos[i] = nx + ny * width;
                        var nk = Pack(pos, radix, perPart);
                        if (!parent.ContainsKey(nk))
                        {
                            parent[nk] = (key, new BoardMove { Block = b.id, X = nx, Y = ny });
                            Apply(blocks, pos, width);
                            if (CanExit(target, blocks, gates, width: width, height: height, blocked: blocked)) return Trace(parent, nk, startKey);
                            queue.Enqueue((nk, depth + 1));
                        }
                        pos[i] = saved;
                    }
                }
            }
            Apply(blocks, start, width);
            return null;
        }

        /// <summary>Cận dưới số lần dời của lựa chọn đầu dễ nhất, giới hạn ở 3 để duyệt trọn các đường ngắn.</summary>
        public static int MinimumUnlockMoves(List<BlockData> blocks, IReadOnlyList<GateData> gates, int knownMoves, int stateLimit,
            int width = DragSolver.BoardWidth, int height = DragSolver.BoardHeight, IReadOnlyList<GridPoint> blocked = null)
        {
            int minimum = System.Math.Min(knownMoves, 3);
            int shortSearchLimit = System.Math.Max(stateLimit, 2 + 4 * blocks.Count + 16 * blocks.Count * blocks.Count);
            foreach (var candidate in blocks)
            {
                if (minimum == 0) break;
                if (candidate.Frozen) continue;
                var copy = new List<BlockData>();
                BlockData target = null;
                foreach (var b in blocks)
                {
                    var item = b.Copy();
                    copy.Add(item);
                    if (b == candidate) target = item;
                }
                var moves = Unlock(target, copy, gates, shortSearchLimit, minimum - 1, width: width, height: height, blocked: blocked);
                if (moves != null) minimum = moves.Count;
            }
            return minimum;
        }

        static List<BoardMove> Trace(Dictionary<(ulong, ulong, ulong), ((ulong, ulong, ulong) prev, BoardMove move)> parent, (ulong, ulong, ulong) key, (ulong, ulong, ulong) start)
        {
            var moves = new List<BoardMove>();
            while (!key.Equals(start))
            {
                var e = parent[key];
                moves.Add(e.move);
                key = e.prev;
            }
            moves.Reverse();
            return moves;
        }

        static int[] Capture(List<BlockData> blocks, int width)
        {
            var p = new int[blocks.Count];
            for (int i = 0; i < p.Length; i++) p[i] = blocks[i].gx + blocks[i].gy * width;
            return p;
        }

        static void Apply(List<BlockData> blocks, int[] pos, int width)
        {
            for (int i = 0; i < pos.Length; i++)
            {
                blocks[i].gx = pos[i] % width;
                blocks[i].gy = pos[i] / width;
            }
        }

        // Encode each cell in a radix derived from the board, including the empty value.
        static int PartCapacity(ulong radix)
        {
            int count = 0;
            ulong range = 1;
            while (range <= ulong.MaxValue / radix) { range *= radix; count++; }
            return count;
        }

        static (ulong, ulong, ulong) Pack(int[] pos, ulong radix, int perPart)
        {
            if (pos.Length > perPart * 3)
                throw new System.ArgumentException("Too many blocks for the board search key.");
            ulong a = 0, b = 0, c = 0;
            for (int i = pos.Length - 1; i >= 0; i--)
            {
                ulong v = (ulong)(pos[i] + 1);
                if (i < perPart) a = a * radix + v;
                else if (i < perPart * 2) b = b * radix + v;
                else c = c * radix + v;
            }
            return (a, b, c);
        }

        static void Unpack((ulong, ulong, ulong) key, int[] pos, ulong radix, int perPart)
        {
            ulong a = key.Item1, b = key.Item2, c = key.Item3;
            for (int i = 0; i < pos.Length; i++)
            {
                if (i < perPart) { pos[i] = (int)(a % radix) - 1; a /= radix; }
                else if (i < perPart * 2) { pos[i] = (int)(b % radix) - 1; b /= radix; }
                else { pos[i] = (int)(c % radix) - 1; c /= radix; }
            }
        }
    }
}
