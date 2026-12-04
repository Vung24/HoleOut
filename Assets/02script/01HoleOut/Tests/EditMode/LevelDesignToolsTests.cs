using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.EditorTools;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    /// <summary>Dựng lời giải, tự chia số, tự xếp bàn và cấp độ khó.</summary>
    public class LevelDesignToolsTests
    {
        const string Folder = "Assets/07data/HoleOutTestLevels/";

        static LevelData Load(string name) => AssetDatabase.LoadAssetAtPath<LevelSO>(Folder + name + ".asset").data;

        static List<int> OrderIds(LevelData data, DifficultyReport report)
        {
            var flat = data.waves.SelectMany(w => w.blocks).ToList();
            return report.referenceOrder.Select(i => flat[i].id).ToList();
        }

        [TestCase("holeout-c01-small-static")]
        [TestCase("holeout-l18-full-25x25")]
        public void SolutionBuilder_FromSearchedOrder_ReplaysToWin(string name)
        {
            var data = Load(name);
            var report = DifficultyAnalyzer.Analyze(data, null);
            Assert.IsTrue(report.solvable, report.Summary());
            var built = SolutionBuilder.Build(data, OrderIds(data, report));
            Assert.IsTrue(built.Success, built.Error);
            var replay = SolutionReplayer.Run(data, built.Solution);
            Assert.IsTrue(replay.Success, replay.ToString());
        }

        [Test]
        public void CapsThenBoardDesigner_ProduceValidReplayableLevel()
        {
            var picture = Load("holeout-c01-small-static");
            var caps = CapsDesigner.Run(picture, null, new CapsDesignOptions { Seconds = 10, Waves = 2, MinPerWave = 4, MaxPerWave = 9, MaxPiecesPerColor = 5 });
            Assert.IsNotNull(caps, "không tìm được cách chia số");
            Assert.IsTrue(caps.Report.robust);

            var level = CapsDesigner.NumbersLevel(picture, caps.Blocks, 2);
            var board = BoardDesigner.Run(level, caps.Order, new BoardDesignOptions { Seconds = 3 });
            Assert.IsNotNull(board, "không xếp được bàn");
            level.waves = board.Waves;
            level.gates = board.Gates;
            var errors = LevelValidator.Validate(level);
            Assert.IsEmpty(errors, string.Join("\n", errors));

            var built = SolutionBuilder.Build(level, caps.Order);
            Assert.IsTrue(built.Success, built.Error);
            var replay = SolutionReplayer.Run(level, built.Solution);
            Assert.IsTrue(replay.Success, replay.ToString());
            Debug.Log($"[Thiết kế tự động] tutorial: {DifficultyAnalyzer.Analyze(level, built.Solution).Summary()}");
        }

        [Test]
        public void Presets_AreScaledFor8x6Board()
        {
            Assert.IsTrue(LevelDesign.Presets.All(p => p.Waves == 1));
            Assert.IsTrue(DifficultyTier.Defaults().All(t => t.suggestedWaves == 1));
            Assert.AreEqual(1, new CapsDesignOptions().Waves);
            Assert.GreaterOrEqual(LevelDesign.Preset("Dễ").MinPerWave, 9);
            Assert.GreaterOrEqual(LevelDesign.Preset("Thường").MinPerWave, 13);
            Assert.GreaterOrEqual(LevelDesign.Preset("Khó").MinPerWave, 15);
            Assert.GreaterOrEqual(LevelDesign.Preset("Khó").Shapes.Length, 7);
            Assert.GreaterOrEqual(LevelDesign.Preset("Rất khó").MinPerWave, 16);
        }

        [Test]
        public void HardTier_RejectsBaitOnlyLevel_RequiresBoardAndDockDecisions()
        {
            var tier = DifficultyTier.Defaults().Single(t => t.name == "Khó");
            var report = new DifficultyReport
            {
                solvable = true, robust = true, boardAnalyzed = true,
                randomSamples = 1500, greedyLosses = 4, wrongCapacityTraps = 20,
                wrongCapacityTrapsWave1 = 10, baitSteps = 10
            };
            for (int i = 0; i < 10; i++) report.steps.Add(new StepReport());
            Assert.IsFalse(tier.IsMet(report), "Nhiều mồi nhưng không phải mở đường và tính khay thì chưa đủ khó.");
            report.totalUnlockMoves = 6;
            report.unlockSteps = 2;
            report.multiMoveUnlockSteps = 2;
            report.tightDockSteps = 2;
            report.delayedTrapSteps = 2;
            report.pictureColors = 6;
            report.colorOrderSteps = 3;
            report.colorUnlockSteps = 2;
            report.initialUnlockMoves = 1;
            report.steps[0].unlockMoves = 2;
            report.steps[0].unlockBlockers = 1;
            report.openingUnlockMoves = 4;
            report.openingBaitSteps = 1;
            Assert.IsTrue(tier.IsMet(report));
            report.initialUnlockMoves = 0;
            Assert.IsFalse(tier.IsMet(report), "Khối tham chiếu bị chặn nhưng còn khối khác ra dễ thì chưa đạt.");
            report.initialUnlockMoves = 1;
            report.colorOrderSteps = 0;
            Assert.IsFalse(tier.IsMet(report), "Nhiều màu nhưng lấy màu nào trước cũng được thì chưa đủ khó.");
            report.colorOrderSteps = 3;
            report.boardAnalyzed = false;
            Assert.IsFalse(tier.IsMet(report), "Không dùng báo cáo chưa đo bàn để xác nhận cấp khó.");
        }

        [Test]
        public void DesignScore_PrefersPlanning_WhenRandomWinsAreEqual()
        {
            var plain = new DifficultyReport { randomSamples = 300, boardAnalyzed = true };
            var planning = new DifficultyReport
            {
                randomSamples = 300, boardAnalyzed = true, totalUnlockMoves = 6,
                unlockSteps = 2, multiMoveUnlockSteps = 2, tightDockSteps = 2, delayedTrapSteps = 2
            };
            plain.steps.Add(new StepReport());
            planning.steps.Add(new StepReport());
            Assert.Greater(planning.DesignScore, plain.DesignScore);
        }

        [Test]
        public void ExtremeTier_HasItsOwnRequirements()
        {
            var tiers = DifficultyTier.Defaults();
            var hard = tiers.Single(t => t.name == "Khó");
            var extreme = tiers.Single(t => t.name == "Cực khó");
            Assert.AreEqual(3, extreme.suggestedDockSlots);
            Assert.AreEqual(1, extreme.suggestedWaves);
            Assert.Greater(extreme.minTotalUnlockMoves, hard.minTotalUnlockMoves);
            Assert.Greater(extreme.minDelayedTrapSteps, hard.minDelayedTrapSteps);
            Assert.Greater(extreme.minPictureColors, hard.minPictureColors);
            Assert.Greater(extreme.minColorOrderSteps, hard.minColorOrderSteps);
        }

        [Test]
        public void HardGeneration_RejectsPictureWithTooFewColorsBeforeSearching()
        {
            var result = LevelDesign.Run("test", new[] { "AB", "BA" }, "Khó", null, 1, default);
            Assert.IsFalse(result.Ok);
            StringAssert.Contains("6 màu", result.Message);
        }

        [Test]
        public void Tiers_EasyAlwaysMet_HarderNeedsMore()
        {
            var tiers = DifficultyTier.Defaults();
            var report = DifficultyAnalyzer.Analyze(Load("holeout-c01-small-static"), null);
            Assert.IsTrue(report.solvable);
            int measured = DifficultyTier.Measure(tiers, report);
            Assert.GreaterOrEqual(measured, 0);
            Assert.IsFalse(tiers[tiers.Count - 1].IsMet(report), "màn tutorial không thể đạt cấp khó nhất");
            var unsolvable = new DifficultyReport();
            Assert.AreEqual(-1, DifficultyTier.Measure(tiers, unsolvable));
        }
    }
}
