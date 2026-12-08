using System.Collections.Generic;
using HoleOut.Core;
using System.Linq;
using NUnit.Framework;
using static HoleOut.Tests.TestLevels;

namespace HoleOut.Tests
{
    public class DragSolverTests
    {
        [TestCase(5, 5)]
        [TestCase(6, 6)]
        [TestCase(8, 6)]
        [TestCase(8, 8)]
        public void SizedBoard_UsesItsOwnBoundsAndReplaysEveryExit(int width, int height)
        {
            foreach (GateSide side in System.Enum.GetValues(typeof(GateSide)))
            {
                var b = Block(1, side == GateSide.Right ? width - 1 : 0,
                    side == GateSide.Bottom ? height - 1 : 0, "R", 1);
                var level = Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 3,
                    new List<GateData> { Gate("R", side, 0) }, new List<BlockData> { b });
                level.boardWidth = width;
                level.boardHeight = height;
                Assert.IsEmpty(LevelValidator.Validate(level));
                Assert.IsFalse(DragSolver.Free(b, width, 0, level.waves[0].blocks, width, height));
                Assert.IsFalse(DragSolver.Free(b, 0, height, level.waves[0].blocks, width, height));
                var solution = SolutionBuilder.Build(level, new[] { b.id });
                Assert.IsTrue(solution.Success, solution.Error);
                var replay = SolutionReplayer.Run(level, solution.Solution);
                Assert.IsTrue(replay.Success, $"{width}x{height} {side}: {replay.Message}");
            }
        }

        [TestCase(5, 5)]
        [TestCase(8, 8)]
        public void SizedBoard_UnlockSearchUsesAllRowsAndColumns(int width, int height)
        {
            var target = Block(1, width - 2, height - 1, "R", 1);
            var blocker = Block(2, width - 1, height - 1, "B", 1);
            var blocks = new List<BlockData> { target, blocker };
            var gates = new List<GateData> { Gate("R", GateSide.Right, height - 1) };
            Assert.IsFalse(BoardReach.CanExit(target, blocks, gates, width, height));
            var moves = BoardReach.Unlock(target, blocks, gates, 1000, width: width, height: height);
            Assert.IsNotNull(moves);
            Assert.AreEqual(1, moves.Count);
            Assert.AreEqual(blocker.id, moves[0].Block);
            Assert.IsTrue(BoardReach.CanExit(target, blocks, gates, width, height));
        }

        [Test]
        public void SizedBoards_CanRunTogetherWithoutChangingEachOthersBounds()
        {
            var b = Block(1, 4, 4, "R", 1);
            var smallLevel = Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 3,
                new List<GateData>(), new List<BlockData> { b });
            smallLevel.boardWidth = smallLevel.boardHeight = 5;
            var small = new GameSimulation(smallLevel);
            var largeLevel = Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 3,
                new List<GateData>(), new List<BlockData> { b });
            var large = new GameSimulation(largeLevel);
            Assert.IsTrue(small.BeginDrag(1));
            Assert.IsTrue(large.BeginDrag(1));
            Assert.AreEqual(4, small.DragTo(7, 5).X, 0.0001);
            Assert.AreEqual(7, large.DragTo(7, 5).X, 0.0001);
            Assert.AreEqual(4, small.DragTo(7, 5).Y, 0.0001);
        }

        [Test]
        public void BoardReach_UnlocksBottomRowWithBlocksInBothKeyParts()
        {
            var blocks = new List<BlockData>();
            for (int i = 0; i < 12; i++)
            {
                var fixedBlock = Block(i, i % DragSolver.BoardWidth, i / DragSolver.BoardWidth, "B", 1);
                fixedBlock.ice = 1;
                blocks.Add(fixedBlock);
            }
            var target = Block(12, DragSolver.BoardWidth - 2, DragSolver.BoardHeight - 1, "R", 1);
            var blocker = Block(13, DragSolver.BoardWidth - 1, DragSolver.BoardHeight - 1, "B", 1);
            blocks.Add(target);
            blocks.Add(blocker);
            var gates = new List<GateData> { Gate("R", GateSide.Right, DragSolver.BoardHeight - 1) };
            Assert.IsFalse(BoardReach.CanExit(target, blocks, gates));
            var moves = BoardReach.Unlock(target, blocks, gates, 1000);
            Assert.IsNotNull(moves);
            Assert.AreEqual(1, moves.Count);
            Assert.AreEqual(blocker.id, moves[0].Block);
            Assert.IsTrue(BoardReach.CanExit(target, blocks, gates));
        }

        [Test]
        public void BoardReach_UnlocksWithOverTwentyTwoBlocksAcrossEightColumns()
        {
            var blocks = new List<BlockData>();
            for (int i = 0; i < 22; i++)
            {
                var fixedBlock = Block(i, i % DragSolver.BoardWidth, i / DragSolver.BoardWidth, "B", 1);
                fixedBlock.ice = 1;
                blocks.Add(fixedBlock);
            }
            var target = Block(22, 6, 5, "R", 1);
            var blocker = Block(23, 7, 5, "B", 1);
            blocks.Add(target);
            blocks.Add(blocker);
            var gates = new List<GateData> { Gate("R", GateSide.Right, 5), Gate("B", GateSide.Bottom, 7) };
            Assert.IsFalse(BoardReach.CanExit(target, blocks, gates));
            var moves = BoardReach.Unlock(target, blocks, gates, 1000);
            Assert.IsNotNull(moves);
            Assert.AreEqual(1, moves.Count);
            Assert.AreEqual(blocker.id, moves[0].Block);
            Assert.IsTrue(BoardReach.CanExit(target, blocks, gates));
        }

        [Test]
        public void BoardSpace_KeepsTopEdgeAndCentersAllRows()
        {
            Assert.AreEqual(8, DragSolver.BoardWidth);
            Assert.AreEqual(6, DragSolver.BoardHeight);
            Assert.AreEqual(-8 * HoleOut.Runtime.BoardSpace.BoardCell / 2, HoleOut.Runtime.BoardSpace.BoardStartX, 0.0001f);
            Assert.AreEqual(1.77f, HoleOut.Runtime.BoardSpace.BoardStartZ, 0.0001f);
            Assert.AreEqual(HoleOut.Runtime.BoardSpace.BoardStartZ + DragSolver.BoardHeight * HoleOut.Runtime.BoardSpace.BoardCell / 2,
                HoleOut.Runtime.BoardSpace.BoardCenterZ, 0.0001f);
        }

        static GameSimulation Sim(List<GateData> gates, int dockSlots, params BlockData[] blocks) =>
            new GameSimulation(Level(new[] { "RRRR" }, 1, PictureDisplayMode.WindowedScroll, dockSlots, gates, new List<BlockData>(blocks)));

        [Test]
        public void LBlock_OnlyOccupiesItsThreeCells()
        {
            var corner = Block(1, 1, 1, "R", 1, w: 2, h: 2);
            corner.shape = BlockShape.L;
            var single = Block(2, 2, 1, "B", 1);
            var blocks = new List<BlockData> { corner, single };

            Assert.IsFalse(corner.ContainsCell(1.5, 0.5));
            Assert.IsTrue(corner.ContainsCell(1.5, 1.5));
            Assert.IsTrue(DragSolver.Free(corner, 1, 1, blocks));
            Assert.IsFalse(DragSolver.Free(corner, 2, 1, blocks));
            Assert.IsFalse(DragSolver.Free(single, 2, 2, blocks));
        }

        [Test]
        public void LBlock_CannotExitPastBlockInItsNotch()
        {
            // L chiếm (0,0), (0,1), (1,1); khối B nằm trong chỗ khuyết (1,0), ngay trên đường ra cổng trên.
            var corner = Block(1, 0, 0, "R", 1, w: 2, h: 2);
            corner.shape = BlockShape.L;
            var blocker = Block(2, 1, 0, "B", 1);
            var blocks = new List<BlockData> { corner, blocker };
            Assert.IsNull(DragSolver.Drag(corner, blocks, new List<GateData> { Gate("R", GateSide.Top, 0, 2) }, 0, 0, 0, -1, false).Exit);
            // Cổng trái không bị chắn: vẫn ra được.
            Assert.IsNotNull(DragSolver.Drag(corner, blocks, new List<GateData> { Gate("R", GateSide.Left, 0, 2) }, 0, 0, -1, 0, false).Exit);
        }

        [Test]
        public void LBlock_NeedsTwoCellGate()
        {
            var corner = Block(1, 0, 0, "R", 1, w: 2, h: 2);
            corner.shape = BlockShape.L;
            var blocks = new List<BlockData> { corner };
            var gates = new List<GateData> { Gate("R", GateSide.Top, 0) };
            Assert.IsNull(DragSolver.Drag(corner, blocks, gates, 0, 0, 0, -1, false).Exit);
            gates[0].len = 2;
            Assert.AreSame(gates[0], DragSolver.Drag(corner, blocks, gates, 0, 0, 0, -1, false).Exit);
        }

        [Test]
        public void Drag_StopsAtObstacle_NoTunnelling()
        {
            var a = Block(1, 0, 0, "R", 1);
            var b = Block(2, 2, 0, "B", 1);
            var r = DragSolver.Drag(a, new List<BlockData> { a, b }, new List<GateData>(), 0, 0, 5, 0, false);
            Assert.AreEqual(1, r.SnapX);
            Assert.AreEqual(0, r.SnapY);
            Assert.IsTrue(r.Blocked);
        }

        [Test]
        public void Simulation_DragFollowsPointerAfterClearingObstacle()
        {
            var sim = Sim(new List<GateData>(), 5, Block(1, 0, 0, "R", 1), Block(2, 2, 0, "B", 1));
            Assert.IsTrue(sim.BeginDrag(1));

            var stopped = sim.DragTo(5, 0);
            Assert.IsTrue(stopped.Blocked);
            Assert.AreEqual(1, stopped.SnapX);
            Assert.LessOrEqual(stopped.VisualX, 1.0001);
            Assert.AreEqual(stopped.X, sim.DragTo(5, 0).X, 1e-4);

            var partial = sim.DragTo(5, 0.5);
            Assert.IsTrue(partial.Blocked);
            Assert.LessOrEqual(partial.VisualX, 1.0001);

            var clear = sim.DragTo(5, 1);
            Assert.IsFalse(clear.Blocked);
            Assert.AreEqual(5, clear.VisualX, 1e-4);
            Assert.AreEqual(1, clear.VisualY, 1e-4);
            Assert.IsTrue(sim.EndDrag());
            Assert.AreEqual(5, sim.Board.Find(1).gx);
            Assert.AreEqual(1, sim.Board.Find(1).gy);
        }

        [Test]
        public void Simulation_DragCannotExitThroughObstacle()
        {
            int rightCol = DragSolver.BoardWidth - 1;
            int beyondRight = DragSolver.BoardWidth;
            var sim = Sim(new List<GateData> { Gate("R", GateSide.Right, 0) }, 5,
                Block(1, 0, 0, "R", 1), Block(2, 2, 0, "B", 1));
            Assert.IsTrue(sim.BeginDrag(1));

            var stopped = sim.DragTo(beyondRight, 0);
            Assert.IsNull(stopped.Exit);
            Assert.IsTrue(stopped.Blocked);
            Assert.AreEqual(1, sim.DraggingBlockId);
            Assert.AreEqual(0, sim.Dock.Flying.Count);

            Assert.AreEqual(rightCol, sim.DragTo(rightCol, 1).SnapX);
            Assert.IsNull(sim.DragTo(beyondRight, 0).Exit, "đang giữ tay thì chưa thoát");
            Assert.AreEqual(0, sim.Dock.Flying.Count);
            sim.EndDrag();
            Assert.IsNotNull(sim.LastRelease.Exit);
            Assert.AreEqual(1, sim.Dock.Flying.Count);
        }

        [Test]
        public void Exit_WorksAtEighthColumnTopAndBottomGates()
        {
            var topBlock = Block(1, 7, 0, "R", 1);
            var topGates = new List<GateData> { Gate("R", GateSide.Top, 7) };
            Assert.AreSame(topGates[0], DragSolver.Drag(topBlock, new List<BlockData> { topBlock }, topGates, 7, 0, 7, -1, false).Exit);

            var bottomBlock = Block(2, 7, 5, "B", 1);
            var bottomGates = new List<GateData> { Gate("B", GateSide.Bottom, 7) };
            Assert.AreSame(bottomGates[0], DragSolver.Drag(bottomBlock, new List<BlockData> { bottomBlock }, bottomGates, 7, 5, 7, 6, false).Exit);
        }

        [Test]
        public void Drag_SlidesAlongWall()
        {
            var a = Block(1, 0, 0, "R", 1);
            var r = DragSolver.Drag(a, new List<BlockData> { a }, new List<GateData>(), 0, 0, 3, -2, false);
            Assert.AreEqual(3, r.SnapX);
            Assert.AreEqual(0, r.SnapY);
        }

        [Test]
        public void Drag_AgainstObstacle_StaysAtSameCrossAxisPosition()
        {
            var a = Block(1, 1, 0, "R", 1);
            var b = Block(2, 2, 0, "B", 1);
            var blocks = new List<BlockData> { a, b };
            var gates = new List<GateData>();

            var r = DragSolver.Drag(a, blocks, gates, 1, 0.31, 3, 0.36, false);
            for (int i = 0; i < 10; i++)
            {
                Assert.AreEqual(1, r.X, 1e-4);
                Assert.AreEqual(0.36, r.Y, 1e-4);
                r = DragSolver.Drag(a, blocks, gates, r.X, r.Y, 3, 0.36, false);
            }
        }

        [Test]
        public void Drag_IntoInsideCorner_DoesNotSwitchLanesWhileHeld()
        {
            var a = Block(1, 1, 1, "R", 1);
            var b = Block(2, 2, 2, "B", 1);
            var blocks = new List<BlockData> { a, b };
            var gates = new List<GateData>();

            var resting = DragSolver.Drag(a, blocks, gates, 1, 1, 1.4, 1.4, false);
            var r = resting;
            for (int i = 0; i < 10; i++)
            {
                r = DragSolver.Drag(a, blocks, gates, r.X, r.Y, 1.4, 1.4, false);
                Assert.AreEqual(resting.X, r.X, 1e-4);
                Assert.AreEqual(resting.Y, r.Y, 1e-4);
            }
        }

        [Test]
        public void Drag_CornerAssist_EntersLane()
        {
            // Khối lệch 0,3 ô so với làn trống giữa hai khối chặn; ngón tay kéo dọc theo làn.
            var a = Block(1, 0, 1, "R", 1);
            var top = Block(2, 1, 0, "B", 1);
            var bottom = Block(3, 1, 2, "B", 1);
            var blocks = new List<BlockData> { a, top, bottom };
            var r = DragSolver.Drag(a, blocks, new List<GateData>(), 0, 1.3, 1, 1.3, false);
            Assert.AreEqual(1, r.X, 1e-4);
            Assert.AreEqual(1, r.Y, 1e-4);

            r = DragSolver.Drag(a, blocks, new List<GateData>(), r.X, r.Y, 3, 1, false);
            Assert.AreEqual(3, r.SnapX);
            Assert.AreEqual(1, r.SnapY);
        }

        [Test]
        public void Exit_RequiresCrossingThreshold()
        {
            var gates = new List<GateData> { Gate("R", GateSide.Top, 0) };
            var a = Block(1, 0, 0, "R", 1);
            var blocks = new List<BlockData> { a };
            Assert.IsNull(DragSolver.Drag(a, blocks, gates, 0, 0, 0, -0.5, false).Exit);
            Assert.IsNotNull(DragSolver.Drag(a, blocks, gates, 0, 0, 0, -0.53, false).Exit);
        }

        [Test]
        public void Exit_RequiresMatchingColor()
        {
            var gates = new List<GateData> { Gate("B", GateSide.Top, 0) };
            var a = Block(1, 0, 0, "R", 1);
            var r = DragSolver.Drag(a, new List<BlockData> { a }, gates, 0, 0, 0, -1, false);
            Assert.IsNull(r.Exit);
            Assert.IsTrue(r.Blocked);
        }

        [Test]
        public void Exit_GateWidthMeasuredPerpendicular()
        {
            var a = Block(1, 0, 0, "R", 1, w: 2, h: 1);
            var blocks = new List<BlockData> { a };
            Assert.IsNull(DragSolver.Drag(a, blocks, new List<GateData> { Gate("R", GateSide.Top, 0, 1) }, 0, 0, 0, -1, false).Exit);
            Assert.IsNotNull(DragSolver.Drag(a, blocks, new List<GateData> { Gate("R", GateSide.Top, 0, 2) }, 0, 0, 0, -1, false).Exit);
            // Thoát sang trái chỉ cần bề cao 1.
            Assert.IsNotNull(DragSolver.Drag(a, blocks, new List<GateData> { Gate("R", GateSide.Left, 0, 1) }, 0, 0, -1, 0, false).Exit);
        }

        [Test]
        public void Exit_SmallBlockUsesAnyLaneOfWideGate()
        {
            var gates = new List<GateData> { Gate("R", GateSide.Top, 2, 3) };
            foreach (int x in new[] { 2, 3, 4 })
            {
                var a = Block(1, x, 0, "R", 1);
                Assert.IsNotNull(DragSolver.Drag(a, new List<BlockData> { a }, gates, x, 0, x, -1, false).Exit, "làn " + x);
            }
            var outside = Block(1, 1, 0, "R", 1);
            Assert.IsNull(DragSolver.Drag(outside, new List<BlockData> { outside }, gates, 1, 0, 1, -1, false).Exit);
        }

        [Test]
        public void Exit_BlockedWhenDockFull()
        {
            var a = Block(1, 0, 0, "R", 1);
            var r = DragSolver.Drag(a, new List<BlockData> { a }, new List<GateData> { Gate("R", GateSide.Top, 0) }, 0, 0, 0, -1, true);
            Assert.IsNull(r.Exit);
            Assert.IsTrue(r.Blocked);
        }

        [TestCase(GateSide.Top)]
        [TestCase(GateSide.Bottom)]
        [TestCase(GateSide.Left)]
        [TestCase(GateSide.Right)]
        public void Exit_WideGateAcceptsContinuousPosition(GateSide side)
        {
            bool horizontal = side == GateSide.Left || side == GateSide.Right;
            foreach (double offset in new[] { 0.25, 0.5, 0.75 })
            {
                double x = horizontal ? (side == GateSide.Left ? 0 : DragSolver.BoardWidth - 1) : 1 + offset;
                double y = horizontal ? 1 + offset : (side == GateSide.Top ? 0 : DragSolver.BoardHeight - 1);
                double tx = x + (side == GateSide.Left ? -1 : side == GateSide.Right ? 1 : 0);
                double ty = y + (side == GateSide.Top ? -1 : side == GateSide.Bottom ? 1 : 0);
                var a = Block(1, (int)x, (int)y, "R", 1);
                var gates = new List<GateData> { Gate("R", side, 1, 2) };
                var r = DragSolver.Drag(a, new List<BlockData> { a }, gates, x, y, tx, ty, false);
                Assert.AreSame(gates[0], r.Exit);
                Assert.IsFalse(r.Blocked);
                Assert.AreEqual(horizontal ? y : x, horizontal ? r.VisualY : r.VisualX, 1e-6);
            }
        }

        [TestCase("B", false, 1.5)]
        [TestCase("R", true, 1.5)]
        [TestCase("R", false, 0.5)]
        [TestCase("R", false, 2.5)]
        public void Exit_FractionalPositionStillRespectsGateRules(string color, bool full, double x)
        {
            var a = Block(1, 1, 0, "R", 1);
            var gates = new List<GateData> { Gate(color, GateSide.Top, 1, 2) };
            var r = DragSolver.Drag(a, new List<BlockData> { a }, gates, x, 0, x, -1, full);
            Assert.IsNull(r.Exit);
            Assert.IsTrue(r.Blocked);
        }

        [Test]
        public void Simulation_ExitsThroughMiddleOfWideGate()
        {
            var sim = Sim(new List<GateData> { Gate("R", GateSide.Top, 1, 2) }, 5, Block(1, 1, 0, "R", 4));
            Assert.IsTrue(sim.BeginDrag(1));
            var preview = sim.DragTo(1.5, -0.3);
            Assert.IsNull(preview.Exit);
            Assert.AreEqual(1.5, preview.VisualX, 1e-6);
            Assert.AreEqual(-0.3, preview.VisualY, 1e-6);
            var pushed = sim.DragTo(1.5, -0.6);
            Assert.IsNull(pushed.Exit, "đang giữ tay thì chưa thoát");
            Assert.IsNotNull(sim.Board.Find(1));
            sim.EndDrag();
            var exit = sim.LastRelease;
            Assert.IsNotNull(exit.Exit, "thả tay khi đang đẩy vào cổng thì thoát");
            Assert.AreEqual(1.5, exit.VisualX, 1e-6);
            Assert.IsNull(sim.Board.Find(1));
            Assert.AreEqual(-1, sim.DraggingBlockId);
            Assert.AreEqual(1, sim.Dock.Flying.Count);
        }

        [Test]
        public void Mystery_CannotExitUntilRevealed()
        {
            var blocks = new List<BlockData>
            {
                Block(0, 0, 0, "R", 1, mystery: true),
                Block(1, 1, 0, "B", 1), Block(2, 0, 1, "B", 1),
                Block(3, 3, 0, "B", 1), Block(4, 3, 1, "B", 1), Block(5, 3, 2, "B", 1),
                Block(6, 5, 0, "B", 1), Block(7, 5, 1, "B", 1),
            };
            var sim = new GameSimulation(Level(new[] { "RBBBBBBB" }, 1, PictureDisplayMode.WindowedScroll, 5,
                new List<GateData> { Gate("R", GateSide.Top, 0), Gate("B", GateSide.Top, 1) }, blocks));
            Assert.IsTrue(sim.Board.Find(0).mystery, "khối bị bao kín, bàn còn 8 khối");
            Assert.IsFalse(ExitThrough(sim, 0, GateSide.Top));

            // Khối bên cạnh rời bàn: khối bí ẩn dịch được nên lộ màu.
            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Top));
            Assert.IsFalse(sim.Board.Find(0).mystery);
            Assert.IsTrue(ExitThrough(sim, 0, GateSide.Top));
        }

        [Test]
        public void Simulation_DragSnapsToNearestCellOnRelease()
        {
            var sim = Sim(new List<GateData>(), 5, Block(1, 0, 0, "R", 4));
            sim.BeginDrag(1);
            sim.DragTo(2.4, 1.6);
            sim.EndDrag();
            var b = sim.Board.Find(1);
            Assert.AreEqual(2, b.gx);
            Assert.AreEqual(2, b.gy);
        }

        [Test]
        public void ShapedBoard_BlockedCellsActAsWallsForValidatorDragAndSolver()
        {
            var block = Block(1, 2, 4, "R", 1);
            var level = Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 3,
                new List<GateData> { Gate("R", GateSide.Top, 2) }, new List<BlockData> { block });
            level.boardWidth = 5;
            level.boardHeight = 5;
            level.blockedCells = new List<GridPoint>
            {
                new GridPoint(0, 0), new GridPoint(4, 0),
                new GridPoint(2, 2),
            };

            Assert.IsEmpty(LevelValidator.Validate(level));
            Assert.IsFalse(DragSolver.Free(block, 2, 2, level.waves[0].blocks, 5, 5, level.blockedCells));

            var sim = new GameSimulation(level);
            Assert.IsTrue(sim.BeginDrag(1));
            var blockedDrag = sim.DragTo(2, 1);
            Assert.AreEqual(3, blockedDrag.SnapY, "Tường tại (2,2) phải chặn kéo thẳng từ (2,4) lên (2,1)");
            sim.CancelDrag();

            var built = SolutionBuilder.Build(level, new[] { 1 });
            Assert.IsTrue(built.Success, built.Error);
            Assert.Greater(built.Solution.steps[0].path.Count, 4, "Đường ra phải vòng qua ô tường (2,2)");
            var replay = SolutionReplayer.Run(level, built.Solution);
            Assert.IsTrue(replay.Success, replay.ToString());

            // Cổng đặt ngay sát ô tường bị validator từ chối.
            level.gates.Add(Gate("R", GateSide.Top, 0));
            Assert.IsNotEmpty(LevelValidator.Validate(level));
        }

        [TestCase(GateSide.Top)]
        [TestCase(GateSide.Bottom)]
        [TestCase(GateSide.Left)]
        [TestCase(GateSide.Right)]
        public void Validator_RejectsOverlappingGateIntervals(GateSide side)
        {
            var level = Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 3,
                new List<GateData> { Gate("R", side, 0, 2), Gate("B", side, 1, 2) },
                new List<BlockData> { Block(1, 2, 2, "R", 1) });
            Assert.IsTrue(LevelValidator.Validate(level).Any(e => e.Contains("chồng nhau")));

            level.gates[1].start = 2;
            Assert.IsEmpty(LevelValidator.Validate(level), "Hai cổng được phép nằm sát nhau, không dùng chung ô.");

            level.gates[1].start = 0;
            level.gates[1].side = side == GateSide.Top ? GateSide.Bottom : GateSide.Top;
            Assert.IsEmpty(LevelValidator.Validate(level), "Cổng trên các cạnh khác nhau có thể dùng cùng chỉ số ô.");
        }

        [Test]
        public void RotatedBlocks_MatchExpectedCellsAndReplayCleanly()
        {
            // Chữ L xoay 4 góc: ô khuyết lần lượt là (1,0), (1,1), (0,1), (0,0).
            var missing = new[] { (1, 0), (1, 1), (0, 1), (0, 0) };
            for (int rot = 0; rot < 4; rot++)
            {
                var l = new BlockData { id = 1, gx = 1, gy = 1, w = 2, h = 2, shape = BlockShape.L, rotation = rot, color = "R", capacity = 1 };
                for (int y = 0; y < 2; y++)
                    for (int x = 0; x < 2; x++)
                        Assert.AreEqual((x, y) != missing[rot], l.ContainsCell(x + 0.5, y + 0.5), $"L rot={rot} at ({x},{y})");
            }

            // Chữ T xoay 90° (khung 2×3): cột trái 3 ô (0,0),(0,1),(0,2) + mũi phải (1,1).
            var t90 = new BlockData { id = 2, gx = 2, gy = 1, w = 2, h = 3, shape = BlockShape.T, rotation = 1, color = "R", capacity = 1 };
            Assert.IsTrue(t90.ContainsCell(0.5, 0.5) && t90.ContainsCell(0.5, 1.5) && t90.ContainsCell(0.5, 2.5) && t90.ContainsCell(1.5, 1.5));
            Assert.IsFalse(t90.ContainsCell(1.5, 0.5) || t90.ContainsCell(1.5, 2.5));

            var level = Level(new[] { "R" }, 1, PictureDisplayMode.FullPicture, 3,
                new List<GateData> { Gate("R", GateSide.Top, 2, 2) }, new List<BlockData> { t90 });
            level.boardWidth = 6;
            level.boardHeight = 5;
            Assert.IsEmpty(LevelValidator.Validate(level));
            var built = SolutionBuilder.Build(level, new[] { 2 });
            Assert.IsTrue(built.Success, built.Error);
            Assert.IsTrue(SolutionReplayer.Run(level, built.Solution).Success);
        }
    }
}
