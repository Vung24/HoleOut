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
    /// <summary>Repack existing levels and save only after all replay checks succeed.</summary>
    public static class BoardResizeJob
    {
        const string ReportPath = "Captures/Board6x6/layout-results.json";
        [Serializable] public class Entry
        {
            public string path, error;
            public int layoutSeed, checks;
            public int blocks, unlockMoves, wrongCapacityBait, greedyLosses;
            public float randomWinRate;
            public bool saved;
        }
        [Serializable] public class Report
        {
            public bool running;
            public int total, processed;
            public List<Entry> levels = new List<Entry>();
        }
        public static Report Status = new Report();
        static string[] _paths;
        static int _attempt;

        public static void Begin(int first = 0)
        {
            if (Status.running) throw new InvalidOperationException("Layout job is already running.");
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            _paths = campaign.levels.Take(10).Select(AssetDatabase.GetAssetPath)
                .Concat(AssetDatabase.FindAssets("t:LevelSO", new[] { "Assets/07data/HoleOutTestLevels" })
                    .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p)).Distinct().ToArray();
            var previous = File.Exists(ReportPath) ? JsonUtility.FromJson<Report>(File.ReadAllText(ReportPath)) : new Report();
            Status = new Report { running = true, total = _paths.Length, processed = first,
                levels = previous.levels.Where(e => e.saved).Take(first).ToList() };
            _attempt = 0;
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            WriteReport();
            EditorApplication.delayCall += Tick;
        }

        static void Tick()
        {
            string path = _paths[Status.processed];
            var entry = new Entry { path = path, layoutSeed = _attempt == 0 ? 1 : _attempt + 3 };
            try
            {
                var so = AssetDatabase.LoadAssetAtPath<LevelSO>(path);
                if (so.solution == null || !so.solution.HasSteps)
                    throw new InvalidOperationException("Level has no saved solution.");
                var old = so.solution;
                var order = old.steps.Where(s => s.kind == SolutionStepKind.Exit).Select(s => s.block).ToList();
                var level = JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(so.data));
                var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
                int campaignIndex = campaign.levels.IndexOf(so);
                if (campaignIndex >= 0 && campaignIndex < 10)
                    level.dockSlots = campaignIndex < 4 ? 5 : campaignIndex < 7 ? 4 : 3;
                var result = BoardDesigner.Run(level, order, new BoardDesignOptions {
                    Seed = entry.layoutSeed, Seconds = _attempt == 0 ? 3 : 40,
                    Shapes = LevelDesign.Preset(so.targetTier).Shapes, KeepBlockShapes = true,
                    MinUnlockMoves = campaignIndex >= 0 && campaignIndex < 9 ? campaignIndex : 0,
                    MaxUnlockMoves = campaignIndex >= 0 && campaignIndex < 9 ? campaignIndex : int.MaxValue,
                    MinWrongCapacityBait = campaignIndex == 9 ? 1 : 0
                });
                if (result == null) throw new InvalidOperationException("No layout found.");
                level.waves = result.Waves;
                level.gates = result.Gates;
                var built = SolutionBuilder.Build(level, order);
                if (!built.Success) throw new InvalidOperationException(built.Error);
                var solution = built.Solution;
                solution.levelId = old.levelId;
                solution.verifiedMode = old.verifiedMode;
                solution.seed = old.seed;
                solution.dataVersion = LevelImporter.DataVersion(level);
                var errors = LevelValidator.Validate(level);
                if (errors.Count > 0) throw new InvalidOperationException(string.Join("; ", errors));
                Check(level, solution, 1 / 30.0, null, entry);
                Check(level, solution, 1 / 30.0, 1, entry);
                Check(level, solution, 1 / 60.0, 2, entry);
                Check(level, solution, 1 / 20.0, 9, entry);
                var report = DifficultyAnalyzer.Analyze(level, solution, new DifficultyOptions {
                    SearchNodeLimit = 10000, OracleBudget = 60000
                });
                entry.blocks = level.waves.Sum(w => w.blocks.Count);
                entry.unlockMoves = report.totalUnlockMoves;
                entry.wrongCapacityBait = report.steps.Sum(s => s.wrongCapacityBait);
                entry.greedyLosses = report.greedyLosses;
                entry.randomWinRate = report.RandomWinRate;
                if (campaignIndex == 9 && (entry.wrongCapacityBait < 1 || entry.greedyLosses < 2 || entry.randomWinRate > 0.1f))
                    throw new InvalidOperationException("Level 10 needs a visible wrong-capacity bait and stronger dock pressure.");
                so.data = level;
                so.solution = solution;
                so.lastReport = report;
                so.lastReportVersion = solution.dataVersion;
                so.lastReplay = "4/4 replay checks passed (6x6)";
                EditorUtility.SetDirty(so);
                AssetDatabase.SaveAssetIfDirty(so);
                entry.saved = true;
            }
            catch (Exception e) { entry.error = e.Message; }
            Status.levels.Add(entry);
            if (entry.saved || _attempt >= 6) { Status.processed++; _attempt = 0; }
            else _attempt++;
            Status.running = Status.processed < Status.total;
            WriteReport();
            if (Status.running) EditorApplication.delayCall += Tick;
        }

        static void Check(LevelData level, LevelSolution solution, double dt, int? seed, Entry entry)
        {
            var replay = SolutionReplayer.Run(level, solution, dt, seed);
            if (!replay.Success) throw new InvalidOperationException($"seed={seed}, dt={dt}: {replay}");
            entry.checks++;
        }

        static void WriteReport() => File.WriteAllText(ReportPath, JsonUtility.ToJson(Status, true));
    }
}
