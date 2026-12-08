using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Đường kéo của ngón tay hướng dẫn (pixel màn hình): tâm khối, các ô trên đường đi rồi ra cổng.</summary>
    public static class DragGuide
    {
        // Điểm cuối của ngón tay nằm ngoài mép bàn, ngay trên cổng (ô).
        const float ExitReach = 0.5f;

        public static void ScreenPath(Camera camera, BlockData b, IReadOnlyList<GridPoint> path, GateSide? door,
            IReadOnlyList<GateData> gates, List<Vector2> into, int width = DragSolver.BoardWidth, int height = DragSolver.BoardHeight)
        {
            into.Clear();
            float x = b.gx, y = b.gy;
            into.Add(Project(camera, x + b.w / 2f, y + b.h / 2f));
            foreach (var p in path)
            {
                x = p.x; y = p.y;
                into.Add(Project(camera, x + b.w / 2f, y + b.h / 2f));
            }
            if (!door.HasValue) return;
            float cx = x + b.w / 2f, cy = y + b.h / 2f;
            switch (door.Value)
            {
                case GateSide.Top: cy = -ExitReach; break;
                case GateSide.Bottom: cy = height + ExitReach; break;
                case GateSide.Left: cx = -ExitReach; break;
                default: cx = width + ExitReach; break;
            }
            // Không có đường đi định sẵn: ngón tay hướng thẳng vào tâm cổng.
            if (path.Count == 0)
                foreach (var g in gates)
                {
                    if (g.side != door.Value || g.color != b.color) continue;
                    float mid = g.start + g.len / 2f;
                    if (g.side == GateSide.Top || g.side == GateSide.Bottom) cx = mid; else cy = mid;
                    break;
                }
            into.Add(Project(camera, cx, cy));
        }

        /// <summary>Tâm khối theo pixel màn hình.</summary>
        public static Vector2 BlockCenter(Camera camera, BlockData b) => Project(camera, b.gx + b.w / 2f, b.gy + b.h / 2f);

        static Vector2 Project(Camera camera, float boardX, float boardY) =>
            camera.WorldToScreenPoint(BoardSpace.BoardToWorld(boardX, boardY, 0, 0, BlockView.DragY));
    }
}
