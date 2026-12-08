using System;
using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    public enum BlockMechanic { Ice, Axis, Mystery, Layered }

    /// <summary>
    /// Giới thiệu cơ chế khối mới (băng, khóa trục, bí ẩn, 2 lớp): chờ khối rơi xong và bàn mở thao tác thì hiện bảng mở khóa;
    /// bấm Tiếp tục thì icon bay từ bảng về khối cơ chế trên bàn, sau đó phủ tối bàn chơi, làm sáng khối cơ chế
    /// kèm ngón tay hướng dẫn thao tác và làm nổi kết quả khi cơ chế kích hoạt (băng nứt/tan, khối lộ màu, vành vỡ).
    /// Lưu trạng thái đã giới thiệu theo từng cơ chế bằng PlayerPrefs; không biết hay sửa luật chơi.
    /// </summary>
    public sealed class MechanicIntro
    {
        public readonly struct GuideChoice
        {
            public readonly int BlockId;
            public readonly List<GridPoint> Path;
            public readonly GateSide? Door;
            public readonly bool IsMoveToClear;

            public GuideChoice(int blockId, List<GridPoint> path, GateSide? door, bool isMoveToClear)
            {
                BlockId = blockId;
                Path = path;
                Door = door;
                IsMoveToClear = isMoveToClear;
            }

            public bool Valid => BlockId >= 0 && (Door.HasValue || (Path != null && Path.Count > 0));
        }

        enum Step { None, WaitingBoard, Popup, Guide, WatchResult }

        const int IntroVersion = 1;
        const float WatchDuration = 2.0f;

        readonly GameHud _hud;
        readonly Camera _camera;
        readonly FocusCapture _capture;
        readonly List<Renderer> _focus = new List<Renderer>();
        readonly List<Vector2> _screen = new List<Vector2>();
        readonly List<GridPoint> _path = new List<GridPoint>();

        GameSimulation _sim;
        GameView _view;
        LevelSolution _solution;
        Step _step;
        BlockMechanic _mechanic;
        int _targetId = -1;
        int _guideBlockId = -1;
        GateSide? _guideDoor;
        bool _guideMoveToClear;
        bool _wasDragging;
        int _watchBlockId = -1;
        string _watchMessage;
        float _watchLeft;
        bool _overlayShown;
        bool _focusSet;

        /// <param name="focusLayer">Layer trống dùng tạm khi chụp khối được làm sáng; -1 thì không phủ tối.</param>
        public MechanicIntro(GameHud hud, Camera camera, int focusLayer)
        {
            _hud = hud;
            _camera = camera;
            _capture = new FocusCapture(camera, focusLayer);
        }

        public bool Active => _step != Step.None;

        // ───────────── Lưu trạng thái đã giới thiệu ─────────────

        static string AnnouncedKey(BlockMechanic mechanic) => "HoleOut.MechanicAnnounced." + mechanic;

        public static bool Announced(BlockMechanic mechanic) => PlayerPrefs.GetInt(AnnouncedKey(mechanic), 0) >= IntroVersion;

        public static void MarkAnnounced(BlockMechanic mechanic)
        {
            PlayerPrefs.SetInt(AnnouncedKey(mechanic), IntroVersion);
            PlayerPrefs.Save();
        }

        public static void ResetIntro(BlockMechanic mechanic)
        {
            PlayerPrefs.DeleteKey(AnnouncedKey(mechanic));
            PlayerPrefs.Save();
        }

        public static void ResetAll()
        {
            foreach (BlockMechanic mechanic in Enum.GetValues(typeof(BlockMechanic)))
                PlayerPrefs.DeleteKey(AnnouncedKey(mechanic));
            PlayerPrefs.Save();
        }

        // ───────────── Phát hiện cơ chế trên bàn ─────────────

        /// <summary>Cơ chế mới đầu tiên hiện đang có mặt trên bàn chơi (ưu tiên Băng → Khóa trục → 2 lớp → Bí ẩn); null nếu không có.</summary>
        public static BlockMechanic? DetectUnannounced(IReadOnlyList<BlockData> blocks, Func<BlockMechanic, bool> isAnnounced = null)
        {
            if (blocks == null || blocks.Count == 0) return null;
            isAnnounced ??= Announced;
            bool hasIce = false, hasAxis = false, hasMystery = false, hasLayered = false;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (b.Frozen) hasIce = true;
                if (b.axis != BlockAxis.Free) hasAxis = true;
                if (b.mystery) hasMystery = true;
                if (b.Layered) hasLayered = true;
            }
            if (hasIce && !isAnnounced(BlockMechanic.Ice)) return BlockMechanic.Ice;
            if (hasAxis && !isAnnounced(BlockMechanic.Axis)) return BlockMechanic.Axis;
            if (hasLayered && !isAnnounced(BlockMechanic.Layered)) return BlockMechanic.Layered;
            if (hasMystery && !isAnnounced(BlockMechanic.Mystery)) return BlockMechanic.Mystery;
            return null;
        }

        /// <summary>Chọn khối đại diện trên bàn cho cơ chế <paramref name="mechanic"/> để làm nổi trong hướng dẫn.</summary>
        public static BlockData PickTargetBlock(IReadOnlyList<BlockData> blocks, BlockMechanic mechanic, BlockBoard board = null)
        {
            if (blocks == null) return null;
            BlockData best = null;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                switch (mechanic)
                {
                    case BlockMechanic.Ice:
                        if (!b.Frozen) continue;
                        if (best == null || b.ice < best.ice) best = b;
                        break;
                    case BlockMechanic.Axis:
                        if (b.axis == BlockAxis.Free) continue;
                        // Ưu tiên khối khóa trục ra cổng được ngay để phần giới thiệu trượt đúng khối có mũi tên.
                        if (board == null || BoardReach.ExitPath(b, board.Blocks, board.Gates,
                                width: board.Width, height: board.Height, blocked: board.BlockedCells).HasValue)
                            return b;
                        if (best == null) best = b;
                        break;
                    case BlockMechanic.Mystery:
                        if (b.mystery) return b;
                        break;
                    case BlockMechanic.Layered:
                        if (b.Layered) return b;
                        break;
                }
            }
            return best;
        }

        // ───────────── Vòng đời trình diễn ─────────────

        /// <param name="due">Cơ chế còn được giới thiệu ở màn này (null = mọi cơ chế); cơ chế không còn hợp thì bỏ qua, không đánh dấu đã xem.</param>
        public void Begin(GameSimulation sim, GameView view, LevelSolution solution, Func<BlockMechanic, bool> due = null)
        {
            End();
            _sim = sim;
            _view = view;
            _solution = solution;
            if (sim == null || view == null || !_hud) return;

            var mechanic = DetectUnannounced(sim.Board.Blocks, m => Announced(m) || (due != null && !due(m)));
            if (!mechanic.HasValue) return;
            var target = PickTargetBlock(sim.Board.Blocks, mechanic.Value, sim.Board);
            if (target == null) return;

            _mechanic = mechanic.Value;
            _targetId = target.id;
            _step = Step.WaitingBoard;
        }

        /// <summary>Gọi mỗi frame sau khi mô phỏng chạy, trước khi xóa sự kiện.</summary>
        public void Tick(IReadOnlyList<GameEvent> events, bool inputOpen, bool blocksDropping)
        {
            if (_step == Step.None || _step == Step.Popup) return;
            if (_sim == null || _sim.Status != GameStatus.Playing) { End(); return; }

            // Đợi đợt khối rơi xong và bàn mở thao tác để icon bay đúng chỗ khối và đường chỉ tay khớp vị trí thực tế.
            if (_step == Step.WaitingBoard)
            {
                if (!inputOpen || blocksDropping || _sim.DraggingBlockId >= 0) return;
                if (_sim.Board.Find(_targetId) == null) { End(); return; }
                ShowPopup();
                return;
            }

            if (_step == Step.WatchResult)
            {
                TickWatch(inputOpen);
                return;
            }

            if (HandleGuideEvents(events, inputOpen)) return;

            var target = _sim.Board.Find(_targetId);
            if (target == null) { MarkAnnounced(_mechanic); End(); return; }

            if (!inputOpen) { HideOverlay(); return; }

            // Người chơi đang kéo: bỏ lớp tối và ngón tay, chỉ giữ lời nhắn (giống DragTutorial).
            if (_sim.DraggingBlockId >= 0)
            {
                _wasDragging = true;
                ClearFocus();
                _hud.ShowTutorial(GuideMessage(_mechanic, target, _guideMoveToClear), null, null);
                _overlayShown = true;
                return;
            }

            if (_wasDragging || _guideBlockId < 0 || _sim.Board.Find(_guideBlockId) == null)
            {
                _wasDragging = false;
                RefreshGuide();
            }

            _focus.Clear();
            bool targetShowsGate = (_mechanic == BlockMechanic.Axis || _mechanic == BlockMechanic.Layered)
                && _guideBlockId == _targetId && _guideDoor.HasValue;
            _view.CollectBlockFocus(_targetId, targetShowsGate, _focus);
            if (_guideBlockId >= 0 && _guideBlockId != _targetId)
                _view.CollectBlockFocus(_guideBlockId, _guideDoor.HasValue, _focus);

            SetFocus(_guideBlockId >= 0 ? _guideBlockId : _targetId);

            var guideBlock = _guideBlockId >= 0 ? _sim.Board.Find(_guideBlockId) : null;
            if (guideBlock != null && (_guideDoor.HasValue || _path.Count > 0))
                DragGuide.ScreenPath(_camera, guideBlock, _path, _guideDoor, _sim.Board.Gates, _screen,
                    width: _sim.Board.Width, height: _sim.Board.Height);
            else
                _screen.Clear();

            _hud.ShowTutorial(GuideMessage(_mechanic, target, _guideMoveToClear),
                _focus.Count > 0 ? _capture.Render(_focus) : null,
                _screen.Count >= 2 ? _screen : null);
            _overlayShown = true;
        }

        void ShowPopup()
        {
            var sim = _sim;
            _step = Step.Popup;
            _hud.ShowMechanicUnlocked(_mechanic, TargetScreenPoint, () =>
            {
                if (_sim != sim || _step != Step.Popup) return;
                RefreshGuide();
                _step = Step.Guide;
            });
        }

        Vector2? TargetScreenPoint()
        {
            var b = _sim?.Board.Find(_targetId);
            return b != null && _camera ? DragGuide.BlockCenter(_camera, b) : (Vector2?)null;
        }

        /// <summary>Dọn lớp phủ và tài nguyên chụp khi kết thúc hướng dẫn hoặc đổi màn.</summary>
        public void End()
        {
            HideOverlay();
            _capture.Release();
            _step = Step.None;
            _targetId = -1;
            _guideBlockId = -1;
            _guideDoor = null;
            _guideMoveToClear = false;
            _wasDragging = false;
            _watchBlockId = -1;
            _watchMessage = null;
            _watchLeft = 0;
            _path.Clear();
            _screen.Clear();
            _focus.Clear();
        }

        bool HandleGuideEvents(IReadOnlyList<GameEvent> events, bool inputOpen)
        {
            if (events == null || events.Count == 0) return false;
            bool needRefresh = false, exited = false;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (_mechanic == BlockMechanic.Ice &&
                    (e.Type == GameEventType.BlockIceCracked || e.Type == GameEventType.BlockThawed))
                {
                    MarkAnnounced(BlockMechanic.Ice);
                    _watchBlockId = _sim.Board.Find(e.Id) != null ? e.Id : _targetId;
                    _watchMessage = e.Type == GameEventType.BlockThawed
                        ? "Ice melted! Now you can slide it!"
                        : $"Ice cracked! Exit {e.Value} more to melt it!";
                    _watchLeft = WatchDuration;
                    _step = Step.WatchResult;
                    TickWatch(inputOpen);
                    return true;
                }
                if (_mechanic == BlockMechanic.Axis &&
                    (e.Type == GameEventType.BlockMoved || e.Type == GameEventType.BlockExited) && e.Id == _targetId)
                {
                    MarkAnnounced(BlockMechanic.Axis);
                    End();
                    return true;
                }
                if (_mechanic == BlockMechanic.Layered && e.Type == GameEventType.BlockPeeled)
                {
                    MarkAnnounced(BlockMechanic.Layered);
                    _watchBlockId = e.Id;
                    _watchMessage = "Outer layer gone!\nNow take the inner block out!";
                    _watchLeft = WatchDuration;
                    _step = Step.WatchResult;
                    TickWatch(inputOpen);
                    return true;
                }
                if (_mechanic == BlockMechanic.Mystery && e.Type == GameEventType.BlockRevealed)
                {
                    MarkAnnounced(BlockMechanic.Mystery);
                    _watchBlockId = e.Id;
                    _watchMessage = "Color revealed!";
                    _watchLeft = WatchDuration;
                    _step = Step.WatchResult;
                    TickWatch(inputOpen);
                    return true;
                }
                if (e.Type == GameEventType.BlockMoved || e.Type == GameEventType.HoleReleased) needRefresh = true;
                else if (e.Type == GameEventType.BlockExited) exited = true;
            }

            // Không để lớp hướng dẫn giữ lâu nếu người chơi đã thoát khối khác (Axis/Mystery cần nhiều bước).
            if (exited && (_mechanic == BlockMechanic.Axis || _mechanic == BlockMechanic.Mystery))
            {
                MarkAnnounced(_mechanic);
                End();
                return true;
            }
            if (needRefresh && _sim.DraggingBlockId < 0) RefreshGuide();
            return false;
        }

        void TickWatch(bool inputOpen)
        {
            _watchLeft -= Time.deltaTime;
            if (_watchLeft <= 0 || _sim.DraggingBlockId >= 0 || _sim.Board.Find(_watchBlockId) == null)
            {
                End();
                return;
            }
            if (!inputOpen) { HideOverlay(); return; }

            SetFocus(_watchBlockId);
            _focus.Clear();
            _view.CollectBlockFocus(_watchBlockId, false, _focus);
            _hud.ShowTutorial(_watchMessage, _focus.Count > 0 ? _capture.Render(_focus) : null, null);
            _overlayShown = true;
        }

        void RefreshGuide()
        {
            _guideBlockId = -1;
            _guideDoor = null;
            _guideMoveToClear = false;
            _path.Clear();

            var choice = PickGuide(_mechanic, _targetId, _sim.Board, _sim.Dock.IsFull, _solution);
            if (!choice.Valid) return;
            _guideBlockId = choice.BlockId;
            if (choice.Path != null) _path.AddRange(choice.Path);
            _guideDoor = choice.Door;
            _guideMoveToClear = choice.IsMoveToClear;
        }

        /// <summary>
        /// Chọn một thao tác kéo thật sự thực hiện được từ trạng thái bàn hiện tại để ngón tay minh họa.
        /// Không chọn đường kéo bị chặn hay khối không di chuyển được.
        /// </summary>
        public static GuideChoice PickGuide(BlockMechanic mechanic, int targetId, BlockBoard board, bool dockFull, LevelSolution solution)
        {
            if (board == null) return new GuideChoice(-1, null, null, false);

            if (mechanic == BlockMechanic.Axis || mechanic == BlockMechanic.Layered)
            {
                var target = board.Find(targetId);
                if (target != null && !target.Frozen && !target.mystery)
                {
                    if (!dockFull)
                    {
                        var exit = BoardReach.ExitPath(target, board.Blocks, board.Gates,
                            width: board.Width, height: board.Height, blocked: board.BlockedCells);
                        if (exit.HasValue)
                            return new GuideChoice(target.id, exit.Value.path, exit.Value.door, isMoveToClear: false);
                    }
                    // Khối khóa trục không thoát được ngay: trượt dọc theo trục cho phép tới ô trống xa nhất liền kề.
                    var slide = mechanic == BlockMechanic.Axis ? FindAxisSlide(target, board) : null;
                    if (slide != null)
                        return new GuideChoice(target.id, slide, null, isMoveToClear: false);
                }
                // Khối cơ chế đang bị chặn: hướng dẫn dời/thoát khối cản theo lời giải thực tế.
                var blocker = PickSolutionOrFallback(board, dockFull, solution);
                if (blocker.Valid)
                    return new GuideChoice(blocker.BlockId, blocker.Path, blocker.Door, isMoveToClear: true);
                return new GuideChoice(-1, null, null, false);
            }

            return PickSolutionOrFallback(board, dockFull, solution);
        }

        static GuideChoice PickSolutionOrFallback(BlockBoard board, bool dockFull, LevelSolution solution)
        {
            if (solution != null && solution.HasSteps)
            {
                for (int i = 0; i < solution.steps.Count; i++)
                {
                    var step = solution.steps[i];
                    var b = board.Find(step.block);
                    if (b == null || b.Frozen || b.mystery) continue;
                    if (step.kind == SolutionStepKind.Exit)
                    {
                        if (dockFull) continue;
                        var exit = BoardReach.ExitPath(b, board.Blocks, board.Gates,
                            width: board.Width, height: board.Height, blocked: board.BlockedCells);
                        if (!exit.HasValue) continue;
                        return new GuideChoice(b.id, exit.Value.path, exit.Value.door, isMoveToClear: false);
                    }
                    var movePath = CollectValidMovePath(b, solution.steps, i, board);
                    if (movePath != null)
                        return new GuideChoice(b.id, movePath, null, isMoveToClear: true);
                }
            }

            // Dự phòng: bất kỳ khối nào thoát được cổng ngay lúc này.
            if (!dockFull)
            {
                for (int i = 0; i < board.Blocks.Count; i++)
                {
                    var b = board.Blocks[i];
                    if (b.Frozen || b.mystery) continue;
                    var exit = BoardReach.ExitPath(b, board.Blocks, board.Gates,
                        width: board.Width, height: board.Height, blocked: board.BlockedCells);
                    if (exit.HasValue)
                        return new GuideChoice(b.id, exit.Value.path, exit.Value.door, isMoveToClear: false);
                }
            }

            // Dự phòng cuối: một khối thường có thể dịch 1 ô để mở đường.
            int[] dx = { 0, 1, 0, -1 }, dy = { -1, 0, 1, 0 };
            for (int i = 0; i < board.Blocks.Count; i++)
            {
                var b = board.Blocks[i];
                if (b.Frozen || b.mystery) continue;
                for (int d = 0; d < 4; d++)
                {
                    if (!b.MovesAlong(dx[d], dy[d])) continue;
                    int nx = b.gx + dx[d], ny = b.gy + dy[d];
                    if (DragSolver.Free(b, nx, ny, board.Blocks, width: board.Width, height: board.Height, blocked: board.BlockedCells))
                        return new GuideChoice(b.id, new List<GridPoint> { new GridPoint(nx, ny) }, null, isMoveToClear: true);
                }
            }
            return new GuideChoice(-1, null, null, false);
        }

        static List<GridPoint> CollectValidMovePath(BlockData b, IReadOnlyList<SolutionStep> steps, int startIndex, BlockBoard board)
        {
            var first = steps[startIndex];
            if (first.path == null || first.path.Count == 0) return null;
            var result = new List<GridPoint>();
            int cx = b.gx, cy = b.gy;
            for (int idx = startIndex; idx < steps.Count; idx++)
            {
                var st = steps[idx];
                if (st.kind != SolutionStepKind.Move || st.block != b.id || st.path == null || st.path.Count == 0) break;
                for (int j = 0; j < st.path.Count; j++)
                {
                    var p = st.path[j];
                    int sdx = p.x - cx, sdy = p.y - cy;
                    if (Math.Abs(sdx) + Math.Abs(sdy) != 1 || !b.MovesAlong(sdx, sdy) ||
                        !DragSolver.Free(b, p.x, p.y, board.Blocks, width: board.Width, height: board.Height, blocked: board.BlockedCells))
                    {
                        return result.Count > 0 && (cx != b.gx || cy != b.gy) ? result : null;
                    }
                    result.Add(p);
                    cx = p.x; cy = p.y;
                }
            }
            return result.Count > 0 && (cx != b.gx || cy != b.gy) ? result : null;
        }

        static List<GridPoint> FindAxisSlide(BlockData target, BlockBoard board)
        {
            int dx = target.axis == BlockAxis.Horizontal ? 1 : 0;
            int dy = target.axis == BlockAxis.Vertical ? 1 : 0;
            List<GridPoint> best = null;
            foreach (int sign in new[] { 1, -1 })
            {
                var path = new List<GridPoint>();
                int nx = target.gx + dx * sign, ny = target.gy + dy * sign;
                while (DragSolver.Free(target, nx, ny, board.Blocks, width: board.Width, height: board.Height, blocked: board.BlockedCells))
                {
                    path.Add(new GridPoint(nx, ny));
                    nx += dx * sign;
                    ny += dy * sign;
                }
                if (path.Count > 0 && (best == null || path.Count > best.Count)) best = path;
            }
            return best;
        }

        public static string GuideMessage(BlockMechanic mechanic, BlockData target, bool isMoveToClear)
        {
            switch (mechanic)
            {
                case BlockMechanic.Ice:
                    return isMoveToClear
                        ? "Frozen blocks can't move.\nMove this block aside to clear a path!"
                        : "Frozen blocks can't move.\nExit other blocks to break the ice!";
                case BlockMechanic.Axis:
                    bool horizontal = target != null && target.axis == BlockAxis.Horizontal;
                    if (isMoveToClear)
                        return horizontal
                            ? "Arrow blocks only slide left and right.\nMove this block aside to clear its path!"
                            : "Arrow blocks only slide up and down.\nMove this block aside to clear its path!";
                    return horizontal
                        ? "Arrow blocks only slide left and right!"
                        : "Arrow blocks only slide up and down!";
                case BlockMechanic.Layered:
                    return isMoveToClear
                        ? "Layered blocks exit twice.\nMove this block aside to clear its path!"
                        : "Layered blocks exit twice.\nSend it through its outer color gate!";
                default:
                    return isMoveToClear
                        ? "Move this block aside to open space around the mystery block!"
                        : "Clear blocks around the mystery block to reveal its color!";
            }
        }

        void SetFocus(int blockId)
        {
            _view?.SetTutorialFocus(blockId);
            _focusSet = blockId >= 0;
        }

        void ClearFocus()
        {
            if (!_focusSet) return;
            _view?.SetTutorialFocus(-1);
            _focusSet = false;
        }

        void HideOverlay()
        {
            ClearFocus();
            if (!_overlayShown) return;
            _hud?.HideTutorial();
            _overlayShown = false;
        }
    }
}
