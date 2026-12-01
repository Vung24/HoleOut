using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using static HoleOut.Tests.TestLevels;

namespace HoleOut.Tests
{
    public class DifficultyAnalyzerTests
    {
        const string Folder = "Assets/07data/HoleOutTestLevels";

        static IEnumerable<string> LevelPaths() =>
            AssetDatabase.FindAssets("t:LevelSO", new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p);

        [Test]
        public void BoardReach_DirectExit_AndOneMoveUnlock()
        {
            var gates = new List<GateData> { Gate("A", GateSide.Top, 0) };
            var a = Block(0, 0, 1, "A", 1);
            var blocker = Block(1, 0, 0, "B", 1, w: 2);
            var board = new List<BlockData> { a, blocker };
            Assert.IsFalse(BoardReach.CanExit(a, board, gates));
            var moves = BoardReach.Unlock(a, board, gates, 1000);
            Assert.IsNotNull(moves);
            Assert.AreEqual(1, moves.Count);
            Assert.AreEqual(1, moves[0].Block);
            Assert.IsTrue(BoardReach.CanExit(a, board, gates));
        }

        [Test]
        public void OpeningMinimum_FindsAnEasyAlternative_AndKeepsPositions()
        {
            var gates = new List<GateData> { Gate("A", GateSide.Top, 0), Gate("B", GateSide.Top, 2, 2) };
            var a = Block(0, 0, 1, "A", 1);
            var blocker = Block(1, 0, 0, "B", 1, w: 2);
            var easy = Block(2, 2, 0, "B", 1);
            var board = new List<BlockData> { a, blocker, easy };
            Assert.IsNull(BoardReach.Unlock(a, board, gates, 1000, 0));
            Assert.AreEqual(0, BoardReach.MinimumUnlockMoves(board, gates, 1, 1000));
            Assert.AreEqual(0, blocker.gx);
            Assert.AreEqual(0, blocker.gy);
            Assert.AreEqual(0, a.gx);
            Assert.AreEqual(1, a.gy);
        }

        [Test]
        public void TightDock_HasLosingChoices()
        {
            // Hàng gần: A B. Hàng xa: B A. Khay 1 chỗ: chỉ màu đang lộ mới lấy được.
            var level = Level(new[] { "BA", "AB" }, 2, PictureDisplayMode.FullPicture, 1,
                new List<GateData> { Gate("A", GateSide.Top, 0), Gate("B", GateSide.Top, 3) },
                new List<BlockData> { Block(0, 0, 0, "A", 1), Block(1, 3, 0, "B", 2), Block(2, 1, 2, "A", 1) });
            var report = DifficultyAnalyzer.Analyze(level);
            Assert.IsTrue(report.solvable, report.Summary());
            Assert.IsTrue(report.boardAnalyzed, report.Summary());
            Assert.Greater(report.steps.Sum(s => s.losingChoices), 0, report.Summary());
            Assert.Greater(report.tightDockSteps, 0, report.Summary());
            Assert.AreEqual(0, report.delayedTrapSteps, "Khay một chỗ: nước sai kẹt ngay không được tính là bẫy chậm.");
            Assert.AreEqual(2, report.pictureColors);
            Assert.Greater(report.steps[0].wrongColorChoices, 0, "A và B cùng lộ, phải lấy A trước dù B cũng có người chờ.");
        }

        [Test]
        public void PictureColorUnlock_RequiresClearingTheFrontColor()
        {
            var level = Level(new[] { "A", "B" }, 2, PictureDisplayMode.FullPicture, 1,
                new List<GateData>(),
                new List<BlockData> { Block(0, 0, 0, "A", 1), Block(1, 2, 0, "B", 1) });
            var report = DifficultyAnalyzer.Analyze(level, null, new DifficultyOptions { Validate = false, AnalyzeBoard = false });
            Assert.IsTrue(report.robust);
            Assert.AreEqual(2, report.pictureColors);
            Assert.AreEqual(1, report.colorUnlockSteps);
            Assert.AreEqual(1, report.steps[0].newExposedColors);
            Assert.AreEqual(0, report.colorOrderSteps, "Chỉ B đang lộ: không tính A chưa lộ là lựa chọn màu cạnh tranh.");
        }

        [TestCaseSource(nameof(LevelPaths))]
        public void TestLevel_IsSolvableAndReported(string path)
        {
            var so = AssetDatabase.LoadAssetAtPath<LevelSO>(path);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var report = DifficultyAnalyzer.Analyze(so.data, so.solution);
            Debug.Log($"[Độ khó] {so.name} ({watch.ElapsedMilliseconds} ms)\n{report.Summary()}");
            Assert.IsTrue(report.solvable, report.Summary());
            Assert.AreEqual(so.data.waves.Sum(w => w.blocks.Count), report.steps.Count);
            Assert.AreEqual(4, report.greedy.Count);
            Assert.AreEqual(report.steps.Count(s => s.tightDockDecision), report.tightDockSteps);
            Assert.AreEqual(report.steps.Count(s => s.delayedTraps > 0), report.delayedTrapSteps);
            Assert.AreEqual(report.steps.Count(s => s.wrongColorChoices > 0), report.colorOrderSteps);
            Assert.AreEqual(report.steps.Count(s => s.newExposedColors > 0), report.colorUnlockSteps);
            if (report.boardAnalyzed)
            {
                Assert.AreEqual(report.steps.Count(s => s.unlockMoves > 0), report.unlockSteps);
                Assert.AreEqual(report.steps.Count(s => s.unlockMoves >= 2), report.multiMoveUnlockSteps);
            }
        }
    }
}
