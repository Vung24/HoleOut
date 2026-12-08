using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEngine;
using static HoleOut.Tests.TestLevels;

namespace HoleOut.Tests
{
    public class BoosterTests
    {
        static int Count(GameSimulation sim, GameEventType t) => sim.Events.Count(e => e.Type == t);

        /// <summary>Khối R bị bốn khối B vây kín giữa bàn; cổng R ở cạnh trên.</summary>
        static GameSimulation BoxedIn(int dockSlots = Dock.MaxSlotsLimit, bool mystery = false)
        {
            var level = Level(new[] { "RRBB" }, 1, PictureDisplayMode.FullPicture, dockSlots,
                new List<GateData> { Gate("R", GateSide.Top, 4), Gate("B", GateSide.Bottom, 0) },
                new List<BlockData>
                {
                    Block(1, 2, 2, "R", 2, mystery: mystery),
                    Block(2, 2, 1, "B", 1), Block(3, 1, 2, "B", 1), Block(4, 3, 2, "B", 1), Block(5, 2, 3, "B", 1),
                    // Đủ 8 khối để khối bí ẩn không tự lộ màu theo luật số khối còn lại.
                    Block(6, 0, 0, "B", 1), Block(7, 5, 0, "B", 1), Block(8, 0, 3, "B", 1),
                });
            return new GameSimulation(level);
        }

        [Test]
        public void Lift_MovesBoxedBlockOutThroughNearestMatchingGate()
        {
            var sim = BoxedIn();
            Assert.IsFalse(ExitThrough(sim, 1, GateSide.Top), "bị vây thì không kéo ra được");

            Assert.IsTrue(sim.TryLiftBlock(1, out var side));
            Assert.AreEqual(GateSide.Top, side);
            Assert.IsNull(sim.Board.Find(1));
            Assert.AreEqual(1, Count(sim, GameEventType.BlockLifted));
            var hole = sim.Dock.Flying.Single();
            Assert.Less(hole.LaunchStart, hole.SlideStart,"hố chờ khối bay qua bàn rồi mới cất cánh");

            Assert.IsTrue(RunUntil(sim, () => sim.Cleared == 2), "hai nhân vật R vào hố");
            Assert.AreEqual(7, sim.Board.Blocks.Count, "các khối B giữ nguyên chỗ");
        }

        [Test]
        public void Lift_ClearsGateAboveOtherBlocks_WithoutMovingThem()
        {
            var sim = new GameSimulation(Level(new[] { "RRBB" }, 1, PictureDisplayMode.FullPicture, 5,
                new List<GateData> { Gate("R", GateSide.Top, 2, 2), Gate("B", GateSide.Bottom, 0) },
                new List<BlockData> { Block(1, 2, 2, "R", 2, 2, 2), Block(2, 2, 0, "B", 2, 2, 1) }));
            Assert.IsFalse(ExitThrough(sim, 1, GateSide.Top));
            sim.ClearEvents();

            Assert.IsTrue(sim.TryLiftBlock(1, out var side));
            Assert.AreEqual(GateSide.Top, side);
            Assert.IsNull(sim.Board.Find(1));
            Assert.AreEqual(2, sim.Board.Find(2).gx);
            Assert.AreEqual(0, sim.Board.Find(2).gy);
            Assert.AreEqual(1, sim.Dock.Flying.Count);
            Assert.AreEqual(1, Count(sim, GameEventType.BlockLifted));
            Assert.AreEqual(1, Count(sim, GameEventType.BlockExited));
            Assert.IsFalse(sim.TryLiftBlock(1, out _));
            Assert.AreEqual(1, Count(sim, GameEventType.BlockLifted));
        }

        [TestCase(4, null)]
        [TestCase(5, BoosterType.Magnet)]
        [TestCase(6, BoosterType.Magnet)]
        [TestCase(7, BoosterType.Lift)]
        [TestCase(9, BoosterType.ExtraSlot)]
        [TestCase(10, BoosterType.Magnet)]
        public void Intro_OffersCurrentUnlockOrMissedIntro_UntilTrialCompletes(int level, BoosterType? expected)
        {
            var keys = System.Enum.GetValues(typeof(BoosterType)).Cast<BoosterType>()
                .SelectMany(t => new[] { "HoleOut.Booster." + t, "HoleOut.BoosterAnnounced." + t }).ToArray();
            var saved = keys.ToDictionary(k => k, k => (exists: PlayerPrefs.HasKey(k), value: PlayerPrefs.GetInt(k)));
            try
            {
                foreach (BoosterType type in System.Enum.GetValues(typeof(BoosterType)))
                {
                    PlayerPrefs.SetInt("HoleOut.BoosterAnnounced." + type, 1);
                    BoosterInventory.Set(type, 0);
                    Assert.IsFalse(BoosterInventory.Announced(type));
                }
                var settings = new List<BoosterSettings>
                {
                    new BoosterSettings(BoosterType.Magnet, 5, 2),
                    new BoosterSettings(BoosterType.Lift, 7, 2),
                    new BoosterSettings(BoosterType.ExtraSlot, 9, 2)
                };
                var controller = new BoosterController(settings, null, null, null, -1);
                controller.Bind(null, null, level);
                Assert.AreEqual(expected, controller.TakeUnlock());
                Assert.AreEqual(expected, controller.TakeUnlock(), "chưa dùng thử thì chưa hoàn tất");
                if (!expected.HasValue) return;
                var s = settings.Single(s => s.type == expected.Value);
                Assert.AreEqual(2, BoosterInventory.Count(s));
                Assert.IsTrue(BoosterInventory.TryConsume(s));
                BoosterInventory.MarkAnnounced(s.type);
                Assert.AreEqual(1, BoosterInventory.Count(s));
                Assert.AreNotEqual(expected, controller.TakeUnlock());
                BoosterInventory.ResetIntro(s.type);
                Assert.IsFalse(BoosterInventory.Announced(s.type));
                Assert.AreEqual(2, BoosterInventory.Count(s));
            }
            finally
            {
                foreach (var k in keys)
                    if (saved[k].exists) PlayerPrefs.SetInt(k, saved[k].value);
                    else PlayerPrefs.DeleteKey(k);
                PlayerPrefs.Save();
            }
        }

        [TestCase(6, BoosterType.Magnet)]
        [TestCase(7, BoosterType.Lift)]
        [TestCase(8, BoosterType.Lift)]
        [TestCase(10, BoosterType.ExtraSlot)]
        [TestCase(11, null)]
        [TestCase(25, null)]
        public void Intro_SkippedPastWindow(int level, BoosterType? expected)
        {
            var keys = System.Enum.GetValues(typeof(BoosterType)).Cast<BoosterType>()
                .SelectMany(t => new[] { "HoleOut.Booster." + t, "HoleOut.BoosterAnnounced." + t }).ToArray();
            var saved = keys.ToDictionary(k => k, k => (exists: PlayerPrefs.HasKey(k), value: PlayerPrefs.GetInt(k)));
            try
            {
                foreach (BoosterType type in System.Enum.GetValues(typeof(BoosterType))) BoosterInventory.ResetIntro(type);
                var settings = new List<BoosterSettings>
                {
                    new BoosterSettings(BoosterType.Magnet, 5, 2),
                    new BoosterSettings(BoosterType.Lift, 7, 2),
                    new BoosterSettings(BoosterType.ExtraSlot, 9, 2)
                };
                var controller = new BoosterController(settings, null, null, null, -1);
                controller.Bind(null, null, level);
                Assert.AreEqual(expected, controller.TakeUnlock(2));
            }
            finally
            {
                foreach (var k in keys)
                    if (saved[k].exists) PlayerPrefs.SetInt(k, saved[k].value);
                    else PlayerPrefs.DeleteKey(k);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void Lift_RefusesMysteryBlock_FullDock_AndMissingGate()
        {
            Assert.IsFalse(BoxedIn(mystery: true).TryLiftBlock(1, out _), "khối bí ẩn chưa lộ màu");

            var noGate = new GameSimulation(Level(new[] { "G" }, 1, PictureDisplayMode.FullPicture, 5,
                new List<GateData> { Gate("R", GateSide.Top, 0) }, new List<BlockData> { Block(1, 2, 2, "G", 1) }));
            Assert.IsFalse(noGate.TryLiftBlock(1, out _), "không có cổng cùng màu");

            var full = BoxedIn(dockSlots: 1);
            Assert.IsTrue(full.TryLiftBlock(1, out _));
            Assert.IsFalse(full.TryLiftBlock(2, out _), "khay đã đầy");
        }

        [Test]
        public void AddSlot_GrowsDockUpToLimit_AndNotWhileDragging()
        {
            var sim = BoxedIn(dockSlots: 2);
            Assert.IsTrue(sim.BeginDrag(2));
            Assert.IsFalse(sim.TryAddSlot(), "đang kéo khối");
            sim.CancelDrag();

            Assert.IsTrue(sim.TryAddSlot());
            Assert.AreEqual(3, sim.Dock.SlotCount);
            Assert.AreEqual(1, Count(sim, GameEventType.SlotAdded));
            Assert.IsTrue(sim.TryAddSlot());
            Assert.AreEqual(Dock.MaxSlotsLimit, sim.Dock.SlotCount);
            Assert.IsFalse(sim.TryAddSlot(), "đã tối đa");
        }

        [Test]
        public void AddSlot_KeepsRunnersHeadingToTheirHole()
        {
            var level = Level(new[] { "RRRR" }, 1, PictureDisplayMode.FullPicture, 3,
                new List<GateData> { Gate("R", GateSide.Top, 0) }, new List<BlockData> { Block(1, 0, 0, "R", 4) });
            var sim = new GameSimulation(level);
            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Top));
            Assert.IsTrue(RunUntil(sim, () => sim.Runners.Count > 0));
            Assert.IsTrue(sim.TryAddSlot());
            var hole = sim.Dock.Docked.Single();
            var slot = sim.Layout.DockSlot(hole.SlotIndex, sim.Dock.SlotCount);
            foreach (var r in sim.Runners)
            {
                Assert.AreEqual(slot.X, r.Target.X, 1e-9);
                Assert.AreEqual(slot.Z, r.Target.Z, 1e-9);
            }
            Assert.IsTrue(RunUntil(sim, () => sim.Status == GameStatus.Won));
        }

        /// <summary>Hàng R phía trên bị hàng B chắn lối; hố R sức chứa <paramref name="capacity"/>.</summary>
        static GameSimulation BlockedRow(string top, int capacity)
        {
            var level = Level(new[] { top, new string('B', top.Length) }, 2, PictureDisplayMode.FullPicture, 5,
                new List<GateData> { Gate("R", GateSide.Top, 0), Gate("B", GateSide.Top, 5) },
                new List<BlockData> { Block(1, 0, 0, "R", capacity), Block(2, 5, 0, "B", top.Length) });
            var sim = new GameSimulation(level);
            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Top));
            Assert.IsTrue(RunUntil(sim, () => sim.Dock.Docked.Count == 1));
            return sim;
        }

        [Test]
        public void Magnet_PullsHiddenSameColorCharactersStraightIntoHole()
        {
            var sim = BlockedRow("RR", 2);
            sim.ClearEvents();
            sim.Step(0.5);
            Assert.AreEqual(0, sim.Runners.Count, "R bị B chắn, không tự ra được");

            Assert.AreEqual(2, sim.TryMagnet(1));
            Assert.AreEqual(1, Count(sim, GameEventType.MagnetPulled));
            Assert.IsTrue(sim.Runners.All(r => r.Lifted && r.Route.Count == 2 && !r.Tripped));
            Assert.IsTrue(RunUntil(sim, () => sim.Dock.Docked.Count == 0), "hố đủ người thì đóng");
            Assert.AreEqual(2, sim.Cleared);
        }

        [Test]
        public void Magnet_FillsLargeHoleAcrossHiddenRows_InBatches()
        {
            var level = Level(new[] { new string('R', 20), new string('R', 20), new string('R', 20),
                    new string('R', 20), new string('B', 20) }, 1, PictureDisplayMode.WindowedScroll, 5,
                new List<GateData> { Gate("R", GateSide.Top, 0), Gate("B", GateSide.Top, 5) },
                new List<BlockData> { Block(1, 0, 0, "R", 80), Block(2, 5, 0, "B", 20) });
            var sim = new GameSimulation(level);
            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Top));
            Assert.IsTrue(RunUntil(sim, () => sim.Dock.Docked.Count == 1));
            Assert.AreEqual(80, sim.TryMagnet(1));
            Assert.IsTrue(sim.IsMagnetActive(1));
            Assert.AreEqual(0, sim.TryMagnet(1), "một lần bấm không tạo thêm lượt hút trùng");
            Assert.Less(sim.Runners.Count, 80, "lượt hút giữ lại những người chưa có làn đáp");
            bool waitedPastThreeSeconds = false;
            for (int i = 0; i < 6000 && sim.IsMagnetActive(1); i++)
            {
                sim.Step(1 / 60.0);
                if (i > 180) waitedPastThreeSeconds = true;
                Assert.LessOrEqual(sim.Runners.Count, GameSimulation.MaxRunnersPerHole);
                Assert.AreEqual(100, sim.Picture.Remaining + sim.Runners.Count + sim.Cleared);
            }
            Assert.IsTrue(waitedPastThreeSeconds, "icon phải ở lại khi lượt hút dài hơn ba giây");
            Assert.IsFalse(sim.IsMagnetActive(1));
            Assert.AreEqual(80, sim.Cleared);
            Assert.AreEqual(20, sim.Picture.Remaining);
            Assert.IsTrue(RunUntil(sim, () => sim.Dock.Docked.Count == 0));
        }

        [Test]
        public void Magnet_ResumesTwoHolesWithoutExceedingGlobalRunnerLimit()
        {
            var level = Level(new[] { new string('R', 80) + new string('G', 80), new string('B', 160) },
                2, PictureDisplayMode.FullPicture, 5,
                new List<GateData> { Gate("R", GateSide.Top, 0), Gate("G", GateSide.Top, 2) },
                new List<BlockData> { Block(1, 0, 0, "R", 80), Block(2, 2, 0, "G", 80) });
            var sim = new GameSimulation(level);
            Assert.IsTrue(ExitThrough(sim, 1, GateSide.Top));
            Assert.IsTrue(ExitThrough(sim, 2, GateSide.Top));
            Assert.IsTrue(RunUntil(sim, () => sim.Dock.Docked.Count == 2));
            Assert.AreEqual(80, sim.TryMagnet(1));
            Assert.AreEqual(80, sim.TryMagnet(2));
            for (int i = 0; i < 6000 && (sim.IsMagnetActive(1) || sim.IsMagnetActive(2)); i++)
            {
                sim.Step(1 / 30.0);
                Assert.LessOrEqual(sim.Runners.Count, GameSimulation.MaxRunnersTotal);
                Assert.IsTrue(sim.Runners.GroupBy(r => r.HoleId).All(g => g.Count() <= GameSimulation.MaxRunnersPerHole));
            }
            Assert.AreEqual(160, sim.Cleared);
            Assert.AreEqual(160, sim.Picture.Remaining);
            Assert.IsFalse(sim.IsMagnetActive(1));
            Assert.IsFalse(sim.IsMagnetActive(2));
        }

        [Test]
        public void Magnet_StopsAtHoleCapacity_AndFailsWithoutRoom()
        {
            var sim = BlockedRow("RRR", 2);
            Assert.AreEqual(2, sim.TryMagnet(1));
            Assert.AreEqual(4, sim.Picture.Remaining, "còn đúng một R và ba B trong tranh");
            Assert.AreEqual(0, sim.TryMagnet(1), "hố không còn chỗ trống");
            Assert.AreEqual(0, sim.TryMagnet(99), "hố không tồn tại");
        }
    }
}
