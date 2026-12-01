using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    public class ScreenLayoutTests
    {
        static LevelData SquareLevel(int side)
        {
            var grid = new string[side];
            for (int i = 0; i < side; i++) grid[i] = new string('R', side);
            return new LevelData
            {
                levelId = "layout-test", grid = grid, visibleRows = side,
                displayMode = PictureDisplayMode.FullPicture, pictureScale = 1f, dockSlots = 3
            };
        }

        struct LayoutRects
        {
            public Rect picture, dock, board;
        }

        static Rect Project(Camera camera, System.Collections.Generic.List<Vector3> corners)
        {
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in corners)
            {
                Vector2 p = camera.WorldToViewportPoint(corner);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static LayoutRects Measure(LevelData level, int height, out LayoutRects fittedAgain)
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>("Assets/07data/HoleOutVisuals.asset");
            var root = new GameObject("LayoutTestRoot");
            var cameraObject = new GameObject("LayoutTestCamera");
            var camera = cameraObject.AddComponent<Camera>();
            var oldStretch = DefaultBoardLayout.RowStretch;
            GameView view = null;
            try
            {
                DefaultBoardLayout.RowStretch = Mathf.Lerp(1f, 1f / Mathf.Sin(45f * Mathf.Deg2Rad), 0.75f);
                BoardSpace.SetLean(27f, 45f, 0.9f);
                var settings = ScreenLayoutSettings.Default;
                var sim = new GameSimulation(level, layout: settings.CreatePictureLayout(level));
                view = new GameView(root.transform, visuals);
                view.SetDockWidthFraction(settings.dockWidthFraction, settings.boardWidthFraction);
                view.Bind(sim);
                var fitter = new CameraFitter(camera, null);
                float scale = Mathf.Sqrt(height / 1920f);
                fitter.Fit(view, 45f, settings, 1080f / height, 125f * scale / height, 192f * scale / height);
                var first = Rects(camera, view);
                fitter.Fit(view, 45f, settings, 1080f / height, 125f * scale / height, 192f * scale / height);
                fittedAgain = Rects(camera, view);
                return first;
            }
            finally
            {
                view?.Dispose();
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(root);
                DefaultBoardLayout.RowStretch = oldStretch;
                BoardSpace.SetLean(0, 0, 1);
            }
        }

        static LayoutRects Rects(Camera camera, GameView view)
        {
            var corners = new System.Collections.Generic.List<Vector3>();
            view.CollectPictureCorners(corners);
            var picture = Project(camera, corners);
            view.CollectDockCorners(corners);
            var dock = Project(camera, corners);
            view.BoardCorners(corners);
            return new LayoutRects { picture = picture, dock = dock, board = Project(camera, corners) };
        }

        [TestCase(15, 1920)]
        [TestCase(22, 1920)]
        [TestCase(25, 1920)]
        [TestCase(15, 2160)]
        [TestCase(22, 2160)]
        [TestCase(25, 2160)]
        [TestCase(15, 2340)]
        [TestCase(22, 2340)]
        [TestCase(25, 2340)]
        [TestCase(22, 2400)]
        public void Layout_KeepsSectionsVisibleAndSeparated(int side, int height)
        {
            var rects = Measure(SquareLevel(side), height, out var again);
            float scale = Mathf.Sqrt(height / 1920f);
            float topGap = 1 - 125f * scale / height - rects.picture.yMax;
            float bottomGap = rects.board.yMin - 192f * scale / height;
            Assert.GreaterOrEqual(topGap, 0.014f);
            Assert.GreaterOrEqual(bottomGap, 0.014f);
            Assert.AreEqual(topGap, bottomGap, 0.002f);
            Assert.Greater(rects.picture.yMin - rects.dock.yMax, 0.01f);
            Assert.That(rects.dock.yMin - rects.board.yMax, Is.InRange(0.015f, 0.041f));
            Assert.That(rects.board.width, Is.InRange(0.80f, 0.945f));
            Assert.That(rects.picture.width, Is.InRange(0.64f, 0.95f));
            Assert.AreEqual(rects.board.yMin, again.board.yMin, 0.0001f, "Fitting twice must not accumulate board movement");
            Assert.AreEqual(rects.picture.width, again.picture.width, 0.0001f);
        }

        [TestCase(2160)]
        [TestCase(2340)]
        [TestCase(2400)]
        public void Layout_ChangingAspectPreservesSpacingWithinGameplay(int height)
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var level = campaign.levels[1].data;
            var standard = Measure(level, 1920, out _);
            var tall = Measure(level, height, out _);
            float standardGap = (standard.dock.yMin - standard.board.yMax) * 1920 / (standard.board.width * 1080);
            float tallGap = (tall.dock.yMin - tall.board.yMax) * height / (tall.board.width * 1080);
            Assert.AreEqual(ScreenLayoutSettings.Default.dockBoardGap, standardGap, 0.0001f);
            Assert.AreEqual(standardGap, tallGap, 0.0001f, "Dock-to-board spacing must scale with the board, regardless of screen height");
            float standardPictureGap = (standard.picture.yMin - standard.dock.yMax) * 1920 / (standard.board.width * 1080);
            float tallPictureGap = (tall.picture.yMin - tall.dock.yMax) * height / (tall.board.width * 1080);
            Assert.AreEqual(standardPictureGap, tallPictureGap, 0.0001f);
        }

        [TestCase(2160)]
        [TestCase(2340)]
        [TestCase(2400)]
        public void Layout_LevelFiveKeepsDockCloseToBoardOnTallScreens(int height)
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var rects = Measure(campaign.levels[4].data, height, out var again);
            Assert.That(rects.dock.yMin - rects.board.yMax, Is.InRange(0.015f, 0.041f));
            float scale = Mathf.Sqrt(height / 1920f);
            Assert.GreaterOrEqual(rects.board.yMin, 192f * scale / height + 0.014f);
            Assert.LessOrEqual(rects.picture.yMax, 1 - 125f * scale / height - 0.014f);
            Assert.AreEqual(rects.board.yMin, again.board.yMin, 0.0001f);
        }

        [TestCase(1920)]
        [TestCase(2340)]
        public void Layout_FirstLevelAndFollowingLevelKeepSimilarBoardAndPictureSizes(int height)
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var first = Measure(campaign.levels[0].data, height, out _);
            var next = Measure(campaign.levels[1].data, height, out _);
            Assert.AreEqual(next.board.width, first.board.width, 0.025f, "Small artwork must not enlarge the board");
            Assert.AreEqual(next.picture.width, first.picture.width, 0.025f);
            Assert.AreEqual(next.dock.yMin, first.dock.yMin, 0.02f);
        }

        [Test]
        public void PictureLayout_PreservesExplicitScaleAndDoesNotEnlargeLargeArtworks()
        {
            var settings = ScreenLayoutSettings.Default;
            var small = SquareLevel(15);
            small.pictureScale = 0.8f;
            Assert.AreEqual(DefaultBoardLayout.FixedCell * 22 / 15 * 0.8f,
                settings.CreatePictureLayout(small).Cell, 0.00001);
            Assert.AreEqual(DefaultBoardLayout.FixedCell,
                settings.CreatePictureLayout(SquareLevel(25)).Cell, 0.00001);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void PictureLayout_OpeningLevelsStillCompleteTheirSavedSolutions(int index)
        {
            var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>("Assets/07data/HoleOutCampaign.asset");
            var level = campaign.levels[index];
            var oldStretch = DefaultBoardLayout.RowStretch;
            try
            {
                DefaultBoardLayout.RowStretch = Mathf.Lerp(1f, 1f / Mathf.Sin(45f * Mathf.Deg2Rad), 0.75f);
                var simulation = new GameSimulation(level.data, level.solution.seed,
                    ScreenLayoutSettings.Default.CreatePictureLayout(level.data));
                var result = SolutionReplayer.Run(simulation, level.solution, 1 / 30.0);
                Assert.IsTrue(result.Success, result.Message);
            }
            finally { DefaultBoardLayout.RowStretch = oldStretch; }
        }

        [Test]
        public void BoosterBackground_UsesSlicedSpriteAndStretchesWithBar()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03prefab/UI/HUD/BoosterBar.prefab");
            var frame = prefab.transform.Find("Frame").GetComponent<UnityEngine.UI.Image>();
            Assert.AreEqual(UnityEngine.UI.Image.Type.Sliced, frame.type);
            Assert.Greater(frame.sprite.border.y + frame.sprite.border.w, 0f);
            var rect = (RectTransform)frame.transform;
            Assert.AreEqual(Vector2.zero, rect.anchorMin);
            Assert.AreEqual(Vector2.one, rect.anchorMax);
            Assert.AreEqual(Vector2.zero, rect.sizeDelta);
        }
    }
}
