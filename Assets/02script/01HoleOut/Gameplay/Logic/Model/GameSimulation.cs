using System;
using System.Collections.Generic;

namespace HoleOut.Core
{
    public enum GameStatus { Playing, Won, Jammed }

    /// <summary>
    /// Mô phỏng một lần chơi. View đọc trạng thái và gửi lệnh; mọi luật (giữ chỗ, lịch đáp,
    /// đóng hố, kết thúc) quyết định ở đây theo đồng hồ mô phỏng.
    ///
    /// Thứ tự một lần <see cref="Step"/>:
    ///  1. tăng đồng hồ;
    ///  2. tiến cửa sổ tranh tới hàng gần nhất còn nhân vật;
    ///  3. giữ chỗ cho nhân vật lộ;
    ///  4. diễn hoạt cuộn tranh và đứng dậy/ngồi xuống;
    ///  5. hố đang bay tới khay;
    ///  6. hố đang đóng: trả chỗ và kiểm tra kết thúc;
    ///  7. xuất phát mọi nhân vật sẵn sàng trong cùng lượt;
    ///  8. nhân vật đáp: giảm sức chứa, bắt đầu đóng hố, kiểm tra kết thúc;
    ///  9. nếu không còn hố bay và nhân vật đang chạy: kiểm tra kết thúc.
    /// </summary>
    public sealed class GameSimulation
    {
        public const int MaxRunnersTotal = 64;
        public const int MaxRunnersPerHole = 32;
        public const int MaxDispatchPerStep = 64;
        public const double StandReady = 0.99;

        public readonly LevelData Level;
        public readonly BlockBoard Board;
        public readonly Picture Picture;
        public readonly Dock Dock;
        public readonly List<Runner> Runners = new List<Runner>();
        public readonly MotionConfig Motion;
        public readonly IBoardLayout Layout;

        public GameStatus Status { get; private set; } = GameStatus.Playing;
        public double Time { get; private set; }
        /// <summary>Đồng hồ riêng của nhân vật: chạy nhanh hơn <see cref="Time"/> khi về đích (xem <see cref="RunnerRate"/>).</summary>
        public double RunnerClock { get; private set; }
        /// <summary>
        /// Về đích: bàn đã hết khối, không còn đợt chờ và mọi hố đã lên khay thì nhân vật chạy nhanh
        /// <see cref="MotionConfig.FinishRushRate"/> lần; còn lại chạy bình thường.
        /// </summary>
        public double RunnerRate => Board.Blocks.Count == 0 && Board.PendingWaves == 0 && Dock.Flying.Count == 0
            ? Motion.FinishRushRate : 1;
        public int Cleared { get; private set; }
        public int ContinueCount { get; private set; }

        readonly List<GameEvent> _events = new List<GameEvent>();
        readonly List<int> _revealBuffer = new List<int>();
        readonly List<int> _thawBuffer = new List<int>();
        readonly List<int> _gateBuffer = new List<int>();
        readonly SeededRandom _rng;
        readonly DiveBag _dives;
        int _runnerSerial;
        readonly Dictionary<int, Queue<(int col, int w)>> _magnetJobs = new Dictionary<int, Queue<(int, int)>>();
        readonly HashSet<int> _magnetCells = new HashSet<int>();

        // Trạng thái kéo hiện tại.
        int _dragId = -1;
        double _dragX, _dragY;
        int _dragOriginX, _dragOriginY;
        /// <summary>Khối đã nằm khớp cổng cùng màu nhưng bị giữ lại vì khay đầy: lần chạm sau vẫn được hút ra dù không rời ô.</summary>
        readonly HashSet<int> _heldAtGate = new HashSet<int>();
        bool _hasDragResult;
        /// <summary>Cổng khối đang bị đẩy vào trong lượt kéo; thả tay thì khối thoát qua cổng này.</summary>
        GateData _pushedExit;
        DragResult _lastDrag;
        DragResult _lastRelease;

        public GameSimulation(LevelData level, int seed = 1, IBoardLayout layout = null, MotionConfig motion = null)
        {
            Level = level ?? throw new ArgumentNullException(nameof(level));
            Board = new BlockBoard(level);
            Picture = new Picture(level);
            Dock = new Dock(level.dockSlots > 0 ? level.dockSlots : Dock.MaxSlotsLimit);
            Motion = motion ?? new MotionConfig();
            Layout = layout ?? new DefaultBoardLayout(Picture.Columns, Picture.VisibleRows, level.pictureScale);
            _rng = new SeededRandom(seed);
            _dives = new DiveBag(Motion.DiveDurations.Length);
            Picture.UpdateExposure();
            RevealMysteries();
        }

        // ───────────── Sự kiện ─────────────

        public IReadOnlyList<GameEvent> Events => _events;
        public void ClearEvents() => _events.Clear();
        void Emit(GameEventType t, int id = 0, int value = 0) => _events.Add(new GameEvent(t, id, value, Time));

        // ───────────── Kéo khối ─────────────

        public int DraggingBlockId => _dragId;
        public double DragX => _dragX;
        public double DragY => _dragY;
        public DragResult LastDrag => _lastDrag;
        /// <summary>Kết quả lần thả gần nhất; Exit khác null khi khối bị hút ra cổng lúc thả.</summary>
        public DragResult LastRelease => _lastRelease;
        /// <summary>Đã có ít nhất một lần DragTo trong lượt kéo hiện tại.</summary>
        public bool HasDragResult => _dragId >= 0 && _hasDragResult;

        public bool BeginDrag(int blockId)
        {
            if (Status != GameStatus.Playing || _dragId >= 0) return false;
            var b = Board.Find(blockId);
            if (b == null || b.Frozen) return false;
            _dragId = blockId;
            _dragX = b.gx;
            _dragY = b.gy;
            _dragOriginX = b.gx;
            _dragOriginY = b.gy;
            _hasDragResult = false;
            _pushedExit = null;
            _lastRelease = default;
            Emit(GameEventType.BlockSelected, blockId);
            return true;
        }

        /// <summary>
        /// Kéo khối đang chọn tới vị trí đích (đơn vị ô). Đang giữ tay thì khối không thoát: đẩy vào cổng cùng màu
        /// chỉ làm khối thò vào miệng cổng; khối được hút ra khi thả tay (<see cref="EndDrag"/>).
        /// </summary>
        public DragResult DragTo(double targetX, double targetY)
        {
            var b = Board.Find(_dragId);
            if (b == null || Status != GameStatus.Playing) { CancelDrag(); return default; }

            var r = DragSolver.Drag(b, Board.Blocks, Board.Gates, _dragX, _dragY, targetX, targetY, Dock.IsFull, width: Board.Width, height: Board.Height, blocked: Board.BlockedCells);
            // Khối đang thò vào cổng cùng màu (dù chưa sâu): ghi nhớ để thả tay thì thoát, lúc giữ tay chưa thoát.
            _pushedExit = r.Exit ?? r.Entering;
            r.Exit = null;
            // Khay đầy mà khối khớp cổng cùng màu: báo chặn ngay lúc kéo (không hút).
            if (_pushedExit == null && Math.Abs(r.X - r.SnapX) <= DragSolver.GateSnapTolerance && Math.Abs(r.Y - r.SnapY) <= DragSolver.GateSnapTolerance)
            {
                var probe = r;
                SnapIntoGate(b, ref probe);
                r.DockFull |= probe.DockFull;
            }
            int prevSnapX = _hasDragResult ? _lastDrag.SnapX : b.gx, prevSnapY = _hasDragResult ? _lastDrag.SnapY : b.gy;
            bool wasDockFull = _hasDragResult && _lastDrag.DockFull;
            _dragX = r.X; _dragY = r.Y; _lastDrag = r; _hasDragResult = true;
            if (r.SnapX != prevSnapX || r.SnapY != prevSnapY) Emit(GameEventType.BlockMoved, b.id);
            if (r.DockFull && !wasDockFull) Emit(GameEventType.BlockBlocked, b.id);
            return r;
        }

        /// <summary>Thả khối: khớp ô gần nhất hợp lệ. Trả về true nếu vị trí khối thay đổi.</summary>
        public bool EndDrag()
        {
            var b = Board.Find(_dragId);
            var pushed = _pushedExit;
            _dragId = -1;
            _pushedExit = null;
            if (b == null || !_hasDragResult) return false;
            bool moved = b.gx != _lastDrag.SnapX || b.gy != _lastDrag.SnapY;
            var release = _lastDrag;
            if (pushed != null)
            {
                // Thả khi đang đẩy khối vào cổng: thoát từ đúng chỗ khối đang thò vào miệng cổng.
                release.X = release.SnapX;
                release.Y = release.SnapY;
                release.Exit = pushed;
            }
            else
            {
                release.X = release.VisualX = release.SnapX;
                release.Y = release.VisualY = release.SnapY;
                release.Exit = null;
            }
            b.gx = _lastDrag.SnapX; b.gy = _lastDrag.SnapY;
            _hasDragResult = false;
            if (moved) Emit(GameEventType.BlockDropped, b.id);
            // Thả khớp vào cổng cùng màu: khối bị hút ra.
            if (release.Exit == null) SnapIntoGate(b, ref release);
            if (release.Exit != null && !LaunchBlock(b, release.Exit.side)) release.Exit = null;
            if (release.Exit == null)
            {
                bool held = Dock.IsFull && DragSolver.FlushGate(b, b.gx, b.gy, Board.Gates, Board.Blocks,
                    width: Board.Width, height: Board.Height, blocked: Board.BlockedCells) != null;
                if (held) _heldAtGate.Add(b.id); else _heldAtGate.Remove(b.id);
            }
            _lastRelease = release;
            RevealMysteries();
            return moved || release.Exit != null;
        }

        /// <summary>
        /// Chạm rồi thả mà không kéo: khối đang nằm khớp ô sát cổng cùng màu thì được hút ra (khay đầy thì ở lại).
        /// Trả về true nếu khối thoát.
        /// </summary>
        public bool ReleaseTap()
        {
            var b = Board.Find(_dragId);
            CancelDrag();
            _lastRelease = default;
            if (b == null || Status != GameStatus.Playing) return false;
            var gate = DragSolver.FlushGate(b, b.gx, b.gy, Board.Gates, Board.Blocks, width: Board.Width, height: Board.Height, blocked: Board.BlockedCells);
            if (gate == null) return false;
            var release = new DragResult { X = b.gx, Y = b.gy, VisualX = b.gx, VisualY = b.gy, SnapX = b.gx, SnapY = b.gy };
            if (Dock.IsFull)
            {
                release.DockFull = true;
                _heldAtGate.Add(b.id);
                Emit(GameEventType.BlockBlocked, b.id);
            }
            else if (LaunchBlock(b, gate.side)) release.Exit = gate;
            _lastRelease = release;
            if (release.Exit != null) RevealMysteries();
            return release.Exit != null;
        }

        /// <summary>
        /// Luật hút cổng: khối nằm khớp ô sát cổng cùng màu (khác ô bắt đầu kéo) thì thoát ngay, không cần đẩy qua cổng.
        /// Khay đầy thì cổng chặn như tường và khối ở lại; khối bị giữ như vậy được hút ra ngay ở lần chạm sau khi khay có chỗ.
        /// </summary>
        void SnapIntoGate(BlockData b, ref DragResult r)
        {
            if (!_heldAtGate.Contains(b.id) && r.SnapX == _dragOriginX && r.SnapY == _dragOriginY) return;
            var gate = DragSolver.FlushGate(b, r.SnapX, r.SnapY, Board.Gates, Board.Blocks, width: Board.Width, height: Board.Height, blocked: Board.BlockedCells);
            if (gate == null) return;
            if (Dock.IsFull) { r.DockFull = true; return; }
            r.Exit = gate;
            r.Blocked = false;
            r.X = r.VisualX = r.SnapX;
            r.Y = r.VisualY = r.SnapY;
        }

        public void CancelDrag()
        {
            _dragId = -1;
            _pushedExit = null;
            _hasDragResult = false;
        }

        bool LaunchBlock(BlockData b, GateSide side, bool lifted = false)
        {
            if (Dock.IsFull) return false;
            // Khối được nhấc bay phía trên vật cản cả khi đi qua cổng.
            var gate = DragSolver.FindGate(b, b.gx, b.gy, Board.Gates, side, lifted ? null : Board.Blocks, width: Board.Width, height: Board.Height, blocked: lifted ? null : Board.BlockedCells);
            if (gate == null) return false;
            _heldAtGate.Remove(b.id);
            if (b.Layered) return PeelBlock(b, side, lifted);
            Board.Remove(b);
            Emit(GameEventType.BlockExited, b.id, (int)side);
            ThawAfterExit();
            UnlockGatesAfterExit();
            if (Board.Blocks.Count == 0 && Board.PendingWaves > 0)
            {
                if (WaveDelay > 0)
                {
                    _waveTimer = WaveDelay;
                    Emit(GameEventType.WaveIncoming, 0, Board.WaveNumber + 1);
                }
                else SpawnNextWave();
            }
            RevealMysteries();
            // Thân trượt qua cổng theo bề dài hướng ra; khối được nhấc bay qua bàn trước đó.
            double slideStart = Dock.ExitStart(side == GateSide.Top || side == GateSide.Bottom ? b.h : b.w);
            double launchStart = lifted ? slideStart - LiftDuration * Dock.FlightRate : slideStart;
            var hole = Dock.Launch(b, launchStart, slideStart);
            Emit(GameEventType.HoleLaunched, hole.Id, hole.SlotIndex);
            return true;
        }

        /// <summary>
        /// Khối 2 lớp qua cổng cùng màu vành: hố của vành (màu/sức chứa vành) lên khay, vành vỡ và khối ở lại bàn
        /// tại vị trí sát cổng với màu/sức chứa của thân. Khối chưa rời bàn nên không tính tan băng hay sang đợt.
        /// </summary>
        bool PeelBlock(BlockData b, GateSide side, bool lifted)
        {
            double slideStart = Dock.ExitStart(1);
            double launchStart = lifted ? slideStart - LiftDuration * Dock.FlightRate : slideStart;
            // Giữ màu và sức chứa vành trong hố riêng trước khi đổi khối trên bàn sang lớp trong.
            var hole = Dock.Launch(b, launchStart, slideStart, b.LayerHoleId);
            if (hole == null) return false;
            b.PeelLayer();
            Emit(GameEventType.BlockPeeled, b.id, (int)side);
            Emit(GameEventType.HoleLaunched, hole.Id, hole.SlotIndex);
            return true;
        }

        /// <summary>Thời gian chờ (giây) từ lúc bàn sạch tới khi đợt kế tiếp xuất hiện; 0 = xuất hiện ngay.</summary>
        public double WaveDelay { get; set; }
        /// <summary>Bàn đang trống, chờ đợt kế tiếp xuất hiện.</summary>
        public bool WaitingForWave => _waveTimer >= 0;
        double _waveTimer = -1;

        void SpawnNextWave()
        {
            _waveTimer = -1;
            if (Board.TrySpawnNextWave()) Emit(GameEventType.WaveSpawned, 0, Board.WaveNumber);
            RevealMysteries();
        }

        void ThawAfterExit()
        {
            _thawBuffer.Clear();
            BlockBoard.ThawAfterExit(Board.Blocks, _thawBuffer);
            foreach (var id in _thawBuffer)
            {
                int left = Board.Find(id).ice;
                Emit(left > 0 ? GameEventType.BlockIceCracked : GameEventType.BlockThawed, id, left);
            }
        }

        void UnlockGatesAfterExit()
        {
            _gateBuffer.Clear();
            BlockBoard.UnlockGatesAfterExit(Board.Gates, _gateBuffer);
            foreach (var index in _gateBuffer)
            {
                int left = Board.Gates[index].lockCount;
                Emit(left > 0 ? GameEventType.GateLockTicked : GameEventType.GateUnlocked, index, left);
            }
        }

        void RevealMysteries()
        {
            _revealBuffer.Clear();
            Board.RevealMysteries(_revealBuffer);
            foreach (var id in _revealBuffer) Emit(GameEventType.BlockRevealed, id);
        }

        // ───────────── Tiếp tục sau kẹt ─────────────

        /// <summary>Cấp thêm một chỗ khay và quay lại Playing. Chỉ thành công khi đang kẹt và khay chưa tối đa.</summary>
        public bool TryContinueWithExtraSlot()
        {
            if (Status != GameStatus.Jammed || !Dock.AddSlot()) return false;
            Status = GameStatus.Playing;
            ContinueCount++;
            Emit(GameEventType.Continued, 0, Dock.SlotCount);
            return true;
        }

        // ───────────── Booster ─────────────

        /// <summary>Thời gian khối bay qua bàn tới cổng khi được nhấc (giây).</summary>
        public const double LiftDuration = 0.45;

        /// <summary>Booster chỉ dùng khi đang chơi và không có khối đang kéo.</summary>
        public bool CanUseBooster => Status == GameStatus.Playing && _dragId < 0;

        /// <summary>
        /// Nhấc khối: khối bay qua mọi vật cản tới vị trí sát cổng cùng màu gần nhất rồi thoát như bình thường.
        /// Cần khay còn chỗ; khối bí ẩn chưa lộ màu và khối còn băng không nhấc được.
        /// </summary>
        public bool TryLiftBlock(int blockId, out GateSide side)
        {
            side = GateSide.Top;
            if (!CanUseBooster || Dock.IsFull) return false;
            var b = Board.Find(blockId);
            if (b == null || b.mystery || !FindLiftExit(b, out int gx, out int gy, out side)) return false;
            b.gx = gx;
            b.gy = gy;
            Emit(GameEventType.BlockLifted, b.id, (int)side);
            return LaunchBlock(b, side, true);
        }

        /// <summary>Vị trí sát mép có cổng nhận khối, gần vị trí hiện tại nhất (khoảng cách ô theo trục).</summary>
        bool FindLiftExit(BlockData b, out int bestX, out int bestY, out GateSide bestSide)
        {
            bestX = bestY = 0;
            bestSide = GateSide.Top;
            int best = int.MaxValue;
            for (int s = 0; s < 4; s++)
            {
                var side = (GateSide)s;
                bool vertical = side == GateSide.Top || side == GateSide.Bottom;
                int steps = vertical ? Board.Width - b.w : Board.Height - b.h;
                for (int i = 0; i <= steps; i++)
                {
                    int x = vertical ? i : side == GateSide.Left ? 0 : Board.Width - b.w;
                    int y = !vertical ? i : side == GateSide.Top ? 0 : Board.Height - b.h;
                    if (DragSolver.FindGate(b, x, y, Board.Gates, side, width: Board.Width, height: Board.Height, blocked: Board.BlockedCells) == null) continue;
                    int d = Math.Abs(x - b.gx) + Math.Abs(y - b.gy);
                    if (d >= best) continue;
                    best = d; bestX = x; bestY = y; bestSide = side;
                }
            }
            return best < int.MaxValue;
        }

        /// <summary>Thêm một chỗ khay trong lúc chơi (tối đa <see cref="Dock.MaxSlotsLimit"/>).</summary>
        public bool TryAddSlot()
        {
            if (!CanUseBooster) return false;
            int before = Dock.SlotCount;
            if (!Dock.AddSlot()) return false;
            // Vị trí hố dồn lại theo số chỗ mới: dời điểm đáp của nhân vật đang chạy theo hố của mình.
            foreach (var r in Runners)
            {
                var h = Dock.FindDocked(r.HoleId);
                if (h == null) continue;
                var from = Layout.DockSlot(h.SlotIndex, before);
                var to = Layout.DockSlot(h.SlotIndex, Dock.SlotCount);
                double dx = to.X - from.X, dz = to.Z - from.Z;
                r.Target = Shift(r.Target, dx, dz);
                r.Entry = Shift(r.Entry, dx, dz);
                int last = r.Route.Count - 1;
                r.Route[last] = Shift(r.Route[last], dx, dz);
                r.RunDistance = RouteLength(r.Route);
            }
            Emit(GameEventType.SlotAdded, 0, Dock.SlotCount);
            return true;
        }

        static double RouteLength(List<Vec2> route)
        {
            double dist = 0;
            for (int i = 1; i < route.Count; i++) dist += Vec2.Distance(route[i - 1], route[i]);
            return dist;
        }

        static Vec2 Shift(Vec2 p, double dx, double dz) => new Vec2(p.X + dx, p.Z + dz);

        /// <summary>
        /// Nam châm giữ đủ nhân vật cùng màu trên toàn tranh để lấp chỗ trống của hố, rồi hút theo đợt.
        /// Nhân vật đã giữ chỗ giữ nguyên lượt. Trả về số nhân vật nhận vào lượt hút này.
        /// </summary>
        public int TryMagnet(int holeId)
        {
            if (!CanUseBooster || IsMagnetActive(holeId)) return 0;
            var h = Dock.FindDocked(holeId);
            if (h == null || h.State != HoleState.Docked) return 0;
            Reserve();
            var p = Picture;
            int room = h.Free;
            var cells = new Queue<(int col, int w)>();
            for (int w = 0; w < p.Rows && cells.Count < room; w++)
                for (int c = 0; c < p.Columns && cells.Count < room; c++)
                {
                    if (!p.Occupied(c, w) || p.IsCovered(c, w) || p.ColorAt(c, w) != h.Color || p.ReadyHole(c, w) >= 0 ||
                        _magnetCells.Contains(p.Index(c, w))) continue;
                    cells.Enqueue((c, w));
                    _magnetCells.Add(p.Index(c, w));
                }
            int pulled = cells.Count;
            if (pulled == 0) return 0;
            _magnetJobs.Add(h.Id, cells);
            h.Held += pulled;
            DispatchMagnet(h);
            p.UpdateExposure();
            Emit(GameEventType.MagnetPulled, h.Id, pulled);
            return pulled;
        }

        /// <summary>Còn người chờ hút hoặc đang bay vào hố trong lượt nam châm này.</summary>
        public bool IsMagnetActive(int holeId)
        {
            if (_magnetJobs.ContainsKey(holeId)) return true;
            foreach (var r in Runners) if (r.HoleId == holeId && r.Lifted) return true;
            return false;
        }

        void DispatchMagnet(Hole h)
        {
            if (!_magnetJobs.TryGetValue(h.Id, out var cells)) return;
            for (int batch = 0; cells.Count > 0 && batch < MaxDispatchPerStep; batch++)
            {
                if (Runners.Count >= MaxRunnersTotal || CountRunners(h.Id) >= MaxRunnersPerHole) break;
                var (col, w) = cells.Dequeue();
                var runner = PlanMagnetRunner(col, w, h);
                runner.MagnetSlot = cells.Count;
                _magnetCells.Remove(Picture.Index(col, w));
                Picture.Remove(col, w);
                h.Held--;
                h.Incoming++;
                runner.DispatchedAt = RunnerClock;
                Runners.Add(runner);
                Emit(GameEventType.RunnerDispatched, runner.Id, h.Id);
            }
            if (cells.Count == 0) _magnetJobs.Remove(h.Id);
        }

        // ───────────── Vòng cập nhật ─────────────

        public void Step(double dt)
        {
            if (dt < 0) dt = 0;
            Time += dt;
            if (Status != GameStatus.Playing) return;

            if (_waveTimer >= 0 && (_waveTimer -= dt) <= 0) SpawnNextWave();

            if (Picture.AdvanceWindow()) Emit(GameEventType.PictureScrolled, 0, Picture.RowOffset);

            Reserve();
            Picture.AnimateScroll(dt);
            Picture.UpdateStand(dt);

            for (int i = Dock.Flying.Count - 1; i >= 0; i--)
            {
                var h = Dock.Flying[i];
                // Trước 0: thân khối qua cổng theo FlightRate; từ 0: hố bay lên khay trong AirDuration giây.
                h.Timer += h.Timer < 0 ? dt * Dock.FlightRate : dt / Dock.AirDuration;
                if (h.Timer < 1) continue;
                h.State = HoleState.Docked;
                h.Timer = 0;
                Dock.Flying.RemoveAt(i);
                Dock.Docked.Add(h);
                Emit(GameEventType.HoleDocked, h.Id, h.SlotIndex);
            }

            for (int i = Dock.Docked.Count - 1; i >= 0; i--)
            {
                var h = Dock.Docked[i];
                if (h.State != HoleState.Closing) continue;
                h.Timer += dt;
                if (h.Timer < Dock.CloseDuration) continue;
                h.State = HoleState.Released;
                Dock.Docked.RemoveAt(i);
                Emit(GameEventType.HoleReleased, h.Id, h.SlotIndex);
                CheckEnd();
            }

            if (Status == GameStatus.Playing)
            {
                foreach (var h in Dock.Docked) DispatchMagnet(h);
                for (int batch = 0; batch < MaxDispatchPerStep; batch++)
                {
                    if (!TryDispatch(batch)) break;
                    Reserve();
                }
            }

            double runDt = dt * RunnerRate;
            RunnerClock += runDt;
            int finalId = FinalRunnerId();
            for (int i = Runners.Count - 1; i >= 0; i--)
            {
                var r = Runners[i];
                // Con cuối cùng của màn: tới mép hố thì về tốc độ thường để đoạn khựng và cú nhảy cuối rõ ràng.
                double step = r.Id == finalId && r.Elapsed >= ShowStart(r) ? dt : runDt;
                r.Elapsed = Math.Min(r.Duration, r.Elapsed + step);
                if (r.Elapsed < r.Duration) continue;
                Runners.RemoveAt(i);
                Cleared++;
                var h = Dock.FindDocked(r.HoleId);
                if (h != null)
                {
                    h.RemainingCapacity--;
                    h.Incoming = Math.Max(0, h.Incoming - 1);
                    if (h.RemainingCapacity <= 0) BeginClose(h);
                }
                Emit(GameEventType.RunnerLanded, r.Id, r.HoleId);
                CheckEnd();
            }

            if (Dock.Flying.Count == 0 && Runners.Count == 0) CheckEnd();
        }

        /// <summary>
        /// Nhân vật sẽ vào hố sau cùng của màn: chỉ có khi tranh đã xuất phát hết, là con còn lâu nhất mới tới đáy hố.
        /// Trả về -1 khi vẫn còn nhân vật chờ xuất phát.
        /// </summary>
        int FinalRunnerId()
        {
            if (Runners.Count == 0 || Cleared + Runners.Count < Picture.Total) return -1;
            // Đã chọn thì giữ nguyên tới khi con đó vào hố, để không đổi qua lại giữa chừng.
            foreach (var r in Runners) if (r.Id == _finalRunnerId) return _finalRunnerId;
            Runner last = null;
            foreach (var r in Runners)
                if (last == null || r.Duration - r.Elapsed > last.Duration - last.Elapsed) last = r;
            return _finalRunnerId = last.Id;
        }

        int _finalRunnerId = -1;

        /// <summary>Lúc nhân vật tới mép hố (bắt đầu phanh), tính theo <see cref="Runner.Elapsed"/>.</summary>
        double ShowStart(Runner r)
        {
            if (r.Lifted) return r.StartDelay + r.PreAir;
            double tease = !r.Finale ? 0 : r.FinaleFlip ? Motion.FlipTease : Motion.Tease;
            return r.StartDelay + r.PreAir - Motion.Brake - tease - Motion.Crouch;
        }

        void BeginClose(Hole h)
        {
            if (h.State == HoleState.Closing) return;
            h.RemainingCapacity = 0;
            h.State = HoleState.Closing;
            h.Timer = 0;
            Emit(GameEventType.HoleClosing, h.Id, h.SlotIndex);
        }

        // ───────────── Giữ chỗ ─────────────

        Hole FirstFreeHole(string color)
        {
            foreach (var h in Dock.Docked)
                if (h.State == HoleState.Docked && h.RemainingCapacity > 0 && h.Color == color && h.Free > 0) return h;
            return null;
        }

        /// <summary>
        /// Nhân vật lộ, đã ổn định, cùng màu hố đã lên khay còn chỗ được giữ chỗ.
        /// Hố trùng màu được phục vụ theo thứ tự trên khay; sang hố sau khi mọi chỗ hố trước đã được giữ/nhận.
        /// </summary>
        void Reserve()
        {
            foreach (var h in Dock.Docked) h.Held = _magnetJobs.TryGetValue(h.Id, out var cells) ? cells.Count : 0;
            Picture.UpdateExposure();
            var p = Picture;

            for (int c = 0; c < p.Columns; c++)
                for (int w = 0; w < p.Rows; w++)
                {
                    if (!p.Occupied(c, w) || _magnetCells.Contains(p.Index(c, w))) continue;
                    int ready = p.ReadyHole(c, w);
                    if (!p.CanLeave(c, w)) { if (ready >= 0) p.SetReadyHole(c, w, -1); continue; }
                    if (ready < 0) continue;
                    var h = Dock.FindDocked(ready);
                    if (h != null && FirstFreeHole(p.ColorAt(c, w)) == h) h.Held++;
                    else p.SetReadyHole(c, w, -1);
                }

            for (int w = 0; w < p.Rows; w++)
                for (int c = 0; c < p.Columns; c++)
                {
                    if (!p.Occupied(c, w) || _magnetCells.Contains(p.Index(c, w)) || !p.CanLeave(c, w) || p.ReadyHole(c, w) >= 0) continue;
                    var h = FirstFreeHole(p.ColorAt(c, w));
                    if (h == null) continue;
                    p.SetReadyHole(c, w, h.Id);
                    h.Held++;
                }
        }

        /// <summary>Có hố cùng màu trên khay còn chỗ hoặc đang bay tới (dùng cho trình diễn đứng dậy sớm).</summary>
        public bool HasHoleFor(string color)
        {
            foreach (var h in Dock.Docked) if (h.State == HoleState.Docked && h.Color == color && h.Unclaimed > 0) return true;
            foreach (var h in Dock.Flying) if (h.Color == color) return true;
            return false;
        }

        // ───────────── Xuất phát ─────────────

        bool TryDispatch(int batch)
        {
            var p = Picture;
            int bc = -1, bw = -1;
            Hole hole = null;
            double bestStand = -1;
            // Nhân vật đã đứng dậy lâu hơn chạy trước; cùng mức thì hàng gần mép thoát trước.
            for (int w = p.WindowLow; w <= p.WindowHigh && w < p.Rows; w++)
                for (int c = 0; c < p.Columns; c++)
                {
                    if (!p.Occupied(c, w) || !p.CanLeave(c, w)) continue;
                    int ready = p.ReadyHole(c, w);
                    if (ready < 0) continue;
                    var h = Dock.FindDocked(ready);
                    if (h == null || h.Color != p.ColorAt(c, w) || h.Unclaimed <= 0) continue;
                    double s = p.Stand(c, w);
                    if (s <= bestStand) continue;
                    bc = c; bw = w; hole = h; bestStand = s;
                }
            if (hole == null) return false;

            // Lượt đầu chờ nhân vật đứng hẳn; các lượt sau trong cùng đợt nối đuôi ngay.
            if (batch == 0 && p.Stand(bc, bw) < StandReady) return false;
            if (Runners.Count >= MaxRunnersTotal || CountRunners(hole.Id) >= MaxRunnersPerHole) return false;

            var runner = PlanRunner(bc, bw, hole);
            double stagger = Math.Min(MotionConfig.MaxBatchStagger, batch * MotionConfig.BatchStagger);
            runner.AirStartAt += stagger;
            runner.AirEndAt += stagger;
            if (!ScheduleDive(runner, hole)) return false;

            p.Remove(bc, bw);
            p.UpdateExposure();
            hole.Incoming++;
            runner.DispatchedAt = RunnerClock;
            Runners.Add(runner);
            Emit(GameEventType.RunnerDispatched, runner.Id, hole.Id);
            return true;
        }

        int CountRunners(int holeId)
        {
            int n = 0;
            foreach (var r in Runners) if (r.HoleId == holeId) n++;
            return n;
        }

        Runner PlanRunner(int col, int w, Hole hole, bool lifted = false)
        {
            var r = new Runner
            {
                Id = ++_runnerSerial, Column = col, SourceRow = Picture.SourceRow(w), Color = Picture.ColorAt(col, w),
                HoleId = hole.Id, Variant = _dives.Pick(_rng), Target = Layout.DockSlot(hole.SlotIndex, Dock.SlotCount),
                Lifted = lifted
            };
            Prepare(r, r.Target, MotionConfig.PlanLedgeOffset);
            r.AirStartAt = RunnerClock + r.PreAir;
            r.AirEndAt = r.AirStartAt + r.AirDuration;
            return r;
        }

        /// <summary>
        /// Nhân vật bị nam châm hút: bay lên treo dưới nam châm trên hố, rồi được thả rơi thẳng xuống hố lần lượt từng con.
        /// Pha trước khi rơi (<see cref="Runner.PreAir"/>) gồm bay lên và treo chờ tới lượt thả.
        /// </summary>
        Runner PlanMagnetRunner(int col, int w, Hole hole)
        {
            var p = Picture;
            var r = new Runner
            {
                Id = ++_runnerSerial, Column = col, SourceRow = p.SourceRow(w), Color = p.ColorAt(col, w),
                HoleId = hole.Id, Target = Layout.DockSlot(hole.SlotIndex, Dock.SlotCount), Lifted = true
            };
            r.Entry = r.Target;
            r.Route.Add(Layout.CellToWorld(col, p.VisibleRows - 1 - w + p.RowOffset));
            r.Route.Add(r.Target);
            r.RunDistance = RouteLength(r.Route);
            // Cả nhóm bay lên cùng lúc; lượt thả nối tiếp lượt thả trước của cùng hố.
            double drop = RunnerClock + Motion.MagnetRise + Motion.MagnetHang;
            foreach (var o in Runners)
                if (o.Lifted && o.HoleId == hole.Id) drop = Math.Max(drop, o.AirStartAt + Motion.MagnetDropGap);
            r.PreAir = drop - RunnerClock;
            r.AirDuration = Motion.MagnetDrop;
            r.AirStartAt = drop;
            r.AirEndAt = drop + r.AirDuration;
            r.Duration = r.PreAir + r.AirDuration;
            return r;
        }

        /// <summary>Chọn làn đáp sớm nhất: cùng làn, lượt sau bay không sớm hơn lúc lượt trước đáp + 0,04 giây.</summary>
        bool ScheduleDive(Runner r, Hole hole)
        {
            double natural = r.AirStartAt;
            int bestLane = 0;
            double bestStart = double.MaxValue;
            for (int lane = 0; lane < MotionConfig.EntryLanes; lane++)
            {
                double start = natural;
                foreach (var o in Runners)
                    if (o.HoleId == r.HoleId && !o.Lifted && o.EntryLane == lane) start = Math.Max(start, o.AirEndAt + MotionConfig.LaneGap);
                if (start < bestStart) { bestStart = start; bestLane = lane; }
            }
            r.EntryLane = bestLane;
            double angle = bestLane * Math.PI / 4 + Math.PI / 8;
            r.Entry = new Vec2(r.Target.X + Math.Cos(angle) * MotionConfig.EntryRadius, r.Target.Z + Math.Sin(angle) * MotionConfig.EntryRadius);
            r.Finale = hole.Unclaimed == 1;
            if (r.Finale && !r.FlipRolled)
            {
                r.FlipRolled = true;
                r.FinaleFlip = _rng.NextDouble() < Motion.FinaleFlipChance;
            }
            Prepare(r, r.Entry, MotionConfig.LedgeOffset);

            double actualNatural = RunnerClock + r.PreAir;
            r.AirStartAt = Math.Max(bestStart, actualNatural);
            double extra = r.AirStartAt - actualNatural;
            // Chờ làn đáp ở điểm xuất phát rồi chạy hết tốc; không giảm tốc chạy để kéo dài lịch.
            if (extra > MotionConfig.MaxLaneWait) return false;
            r.StartDelay = extra;
            r.AirEndAt = r.AirStartAt + r.AirDuration;
            r.Duration = r.PreAir + r.AirDuration + extra;
            return true;
        }

        /// <summary>Chọn đường chạy tới mép hố và tính các pha thời gian.</summary>
        void Prepare(Runner r, Vec2 target, double ledgeOffset)
        {
            var p = Picture;
            int col = r.Column, w = p.Rows - 1 - r.SourceRow;
            int bottomRow = p.VisibleRows - 1;
            int visualRow = bottomRow - w + p.RowOffset;
            var start = Layout.CellToWorld(col, visualRow);
            double runOffset = ledgeOffset - MotionConfig.RouteOvershoot;
            var end = Toward(target, start, runOffset);
            var nextColumn = Layout.CellToWorld(col == 0 ? 1 : col - 1, visualRow);
            double cellWidth = col == 0 ? nextColumn.X - start.X : start.X - nextColumn.X;
            double cellDepth = Layout.CellToWorld(col, visualRow + 1).Z - start.Z;
            r.Route.Clear();
            r.Route.Add(start);
            // Nhân vật được nam châm hút bay thẳng tới hố, bỏ qua kiểm tra lối đi.
            if (!r.Lifted && (cellWidth <= 0 || cellDepth <= 0 ||
                !p.CanRunStraight(col, w, col + (end.X - start.X) / cellWidth, w - (end.Z - start.Z) / cellDepth)))
            {
                int lastCol = col;
                var cells = p.FindExitPath(col, w);
                if (cells != null)
                    foreach (var (cc, ww) in cells)
                    {
                        r.Route.Add(Layout.CellToWorld(cc, bottomRow - ww + p.RowOffset));
                        lastCol = cc;
                    }
                var exit = Layout.CellToWorld(lastCol, p.VisibleRows - 0.25);
                r.Route.Add(exit);
                end = Toward(target, exit, runOffset);
            }
            r.Route.Add(end);

            double dist = RouteLength(r.Route);
            r.RunDistance = dist;
            double run = Math.Max(Motion.MinRunDuration, dist / Motion.RunSpeed);
            r.AirDuration = Motion.DiveDurations[r.Variant] + (r.Finale && r.FinaleFlip ? Motion.FlipAirExtra : 0);
            if (!r.TripRolled)
            {
                r.TripRolled = true;
                r.Tripped = !r.Lifted && dist > Motion.TripMinDistance && _rng.NextDouble() < Motion.TripChance;
            }
            double trip = r.Tripped ? Motion.Trip : 0;
            double tease = !r.Finale ? 0 : r.FinaleFlip ? Motion.FlipTease : Motion.Tease;
            r.PreAir = Motion.Ready + run + trip + Motion.Brake + tease + Motion.Crouch;
            r.Duration = r.PreAir + r.AirDuration;
            r.Elapsed = 0;
        }

        static Vec2 Toward(Vec2 origin, Vec2 toward, double distance)
        {
            double dx = toward.X - origin.X, dz = toward.Z - origin.Z, d = Math.Max(0.001, Math.Sqrt(dx * dx + dz * dz));
            return new Vec2(origin.X + dx / d * distance, origin.Z + dz / d * distance);
        }

        // ───────────── Kết thúc ─────────────

        /// <summary>Chuyển thẳng sang trạng thái thắng (chỉ khi đang Playing).</summary>
        public bool ForceWin()
        {
            if (Status != GameStatus.Playing) return false;
            Status = GameStatus.Won;
            CancelDrag();
            Emit(GameEventType.Won);
            return true;
        }

        /// <summary>Chuyển thẳng sang trạng thái kẹt/thua (chỉ khi đang Playing).</summary>
        public bool ForceJam()
        {
            if (Status != GameStatus.Playing) return false;
            Status = GameStatus.Jammed;
            CancelDrag();
            Emit(GameEventType.Jammed);
            return true;
        }

        /// <summary>Chỉ đánh giá trong Playing; hoãn cả thắng và kẹt khi có hố đang đóng.</summary>
        void CheckEnd()
        {
            if (Status != GameStatus.Playing || Dock.AnyClosing() || _magnetJobs.Count > 0) return;

            if (Picture.Remaining == 0 && Runners.Count == 0)
            {
                ForceWin();
                return;
            }

            if (Dock.Docked.Count >= Dock.SlotCount && Dock.Flying.Count == 0 && Runners.Count == 0)
            {
                Picture.UpdateExposure();
                var p = Picture;
                for (int w = 0; w < p.Rows; w++)
                    for (int c = 0; c < p.Columns; c++)
                    {
                        if (!p.IsExposed(c, w)) continue;
                        string color = p.ColorAt(c, w);
                        foreach (var h in Dock.Docked)
                            if (h.Color == color && h.Unclaimed > 0) return;
                    }
                ForceJam();
            }
        }
    }
}
