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

        [Test]
        public void OpeningLevels_IncreaseBoardWorkAndIntroduceIceAtEight()
        {
            var levels = Campaign().levels;
            for (int i = 0; i < 9; i++)
                Assert.AreEqual(i, levels[i].solution.steps.Count(s => s.kind == SolutionStepKind.Move), "Level " + (i + 1));
            Assert.IsFalse(levels.Take(7).SelectMany(l => l.data.waves).SelectMany(w => w.blocks).Any(b => b.Frozen));
            Assert.IsTrue(levels[7].data.waves.SelectMany(w => w.blocks).Any(b => b.Frozen));
            var first = levels[0];
            Assert.IsTrue(first.tutorialFirstDrag);
            Assert.AreEqual(SolutionStepKind.Exit, first.solution.steps[0].kind);
            Assert.IsTrue(SolutionReplayer.Run(first.data, first.solution).Success);
        }

        [Test]
        public void LevelTen_HasVisibleCapacityBaitAndTightDock()
        {
            var level = Campaign().levels[9];
            var report = DifficultyAnalyzer.Analyze(level.data, level.solution);
            Assert.IsTrue(report.robust);
            Assert.IsTrue(report.boardAnalyzed, report.boardError);
            Assert.Greater(report.steps.Sum(s => s.wrongCapacityBait), 0);
            Assert.GreaterOrEqual(report.greedyLosses, 2);
            Assert.LessOrEqual(report.RandomWinRate, 0.1f);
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
