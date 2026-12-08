using System.Collections.Generic;
using System.Linq;
using HoleOut.Core;
using HoleOut.Runtime;
using HoleOut.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    public class PictureCoverTests
    {
        static LevelData Sample() => new LevelData
        {
            grid = new[] { "AA", "BB" }, displayMode = PictureDisplayMode.FullPicture, dockSlots = 1,
            gates = new List<GateData> { new GateData { color = "B", side = GateSide.Top, start = 0, len = 1 },
                new GateData { color = "A", side = GateSide.Top, start = 1, len = 1 } },
            waves = new List<WaveData> { new WaveData { blocks = new List<BlockData> {
                new BlockData { id = 1, gx = 0, gy = 0, color = "B", capacity = 2 },
                new BlockData { id = 2, gx = 1, gy = 0, color = "A", capacity = 2 } } } },
            pictureCovers = new List<PictureCoverData> { new PictureCoverData { x = 0, y = 0, width = 2, height = 1, color = "B", required = 2 } }
        };

        [Test] public void CoveredPeopleCannotLeaveOrBeRemoved()
        {
            var p = new Picture(Sample()); p.UpdateExposure();
            Assert.IsTrue(p.IsCovered(0, 1)); Assert.IsFalse(p.CanLeave(0, 1));
            p.Remove(0, 1); Assert.AreEqual(4, p.Remaining);
            p.Remove(0, 0); Assert.AreEqual(1, p.Covers.Remaining(0));
            p.Remove(0, 0); Assert.AreEqual(1, p.Covers.Remaining(0), "Không đếm cùng người hai lần.");
            p.Remove(1, 0); p.UpdateExposure();
            Assert.AreEqual(0, p.Covers.Remaining(0)); Assert.IsTrue(p.CanLeave(0, 1));
        }

        [Test] public void WrongColorDoesNotOpen_CloneDoesNotMutateOriginal()
        {
            var state = new PictureCovers(Sample());
            state.OnRemoved("A"); Assert.AreEqual(2, state.Remaining(0));
            var clone = state.Clone(); clone.OnRemoved("B");
            Assert.AreEqual(2, state.Remaining(0)); Assert.AreEqual(1, clone.Remaining(0));
        }

        [Test] public void DrainAndFullSimulationBothRequireUnlockColorFirst()
        {
            var data = Sample(); var model = new DrainModel(data);
            Assert.AreEqual(DrainStatus.Won, model.Play(new[] { 0, 1 }).Status);
            Assert.AreEqual(DrainStatus.Jammed, model.Play(new[] { 1, 0 }).Status);
            var solution = SolutionBuilder.Build(data, new[] { 1, 2 });
            Assert.IsTrue(solution.Success, solution.Error);
            Assert.IsTrue(SolutionReplayer.Run(data, solution.Solution).Success);
        }

        [Test] public void ValidationRejectsOverlapsAndCircularUnlock()
        {
            var data = Sample(); Assert.IsEmpty(LevelValidator.Validate(data));
            data.pictureCovers[0].color = "A";
            Assert.IsTrue(LevelValidator.Validate(data).Any(e => e.Contains("Không đủ người")));
            data.pictureCovers.Add(data.pictureCovers[0]);
            Assert.IsTrue(LevelValidator.Validate(data).Any(e => e.Contains("chồng")));
        }

        [Test] public void MagnetCannotTakePeopleUnderClosedLid()
        {
            var data = Sample(); data.dockSlots = 2;
            var sim = new GameSimulation(data);
            Assert.IsTrue(TestLevels.ExitThrough(sim, 2, GateSide.Top));
            Assert.IsTrue(TestLevels.RunUntil(sim, () => sim.Dock.Docked.Count > 0));
            Assert.AreEqual(0, sim.TryMagnet(2));
            Assert.AreEqual(4, sim.Picture.Remaining);
            Assert.AreEqual(2, sim.Picture.Covers.Remaining(0));
        }

        [Test] public void Level41AndPrefabAreReadyAndReplayable()
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>(CampaignAsset.Path);
            var level = AssetDatabase.LoadAssetAtPath<LevelSO>(Level41Builder.LevelPath);
            Assert.IsNotNull(level); Assert.AreSame(level, campaign.levels[40]);
            Assert.IsNotEmpty(level.data.pictureCovers); Assert.IsEmpty(LevelValidator.Validate(level.data));
            Assert.IsTrue(level.data.waves.SelectMany(w => w.blocks).All(b => b.capacity <= 150));
            foreach (var check in new[] { (1, 1 / 30.0), (2, 1 / 60.0), (9, 1 / 20.0) })
            { var r = SolutionReplayer.Run(level.data, level.solution, check.Item2, check.Item1); Assert.IsTrue(r.Success, r.ToString()); }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PictureCoverBuilder.PrefabPath);
            Assert.IsNotNull(prefab.GetComponent<PictureCoverRig>());
            Assert.IsTrue(AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsBuilder.VisualsPath).pictureCoverPrefab);
        }

        [Test] public void CoverSettingsChangeSolutionVersion()
        {
            var data = Sample(); int before = LevelImporter.DataVersion(data);
            data.pictureCovers[0].required++;
            Assert.AreNotEqual(before, LevelImporter.DataVersion(data));
        }

        [Test] public void RebuildingNumbersPreservesPictureCover()
        {
            var data = Sample();
            var rebuilt = CapsDesigner.NumbersLevel(data, new List<NumberBlock> {
                new NumberBlock { color = "B", capacity = 2, wave = 0 },
                new NumberBlock { color = "A", capacity = 2, wave = 0 } }, 1);
            var model = new DrainModel(rebuilt);
            Assert.AreEqual(DrainStatus.Jammed, model.Play(new[] { 1, 0 }).Status);
            Assert.AreEqual(DrainStatus.Won, model.Play(new[] { 0, 1 }).Status);
            rebuilt.pictureCovers[0].required = 1;
            Assert.AreEqual(2, data.pictureCovers[0].required);
        }
    }
}
