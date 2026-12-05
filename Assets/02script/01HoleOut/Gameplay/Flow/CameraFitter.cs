using System;
using UnityEngine;
using HoleOut.Core;

namespace HoleOut.Runtime
{
    /// <summary>Thông số bố cục màn chơi chỉnh được qua Inspector (theo tỉ lệ màn hình mục tiêu 9:16).</summary>
    [Serializable]
    public struct ScreenLayoutSettings
    {
        [Range(0.6f, 0.9f), Tooltip("Bề ngang bàn khối theo tỉ lệ màn hình (mặc định 78%, chừa lề vuốt qua cổng).")]
        public float boardWidthFraction;
        [Range(0.6f, 0.9f), Tooltip("Bề ngang tối đa của bàn khi đủ chiều cao (mặc định 80%, chừa ít nhất 10% mỗi bên để vuốt).")]
        public float maxBoardWidthFraction;
        [Range(0.5f, 0.9f), Tooltip("Bề ngang khay chờ theo tỉ lệ màn hình (mặc định ~63%).")]
        public float dockWidthFraction;
        [Range(0.005f, 0.05f), Tooltip("Khe hở giữa HUD, tranh, khay chờ, bàn khối và thanh booster theo tỉ lệ chiều cao màn hình (mặc định ~1,6%).")]
        public float sectionGap;
        [Range(0.01f, 0.08f), Tooltip("Khoảng cách giữa khay chờ và bàn theo bề ngang bàn, giữ ổn định khi đổi tỉ lệ màn hình.")]
        public float dockBoardGap;
        [Range(1, DefaultBoardLayout.FrameColumns), Tooltip("Cạnh tham chiếu của vùng tranh. Tranh ít ô được phóng ô để giữ tỷ lệ bố cục giữa các màn.")]
        public int pictureReferenceCells;

        public static ScreenLayoutSettings Default => new ScreenLayoutSettings
        {
            boardWidthFraction = 0.78f,
            maxBoardWidthFraction = 0.8f,
            dockWidthFraction = 0.63f,
            sectionGap = 0.016f,
            dockBoardGap = 0.04f,
            pictureReferenceCells = 22
        };

        public DefaultBoardLayout CreatePictureLayout(LevelData level)
        {
            int side = Math.Max(1, Math.Max(level.Columns, level.EffectiveVisibleRows));
            float scale = level.pictureScale * Mathf.Max(1f, (float)pictureReferenceCells / side);
            return new DefaultBoardLayout(level.Columns, level.EffectiveVisibleRows, scale);
        }
    }

    /// <summary>
    /// Căn camera trực giao nghiêng cho khung nội dung thật vừa khít vùng màn hình dưới HUD;
    /// căn lại khi đổi cỡ màn hình.
    /// </summary>
    public sealed class CameraFitter
    {
        /// <summary>Khoảng chừa tối thiểu hai bên cho phần trên nếu rộng hơn bàn khối.</summary>
        const float SideMargin = 0.025f;

        readonly Camera _camera;
        readonly GameHud _hud;
        Vector2Int _fittedScreen;
        Rect _fittedSafeArea;
        readonly System.Collections.Generic.List<Vector3> _corners = new System.Collections.Generic.List<Vector3>();

        public CameraFitter(Camera camera, GameHud hud)
        {
            _camera = camera;
            _hud = hud;
        }

        public bool ScreenChanged => Screen.width != _fittedScreen.x || Screen.height != _fittedScreen.y
            || Screen.safeArea != _fittedSafeArea;

        public void Fit(GameView view, float pitch) => Fit(view, pitch, ScreenLayoutSettings.Default);

        public void Fit(GameView view, float pitch, ScreenLayoutSettings settings)
        {
            if (_camera == null || view == null) return;
            _fittedScreen = new Vector2Int(Screen.width, Screen.height);
            _fittedSafeArea = Screen.safeArea;
            _camera.ResetAspect();
            float topBar = _hud != null ? _hud.TopBarFraction() : 0.065f;
            float bottomBar = _hud != null ? _hud.BottomBarFraction() : 0.095f;
            Fit(view, pitch, settings, _camera.aspect, topBar, bottomBar);
        }

        /// <summary>
        /// Hệ số nhân cho cỡ bàn hiện tại để bàn chạm đúng giới hạn bề ngang và cả cụm vừa khít chiều cao:
        /// &lt;1 khi màn dài (dư chiều cao, nhường cho tranh to hơn), &gt;1 khi màn ngắn.
        /// </summary>
        public float FillHeightBoardFactor(GameView view, float pitch, ScreenLayoutSettings settings)
        {
            if (_camera == null || view == null) return 1f;
            _camera.ResetAspect();
            float aspect = Mathf.Max(0.1f, _camera.aspect);
            float topBar = _hud != null ? _hud.TopBarFraction() : 0.065f;
            float bottomBar = _hud != null ? _hud.BottomBarFraction() : 0.095f;
            var inv = Quaternion.Inverse(Quaternion.Euler(pitch, 0, 0));
            BoardSpace.SetZOffset(0f);
            view.ApplyBoardPose();
            ProjectBounds(inv, view.CollectPictureCorners, out _, out _, out _, out float picMaxY);
            ProjectBounds(inv, view.CollectDockCorners, out _, out _, out float dockMinY, out _);
            ProjectBounds(inv, view.BoardCorners, out float bMinX, out float bMaxX, out float bMinY, out float bMaxY);
            float gapFrac = Mathf.Clamp(settings.sectionGap, 0f, 0.08f);
            float avail = Mathf.Max(0.2f, 1f - topBar - bottomBar - 2f * gapFrac);
            float boardW = bMaxX - bMinX, boardH = bMaxY - bMinY, upperH = picMaxY - dockMinY;
            float maxFrac = Mathf.Clamp(settings.maxBoardWidthFraction, 0.5f, 0.96f);
            float boardStack = boardW * Mathf.Clamp(settings.dockBoardGap, 0.01f, 0.08f) + boardH;
            // Cỡ camera theo bề ngang (k·boardW/maxFrac/2a) bằng cỡ theo chiều cao ((upperH + k·boardStack)/2·avail).
            float denom = boardW * avail / (maxFrac * aspect) - boardStack;
            return denom > 0.001f && upperH > 0f ? upperH / denom : float.MaxValue;
        }

        /// <summary>
        /// Căn theo bề ngang, phóng thêm trong giới hạn nếu dư chiều cao; thu nhỏ cả cụm nếu thiếu chỗ.
        /// Giữ khay và bàn gần nhau, chia đều chiều cao dư ở trên và dưới cụm gameplay.
        /// </summary>
        public void Fit(GameView view, float pitch, ScreenLayoutSettings settings, float aspect, float topBarFraction, float bottomBarFraction)
        {
            if (_camera == null || view == null) return;
            _camera.orthographic = true;
            _camera.aspect = Mathf.Max(0.1f, aspect);
            var rot = Quaternion.Euler(pitch, 0, 0);
            var inv = Quaternion.Inverse(rot);

            BoardSpace.SetZOffset(0f);
            view.ApplyBoardPose();

            ProjectBounds(inv, view.CollectPictureCorners, out float picMinX, out float picMaxX, out _, out float picMaxY);
            ProjectBounds(inv, view.CollectDockCorners, out float dockMinX, out float dockMaxX, out float dockMinY, out _);
            ProjectBounds(inv, view.BoardCorners, out float boardMinX, out float boardMaxX, out float boardMinY0, out float boardMaxY0);

            float boardWidthFrac = Mathf.Clamp(settings.boardWidthFraction, 0.5f, 0.98f);
            float gapFrac = Mathf.Clamp(settings.sectionGap, 0f, 0.08f);

            float boardW = boardMaxX - boardMinX;
            float upperW = Mathf.Max(picMaxX - picMinX, dockMaxX - dockMinX);

            float topLimit = 1f - topBarFraction - gapFrac;
            float bottomLimit = bottomBarFraction + gapFrac;
            float availFrac = Mathf.Max(0.2f, topLimit - bottomLimit);
            float upperH = picMaxY - dockMinY;
            float boardH = boardMaxY0 - boardMinY0;
            float dockBoardGap = boardW * Mathf.Clamp(settings.dockBoardGap, 0.01f, 0.08f);
            float contentHeight = upperH + dockBoardGap + boardH;
            float sizeForHeight = contentHeight / (2f * availFrac);
            float maxBoardWidth = Mathf.Clamp(settings.maxBoardWidthFraction, boardWidthFrac, 0.96f);
            float swipeWidth = 2f * (float)(DragSolver.ExitThreshold + 0.1) * BoardSpace.BoardCell * BoardSpace.Scale;
            maxBoardWidth = Mathf.Min(maxBoardWidth, boardW / (boardW + swipeWidth));
            // Căn theo kích thước thật của màn hiện tại để bàn nhỏ tận dụng được phần trống.
            float minCamW = Mathf.Max(boardW / maxBoardWidth, upperW / (1f - 2f * SideMargin));
            float minSizeForWidth = minCamW / (2f * _camera.aspect);
            float size = Mathf.Max(sizeForHeight, minSizeForWidth);
            _camera.orthographicSize = size;

            float minX = Mathf.Min(picMinX, Mathf.Min(dockMinX, boardMinX));
            float maxX = Mathf.Max(picMaxX, Mathf.Max(dockMaxX, boardMaxX));
            float cx = (minX + maxX) * 0.5f;
            float targetBoardMinY = dockMinY - dockBoardGap - boardH;
            float contentCenterY = (picMaxY + targetBoardMinY) * 0.5f;
            float cy = contentCenterY - (topLimit + bottomLimit - 1f) * size;
            float sinPitch = Mathf.Sin(pitch * Mathf.Deg2Rad);
            if (sinPitch > 0.01f)
            {
                BoardSpace.SetZOffset((targetBoardMinY - boardMinY0) / sinPitch);
                view.ApplyBoardPose();
            }

            var camLocal = new Vector3(cx, cy, -40f);
            _camera.transform.SetPositionAndRotation(rot * camLocal, rot);
            view.FitGround(_camera);
        }

        void ProjectBounds(Quaternion inv, Action<System.Collections.Generic.List<Vector3>> collect,
            out float minX, out float maxX, out float minY, out float maxY)
        {
            collect(_corners);
            if (_corners.Count == 0) { minX = maxX = minY = maxY = 0f; return; }
            minX = minY = float.MaxValue;
            maxX = maxY = float.MinValue;
            for (int i = 0; i < _corners.Count; i++)
            {
                var local = inv * _corners[i];
                if (local.x < minX) minX = local.x;
                if (local.x > maxX) maxX = local.x;
                if (local.y < minY) minY = local.y;
                if (local.y > maxY) maxY = local.y;
            }
        }
    }
}
