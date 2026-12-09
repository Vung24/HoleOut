using System.Collections.Generic;
using HoleOut.Core;
using Unity.Profiling;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Điều phối trình diễn một màn theo trạng thái mô phỏng, dùng art trong <see cref="VisualsSO"/>.
    /// Màn chơi chia ba nhóm: Picture (khay + tranh), Dock (khay chờ + hố), Board (bàn + khối); mỗi phần có view riêng:
    /// - <see cref="PictureView"/>: ô ngồi, nhân vật đứng chờ, cuộn tranh, cảnh chạy vào;
    /// - <see cref="RunnerView"/>: nhân vật chạy từ tranh và rơi vào hố;
    /// - <see cref="HoleView"/>: khối thoát thành hố, hố bay/đậu/đóng trên khay;
    /// - <see cref="BlockView"/>: khối trên bàn;
    /// - <see cref="DockView"/>: khay chờ và các chỗ.
    /// Pool nhân vật, hố và hiệu ứng giữ qua các màn; view theo màn dựng lại ở mỗi <see cref="Bind"/>.
    /// </summary>
    public sealed class GameView
    {
        const float GroundY = -0.12f;
        const float GroundMeshSize = 10f;
        const float GroundViewportPadding = 0.01f;
        static readonly int GroundColorId = Shader.PropertyToID("_BaseColor");

        readonly Transform _root;
        readonly Transform _ground;
        readonly PictureVisuals _pictureVisuals;
        readonly DockVisuals _dockVisuals;
        readonly BoardVisuals _boardVisuals;
        readonly CharacterPool _characters;
        readonly HoleView _holes;
        readonly HoleEffects _holeEffects;
        // Vật liệu bàn/khay theo theme sáng/tối; theme đang chọn nằm ở Preferences.LightTheme.
        readonly ThemeMaterials _theme;

        // Vùng nhìn thấy trên mặt đất (x, z thế giới), cập nhật khi camera căn lại.
        Rect _viewArea;
        bool _hasViewArea;

        GameSimulation _sim;
        Transform _levelRoot;
        Transform _pictureGroup;
        Transform _dockGroup;
        TrayRig _pictureTray;
        TrayRig _picturePaper;
        // Board sprite dưới tranh theo theme (ThemeArt.pictureBoard); vùng tranh lưu lại để đổi theme giữa màn.
        SpriteRenderer _pictureBoard;
        Rect _pictureRect, _pictureBoardRect, _picturePaperRect;
        readonly ThemePalette _lightTheme;
        readonly VisualsSO _visuals;
        BoardRig _board;
        DockView _dockView;
        PictureView _picture;
        RunnerView _runners;
        BlockView _blocks;
        float _cell = 0.76f;
        float _dockWidthFraction = 0.63f;
        float _boardWidthFraction = 0.83f;

        public void SetDockWidthFraction(float dockWidthFraction, float boardWidthFraction)
        {
            _dockWidthFraction = dockWidthFraction;
            _boardWidthFraction = boardWidthFraction;
        }

        float _dockMinBoardWidth;

        /// <summary>Khay chờ căn theo tranh nhưng không hẹp hơn tỉ lệ này của bề ngang bàn (0 = chỉ căn theo tranh).</summary>
        public void SetDockMinBoardWidth(float fraction) => _dockMinBoardWidth = Mathf.Clamp01(fraction);

        /// <summary>Đang chạy cảnh nhân vật vào tranh; controller khoá thao tác trong lúc này.</summary>
        public bool IntroPlaying => _sim != null && (_picture.IntroPlaying || _blocks.Dropping);
        /// <summary>Khối mới còn đang rơi lên bàn.</summary>
        public bool BlocksDropping => _sim != null && _blocks.Dropping;

        public GameView(Transform root, VisualsSO visuals)
        {
            _root = new GameObject("LevelView").transform;
            _root.SetParent(root, false);
            var palette = new ColorPalette(visuals);
            _pictureVisuals = new PictureVisuals(visuals, palette);
            _dockVisuals = new DockVisuals(visuals, palette);
            _boardVisuals = new BoardVisuals(visuals, palette);
            _characters = new CharacterPool(_root, _pictureVisuals);
            _holeEffects = new HoleEffects(_dockVisuals, _characters.PoolRoot);
            _holes = new HoleView(_dockVisuals, _holeEffects, _characters.PoolRoot);
            _ground = CreateGround(_root, visuals);
            _lightTheme = visuals.lightTheme;
            _visuals = visuals;
            _theme = new ThemeMaterials(visuals.lightTheme);
            Preferences.Changed += OnPreferenceChanged;
        }

        void OnPreferenceChanged(PreferenceKey key)
        {
            if (key == PreferenceKey.LightTheme) ApplyTheme();
        }

        /// <summary>Áp theme đang chọn lên bàn và khay chờ của màn hiện tại (gọi lại được bất cứ lúc nào).</summary>
        void ApplyTheme()
        {
            bool light = Preferences.LightTheme;
            if (_board) _theme.Apply(_board.transform, light);
            if (_dockGroup) _theme.Apply(_dockGroup, light);
            var art = _visuals.Art(light);
            bool board = _pictureBoard && art.pictureBoard;
            if (_pictureBoard) _pictureBoard.gameObject.SetActive(board);
            if (board) LayoutPictureBoard(art);
            if (_picturePaper)
            {
                _picturePaper.gameObject.SetActive(!board);
                if (!board) ApplyPaperTheme(light);
            }
            _dockView?.ApplyArt(art);
        }

        /// <summary>Trải sprite 9-slice của theme quanh tranh; viền thu theo pictureBoardBorderScale và bù góc nghiêng camera.</summary>
        void LayoutPictureBoard(ThemeArt art)
        {
            var m = art.pictureBoardMargin;
            float xMin = _pictureRect.xMin - m.x, xMax = _pictureRect.xMax + m.x;
            float zMin = _pictureRect.yMin - m.z, zMax = _pictureRect.yMax + m.y;
            _pictureBoardRect = Rect.MinMaxRect(xMin, zMin, xMax, zMax);
            float scaleX = Mathf.Max(0.01f, art.pictureBoardBorderScale);
            // Khung nằm phẳng dưới camera nghiêng nên giãn trục Z theo FlatViewStretch để viền dày đều và 4 góc bo tròn trên màn hình.
            float scaleY = scaleX * BoardSpace.FlatViewStretch;
            _pictureBoard.sprite = art.pictureBoard;
            _pictureBoard.color = art.pictureBoardTint;
            _pictureBoard.drawMode = SpriteDrawMode.Sliced;
            _pictureBoard.size = new Vector2((xMax - xMin) / scaleX, (zMax - zMin) / scaleY);
            var t = _pictureBoard.transform;
            t.localPosition = new Vector3((xMin + xMax) / 2, 0.001f, (zMin + zMax) / 2);
            t.localScale = new Vector3(scaleX, scaleY, 1f);
        }

        /// <summary>
        /// Giấy hiện ở cả hai theme với cùng hình khối (bo góc, không gờ) để khay chờ nằm cùng chỗ:
        /// theme sáng tô màu giấy riêng, theme tối giữ vật liệu gốc của khay tranh (nền tranh tối như trước).
        /// </summary>
        void ApplyPaperTheme(bool light)
        {
            _theme.Apply(_picturePaper.transform, light);
            if (!_picturePaper.surfaceLayer || !_picturePaper.surfaceLayer.TryGetComponent<MeshRenderer>(out var surface)) return;
            if (!light) { surface.SetPropertyBlock(null); return; }
            var block = new MaterialPropertyBlock();
            block.SetColor(PaperColorId, _lightTheme.picturePaperColor);
            surface.SetPropertyBlock(block);
        }

        static readonly int PaperColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>Tờ giấy phẳng dưới tranh: dùng lại khay tranh, tắt gờ; màu theo theme (xem <see cref="ApplyPaperTheme"/>).</summary>
        void CreatePicturePaper(Rect picture, float dockTop)
        {
            if (_lightTheme == null || !_lightTheme.picturePaper || !_pictureVisuals.TrayPrefab) return;
            var paper = Object.Instantiate(_pictureVisuals.TrayPrefab, _pictureGroup);
            paper.name = "Paper";
            if (paper.rimLayer) paper.rimLayer.gameObject.SetActive(false);
            if (paper.frameArt) paper.frameArt.gameObject.SetActive(false);
            paper.cornerRadius = _lightTheme.picturePaperCorner;
            paper.borderWidth = _lightTheme.picturePaperEdge;
            // Giấy ôm trọn tranh với lề đều; khay chờ được dời xuống (dockShiftZ) để miệng hố không chạm giấy.
            float margin = _lightTheme.picturePaperMargin;
            float bottom = picture.yMin - margin;
            if (dockTop + _lightTheme.picturePaperDockGap > bottom)
                Debug.LogWarning($"[Dock] Miệng hố lấn lên tranh {dockTop + _lightTheme.picturePaperDockGap - bottom:0.00}: tăng dockShiftZ.");
            paper.SetBounds(picture.xMin - margin, picture.xMax + margin, bottom, picture.yMax + margin);
            _picturePaperRect = Rect.MinMaxRect(picture.xMin - margin, bottom, picture.xMax + margin, picture.yMax + margin);
            _picturePaper = paper;
        }

        static Transform CreateGround(Transform parent, VisualsSO visuals)
        {
            if (!visuals.groundPrefab) return null;
            var renderer = Object.Instantiate(visuals.groundPrefab, parent);
            renderer.name = "Ground";
            var material = renderer.sharedMaterial;
            if (visuals.groundTint != Color.white && material && material.HasProperty(GroundColorId))
            {
                var properties = new MaterialPropertyBlock();
                properties.SetColor(GroundColorId, material.GetColor(GroundColorId) * visuals.groundTint);
                renderer.SetPropertyBlock(properties);
            }
            return renderer.transform;
        }

        public void FitGround(Camera camera)
        {
            // Camera trực giao chỉ nghiêng theo X, nên hai góc đối diện đủ để căn mặt nền.
            var surface = new Plane(Vector3.up, new Vector3(0, GroundY, 0));
            var bottomLeft = camera.ViewportPointToRay(new Vector3(-GroundViewportPadding, -GroundViewportPadding, 0));
            var topRight = camera.ViewportPointToRay(new Vector3(1 + GroundViewportPadding, 1 + GroundViewportPadding, 0));
            if (!surface.Raycast(bottomLeft, out float near) || !surface.Raycast(topRight, out float far)) return;

            var min = bottomLeft.GetPoint(near);
            var max = topRight.GetPoint(far);
            _viewArea = Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.z, max.z), Mathf.Max(min.x, max.x), Mathf.Max(min.z, max.z));
            _hasViewArea = true;
            _picture?.SetViewArea(_viewArea);
            if (!_ground) return;
            _ground.position = new Vector3((min.x + max.x) / 2, GroundY, (min.z + max.z) / 2);
            _ground.localScale = new Vector3((max.x - min.x) / GroundMeshSize, 1, (max.z - min.z) / GroundMeshSize);
        }

        // ───────────── Vòng đời ─────────────

        public void Bind(GameSimulation sim)
        {
            Clear();
            BoardSpace.SetSize(sim.Board.Width, sim.Board.Height);
            _sim = sim;
            _cell = (float)((DefaultBoardLayout)sim.Layout).Cell;
            float footprint = Mathf.Max(0.001f, _characters.SeatedFootprint);
            float agentScale = _cell * 0.92f / footprint;
            // Ô màu thấp để từng hàng còn rõ dưới camera nghiêng.
            float seatedWidth = _cell * _pictureVisuals.CellFill / footprint;
            float seatedHeight = _cell * _pictureVisuals.CellHeight / Mathf.Max(0.001f, _characters.SeatedHeight);
            var seatedScale = new Vector3(seatedWidth, seatedHeight, seatedWidth * _pictureVisuals.CellDepthRatio * (float)DefaultBoardLayout.RowStretch);
            float holeScale = _holes.UnitScale * _dockVisuals.HoleSize * _dockVisuals.HoleFill;

            _levelRoot = new GameObject("Level").transform;
            _levelRoot.SetParent(_root, false);
            _pictureGroup = Group("Picture", _levelRoot);
            var dockGroup = Group("Dock", _levelRoot);
            _dockGroup = dockGroup;
            // Khay chờ giãn chiều sâu theo BoardSpace để bù góc camera; khay và hốc đặt theo tọa độ chưa giãn bên trong nhóm.
            dockGroup.localPosition = BoardSpace.DockPosition;
            dockGroup.localScale = new Vector3(1, 1, BoardSpace.DockStretch);

            // Picture: khay đứng yên, nội dung tranh cuộn trong gốc riêng.
            var picture = PictureTrayBounds();
            var tray = Object.Instantiate(_pictureVisuals.TrayPrefab, _pictureGroup);
            tray.name = "Tray";
            tray.SetBounds(picture.xMin, picture.xMax, picture.yMin, picture.yMax);
            _pictureTray = tray;
            if (!_pictureVisuals.ShowTrayFill)
            {
                tray.rimLayer.gameObject.SetActive(false);
                tray.HideFill();
            }
            var content = Group("Content", _pictureGroup);

            // Dock: khay chờ căn thẳng mép với khung tranh, không hẹp hơn một phần bề ngang bàn (tranh dọc hẹp);
            // DockView còn nới ra khi khay quá hẹp so với số chỗ. Bàn, tranh và khay cùng căn giữa trục X.
            float dockHalf = (BoardSpace.Width * BoardSpace.BoardCell + 2f * BoardRig.Margin) * BoardSpace.Scale * _dockMinBoardWidth / 2f;
            _dockView = new DockView(dockGroup, _dockVisuals, Mathf.Min(picture.xMin, -dockHalf), Mathf.Max(picture.xMax, dockHalf));
            _dockView.Render(sim);
            // Khung tranh kéo xuống bao cả hàng hốc chờ:nhân vật rời tranh đi thẳng xuống hốc trên cùng mặt khay.
            var dockCorners = new List<Vector3>(8);
            _dockView.Tray.CollectAreaCorners(dockCorners);
            float dockBottom = float.MaxValue, dockTop = float.MinValue;
            foreach (var c in dockCorners)
            {
                float z = _pictureGroup.InverseTransformPoint(c).z;
                dockBottom = Mathf.Min(dockBottom, z);
                dockTop = Mathf.Max(dockTop, z);
            }
            // Miệng hố có thể rộng hơn vùng khay: giấy dừng trên cả miệng hố.
            CreatePicturePaper(picture, Mathf.Max(dockTop, _dockView.SocketTop(_pictureGroup)));
            _pictureRect = picture;
            _pictureBoard = FlatSprite.Create(_pictureGroup, "Board");
            // Viền dưới của khung chiếm một dải bên trong mép khung: kéo khung thêm đúng dải đó để hốc/hố không đè lên viền.
            bool rimShown = tray.rimLayer && tray.rimLayer.gameObject.activeSelf;
            dockBottom -= rimShown ? tray.BorderDepth : 0;
            if (dockBottom < picture.yMin) tray.SetBounds(picture.xMin, picture.xMax, dockBottom, picture.yMax);

            // Board: dùng art prefab và bố trí số ô, viền, cổng theo màn.
            _board = Object.Instantiate(_boardVisuals.BoardPrefab, _levelRoot);
            _board.name = "Board";
            _board.SetSize(sim.Board.Width, sim.Board.Height);
            _board.ApplyBlockedCells(sim.Board.BlockedCells);
            ApplyBoardPose();
            _board.ApplyGates(sim.Board.Gates, _boardVisuals.Palette, _boardVisuals.GateLock);

            _holes.Bind(sim, dockGroup, holeScale);
            // Tạo sẵn object dùng trong trận lúc nạp màn (pool giữ qua các màn nên chỉ tạo phần còn thiếu).
            var pic = sim.Picture;
            _characters.Prewarm(_pictureVisuals.AgentPrewarm, pic.Columns * (pic.VisibleRows + 2));
            _holes.Prewarm(Dock.MaxSlotsLimit + 2);
            _holeEffects.Prewarm(2);
            _picture = new PictureView(sim, _pictureVisuals, _characters, content, _cell, agentScale, seatedScale,
                Preferences.EntranceAnimation);
            if (_hasViewArea) _picture.SetViewArea(_viewArea);
            _runners = new RunnerView(sim, _characters, _picture, _holes, _pictureGroup, agentScale, _pictureVisuals.Run);
            _blocks = new BlockView(sim, _boardVisuals, _board);
            ApplyTheme();
        }

        public void Clear()
        {
            _picture?.Clear();
            _runners?.Clear();
            _holes.Clear();
            _holeEffects.Clear();
            _dockView?.Clear();
            if (_levelRoot) DestroyObject(_levelRoot.gameObject);
            _picture = null;
            _runners = null;
            _blocks = null;
            _dockView = null;
            _levelRoot = null;
            _pictureGroup = null;
            _dockGroup = null;
            _pictureTray = null;
            _picturePaper = null;
            _pictureBoard = null;
            _board = null;
            _sim = null;
        }

        public void Dispose()
        {
            Preferences.Changed -= OnPreferenceChanged;
            Clear();
            _theme.Dispose();
            _root.gameObject.SetActive(false);
            DestroyObject(_root.gameObject);
        }

        static void DestroyObject(Object target)
        {
            if (!target) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }

        // ───────────── Lệnh từ controller ─────────────

        /// <summary>Khối vừa thoát qua cổng khi kéo.</summary>
        public void NoteLaunch(BlockData block, DragResult drag)
        {
            if (drag.Exit == null) return;
            float extension = Mathf.Abs((float)(BoardRig.IsHorizontal(drag.Exit.side)
                ? drag.VisualY - drag.Y : drag.VisualX - drag.X));
            var start = BoardSpace.BoardToWorld(drag.VisualX, drag.VisualY, block.w, block.h, BlockView.DragY);
            AddExit(block, drag.Exit.side, start, extension, false);
        }

        /// <summary>Khối được booster nhấc: block.gx/gy đã là vị trí sát cổng, rig còn ở chỗ cũ.</summary>
        public void NoteLift(BlockData block, GateSide side)
        {
            var start = BoardSpace.BoardToWorld(block.gx, block.gy, block.w, block.h, BlockView.DragY);
            AddExit(block, side, start, 0, true);
        }

        /// <summary>Khối còn trên bàn sau khi qua cổng là khối 2 lớp vừa phá vành: chỉ hố vành trượt ra, rig khối giữ lại.</summary>
        void AddExit(BlockData block, GateSide side, Vector3 start, float extension, bool lifted)
        {
            if (_sim.Board.Find(block.id) == block)
                _holes.AddExit(block.LayerHoleId, block, null, side, start, extension, lifted);
            else
                _holes.AddExit(block.id, block, _blocks.Take(block.id), side, start, extension, lifted);
        }

        /// <summary>Đánh dấu mục tiêu booster đang chờ chạm: khối (nhấc) hoặc hố trên khay (nam châm).</summary>
        public void SetBoosterTargeting(bool blocks, bool holes)
        {
            _blocks?.SetTargeting(blocks);
            _holes.SetTargeting(holes);
        }

        /// <summary>Renderer của mục tiêu booster đang chờ chạm: các khối (nhấc) hoặc hố trên khay (nam châm).</summary>
        public void CollectBoosterTargets(List<Renderer> into, bool blocks, bool holes)
        {
            if (blocks) _blocks?.CollectBlocks(into);
            if (holes) _holes.CollectDocked(into);
        }

        /// <summary>Làm nổi khối được hướng dẫn chỉ vào; -1 để tắt.</summary>
        public void SetTutorialFocus(int blockId) => _blocks?.SetFocus(blockId);

        /// <summary>Renderer của khối hướng dẫn và cổng cùng màu.</summary>
        public void CollectTutorialFocus(List<Renderer> into) => _blocks?.CollectFocus(into);

        /// <summary>Renderer của một khối cụ thể (và tùy chọn cổng cùng màu) để làm sáng trên lớp tối.</summary>
        public void CollectBlockFocus(int blockId, bool includeGates, List<Renderer> into) =>
            _blocks?.CollectBlockFocus(blockId, includeGates, into);

        /// <summary>Renderer của một hố và nhóm nhân vật đang chạy về hố đó.</summary>
        public void CollectHoleFocus(int holeId, List<Renderer> into)
        {
            _holes.CollectHole(holeId, into);
            _runners?.CollectForHole(holeId, into);
        }

        /// <summary>Transform của hố trên khay; null nếu không còn rig.</summary>
        public Transform HoleTransform(int holeId) => _holes.TryGet(holeId, out var rig) && rig ? rig.transform : null;

        /// <summary>Điểm treo của booster nam châm phía trên hố; null nếu hố không còn hiện.</summary>
        public Vector3? MagnetPoint(int holeId)
        {
            var hole = HoleTransform(holeId);
            return hole && hole.gameObject.activeInHierarchy && _runners != null ? _runners.MagnetPoint(hole.position) : (Vector3?)null;
        }

        /// <summary>Vị trí thế giới của chỗ khay sẽ được thêm (chỗ cuối khi khay có thêm một chỗ).</summary>
        public Vector3 NextSlotPosition()
        {
            int count = _sim.Dock.SlotCount + 1;
            return BoardSpace.DockToWorld(_sim.Layout.DockSlot(count - 1, count), 0.01f);
        }

        /// <summary>Id hố đã đáp lên khay nằm dưới tia chạm; -1 nếu không trúng.</summary>
        public int HoleAt(Ray ray) => _holes.HoleAt(ray);

        // ───────────── Khung nội dung ─────────────

        /// <summary>Đặt lại vị trí/góc/tỉ lệ của bàn khối từ trạng thái <see cref="BoardSpace"/> hiện hành.</summary>
        public void ApplyBoardPose()
        {
            if (!_board) return;
            _board.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            _board.transform.localScale = Vector3.one;
            BoardSpace.ApplyLean(_board.transform);
        }

        public void CollectPictureCorners(List<Vector3> corners)
        {
            // Tranh không khung (các lớp khay ẩn): đo theo vùng đã đặt cho khay để bố cục không mất mốc.
            if (_pictureTray && !_pictureVisuals.ShowTrayFill)
            {
                corners.Clear();
                _pictureTray.CollectAreaCorners(corners);
            }
            else CollectRendererCorners(_pictureTray ? _pictureTray.transform : null, corners);
            // Khung theme/giấy nằm ngoài khay tranh: tính cả nó để HUD không đè lên viền khung.
            AddPictureBackCorners(corners);
        }

        /// <summary>Vùng khay chờ theo kích thước đặt cho khay, không phụ thuộc lớp hiển thị (khay có thể ẩn nền, chỉ còn hốc).</summary>
        public void CollectDockCorners(List<Vector3> corners)
        {
            corners.Clear();
            if (_dockView?.Tray) _dockView.Tray.CollectAreaCorners(corners);
        }

        /// <summary>Các góc bàn khối kể cả viền và cổng (không tính khối đang rơi), theo hệ của mặt bàn đã dựng nghiêng.</summary>
        /// <summary>Dời khay chờ thêm <paramref name="shiftZ"/> về phía bàn so với chỗ gốc (giữ nguyên độ giãn).</summary>
        public void SetDockCentering(float shiftZ)
        {
            BoardSpace.SetDockCentering(shiftZ);
            if (_dockGroup) _dockGroup.localPosition = BoardSpace.DockPosition;
        }

        /// <summary>
        /// Độ dời khay chờ thêm so với chỗ gốc (đơn vị thế giới theo -Z, cùng chiều <see cref="VisualsSO.dockShiftZ"/>) để hàng hố nằm giữa
        /// mép dưới nền tranh và mép trên bàn khối trên màn hình (camera nghiêng <paramref name="pitch"/> độ).
        /// </summary>
        public float DockCenteringShift(float pitch)
        {
            if (_sim == null || !_board || _dockView == null) return 0f;
            var inv = Quaternion.Inverse(Quaternion.Euler(pitch, 0, 0));
            var corners = new List<Vector3>(16);
            CollectPictureBackCorners(corners);
            ScreenSpan(inv, corners, out float picBottom, out _);
            BoardCorners(corners);
            ScreenSpan(inv, corners, out _, out float boardTop);
            _dockView.CollectSlotCorners(corners);
            ScreenSpan(inv, corners, out float pitBottom, out float pitTop);
            if (corners.Count == 0 || picBottom <= boardTop) return 0f;
            // Dời lên dy thì khe trên hẹp dy, khe dưới rộng dy: hai khe bằng nhau khi dy = (khe trên − khe dưới) / 2.
            float dy = ((picBottom - pitTop) - (pitBottom - boardTop)) / 2f;
            float perZ = (inv * Vector3.forward).y;
            return BoardSpace.DockCentering + (Mathf.Abs(perZ) > 0.001f ? -dy / perZ : 0f);
        }

        /// <summary>
        /// Nền đang hiện dưới tranh: board sprite của theme hoặc tờ giấy, theo vùng đã đặt (bounds của sprite 9-slice
        /// chỉ cập nhật sau khi vẽ nên không đo qua renderer); không có nền thì lấy vùng khay tranh.
        /// </summary>
        void CollectPictureBackCorners(List<Vector3> corners)
        {
            corners.Clear();
            if (!AddPictureBackCorners(corners)) CollectPictureCorners(corners);
        }

        /// <summary>Thêm 4 góc nền đang hiện dưới tranh (board sprite hoặc giấy); trả false nếu không có nền.</summary>
        bool AddPictureBackCorners(List<Vector3> corners)
        {
            bool board = _pictureBoard && _pictureBoard.gameObject.activeSelf;
            bool paper = !board && _picturePaper && _picturePaper.gameObject.activeSelf;
            if (!board && !paper) return false;
            var back = board ? _pictureBoardRect : _picturePaperRect;
            corners.Add(_pictureGroup.TransformPoint(new Vector3(back.xMin, 0, back.yMin)));
            corners.Add(_pictureGroup.TransformPoint(new Vector3(back.xMax, 0, back.yMin)));
            corners.Add(_pictureGroup.TransformPoint(new Vector3(back.xMin, 0, back.yMax)));
            corners.Add(_pictureGroup.TransformPoint(new Vector3(back.xMax, 0, back.yMax)));
            return true;
        }

        static void ScreenSpan(Quaternion inv, List<Vector3> corners, out float min, out float max)
        {
            min = float.MaxValue; max = float.MinValue;
            foreach (var c in corners)
            {
                float y = (inv * c).y;
                min = Mathf.Min(min, y); max = Mathf.Max(max, y);
            }
        }

        public void BoardCorners(List<Vector3> corners)
        {
            corners.Clear();
            if (!_board) return;
            var inv = Quaternion.Inverse(BoardSpace.LeanRotation);
            var root = _board.transform.position;
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (var r in _board.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || (_board.blocksRoot && r.transform.IsChildOf(_board.blocksRoot))) continue;
                var lb = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var flat = inv * (r.transform.TransformPoint(BoxCorner(lb, i)) - root);
                    min = Vector3.Min(min, flat); max = Vector3.Max(max, flat);
                }
            }
            if (min.x > max.x) return;
            for (int i = 0; i < 8; i++)
                corners.Add(root + BoardSpace.LeanRotation * new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z));
        }

        static void CollectRendererCorners(Transform root, List<Vector3> corners)
        {
            corners.Clear();
            if (!root) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                var lb = r.localBounds;
                for (int i = 0; i < 8; i++) corners.Add(r.transform.TransformPoint(BoxCorner(lb, i)));
            }
        }

        /// <summary>Góc thứ <paramref name="i"/> (0–7) của hộp bao cục bộ.</summary>
        static Vector3 BoxCorner(Bounds lb, int i) =>
            lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));

        Rect PictureTrayBounds()
        {
            var (frameMin, frameMax) = _sim.Layout.FrameBounds();
            var c0 = BoardSpace.ToWorld(frameMin);
            var c1 = BoardSpace.ToWorld(frameMax);
            // Camera nhìn chéo: đỉnh ô hàng xa nhô lên che mép trên, nên mép xa chừa thêm đúng chiều cao ô.
            float farExtra = _cell * _pictureVisuals.CellHeight;
            float margin = _pictureVisuals.TrayMargin;
            return Rect.MinMaxRect(Mathf.Min(c0.x, c1.x) - margin, Mathf.Min(c0.z, c1.z) - margin,
                Mathf.Max(c0.x, c1.x) + margin, Mathf.Max(c0.z, c1.z) + margin + farExtra);
        }

        static Transform Group(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        // ───────────── Sự kiện và vẽ mỗi frame ─────────────

        public void ProcessEvents(IReadOnlyList<GameEvent> events)
        {
            if (_sim == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Type)
                {
                    case GameEventType.HoleLaunched: _holes.OnLaunched(e.Id); break;
                    case GameEventType.HoleDocked: _holes.OnDocked(e.Id); _dockView.PlayLand(e.Value, Time.time); PlaySlamFx(e.Id); break;
                    case GameEventType.HoleClosing: _picture.Cheer(_holes.ColorOf(e.Id), Time.time); _holes.OnClosing(e.Id); break;
                    case GameEventType.HoleReleased: PlayCompleteFx(e.Id); _holes.OnReleased(e.Id); break;
                    case GameEventType.RunnerDispatched: FlinchAround(e.Id); _runners.OnDispatched(e.Id); break;
                    case GameEventType.RunnerLanded: _runners.OnLanded(e.Id); PlayCatchFx(e.Value); break;
                    case GameEventType.BlockBlocked: _blocks.PlayDockFull(e.Id); _dockView.PlayFull(Time.time); break;
                    case GameEventType.BlockRevealed: _blocks.PlayReveal(e.Id); break;
                    case GameEventType.BlockPeeled: _blocks.PlayPeel(e.Id); break;
                    case GameEventType.GateLockTicked:
                    case GameEventType.GateUnlocked: _board.SetGateLock(e.Id, e.Value); break;
                }
            }
        }

        /// <summary>Con vừa rời tranh làm các con quanh ô cũ nhún lan ra (chỉ hiển thị).</summary>
        void FlinchAround(int runnerId)
        {
            foreach (var r in _sim.Runners)
                if (r.Id == runnerId) { _picture.Flinch(r.Column, _sim.Picture.Rows - 1 - r.SourceRow, Time.time); return; }
        }

        // Hiệu ứng hố chỉ phản ánh sự kiện; bỏ hai lệnh gọi này không ảnh hưởng trạng thái hố.
        void PlayCompleteFx(int holeId)
        {
            if (_holes.TryGet(holeId, out var rig)) _holeEffects.PlayComplete(rig, _holes.ColorOf(holeId));
        }

        void PlaySlamFx(int holeId)
        {
            if (_holes.TryGet(holeId, out var rig)) _holeEffects.PlaySlam(rig, _holes.ColorOf(holeId), _holes.Scale);
        }

        void PlayCatchFx(int holeId)
        {
            if (_holes.TryGet(holeId, out var rig)) _holeEffects.PlayCatch(rig, _holes.ColorOf(holeId), _holes.Scale);
        }

        public void Render(float time, Quaternion viewRotation)
        {
            if (_sim == null) return;
            using (DockMarker.Auto())
            {
                _dockView.Render(_sim);
                _dockView.RenderWarning(_sim, time);
                _dockView.RenderFullAlert(time);
                _dockView.RenderJammed(_sim.Status == GameStatus.Jammed, time);
            }
            using (BlocksMarker.Auto())
            {
                _blocks.Render(viewRotation);
                _board.RenderGateLocks(viewRotation);
            }
            using (HolesMarker.Auto()) _holes.Render(viewRotation);
            using (PictureMarker.Auto()) _picture.Render(time, _blocks.DraggedColor);
            using (RunnersMarker.Auto()) _runners.Render();
        }

        // Nhãn trong Unity Profiler để đo từng phần của bước vẽ; không tốn gì khi Profiler không ghi.
        static readonly ProfilerMarker DockMarker = new ProfilerMarker("HoleOut.View.Dock");
        static readonly ProfilerMarker BlocksMarker = new ProfilerMarker("HoleOut.View.Blocks");
        static readonly ProfilerMarker HolesMarker = new ProfilerMarker("HoleOut.View.Holes");
        static readonly ProfilerMarker PictureMarker = new ProfilerMarker("HoleOut.View.Picture");
        static readonly ProfilerMarker RunnersMarker = new ProfilerMarker("HoleOut.View.Runners");
    }
}
