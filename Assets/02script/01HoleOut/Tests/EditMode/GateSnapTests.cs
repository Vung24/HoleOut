using System.Collections.Generic;
using HoleOut.Core;
using NUnit.Framework;
using static HoleOut.Tests.TestLevels;

namespace HoleOut.Tests
{
    /// <summary>Luật hút cổng: khối kéo/thả khớp ô sát cổng cùng màu thì thoát ngay, không cần đẩy qua cổng.</summary>
    public class GateSnapTests
    {
        const int Right = DragSolver.BoardWidth - 1;

        static GameSimulation Sim(int dockSlots, params BlockData[] blocks) =>
            new GameSimulation(Level(new[] { "RRRR" }, 1, PictureDisplayMode.WindowedScroll, dockSlots,
                new List<GateData> { Gate("R", GateSide.Right, 2) }, new List<BlockData>(blocks)));

        [Test]
        public void DragIntoAlignedGateCell_ExitsOnlyAfterRelease()
        {
            var sim = Sim(3, Block(1, Right - 2, 2, "R", 1), Block(2, 0, 0, "R", 3));
            Assert.IsTrue(sim.BeginDrag(1));
            for (int i = 0; i < 40; i++) Assert.IsNull(sim.DragTo(Right, 2).Exit, "đang giữ tay thì chưa bị hút");
            Assert.AreEqual(1, sim.DraggingBlockId);
            Assert.IsNotNull(sim.Board.Find(1));
            Assert.IsTrue(sim.EndDrag());
            Assert.IsNotNull(sim.LastRelease.Exit, "thả tay ở ô khớp cổng thì bị hút ra");
            Assert.AreEqual(GateSide.Right, sim.LastRelease.Exit.side);
            Assert.IsNull(sim.Board.Find(1));
            Assert.AreEqual(1, sim.Dock.Occupied);
        }

        [Test]
        public void PushIntoGate_ExitsOnlyAfterRelease()
        {
            var sim = Sim(3, Block(1, Right, 2, "R", 1), Block(2, 0, 0, "R", 3));
            Assert.IsTrue(sim.BeginDrag(1));
            for (int i = 0; i < 5; i++) Assert.IsNull(sim.DragTo(Right + 1, 2).Exit, "đẩy vào cổng khi giữ tay chưa thoát");
            Assert.AreEqual(1, sim.DraggingBlockId);
            Assert.IsTrue(sim.EndDrag());
            Assert.IsNotNull(sim.LastRelease.Exit);
            Assert.IsNull(sim.Board.Find(1));
        }

        [Test]
        public void ShallowPushIntoGate_ExitsOnRelease()
        {
            var sim = Sim(3, Block(1, Right, 2, "R", 1), Block(2, 0, 0, "R", 3));
            Assert.IsTrue(sim.BeginDrag(1));
            sim.DragTo(Right + 0.2, 2);
            Assert.IsTrue(sim.EndDrag());
            Assert.IsNotNull(sim.LastRelease.Exit, "thò vào cổng cùng màu dù chưa sâu, thả tay là thoát");
            Assert.IsNull(sim.Board.Find(1));
        }

        [Test]
        public void TapBlockAtSameColorGate_Exits()
        {
            var sim = Sim(3, Block(1, Right, 2, "R", 1), Block(2, Right, 0, "B", 1), Block(3, 0, 0, "R", 3));
            Assert.IsTrue(sim.BeginDrag(2));
            Assert.IsFalse(sim.ReleaseTap(), "khác màu cổng thì chạm không thoát");
            Assert.IsNotNull(sim.Board.Find(2));
            Assert.IsTrue(sim.BeginDrag(1));
            Assert.IsTrue(sim.ReleaseTap(), "chạm rồi thả khối sát cổng cùng màu là thoát");
            Assert.IsNull(sim.Board.Find(1));
            Assert.AreEqual(-1, sim.DraggingBlockId);
        }

        [Test]
        public void PushIntoGateThenPullBack_DoesNotExit()
        {
            var sim = Sim(3, Block(1, Right, 2, "R", 1), Block(2, 0, 0, "R", 3));
            Assert.IsTrue(sim.BeginDrag(1));
            sim.DragTo(Right + 1, 2);
            for (int i = 0; i < 40; i++) sim.DragTo(Right - 1, 2);
            sim.EndDrag();
            Assert.IsNotNull(sim.Board.Find(1), "kéo lui khỏi cổng rồi thả thì không bị hút");
        }

        [Test]
        public void ReleaseNearAlignedGateCell_ExitsOnDrop()
        {
            var sim = Sim(3, Block(1, Right - 2, 2, "R", 1), Block(2, 0, 0, "R", 3));
            Assert.IsTrue(sim.BeginDrag(1));
            // Dừng cách ô khớp cổng 0,4 ô (ngoài ngưỡng hút lúc kéo), thả thì khớp vào ô đó.
            for (int i = 0; i < 40; i++) sim.DragTo(Right - 0.4, 2);
            Assert.AreEqual(1, sim.DraggingBlockId);
            Assert.IsTrue(sim.EndDrag());
            Assert.IsNotNull(sim.LastRelease.Exit);
            Assert.IsNull(sim.Board.Find(1));
        }

        [Test]
        public void WrongColorOrMisalignedLane_DoesNotExit()
        {
            var sim = Sim(3, Block(1, Right - 2, 1, "R", 1), Block(2, Right - 2, 3, "B", 1), Block(3, 0, 0, "R", 3));
            DragAlong(sim, 1, (Right, 1));
            Assert.IsNotNull(sim.Board.Find(1), "lệch làn cổng thì không bị hút");
            DragAlong(sim, 2, (Right, 3));
            Assert.IsNotNull(sim.Board.Find(2), "khác màu thì không bị hút");
        }

        [Test]
        public void BlockAlreadyAtGate_StaysWhenMovedWithinItsStartCell()
        {
            var sim = Sim(3, Block(1, Right, 2, "R", 1), Block(2, 0, 0, "R", 3));
            Assert.IsTrue(sim.BeginDrag(1));
            sim.DragTo(Right - 0.1, 2);
            sim.EndDrag();
            Assert.IsNotNull(sim.Board.Find(1), "ô bắt đầu kéo không tính là vừa đặt khớp cổng");
        }

        [Test]
        public void FullDock_GateHoldsBlock()
        {
            var sim = Sim(1, Block(1, Right - 2, 2, "R", 1), Block(2, 0, 0, "R", 3), Block(3, Right - 2, 0, "R", 1));
            DragAlong(sim, 3, (Right, 0), (Right, 1), (Right, 2));
            Assert.IsNull(sim.Board.Find(3));
            Assert.IsTrue(sim.Dock.IsFull);
            DragAlong(sim, 1, (Right, 2));
            Assert.IsNotNull(sim.Board.Find(1), "khay đầy thì cổng chặn như tường");
        }

        [Test]
        public void FullDock_HeldBlockExitsOnNextTouchOnceDockHasRoom()
        {
            var sim = Sim(1, Block(1, Right - 2, 2, "R", 1), Block(2, 0, 0, "R", 3), Block(3, Right - 2, 0, "R", 1));
            DragAlong(sim, 3, (Right, 0), (Right, 1), (Right, 2));
            DragAlong(sim, 1, (Right, 2));
            Assert.IsNotNull(sim.Board.Find(1), "khay đầy thì khối bị giữ ở ô khớp cổng");
            Assert.IsTrue(sim.Dock.AddSlot());
            // Chạm lại, chỉ nhích trong ô đang đứng (ô bắt đầu kéo): vẫn phải được hút ra.
            Assert.IsTrue(sim.BeginDrag(1));
            sim.DragTo(Right - 0.1, 2);
            if (sim.DraggingBlockId == 1) sim.EndDrag();
            Assert.IsNull(sim.Board.Find(1), "khối bị cổng giữ vì khay đầy phải bay lên khi khay có chỗ");
            Assert.AreEqual(2, sim.Dock.Occupied);
        }

        [Test]
        public void Unlock_DoesNotParkBlockerInItsOwnGateCell()
        {
            // Khối chắn R ở cạnh phải; dời xuống ô (Right,2) sẽ bị hút ra nên máy phải chọn đường khác.
            var target = Block(1, Right - 1, 1, "B", 1);
            var blocker = Block(2, Right, 1, "R", 1);
            var blocks = new List<BlockData> { target, blocker };
            var gates = new List<GateData> { Gate("R", GateSide.Right, 2), Gate("B", GateSide.Right, 1) };
            var moves = BoardReach.Unlock(target, blocks, gates, 5000);
            Assert.IsNotNull(moves);
            foreach (var m in moves)
                Assert.IsFalse(m.Block == 2 && m.X == Right && m.Y == 2, "không đặt khối chắn vào ô khớp cổng cùng màu");
        }
    }
}
