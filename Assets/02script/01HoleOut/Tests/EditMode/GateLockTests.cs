using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using NUnit.Framework;
using static HoleOut.Tests.TestLevels;

namespace HoleOut.Tests
{
    public class GateLockTests
    {
        static GateData Locked(string color, GateSide side, int start, int lockCount, int len = 1)
        {
            var g = Gate(color, side, start, len);
            g.lockCount = lockCount;
            return g;
        }

        /// <summary>Cổng R ở góc trái khóa 2 nấc; hai khối B đi thẳng lên cổng B đang mở.</summary>
        static LevelData ThreeBlocks() => Level(new[] { "RBB" }, 1, PictureDisplayMode.FullPicture, 5,
            new List<GateData> { Locked("R", GateSide.Top, 0, 2), Gate("B", GateSide.Top, 2, 3) },
            new List<BlockData> { Block(0, 0, 0, "R", 1), Block(1, 2, 0, "B", 1), Block(2, 4, 0, "B", 1) });

        [Test]
        public void LockedGate_RefusesBlockUntilEnoughBlocksExit()
        {
            var level = ThreeBlocks();
            var sim = new GameSimulation(level);
            Assert.IsFalse(ExitThrough(sim, 0, GateSide.Top), "cổng còn khóa chặn như tường");
            Assert.IsNotNull(sim.Board.Find(0));

            sim.ClearEvents();
            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Top));
            var tick = sim.Events.Single(e => e.Type == GameEventType.GateLockTicked);
            Assert.AreEqual(0, tick.Id);
            Assert.AreEqual(1, tick.Value);
            Assert.IsFalse(ExitThrough(sim, 0, GateSide.Top));

            sim.ClearEvents();
            Assert.IsTrue(ExitThrough(sim, 2, GateSide.Top));
            Assert.AreEqual(1, sim.Events.Count(e => e.Type == GameEventType.GateUnlocked && e.Id == 0));
            Assert.IsTrue(ExitThrough(sim, 0, GateSide.Top), "cổng mở thì nhận khối cùng màu như thường");

            Assert.AreEqual(2, level.gates[0].lockCount, "dữ liệu màn không đổi khi chơi");
        }

        [Test]
        public void LockedGate_CountsExitsAcrossWaves()
        {
            var level = Level(new[] { "RBB" }, 1, PictureDisplayMode.FullPicture, 5,
                new List<GateData> { Locked("R", GateSide.Top, 0, 2), Gate("B", GateSide.Top, 2, 3) },
                new List<BlockData> { Block(1, 2, 0, "B", 1) },
                new List<BlockData> { Block(0, 0, 0, "R", 1), Block(2, 4, 0, "B", 1) });
            var sim = new GameSimulation(level);

            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Top));
            Assert.AreEqual(2, sim.Board.WaveNumber);
            Assert.AreEqual(1, sim.Board.Gates[0].lockCount, "cổng giữ số nấc khi sang đợt mới");
            Assert.IsFalse(ExitThrough(sim, 0, GateSide.Top));
            Assert.IsTrue(ExitThrough(sim, 2, GateSide.Top));
            Assert.IsTrue(ExitThrough(sim, 0, GateSide.Top));
        }

        [Test]
        public void Lift_SkipsLockedGate()
        {
            var sim = new GameSimulation(ThreeBlocks());
            Assert.IsFalse(sim.TryLiftBlock(0, out _), "khối chỉ có cổng đang khóa thì không nhấc ra được");
            Assert.IsTrue(sim.TryLiftBlock(1, out _));
            Assert.AreEqual(1, sim.Board.Gates[0].lockCount, "khối được nhấc ra cũng tính một lần rời bàn");
        }

        [Test]
        public void Validator_RejectsBadLockCounts()
        {
            var ok = ThreeBlocks();
            CollectionAssert.IsEmpty(LevelValidator.Validate(ok).Where(e => e.Contains("khóa")));

            var tooMany = ThreeBlocks();
            tooMany.gates[0].lockCount = 3;
            Assert.IsTrue(LevelValidator.Validate(tooMany).Any(e => e.Contains("khóa 3")));

            var allLocked = ThreeBlocks();
            allLocked.gates[1].lockCount = 1;
            Assert.IsTrue(LevelValidator.Validate(allLocked).Any(e => e.Contains("Mọi cổng đều khóa")));
        }

        [Test]
        public void SolutionBuilder_RejectsOrderThatUsesLockedGateTooEarly()
        {
            var level = ThreeBlocks();
            Assert.IsFalse(SolutionBuilder.Build(level, new[] { 0, 1, 2 }).Success);
            var ok = SolutionBuilder.Build(level, new[] { 1, 2, 0 });
            Assert.IsTrue(ok.Success, ok.Error);
            var replay = SolutionReplayer.Run(level, ok.Solution);
            Assert.IsTrue(replay.Success, replay.ToString());
            Assert.AreEqual(2, level.gates[0].lockCount, "dựng lời giải không đổi dữ liệu màn");
        }
    }
}
