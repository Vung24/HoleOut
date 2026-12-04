using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HoleOut.Core;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Xếp lại bàn cho các màn mở đầu (Lv1-4) chỉ với khối cơ bản 1×1, 1×2, 1×3, 1×4 (xoay ngang/dọc tùy ý).
    /// Khối L, T, dấu + và 2×2 để dành cho màn nâng cao. Giữ nguyên số, màu và thứ tự lời giải; chỉ lưu khi
    /// lời giải mới qua kiểm tra hợp lệ và 4 lần phát lại.
    /// </summary>
    public static class BasicBlockLayoutJob
    {
        public const int BasicLevelCount = 4;
        const string CampaignPath = "Assets/07data/HoleOutCampaign.asset";
        const int SeedAttempts = 8;

        /// <summary>Hình khối cơ bản theo chỉ số màn trong campaign (0 = Lv1); gán cho các khối số lớn nhất, còn lại là 1×1.</summary>
        public static BoardPiece[] ShapesFor(int campaignIndex) => LevelDesign.BasicShapesFor(campaignIndex);

        public static bool IsBasic(BlockData b) => b.shape == BlockShape.Rectangle && Math.Min(b.w, b.h) == 1 && Math.Max(b.w, b.h) <= 4;

        [MenuItem("Tools/HoleOut/Dùng khối cơ bản cho Lv1-4")]
        public static void RunMenu()
        {
            string log = Run();
            Debug.Log(log);
            EditorUtility.DisplayDialog("Khối cơ bản Lv1-4", log, "OK");
        }

        public static string Run()
        {
            // Thanh 1×4 cần prefab riêng để hiển thị.
            BoardBlockPrefabBuilder.BuildShapes();

            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>(CampaignPath);
            if (!campaign) return "[BasicBlocks] Thiếu HoleOutCampaign.";
            var log = new StringBuilder("[BasicBlocks]\n");
            try
            {
                int count = Math.Min(BasicLevelCount, campaign.levels.Count);
                for (int i = 0; i < count; i++)
                {
                    var so = campaign.levels[i];
                    EditorUtility.DisplayProgressBar("Khối cơ bản Lv1-4", so.name, (float)i / count);
                    log.AppendLine($"Lv{i + 1} {so.name}: {Relayout(so, i)}");
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static string Relayout(LevelSO so, int campaignIndex)
        {
            if (so.solution == null || !so.solution.HasSteps) return "bỏ qua (chưa có lời giải)";
            var order = so.solution.steps.Where(s => s.kind == SolutionStepKind.Exit).Select(s => s.block).ToList();
            int oldMoves = so.solution.steps.Count(s => s.kind == SolutionStepKind.Move);
            var src = JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(so.data));
            if (src.waves.Any(w => w.blocks.Any(b => b.mystery || b.axis != BlockAxis.Free)))
                return "bỏ qua (có khối bí ẩn/khóa trục, cần xếp tay)";
            bool tutorial = campaignIndex == 0;

            string lastError = null;
            for (int att = 0; att < SeedAttempts; att++)
            {
                int seed = 1 + att * 7;
                var level = JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(src));
                var board = BoardDesigner.Run(level, order, new BoardDesignOptions
                {
                    Seed = seed,
                    Seconds = att == 0 ? 6 : 12,
                    Shapes = ShapesFor(campaignIndex),
                    KeepBlockShapes = false,
                    RandomizeRotations = true,
                    UnlockStateLimit = 6000,
                    MinUnlockMoves = tutorial ? 0 : oldMoves,
                    MaxUnlockMoves = tutorial ? 0 : int.MaxValue,
                    AllowBestEffort = !tutorial
                });
                if (board == null) { lastError = $"seed {seed}: không tìm được cách xếp"; continue; }
                level.waves = board.Waves;
                level.gates = board.Gates;
                lastError = TrySave(so, level, order, tutorial, oldMoves);
                if (lastError == null) return "OK";
                lastError = $"seed {seed}: {lastError}";
            }
            return "THẤT BẠI, giữ nguyên màn cũ (" + lastError + ")";
        }

        /// <summary>Trả null khi đã lưu; ngược lại là lý do không lưu.</summary>
        static string TrySave(LevelSO so, LevelData level, List<int> order, bool tutorial, int oldMoves)
        {
            if (level.waves.Any(w => w.blocks.Any(b => !IsBasic(b)))) return "còn khối không cơ bản";
            var built = SolutionBuilder.Build(level, order);
            if (!built.Success) return built.Error;
            var solution = built.Solution;
            if (tutorial && solution.steps[0].kind != SolutionStepKind.Exit) return "bước đầu Lv1 phải ra cổng ngay";

            var errors = LevelValidator.Validate(level);
            if (errors.Count > 0) return string.Join("; ", errors);

            var old = so.solution;
            solution.levelId = level.levelId;
            solution.verifiedMode = level.displayMode;
            solution.seed = old != null && old.seed != 0 ? old.seed : 1;
            solution.dataVersion = LevelImporter.DataVersion(level);

            var checks = new (double dt, int? seed)[] { (1 / 30.0, null), (1 / 30.0, 1), (1 / 60.0, 2), (1 / 20.0, 9) };
            foreach (var (dt, seed) in checks)
            {
                var replay = SolutionReplayer.Run(level, solution, dt, seed);
                if (!replay.Success) return $"phát lại seed={seed}, dt={dt:F3}: {replay}";
            }

            var report = DifficultyAnalyzer.Analyze(level, solution, new DifficultyOptions { SearchNodeLimit = 15000, OracleBudget = 60000 });
            Undo.RecordObject(so, "Dùng khối cơ bản");
            so.data = level;
            so.solution = solution;
            so.lastReport = report;
            so.lastReportVersion = solution.dataVersion;
            int moves = solution.steps.Count(s => s.kind == SolutionStepKind.Move);
            so.lastReplay = $"4/4 replay checks passed (khối cơ bản, dời {moves}, trước {oldMoves})";
            EditorUtility.SetDirty(so);
            AssetDatabase.SaveAssetIfDirty(so);
            return null;
        }
    }
}
