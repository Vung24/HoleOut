using System;
using System.Collections.Generic;
using System.Threading;

namespace HoleOut.Core
{
    public sealed class DifficultyOptions
    {
        public int RandomSamples = 300;
        public uint RandomSeed = 12345;
        /// <summary>Số nút tối đa khi máy tìm lời giải bền.</summary>
        public int SearchNodeLimit = 400000;
        /// <summary>Ngân sách mỗi câu hỏi "lấy khối này còn thắng được không".</summary>
        public int OracleBudget = 60000;
        /// <summary>Số trạng thái bàn tối đa khi tìm số lần dời.</summary>
        public int BoardStateLimit = 15000;
        /// <summary>Kiểm tra dữ liệu bằng validator trước khi đo. Tắt khi chỉ đo số (vị trí khối chưa có).</summary>
        public bool Validate = true;
        /// <summary>Đo mồi và số lần dời trên bàn. Tắt khi chỉ cần đo số và đợt.</summary>
        public bool AnalyzeBoard = true;
        /// <summary>Bỏ qua mô phỏng ngẫu nhiên nếu màn không có lời giải bền (tiết kiệm thời gian khi tự thiết kế).</summary>
        public bool SkipRandomIfUnsolvable;
        /// <summary>Khi đo từng bước chỉ kiểm tra lựa chọn cùng màu khác số (nhanh hơn nhiều cho vòng tìm số khối).</summary>
        public bool SameColorTrapsOnly;
        public CancellationToken Cancel;
    }

    /// <summary>
    /// Đo độ khó một màn không cần mechanic mới: tỉ lệ thắng ngẫu nhiên, người chơi tham,
    /// bẫy sai số, mồi sát cổng và số lần dời. Luật tranh/khay lấy từ <see cref="DrainModel"/>,
    /// luật bàn từ <see cref="DragSolver"/>.
    /// </summary>
    public static class DifficultyAnalyzer
    {
        public static DifficultyReport Analyze(LevelData level, LevelSolution solution = null, DifficultyOptions options = null)
        {
            options = options ?? new DifficultyOptions();
            var report = new DifficultyReport { analysisVersion = DifficultyReport.CurrentAnalysisVersion };

            var errors = options.Validate ? LevelValidator.Validate(level) : new List<string>();
            if (errors.Count > 0)
            {
                report.notes.Add("Dữ liệu màn chưa hợp lệ:");
                report.notes.AddRange(errors);
                return report;
            }

            var models = OrderSearch.CreateModels(level);
            var model = models[0];
            var oracle = new WinOracle(model, options.Cancel);
            var pictureColors = new HashSet<char>();
            foreach (var row in level.grid) foreach (char color in row) pictureColors.Add(color);
            report.pictureColors = pictureColors.Count;

            if (!options.SkipRandomIfUnsolvable) MeasureRandom(model, options, report);
            MeasureGreedy(model, report);

            var order = PickReference(level, solution, models, oracle, options, report);
            if (order == null) return report;

            if (options.SkipRandomIfUnsolvable) MeasureRandom(model, options, report);

            report.solvable = true;
            report.referenceOrder = order;
            MeasureSteps(model, oracle, order, options, report);
            if (options.AnalyzeBoard) MeasureBoard(level, model, oracle, order, options, report);
            Aggregate(report);
            return report;
        }

        // ───────────── Thứ tự tham chiếu ─────────────

        static List<int> PickReference(LevelData level, LevelSolution solution, DrainModel[] models,
            WinOracle oracle, DifficultyOptions options, DifficultyReport report)
        {
            var model = models[0];
            List<int> fromSolution = null;
            if (solution != null && solution.HasSteps)
            {
                fromSolution = new List<int>();
                var seen = new HashSet<int>();
                foreach (var st in solution.steps)
                {
                    if (st.kind != SolutionStepKind.Exit) continue;
                    int idx = seen.Add(st.block) ? model.IndexOfBlockId(st.block) : model.IndexOfInnerBlockId(st.block);
                    if (idx < 0) { report.notes.Add($"Lời giải nhắc khối {st.block} không có trong màn."); fromSolution = null; break; }
                    fromSolution.Add(idx);
                }
            }

            if (fromSolution != null)
            {
                var end = model.Play(fromSolution);
                if (end.Status == DrainStatus.Won)
                {
                    if (OrderSearch.IsRobust(level, fromSolution, models))
                    {
                        report.referenceSource = "solution";
                        report.robust = true;
                        return fromSolution;
                    }
                    report.notes.Add("Lời giải hiện có không bền: thua với ít nhất một kiểu duyệt ô.");
                }
                else
                    report.notes.Add($"Lời giải hiện có không thắng trong mô hình nhanh (dừng sau {end.LaunchCount} khối, còn {end.Remaining} ô). " +
                                     "Nếu replay trong game vẫn thắng thì mô hình đang lệch luật.");
            }

            var found = OrderSearch.FindRobust(oracle, models, options.SearchNodeLimit, options.Cancel);
            if (found.Order != null)
            {
                report.referenceSource = "search";
                report.robust = true;
                return found.Order;
            }

            if (fromSolution != null && model.Play(fromSolution).Status == DrainStatus.Won)
            {
                report.referenceSource = "solution";
                report.robust = false;
                return fromSolution;
            }

            report.searchExhausted = found.Exhausted;
            report.notes.Add(found.Exhausted
                ? $"Đã duyệt {found.Nodes} nút mà chưa thấy lời giải bền."
                : "Không có thứ tự đưa khối nào thắng với cả 4 kiểu duyệt ô.");
            return null;
        }

        // ───────────── Ngẫu nhiên và người chơi tham ─────────────

        static void MeasureRandom(DrainModel model, DifficultyOptions options, DifficultyReport report)
        {
            uint rng = options.RandomSeed;
            var choices = new List<int>();
            int wins = 0;
            for (int t = 0; t < options.RandomSamples; t++)
            {
                var s = model.Initial();
                while (s.Status == DrainStatus.Playing)
                {
                    model.Choices(s, choices);
                    if (choices.Count == 0) break;
                    rng = rng * 1664525u + 1013904223u;
                    model.LaunchInPlace(s, choices[(int)(rng / 4294967296.0 * choices.Count)]);
                }
                if (s.Status == DrainStatus.Won) wins++;
            }
            report.randomSamples = options.RandomSamples;
            report.randomWins = wins;
        }

        internal static void MeasureGreedy(DrainModel model, DifficultyReport report)
        {
            var exposed = new Dictionary<string, int>();
            var choices = new List<int>();
            foreach (GreedyPolicy policy in Enum.GetValues(typeof(GreedyPolicy)))
            {
                var s = model.Initial();
                int peakDock = 0, tightSteps = 0;
                while (s.Status == DrainStatus.Playing)
                {
                    model.Choices(s, choices);
                    if (choices.Count == 0) break;
                    model.CountExposed(s, exposed);
                    model.LaunchInPlace(s, Pick(model, policy, choices, exposed));
                    if (s.Dock.Count > peakDock) peakDock = s.Dock.Count;
                    if (s.Status == DrainStatus.Playing && s.Dock.Count >= model.Slots - 1) tightSteps++;
                }
                bool won = s.Status == DrainStatus.Won;
                if (!won) peakDock = model.Slots;
                report.greedy.Add(new GreedyResult
                {
                    policy = policy, won = won, launched = s.LaunchCount,
                    peakDock = peakDock, tightDockSteps = tightSteps
                });
                if (!won) report.greedyLosses++;
            }
        }

        static int Pick(DrainModel model, GreedyPolicy policy, List<int> choices, Dictionary<string, int> exposed)
        {
            int best = choices[0];
            for (int i = 1; i < choices.Count; i++)
                if (Better(model, policy, choices[i], best, exposed)) best = choices[i];
            return best;
        }

        /// <summary>a tốt hơn b theo quy tắc; hòa thì giữ khối đứng trước.</summary>
        static bool Better(DrainModel model, GreedyPolicy policy, int a, int b, Dictionary<string, int> exposed)
        {
            BlockData A = model.Blocks[a], B = model.Blocks[b];
            exposed.TryGetValue(A.color, out int ea);
            exposed.TryGetValue(B.color, out int eb);
            switch (policy)
            {
                case GreedyPolicy.MostExposedLargest:
                    return ea != eb ? ea > eb : A.capacity > B.capacity;
                case GreedyPolicy.MostExposedSmallest:
                    return ea != eb ? ea > eb : A.capacity < B.capacity;
                case GreedyPolicy.LargestExposed:
                    return (ea > 0) != (eb > 0) ? ea > 0 : A.capacity > B.capacity;
                default:
                    return (ea > 0) != (eb > 0) ? ea > 0 : A.capacity < B.capacity;
            }
        }

        // ───────────── Bẫy theo từng bước ─────────────

        static void MeasureSteps(DrainModel model, WinOracle oracle, List<int> order, DifficultyOptions options, DifficultyReport report)
        {
            var s = model.Initial();
            var choices = new List<int>();
            var exposed = new Dictionary<string, int>();
            var exposedAfter = new Dictionary<string, int>();
            var losingColors = new Dictionary<string, bool>();
            foreach (int id in order)
            {
                var correct = model.Blocks[id];
                var step = new StepReport
                {
                    blockId = correct.id, wave = model.BlockWave[id], color = correct.color, capacity = correct.capacity
                };
                model.Choices(s, choices);
                step.choices = choices.Count;
                model.CountExposed(s, exposed);
                losingColors.Clear();
                foreach (int j in choices) losingColors[model.Blocks[j].color] = true;
                losingColors[correct.color] = false;
                foreach (int j in choices)
                {
                    if (j == id) continue;
                    var other = model.Blocks[j];
                    bool sameColorDiffCap = ReferenceEquals(other.color, correct.color) && other.capacity != correct.capacity;
                    if (options.SameColorTrapsOnly && !sameColorDiffCap) continue;
                    var next = model.Launch(s, j);
                    var v = oracle.CanWin(next, options.OracleBudget);
                    if (v != WinVerdict.Lose) losingColors[other.color] = false;
                    if (v != WinVerdict.Lose) continue;
                    step.losingChoices++;
                    if (next.Status == DrainStatus.Playing && next.Remaining < s.Remaining) step.delayedTraps++;
                    if (sameColorDiffCap) step.wrongCapacityTraps++;
                }
                // Chỉ tính bẫy chọn màu khi màu đúng và màu sai đều đang lộ; khác số cùng màu không tính.
                if (!options.SameColorTrapsOnly && exposed.ContainsKey(correct.color))
                    foreach (var color in losingColors)
                        if (color.Value && exposed.ContainsKey(color.Key)) step.wrongColorChoices++;
                step.tightDockDecision = choices.Count > 1 && step.losingChoices > 0 && model.Slots - s.Dock.Count == 1;
                model.LaunchInPlace(s, id);
                model.CountExposed(s, exposedAfter);
                foreach (var color in exposedAfter.Keys)
                    if (color != correct.color && !exposed.ContainsKey(color)) step.newExposedColors++;
                step.freeSlotsAfter = model.Slots - s.Dock.Count;
                report.steps.Add(step);
            }
        }

        // ───────────── Bàn: mồi và số lần dời ─────────────

        static void MeasureBoard(LevelData level, DrainModel model, WinOracle oracle, List<int> order, DifficultyOptions options, DifficultyReport report)
        {
            bool hasMystery = false;
            foreach (var b in model.Blocks) hasMystery |= b.mystery;
            if (hasMystery) report.notes.Add("Có khối bí ẩn: phần bàn coi mọi khối đã lộ màu.");

            var s = model.Initial();
            var choices = new List<int>();
            int wave = -1;
            var board = new List<BlockData>();
            var gates = BlockBoard.CopyGates(level.gates);

            for (int k = 0; k < order.Count; k++)
            {
                options.Cancel.ThrowIfCancellationRequested();
                int id = order[k];
                if (board.Count == 0)
                {
                    wave++;
                    if (wave >= level.waves.Count) { report.boardError = "Thứ tự tham chiếu dài hơn số đợt."; return; }
                    foreach (var b in level.waves[wave].blocks) { var c = b.Copy(); c.mystery = false; board.Add(c); }
                }

                var targetData = model.Blocks[id];
                var target = board.Find(b => b.id == targetData.id);
                if (target == null) { report.boardError = $"Bước {k + 1}: khối {targetData.id} không có trên bàn đợt {wave + 1}."; return; }

                model.Choices(s, choices);
                var step = report.steps[k];
                foreach (var b in board)
                {
                    if (b == target || !BoardReach.CanExit(b, board, gates, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells)) continue;
                    step.directBlocks++;
                    int j = model.CurrentIndexOf(s, b.id);
                    if (!choices.Contains(j)) continue;
                    if (oracle.CanWin(model.Launch(s, j), options.OracleBudget) != WinVerdict.Lose) continue;
                    step.baitBlocks++;
                    if (b.color == target.color && b.capacity != target.capacity) step.wrongCapacityBait++;
                }

                if (target.Frozen) { report.boardError = $"Bước {k + 1}: khối {target.id} còn {target.ice} lớp băng."; return; }
                List<BlockData> openingBoard = null;
                if (k == 0)
                {
                    openingBoard = new List<BlockData>();
                    foreach (var b in board) openingBoard.Add(b.Copy());
                }
                var moves = BoardReach.Unlock(target, board, gates, options.BoardStateLimit, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);
                if (moves == null)
                {
                    report.boardError = $"Bước {k + 1}: khối {target.id} ({target.color}{target.capacity}) không ra được cổng trong giới hạn {options.BoardStateLimit} trạng thái.";
                    return;
                }
                step.unlockMoves = moves.Count;
                if (k == 0) report.initialUnlockMoves = BoardReach.MinimumUnlockMoves(openingBoard, gates, moves.Count, options.BoardStateLimit, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);
                var blockers = new HashSet<int>();
                foreach (var move in moves) blockers.Add(move.Block);
                step.unlockBlockers = blockers.Count;
                if (target.Layered)
                {
                    var exit = BoardReach.ExitPath(target, board, gates, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells);
                    if (exit.HasValue && exit.Value.path.Count > 0)
                    {
                        var last = exit.Value.path[exit.Value.path.Count - 1];
                        target.gx = last.x;
                        target.gy = last.y;
                    }
                    target.PeelLayer();
                }
                else
                {
                    board.Remove(target);
                    BlockBoard.ThawAfterExit(board);
                    BlockBoard.UnlockGatesAfterExit(gates);
                }
                model.LaunchInPlace(s, id);
            }
            report.boardAnalyzed = true;
        }

        static void Aggregate(DifficultyReport report)
        {
            int run = 0;
            for (int index = 0; index < report.steps.Count; index++)
            {
                var st = report.steps[index];
                report.wrongCapacityTraps += st.wrongCapacityTraps;
                if (st.tightDockDecision) report.tightDockSteps++;
                if (st.delayedTraps > 0) report.delayedTrapSteps++;
                if (st.wrongColorChoices > 0) report.colorOrderSteps++;
                if (st.newExposedColors > 0) report.colorUnlockSteps++;
                if (st.wave == 0) report.wrongCapacityTrapsWave1 += st.wrongCapacityTraps;
                if (report.boardAnalyzed)
                {
                    if (st.baitBlocks > 0) report.baitSteps++;
                    report.totalUnlockMoves += st.unlockMoves;
                    if (st.unlockMoves > 0) report.unlockSteps++;
                    if (st.unlockMoves >= 2) report.multiMoveUnlockSteps++;
                    if (index < DifficultyReport.OpeningStepCount)
                    {
                        report.openingUnlockMoves += st.unlockMoves;
                        if (st.baitBlocks > 0) report.openingBaitSteps++;
                    }
                }
                run = st.HasPressure(report.boardAnalyzed) ? 0 : run + 1;
                report.longestBreather = Math.Max(report.longestBreather, run);
            }
        }
    }
}
