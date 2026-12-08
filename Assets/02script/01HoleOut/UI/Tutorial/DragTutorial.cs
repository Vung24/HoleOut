using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Hướng dẫn kéo khối ở màn có <see cref="LevelSO.tutorialFirstDrag"/>: phủ tối màn hình, chỉ khối và cổng cùng màu sáng,
    /// ngón tay diễn mẫu thao tác kéo khối ra cổng, kèm lời nhắn. Khối ra cổng thì sang bước hai: lớp tối chỉ chừa hố vừa mở
    /// và nhóm nhân vật cùng màu đang chạy về nó, kèm lời nhắn; hố đầy và đóng thì khen một câu rồi kết thúc.
    /// Nước đi lấy từ lời giải đã kiểm tra của màn; màn chưa có lời giải thì chọn khối đầu tiên có cổng cùng màu.
    /// </summary>
    public sealed class DragTutorial
    {
        const string Message = "Drag blocks to the matching gate";
        const string RunnersMessage = "People of the same color run into the hole!";
        const string PraiseMessage = "Perfect!";
        // Bước hai tự tắt sau chừng này giây nếu hố chưa đóng (ví dụ người chơi đã thua).
        const float RunnersTimeout = 12f;

        readonly GameHud _hud;
        readonly Camera _camera;
        readonly List<GridPoint> _path = new List<GridPoint>();
        readonly List<Vector2> _screen = new List<Vector2>();
        readonly List<Renderer> _focus = new List<Renderer>();
        readonly FocusCapture _capture;

        GameSimulation _sim;
        GameView _view;
        int _blockId = -1;
        GateSide? _door;

        /// <param name="focusLayer">Layer trống dùng tạm khi chụp khối/cổng được làm sáng; -1 thì không phủ tối.</param>
        public DragTutorial(GameHud hud, Camera camera, int focusLayer)
        {
            _hud = hud;
            _camera = camera;
            _capture = new FocusCapture(camera, focusLayer);
        }

        // Bước hai: id hố của khối hướng dẫn (-1 khi chưa biết) và thời gian còn lại.
        bool _watching;
        int _holeId = -1;
        float _watchLeft;

        public bool Active => _blockId >= 0 || _watching;

        /// <summary>Bước hai phủ tối cả bàn để xem nhân vật chạy về hố: bàn không nhận kéo khối.</summary>
        public bool BlocksBoard => _watching;

        public void Begin(LevelSO level, GameSimulation sim, GameView view)
        {
            End();
            _sim = sim;
            _view = view;
            if (!level.tutorialFirstDrag || !PickMove(level.solution)) return;
            _view.SetTutorialFocus(_blockId);
        }

        /// <summary>Gọi mỗi frame sau khi mô phỏng chạy, trước khi xoá sự kiện.</summary>
        public void Tick(IReadOnlyList<GameEvent> events, bool inputOpen)
        {
            if (!Active) return;
            if (_watching) { TickRunners(events, inputOpen); return; }
            foreach (var e in events)
                if (e.Type == GameEventType.BlockExited && e.Id == _blockId) { BeginRunners(events); return; }

            var block = _sim.Board.Find(_blockId);
            if (block == null) { End(); return; }
            // Cảnh mở màn hoặc bảng che bàn: tạm ẩn toàn bộ hướng dẫn.
            if (!inputOpen) { _hud.HideTutorial(); return; }
            // Người chơi đang kéo: bỏ lớp tối và ngón tay, chỉ giữ lời nhắn.
            if (_sim.DraggingBlockId >= 0) { _hud.ShowTutorial(Message, null, null); return; }
            _focus.Clear();
            _view.CollectTutorialFocus(_focus);
            _hud.ShowTutorial(Message, _capture.Render(_focus), ScreenPath(block));
        }

        void BeginRunners(IReadOnlyList<GameEvent> events)
        {
            _view.SetTutorialFocus(-1);
            _capture.Release();
            _blockId = -1;
            _path.Clear();
            _watching = true;
            _watchLeft = RunnersTimeout;
            _holeId = -1;
            TickRunners(events, true);
        }

        void TickRunners(IReadOnlyList<GameEvent> events, bool inputOpen)
        {
            foreach (var e in events)
            {
                // Hố mở ra từ khối hướng dẫn là hố đầu tiên phóng lên khay sau khi khối ra cổng.
                if (e.Type == GameEventType.HoleLaunched && _holeId < 0) _holeId = e.Id;
                if (e.Type == GameEventType.HoleClosing && e.Id == _holeId) { End(); _hud.ShowNotice(PraiseMessage); return; }
            }
            _watchLeft -= Time.deltaTime;
            if (_watchLeft <= 0 || _sim.Status != GameStatus.Playing) { End(); return; }
            if (!inputOpen) { _hud.HideTutorial(); return; }
            _focus.Clear();
            if (_holeId >= 0) _view.CollectHoleFocus(_holeId, _focus);
            _hud.ShowTutorial(RunnersMessage, _focus.Count > 0 ? _capture.Render(_focus) : null, null);
        }

        public void End()
        {
            if (_blockId >= 0) _view?.SetTutorialFocus(-1);
            _watching = false;
            _holeId = -1;
            _hud.HideTutorial();
            _capture.Release();
            _blockId = -1;
            _door = null;
            _path.Clear();
        }

        bool PickMove(LevelSolution solution)
        {
            if (solution != null && solution.HasSteps)
            {
                var step = solution.steps[0];
                if (_sim.Board.Find(step.block) != null)
                {
                    _blockId = step.block;
                    _path.AddRange(step.path);
                    _door = step.kind == SolutionStepKind.Exit ? step.door : (GateSide?)null;
                    return true;
                }
            }
            foreach (var b in _sim.Board.Blocks)
            {
                if (b.mystery || b.Frozen) continue;
                foreach (var g in _sim.Board.Gates)
                {
                    if (g.color != b.color || !DragSolver.Fits(b, g)) continue;
                    _blockId = b.id;
                    _door = g.side;
                    return true;
                }
            }
            return false;
        }

        List<Vector2> ScreenPath(BlockData b)
        {
            DragGuide.ScreenPath(_camera, b, _path, _door, _sim.Board.Gates, _screen, width: _sim.Board.Width, height: _sim.Board.Height);
            return _screen;
        }
    }
}
