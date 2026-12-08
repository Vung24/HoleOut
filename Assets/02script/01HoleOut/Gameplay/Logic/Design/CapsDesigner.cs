using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace HoleOut.Core
{
    [Serializable]
    public struct NumberBlock
    {
        public string color;
        public int capacity;
        public int wave;
    }

    public sealed class CapsDesignOptions
    {
        public double Seconds = 60;
        public int Seed = 1;
        public int Waves = 1;
        public int MinPerWave = 6;
        public int MaxPerWave = 11;
        public int MinCapacity = 3;
        /// <summary>Hai khối cùng màu, cùng đợt phải lệch ít nhất chừng này (tránh bẫy giả).</summary>
        public int MinGap = 3;
        /// <summary>Số mảnh tối đa của một màu (cộng mọi đợt).</summary>
        public int MaxPiecesPerColor = 3;
        /// <summary>Mảnh nhỏ nhất khi một màu bị chia; màu ít ô hơn mức này giữ nguyên một khối.</summary>
        public int MinSplitPiece = 8;
        /// <summary>Mỗi mảnh của một màu nằm trong khoảng [Min, Max] × số ô trung bình mỗi mảnh của màu đó.</summary>
        public double MinPieceRatio = 0.5, MaxPieceRatio = 1.6;
        /// <summary>
        /// Trọng số thêm cho số kiểu người chơi đọc tranh bị thua và số bẫy sai số. Màn khó cần người chơi
        /// biết ưu tiên màu đang lộ vẫn thua nếu chọn nhầm khối, không chỉ người bấm bừa thua. 0 = như cũ.
        /// </summary>
        public double GreedyLossWeight, TrapWeight;
        public CancellationToken Cancel;
    }

    public sealed class CapsDesignResult
    {
        public List<NumberBlock> Blocks;
        /// <summary>Thứ tự lời giải bền, là chỉ số trong <see cref="Blocks"/>.</summary>
        public List<int> Order;
        public DifficultyReport Report;
        public double Score;
        public int Iterations;
    }

    /// <summary>
    /// Bước 1 của thiết kế tự động: chọn số trên khối và chia đợt cho một bức tranh cố định.
    /// Kết hợp phân tích lớp màu của tranh, đột biến tạo mảnh mồi lệch số, chấp nhận bước ngang
    /// và làm nguội mô phỏng để vượt cực trị địa phương, tìm cách chia vừa có lời giải bền vừa ép người chơi tham thua.
    /// </summary>
    public static class CapsDesigner
    {
        sealed class PictureLayers
        {
            public readonly Dictionary<string, List<int>> Boundaries = new Dictionary<string, List<int>>();
            public readonly List<string> MultiLayerColors = new List<string>();
        }

        public static CapsDesignResult Run(LevelData picture, List<NumberBlock> start, CapsDesignOptions o)
        {
            var rng = new Random(o.Seed);
            var counts = new Dictionary<string, int>();
            var firstRow = new Dictionary<string, int>();
            for (int r = picture.Rows - 1; r >= 0; r--)
                foreach (char ch in picture.grid[r])
                {
                    string k = ch.ToString();
                    counts[k] = counts.TryGetValue(k, out var n) ? n + 1 : 1;
                    if (!firstRow.ContainsKey(k)) firstRow[k] = picture.Rows - 1 - r;
                }

            bool focusTraps = o.GreedyLossWeight > 0 || o.TrapWeight > 0;
            var layers = AnalyzeLayers(picture, counts);
            var cur = start != null && start.Count > 0 && Sums(start, counts)
                ? new List<NumberBlock>(start)
                : BuildInitial(counts, firstRow, layers, o, rng, focusTraps);
            cur = RepairValid(cur, counts, firstRow, layers, o, rng);

            var watch = Stopwatch.StartNew();
            CapsDesignResult best = Valid(cur, o, counts) ? Score(picture, cur, o, false) : null;
            double curScore = best != null ? best.Score : double.PositiveInfinity;
            DifficultyReport curReport = best?.Report;
            double curGreedyEval = curReport != null ? QuickGreedyMetric(curReport) : -1;
            var hallOfFame = new List<CapsDesignResult>();
            if (best != null) AddHallOfFame(hallOfFame, best);
            int it = 0, sinceBest = 0, unsolvableRun = 0, quickSkips = 0;
            double lastBestSec = 0;
            double cycleSec = Math.Max(3.5, o.Seconds / 5.0);

            while (watch.Elapsed.TotalSeconds < o.Seconds)
            {
                o.Cancel.ThrowIfCancellationRequested();
                it++;

                List<NumberBlock> n;
                if (best == null && unsolvableRun >= 10)
                {
                    unsolvableRun = 0;
                    n = RepairValid(BuildInitial(counts, firstRow, layers, o, rng, true), counts, firstRow, layers, o, rng);
                }
                else if (focusTraps && best != null && watch.Elapsed.TotalSeconds - lastBestSec > cycleSec)
                {
                    // Quá lâu không phá kỷ lục: khởi tạo lại hoặc rung mạnh từ bản tốt nhất để mở vùng mới.
                    lastBestSec = watch.Elapsed.TotalSeconds;
                    sinceBest = 0;
                    quickSkips = 0;
                    if (rng.NextDouble() < 0.5)
                    {
                        var kicked = new List<NumberBlock>(best.Blocks);
                        for (int k = 0; k < 2; k++)
                        {
                            var m = Mutate(kicked, counts, firstRow, layers, o, rng);
                            if (m != null && Valid(m, o, counts)) kicked = m;
                        }
                        cur = kicked;
                        curReport = QuickGreedy(picture, cur, o.Waves);
                        curGreedyEval = QuickGreedyMetric(curReport);
                        var ks = Score(picture, cur, o, false);
                        curScore = ks != null ? ks.Score : best.Score + 3.0;
                        if (ks != null)
                        {
                            curReport = ks.Report;
                            AddHallOfFame(hallOfFame, ks);
                            if (ks.Score < best.Score) { best = ks; curScore = ks.Score; }
                        }
                    }
                    else
                    {
                        var fresh = RepairValid(BuildInitial(counts, firstRow, layers, o, rng, true), counts, firstRow, layers, o, rng);
                        if (Valid(fresh, o, counts))
                        {
                            cur = fresh;
                            curReport = QuickGreedy(picture, fresh, o.Waves);
                            curGreedyEval = QuickGreedyMetric(curReport);
                            var fs = Score(picture, fresh, o, false);
                            curScore = fs != null ? fs.Score : double.PositiveInfinity;
                            if (fs != null)
                            {
                                curReport = fs.Report;
                                AddHallOfFame(hallOfFame, fs);
                                if (fs.Score < best.Score) { best = fs; }
                            }
                        }
                    }
                    continue;
                }
                else
                {
                    // 30% lượt dùng đột biến có đích đánh thẳng vào màu giải cứu của kiểu chơi tham đang thắng.
                    n = (focusTraps && curReport != null && curReport.greedyLosses < curReport.greedy.Count && rng.NextDouble() < 0.30)
                        ? MutateAgainstGreedy(picture, cur, curReport, counts, firstRow, layers, o, rng)
                        : null;
                    if (n == null) n = Mutate(cur, counts, firstRow, layers, o, rng);
                    if (n != null && focusTraps && rng.NextDouble() < 0.22)
                    {
                        var n2 = Mutate(n, counts, firstRow, layers, o, rng);
                        if (n2 != null) n = n2;
                    }
                }
                if (n == null || !Valid(n, o, counts)) continue;

                // Vòng lọc nhanh bằng 4 kiểu chơi tham trước khi chạy tìm lời giải bền.
                if (focusTraps && best != null)
                {
                    var quick = QuickGreedy(picture, n, o.Waves);
                    double qMetric = QuickGreedyMetric(quick);
                    int bestGreedy = best.Report.greedyLosses;

                    if (quick.greedyLosses < bestGreedy)
                    {
                        if (quickSkips < 24 && rng.NextDouble() < 0.88)
                        {
                            quickSkips++;
                            continue;
                        }
                        quickSkips = 0;
                    }
                    else if (bestGreedy == 0 && quick.greedyLosses == 0 && qMetric < curGreedyEval - 0.5 && quickSkips < 4)
                    {
                        quickSkips++;
                        continue;
                    }
                    else
                    {
                        quickSkips = 0;
                    }
                }

                var s = Score(picture, n, o, false);
                if (s == null) { unsolvableRun++; continue; }
                unsolvableRun = 0;
                AddHallOfFame(hallOfFame, s);

                if (best == null || s.Score < best.Score)
                {
                    best = s;
                    cur = n;
                    curScore = s.Score;
                    curReport = s.Report;
                    curGreedyEval = QuickGreedyMetric(s.Report);
                    sinceBest = 0;
                    quickSkips = 0;
                    lastBestSec = watch.Elapsed.TotalSeconds;
                    continue;
                }

                sinceBest++;
                double delta = s.Score - curScore;
                double phase = (watch.Elapsed.TotalSeconds % cycleSec) / cycleSec;
                double temp = (focusTraps ? 2.8 : 0.8) * (1.0 - 0.92 * phase);

                // Chấp nhận cả bước ngang (delta <= 0) để đi qua vùng bằng phẳng, và thỉnh thoảng lùi nhẹ để thoát cực trị địa phương.
                if (delta <= 0 || rng.NextDouble() < Math.Exp(-delta / Math.Max(0.15, temp)))
                {
                    cur = n;
                    curScore = s.Score;
                    curReport = s.Report;
                    curGreedyEval = QuickGreedyMetric(s.Report);
                }

                if (sinceBest >= (focusTraps ? 35 : 90))
                {
                    sinceBest = 0;
                    quickSkips = 0;
                    lastBestSec = watch.Elapsed.TotalSeconds;
                    var kicked = new List<NumberBlock>(best.Blocks);
                    for (int k = 0; k < 2; k++)
                    {
                        var m = Mutate(kicked, counts, firstRow, layers, o, rng);
                        if (m != null && Valid(m, o, counts)) kicked = m;
                    }
                    cur = kicked;
                    var ks = Score(picture, cur, o, false);
                    curScore = ks != null ? ks.Score : best.Score + 2.0;
                    curReport = ks != null ? ks.Report : QuickGreedy(picture, cur, o.Waves);
                    curGreedyEval = QuickGreedyMetric(curReport);
                }
            }
            if (hallOfFame.Count > 0)
            {
                // Đo lại đầy đủ top ứng viên tốt nhất với ngân sách chuẩn để chọn bản thực sự khó nhất.
                CapsDesignResult verifiedBest = null;
                foreach (var cand in hallOfFame)
                {
                    var verified = Score(picture, cand.Blocks, o, true);
                    if (verified != null && (verifiedBest == null || verified.Score < verifiedBest.Score))
                        verifiedBest = verified;
                }
                if (verifiedBest != null) best = verifiedBest;
            }
            if (best != null) best.Iterations = it;
            return best;
        }

        static string FindGreedySavior(LevelData picture, List<NumberBlock> bs, int waves, GreedyPolicy policy,
            out string cleanMultiColor, PictureLayers layers, Random rng)
        {
            cleanMultiColor = null;
            var level = NumbersLevel(picture, bs, waves);
            var model = new DrainModel(level);
            var s = model.Initial();
            var choices = new List<int>();
            var exposed = new Dictionary<string, int>();
            var earlyCleanMulti = new List<string>();
            string savior = null;
            int saviorDock = -1;
            int earlyCutoff = Math.Max(3, bs.Count * 3 / 4);

            while (s.Status == DrainStatus.Playing)
            {
                model.Choices(s, choices);
                if (choices.Count == 0) break;
                model.CountExposed(s, exposed);
                int pick = choices[0];
                for (int i = 1; i < choices.Count; i++)
                    if (BetterGreedy(model, policy, choices[i], pick, exposed)) pick = choices[i];

                int dockBefore = s.Dock.Count;
                string col = model.Blocks[pick].color;
                model.LaunchInPlace(s, pick);
                int dockAfter = s.Dock.Count;

                // Màu được chọn khi khay đang chật mà lại giữ/hạ được số hố trên khay chính là màu "giải cứu" người chơi tham.
                if (dockBefore >= model.Slots - 1 && dockAfter <= dockBefore)
                {
                    savior = col;
                    saviorDock = dockBefore;
                }
                else if (saviorDock < model.Slots - 1 && dockBefore > 0 && dockAfter < dockBefore)
                {
                    savior = col;
                    saviorDock = dockBefore;
                }
                // Ghi nhận các màu nhiều lớp thoát sạch khay ở 3/4 đầu ván (nơi dễ tạo kẹt khay nhất).
                if (s.LaunchCount <= earlyCutoff && dockAfter <= dockBefore
                    && layers.Boundaries.TryGetValue(col, out var bnd) && bnd.Count > 0 && !earlyCleanMulti.Contains(col))
                    earlyCleanMulti.Add(col);
            }
            if (earlyCleanMulti.Count > 0) cleanMultiColor = earlyCleanMulti[rng.Next(earlyCleanMulti.Count)];
            return s.Status == DrainStatus.Won ? savior : null;
        }

        static bool BetterGreedy(DrainModel model, GreedyPolicy policy, int a, int b, Dictionary<string, int> exposed)
        {
            BlockData A = model.Blocks[a], B = model.Blocks[b];
            exposed.TryGetValue(A.color, out int ea);
            exposed.TryGetValue(B.color, out int eb);
            switch (policy)
            {
                case GreedyPolicy.MostExposedLargest: return ea != eb ? ea > eb : A.capacity > B.capacity;
                case GreedyPolicy.MostExposedSmallest: return ea != eb ? ea > eb : A.capacity < B.capacity;
                case GreedyPolicy.LargestExposed: return (ea > 0) != (eb > 0) ? ea > 0 : A.capacity > B.capacity;
                default: return (ea > 0) != (eb > 0) ? ea > 0 : A.capacity < B.capacity;
            }
        }

        /// <summary>
        /// Đột biến có đích: theo dõi một kiểu chơi tham đang thắng để phá khối "giải cứu" của nó
        /// (chia nhỏ đều màu giải cứu để đánh kiểu chọn lớn nhất, gom màu giải cứu để đánh kiểu chọn nhỏ nhất,
        /// hoặc làm lệch màu nhiều lớp vừa thoát khay sạch).
        /// </summary>
        static List<NumberBlock> MutateAgainstGreedy(LevelData picture, List<NumberBlock> src, DifficultyReport curReport,
            Dictionary<string, int> counts, Dictionary<string, int> firstRow, PictureLayers layers, CapsDesignOptions o, Random rng)
        {
            if (curReport == null || curReport.greedy.Count == 0) return null;
            var winners = new List<GreedyPolicy>();
            foreach (var g in curReport.greedy) if (g.won) winners.Add(g.policy);
            if (winners.Count == 0) return null;

            var policy = winners[rng.Next(winners.Count)];
            string savior = FindGreedySavior(picture, src, o.Waves, policy, out string cleanMulti, layers, rng);
            var n = new List<NumberBlock>(src);
            var pieceCounts = new Dictionary<string, int>();
            foreach (var b in n) pieceCounts[b.color] = (pieceCounts.TryGetValue(b.color, out var k) ? k : 0) + 1;

            if (policy == GreedyPolicy.LargestExposed && savior != null)
            {
                // Chia đều màu giải cứu ra nhiều mảnh nhỏ để hạ khối lớn nhất xuống dưới khối bẫy của màu khác.
                int curK = pieceCounts[savior];
                int maxAdd = o.MaxPerWave * o.Waves - n.Count;
                int targetK = curK;
                for (int candK = Math.Min(o.MaxPiecesPerColor, curK + Math.Max(1, maxAdd)); candK > curK; candK--)
                    if (CanSplitColor(counts[savior], candK, o)) { targetK = candK; break; }

                // Nếu bàn đã chạm trần MaxPerWave, gom bớt mảnh từ màu đáy một lớp để nhường chỗ cho màu giải cứu.
                if (targetK == curK && CanSplitColor(counts[savior], curK + 1, o))
                {
                    string donor = null;
                    foreach (var kv in pieceCounts)
                        if (kv.Key != savior && kv.Value >= 2 && (firstRow[kv.Key] == 0 || layers.Boundaries[kv.Key].Count == 0))
                        { donor = kv.Key; break; }
                    if (donor == null)
                        foreach (var kv in pieceCounts)
                            if (kv.Key != savior && kv.Value >= 2) { donor = kv.Key; break; }
                    if (donor != null)
                    {
                        n = ReplaceColor(n, donor, new List<int> { counts[donor] }, o, rng);
                        maxAdd = o.MaxPerWave * o.Waves - n.Count;
                        for (int candK = Math.Min(o.MaxPiecesPerColor, curK + maxAdd); candK > curK; candK--)
                            if (CanSplitColor(counts[savior], candK, o)) { targetK = candK; break; }
                    }
                }
                if (targetK > curK)
                {
                    double avg = counts[savior] / (double)targetK;
                    int minC = Math.Max(o.MinSplitPiece, (int)Math.Ceiling(avg * o.MinPieceRatio));
                    int maxC = (int)Math.Floor(avg * o.MaxPieceRatio);
                    var even = FillEvenCaps(counts[savior], targetK, minC, maxC, o.Waves == 1 ? o.MinGap : 1);
                    if (even != null)
                    {
                        n = ReplaceColor(n, savior, even, o, rng);
                        SortBlocks(n, firstRow);
                        return n;
                    }
                }
            }
            else if (policy == GreedyPolicy.SmallestExposed && savior != null && pieceCounts[savior] >= 2)
            {
                // Gom màu giải cứu thành ít mảnh hơn (hoặc 1 mảnh lớn) để kiểu chọn nhỏ nhất bỏ qua nó và dính bẫy màu khác.
                int curK = pieceCounts[savior];
                int targetK = rng.NextDouble() < 0.7 ? 1 : curK - 1;
                if (n.Count - (curK - targetK) >= o.MinPerWave * o.Waves)
                {
                    List<int> caps;
                    if (targetK == 1) caps = new List<int> { counts[savior] };
                    else
                    {
                        double avg = counts[savior] / (double)targetK;
                        int minC = Math.Max(o.MinSplitPiece, (int)Math.Ceiling(avg * o.MinPieceRatio));
                        int maxC = (int)Math.Floor(avg * o.MaxPieceRatio);
                        caps = FillEvenCaps(counts[savior], targetK, minC, maxC, o.Waves == 1 ? o.MinGap : 1);
                    }
                    if (caps != null)
                    {
                        n = ReplaceColor(n, savior, caps, o, rng);
                        SortBlocks(n, firstRow);
                        return n;
                    }
                }
            }

            // Phá màu nhiều lớp vừa thoát sạch khay: ép nó thành mảnh vượt biên (hoặc 1 mảnh lớn) để dính trên khay.
            string target = cleanMulti ?? (layers.MultiLayerColors.Count > 0 ? layers.MultiLayerColors[rng.Next(layers.MultiLayerColors.Count)] : null);
            if (target == null) return null;
            int tk = pieceCounts[target];
            if (policy == GreedyPolicy.LargestExposed && rng.NextDouble() < 0.5 && n.Count - (tk - 1) >= o.MinPerWave * o.Waves)
            {
                n = ReplaceColor(n, target, new List<int> { counts[target] }, o, rng);
                SortBlocks(n, firstRow);
                return n;
            }
            var tbnd = layers.Boundaries[target];
            int anchor = tbnd.Count > 0 ? tbnd[rng.Next(tbnd.Count)] + rng.Next(1, 10) : 0;
            var newCaps = BuildBaitCaps(counts[target], Math.Max(2, Math.Min(tk, 3)), anchor, o, rng)
                ?? BuildBaitCaps(counts[target], 2, anchor, o, rng);
            if (newCaps == null) return null;
            n = ReplaceColor(n, target, newCaps, o, rng);
            SortBlocks(n, firstRow);
            return n;
        }

        static DifficultyReport QuickGreedy(LevelData picture, List<NumberBlock> bs, int waves)
        {
            var level = NumbersLevel(picture, bs, waves);
            var model = new DrainModel(level);
            var report = new DifficultyReport();
            DifficultyAnalyzer.MeasureGreedy(model, report);
            return report;
        }

        static double QuickGreedyMetric(DifficultyReport report)
        {
            double score = report.greedyLosses * 10.0;
            foreach (var g in report.greedy)
            {
                if (!g.won) continue;
                score += 1.2 * g.peakDock + 0.25 * Math.Min(g.tightDockSteps, 8);
            }
            return score;
        }

        static void AddHallOfFame(List<CapsDesignResult> hall, CapsDesignResult cand)
        {
            const int maxKeep = 3;
            foreach (var item in hall)
                if (SameBlocks(item.Blocks, cand.Blocks)) return;
            hall.Add(cand);
            hall.Sort((a, b) => a.Score.CompareTo(b.Score));
            if (hall.Count > maxKeep) hall.RemoveAt(hall.Count - 1);
        }

        static bool SameBlocks(List<NumberBlock> a, List<NumberBlock> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i].color != b[i].color || a[i].capacity != b[i].capacity || a[i].wave != b[i].wave) return false;
            return true;
        }

        static List<NumberBlock> RepairValid(List<NumberBlock> cur, Dictionary<string, int> counts,
            Dictionary<string, int> firstRow, PictureLayers layers, CapsDesignOptions o, Random rng)
        {
            for (int t = 0; t < 2000 && !Valid(cur, o, counts); t++)
            {
                var m = Mutate(cur, counts, firstRow, layers, o, rng);
                if (m != null) cur = m;
            }
            return cur;
        }

        /// <summary>
        /// Bóc thử từng lớp màu của tranh theo vài thứ tự đơn giản để phát hiện các màu bị ngăn làm nhiều cụm
        /// và ghi nhận kích thước biên cụm làm gợi ý đặt số khối tạo bẫy.
        /// </summary>
        static PictureLayers AnalyzeLayers(LevelData picture, Dictionary<string, int> counts)
        {
            var info = new PictureLayers();
            int rows = picture.Rows, cols = picture.Columns, n = rows * cols;
            int visibleRows = picture.EffectiveVisibleRows;
            bool windowed = picture.displayMode == PictureDisplayMode.WindowedScroll;
            var initial = new string[n];
            for (int r = 0; r < rows; r++)
            {
                int w = rows - 1 - r;
                string row = picture.grid[r];
                for (int c = 0; c < cols; c++) initial[w * cols + c] = row[c].ToString();
            }

            var boundarySets = new Dictionary<string, HashSet<int>>();
            foreach (var c in counts.Keys) boundarySets[c] = new HashSet<int>();

            var cells = new string[n];
            var exposed = new bool[n];
            var mark = new int[n];
            var queue = new int[n];
            var expCount = new Dictionary<string, int>();
            var minRow = new Dictionary<string, int>();
            var drained = new Dictionary<string, int>();

            var peelRng = new Random(1337);
            for (int mode = 0; mode < 7; mode++)
            {
                Array.Copy(initial, cells, n);
                drained.Clear();
                int rowOffset = 0, remaining = n;
                while (remaining > 0)
                {
                    if (windowed) rowOffset = PictureRules.LowestOccupiedRow(cells, cols, rows);
                    PictureRules.Flood(cells, cols, rows, rowOffset, rowOffset + visibleRows - 1, exposed, mark, queue);
                    expCount.Clear();
                    minRow.Clear();
                    for (int i = 0; i < n; i++)
                    {
                        if (!exposed[i]) continue;
                        string col = cells[i];
                        expCount[col] = expCount.TryGetValue(col, out var cnt) ? cnt + 1 : 1;
                        int wr = i / cols;
                        if (!minRow.TryGetValue(col, out var mr) || wr < mr) minRow[col] = wr;
                    }
                    if (expCount.Count == 0) break;

                    string pick = null;
                    if (mode >= 4)
                    {
                        // Bóc theo thứ tự ngẫu nhiên cố định seed để phát hiện cả biên sinh ra khi bóc nhánh bên trước.
                        int target = peelRng.Next(expCount.Count);
                        int idx = 0;
                        foreach (var col in expCount.Keys) { if (idx++ == target) { pick = col; break; } }
                    }
                    else
                    {
                        int bestMetric = (mode == 1 || mode == 3) ? -1 : int.MaxValue;
                        foreach (var kv in expCount)
                        {
                            int metric = mode == 0 ? kv.Value : mode == 1 ? kv.Value : mode == 2 ? minRow[kv.Key] : counts[kv.Key];
                            bool better = (mode == 1 || mode == 3) ? metric > bestMetric : metric < bestMetric;
                            if (pick == null || better) { pick = kv.Key; bestMetric = metric; }
                        }
                    }

                    // Bóc trọn cụm màu đang thông với đáy mà không đụng sang màu khác.
                    int chunk = 0;
                    while (true)
                    {
                        int removed = 0;
                        for (int i = 0; i < n; i++)
                        {
                            if (!exposed[i] || cells[i] != pick) continue;
                            cells[i] = null;
                            removed++;
                        }
                        if (removed == 0) break;
                        chunk += removed;
                        remaining -= removed;
                        if (remaining == 0) break;
                        if (windowed) rowOffset = PictureRules.LowestOccupiedRow(cells, cols, rows);
                        PictureRules.Flood(cells, cols, rows, rowOffset, rowOffset + visibleRows - 1, exposed, mark, queue);
                    }

                    int cum = (drained.TryGetValue(pick, out var prev) ? prev : 0) + chunk;
                    drained[pick] = cum;
                    int total = counts[pick];
                    if (chunk > 0 && chunk < total) boundarySets[pick].Add(chunk);
                    if (cum > 0 && cum < total) boundarySets[pick].Add(cum);
                }
            }

            foreach (var kv in boundarySets)
            {
                var list = new List<int>(kv.Value);
                list.Sort();
                info.Boundaries[kv.Key] = list;
                if (list.Count > 0) info.MultiLayerColors.Add(kv.Key);
            }
            return info;
        }

        static bool Sums(List<NumberBlock> bs, Dictionary<string, int> counts)
        {
            var sum = new Dictionary<string, int>();
            foreach (var b in bs) sum[b.color] = (sum.TryGetValue(b.color, out var n) ? n : 0) + b.capacity;
            if (sum.Count != counts.Count) return false;
            foreach (var kv in counts) if (!sum.TryGetValue(kv.Key, out var v) || v != kv.Value) return false;
            return true;
        }

        /// <summary>Dữ liệu màn chỉ dùng cho mô hình số: vị trí khối không quan trọng.</summary>
        public static LevelData NumbersLevel(LevelData picture, List<NumberBlock> bs, int waves)
        {
            var level = new LevelData
            {
                levelId = picture.levelId, grid = picture.grid, displayMode = picture.displayMode,
                visibleRows = picture.visibleRows, pictureScale = picture.pictureScale, dockSlots = picture.dockSlots,
                boardWidth = picture.boardWidth, boardHeight = picture.boardHeight,
                pictureCovers = picture.pictureCovers?.ConvertAll(c => c.Copy()) ?? new List<PictureCoverData>()
            };
            for (int w = 0; w < waves; w++) level.waves.Add(new WaveData());
            for (int i = 0; i < bs.Count; i++)
                level.waves[bs[i].wave].blocks.Add(new BlockData { id = i, color = bs[i].color, capacity = bs[i].capacity });
            return level;
        }

        static CapsDesignResult Score(LevelData picture, List<NumberBlock> bs, CapsDesignOptions o, bool exact)
        {
            var level = NumbersLevel(picture, bs, o.Waves);
            bool focusTraps = o.GreedyLossWeight > 0 || o.TrapWeight > 0;
            DifficultyReport report;
            if (exact)
            {
                report = DifficultyAnalyzer.Analyze(level, null, new DifficultyOptions
                {
                    Validate = false, AnalyzeBoard = false,
                    RandomSamples = focusTraps ? 150 : 300,
                    SkipRandomIfUnsolvable = true,
                    SearchNodeLimit = 150000, OracleBudget = 20000, Cancel = o.Cancel
                });
            }
            else
            {
                // Vòng tìm nhanh: bỏ mô phỏng ngẫu nhiên khi tập trung bẫy và chỉ kiểm tra oracle cho các khối cùng màu khác số.
                int timeoutMs = Math.Max(450, Math.Min(900, (int)(o.Seconds * 40)));
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(o.Cancel))
                {
                    cts.CancelAfter(timeoutMs);
                    try
                    {
                        report = DifficultyAnalyzer.Analyze(level, null, new DifficultyOptions
                        {
                            Validate = false, AnalyzeBoard = false,
                            RandomSamples = focusTraps ? 0 : 100,
                            SkipRandomIfUnsolvable = true,
                            SameColorTrapsOnly = focusTraps,
                            SearchNodeLimit = 12000, OracleBudget = 8000, Cancel = cts.Token
                        });
                    }
                    catch (OperationCanceledException) when (!o.Cancel.IsCancellationRequested)
                    {
                        return null;
                    }
                }
            }
            if (!report.solvable || !report.robust) return null;
            // referenceOrder là chỉ số trong mô hình (theo đợt); đổi về chỉ số trong bs qua id.
            var flat = new List<BlockData>();
            foreach (var w in level.waves) flat.AddRange(w.blocks);
            var order = new List<int>();
            foreach (int idx in report.referenceOrder) order.Add(flat[idx].id);

            // Hãm dần thưởng bẫy sai số sau ngưỡng 10 để vừa đẩy bẫy sai số cao vừa không đánh đổi số kiểu chơi tham thua.
            double trapTerm = Math.Min(report.wrongCapacityTraps, 10) + 0.3 * Math.Max(0, report.wrongCapacityTraps - 10);
            double greedyPressure = 0;
            if (focusTraps)
            {
                foreach (var g in report.greedy)
                {
                    if (!g.won) continue;
                    // Thưởng nhẹ vừa đủ làm dốc khi số kiểu thua và bẫy sai số hòa nhau, không lấn át bẫy sai số thật.
                    greedyPressure += 0.12 * g.peakDock + 0.03 * Math.Min(g.tightDockSteps, 5);
                }
            }
            double extraPressure = focusTraps ? 0.12 * report.tightDockSteps + 0.35 * report.delayedTrapSteps : 0;
            double comboBonus = focusTraps && report.greedyLosses >= 3 && report.wrongCapacityTraps >= 3
                ? 3.0 * (report.greedyLosses - 2) + 0.6 * Math.Min(report.wrongCapacityTraps, 10) : 0;

            double objective = report.DesignScore
                + o.GreedyLossWeight * report.greedyLosses
                + o.TrapWeight * trapTerm
                + greedyPressure + extraPressure + comboBonus;

            return new CapsDesignResult
            {
                Blocks = new List<NumberBlock>(bs), Order = order, Report = report,
                Score = -objective
            };
        }

        static bool Valid(List<NumberBlock> bs, CapsDesignOptions o, Dictionary<string, int> counts)
        {
            var perWave = new int[o.Waves];
            foreach (var b in bs)
            {
                // Màu ít ô hơn mức tối thiểu vẫn được một khối bằng đúng số ô của nó.
                int min = Math.Min(o.MinCapacity, counts.TryGetValue(b.color, out var total) ? total : o.MinCapacity);
                if (b.wave < 0 || b.wave >= o.Waves || b.capacity < min) return false;
                perWave[b.wave]++;
            }
            foreach (int n in perWave) if (n < o.MinPerWave || n > o.MaxPerWave) return false;
            var pieces = new Dictionary<string, int>();
            foreach (var b in bs) pieces[b.color] = (pieces.TryGetValue(b.color, out var k) ? k : 0) + 1;
            foreach (var b in bs)
            {
                int k = pieces[b.color];
                if (k == 1) continue;
                if (k > o.MaxPiecesPerColor || b.capacity < o.MinSplitPiece) return false;
                double avg = counts[b.color] / (double)k;
                if (b.capacity < avg * o.MinPieceRatio || b.capacity > avg * o.MaxPieceRatio) return false;
            }
            for (int i = 0; i < bs.Count; i++)
                for (int j = i + 1; j < bs.Count; j++)
                    if (bs[i].color == bs[j].color && bs[i].wave == bs[j].wave && Math.Abs(bs[i].capacity - bs[j].capacity) < o.MinGap)
                        return false;
            return true;
        }

        public static bool CanSplitColor(int total, int pieces, CapsDesignOptions o)
        {
            if (pieces <= 1) return total > 0;
            if (pieces > o.MaxPiecesPerColor) return false;
            double avg = total / (double)pieces;
            int minCap = Math.Max(o.MinSplitPiece, (int)Math.Ceiling(avg * o.MinPieceRatio));
            int maxCap = (int)Math.Floor(avg * o.MaxPieceRatio);
            int gap = o.MinGap <= 0 ? 0 : (o.Waves == 1 ? o.MinGap : Math.Max(1, o.MinGap / o.Waves));
            if (minCap + (pieces - 1) * gap > maxCap) return false;
            int minSum = pieces * minCap + gap * pieces * (pieces - 1) / 2;
            int maxSum = pieces * maxCap - gap * pieces * (pieces - 1) / 2;
            return total >= minSum && total <= maxSum;
        }

        static List<int> BuildBaitCaps(int total, int pieces, int anchor, CapsDesignOptions o, Random rng)
        {
            if (pieces <= 1) return new List<int> { total };
            if (!CanSplitColor(total, pieces, o)) return null;

            double avg = total / (double)pieces;
            int minCap = Math.Max(o.MinSplitPiece, (int)Math.Ceiling(avg * o.MinPieceRatio));
            int maxCap = (int)Math.Floor(avg * o.MaxPieceRatio);
            int gap = o.MinGap <= 0 ? 0 : (o.Waves == 1 ? o.MinGap : 1);

            if (pieces == 2)
            {
                int loFirst = Math.Max(minCap, total - maxCap);
                int hiFirst = Math.Min(maxCap, total - minCap);
                if (loFirst > hiFirst) return null;
                int first;
                if (anchor > 0)
                {
                    first = Math.Max(loFirst, Math.Min(hiFirst, anchor));
                }
                else if (rng.NextDouble() < 0.65)
                {
                    // Tạo một mảnh mồi nhỏ sát đáy khoảng cho phép và một mảnh lớn gánh phần còn lại.
                    int hiBait = Math.Min(hiFirst, Math.Max(loFirst, loFirst + (int)((hiFirst - loFirst) * 0.25)));
                    first = loFirst + rng.Next(Math.Max(1, hiBait - loFirst + 1));
                }
                else
                {
                    // Chia vừa phải (30%-45%) để cả hai mảnh đều đủ lớn kẹt khay khi lấy sớm.
                    int midLo = Math.Max(loFirst, (int)Math.Round(total * 0.30));
                    int midHi = Math.Min(hiFirst, (int)Math.Round(total * 0.46));
                    if (midLo > midHi) { midLo = loFirst; midHi = hiFirst; }
                    first = midLo + rng.Next(Math.Max(1, midHi - midLo + 1));
                }
                int second = total - first;
                if (o.Waves == 1 && Math.Abs(first - second) < o.MinGap) return null;
                return new List<int> { first, second };
            }

            // Từ 3 mảnh trở lên: khi không có mốc, ưu tiên mẫu [mồi nhỏ 1, mồi nhỏ 2, ..., mảnh lớn] để sinh nhiều bẫy sai số.
            var caps = new List<int>(pieces);
            int rem = total;
            int left = pieces;

            if (anchor > 0)
            {
                int a = Math.Max(minCap, Math.Min(maxCap, anchor));
                caps.Add(a);
                rem -= a;
                left--;
            }

            if (anchor <= 0 && rng.NextDouble() < 0.72)
            {
                int curSmall = minCap + rng.Next(0, 3);
                bool ok = true;
                for (int sIdx = 0; sIdx < pieces - 1; sIdx++)
                {
                    if (curSmall > maxCap) { ok = false; break; }
                    caps.Add(curSmall);
                    rem -= curSmall;
                    curSmall += gap + rng.Next(0, 4);
                }
                if (ok && rem >= minCap && rem <= maxCap && (o.Waves > 1 || !HasGapConflict(caps, rem, gap)))
                {
                    caps.Add(rem);
                    return caps;
                }
                caps.Clear();
                rem = total;
                left = pieces;
            }

            // Thêm mảnh mồi nhỏ ở gần minCap để dụ các kiểu chơi tham lấy số nhỏ.
            int smallLo = minCap;
            int smallHi = Math.Min(maxCap, minCap + Math.Max(4, (int)(avg * 0.35)));
            for (int tries = 0; tries < 8 && left >= 2; tries++)
            {
                int sm = smallLo + rng.Next(Math.Max(1, smallHi - smallLo + 1));
                int remainAfter = rem - sm;
                int minRem = (left - 1) * minCap;
                int maxRem = (left - 1) * maxCap;
                if (remainAfter < minRem || remainAfter > maxRem) continue;
                if (o.Waves == 1 && HasGapConflict(caps, sm, gap)) continue;
                caps.Add(sm);
                rem = remainAfter;
                left--;
                break;
            }

            if (left == 1)
            {
                if (rem < minCap || rem > maxCap) return null;
                if (o.Waves == 1 && HasGapConflict(caps, rem, gap)) return null;
                caps.Add(rem);
                return caps;
            }

            // Chia phần còn lại thành `left` mảnh cách nhau ít nhất `gap`, tránh đụng các mảnh đã đặt.
            var rest = FillEvenCaps(rem, left, minCap, maxCap, gap);
            if (rest == null) return null;
            caps.AddRange(rest);

            if (o.Waves == 1)
            {
                for (int i = 0; i < caps.Count; i++)
                    for (int j = i + 1; j < caps.Count; j++)
                        if (Math.Abs(caps[i] - caps[j]) < o.MinGap) return null;
            }
            return caps;
        }

        static bool HasGapConflict(List<int> caps, int value, int gap)
        {
            for (int i = 0; i < caps.Count; i++)
                if (Math.Abs(caps[i] - value) < gap) return true;
            return false;
        }

        static List<int> FillEvenCaps(int total, int n, int minCap, int maxCap, int gap)
        {
            if (n <= 0) return null;
            if (n == 1) return total >= minCap && total <= maxCap ? new List<int> { total } : null;
            int minSum = n * minCap + gap * n * (n - 1) / 2;
            int maxSum = n * maxCap - gap * n * (n - 1) / 2;
            if (minCap + (n - 1) * gap > maxCap || total < minSum || total > maxSum) return null;

            int rem = total - minSum;
            int q = rem / n, r = rem % n;
            var res = new List<int>(n);
            for (int i = 0; i < n; i++) res.Add(minCap + i * gap + q + (i >= n - r ? 1 : 0));
            return res;
        }

        static void SortBlocks(List<NumberBlock> bs, Dictionary<string, int> firstRow)
        {
            // Giữ màu đáy tranh đứng trước để tìm kiếm thứ tự lời giải bền nhanh hơn.
            bs.Sort((a, b) =>
            {
                int cmp = a.wave.CompareTo(b.wave);
                if (cmp != 0) return cmp;
                cmp = firstRow[a.color].CompareTo(firstRow[b.color]);
                if (cmp != 0) return cmp;
                cmp = string.CompareOrdinal(a.color, b.color);
                if (cmp != 0) return cmp;
                return a.capacity.CompareTo(b.capacity);
            });
        }

        static List<NumberBlock> BuildInitial(Dictionary<string, int> counts, Dictionary<string, int> firstRow,
            PictureLayers layers, CapsDesignOptions o, Random rng, bool biasTraps)
        {
            int minBudget = o.MinPerWave * o.Waves;
            int maxBudget = o.MaxPerWave * o.Waves;
            int budget = biasTraps
                ? minBudget + rng.Next(Math.Max(1, maxBudget - minBudget + 1))
                : (minBudget + maxBudget) / 2;

            var k = new Dictionary<string, int>();
            foreach (var c in counts.Keys) k[c] = 1;
            int extra = budget - counts.Count;

            if (biasTraps && extra > 0)
            {
                // Ưu tiên tách mỗi màu nhiều lớp thành 2 mảnh (1 mồi nhỏ + 1 mảnh lớn vượt biên lớp) trước.
                var priority = new List<string>(layers.MultiLayerColors);
                for (int idx = priority.Count - 1; idx > 0; idx--)
                {
                    int sw = rng.Next(idx + 1);
                    var tmp = priority[idx]; priority[idx] = priority[sw]; priority[sw] = tmp;
                }
                foreach (var c in priority)
                {
                    if (extra <= 0) break;
                    if (!CanSplitColor(counts[c], 2, o)) continue;
                    k[c] = 2;
                    extra--;
                }
            }

            for (; extra > 0; extra--)
            {
                string pick = null;
                double weight = 0;
                foreach (var kv in counts)
                {
                    int nextCount = k[kv.Key] + 1;
                    if (!CanSplitColor(kv.Value, nextCount, o)) continue;
                    double next;
                    if (biasTraps)
                    {
                        // Không dồn mảnh vào màu một lớp nằm sát đáy tranh (không tạo bẫy); ưu tiên chia nhỏ màu lớn trên cao hoặc thêm mảnh cho màu nhiều lớp.
                        bool multi = layers.Boundaries.TryGetValue(kv.Key, out var bnd) && bnd.Count > 0;
                        double role = !multi ? (firstRow[kv.Key] > 0 ? 3.5 : 0.05) : (nextCount <= 3 && kv.Value >= 45 ? 2.0 : 0.45);
                        next = (kv.Value / (double)nextCount) * role * (0.55 + 0.9 * rng.NextDouble());
                    }
                    else
                    {
                        next = kv.Value / (double)nextCount;
                    }
                    if (next > weight) { weight = next; pick = kv.Key; }
                }
                if (pick == null) break;
                k[pick]++;
            }

            var bs = new List<NumberBlock>();
            foreach (var kv in counts)
            {
                int n = k[kv.Key], total = kv.Value;
                if (n == 1)
                {
                    bs.Add(new NumberBlock { color = kv.Key, capacity = total });
                    continue;
                }

                List<int> caps = null;
                if (biasTraps)
                {
                    bool multi = layers.Boundaries.TryGetValue(kv.Key, out var bnd) && bnd.Count > 0;
                    if (multi)
                    {
                        // Màu nhiều lớp: ưu tiên cặp [mồi nhỏ, mảnh lớn vượt biên] để đồng thời bẫy cả kiểu chọn lớn lẫn chọn nhỏ.
                        int anchor = 0;
                        if (rng.NextDouble() < 0.55)
                            anchor = bnd[rng.Next(bnd.Count)] + rng.Next(0, 6);
                        caps = BuildBaitCaps(total, n, anchor, o, rng) ?? BuildBaitCaps(total, n, 0, o, rng);
                    }
                }

                if (caps != null)
                {
                    foreach (int v in caps) bs.Add(new NumberBlock { color = kv.Key, capacity = v });
                    continue;
                }

                double avg = total / (double)n;
                int minCap = Math.Max(o.MinSplitPiece, (int)Math.Ceiling(avg * o.MinPieceRatio));
                int maxCap = (int)Math.Floor(avg * o.MaxPieceRatio);
                int minStep = o.MinGap;
                int minSumWithFullGap = n * minCap + minStep * n * (n - 1) / 2;
                int maxSumWithFullGap = n * maxCap - minStep * n * (n - 1) / 2;
                if (minCap + (n - 1) * minStep > maxCap || total < minSumWithFullGap || total > maxSumWithFullGap)
                    minStep = Math.Max(1, o.MinGap / Math.Max(1, o.Waves));

                int gap = minStep;
                int candidateGap = Math.Min((maxCap - minCap) / (n - 1), (int)((avg - minCap) * 2 / (n - 1)));
                for (int g = candidateGap; g > minStep; g--)
                {
                    int loSum = n * minCap + g * n * (n - 1) / 2;
                    int hiSum = n * maxCap - g * n * (n - 1) / 2;
                    if (total >= loSum && total <= hiSum) { gap = g; break; }
                }

                int baseSum = n * minCap + gap * n * (n - 1) / 2;
                int rem = total - baseSum;
                int q = rem / n, r = rem % n;
                for (int i = 0; i < n; i++)
                {
                    int v = minCap + i * gap + q + (i >= n - r ? 1 : 0);
                    bs.Add(new NumberBlock { color = kv.Key, capacity = v });
                }
            }
            bs.Sort((a, b) => firstRow[a.color].CompareTo(firstRow[b.color]));
            for (int i = 0; i < bs.Count; i++)
            {
                var b = bs[i];
                b.wave = Math.Min(o.Waves - 1, i * o.Waves / bs.Count);
                bs[i] = b;
            }
            SortBlocks(bs, firstRow);
            return bs;
        }

        static List<NumberBlock> ReplaceColor(List<NumberBlock> src, string color, List<int> newCaps, CapsDesignOptions o, Random rng)
        {
            var n = new List<NumberBlock>(src.Count + newCaps.Count);
            int preferredWave = 0;
            bool hadWave = false;
            foreach (var b in src)
            {
                if (b.color == color) { if (!hadWave) { preferredWave = b.wave; hadWave = true; } continue; }
                n.Add(b);
            }
            foreach (int cap in newCaps)
                n.Add(new NumberBlock { color = color, capacity = cap, wave = o.Waves == 1 ? 0 : (rng.NextDouble() < 0.7 ? preferredWave : rng.Next(o.Waves)) });
            return n;
        }

        static List<NumberBlock> Mutate(List<NumberBlock> src, Dictionary<string, int> counts,
            Dictionary<string, int> firstRow, PictureLayers layers, CapsDesignOptions o, Random rng)
        {
            var n = new List<NumberBlock>(src);
            bool focusTraps = o.GreedyLossWeight > 0 || o.TrapWeight > 0;
            double t = rng.NextDouble();

            // Đổi đợt chỉ áp dụng khi màn có từ 2 đợt trở lên.
            if (o.Waves >= 2 && t < 0.18)
            {
                int idx = rng.Next(n.Count);
                var b = n[idx];
                b.wave = (b.wave + 1 + rng.Next(o.Waves - 1)) % o.Waves;
                n[idx] = b;
                SortBlocks(n, firstRow);
                return n;
            }

            if (focusTraps && t < 0.44 && layers.MultiLayerColors.Count > 0)
            {
                // Đột biến bám biên lớp màu: đặt một mảnh đúng (hoặc vượt biên một chút) để ép áp lực khay và tạo bẫy sai số.
                string c = layers.MultiLayerColors[rng.Next(layers.MultiLayerColors.Count)];
                var bnd = layers.Boundaries[c];
                int curPieces = 0;
                foreach (var b in n) if (b.color == c) curPieces++;

                int targetPieces = curPieces < 2 ? 2 : curPieces;
                double changeK = rng.NextDouble();
                if (changeK < 0.18 && n.Count < o.MaxPerWave * o.Waves) targetPieces = Math.Min(o.MaxPiecesPerColor, curPieces + 1);
                else if (changeK < 0.42 && curPieces > 2 && n.Count > o.MinPerWave * o.Waves) targetPieces = 2;

                int rawAnchor = bnd[rng.Next(bnd.Count)];
                // Gồm cả khớp đúng biên (tạo bẫy cho mảnh lớn/nhỏ hơn) lẫn vượt biên (ép hố phải giữ chỗ trên khay).
                int[] deltas = { 0, 0, -2, -1, 1, 2, 4, 7, 12, 18 };
                int anchor = rawAnchor + deltas[rng.Next(deltas.Length)];
                var caps = BuildBaitCaps(counts[c], targetPieces, anchor, o, rng);
                if (caps == null && targetPieces > 2 && n.Count - (curPieces - 2) >= o.MinPerWave * o.Waves)
                    caps = BuildBaitCaps(counts[c], 2, anchor, o, rng);
                if (caps == null) return null;
                n = ReplaceColor(n, c, caps, o, rng);
                SortBlocks(n, firstRow);
                return n;
            }

            if (focusTraps && t < 0.66)
            {
                // Đột biến tạo cặp mồi cực lệch [mồi rất nhỏ, mảnh rất lớn] (2 mảnh) hoặc bộ 3 mảnh lệch cho màu nhiều lớp.
                var colors = new List<string>(counts.Keys);
                string c = layers.MultiLayerColors.Count > 0 && rng.NextDouble() < 0.78
                    ? layers.MultiLayerColors[rng.Next(layers.MultiLayerColors.Count)]
                    : colors[rng.Next(colors.Count)];
                int curPieces = 0;
                foreach (var b in n) if (b.color == c) curPieces++;
                int targetPieces = rng.NextDouble() < 0.45 ? 2
                    : (rng.NextDouble() < 0.5 && n.Count < o.MaxPerWave * o.Waves ? Math.Min(o.MaxPiecesPerColor, Math.Max(3, curPieces + 1)) : Math.Max(2, curPieces));
                var caps = BuildBaitCaps(counts[c], targetPieces, 0, o, rng);
                if (caps == null) return null;
                n = ReplaceColor(n, c, caps, o, rng);
                // Nếu giảm về 2 mảnh làm hụt MinPerWave, tự động chia thêm một màu lớn khác để giữ hợp lệ.
                if (n.Count < o.MinPerWave * o.Waves)
                {
                    var pieceCounts = new Dictionary<string, int>();
                    foreach (var b in n) pieceCounts[b.color] = (pieceCounts.TryGetValue(b.color, out var pc) ? pc : 0) + 1;
                    string splitColor = null;
                    int biggest = 0;
                    foreach (var kv in counts)
                        if (kv.Key != c && CanSplitColor(kv.Value, pieceCounts[kv.Key] + 1, o) && kv.Value / (pieceCounts[kv.Key] + 1) > biggest)
                        { biggest = kv.Value / (pieceCounts[kv.Key] + 1); splitColor = kv.Key; }
                    if (splitColor != null)
                    {
                        var sc = BuildBaitCaps(counts[splitColor], pieceCounts[splitColor] + 1, 0, o, rng)
                            ?? FillEvenCaps(counts[splitColor], pieceCounts[splitColor] + 1,
                                Math.Max(o.MinSplitPiece, (int)Math.Ceiling(counts[splitColor] / (double)(pieceCounts[splitColor] + 1) * o.MinPieceRatio)),
                                (int)Math.Floor(counts[splitColor] / (double)(pieceCounts[splitColor] + 1) * o.MaxPieceRatio), o.Waves == 1 ? o.MinGap : 1);
                        if (sc != null) n = ReplaceColor(n, splitColor, sc, o, rng);
                    }
                }
                SortBlocks(n, firstRow);
                return n;
            }

            if (focusTraps && t < 0.86)
            {
                // Đột biến đảo tương quan cỡ khối giữa các màu (phá màu giải cứu cho kiểu chọn lớn nhất hoặc nhỏ nhất).
                var pieceCounts = new Dictionary<string, int>();
                foreach (var b in n) pieceCounts[b.color] = (pieceCounts.TryGetValue(b.color, out var k) ? k : 0) + 1;

                if (rng.NextDouble() < 0.35)
                {
                    // Chọn ngẫu nhiên một màu tầng trên đang có khối lớn rồi chia đều nhỏ xuống, hoặc gom gọn một màu thành 1 khối duy nhất.
                    var bigTop = new List<string>();
                    foreach (var b in n)
                        if (firstRow[b.color] > 0 && b.capacity >= 50 && CanSplitColor(counts[b.color], pieceCounts[b.color] + 1, o) && !bigTop.Contains(b.color))
                            bigTop.Add(b.color);
                    string maxColor = bigTop.Count > 0 ? bigTop[rng.Next(bigTop.Count)] : null;

                    if (maxColor != null && rng.NextDouble() < 0.65)
                    {
                        int newK = Math.Min(o.MaxPiecesPerColor, pieceCounts[maxColor] + (n.Count + 2 <= o.MaxPerWave * o.Waves ? 2 : 1));
                        while (newK > pieceCounts[maxColor] && (!CanSplitColor(counts[maxColor], newK, o) || n.Count + (newK - pieceCounts[maxColor]) > o.MaxPerWave * o.Waves))
                            newK--;
                        if (newK > pieceCounts[maxColor])
                        {
                            double avg = counts[maxColor] / (double)newK;
                            int minC = Math.Max(o.MinSplitPiece, (int)Math.Ceiling(avg * o.MinPieceRatio));
                            int maxC = (int)Math.Floor(avg * o.MaxPieceRatio);
                            var even = FillEvenCaps(counts[maxColor], newK, minC, maxC, o.Waves == 1 ? o.MinGap : 1);
                            if (even != null)
                            {
                                n = ReplaceColor(n, maxColor, even, o, rng);
                                SortBlocks(n, firstRow);
                                return n;
                            }
                        }
                    }
                    else
                    {
                        // Gom một màu nhiều mảnh về 1 khối duy nhất để vượt ngưỡng lớp hoặc ép kiểu chọn số nhỏ bỏ qua màu giải cứu.
                        var multiPiece = new List<string>();
                        foreach (var kv in pieceCounts)
                            if (kv.Value >= 2 && n.Count - (kv.Value - 1) >= o.MinPerWave * o.Waves) multiPiece.Add(kv.Key);
                        if (multiPiece.Count > 0)
                        {
                            string pick = multiPiece[rng.Next(multiPiece.Count)];
                            n = ReplaceColor(n, pick, new List<int> { counts[pick] }, o, rng);
                            SortBlocks(n, firstRow);
                            return n;
                        }
                    }
                }

                // Chuyển ngân sách số khối giữa hai màu (gộp màu A, tách màu B) mà không làm đổi tổng số khối.
                var mergeable = new List<string>();
                var splittable = new List<string>();
                foreach (var kv in counts)
                {
                    int k = pieceCounts[kv.Key];
                    if (k >= 2) mergeable.Add(kv.Key);
                    if (CanSplitColor(kv.Value, k + 1, o)) splittable.Add(kv.Key);
                }
                if (mergeable.Count == 0 || splittable.Count == 0) return null;

                // Ưu tiên bớt mảnh từ màu đang bị chia quá vụn (>= 3 mảnh) và dồn sang màu 1 mảnh hoặc màu lớn chưa chia nhỏ.
                string from = mergeable[rng.Next(mergeable.Count)];
                foreach (var m in mergeable)
                    if (pieceCounts[m] >= 3 && rng.NextDouble() < 0.65) { from = m; break; }

                string to = splittable[rng.Next(splittable.Count)];
                if (rng.NextDouble() < 0.75)
                {
                    var preferred = new List<string>();
                    foreach (var s in splittable)
                        if (s != from && (pieceCounts[s] == 1 || (layers.Boundaries[s].Count == 0 && counts[s] >= 100))) preferred.Add(s);
                    if (preferred.Count > 0) to = preferred[rng.Next(preferred.Count)];
                }
                if (from == to) return null;

                var fromIdx = new List<int>();
                for (int idx = 0; idx < n.Count; idx++) if (n[idx].color == from) fromIdx.Add(idx);
                int aIdx = fromIdx[rng.Next(fromIdx.Count)];
                int bIdx = fromIdx[rng.Next(fromIdx.Count)];
                if (aIdx == bIdx) bIdx = fromIdx[(fromIdx.IndexOf(aIdx) + 1) % fromIdx.Count];
                var merged = n[bIdx];
                merged.capacity += n[aIdx].capacity;
                n[bIdx] = merged;
                n.RemoveAt(aIdx);

                int toPieces = pieceCounts[to] + 1;
                bool toMulti = layers.Boundaries[to].Count > 0;
                List<int> newCaps;
                if (toMulti && !(firstRow[to] > 0 && counts[to] >= 120 && rng.NextDouble() < 0.35))
                {
                    int anchor = rng.NextDouble() < 0.6 ? layers.Boundaries[to][rng.Next(layers.Boundaries[to].Count)] + rng.Next(0, 6) : 0;
                    newCaps = BuildBaitCaps(counts[to], toPieces, anchor, o, rng) ?? BuildBaitCaps(counts[to], toPieces, 0, o, rng);
                }
                else
                {
                    // Màu lớn ở phần trên: chia đều hơn để hạ khối lớn nhất xuống, tránh giải cứu người chơi tham chọn số to.
                    double avg = counts[to] / (double)toPieces;
                    int minCap = Math.Max(o.MinSplitPiece, (int)Math.Ceiling(avg * o.MinPieceRatio));
                    int maxCap = (int)Math.Floor(avg * o.MaxPieceRatio);
                    newCaps = FillEvenCaps(counts[to], toPieces, minCap, maxCap, o.Waves == 1 ? o.MinGap : 1);
                }
                if (newCaps == null) return null;
                n = ReplaceColor(n, to, newCaps, o, rng);
                SortBlocks(n, firstRow);
                return n;
            }

            // Các đột biến cơ bản: dời số giữa hai mảnh cùng màu, tách khối hoặc gộp khối.
            int i = rng.Next(n.Count);
            var same = new List<int>();
            for (int j = 0; j < n.Count; j++) if (j != i && n[j].color == n[i].color) same.Add(j);

            double u = rng.NextDouble();
            if (u < 0.55)
            {
                if (same.Count == 0) return null;
                int j = same[rng.Next(same.Count)];
                int span = rng.NextDouble() < 0.5 ? 6 : Math.Max(8, n[i].capacity / 2);
                int d = 1 + rng.Next(span);
                var a = n[i]; var b = n[j];
                a.capacity -= d; b.capacity += d;
                n[i] = a; n[j] = b;
            }
            else if (u < 0.80)
            {
                var a = n[i];
                if (a.capacity < 2 * o.MinSplitPiece) return null;
                int p = focusTraps && rng.NextDouble() < 0.6
                    ? o.MinSplitPiece + rng.Next(Math.Max(1, Math.Min(a.capacity - 2 * o.MinSplitPiece, Math.Max(4, a.capacity / 4))))
                    : (int)Math.Round(a.capacity * (0.35 + 0.3 * rng.NextDouble()));
                a.capacity -= p;
                n[i] = a;
                n.Add(new NumberBlock { color = a.color, capacity = p, wave = rng.Next(o.Waves) });
            }
            else
            {
                if (same.Count == 0) return null;
                int j = same[rng.Next(same.Count)];
                var b = n[j]; b.capacity += n[i].capacity; n[j] = b;
                n.RemoveAt(i);
            }
            SortBlocks(n, firstRow);
            return n;
        }
    }
}
