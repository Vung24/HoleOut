using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Luồng dùng booster trong màn: mở khóa theo màn, trừ lượt, chờ chạm mục tiêu (Lift: khối, Magnet: hố)
    /// và cập nhật nút/gợi ý trên HUD. Hiệu ứng lên bàn chơi do <see cref="GameSimulation"/> quyết định.
    /// </summary>
    public sealed class BoosterController
    {
        const int BlockedPressThreshold = 3;
        const float BlockedPressWindow = 1f;
        const float NoticeCooldown = 2f;

        readonly List<BoosterSettings> _settings;
        readonly GameHud _hud;
        readonly BoardInput _input;
        readonly Camera _camera;

        GameSimulation _sim;
        GameView _view;
        int _levelNumber;
        // Booster đang chờ người chơi chạm mục tiêu.
        BoosterType? _pending;
        // Chờ icon bay tới mục tiêu và áp dụng xong trước khi nhận thao tác trên bàn hoặc dùng booster tiếp.
        bool _flying;

        readonly FocusCapture _capture;
        readonly List<Renderer> _targets = new List<Renderer>();
        bool _dimShown;

        /// <param name="focusLayer">Layer trống dùng tạm khi chụp mục tiêu được làm sáng trên lớp tối; -1 thì không phủ tối.</param>
        public BoosterController(List<BoosterSettings> settings, GameHud hud, BoardInput input, Camera camera, int focusLayer)
        {
            _settings = settings;
            _hud = hud;
            _input = input;
            _camera = camera;
            _capture = new FocusCapture(camera, focusLayer);
        }

        public bool HasPending => _pending.HasValue;

        /// <summary>Giá mua thêm một lượt bằng coin (0 = không bán).</summary>
        public System.Func<BoosterType, int> Price { get; set; }

        string _notice;
        float _noticeUntil;
        BoosterType _lastBlockedBooster;
        int _blockedPressCount;
        float _blockedPressUntil;
        float _nextBlockedNoticeAt;
        int PriceOf(BoosterType type) => Price != null ? Price(type) : 0;

        public void Bind(GameSimulation sim, GameView view, int levelNumber)
        {
            if (_dimShown) _hud.HideTutorial();
            _capture.Release();
            _dimShown = false;
            _sim = sim;
            _view = view;
            _levelNumber = levelNumber;
            _pending = null;
            _flying = false;
            _notice = null;
            _noticeUntil = 0;
            _blockedPressCount = 0;
            _nextBlockedNoticeAt = 0;
        }

        public void CancelPending() => _pending = null;

        /// <summary>Người chơi đã bấm booster: đang chờ chạm mục tiêu hoặc icon đang bay tới chỗ tác dụng.</summary>
        public bool Engaged => _pending.HasValue || _flying;

        /// <summary>Đang hướng dẫn chạm mục tiêu: thêm tay chỉ vào mục tiêu (hố cho nam châm) trên lớp tối.</summary>
        public bool GuideTarget { get; set; }

        readonly List<Vector2> _tap = new List<Vector2>(2);

        /// <summary>
        /// Booster đã mở khóa nhưng chưa hoàn tất dùng thử; ưu tiên booster mở sớm nhất.
        /// </summary>
        public BoosterType? TakeUnlock()
        {
            BoosterSettings next = null;
            foreach (var s in _settings)
            {
                if (s.unlockLevel > _levelNumber || BoosterInventory.Announced(s.type)) continue;
                if (next == null || s.unlockLevel == _levelNumber ||
                    (next.unlockLevel != _levelNumber && s.unlockLevel < next.unlockLevel)) next = s;
            }
            if (next == null) return null;
            if (BoosterInventory.Count(next) < next.startCount) BoosterInventory.Set(next.type, next.startCount);
            return next.type;
        }

        /// <summary>Bàn chơi nhận thao tác: đang chơi, đã hết cảnh mở màn, không có bảng che.</summary>
        public bool BoardInputOpen => BoardInputBlockedReason() == null;

        string BoardInputBlockedReason()
        {
            if (_sim == null || _view.IntroPlaying) return "Wait for the level to start";
            if (_sim.Status != GameStatus.Playing) return "Boosters are only available during play";
            if (_flying) return "Wait for the current booster";
            if (_hud.BlocksBoardInput) return "Close the popup first";
            return null;
        }

        BoosterSettings Settings(BoosterType type)
        {
            foreach (var b in _settings) if (b.type == type) return b;
            return null;
        }

        bool IsUnlocked(BoosterSettings s) => s != null && _levelNumber >= s.unlockLevel;

        /// <summary>Điều kiện riêng của từng booster ngoài số lượt (khay còn chỗ, còn thêm được khay...).</summary>
        string BlockedReason(BoosterType type)
        {
            var boardReason = BoardInputBlockedReason();
            if (boardReason != null) return boardReason;
            if (!_sim.CanUseBooster) return "Release the block first";
            switch (type)
            {
                case BoosterType.Lift:
                    if (_sim.Dock.IsFull) return "The tray is full";
                    return _sim.Board.Blocks.Count > 0 ? null : "No blocks to lift";
                case BoosterType.ExtraSlot:
                    return _sim.Dock.CanAddSlot ? null : "The tray has all its slots";
                default:
                    return _sim.Dock.Docked.Count > 0 ? null : "There are no holes on the tray";
            }
        }

        public bool CanUse(BoosterType type) => BlockedReason(type) == null;

        void RecordBlockedPress(BoosterType type, string reason)
        {
            float now = Time.unscaledTime;
            if (now < _nextBlockedNoticeAt) return;

            if (_blockedPressCount == 0 || _lastBlockedBooster != type || now > _blockedPressUntil)
            {
                _lastBlockedBooster = type;
                _blockedPressCount = 0;
                _blockedPressUntil = now + BlockedPressWindow;
            }

            if (++_blockedPressCount < BlockedPressThreshold) return;
            _blockedPressCount = 0;
            _nextBlockedNoticeAt = now + NoticeCooldown;
            _hud.ShowNotice(reason);
        }

        /// <summary>Bấm nút booster: bấm lại booster đang chờ thì hủy chọn.</summary>
        public void Press(BoosterType type)
        {
            var s = Settings(type);
            if (_pending == type)
            {
                _pending = null;
                _blockedPressCount = 0;
                return;
            }
            if (!IsUnlocked(s))
            {
                RecordBlockedPress(type, s == null ? "Booster unavailable" : $"Unlocks at Level {s.unlockLevel}");
                return;
            }
            var reason = BlockedReason(type);
            if (reason != null)
            {
                RecordBlockedPress(type, reason);
                return;
            }
            if (BoosterInventory.Count(s) <= 0)
            {
                int price = PriceOf(type);
                if (price <= 0)
                {
                    RecordBlockedPress(type, "No booster uses left");
                    return;
                }
                _blockedPressCount = 0;
                var simulation = _sim;
                _pending = null;
                _hud.ShowBoosterPurchase(type, price, CoinWallet.Shared.Balance >= price, () =>
                {
                    if (_sim != simulation || !CanUse(type)) return;
                    if (BoosterInventory.Count(s) <= 0)
                    {
                        if (!CoinWallet.Shared.TrySpend(price))
                        {
                            _notice = $"Need {price} coins";
                            _noticeUntil = Time.unscaledTime + 2f;
                            return;
                        }
                        BoosterInventory.Set(type, 1);
                    }
                    Activate(s);
                });
                return;
            }
            _blockedPressCount = 0;
            Activate(s);
        }

        void Activate(BoosterSettings s)
        {
            _input.Cancel(_sim);

            if (s.type == BoosterType.ExtraSlot)
            {
                _pending = null;
                var slotAt = _view.NextSlotPosition();
                FlyThen(s, BoosterAct.Drop, () => slotAt, () => _sim.TryAddSlot(), null);
                return;
            }
            _pending = s.type;
        }

        /// <summary>Chạm khi booster chờ mục tiêu. Chạm trượt mục tiêu giữ nguyên lượt chọn.</summary>
        public void HandleTarget(Vector2 screen)
        {
            if (!_pending.HasValue) return;
            var type = _pending.Value;
            var s = Settings(type);
            if (type == BoosterType.Lift)
            {
                if (!_input.ScreenToBoard(screen, out var cell)) return;
                var b = BoardInput.BlockAt(_sim, cell);
                if (b != null && _sim.TryLiftBlock(b.id, out var side))
                {
                    _view.NoteLift(b, side);
                    Consume(s);
                    _pending = null;
                }
                return;
            }

            int holeId = _view.HoleAt(_camera.ScreenPointToRay(screen));
            var hole = holeId >= 0 ? _view.HoleTransform(holeId) : null;
            if (!hole) return;
            _pending = null;
            var simulation = _sim;
            FlyThen(s, BoosterAct.Hover, () => hole && hole.gameObject.activeInHierarchy ? hole.position : (Vector3?)null,
                () => _sim.TryMagnet(holeId) > 0,
                // Còn nhân vật đang bay vào hố thì nam châm còn ở lại.
                () => _sim == simulation && _sim.IsMagnetActive(holeId));
        }

        /// <summary>
        /// Icon bay từ nút tới điểm tác dụng rồi mới áp dụng; chỉ trừ lượt khi áp dụng thành công.
        /// Màn đổi giữa chừng (chơi lại, sang màn) thì bỏ qua.
        /// </summary>
        void FlyThen(BoosterSettings s, BoosterAct act, System.Func<Vector3?> world, System.Func<bool> apply, System.Func<bool> busy)
        {
            var simulation = _sim;
            _flying = true;
            _hud.PlayBoosterFly(s.type, act, () =>
            {
                var w = world();
                return w.HasValue ? (Vector2)_camera.WorldToScreenPoint(w.Value) : (Vector2?)null;
            }, () =>
            {
                if (_sim != simulation) return false;
                _flying = false;
                if (_sim.Status != GameStatus.Playing || !apply()) return false;
                Consume(s);
                return true;
            }, busy ?? (() => false));
        }

        static void Consume(BoosterSettings s)
        {
            if (BoosterInventory.TryConsume(s)) BoosterInventory.MarkAnnounced(s.type);
        }

        /// <summary>Đồng bộ nút, gợi ý và đánh dấu mục tiêu theo trạng thái hiện tại.</summary>
        public void Refresh()
        {
            // Mất điều kiện (kết thúc màn, khay đầy...) thì hủy lượt chọn mục tiêu, không trừ lượt.
            if (_pending.HasValue && !CanUse(_pending.Value)) _pending = null;
            foreach (var s in _settings)
            {
                bool unlocked = IsUnlocked(s);
                _hud.SetBooster(s.type, !unlocked, s.unlockLevel, BoosterInventory.Count(s),
                    unlocked && CanUse(s.type), _pending == s.type, PriceOf(s.type) > 0);
            }
            _hud.SetBoosterHint(_pending == BoosterType.Lift ? "Tap a block to lift it to the gate"
                : _pending == BoosterType.Magnet ? "Tap a hole on the tray to pull matching colors"
                : Time.unscaledTime < _noticeUntil ? _notice : null);
            _view.SetBoosterTargeting(_pending == BoosterType.Lift, _pending == BoosterType.Magnet);
            RefreshDim();
        }

        /// <summary>Cú chạm mẫu lên hố đầu tiên trên khay khi chờ mục tiêu nam châm; null nếu không có.</summary>
        List<Vector2> TargetTap()
        {
            if (_pending != BoosterType.Magnet || _sim.Dock.Docked.Count == 0) return null;
            var hole = _view.HoleTransform(_sim.Dock.Docked[0].Id);
            if (!hole) return null;
            Vector2 p = _camera.WorldToScreenPoint(hole.position);
            _tap.Clear();
            _tap.Add(p);
            _tap.Add(p);
            return _tap;
        }

        /// <summary>Đang chờ chạm mục tiêu: phủ tối màn hình, chỉ các mục tiêu sáng (dùng chung lớp tối của hướng dẫn).</summary>
        void RefreshDim()
        {
            if (_pending.HasValue)
            {
                _targets.Clear();
                _view.CollectBoosterTargets(_targets, _pending == BoosterType.Lift, _pending == BoosterType.Magnet);
                _hud.ShowTutorial(null, _capture.Render(_targets), GuideTarget ? TargetTap() : null);
                _dimShown = true;
            }
            else if (_dimShown)
            {
                _hud.HideTutorial();
                _capture.Release();
                _dimShown = false;
            }
        }
    }
}
