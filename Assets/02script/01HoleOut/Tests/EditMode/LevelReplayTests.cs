using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.EditorTools;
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
                    .levels.Select(AssetDatabase.GetAssetPath)).Distinct().OrderBy(p => p);

        static LevelSO Load(string path) => AssetDatabase.LoadAssetAtPath<LevelSO>(path);

        static CampaignSO Campaign() => AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");

        static int WaveCells(WaveData wave) =>
            wave.blocks.Sum(b => b.shape == BlockShape.L ? 3 : b.shape == BlockShape.T ? 4 : b.shape == BlockShape.Plus ? 5 : b.w * b.h);

        [Test]
        public void Campaign_ContainsThirtyUniqueCompactLevelsAndKeepsTutorial()
        {
            var levels = Campaign().levels;
            Assert.AreEqual(30, levels.Count);
            Assert.AreEqual(30, levels.Select(l => l.data.levelId).Distinct().Count());
            Assert.IsTrue(levels[0].tutorialFirstDrag);
            Assert.AreEqual(0, levels[0].solution.steps.Count(s => s.kind == SolutionStepKind.Move));
            foreach (var level in levels)
            {
                float aspect = (float)level.data.Columns / level.data.Rows;
                Assert.That(aspect, Is.InRange(0.8f, 1.25f), level.name + " picture aspect");
                Assert.AreEqual(PictureDisplayMode.FullPicture, level.data.displayMode, level.name);
                Assert.IsTrue(level.solution.HasSteps, level.name);
                foreach (var block in level.data.waves.SelectMany(w => w.blocks))
                {
                    Assert.That(block.capacity, Is.InRange(1, 149), $"{level.name}: khối {block.id} cần dưới 150.");
                    if (block.Layered)
                        Assert.That(block.innerCapacity, Is.InRange(1, 149), $"{level.name}: lớp trong khối {block.id} cần dưới 150.");
                }
            }
            Assert.GreaterOrEqual(levels.Select(l => (l.data.boardWidth, l.data.boardHeight)).Distinct().Count(), 3);
            Assert.IsTrue(levels.Skip(1).Any(l => l.solution.steps.Any(s => s.kind == SolutionStepKind.Move)));
        }

        [Test]
        public void Campaign_RequiresSustainedBoardPlanning()
        {
            var minimumMoves = new[]
            {
                0, 4, 10, 14, 24, 12, 24, 24, 28, 34,
                8, 24, 26, 30, 40, 14, 28, 28, 28, 22,
                16, 24, 28, 26, 35, 24, 28, 26, 32, 35
            };
            var levels = Campaign().levels;
            Assert.AreEqual(minimumMoves.Length, levels.Count);
            for (int i = 1; i < levels.Count; i++)
            {
                var level = levels[i];
                var report = level.lastReport;
                Assert.AreEqual(LevelImporter.DataVersion(level.data), level.lastReportVersion, level.name);
                Assert.IsTrue(report.solvable && report.robust && report.boardAnalyzed, level.name);
                Assert.GreaterOrEqual(report.totalUnlockMoves, minimumMoves[i], level.name);
                Assert.GreaterOrEqual(report.steps.Count(s => s.unlockBlockers >= 2), 2,
                    $"{level.name}: cần nhiều lượt mở đường qua các khối chặn khác nhau.");
            }

            var checkpoint = levels[9];
            var blocks = checkpoint.data.waves[0].blocks;
            int occupied = blocks.Sum(b => b.shape == BlockShape.L ? 3 : b.shape == BlockShape.T ? 4
                : b.shape == BlockShape.Plus ? 5 : b.w * b.h);
            int playable = checkpoint.data.boardWidth * checkpoint.data.boardHeight - checkpoint.data.blockedCells.Count;
            Assert.GreaterOrEqual((float)occupied / playable, 0.8f, "Lv10 cần các khối tạo nút thắt trên bàn.");
            Assert.GreaterOrEqual(checkpoint.lastReport.steps[0].unlockBlockers, 3, "Lv10 phải mở lối qua nhiều khối ngay đầu màn.");
            Assert.GreaterOrEqual(checkpoint.lastReport.steps.Count(s => s.unlockBlockers >= 2), 5, "Lv10 cần duy trì yêu cầu mở đường.");
        }

        [Test]
        public void Campaign_HasNoWrongCapacityTrapsOrLopsidedSplits()
        {
            foreach (var level in Campaign().levels)
            {
                var report = DifficultyAnalyzer.Analyze(level.data, level.solution, new DifficultyOptions());
                Assert.IsTrue(report.solvable && report.robust, $"{level.name}: lời giải phải bền.");
                Assert.AreEqual(0, report.wrongCapacityTraps, $"{level.name}: không được tạo bẫy sai sức chứa cùng màu.");
                Assert.AreEqual(0, report.steps.Sum(s => s.wrongCapacityBait), $"{level.name}: không được đặt mồi sai sức chứa.");
                foreach (var wave in level.data.waves)
                    foreach (var group in wave.blocks.GroupBy(b => b.color))
                    {
                        if (group.Count() < 2) continue;
                        int min = group.Min(b => b.capacity);
                        int max = group.Max(b => b.capacity);
                        Assert.LessOrEqual(max, min * 2, $"{level.name}: màu {group.Key} chia quá lệch ({min}..{max}).");
                    }
            }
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
