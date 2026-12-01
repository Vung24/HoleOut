using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HoleOut.Core;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;

namespace HoleOut.EditorTools
{
    /// <summary>Rebuild campaign opening levels (1-10) and repack test levels for the 8x6 board, saving only after all 4 replay checks pass.</summary>
    public static class BoardResizeJob
    {
        const string ReportPath = "Captures/Board8x6/layout-results.json";

        [Serializable]
        public class Entry
        {
            public string path, error;
            public int layoutSeed, checks;
            public int waves, blocks, firstWaveCells, unlockMoves, wrongCapacityBait, greedyLosses;
            public float randomWinRate;
            public bool saved;
        }

        [Serializable]
        public class Report
        {
            public bool running;
            public int total, processed;
            public List<Entry> levels = new List<Entry>();
        }

        public static Report Status = new Report();
        static string[] _paths;
        static int _attempt;

        struct OpeningSpec
        {
            public int Dock, Waves, MinPerWave, MaxPerWave, MaxPieces, MinSplit, MinMoves, MaxMoves;
            public double MinRatio, MaxRatio;
            public BoardPiece[] Shapes;
            public bool AddIce;
        }

        static OpeningSpec SpecFor(int campaignIndex)
        {
            var normalShapes = LevelDesign.Preset("Thường").Shapes;
            var hardShapes = LevelDesign.Preset("Khó").Shapes;
            var easyShapes = LevelDesign.Preset("Dễ").Shapes;
            var medEasyShapes = new[] { BoardPiece.Square, BoardPiece.L, BoardPiece.L, BoardPiece.Long, BoardPiece.Wide, BoardPiece.Tall };
            var lv3Shapes = new[] { BoardPiece.T, BoardPiece.Square, BoardPiece.L, BoardPiece.Long, BoardPiece.Wide, BoardPiece.Tall };
            var lv9Shapes = new[] { BoardPiece.T, BoardPiece.T, BoardPiece.Square, BoardPiece.L, BoardPiece.L, BoardPiece.Long, BoardPiece.Wide, BoardPiece.Tall };

            switch (campaignIndex)
            {
                case 1: return new OpeningSpec { Dock = 5, Waves = 1, MinPerWave = 9, MaxPerWave = 10, MaxPieces = 4, MinSplit = 6, MinRatio = 0.45, MaxRatio = 1.8, MinMoves = 2, MaxMoves = 4, Shapes = easyShapes };
                case 2: return new OpeningSpec { Dock = 5, Waves = 1, MinPerWave = 11, MaxPerWave = 12, MaxPieces = 4, MinSplit = 6, MinRatio = 0.40, MaxRatio = 1.9, MinMoves = 5, MaxMoves = 7, Shapes = lv3Shapes };
                case 3: return new OpeningSpec { Dock = 5, Waves = 1, MinPerWave = 11, MaxPerWave = 13, MaxPieces = 4, MinSplit = 6, MinRatio = 0.40, MaxRatio = 1.9, MinMoves = 8, MaxMoves = 10, Shapes = medEasyShapes };
                case 4: return new OpeningSpec { Dock = 4, Waves = 1, MinPerWave = 13, MaxPerWave = 15, MaxPieces = 5, MinSplit = 6, MinRatio = 0.35, MaxRatio = 2.0, MinMoves = 11, MaxMoves = 14, Shapes = normalShapes };
                case 5: return new OpeningSpec { Dock = 4, Waves = 1, MinPerWave = 14, MaxPerWave = 16, MaxPieces = 5, MinSplit = 6, MinRatio = 0.35, MaxRatio = 2.0, MinMoves = 15, MaxMoves = 18, Shapes = normalShapes };
                case 6: return new OpeningSpec { Dock = 4, Waves = 1, MinPerWave = 15, MaxPerWave = 16, MaxPieces = 5, MinSplit = 6, MinRatio = 0.35, MaxRatio = 2.0, MinMoves = 19, MaxMoves = 23, Shapes = normalShapes };
                case 7: return new OpeningSpec { Dock = 4, Waves = 1, MinPerWave = 10, MaxPerWave = 12, MaxPieces = 4, MinSplit = 6, MinRatio = 0.35, MaxRatio = 2.0, MinMoves = 4, MaxMoves = 18, Shapes = medEasyShapes, AddIce = true };
                case 8: return new OpeningSpec { Dock = 3, Waves = 1, MinPerWave = 15, MaxPerWave = 16, MaxPieces = 5, MinSplit = 5, MinRatio = 0.30, MaxRatio = 2.2, MinMoves = 24, MaxMoves = 42, Shapes = lv9Shapes };
                default: return new OpeningSpec { Dock = 3, Waves = 2, MinPerWave = 15, MaxPerWave = 18, MaxPieces = 7, MinSplit = 4, MinRatio = 0.20, MaxRatio = 2.5, MinMoves = 14, MaxMoves = int.MaxValue, Shapes = hardShapes };
            }
        }

        public static void Begin(int first = 0, int count = -1)
        {
            if (Status.running) throw new InvalidOperationException("Layout job is already running.");
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var all = campaign.levels.Take(10).Select(AssetDatabase.GetAssetPath)
                .Concat(AssetDatabase.FindAssets("t:LevelSO", new[] { "Assets/07data/HoleOutTestLevels" })
                    .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p)).Distinct().ToArray();
            int end = count > 0 ? Math.Min(all.Length, first + count) : all.Length;
            _paths = all.Take(end).ToArray();
            var previous = File.Exists(ReportPath) ? JsonUtility.FromJson<Report>(File.ReadAllText(ReportPath)) : new Report();
            Status = new Report
            {
                running = true,
                total = _paths.Length,
                processed = first,
                levels = previous.levels.Where(e => e.saved).Take(first).ToList()
            };
            _attempt = 0;
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            WriteReport();
            EditorApplication.delayCall += Tick;
        }

        public static string RunSync(int first, int endExclusive)
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var all = campaign.levels.Take(10).Select(AssetDatabase.GetAssetPath)
                .Concat(AssetDatabase.FindAssets("t:LevelSO", new[] { "Assets/07data/HoleOutTestLevels" })
                    .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p)).Distinct().ToArray();
            _paths = all;
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            var previous = File.Exists(ReportPath) ? JsonUtility.FromJson<Report>(File.ReadAllText(ReportPath)) : new Report();
            Status = new Report
            {
                running = true,
                total = _paths.Length,
                processed = first,
                levels = previous.levels.Where(e => e.saved).ToList()
            };
            int limit = Math.Min(_paths.Length, endExclusive);
            while (Status.processed < limit)
            {
                string path = _paths[Status.processed];
                if (Status.levels.Any(e => e.path == path && e.saved)) { Status.processed++; continue; }
                int maxAttempts = path.Contains("p10-sunflower") ? 8 : 6;
                for (int att = 0; att <= maxAttempts; att++)
                {
                    _attempt = att;
                    int seed = att == 0 ? 1 : att * 7 + 3;
                    var entry = new Entry { path = path, layoutSeed = seed };
                    try
                    {
                        var so = AssetDatabase.LoadAssetAtPath<LevelSO>(path);
                        int campaignIndex = campaign.levels.IndexOf(so);
                        if (campaignIndex >= 1 && campaignIndex <= 9)
                            BuildCampaignLevel(so, campaignIndex, seed, entry);
                        else
                            RepackExistingLevel(so, campaignIndex, seed, entry);
                    }
                    catch (Exception e) { entry.error = e.Message; }
                    Status.levels.Add(entry);
                    if (entry.saved) break;
                }
                Status.processed++;
                WriteReport();
            }
            Status.running = Status.processed < Status.total;
            WriteReport();
            int savedCount = Status.levels.Count(e => e.saved);
            return $"Processed up to {Status.processed}/{Status.total}, saved={savedCount}";
        }

        static void Tick()
        {
            string path = _paths[Status.processed];
            int seed = _attempt == 0 ? 1 : _attempt * 7 + 3;
            var entry = new Entry { path = path, layoutSeed = seed };
            try
            {
                var so = AssetDatabase.LoadAssetAtPath<LevelSO>(path);
                var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
                int campaignIndex = campaign.levels.IndexOf(so);
                if (campaignIndex >= 1 && campaignIndex <= 9)
                    BuildCampaignLevel(so, campaignIndex, seed, entry);
                else
                    RepackExistingLevel(so, campaignIndex, seed, entry);
            }
            catch (Exception e) { entry.error = e.Message; }

            Status.levels.Add(entry);
            int maxAttempts = entry.path.Contains("p10-sunflower") ? 8 : 6;
            if (entry.saved || _attempt >= maxAttempts) { Status.processed++; _attempt = 0; }
            else _attempt++;
            Status.running = Status.processed < Status.total;
            WriteReport();
            if (Status.running) EditorApplication.delayCall += Tick;
        }

        static void BuildCampaignLevel(LevelSO so, int campaignIndex, int seed, Entry entry)
        {
            var spec = SpecFor(campaignIndex);
            var baseLevel = JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(so.data));
            var picture = new LevelData
            {
                levelId = baseLevel.levelId,
                grid = baseLevel.grid,
                displayMode = baseLevel.displayMode,
                visibleRows = baseLevel.visibleRows,
                pictureScale = baseLevel.pictureScale,
                dockSlots = spec.Dock
            };

            CapsDesignResult caps = null;
            int capsSeeds = campaignIndex == 9 ? 4 : 2;
            double capsSeconds = campaignIndex == 9 ? 10.0 : 4.0;
            for (int cs = 0; cs < capsSeeds; cs++)
            {
                var cand = CapsDesigner.Run(picture, null, new CapsDesignOptions
                {
                    Seconds = capsSeconds,
                    Seed = seed + cs * 31,
                    Waves = spec.Waves,
                    MinPerWave = spec.MinPerWave,
                    MaxPerWave = spec.MaxPerWave,
                    MaxPiecesPerColor = spec.MaxPieces,
                    MinSplitPiece = spec.MinSplit,
                    MinPieceRatio = spec.MinRatio,
                    MaxPieceRatio = spec.MaxRatio
                });
                if (cand == null) continue;
                if (campaignIndex == 9)
                {
                    bool hasWideRatio = cand.Blocks.GroupBy(b => b.color)
                        .Any(g => g.Max(x => x.capacity) > 2 * g.Min(x => x.capacity));
                    if (!hasWideRatio || cand.Report.wrongCapacityTraps < 2 || cand.Report.greedyLosses < 3 || cand.Report.RandomWinRate > 0.05f)
                        continue;
                }
                if (caps == null || cand.Score < caps.Score) caps = cand;
                if (campaignIndex < 9 || (caps.Report.wrongCapacityTraps >= 3 && caps.Report.greedyLosses >= 3)) break;
            }
            if (caps == null) throw new InvalidOperationException("CapsDesigner found no valid split.");

            var level = CapsDesigner.NumbersLevel(picture, caps.Blocks, spec.Waves);
            var order = caps.Order.ToList();

            var board = BoardDesigner.Run(level, order, new BoardDesignOptions
            {
                Seed = seed,
                Seconds = campaignIndex == 9 ? (_attempt == 0 ? 12 : 25) : (_attempt == 0 ? 5 : 15),
                Shapes = spec.Shapes,
                KeepBlockShapes = false,
                UnlockStateLimit = 5000,
                MinUnlockMoves = spec.MinMoves,
                MaxUnlockMoves = spec.MaxMoves,
                MinWrongCapacityBait = campaignIndex == 9 ? 2 : 0
            });
            if (board == null) throw new InvalidOperationException("BoardDesigner found no valid 8x6 layout.");

            level.waves = board.Waves;
            level.gates = board.Gates;

            if (spec.AddIce && !TryAttachIntroIce(level, order, seed))
                throw new InvalidOperationException("Could not attach intro ice block on Level 8.");

            SaveIfValid(so, level, order, campaignIndex, entry);
        }

        static bool TryAttachIntroIce(LevelData level, List<int> order, int seed)
        {
            var rng = new System.Random(seed);
            var wave = level.waves[0].blocks;
            var candidates = new List<(BlockData block, int stepIndex)>();
            for (int i = 0; i < order.Count; i++)
            {
                if (i < 2) continue;
                var b = wave.Find(x => x.id == order[i]);
                if (b != null && !b.Frozen && !b.mystery) candidates.Add((b, i));
            }
            foreach (var (b, stepIdx) in candidates.OrderBy(c => Math.Abs(c.stepIndex - 4) + rng.NextDouble()))
            {
                for (int ice = Math.Min(3, stepIdx); ice >= 1; ice--)
                {
                    b.ice = ice;
                    var built = SolutionBuilder.Build(level, order);
                    if (LevelValidator.Validate(level).Count == 0 && built.Success
                        && built.Solution.steps.Count(s => s.kind == SolutionStepKind.Move) > 0
                        && ReplaysAllFour(level, built.Solution))
                        return true;
                    b.ice = 0;
                }
            }
            return false;
        }

        static void RepackExistingLevel(LevelSO so, int campaignIndex, int seed, Entry entry)
        {
            if (so.solution == null || !so.solution.HasSteps)
                throw new InvalidOperationException("Level has no saved solution.");
            var order = so.solution.steps.Where(s => s.kind == SolutionStepKind.Exit).Select(s => s.block).ToList();
            var level = JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(so.data));
            bool isTutorial = campaignIndex == 0;
            if (isTutorial) level.dockSlots = 5;

            var result = BoardDesigner.Run(level, order, new BoardDesignOptions
            {
                Seed = seed,
                Seconds = _attempt == 0 ? 4 : 25,
                Shapes = isTutorial
                    ? new[] { BoardPiece.Square, BoardPiece.L, BoardPiece.Tall, BoardPiece.Wide }
                    : LevelDesign.Preset(so.targetTier).Shapes,
                KeepBlockShapes = !isTutorial,
                UnlockStateLimit = 6000,
                MinUnlockMoves = 0,
                MaxUnlockMoves = isTutorial ? 0 : int.MaxValue
            });
            if (result == null) throw new InvalidOperationException("No 8x6 layout found.");
            level.waves = result.Waves;
            level.gates = result.Gates;
            SaveIfValid(so, level, order, campaignIndex, entry);
        }

        static void SaveIfValid(LevelSO so, LevelData level, List<int> order, int campaignIndex, Entry entry)
        {
            var old = so.solution;
            var built = SolutionBuilder.Build(level, order);
            if (!built.Success) throw new InvalidOperationException(built.Error);
            var solution = built.Solution;
            solution.levelId = level.levelId;
            solution.verifiedMode = level.displayMode;
            solution.seed = old != null && old.seed != 0 ? old.seed : 1;
            solution.dataVersion = LevelImporter.DataVersion(level);

            if (campaignIndex == 0 && solution.steps[0].kind != SolutionStepKind.Exit)
                throw new InvalidOperationException("Level 1 first step must be a direct Exit for tutorial.");

            int solutionMoves = solution.steps.Count(s => s.kind == SolutionStepKind.Move);
            if (campaignIndex >= 1 && campaignIndex <= 8 && campaignIndex != 7)
            {
                var spec = SpecFor(campaignIndex);
                if (solutionMoves < spec.MinMoves || solutionMoves > spec.MaxMoves)
                    throw new InvalidOperationException($"Solution moves {solutionMoves} outside [{spec.MinMoves}..{spec.MaxMoves}].");
            }

            var errors = LevelValidator.Validate(level);
            if (errors.Count > 0) throw new InvalidOperationException(string.Join("; ", errors));

            Check(level, solution, 1 / 30.0, null, entry);
            Check(level, solution, 1 / 30.0, 1, entry);
            Check(level, solution, 1 / 60.0, 2, entry);
            Check(level, solution, 1 / 20.0, 9, entry);

            var report = DifficultyAnalyzer.Analyze(level, solution, new DifficultyOptions
            {
                SearchNodeLimit = 15000,
                OracleBudget = 60000
            });

            entry.waves = level.waves.Count;
            entry.blocks = level.waves.Sum(w => w.blocks.Count);
            entry.firstWaveCells = WaveCells(level.waves[0]);
            entry.unlockMoves = solutionMoves;
            entry.wrongCapacityBait = report.steps.Sum(s => s.wrongCapacityBait);
            entry.greedyLosses = report.greedyLosses;
            entry.randomWinRate = report.RandomWinRate;

            if (campaignIndex == 9)
            {
                bool hasWideRatio = level.waves.SelectMany(w => w.blocks).GroupBy(b => b.color)
                    .Any(g => g.Max(b => b.capacity) > 2 * g.Min(b => b.capacity));
                if (!report.robust || !report.boardAnalyzed || !hasWideRatio
                    || entry.wrongCapacityBait < 2 || entry.greedyLosses < 3 || entry.randomWinRate > 0.05f)
                    throw new InvalidOperationException($"Level 10 insufficient difficulty: bait={entry.wrongCapacityBait}, greedyLoss={entry.greedyLosses}, winRate={entry.randomWinRate:F3}.");
            }

            so.data = level;
            so.solution = solution;
            so.lastReport = report;
            so.lastReportVersion = solution.dataVersion;
            so.lastReplay = "4/4 replay checks passed (8x6)";
            EditorUtility.SetDirty(so);
            AssetDatabase.SaveAssetIfDirty(so);
            entry.saved = true;
        }

        static int WaveCells(WaveData wave) =>
            wave.blocks.Sum(b => b.shape == BlockShape.L ? 3 : b.shape == BlockShape.T ? 4 : b.shape == BlockShape.Plus ? 5 : b.w * b.h);

        static bool ReplaysAllFour(LevelData level, LevelSolution solution) =>
            SolutionReplayer.Run(level, solution, 1 / 30.0, null).Success &&
            SolutionReplayer.Run(level, solution, 1 / 30.0, 1).Success &&
            SolutionReplayer.Run(level, solution, 1 / 60.0, 2).Success &&
            SolutionReplayer.Run(level, solution, 1 / 20.0, 9).Success;

        static void Check(LevelData level, LevelSolution solution, double dt, int? seed, Entry entry)
        {
            var replay = SolutionReplayer.Run(level, solution, dt, seed);
            if (!replay.Success) throw new InvalidOperationException($"seed={seed}, dt={dt}: {replay}");
            entry.checks++;
        }

        static void WriteReport() => File.WriteAllText(ReportPath, JsonUtility.ToJson(Status, true));
    }
}
