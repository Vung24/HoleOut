using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Giới thiệu booster ở màn mở khóa: bảng mở khóa, icon bay về nút trên thanh rồi nảy một nhịp, sau đó phủ tối màn hình,
    /// làm sáng nút booster và tay chỉ bấm. Bấm rồi thì nam châm còn có tay chỉ vào hố cần hút; booster khác dùng như thường.
    /// Nam châm chỉ được chỉ khi trên khay đã có hố đứng chờ mà chưa có ai chạy về (màn mở khóa đặt sẵn khối như vậy ở cửa ra).
    /// Chỉ điều phối hiển thị; luật dùng booster vẫn do <see cref="BoosterController"/> quyết định.
    /// </summary>
    public sealed class BoosterIntro
    {
        enum Step { None, Arriving, Waiting, Guide, Target }

        // Hố trên khay phải đứng yên không ai chạy về chừng này giây mới coi là "chưa hút được người".
        const float MagnetIdleDelay = 1f;

        readonly GameHud _hud;
        readonly BoosterController _boosters;
        readonly List<Vector2> _tap = new List<Vector2>(2);

        GameSimulation _sim;
        BoosterType _type;
        Step _step;
        float _idle;
        bool _shown;

        public BoosterIntro(GameHud hud, BoosterController boosters)
        {
            _hud = hud;
            _boosters = boosters;
        }

        public bool Active => _step != Step.None;

        /// <summary>Đang phủ tối chỉ nút booster: bàn không nhận kéo khối, chỉ bấm được nút.</summary>
        public bool BlocksBoard => _shown;

        /// <summary>Bắt đầu ở màn mở khóa <paramref name="type"/>: hiện bảng mở khóa, các bước sau chạy trong <see cref="Tick"/>.</summary>
        public void Begin(BoosterType type, GameSimulation sim)
        {
            End();
            _sim = sim;
            _type = type;
            _step = Step.Arriving;
            _hud.ShowBoosterUnlocked(type, () =>
            {
                if (_sim == sim && _step == Step.Arriving) _step = Step.Waiting;
            });
        }

        /// <summary>Gọi mỗi frame sau khi HUD booster đã cập nhật, để lớp tối của bước chỉ nút không bị đè.</summary>
        public void Tick(bool inputOpen)
        {
            if (_step == Step.None || _step == Step.Arriving) return;
            if (BoosterInventory.Announced(_type)) { End(); return; }
            if (_sim.Status != GameStatus.Playing) { End(); return; }

            if (_step == Step.Target)
            {
                if (_boosters.Engaged) return;
                // Hủy chọn hoặc dùng không thành công: chờ điều kiện để hướng dẫn lại.
                _boosters.GuideTarget = false;
                _step = Step.Waiting;
                _idle = 0;
            }

            if (_boosters.Engaged)
            {
                // Đã bấm booster. Đang chờ chạm mục tiêu thì lớp tối của BoosterController thay lớp tối này, không tắt kẻo nháy;
                // chờ dùng thành công mới hoàn tất giới thiệu.
                _hud.SetBoosterSpotlight(_type, false);
                if (!_boosters.HasPending) HideGuide();
                _shown = false;
                _step = Step.Target;
                _boosters.GuideTarget = _type == BoosterType.Magnet && _boosters.HasPending;
                return;
            }

            if (_step == Step.Waiting)
            {
                if (!Ready()) { HideGuide(); return; }
                _step = Step.Guide;
            }

            if (!inputOpen || !_boosters.CanUse(_type)) { HideGuide(); return; }
            var p = _hud.BoosterScreenPoint(_type);
            if (p == null) { End(); return; }
            _tap.Clear();
            _tap.Add(p.Value);
            _tap.Add(p.Value);
            _hud.SetBoosterSpotlight(_type, true);
            _hud.ShowTutorial(Message(_type), null, _tap, true);
            _shown = true;
        }

        /// <summary>Nam châm chờ tới khi khay có hố đứng yên không ai chạy về; booster khác chỉ cần dùng được.</summary>
        bool Ready()
        {
            if (!_boosters.CanUse(_type)) { _idle = 0; return false; }
            if (_type != BoosterType.Magnet) return true;
            _idle = WaitingHole() ? _idle + Time.deltaTime : 0;
            return _idle >= MagnetIdleDelay;
        }

        /// <summary>Trên khay có hố còn chỗ mà không có ai đang chạy về.</summary>
        bool WaitingHole()
        {
            foreach (var h in _sim.Dock.Docked)
                if (h.Incoming == 0 && h.Free > 0) return true;
            return false;
        }

        void HideGuide()
        {
            if (!_shown) return;
            _hud.SetBoosterSpotlight(_type, false);
            _hud.HideTutorial();
            _shown = false;
        }

        public void End()
        {
            HideGuide();
            _boosters.GuideTarget = false;
            _step = Step.None;
            _idle = 0;
        }

        static string Message(BoosterType type) => type switch
        {
            BoosterType.Lift => "Tap Gate Pass to send a block to its gate!",
            BoosterType.ExtraSlot => "Tap to open one more tray slot!",
            _ => "Tap Magnet to pull the hidden characters!"
        };
    }
}
