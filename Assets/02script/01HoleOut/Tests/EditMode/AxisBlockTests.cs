using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using NUnit.Framework;
using static HoleOut.Tests.TestLevels;

namespace HoleOut.Tests
{
    public class AxisBlockTests
    {
        static BlockData Locked(int id, int gx, int gy, string color, int capacity, BlockAxis axis, int w, int h)
        {
            var b = Block(id, gx, gy, color, capacity, w, h);
            b.axis = axis;
            return b;
        }

        /// <summary>Khối ngang là 2×1, khối dọc là 1×2, đặt ở (2,1).</summary>
        static LevelData OneBlock(BlockAxis axis, params GateData[] gates) =>
            Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 5, gates.ToList(),
                new List<BlockData>
                {
                    axis == BlockAxis.Vertical ? Locked(0, 2, 1, "R", 1, axis, 1, 2) : Locked(0, 2, 1, "R", 1, axis, 2, 1),
                });

        [Test]
        public void Horizontal_IgnoresVerticalPart_OfTheDrag()
        {
            var sim = new GameSimulation(OneBlock(BlockAxis.Horizontal, Gate("R", GateSide.Left, 1)));
            DragAlong(sim, 0, (2, 0));
            Assert.AreEqual((2, 1), (sim.Board.Find(0).gx, sim.Board.Find(0).gy), "kéo thẳng lên không dịch");

            DragAlong(sim, 0, (3.4, 2.6));
            Assert.AreEqual((3, 1), (sim.Board.Find(0).gx, sim.Board.Find(0).gy), "kéo chéo chỉ giữ phần ngang");
        }

        [Test]
        public void Vertical_MovesOnlyUpDown()
        {
            var sim = new GameSimulation(OneBlock(BlockAxis.Vertical, Gate("R", GateSide.Top, 2)));
            DragAlong(sim, 0, (0, 1));
            Assert.AreEqual(2, sim.Board.Find(0).gx);
            DragAlong(sim, 0, (2, 2));
            Assert.AreEqual(2, sim.Board.Find(0).gy);
        }

        [Test]
        public void LockedBlock_ExitsOnlyThroughGatesOnItsAxis()
        {
            // Khối ngang 2×1 nằm sát cạnh trên, có cổng R ở trên và bên trái.
            var level = Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 5,
                new List<GateData> { Gate("R", GateSide.Top, 0, 2), Gate("R", GateSide.Left, 0) },
                new List<BlockData> { Locked(0, 0, 0, "R", 1, BlockAxis.Horizontal, 2, 1) });
            var sim = new GameSimulation(level);
            Assert.IsFalse(ExitThrough(sim, 0, GateSide.Top), "cổng trên nằm ngoài trục ngang");
            Assert.IsTrue(ExitThrough(sim, 0, GateSide.Left));
        }

        [Test]
        public void BoardReach_FollowsTheAxis()
        {
            var vertical = OneBlock(BlockAxis.Vertical, Gate("R", GateSide.Top, 2));
            var b = vertical.waves[0].blocks;
            Assert.IsTrue(BoardReach.CanExit(b[0], b, vertical.gates));

            var horizontal = OneBlock(BlockAxis.Horizontal, Gate("R", GateSide.Top, 2, 2));
            var h = horizontal.waves[0].blocks;
            Assert.IsFalse(BoardReach.CanExit(h[0], h, horizontal.gates));
            Assert.IsNull(BoardReach.ExitPath(h[0], h, horizontal.gates));
        }

        [Test]
        public void SolutionBuilder_UnlocksAxisBlock_AndReplayWins()
        {
            // Khối R 2×1 chỉ ngang ở hàng 1 cần ra cổng phải; khối B chắn ngay bên phải và phải dời lên/xuống.
            var level = Level(new[] { "RB" }, 1, PictureDisplayMode.FullPicture, 5,
                new List<GateData> { Gate("R", GateSide.Right, 1), Gate("B", GateSide.Top, 0, 6) },
                new List<BlockData> { Locked(0, 2, 1, "R", 1, BlockAxis.Horizontal, 2, 1), Block(1, 5, 1, "B", 1) });
            Assert.IsEmpty(LevelValidator.Validate(level));
            var built = SolutionBuilder.Build(level, new[] { 0, 1 });
            Assert.IsTrue(built.Success, built.Error);
            var replay = SolutionReplayer.Run(level, built.Solution);
            Assert.IsTrue(replay.Success, replay.ToString());
        }

        [Test]
        public void AllowedAxis_DependsOnShape()
        {
            BlockData Shape(BlockShape s, int w, int h) => new BlockData { w = w, h = h, shape = s };
            var single = Shape(BlockShape.Rectangle, 1, 1);
            Assert.IsFalse(single.AllowsAxis(BlockAxis.Horizontal) || single.AllowsAxis(BlockAxis.Vertical), "1×1 không khóa trục");
            var l = Shape(BlockShape.L, 2, 2);
            Assert.IsFalse(l.AllowsAxis(BlockAxis.Horizontal) || l.AllowsAxis(BlockAxis.Vertical), "chữ L không khóa trục");
            var t = Shape(BlockShape.T, 3, 2);
            Assert.IsTrue(t.AllowsAxis(BlockAxis.Horizontal));
            Assert.IsFalse(t.AllowsAxis(BlockAxis.Vertical), "chữ T ngang chỉ khóa ngang");
            var tVertical = new BlockData { w = 2, h = 3, shape = BlockShape.T, rotation = 1 };
            Assert.IsTrue(tVertical.AllowsAxis(BlockAxis.Vertical));
            Assert.IsFalse(tVertical.AllowsAxis(BlockAxis.Horizontal), "chữ T xoay đứng chỉ khóa dọc");
            var plus = Shape(BlockShape.Plus, 3, 3);
            Assert.IsTrue(plus.AllowsAxis(BlockAxis.Horizontal) && plus.AllowsAxis(BlockAxis.Vertical));
            var bar = Shape(BlockShape.Rectangle, 1, 2);
            Assert.IsTrue(bar.AllowsAxis(BlockAxis.Vertical));
            Assert.IsFalse(bar.AllowsAxis(BlockAxis.Horizontal), "khối đứng chỉ khóa dọc");
            var wide = Shape(BlockShape.Rectangle, 3, 1);
            Assert.IsTrue(wide.AllowsAxis(BlockAxis.Horizontal));
            Assert.IsFalse(wide.AllowsAxis(BlockAxis.Vertical), "khối nằm ngang chỉ khóa ngang");
            var square = Shape(BlockShape.Rectangle, 2, 2);
            Assert.IsTrue(square.AllowsAxis(BlockAxis.Horizontal) && square.AllowsAxis(BlockAxis.Vertical));
        }

        [Test]
        public void Validator_RejectsLockedBlockWithoutGateOnItsAxis_AndLocked1x1()
        {
            var level = OneBlock(BlockAxis.Horizontal, Gate("R", GateSide.Top, 2, 2));
            Assert.IsTrue(LevelValidator.Validate(level).Any(e => e.Contains("chỉ ngang")));
            Assert.IsEmpty(LevelValidator.Validate(OneBlock(BlockAxis.Vertical, Gate("R", GateSide.Top, 2))));

            var single = Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 5,
                new List<GateData> { Gate("R", GateSide.Left, 1) },
                new List<BlockData> { Locked(0, 2, 1, "R", 1, BlockAxis.Horizontal, 1, 1) });
            Assert.IsTrue(LevelValidator.Validate(single).Any(e => e.Contains("1×1")));
        }
    }
}
