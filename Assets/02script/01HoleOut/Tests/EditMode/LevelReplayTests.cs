using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;

namespace HoleOut.Tests
{
    /// <summary>Kiểm tra bộ mẫu đã nhập: validation và replay lời giải qua API kéo.</summary>
    public class LevelReplayTests
    {
        const string Folder = "Assets/07data/HoleOutTestLevels";

        static IEnumerable<string> LevelPaths() =>
            AssetDatabase.FindAssets("t:LevelSO", new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Concat(AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset")
                    .levels.Take(10).Select(AssetDatabase.GetAssetPath)).Distinct().OrderBy(p => p);

        static LevelSO Load(string path) => AssetDatabase.LoadAssetAtPath<LevelSO>(path);

        static CampaignSO Campaign() => AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");

        static int WaveCells(WaveData wave) =>
            wave.blocks.Sum(b => b.shape == BlockShape.L ? 3 : b.shape == BlockShape.T ? 4 : b.shape == BlockShape.Plus ? 5 : b.w * b.h);

        [Test]
        public void OpeningLevels_IncreaseBoardWorkAndIntroduceIceAtEight()
        {
            var levels = Campaign().levels;
            var first = levels[0];
            Assert.IsTrue(first.tutorialFirstDrag);
            Assert.AreEqual(SolutionStepKind.Exit, first.solution.steps[0].kind);
            Assert.AreEqual(0, first.solution.steps.Count(s => s.kind == SolutionStepKind.Move));
            Assert.IsTrue(SolutionReplayer.Run(first.data, first.solution).Success);

            int[] progression = { 0, 1, 2, 3, 4, 5, 6, 8 };
            for (int k = 1; k < progression.Length; k++)
            {
                int prevMoves = levels[progression[k - 1]].solution.steps.Count(s => s.kind == SolutionStepKind.Move);
                int curMoves = levels[progression[k]].solution.steps.Count(s => s.kind == SolutionStepKind.Move);
                Assert.Greater(curMoves, prevMoves, $"Level {progression[k] + 1} should require more board moves than Level {progression[k - 1] + 1}");
            }
            for (int i = 1; i < 9; i++)
                Assert.GreaterOrEqual(levels[i].data.waves[0].blocks.Count, 8, "Level " + (i + 1) + " block count");
            foreach (int idx in new[] { 4, 5, 6, 8 })
            {
                Assert.GreaterOrEqual(levels[idx].data.waves[0].blocks.Count, 13, "Level " + (idx + 1) + " normal-tier density");
                Assert.GreaterOrEqual(WaveCells(levels[idx].data.waves[0]), 26, "Level " + (idx + 1) + " board occupancy");
            }
            Assert.IsFalse(levels.Take(7).SelectMany(l => l.data.waves).SelectMany(w => w.blocks).Any(b => b.Frozen));
            Assert.IsTrue(levels[7].data.waves.SelectMany(w => w.blocks).Any(b => b.Frozen));
            Assert.Greater(levels[7].solution.steps.Count(s => s.kind == SolutionStepKind.Move), 0, "Level 8 ice intro moves");
        }

        [Test]
        public void LevelTen_HasVisibleCapacityBaitAndTightDock()
        {
            var level = Campaign().levels[9];
            Assert.AreEqual(2, level.data.waves.Count, "Level 10 should have 2 dense waves");
            for (int w = 0; w < level.data.waves.Count; w++)
            {
                Assert.GreaterOrEqual(level.data.waves[w].blocks.Count, 15, $"Wave {w + 1} block count");
                Assert.LessOrEqual(level.data.waves[w].blocks.Count, 19, $"Wave {w + 1} block count");
                Assert.GreaterOrEqual(WaveCells(level.data.waves[w]), 31, $"Wave {w + 1} cell occupancy (~65%+ of 48)");
            }
            var report = DifficultyAnalyzer.Analyze(level.data, level.solution);
            Assert.IsTrue(report.robust);
            Assert.IsTrue(report.boardAnalyzed, report.boardError);
            Assert.GreaterOrEqual(report.steps.Sum(s => s.wrongCapacityBait), 2);
            Assert.GreaterOrEqual(report.greedyLosses, 3);
            Assert.LessOrEqual(report.RandomWinRate, 0.05f);
            Assert.AreEqual(3, level.data.dockSlots);
            Assert.IsTrue(level.data.waves.SelectMany(w => w.blocks).GroupBy(b => b.color)
                .Any(g => g.Max(b => b.capacity) > 2 * g.Min(b => b.capacity)));
        }

        [Test]
        public void SampleSet_IsImported()
        {
            Assert.GreaterOrEqual(LevelPaths().Count(), 1, "Chạy Tools/HoleOut/Import Test Levels trước.");
        }

        [TestCaseSource(nameof(LevelPaths))]
        public void Level_PassesValidation(string path)
        {
            var errors = LevelValidator.Validate(Load(path).data);
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        [TestCaseSource(nameof(LevelPaths))]
        public void Level_SolutionReplaysToWin(string path)
        {
            var so = Load(path);
            Assert.IsTrue(so.solution.HasSteps, "màn chưa có lời giải");
            Assert.AreEqual(so.data.displayMode, so.solution.verifiedMode, "lời giải kiểm cho chế độ khác");
            var result = SolutionReplayer.Run(so.data, so.solution);
            Assert.IsTrue(result.Success, result.ToString());
        }

        [TestCaseSource(nameof(LevelPaths))]
        public void Level_ReplayStableAcrossSeedsAndTicks(string path)
        {
            var so = Load(path);
            foreach (var (seed, dt) in new[] { (1, 1 / 30.0), (2, 1 / 60.0), (9, 1 / 20.0) })
            {
                var result = SolutionReplayer.Run(so.data, so.solution, dt, seed);
                Assert.IsTrue(result.Success, $"seed {seed}, dt {dt:0.000}: {result}");
            }
        }
    }
}
