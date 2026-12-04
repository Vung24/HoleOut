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
        public float MinUnlockStepRatio;
        public int MinMultiMoveUnlockSteps;
        public int MinFirstUnlockMoves;
        public int MinInitialUnlockMoves;
        public int MinFirstUnlockBlockers;
        public int MinOpeningUnlockMoves;
        public int MinOpeningBaitSteps;
        public int MaxUnlockMoves = int.MaxValue;
        public int MinWrongCapacityBait;
        /// <summary>
        /// Trọng số chôn khối: thưởng bàn mà khối cần lấy sớm (màu dưới cùng tranh) bị kẹt sâu, phải dọn nhiều bước,
        /// còn khối ra được ngay là màu chưa tới lượt (mồi làm đầy khay). 0 = tắt.
        /// </summary>
        public int BuryWeight;
        /// <summary>
        /// Khi bật, nếu hết thời gian mà chưa có bàn nào đạt trọn mọi ngưỡng Min*, trả về bàn giải được
        /// gần đạt ngưỡng nhất (ít thiếu hụt nhất, điểm cao nhất) thay vì trả null.
        /// </summary>
        public bool AllowBestEffort;
        public int OracleBudget = 60000;
        public int UnlockStateLimit = 15000;
        /// <summary>Hình khối mỗi đợt, gán lần lượt cho các khối số lớn nhất của đợt; còn lại là 1×1.</summary>
        public BoardPiece[] Shapes = { BoardPiece.Square, BoardPiece.Tall };
        /// <summary>Cho phép xoay ngẫu nhiên các hình bất đối xứng (L, T, thanh dài) khi tự xếp bàn.</summary>
        public bool RandomizeRotations;
        public CancellationToken Cancel;
    }

    /// <summary>Hình và khung của một khối trên bàn.</summary>
    public readonly struct BoardPiece
    {
        public readonly int W, H;
        public readonly BlockShape Shape;
        public readonly int Rotation;
        public BoardPiece(int w, int h, BlockShape shape = BlockShape.Rectangle, int rotation = 0)
        {
            W = w; H = h; Shape = shape; Rotation = rotation & 3;
        }

        public static readonly BoardPiece Tall = new BoardPiece(1, 2);
        public static readonly BoardPiece Wide = new BoardPiece(2, 1);
        public static readonly BoardPiece Long = new BoardPiece(1, 3);
        public static readonly BoardPiece WideLong = new BoardPiece(3, 1);
        public static readonly BoardPiece Line4 = new BoardPiece(1, 4);
        public static readonly BoardPiece Square = new BoardPiece(2, 2);
        public static readonly BoardPiece L = new BoardPiece(2, 2, BlockShape.L, 0);
        public static readonly BoardPiece L90 = new BoardPiece(2, 2, BlockShape.L, 1);
        public static readonly BoardPiece L180 = new BoardPiece(2, 2, BlockShape.L, 2);
        public static readonly BoardPiece L270 = new BoardPiece(2, 2, BlockShape.L, 3);
        public static readonly BoardPiece T = new BoardPiece(3, 2, BlockShape.T, 0);
        public static readonly BoardPiece T90 = new BoardPiece(2, 3, BlockShape.T, 1);
        public static readonly BoardPiece T180 = new BoardPiece(3, 2, BlockShape.T, 2);
        public static readonly BoardPiece T270 = new BoardPiece(2, 3, BlockShape.T, 3);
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

            // Ghi nhận khối đích đầu màn và các khối mồi (nhất là mồi cùng màu khác số) để xếp vị trí và cổng có chủ đích.
            var blockById = new Dictionary<int, BlockData>();
            foreach (var b in model.Blocks) blockById[b.id] = b;
            var earlyTargets = new HashSet<int>();
            var earlyBaits = new HashSet<int>();
            var earlyWrongCapBaits = new HashSet<int>();
            var allWrongCapBaits = new HashSet<int>();
            for (int k = 0; k < order.Count; k++)
            {
                bool early = k < DifficultyReport.OpeningStepCount + 1;
                if (early) earlyTargets.Add(order[k]);
                var targetData = blockById[order[k]];
                foreach (int bid in lose[k])
                {
                    if (early) earlyBaits.Add(bid);
                    var bd = blockById[bid];
                    if (bd.color == targetData.color && bd.capacity != targetData.capacity)
                    {
                        allWrongCapBaits.Add(bid);
                        if (early) earlyWrongCapBaits.Add(bid);
                    }
                }
            }

            var shapes = new Dictionary<int, BoardPiece>();
            var fallbackShapes = new Dictionary<int, BoardPiece>();
            int blockedCount = level.blockedCells?.Count ?? 0;
            int maxFallbackCells = level.boardWidth * level.boardHeight - blockedCount - 7;
            foreach (var w in level.waves)
            {
                var sorted = new List<BlockData>(w.blocks);
                sorted.Sort((a, b) => b.capacity.CompareTo(a.capacity));
                int usedCells = sorted.Count;
                for (int i = 0; i < sorted.Count && i < o.Shapes.Length; i++)
                {
                    var sh = o.Shapes[i];
                    shapes[sorted[i].id] = sh;
                    int extraCells = PieceCellCount(sh) - 1;
                    if (usedCells + extraCells <= maxFallbackCells)
                    {
                        fallbackShapes[sorted[i].id] = sh;
                        usedCells += extraCells;
                    }
                }
            }

            var watch = Stopwatch.StartNew();
            BoardDesignResult strictBest = null;
            BoardDesignResult fallbackBest = null;
            int fallbackDeficit = int.MaxValue;
            int n = 0, tries = 0;
            while (watch.Elapsed.TotalSeconds < o.Seconds)
            {
                o.Cancel.ThrowIfCancellationRequested();
                tries++;
                double elapsed = watch.Elapsed.TotalSeconds;
                bool pastStrictWindow = o.AllowBestEffort && strictBest == null && elapsed > o.Seconds * 0.35;
                bool emergencyFallback = o.AllowBestEffort && strictBest == null && fallbackBest == null && elapsed > o.Seconds * 0.55;
                bool relaxedTry = emergencyFallback || (pastStrictWindow && (tries & 1) == 1);
                bool lockOpening = !relaxedTry && o.MinInitialUnlockMoves > 0;
                var activeShapes = emergencyFallback && !o.KeepBlockShapes ? fallbackShapes : shapes;
                var layout = RandomLayout(level, activeShapes, rng, o.KeepBlockShapes, o.RandomizeRotations, lockOpening, emergencyFallback,
                    order[0], o.MinInitialUnlockMoves, o.MinFirstUnlockMoves, o.MinFirstUnlockBlockers,
                    earlyTargets, earlyBaits, earlyWrongCapBaits, allWrongCapBaits, o.BuryWeight > 0 && !emergencyFallback);
                if (layout == null) continue;
                n++;
                var (r, deficit) = Evaluate(level, layout.Value.waves, layout.Value.gates, order, lose, o);
                if (r == null) continue;
                if (deficit == 0)
                {
                    if (strictBest == null || r.Score > strictBest.Score) strictBest = r;
                }
                else if (o.AllowBestEffort && strictBest == null)
                {
                    if (fallbackBest == null || deficit < fallbackDeficit || (deficit == fallbackDeficit && r.Score > fallbackBest.Score))
                    {
                        fallbackBest = r;
                        fallbackDeficit = deficit;
                    }
                }
            }
            var best = strictBest ?? fallbackBest;
            if (best != null) best.Layouts = n;
            return best;
        }

        static (List<WaveData> waves, List<GateData> gates)? RandomLayout(LevelData level, Dictionary<int, BoardPiece> shapes, Random rng,
            bool keepBlockShapes, bool randomizeRotations, bool lockOpening, bool easyExitFallback, int firstBlockId, int minInitialMoves, int minFirstMoves, int minFirstBlockers,
            HashSet<int> earlyTargets, HashSet<int> earlyBaits, HashSet<int> earlyWrongCapBaits, HashSet<int> allWrongCapBaits, bool biasPlacement)
        {
            bool useBias = biasPlacement && rng.NextDouble() < 0.65;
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
                    var b = keepBlockShapes ? src.Copy() : new BlockData { id = src.id, color = src.color, capacity = src.capacity, ice = src.ice, w = 1, h = 1 };
                    if (!keepBlockShapes && shapes.TryGetValue(b.id, out var sh))
                    {
                        b.shape = sh.Shape;
                        b.rotation = sh.Rotation;
                        b.w = sh.W;
                        b.h = sh.H;
                        if (randomizeRotations)
                        {
                            int rot = rng.Next(4);
                            if (sh.Shape == BlockShape.L || sh.Shape == BlockShape.T)
                            {
                                var f = BlockData.FrameOf(sh.Shape, rot).Value;
                                b.rotation = rot; b.w = f.w; b.h = f.h;
                            }
                            else if (sh.Shape == BlockShape.Rectangle && sh.W != sh.H && (rot & 1) == 1)
                            {
                                b.w = sh.H; b.h = sh.W;
                            }
                        }
                    }
                    var spots = new List<(int x, int y)>();
                    for (int y = 0; y + b.h <= level.boardHeight; y++)
                        for (int x = 0; x + b.w <= level.boardWidth; x++)
                            if (DragSolver.Free(b, x, y, placed.blocks, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells)) spots.Add((x, y));
                    if (spots.Count == 0) return null;

                    var pick = PickSpot(spots, b, useBias || easyExitFallback,
                        useBias && earlyTargets.Contains(b.id),
                        (useBias && (earlyWrongCapBaits.Contains(b.id) || earlyBaits.Contains(b.id)))
                            || (easyExitFallback && (earlyTargets.Contains(b.id) || b.w * b.h >= 4)), rng, level);
                    b.gx = pick.x; b.gy = pick.y;
                    placed.blocks.Add(b);
                    colorsLen[b.color] = Math.Max(colorsLen.TryGetValue(b.color, out var l) ? l : 1, Math.Max(b.w, b.h));
                }
                placed.blocks.Sort((a, b) => a.id.CompareTo(b.id));
                waves.Add(placed);
            }

            var gates = new List<GateData>();
            var colors = new List<string>(colorsLen.Keys);
            // Xếp màu có cổng dài trước để tránh bị cổng ngắn chia nhỏ mép bàn; cùng độ dài thì xáo ngẫu nhiên.
            var colorOrder = new Dictionary<string, double>();
            foreach (var c in colors) colorOrder[c] = colorsLen[c] * 10.0 + rng.NextDouble();
            colors.Sort((a, b) => colorOrder[b].CompareTo(colorOrder[a]));

            var firstBlock = waves[0].blocks.Find(b => b.id == firstBlockId);
            if (lockOpening && firstBlock != null) { colors.Remove(firstBlock.color); colors.Insert(0, firstBlock.color); }

            // Lưu trạng thái bàn ngay sau khi mở và đưa khối đầu ra để đặt cổng cho các khối mồi lộ ngay ở bước 2-3.
            List<BlockData> afterFirst = null;

            foreach (var c in colors)
            {
                int len = colorsLen[c];
                var cand = new List<GateData>();
                foreach (GateSide side in Enum.GetValues(typeof(GateSide)))
                {
                    bool axisCompatible = true;
                    foreach (var wv in waves)
                        foreach (var blk in wv.blocks)
                            if (blk.color == c && !blk.CanExitThrough(side)) axisCompatible = false;
                    if (!axisCompatible) continue;
                    int limit = side == GateSide.Top || side == GateSide.Bottom ? level.boardWidth : level.boardHeight;
                    for (int st = 0; st + len <= limit; st++)
                    {
                        bool overlap = false;
                        foreach (var g in gates) overlap |= g.side == side && st < g.start + g.len && st + len > g.start;
                        if (!overlap && level.blockedCells != null && level.blockedCells.Count > 0)
                        {
                            for (int k = st; k < st + len; k++)
                            {
                                int ex = side == GateSide.Top || side == GateSide.Bottom ? k : (side == GateSide.Left ? 0 : level.boardWidth - 1);
                                int ey = side == GateSide.Left || side == GateSide.Right ? k : (side == GateSide.Top ? 0 : level.boardHeight - 1);
                                if (level.IsBlockedCell(ex, ey)) { overlap = true; break; }
                            }
                        }
                        if (!overlap) cand.Add(new GateData { color = c, side = side, start = st, len = len });
                    }
                }
                if (cand.Count == 0) return null;
                if (lockOpening && firstBlock != null && c == firstBlock.color)
                {
                    var possible = new List<GateData>();
                    foreach (var gate in cand)
                    {
                        if (minFirstMoves >= 1 && BoardReach.CanExit(firstBlock, waves[0].blocks, new[] { gate }, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells)) continue;
                        var copy = CopyBlocks(waves[0].blocks, firstBlockId, out var target);
                        if (minFirstMoves >= 2 && BoardReach.Unlock(target, copy, new[] { gate }, 1500, 1, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells) != null) continue;
                        if (minFirstMoves >= 3)
                        {
                            copy = CopyBlocks(waves[0].blocks, firstBlockId, out target);
                            if (BoardReach.Unlock(target, copy, new[] { gate }, 2000, Math.Min(2, minFirstMoves - 1), width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells) != null) continue;
                        }
                        possible.Add(gate);
                    }
                    if (possible.Count == 0) return null;
                    var opening = CopyBlocks(waves[0].blocks, firstBlockId, out var firstTarget);
                    var moves = BoardReach.Unlock(firstTarget, opening, possible, 15000, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);
                    if (moves == null) return null;
                    var blockers = new HashSet<int>();
                    foreach (var move in moves) blockers.Add(move.Block);
                    if (moves.Count < minFirstMoves || blockers.Count < minFirstBlockers) return null;
                    var exit = BoardReach.ExitPath(firstTarget, opening, possible, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);
                    if (!exit.HasValue) return null;
                    var path = exit.Value.path;
                    int x = path.Count > 0 ? path[path.Count - 1].x : firstTarget.gx;
                    int y = path.Count > 0 ? path[path.Count - 1].y : firstTarget.gy;
                    var selected = DragSolver.FindGate(firstTarget, x, y, possible, exit.Value.door, opening, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);
                    if (selected == null) return null;
                    gates.Add(selected);
                    opening.Remove(firstTarget);
                    BlockBoard.ThawAfterExit(opening);
                    afterFirst = opening;
                    continue;
                }

                if (easyExitFallback)
                {
                    // Khi bàn quá kín chưa tìm thấy cách xếp nào giải được, đặt cổng gần khối sớm để đảm bảo ra được lời giải trước.
                    int bestGap = int.MaxValue;
                    var near = new List<GateData>();
                    foreach (var gate in cand)
                    {
                        int score = 0;
                        foreach (var b in waves[0].blocks)
                        {
                            if (b.color != c) continue;
                            int g = GateDistance(b, gate, level);
                            if (earlyTargets.Contains(b.id)) score += 6 * g;
                            else if (earlyWrongCapBaits.Contains(b.id)) score += 4 * g;
                            else score += g;
                        }
                        if (score < bestGap) { bestGap = score; near.Clear(); }
                        if (score == bestGap) near.Add(gate);
                    }
                    gates.Add(near[rng.Next(near.Count)]);
                    continue;
                }

                // Chọn cổng có chủ đích: khóa bước 0 (nếu cần), nhưng để khối mồi (đặc biệt mồi cùng màu khác số) ra được sớm, còn khối đích sớm bị chôn xa cổng.
                var baitBoard = afterFirst ?? waves[0].blocks;
                int bestScore = int.MaxValue;
                var best = new List<GateData>();
                foreach (var gate in cand)
                {
                    int score = 0;
                    var gateArr = new[] { gate };
                    foreach (var b in waves[0].blocks)
                    {
                        if (b.color != c) continue;
                        if (lockOpening)
                        {
                            if (BoardReach.CanExit(b, waves[0].blocks, gateArr, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells)) score += 10000;
                            else if (minInitialMoves >= 2)
                            {
                                var copy = CopyBlocks(waves[0].blocks, b.id, out var checkedBlock);
                                if (BoardReach.Unlock(checkedBlock, copy, gateArr, 3000, 1, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells) != null) score += 2000;
                            }
                        }
                        else if (minInitialMoves > 0 && !earlyWrongCapBaits.Contains(b.id) && !earlyBaits.Contains(b.id))
                        {
                            // Ngay cả ở lượt nới lỏng, vẫn tránh để khối không phải mồi ra thẳng cổng ngay từ nước đầu.
                            if (BoardReach.CanExit(b, waves[0].blocks, gateArr, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells)) score += 1200;
                        }

                        var bb = afterFirst != null ? afterFirst.Find(item => item.id == b.id) : b;
                        if (bb == null) continue;
                        int gap = GateDistance(bb, gate, level);
                        bool canExitEarly = BoardReach.CanExit(bb, baitBoard, gateArr, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);

                        if (earlyWrongCapBaits.Contains(bb.id))
                        {
                            if (canExitEarly) score -= 450;
                            score += 10 * gap;
                        }
                        else if (earlyBaits.Contains(bb.id) || allWrongCapBaits.Contains(bb.id))
                        {
                            if (canExitEarly) score -= 220;
                            score += 5 * gap;
                        }
                        else if (earlyTargets.Contains(bb.id))
                        {
                            // Khối đích lớn (Plus/T/2x2) khi không khóa mở đầu tránh bị đẩy quá xa cổng gây kẹt không giải được.
                            bool bigBlock = bb.w * bb.h >= 4;
                            if (canExitEarly) score += bigBlock && !lockOpening ? 80 : 320;
                            if (!bigBlock || lockOpening) score -= 6 * gap;
                        }
                        else if (lockOpening)
                        {
                            score -= gap;
                        }
                    }
                    if (score < bestScore) { bestScore = score; best.Clear(); }
                    if (score == bestScore) best.Add(gate);
                }
                gates.Add(best[rng.Next(best.Count)]);
            }
            return (waves, gates);
        }

        static int PieceCellCount(BoardPiece sh)
        {
            switch (sh.Shape)
            {
                case BlockShape.L: return sh.W * sh.H - 1;
                case BlockShape.T: return sh.W + sh.H - 1;
                case BlockShape.Plus: return sh.W + sh.H - 1;
                default: return sh.W * sh.H;
            }
        }

        static List<BlockData> CopyBlocks(List<BlockData> src, int findId, out BlockData found)
        {
            found = null;
            var copy = new List<BlockData>(src.Count);
            foreach (var b in src)
            {
                var item = b.Copy();
                copy.Add(item);
                if (b.id == findId) found = item;
            }
            return copy;
        }

        static int GateDistance(BlockData b, GateData gate, LevelData level)
        {
            int across = gate.side == GateSide.Top || gate.side == GateSide.Bottom ? b.gx : b.gy;
            int towards = gate.side == GateSide.Top ? b.gy : gate.side == GateSide.Bottom ? level.boardHeight - b.gy - b.h :
                gate.side == GateSide.Left ? b.gx : level.boardWidth - b.gx - b.w;
            return towards + Math.Abs(across - gate.start);
        }

        static (int x, int y) PickSpot(List<(int x, int y)> spots, BlockData b, bool useBias, bool preferCenter, bool preferEdge, Random rng, LevelData level)
        {
            if (!useBias || (!preferCenter && !preferEdge)) return spots[rng.Next(spots.Count)];
            int bestVal = preferCenter ? int.MinValue : int.MaxValue;
            var best = new List<(int x, int y)>();
            foreach (var s in spots)
            {
                int edgeDist = Math.Min(Math.Min(s.x, level.boardWidth - s.x - b.w),
                    Math.Min(s.y, level.boardHeight - s.y - b.h));
                if (preferCenter)
                {
                    if (edgeDist > bestVal) { bestVal = edgeDist; best.Clear(); }
                    if (edgeDist == bestVal) best.Add(s);
                }
                else
                {
                    if (edgeDist < bestVal) { bestVal = edgeDist; best.Clear(); }
                    if (edgeDist == bestVal) best.Add(s);
                }
            }
            return best.Count > 0 ? best[rng.Next(best.Count)] : spots[rng.Next(spots.Count)];
        }

        static (BoardDesignResult result, int deficit) Evaluate(LevelData level, List<WaveData> waves, List<GateData> gates,
            IReadOnlyList<int> order, List<HashSet<int>> lose, BoardDesignOptions o)
        {
            int wi = -1, score = 0, totalMoves = 0, wrongCapacityBait = 0, unlockSteps = 0, multiMoveSteps = 0;
            int openingMoves = 0, openingBait = 0, deficit = 0;
            var board = new List<BlockData>();
            var detail = new StringBuilder();
            for (int k = 0; k < order.Count; k++)
            {
                if (board.Count == 0)
                {
                    wi++;
                    if (wi >= waves.Count) return (null, int.MaxValue);
                    if (wi > 0) detail.Append(" |");
                    foreach (var b in waves[wi].blocks) board.Add(b.Copy());
                }
                var target = board.Find(b => b.id == order[k]);
                if (target == null) return (null, int.MaxValue);
                if (k == 0 && o.MinInitialUnlockMoves > 0)
                {
                    // Kiểm tra cả khối khác, tránh một lựa chọn dễ làm mở toàn bàn.
                    int minInit = BoardReach.MinimumUnlockMoves(board, gates, o.MinInitialUnlockMoves, o.UnlockStateLimit, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);
                    if (minInit < o.MinInitialUnlockMoves)
                    {
                        if (!o.AllowBestEffort) return (null, int.MaxValue);
                        deficit += (o.MinInitialUnlockMoves - minInit) * 3;
                    }
                }

                int bait = 0, sib = 0, safe = 0;
                foreach (var b in board)
                {
                    if (b == target || !BoardReach.CanExit(b, board, gates, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells)) continue;
                    if (lose[k].Contains(b.id))
                    {
                        bait++;
                        if (b.color == target.color && b.capacity != target.capacity) sib++;
                    }
                    else safe++;
                }
                var moves = BoardReach.Unlock(target, board, gates, o.UnlockStateLimit, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);
                if (moves == null) return (null, int.MaxValue);
                int need = moves.Count;
                if (k == 0)
                {
                    var blockers = new HashSet<int>();
                    foreach (var move in moves) blockers.Add(move.Block);
                    if (need < o.MinFirstUnlockMoves || blockers.Count < o.MinFirstUnlockBlockers)
                    {
                        if (!o.AllowBestEffort) return (null, int.MaxValue);
                        deficit += Math.Max(0, o.MinFirstUnlockMoves - need) * 2 + Math.Max(0, o.MinFirstUnlockBlockers - blockers.Count) * 2;
                    }
                }
                if (k < DifficultyReport.OpeningStepCount)
                {
                    openingMoves += need;
                    if (bait > 0) openingBait++;
                    score += 6 * need + 8 * bait + 14 * sib;
                }
                wrongCapacityBait += sib;
                totalMoves += need;
                if (need > 0) unlockSteps++;
                if (need >= 2) multiMoveSteps++;
                if (totalMoves > o.MaxUnlockMoves) return (null, int.MaxValue);
                score += 3 * bait + 10 * sib + Math.Min(need, 4) * 2 - (need == 0 ? 4 : 0) - 2 * safe;
                if (o.BuryWeight > 0)
                {
                    // Nửa đầu lời giải nặng gấp đôi: khối đầu tiên dễ lấy là cả màn dễ.
                    int early = k < order.Count / 2 ? 2 : 1;
                    score += o.BuryWeight * early * (Math.Min(need, 6) - (need == 0 ? 3 : 0)) + o.BuryWeight * (bait + 2 * sib);
                }
                detail.Append($" {bait}{(sib > 0 ? $"({sib} sai số)" : "")}/{need}");
                board.Remove(target);
                BlockBoard.ThawAfterExit(board);
            }

            // Trả vị trí ban đầu (BoardReach đã dời bản sao, không chạm vào waves).
            if (totalMoves < o.MinUnlockMoves) deficit += o.MinUnlockMoves - totalMoves;
            int minUnlockStepCount = (int)Math.Ceiling(order.Count * o.MinUnlockStepRatio);
            if (order.Count == 0 ? o.MinUnlockStepRatio > 0 : (float)unlockSteps / order.Count < o.MinUnlockStepRatio)
                deficit += Math.Max(1, minUnlockStepCount - unlockSteps);
            if (multiMoveSteps < o.MinMultiMoveUnlockSteps) deficit += (o.MinMultiMoveUnlockSteps - multiMoveSteps) * 2;
            if (openingMoves < o.MinOpeningUnlockMoves) deficit += o.MinOpeningUnlockMoves - openingMoves;
            if (openingBait < o.MinOpeningBaitSteps) deficit += (o.MinOpeningBaitSteps - openingBait) * 3;
            if (wrongCapacityBait < o.MinWrongCapacityBait) deficit += (o.MinWrongCapacityBait - wrongCapacityBait) * 3;

            if (deficit > 0 && !o.AllowBestEffort) return (null, deficit);
            return (new BoardDesignResult { Waves = waves, Gates = gates, Score = score, Detail = detail.ToString().Trim() }, deficit);
        }
    }
}
