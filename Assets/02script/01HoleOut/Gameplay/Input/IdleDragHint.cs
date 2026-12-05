using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Gợi ý cho màn đầu: người chơi không chạm bàn quá <c>delay</c> giây thì ngón tay diễn mẫu kéo một khối ra cổng
    /// (không phủ tối, không lời nhắn). Khối ưu tiên theo thứ tự lời giải của màn, chỉ chọn khối ra được cổng ngay từ
    /// vị trí hiện tại; chạm bàn là ẩn và đếm lại.
    /// </summary>
    public sealed class IdleDragHint
    {
        readonly GameHud _hud;
        readonly Camera _camera;
        readonly List<int> _order = new List<int>();
        readonly List<Vector2> _screen = new List<Vector2>();

        GameSimulation _sim;
        bool _enabled, _shown;
        float _delay, _idle;

        public IdleDragHint(GameHud hud, Camera camera)
        {
            _hud = hud;
            _camera = camera;
        }

        public void Begin(bool enabled, float delay, GameSimulation sim, LevelSolution solution)
        {
            End();
            _enabled = enabled;
            _delay = delay;
            _sim = sim;
            _order.Clear();
            if (solution != null && solution.HasSteps)
                foreach (var s in solution.steps)
                    if (s.kind == SolutionStepKind.Exit) _order.Add(s.block);
        }

        /// <param name="interacting">Người chơi đang nhấn hoặc kéo.</param>
        /// <param name="inputOpen">Bàn nhận thao tác (không có cảnh mở màn hay bảng che).</param>
        /// <param name="tutorialActive">Hướng dẫn chính đang dùng lớp HUD.</param>
        public void Tick(bool interacting, bool inputOpen, bool tutorialActive)
        {
            if (!_enabled || _sim == null) return;
            if (tutorialActive) { _idle = 0; _shown = false; return; }
            if (interacting || !inputOpen || _sim.Status != GameStatus.Playing || _sim.Dock.IsFull)
            {
                _idle = 0;
                Hide();
                return;
            }
            _idle += Time.deltaTime;
            if (_idle < _delay) return;

            // Tính lại mỗi frame: bàn có thể đổi khi đợt mới rơi xuống.
            if (!Pick(out var block, out var path, out var door)) { Hide(); return; }
            DragGuide.ScreenPath(_camera, block, path, door, _sim.Board.Gates, _screen, width: _sim.Board.Width, height: _sim.Board.Height);
            _hud.ShowTutorial(null, null, _screen);
            _shown = true;
        }

        public void End()
        {
            Hide();
            _idle = 0;
        }

        void Hide()
        {
            if (!_shown) return;
            _shown = false;
            _hud.HideTutorial();
        }

        bool Pick(out BlockData block, out List<GridPoint> path, out GateSide door)
        {
            foreach (int id in _order)
            {
                var b = _sim.Board.Find(id);
                if (b != null && TryExit(b, out path, out door)) { block = b; return true; }
            }
            foreach (var b in _sim.Board.Blocks)
                if (TryExit(b, out path, out door)) { block = b; return true; }
            block = null; path = null; door = default;
            return false;
        }

        bool TryExit(BlockData b, out List<GridPoint> path, out GateSide door)
        {
            path = null; door = default;
            if (b.mystery || b.Frozen) return false;
            var exit = BoardReach.ExitPath(b, _sim.Board.Blocks, _sim.Board.Gates, width: _sim.Board.Width, height: _sim.Board.Height);
            if (!exit.HasValue) return false;
            path = exit.Value.path;
            door = exit.Value.door;
            return true;
        }
    }
}
