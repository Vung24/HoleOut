using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using NUnit.Framework;
using static HoleOut.Tests.TestLevels;

namespace HoleOut.Tests
{
    /// <summary>Luật khối 2 lớp: qua cổng màu vành thì hố vành lên khay, khối ở lại với màu và số của thân.</summary>
    public class LayerPeelRuleTests
    {
        static int Count(GameSimulation sim, GameEventType t) => sim.Events.Count(e => e.Type == t);

        /// <summary>Khối 1: vành R (2) bọc thân B (3), cổng R trên, cổng B dưới. Khối 2: G (1) còn một lớp băng.</summary>
        static LevelData LayeredLevel(List<GateData> gates = null, int innerCapacity = 3)
        {
            var layered = Block(1, 2, 2, "R", 2);
            layered.innerColor = "B";
            layered.innerCapacity = innerCapacity;
            var frozen = Block(2, 0, 0, "G", 1);
            frozen.ice = 1;
            return Level(new[] { "RRBBBG" }, 1, PictureDisplayMode.FullPicture, Dock.MaxSlotsLimit,
                gates ?? new List<GateData> { Gate("R", GateSide.Top, 2), Gate("B", GateSide.Bottom, 2), Gate("G", GateSide.Left, 0) },
                new List<BlockData> { layered, frozen });
        }

        [Test]
        public void ExitThroughOuterGate_LaunchesOuterHole_BlockStaysWithInnerColorAndCount()
        {
            var sim = new GameSimulation(LayeredLevel());
            Assert.IsFalse(ExitThrough(sim, 1, GateSide.Bottom), "thân chưa lộ nên cổng màu thân chưa nhận");

            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Top));
            var b = sim.Board.Find(1);
            Assert.IsNotNull(b, "khối ở lại bàn sau khi phá vành");
            Assert.IsFalse(b.Layered);
            Assert.AreEqual("B", b.color);
            Assert.AreEqual(3, b.capacity);
            Assert.AreEqual(0, b.gy, "khối dừng sát cổng vừa qua");
            Assert.AreEqual(-1, sim.DraggingBlockId, "phá vành kết thúc lượt kéo");

            var hole = sim.Dock.Flying.Single();
            Assert.AreEqual(b.LayerHoleId, hole.Id);
            Assert.AreEqual("R", hole.Color);
            Assert.AreEqual(2, hole.InitialCapacity);
            Assert.AreEqual(1, Count(sim, GameEventType.BlockPeeled));
            Assert.AreEqual(0, Count(sim, GameEventType.BlockExited));
            Assert.AreEqual(1, sim.Board.Find(2).ice, "phá vành không tính là khối rời bàn nên băng chưa giảm");

            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Bottom), "thân B ra cổng B");
            Assert.IsNull(sim.Board.Find(1));
            Assert.AreEqual(0, sim.Board.Find(2).ice);
            var bodyHole = sim.Dock.Flying.Single(h => h.Id == 1);
            Assert.AreEqual("B", bodyHole.Color);
            Assert.AreEqual(3, bodyHole.InitialCapacity);

            Assert.IsTrue(ExitThrough(sim, 2, GateSide.Left));
            Assert.IsTrue(RunUntil(sim, () => sim.Status == GameStatus.Won), "đủ hố cho cả tranh");
        }

        [Test]
        public void Validator_CountsInnerCapacity_AndRequiresInnerGate()
        {
            Assert.IsEmpty(LevelValidator.Validate(LayeredLevel()));

            var noInnerGate = LevelValidator.Validate(LayeredLevel(new List<GateData> { Gate("R", GateSide.Top, 2), Gate("G", GateSide.Left, 0) }));
            Assert.IsTrue(noInnerGate.Any(e => e.Contains("B 1×1") && e.Contains("cổng")), string.Join("\n", noInnerGate));

            var wrongTotal = LevelValidator.Validate(LayeredLevel(innerCapacity: 2));
            Assert.IsTrue(wrongTotal.Any(e => e.StartsWith("Màu B")), string.Join("\n", wrongTotal));
        }

        [Test]
        public void SolutionBuilder_LayeredBlockListedTwice_ReplaysToWin()
        {
            var level = LayeredLevel();
            var built = SolutionBuilder.Build(level, new[] { 1, 1, 2 });
            Assert.IsTrue(built.Success, built.Error);
            Assert.AreEqual(GateSide.Top, built.Solution.steps[0].door);
            Assert.AreEqual(GateSide.Bottom, built.Solution.steps.Last(s => s.block == 1).door);

            var replay = SolutionReplayer.Run(level, built.Solution);
            Assert.IsTrue(replay.Success, replay.ToString());

            Assert.IsFalse(SolutionBuilder.Build(level, new[] { 1, 2 }).Success, "thân còn trên bàn nên thứ tự thiếu lượt thứ hai không đủ");
        }

        [Test]
        public void DrainModelAndAnalyzer_HandleLayeredBlockOuterThenInner_AndOnlyInnerThawsIce()
        {
            var level = LayeredLevel();
            var model = new DrainModel(level);
            Assert.AreEqual(3, model.BlockCount, "1 khối 2 lớp tách thành vành + thân, cùng khối băng = 3 lượt");

            var choices = new List<int>();
            var s = model.Initial();
            model.Choices(s, choices);
            CollectionAssert.AreEqual(new[] { model.IndexOfBlockId(1) }, choices, "chỉ được phá vành trước; thân chưa lộ và khối 2 còn băng");

            model.LaunchInPlace(s, model.IndexOfBlockId(1));
            model.Choices(s, choices);
            CollectionAssert.AreEqual(new[] { model.IndexOfInnerBlockId(1) }, choices, "phá vành không tan băng nên chỉ còn thân khối 1");

            model.LaunchInPlace(s, model.IndexOfInnerBlockId(1));
            model.Choices(s, choices);
            CollectionAssert.AreEqual(new[] { model.IndexOfBlockId(2) }, choices, "thân rời bàn mới tan băng khối 2");

            model.LaunchInPlace(s, model.IndexOfBlockId(2));
            Assert.AreEqual(DrainStatus.Won, s.Status);

            var built = SolutionBuilder.Build(level, new[] { 1, 1, 2 });
            Assert.IsTrue(built.Success, built.Error);
            var report = DifficultyAnalyzer.Analyze(level, built.Solution, new DifficultyOptions());
            Assert.IsTrue(report.solvable && report.robust && report.boardAnalyzed,
                $"solvable={report.solvable}, robust={report.robust}, board={report.boardAnalyzed} ({report.boardError})");
        }
    }
}
