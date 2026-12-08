using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    public class ScreenLayoutTests
    {
        static LevelData SquareLevel(int side) => PictureLevel(side, side);

        static LevelData PictureLevel(int columns, int rows)
        {
            var grid = new string[rows];
            for (int i = 0; i < rows; i++) grid[i] = new string('R', columns);
            return new LevelData
            {
                levelId = "layout-test", grid = grid, visibleRows = rows,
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
            int oldWidth = BoardSpace.Width, oldHeight = BoardSpace.Height;
            GameView view = null;
            try
            {
                DefaultBoardLayout.RowStretch = Mathf.Lerp(1f, 1f / Mathf.Sin(45f * Mathf.Deg2Rad), 0.75f);
                BoardSpace.SetLean(27f, 45f, 0.9f);
                var settings = ScreenLayoutSettings.Default;
                var sim = new GameSimulation(level, layout: settings.CreatePictureLayout(level));
                view = new GameView(root.transform, visuals);
                view.SetDockWidthFraction(settings.dockWidthFraction, settings.boardWidthFraction);
                view.SetDockMinBoardWidth(settings.dockMinBoardWidth);
                view.Bind(sim);
                var fitter = new CameraFitter(camera, null);
                float scale = Mathf.Sqrt(height / 1920f);
                float aspect = 1080f / height, top = 125f * scale / height, bottom = 192f * scale / height;
                // Như GameController: chia vùng chơi giữa tranh và khay + bàn rồi dựng lại bàn ở cỡ mới.
                BoardSpace.SetLean(27f, 45f, 0.9f * fitter.BoardScaleFactor(view, 45f, settings, aspect, top, bottom));
                view.Bind(sim);
                fitter.Fit(view, 45f, settings, aspect, top, bottom);
                // Fit dời riêng khay sau cùng để hàng hố nằm giữa nền tranh và bàn: lần đo lại phải không còn lệch.
                Assert.AreEqual(BoardSpace.DockCentering, view.DockCenteringShift(45f), 0.001f, "Dock row must sit centered after Fit");
                var first = Rects(camera, view);
                fitter.Fit(view, 45f, settings, aspect, top, bottom);
                fittedAgain = Rects(camera, view);
                return first;
            }
            finally
            {
                view?.Dispose();
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(root);
                DefaultBoardLayout.RowStretch = oldStretch;
                BoardSpace.SetSize(oldWidth, oldHeight);
                BoardSpace.SetLean(0, 0, 1);
            }
        }

        /// <summary>Các vùng bố cục do Fit chia (khay ở chỗ gốc, trước bước căn giữa hàng hố); trả khay về chỗ đã căn sau khi đo.</summary>
        static LayoutRects Rects(Camera camera, GameView view)
        {
            float centering = BoardSpace.DockCentering;
            view.SetDockCentering(0f);
            try { return MeasureRects(camera, view); }
            finally { view.SetDockCentering(centering); }
        }

        static LayoutRects MeasureRects(Camera camera, GameView view)
        {
            var corners = new System.Collections.Generic.List<Vector3>();
            view.CollectPictureCorners(corners);
            var picture = Project(camera, corners);
            view.CollectDockCorners(corners);
            var dock = Project(camera, corners);
            view.BoardCorners(corners);
            return new LayoutRects { picture = picture, dock = dock, board = Project(camera, corners) };
        }

        /// <summary>Phần chiều cao cụm gameplay dành cho tranh (tới mép trên khay chờ).</summary>
        static float PictureShare(LayoutRects r) => (r.picture.yMax - r.dock.yMax) / (r.picture.yMax - r.board.yMin);

        /// <summary>Bàn chạm giới hạn bề ngang thì tranh nhận phần dư; ngược lại tranh giữ đúng phần đặt trong cấu hình.</summary>
        static void AssertPictureShare(LayoutRects r, string message = null)
        {
            float share = ScreenLayoutSettings.Default.pictureHeightFraction;
            bool boardWidthBound = r.board.width > ScreenLayoutSettings.Default.maxBoardWidthFraction - 0.01f;
            bool pictureWidthBound = r.picture.width > 0.94f;
            if (!boardWidthBound && !pictureWidthBound) Assert.AreEqual(share, PictureShare(r), 0.01f, message);
            else if (boardWidthBound) Assert.GreaterOrEqual(PictureShare(r), share - 0.01f, message);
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
            float pictureGapInBoardWidths = (rects.picture.yMin - rects.dock.yMax) * height / (rects.board.width * 1080f);
            Assert.Greater(pictureGapInBoardWidths, 0.02f);
            Assert.That(rects.dock.yMin - rects.board.yMax, Is.InRange(0.015f, 0.041f));
            Assert.That(rects.board.width, Is.InRange(0.55f, 0.885f));
            Assert.GreaterOrEqual(rects.board.xMin, 0.059f, "Board keeps a small margin from the left screen edge");
            Assert.LessOrEqual(rects.board.xMax, 0.941f, "Board keeps a small margin from the right screen edge");
            Assert.That(rects.picture.width, Is.InRange(0.4f, 0.95f));
            AssertPictureShare(rects);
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
            // Khoảng tranh–khay cố định theo tranh (bàn đổi cỡ theo tỉ lệ màn hình) nên đo theo bề ngang tranh.
            float standardPictureGap = (standard.picture.yMin - standard.dock.yMax) * 1920 / (standard.picture.width * 1080);
            float tallPictureGap = (tall.picture.yMin - tall.dock.yMax) * height / (tall.picture.width * 1080);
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
        public void Layout_CompactBoardUsesSpareSpaceAndKeepsSwipeMargins(int height)
        {
            var compact = SquareLevel(22);
            compact.boardWidth = compact.boardHeight = 5;
            var first = Measure(compact, height, out _);
            var next = Measure(SquareLevel(22), height, out _);
            Assert.Greater(first.board.width / 5, next.board.width / 8, "Fewer columns should produce bigger blocks");
            Assert.GreaterOrEqual(first.board.xMin, 0.059f);
            Assert.LessOrEqual(first.board.xMax, 0.941f);
            AssertPictureShare(first);
            Assert.LessOrEqual(first.picture.xMax, 0.976f);
            Assert.GreaterOrEqual(first.picture.xMin, 0.024f);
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

        [TestCase(5, 5)]
        [TestCase(6, 6)]
        [TestCase(8, 8)]
        public void BoardPrefab_ResizesCellsFrameAndPerimeterWithoutChangingAssets(int width, int height)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03prefab/Gameplay/HoleOutBoard.prefab").GetComponent<BoardRig>();
            var board = Object.Instantiate(prefab);
            var originalBase = prefab.baseLayer.sharedMesh;
            var originalBounds = originalBase.bounds;
            try
            {
                Assert.AreEqual(48, prefab.cells.Length);
                Assert.AreEqual(4, prefab.corners.Length);
                board.SetSize(width, height);
                Assert.IsNotNull(board.frameArt);
                Assert.AreEqual(SpriteDrawMode.Sliced, board.frameArt.drawMode);
                Assert.AreEqual(new Vector2(width * BoardSpace.BoardCell + 2 * BoardRig.Margin,
                    height * BoardSpace.BoardCell + 2 * BoardRig.Margin), board.frameArt.size);
                var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>("Assets/07data/HoleOutVisuals.asset");
                board.ApplyGates(new[] { new GateData { color = "R", side = GateSide.Bottom, start = width - 1 } }, new ColorPalette(visuals));
                Assert.AreEqual(2 * (width + height), board.rim.Length);
                Assert.AreEqual(width * height, System.Linq.Enumerable.Count(board.cells, c => c.gameObject.activeSelf));
                Assert.AreEqual(width * BoardSpace.BoardCell + 2 * BoardRig.Margin, board.baseLayer.sharedMesh.bounds.size.x, 0.001f);
                Assert.AreEqual(height * BoardSpace.BoardCell + 2 * BoardRig.Margin, board.baseLayer.sharedMesh.bounds.size.z, 0.001f);
                Assert.AreEqual(-BoardSpace.BoardStartZ - height * BoardSpace.BoardCell, board.corners[3].localPosition.z, 0.001f);
                Assert.AreEqual(originalBounds, originalBase.bounds);
                Assert.AreSame(originalBase, prefab.baseLayer.sharedMesh);
            }
            finally { Object.DestroyImmediate(board.gameObject); }
        }

        [TestCase(5, 5, 1920)]
        [TestCase(6, 6, 2340)]
        [TestCase(8, 8, 1920)]
        [TestCase(8, 8, 2400)]
        public void Layout_SizedBoardsStayInsideGameplayArea(int width, int height, int screenHeight)
        {
            var level = SquareLevel(22);
            level.boardWidth = width;
            level.boardHeight = height;
            var rects = Measure(level, screenHeight, out var again);
            float scale = Mathf.Sqrt(screenHeight / 1920f);
            Assert.GreaterOrEqual(rects.board.xMin, 0.059f);
            Assert.LessOrEqual(rects.board.xMax, 0.941f);
            AssertPictureShare(rects);
            Assert.GreaterOrEqual(rects.board.yMin, 192f * scale / screenHeight + 0.014f);
            Assert.LessOrEqual(rects.picture.yMax, 1 - 125f * scale / screenHeight - 0.014f);
            Assert.Greater(rects.dock.yMin, rects.board.yMax);
            Assert.AreEqual(rects.board, again.board);
        }

        [TestCase(30, 15, 1920)]
        [TestCase(30, 15, 2340)]
        [TestCase(22, 14, 2340)]
        [TestCase(14, 25, 1920)]
        [TestCase(14, 25, 2340)]
        public void Layout_RectangularPicturesFitTheirAreaAndKeepDockWide(int columns, int rows, int height)
        {
            var level = PictureLevel(columns, rows);
            level.boardWidth = 8;
            level.boardHeight = 6;
            var rects = Measure(level, height, out var again);
            float scale = Mathf.Sqrt(height / 1920f);
            Assert.GreaterOrEqual(rects.picture.xMin, 0.024f);
            Assert.LessOrEqual(rects.picture.xMax, 0.976f);
            Assert.LessOrEqual(rects.picture.yMax, 1 - 125f * scale / height - 0.014f);
            Assert.GreaterOrEqual(rects.board.yMin, 192f * scale / height + 0.014f);
            Assert.GreaterOrEqual(rects.board.xMin, 0.059f);
            Assert.LessOrEqual(rects.board.xMax, 0.941f);
            Assert.Greater(rects.dock.yMin, rects.board.yMax);
            Assert.AreEqual(0.5f, rects.picture.center.x, 0.01f, "Picture stays centered");
            Assert.GreaterOrEqual(rects.dock.width, rects.board.width * ScreenLayoutSettings.Default.dockMinBoardWidth * 0.95f,
                "A narrow picture must not shrink the waiting tray far below the board width");
            AssertPictureShare(rects);
            Assert.AreEqual(rects.board, again.board);
        }

        static System.Collections.Generic.IEnumerable<TestCaseData> AllLevelLayouts()
        {
            var guids = AssetDatabase.FindAssets("t:LevelSO", new[] { "Assets/07data/HoleOutLevels", "Assets/07data/HoleOutTestLevels" });
            foreach (var guid in guids)
                foreach (int height in new[] { 1920, 2340, 2400 })
                    yield return new TestCaseData(AssetDatabase.GUIDToAssetPath(guid), height);
        }

        [TestCaseSource(nameof(AllLevelLayouts))]
        public void Layout_EveryLevelFitsHudAndSwipeMargins(string path, int height)
        {
            var level = AssetDatabase.LoadAssetAtPath<LevelSO>(path).data;
            var rects = Measure(level, height, out var again);
            float scale = Mathf.Sqrt(height / 1920f);
            Assert.GreaterOrEqual(rects.board.xMin, 0.059f, path);
            Assert.LessOrEqual(rects.board.xMax, 0.941f, path);
            Assert.GreaterOrEqual(rects.board.yMin, 192f * scale / height + 0.014f, path);
            Assert.LessOrEqual(rects.picture.yMax, 1 - 125f * scale / height - 0.014f, path);
            Assert.GreaterOrEqual(rects.picture.xMin, 0.024f, path);
            Assert.LessOrEqual(rects.picture.xMax, 0.976f, path);
            Assert.Greater(rects.picture.yMin, rects.dock.yMax, path);
            Assert.Greater(rects.dock.yMin, rects.board.yMax, path);
            Assert.AreEqual(rects.board, again.board, path);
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
