using System;
using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Rải cơ chế khối (băng, khóa trục, bí ẩn) vào các màn campaign theo lịch bên dưới.
    /// Mỗi cơ chế có một màn giới thiệu (1 khối) rồi lặp lại thưa dần ở các màn sau. Màn khó giữ nguyên.
    /// Giữ thứ tự đưa khối ra của lời giải cũ; với mỗi khối thử gắn cơ chế, dựng lại lời giải, chạy lại 3 lần
    /// và đo lại độ khó; khối nào làm hỏng lời giải thì bỏ qua và thử khối khác.
    /// </summary>
    public static class MechanicSchedule
    {
        public enum Mechanic { Ice, Axis, Mystery }

        struct Entry
        {
            public string Level;
            public Mechanic Mechanic;
            public int Count;
            public Entry(string level, Mechanic mechanic, int count) { Level = level; Mechanic = mechanic; Count = count; }
        }

        static readonly Entry[] Schedule =
        {
            // Băng: giới thiệu màn 11, lặp lại 12, 13, 14, 15, 20, 25, 26, 30.
            new Entry("holeout-p12-frog", Mechanic.Ice, 3),
            new Entry("holeout-p14-fish", Mechanic.Ice, 2),
            new Entry("holeout-p16-swan", Mechanic.Ice, 2),
            new Entry("holeout-p17-snail", Mechanic.Ice, 2),
            new Entry("holeout-hard-balloon", Mechanic.Ice, 3),
            new Entry("holeout-hard-lighthouse", Mechanic.Ice, 2),
            new Entry("holeout-hard-garden", Mechanic.Ice, 2),
            new Entry("holeout-p41-crab", Mechanic.Ice, 2),
            new Entry("holeout-p40-candycane", Mechanic.Ice, 2),
            // Khóa trục: giới thiệu màn 16, lặp lại 17, 18, 19, 20, 25, 27, 29, 30.
            new Entry("holeout-p07-ladybug", Mechanic.Axis, 2),
            new Entry("holeout-p33-snowman", Mechanic.Axis, 3),
            new Entry("holeout-p19-ducklings", Mechanic.Axis, 2),
            new Entry("holeout-p53-cactus", Mechanic.Axis, 3),
            new Entry("holeout-hard-lighthouse", Mechanic.Axis, 2),
            new Entry("holeout-hard-garden", Mechanic.Axis, 1),
            new Entry("holeout-l18-full-25x25", Mechanic.Axis, 3),
            new Entry("holeout-p42-whale", Mechanic.Axis, 2),
            new Entry("holeout-p40-candycane", Mechanic.Axis, 3),
            // Bí ẩn: giới thiệu màn 21, lặp lại 23, 24, 28, 30.
            new Entry("holeout-p52-mushroom", Mechanic.Mystery, 1),
            new Entry("holeout-p38-pumpkin", Mechanic.Mystery, 1),
            new Entry("holeout-p31-pinetree", Mechanic.Mystery, 1),
            new Entry("holeout-p44-sailboat", Mechanic.Mystery, 1),
            new Entry("holeout-p40-candycane", Mechanic.Mystery, 1),
        };

        static readonly (int seed, double dt)[] Checks = { (1, 1 / 30.0), (2, 1 / 60.0), (9, 1 / 20.0) };

        [MenuItem("Tools/HoleOut/Rải cơ chế khối vào campaign")]
        public static void ApplyAll()
        {
            var byName = AssetDatabase.FindAssets("t:LevelSO", new[] { "Assets/07data" })
                .Select(g => AssetDatabase.LoadAssetAtPath<LevelSO>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(l => l).GroupBy(l => l.name).ToDictionary(g => g.Key, g => g.First());
            foreach (var e in Schedule)
            {
                if (!byName.TryGetValue(e.Level, out var so)) { Debug.LogWarning($"[Mechanic] Không thấy màn {e.Level}."); continue; }
                Debug.Log($"[Mechanic] {e.Level}: {Apply(so, e.Mechanic, e.Count)}");
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Gắn <paramref name="count"/> khối cơ chế vào màn; trả về tóm tắt.</summary>
        public static string Apply(LevelSO so, Mechanic mechanic, int count)
        {
            if (so.solution == null || !so.solution.HasSteps) return "bỏ qua: màn chưa có lời giải";
            var order = so.solution.steps.Where(s => s.kind == SolutionStepKind.Exit).Select(s => s.block).ToList();
            var doors = new Dictionary<int, GateSide>();
            foreach (var s in so.solution.steps) if (s.kind == SolutionStepKind.Exit) doors[s.block] = s.door;

            var level = Clone(so.data);
            int done = Count(level, mechanic);
            var rng = new System.Random(level.levelId.GetHashCode());
            LevelSolution solution = null;
            var applied = new List<string>();
            foreach (var cand in Candidates(level, order, mechanic, rng))
            {
                if (done >= count) break;
                var b = cand.block;
                var backup = b.Copy();
                ApplyTo(b, mechanic, cand.withinWave, doors.TryGetValue(b.id, out var d) ? d : GateSide.Top, rng);
                bool ok = false;
                // Khối khóa trục phải thẳng hàng với cổng cùng màu: thử chỗ cũ trước rồi các chỗ trống thẳng hàng.
                foreach (var (x, y) in Spots(level, b, mechanic))
                {
                    b.gx = x; b.gy = y;
                    var built = SolutionBuilder.Build(level, order);
                    if (LevelValidator.Validate(level).Count != 0 || !built.Success || !Replays(level, built.Solution)) continue;
                    solution = built.Solution;
                    ok = true;
                    break;
                }
                if (ok)
                {
                    done++;
                    applied.Add($"{b.color}{b.capacity}{Describe(b, mechanic)}");
                }
                else { Restore(b, backup); b.gx = backup.gx; b.gy = backup.gy; }
            }
            if (solution == null) return $"không gắn được {mechanic}";

            solution.dataVersion = LevelImporter.DataVersion(level);
            so.data = level;
            so.solution = solution;
            so.lastReport = DifficultyAnalyzer.Analyze(level, solution, new DifficultyOptions());
            so.lastReportVersion = solution.dataVersion;
            so.lastReplay = $"Gắn {mechanic}: {string.Join(", ", applied)}. Chơi lại 3 lần đều thắng.";
            EditorUtility.SetDirty(so);
            return so.lastReplay + $" Chọn bừa thắng {100 * so.lastReport.RandomWinRate:0.#}%.";
        }

        struct Candidate { public BlockData block; public int withinWave; }

        /// <summary>Khối ứng viên, ưu tiên khối ra muộn trong đợt (băng/bí ẩn cần vài khối khác rời bàn trước).</summary>
        static IEnumerable<Candidate> Candidates(LevelData level, List<int> order, Mechanic mechanic, System.Random rng)
        {
            var list = new List<Candidate>();
            int wave = 0, within = 0, left = level.waves.Count > 0 ? level.waves[0].blocks.Count : 0;
            foreach (int id in order)
            {
                if (left == 0 && wave + 1 < level.waves.Count) { wave++; within = 0; left = level.waves[wave].blocks.Count; }
                var b = level.waves[wave].blocks.Find(x => x.id == id);
                left--;
                if (b != null) list.Add(new Candidate { block = b, withinWave = within });
                within++;
            }
            switch (mechanic)
            {
                case Mechanic.Ice:
                    return list.Where(c => c.withinWave >= 2 && !c.block.Frozen && !c.block.mystery)
                        .OrderBy(c => Math.Abs(c.withinWave - 3) + rng.NextDouble());
                case Mechanic.Axis:
                    return list.Where(c => c.block.CanLockAxis && c.block.axis == BlockAxis.Free)
                        .OrderBy(c => rng.NextDouble());
                default:
                    return list.Where(c => c.withinWave >= 2 && !c.block.mystery && !c.block.Frozen)
                        .OrderByDescending(c => c.withinWave + rng.NextDouble());
            }
        }

        /// <summary>Vị trí thử cho khối: chỗ cũ; khối khóa trục thêm các chỗ trống mà theo trục của nó đi thẳng ra cổng cùng màu.</summary>
        static IEnumerable<(int x, int y)> Spots(LevelData level, BlockData b, Mechanic mechanic)
        {
            yield return (b.gx, b.gy);
            if (mechanic != Mechanic.Axis) yield break;
            var wave = level.waves.First(w => w.blocks.Contains(b)).blocks;
            int ox = b.gx, oy = b.gy;
            for (int y = 0; y + b.h <= level.boardHeight; y++)
                for (int x = 0; x + b.w <= level.boardWidth; x++)
                {
                    if ((x == ox && y == oy) || !DragSolver.Free(b, x, y, wave, width: level.boardWidth, height: level.boardHeight, blocked: level.blockedCells)) continue;
                    foreach (var g in level.gates)
                    {
                        if (g.color != b.color || !b.CanExitThrough(g.side) || !DragSolver.Fits(b, g)) continue;
                        bool vertical = g.side == GateSide.Top || g.side == GateSide.Bottom;
                        int start = vertical ? x : y, span = vertical ? b.w : b.h;
                        if (start >= g.start && start + span <= g.start + g.len) { yield return (x, y); break; }
                    }
                }
        }

        static void ApplyTo(BlockData b, Mechanic mechanic, int withinWave, GateSide door, System.Random rng)
        {
            switch (mechanic)
            {
                case Mechanic.Ice: b.ice = Math.Max(1, Math.Min(3, withinWave - rng.Next(2))); break;
                case Mechanic.Axis: b.axis = door == GateSide.Left || door == GateSide.Right ? BlockAxis.Horizontal : BlockAxis.Vertical; break;
                default: b.mystery = true; break;
            }
        }

        static void Restore(BlockData b, BlockData backup)
        {
            b.ice = backup.ice;
            b.axis = backup.axis;
            b.mystery = backup.mystery;
        }

        static int Count(LevelData level, Mechanic mechanic) => level.waves.Sum(w => w.blocks.Count(b =>
            mechanic == Mechanic.Ice ? b.Frozen : mechanic == Mechanic.Axis ? b.axis != BlockAxis.Free : b.mystery));

        static string Describe(BlockData b, Mechanic mechanic) =>
            mechanic == Mechanic.Ice ? $" (băng {b.ice})" : mechanic == Mechanic.Axis ? $" ({(b.axis == BlockAxis.Horizontal ? "ngang" : "dọc")})" : " (bí ẩn)";

        static bool Replays(LevelData level, LevelSolution solution)
        {
            foreach (var (seed, dt) in Checks)
                if (!SolutionReplayer.Run(level, solution, dt, seed).Success) return false;
            return true;
        }

        static LevelData Clone(LevelData src) => JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(src));
    }
}
