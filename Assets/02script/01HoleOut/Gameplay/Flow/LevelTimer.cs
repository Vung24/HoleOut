using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Thời gian chơi của một màn: bắt đầu đếm lùi từ lần kéo khối đầu tiên, chỉ chạy khi bàn đang cho thao tác; hết giờ thì báo thua một lần;
    /// được cộng thêm giờ một lần mỗi màn để chơi tiếp.
    /// </summary>
    public sealed class LevelTimer
    {
        float _remaining;
        bool _extended;
        bool _started;

        public float Remaining => _remaining;
        public bool Enabled { get; private set; }
        public bool Expired => Enabled && _remaining <= 0f;
        public bool CanExtend => Enabled && !_extended;

        /// <summary>Gọi khi vào màn; <paramref name="seconds"/> ≤ 0 thì màn không giới hạn giờ.</summary>
        public void Begin(float seconds)
        {
            Enabled = seconds > 0f;
            _remaining = Mathf.Max(0f, seconds);
            _extended = false;
            _started = false;
        }

        /// <summary>Gọi khi người chơi bắt đầu kéo khối; từ đó giờ mới chạy.</summary>
        public void Start() => _started = true;

        /// <summary>Trả true đúng frame vừa hết giờ.</summary>
        public bool Tick(float deltaTime, bool running)
        {
            if (!Enabled || !_started || !running || _remaining <= 0f) return false;
            _remaining = Mathf.Max(0f, _remaining - deltaTime);
            return _remaining <= 0f;
        }

        /// <summary>Cộng thời gian và đánh dấu đã dùng quyền gia hạn; Begin đặt lại quyền này cho màn mới.</summary>
        public bool TryExtend(float seconds)
        {
            if (!CanExtend || seconds <= 0f) return false;
            _extended = true;
            _remaining += seconds;
            return true;
        }

        /// <summary>Đưa đồng hồ về hết giờ ngay khi màn có giới hạn giờ và chưa hết giờ.</summary>
        public bool Expire()
        {
            if (!Enabled || _remaining <= 0f) return false;
            _started = true;
            _remaining = 0f;
            return true;
        }
    }
}
