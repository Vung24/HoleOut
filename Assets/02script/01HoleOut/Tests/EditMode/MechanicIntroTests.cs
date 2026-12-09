using System;
using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    public class MechanicIntroTests
    {
        [Test]
        public void DetectUnannounced_RespectsPriorityAndSkipsAnnounced()
        {
            var blocks = new List<BlockData>
            {
                new BlockData { id = 1, color = "R", capacity = 4, w = 1, h = 1, mystery = true },
                new BlockData { id = 2, color = "B", capacity = 4, w = 1, h = 2, axis = BlockAxis.Vertical },
                new BlockData { id = 3, color = "G", capacity = 4, w = 1, h = 1, ice = 2 }
            };

            Assert.AreEqual(BlockMechanic.Ice, MechanicIntro.DetectUnannounced(blocks, _ => false));
            Assert.AreEqual(BlockMechanic.Axis, MechanicIntro.DetectUnannounced(blocks, m => m == BlockMechanic.Ice));
            Assert.AreEqual(BlockMechanic.Mystery, MechanicIntro.DetectUnannounced(blocks, m => m != BlockMechanic.Mystery));
            Assert.IsNull(MechanicIntro.DetectUnannounced(blocks, _ => true));
        }

        [Test]
        public void DetectUnannounced_FindsLayeredBlock()
        {
            var blocks = new List<BlockData>
            {
                new BlockData { id = 1, color = "R", capacity = 4, w = 1, h = 1 },
                new BlockData { id = 2, color = "B", capacity = 4, w = 1, h = 2, innerColor = "G", innerCapacity = 3 }
            };

            Assert.AreEqual(BlockMechanic.Layered, MechanicIntro.DetectUnannounced(blocks, _ => false));
            Assert.AreEqual(2, MechanicIntro.PickTargetBlock(blocks, BlockMechanic.Layered).id);
            StringAssert.Contains("exit twice", MechanicIntro.GuideMessage(BlockMechanic.Layered, blocks[1], false));
            Assert.IsNull(MechanicIntro.DetectUnannounced(blocks, _ => true));
        }

        [Test]
        public void PickTargetBlock_PrefersSmallestIceCounter()
        {
            var blocks = new List<BlockData>
            {
                new BlockData { id = 1, color = "R", capacity = 4, w = 1, h = 1, ice = 3 },
                new BlockData { id = 2, color = "B", capacity = 4, w = 1, h = 1, ice = 1 },
                new BlockData { id = 3, color = "G", capacity = 4, w = 1, h = 1, ice = 2 }
            };

            var target = MechanicIntro.PickTargetBlock(blocks, BlockMechanic.Ice);
            Assert.IsNotNull(target);
            Assert.AreEqual(2, target.id);
        }

        [Test]
        public void Persistence_MarksAndResetsPerMechanic()
        {
            var keys = Enum.GetValues(typeof(BlockMechanic)).Cast<BlockMechanic>()
                .Select(m => "HoleOut.MechanicAnnounced." + m).ToArray();
            var saved = keys.ToDictionary(k => k, k => (exists: PlayerPrefs.HasKey(k), value: PlayerPrefs.GetInt(k)));
            try
            {
                MechanicIntro.ResetAll();
                foreach (BlockMechanic m in Enum.GetValues(typeof(BlockMechanic)))
                    Assert.IsFalse(MechanicIntro.Announced(m));

                MechanicIntro.MarkAnnounced(BlockMechanic.Ice);
                Assert.IsTrue(MechanicIntro.Announced(BlockMechanic.Ice));
                Assert.IsFalse(MechanicIntro.Announced(BlockMechanic.Axis));

                MechanicIntro.ResetIntro(BlockMechanic.Ice);
                Assert.IsFalse(MechanicIntro.Announced(BlockMechanic.Ice));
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
        public void Campaign_Level10IsHardWithoutMechanics_AndMechanicsIntroduceByChapter()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            Assert.IsNotNull(campaign);
            Assert.GreaterOrEqual(campaign.levels.Count, 25);

            var lv5 = campaign.levels[4];
            var lv9 = campaign.levels[8];
            var lv10 = campaign.levels[9];
            var lv11 = campaign.levels[10];
            var lv16 = campaign.levels[15];
            var lv21 = campaign.levels[20];
            var lv22 = campaign.levels[21];

            Assert.AreEqual("Khó", lv5.targetTier, "Lv5 là mốc Khó đầu tiên.");
            Assert.Less(lv9.data.dockSlots, Dock.MaxSlotsLimit, "Lv9 cần khay < 4 để mở khóa ExtraSlot.");
            Assert.AreEqual("holeout-test-hard-sunset", lv10.data.levelId);
            Assert.AreEqual("Cực khó", lv10.targetTier, "Lv10 là mốc Cực khó đầu tiên.");
            Assert.IsNull(MechanicIntro.DetectUnannounced(lv10.data.waves[0].blocks, _ => false), "Lv10 chưa có cơ chế khối.");
            Assert.AreEqual(BlockMechanic.Ice, MechanicIntro.DetectUnannounced(lv11.data.waves[0].blocks, _ => false), "Lv11 giới thiệu Băng.");
            Assert.AreEqual(BlockMechanic.Axis, MechanicIntro.DetectUnannounced(lv16.data.waves[0].blocks, _ => false), "Lv16 giới thiệu Khóa trục.");
            Assert.AreEqual(BlockMechanic.Mystery, MechanicIntro.DetectUnannounced(lv21.data.waves[0].blocks, _ => false), "Lv21 giới thiệu Bí ẩn.");
            Assert.IsTrue(lv22.data.waves[0].blocks.Any(b => b.Layered), "Lv22 giới thiệu khối 2 lớp.");
        }

        [Test]
        public void PickGuide_Ice_Level11_PicksDirectExecutableExitAndMatchesMessage()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var lv11 = campaign.levels[10];
            var sim = new GameSimulation(lv11.data, 1);

            var target = MechanicIntro.PickTargetBlock(sim.Board.Blocks, BlockMechanic.Ice);
            Assert.IsNotNull(target);
            Assert.AreEqual(1, target.ice, "Lv11 chọn khối băng nhỏ nhất (1 lớp) để minh họa tan băng bậc thang 1-2-3.");

            var guide = MechanicIntro.PickGuide(BlockMechanic.Ice, target.id, sim.Board, sim.Dock.IsFull, lv11.solution);
            Assert.IsTrue(guide.Valid);
            Assert.IsFalse(guide.IsMoveToClear, "Lv11 phải thoát khối ngay để minh họa phá băng.");
            Assert.IsTrue(guide.Door.HasValue);

            var guided = sim.Board.Find(guide.BlockId);
            var exit = BoardReach.ExitPath(guided, sim.Board.Blocks, sim.Board.Gates, sim.Board.Width, sim.Board.Height, sim.Board.BlockedCells);
            Assert.IsTrue(exit.HasValue, "Khối được hướng dẫn phải thoát được từ trạng thái thực tế.");

            string msg = MechanicIntro.GuideMessage(BlockMechanic.Ice, target, guide.IsMoveToClear);
            StringAssert.Contains("Exit other blocks", msg);
        }

        [Test]
        public void PickGuide_Ice_WhenMoveRequiredFirst_ValidatesPathAndUsesMoveMessage()
        {
            var level = TestLevels.Level(new[] { "RBG" }, 1, PictureDisplayMode.FullPicture, 4,
                new List<GateData>
                {
                    TestLevels.Gate("R", GateSide.Top, 0, 1),
                    TestLevels.Gate("B", GateSide.Top, 2, 1),
                    TestLevels.Gate("G", GateSide.Bottom, 0, 1),
                },
                new List<BlockData>
                {
                    new BlockData { id = 0, gx = 0, gy = 1, w = 1, h = 1, color = "R", capacity = 1 },
                    new BlockData { id = 1, gx = 0, gy = 0, w = 1, h = 1, color = "B", capacity = 1 },
                    new BlockData { id = 2, gx = 2, gy = 1, w = 1, h = 1, color = "G", capacity = 1, ice = 1 },
                });
            level.boardWidth = 4;
            level.boardHeight = 3;
            var built = SolutionBuilder.Build(level, new[] { 0, 1, 2 });
            Assert.IsTrue(built.Success, built.Error);
            Assert.AreEqual(SolutionStepKind.Move, built.Solution.steps[0].kind);

            var sim = new GameSimulation(level, 1);
            var guide = MechanicIntro.PickGuide(BlockMechanic.Ice, 2, sim.Board, sim.Dock.IsFull, built.Solution);
            Assert.IsTrue(guide.Valid);
            Assert.IsTrue(guide.IsMoveToClear);
            Assert.IsFalse(guide.Door.HasValue);
            Assert.AreEqual(1, guide.BlockId);
            StringAssert.Contains("Move this block aside", MechanicIntro.GuideMessage(BlockMechanic.Ice, sim.Board.Find(2), guide.IsMoveToClear));
        }

        [Test]
        public void PickGuide_Axis_WhenBlocked_GuidesRealBlockerInsteadOfStuckAxis()
        {
            var level = TestLevels.Level(new[] { "RB" }, 1, PictureDisplayMode.FullPicture, 4,
                new List<GateData>
                {
                    TestLevels.Gate("R", GateSide.Right, 1, 1),
                    TestLevels.Gate("B", GateSide.Top, 0, 4),
                },
                new List<BlockData>
                {
                    new BlockData { id = 0, gx = 0, gy = 1, w = 2, h = 1, color = "R", capacity = 1, axis = BlockAxis.Horizontal },
                    new BlockData { id = 1, gx = 2, gy = 1, w = 1, h = 1, color = "B", capacity = 1 },
                });
            level.boardWidth = 4;
            level.boardHeight = 3;
            var built = SolutionBuilder.Build(level, new[] { 0, 1 });
            Assert.IsTrue(built.Success, built.Error);

            var sim = new GameSimulation(level, 1);
            var guide = MechanicIntro.PickGuide(BlockMechanic.Axis, 0, sim.Board, sim.Dock.IsFull, built.Solution);
            Assert.IsTrue(guide.Valid);
            Assert.AreEqual(1, guide.BlockId, "Khối trục bị kẹt hai đầu thì phải chỉ dời khối cản.");
            Assert.IsTrue(guide.IsMoveToClear);
            StringAssert.Contains("clear its path", MechanicIntro.GuideMessage(BlockMechanic.Axis, sim.Board.Find(0), guide.IsMoveToClear));
        }

        [Test]
        public void Campaign_Level11IceIntro_ThreeExitsThawStaggeredIceAndPlayContinues()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var lv11 = campaign.levels[10];
            var sim = new GameSimulation(lv11.data, 1);

            var frozenIds = sim.Board.Blocks.Where(b => b.Frozen).OrderBy(b => b.ice).Select(b => (b.id, b.ice)).ToList();
            Assert.AreEqual(3, frozenIds.Count, "Lv11 cần 3 khối băng bậc thang 1-2-3.");
            foreach (var (id, _) in frozenIds)
                Assert.IsFalse(sim.BeginDrag(id), $"Khối băng {id} chưa thể kéo lúc đầu.");

            Assert.AreEqual(SolutionStepKind.Exit, lv11.solution.steps[0].kind);
            Assert.AreEqual(SolutionStepKind.Exit, lv11.solution.steps[1].kind);
            Assert.AreEqual(SolutionStepKind.Exit, lv11.solution.steps[2].kind);

            // Chạy 3 lượt thoát mở đầu để phá sạch chuỗi băng 1-2-3.
            for (int i = 0; i < 3; i++)
            {
                var st = lv11.solution.steps[i];
                var b = sim.Board.Find(st.block);
                Assert.IsNotNull(b);
                foreach (var p in st.path)
                {
                    TestLevels.DragAlong(sim, b.id, (p.x, p.y));
                    // Luật hút cổng: tới ô khớp cổng cùng màu ở cuối đường là khối bay ra luôn.
                    if (sim.Board.Find(b.id) == null) break;
                    Assert.AreEqual(p.x, b.gx, "Khối phải kéo tới đúng cột trong lời giải.");
                    Assert.AreEqual(p.y, b.gy, "Khối phải kéo tới đúng hàng trong lời giải.");
                }
                bool exited = sim.Board.Find(b.id) == null || TestLevels.ExitThrough(sim, b.id, st.door);
                Assert.IsTrue(exited, $"Bước thoát {i} khối {b.id} thất bại.");
            }

            foreach (var (id, _) in frozenIds)
            {
                var b = sim.Board.Find(id);
                if (b == null) continue; // Đã được thoát sau khi tan băng ở bước 2/3.
                Assert.IsFalse(b.Frozen, $"Sau 3 lượt thoát khối băng {id} phải tan.");
                Assert.IsTrue(sim.BeginDrag(id), $"Khối {id} sau khi tan băng phải kéo được.");
                sim.CancelDrag();
            }
        }

        [Test]
        public void Campaign_Level16AxisIntro_SlidesAlongAxisIntoGate()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var lv16 = campaign.levels[15];
            var sim = new GameSimulation(lv16.data, 1);
            var target = MechanicIntro.PickTargetBlock(sim.Board.Blocks, BlockMechanic.Axis);
            Assert.IsNotNull(target);

            var guide = MechanicIntro.PickGuide(BlockMechanic.Axis, target.id, sim.Board, sim.Dock.IsFull, lv16.solution);
            Assert.IsTrue(guide.Valid);
            Assert.AreEqual(target.id, guide.BlockId);
            Assert.IsTrue(guide.Door.HasValue);
            Assert.GreaterOrEqual(guide.Path.Count, 2, "Màn giới thiệu Khóa trục cần trượt ít nhất 2 ô dọc trục vào cổng.");
        }

        [Test]
        public void Campaign_AllMysteryLevels_StayHiddenAtSpawn_AndLevel21RevealsOnFirstExit()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            int mysteryLevels = 0;
            foreach (var level in campaign.levels)
            {
                var initialMystery = level.data.waves[0].blocks.Where(b => b.mystery).Select(b => b.id).ToList();
                if (initialMystery.Count == 0) continue;
                mysteryLevels++;
                var sim = new GameSimulation(level.data, 1);
                foreach (int id in initialMystery)
                    Assert.IsTrue(sim.Board.Find(id).mystery, $"{level.name}: khối bí ẩn {id} bị lộ ngay lúc mở màn.");
            }
            Assert.GreaterOrEqual(mysteryLevels, 3);

            // Lv21 (chỉ số 20) là màn giới thiệu Bí ẩn (p52-mushroom): thoát khối đầu tiên lập tức làm lộ màu khối bí ẩn.
            var lv21 = campaign.levels[20];
            Assert.AreEqual("holeout-p52-mushroom", lv21.data.levelId);
            var s21 = new GameSimulation(lv21.data, 1);
            Assert.AreEqual(BlockMechanic.Mystery, MechanicIntro.DetectUnannounced(s21.Board.Blocks, _ => false));
            var target21 = MechanicIntro.PickTargetBlock(s21.Board.Blocks, BlockMechanic.Mystery);
            Assert.IsNotNull(target21);
            var guide = MechanicIntro.PickGuide(BlockMechanic.Mystery, target21.id, s21.Board, s21.Dock.IsFull, lv21.solution);
            Assert.IsTrue(guide.Valid && guide.Door.HasValue && !guide.IsMoveToClear);
            s21.ClearEvents();
            Assert.IsTrue(TestLevels.ExitThrough(s21, guide.BlockId, guide.Door.Value));
            Assert.IsTrue(s21.Events.Any(e => e.Type == GameEventType.BlockRevealed && e.Id == target21.id),
                "Lv21 thoát khối hướng dẫn đầu phải làm lộ khối bí ẩn ngay.");
        }

        [Test]
        public void Campaign_AllAxisLevels_SlideAtLeastOneCellToExit()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            int axisLevels = 0;
            foreach (var level in campaign.levels)
            {
                var axisBlocks = level.data.waves[0].blocks.Where(b => b.axis != BlockAxis.Free).ToList();
                if (axisBlocks.Count == 0) continue;
                axisLevels++;
                foreach (var b in axisBlocks)
                {
                    var exitStep = level.solution.steps.First(s => s.kind == SolutionStepKind.Exit && s.block == b.id);
                    Assert.GreaterOrEqual(exitStep.path.Count, 1,
                        $"{level.name}: khối khóa trục {b.id} không trượt ô nào dọc trục khi ra cổng.");
                }
            }
            Assert.GreaterOrEqual(axisLevels, 5);
        }

        [Test]
        public void Campaign_LayeredLevels_StartAtLevel22_AndCoverLateChapters()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            int layeredLevels = 0;
            for (int i = 0; i < campaign.levels.Count; i++)
            {
                bool hasLayered = campaign.levels[i].data.waves.Any(w => w.blocks.Any(b => b.Layered));
                if (i < 21) Assert.IsFalse(hasLayered, $"L{i + 1} chưa nên dùng khối 2 lớp trước Lv22.");
                if (hasLayered) layeredLevels++;
            }
            Assert.GreaterOrEqual(layeredLevels, 6);
        }

        [Test]
        public void Campaign_AllLevels_HaveVariedDifficultyAppropriateTimeLimits()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            Assert.GreaterOrEqual(campaign.levels.Count, 40);
            foreach (var level in campaign.levels)
                Assert.That(level.timeLimit, Is.InRange(85f, 300f), $"{level.name} timeLimit ngoài khoảng hợp lý.");

            Assert.AreEqual(300f, campaign.levels[0].timeLimit, "Lv1 cần quỹ 5 phút để làm quen thoải mái.");
            Assert.AreEqual("Khó", campaign.levels[4].targetTier, "Lv5 là mốc Khó đầu tiên.");
            Assert.LessOrEqual(campaign.levels[4].timeLimit, 130f, "Lv5 cần bắt đầu siết thời gian vừa đủ.");
            foreach (int idx in new[] { 9, 19, 34, 39 })
            {
                Assert.AreEqual("Rất khó", campaign.levels[idx].targetTier, $"L{idx + 1} phải là mốc Rất khó.");
                Assert.LessOrEqual(campaign.levels[idx].timeLimit, 130f, $"L{idx + 1} cần siết thời gian căng nhất.");
            }

            int distinct = campaign.levels.Select(l => Mathf.RoundToInt(l.timeLimit)).Distinct().Count();
            Assert.GreaterOrEqual(distinct, 6, "Thời gian giữa các màn cần đa dạng theo độ khó và quy mô màn.");

            // Màn nghỉ ngay sau màn Khó/Cực khó cần quỹ thời gian rộng rãi (cộng đệm +60s) để người chơi xả hơi.
            for (int i = 1; i < campaign.levels.Count; i++)
            {
                string prevTier = campaign.levels[i - 1].targetTier;
                if (prevTier == "Khó" || prevTier == "Rất khó")
                    Assert.GreaterOrEqual(campaign.levels[i].timeLimit, 145f,
                        $"L{i + 1} ({campaign.levels[i].name}) nằm sau màn {prevTier} cần quỹ thời gian thoải mái >= 145s.");
            }

            float easyAvg = campaign.levels.Where(l => l.targetTier == "Dễ").Average(l => l.timeLimit);
            float hardAvg = campaign.levels.Where(l => l.targetTier == "Khó" || l.targetTier == "Rất khó").Average(l => l.timeLimit);
            Assert.Greater(easyAvg, hardAvg, "Màn Dễ (+60s đệm) phải thoáng giờ hơn màn Khó/Rất khó.");
        }
    }
}
