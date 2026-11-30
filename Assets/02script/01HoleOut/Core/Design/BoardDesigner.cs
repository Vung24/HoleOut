using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace HoleOut.Core
{
    public sealed class BoardDesignOptions
    {
        public double Seconds = 60;
        public int Seed = 1;
        public bool KeepBlockShapes;
        public int MinUnlockMoves;
        public int MaxUnlockMoves = int.MaxValue;
        public int MinWrongCapacityBait;
        public int OracleBudget = 60000;
        public int UnlockStateLimit = 15000;
        /// <summary>Hình khối mỗi đợt, gán lần lượt cho các khối số lớn nhất của đợt; còn lại là 1×1.</summary>
        public BoardPiece[] Shapes = { BoardPiece.Square, BoardPiece.Tall };
        public CancellationToken Cancel;
    }

    /// <summary>Hình và khung của một khối trên bàn.</summary>
    public readonly struct BoardPiece
    {
        public readonly int W, H;
        public readonly BlockShape Shape;
        public BoardPiece(int w, int h, BlockShape shape = BlockShape.Rectangle) { W = w; H = h; Shape = shape; }

        public static readonly BoardPiece Tall = new BoardPiece(1, 2);
        public static readonly BoardPiece Square = new BoardPiece(2, 2);
        public static readonly BoardPiece L = new BoardPiece(2, 2, BlockShape.L);
        public static readonly BoardPiece T = new BoardPiece(3, 2, BlockShape.T);
        public static readonly BoardPiece Plus = new BoardPiece(3, 3, BlockShape.Plus);
    }

    public sealed class BoardDesignResult
    {
        public List<WaveData> Waves;
        public List<GateData> Gates;
        public int Score;
        /// <summary>Từng bước: "mồi/số lần dời", "|" khi sang đợt mới.</summary>
        public string Detail;
        public int Layouts;
    }

    /// <summary>
    /// Bước 2 của thiết kế tự động: xếp khối lên bàn từng đợt và chọn cổng cho số và thứ tự đã chốt.
    /// Thử ngẫu nhiên nhiều cách xếp, chấm điểm theo lời giải:
    ///   +3 mỗi khối ra được ngay mà lấy là thua (mồi); +6 thêm nếu mồi cùng màu khác số;
    ///   +2 mỗi lần phải dời để lấy khối đúng (tối đa 4); −4 nếu khối đúng ra được ngay;
    ///   −2 mỗi khối ra được ngay mà vẫn còn đường thắng.
    /// Các khối số lớn nhất mỗi đợt lần lượt nhận hình trong <see cref="BoardDesignOptions.Shapes"/>.
    /// </summary>
    public static class BoardDesigner
    {
        /// <param name="order">Id khối theo thứ tự lời giải bền.</param>
        public static BoardDesignResult Run(LevelData level, IReadOnlyList<int> order, BoardDesignOptions o)
        {
            var rng = new Random(o.Seed);
            var model = new DrainModel(level);
            var oracle = new WinOracle(model, o.Cancel);

            // Bảng "lấy khối này ở bước k thì hết đường thắng".
            var lose = new List<HashSet<int>>();
            var s = model.Initial();
            var choices = new List<int>();
            foreach (int id in order)
            {
                int idx = model.IndexOfBlockId(id);
                if (idx < 0) throw new ArgumentException($"Không có khối {id}.");
                model.Choices(s, choices);
                var set = new HashSet<int>();
                foreach (int j in choices)
                    if (j != idx && oracle.CanWin(model.Launch(s, j), o.OracleBudget) == WinVerdict.Lose) set.Add(model.Blocks[j].id);
                lose.Add(set);
                model.LaunchInPlace(s, idx);
            }

            var shapes = new Dictionary<int, BoardPiece>();
            foreach (var w in level.waves)
            {
                var sorted = new List<BlockData>(w.blocks);
                sorted.Sort((a, b) => b.capacity.CompareTo(a.capacity));
                for (int i = 0; i < sorted.Count && i < o.Shapes.Length; i++) shapes[sorted[i].id] = o.Shapes[i];
            }

            var watch = Stopwatch.StartNew();
            BoardDesignResult best = null;
            int n = 0;
            while (watch.Elapsed.TotalSeconds < o.Seconds)
            {
                o.Cancel.ThrowIfCancellationRequested();
                var layout = RandomLayout(level, shapes, rng, o.KeepBlockShapes);
                if (layout == null) continue;
                n++;
                var r = Evaluate(level, layout.Value.waves, layout.Value.gates, order, lose, o);
                if (r == null) continue;
                if (best == null || r.Score > best.Score) best = r;
            }
            if (best != null) best.Layouts = n;
            return best;
        }

        static (List<WaveData> waves, List<GateData> gates)? RandomLayout(LevelData level, Dictionary<int, BoardPiece> shapes, Random rng, bool keepBlockShapes)
        {
            var waves = new List<WaveData>();
            var colorsLen = new Dictionary<string, int>();
            foreach (var w in level.waves)
            {
                var ids = new List<BlockData>(w.blocks);
                // Khối to xếp trước, cùng cỡ thì xáo ngẫu nhiên.
                var keys = new Dictionary<int, double>();
                foreach (var b in ids) keys[b.id] = (shapes.TryGetValue(b.id, out var sh) ? sh.W * sh.H : 1) + rng.NextDouble() * 0.5;
                ids.Sort((a, b) => keys[b.id].CompareTo(keys[a.id]));
                var placed = new WaveData();
                foreach (var src in ids)
                {
                    var b = keepBlockShapes ? src.Copy() : new BlockData { id = src.id, color = src.color, capacity = src.capacity, w = 1, h = 1 };
                    if (!keepBlockShapes && shapes.TryGetValue(b.id, out var sh)) { b.w = sh.W; b.h = sh.H; b.shape = sh.Shape; }
                    var spots = new List<(int, int)>();
                    for (int y = 0; y + b.h <= DragSolver.BoardHeight; y++)
                        for (int x = 0; x + b.w <= DragSolver.BoardWidth; x++)
                            if (DragSolver.Free(b, x, y, placed.blocks)) spots.Add((x, y));
                    if (spots.Count == 0) return null;
                    var (px, py) = spots[rng.Next(spots.Count)];
                    b.gx = px; b.gy = py;
                    placed.blocks.Add(b);
                    colorsLen[b.color] = Math.Max(colorsLen.TryGetValue(b.color, out var l) ? l : 1, Math.Max(b.w, b.h));
                }
                placed.blocks.Sort((a, b) => a.id.CompareTo(b.id));
                waves.Add(placed);
            }

            var gates = new List<GateData>();
            var colors = new List<string>(colorsLen.Keys);
            colors.Sort(string.CompareOrdinal);
            foreach (var c in colors)
            {
                int len = colorsLen[c];
                var cand = new List<GateData>();
                foreach (GateSide side in Enum.GetValues(typeof(GateSide)))
                {
                    int limit = side == GateSide.Top || side == GateSide.Bottom ? DragSolver.BoardWidth : DragSolver.BoardHeight;
                    for (int st = 0; st + len <= limit; st++)
                    {
                        bool overlap = false;
                        foreach (var g in gates) overlap |= g.side == side && st < g.start + g.len && st + len > g.start;
                        if (!overlap) cand.Add(new GateData { color = c, side = side, start = st, len = len });
                    }
                }
                if (cand.Count == 0) return null;
                gates.Add(cand[rng.Next(cand.Count)]);
            }
            return (waves, gates);
        }

        static BoardDesignResult Evaluate(LevelData level, List<WaveData> waves, List<GateData> gates,
            IReadOnlyList<int> order, List<HashSet<int>> lose, BoardDesignOptions o)
        {
            int wi = -1, score = 0, totalMoves = 0, wrongCapacityBait = 0;
            var board = new List<BlockData>();
            var detail = new StringBuilder();
            for (int k = 0; k < order.Count; k++)
            {
                if (board.Count == 0)
                {
                    wi++;
                    if (wi >= waves.Count) return null;
                    if (wi > 0) detail.Append(" |");
                    foreach (var b in waves[wi].blocks) board.Add(b.Copy());
                }
                var target = board.Find(b => b.id == order[k]);
                if (target == null) return null;

                int bait = 0, sib = 0, safe = 0;
                foreach (var b in board)
                {
                    if (b == target || !BoardReach.CanExit(b, board, gates)) continue;
                    if (lose[k].Contains(b.id))
                    {
                        bait++;
                        if (b.color == target.color && b.capacity != target.capacity) sib++;
                    }
                    else safe++;
                }
                var moves = BoardReach.Unlock(target, board, gates, o.UnlockStateLimit);
                if (moves == null) return null;
                int need = moves.Count;
                wrongCapacityBait += sib;
                totalMoves += need;
                if (totalMoves > o.MaxUnlockMoves) return null;
                score += 3 * bait + 6 * sib + Math.Min(need, 4) * 2 - (need == 0 ? 4 : 0) - 2 * safe;
                detail.Append($" {bait}{(sib > 0 ? $"({sib} sai số)" : "")}/{need}");
                board.Remove(target);
                BlockBoard.ThawAfterExit(board);
            }

            // Trả vị trí ban đầu (BoardReach đã dời bản sao, không chạm vào waves).
            if (totalMoves < o.MinUnlockMoves) return null;
            if (wrongCapacityBait < o.MinWrongCapacityBait) return null;
            return new BoardDesignResult { Waves = waves, Gates = gates, Score = score, Detail = detail.ToString().Trim() };
        }
    }
}
