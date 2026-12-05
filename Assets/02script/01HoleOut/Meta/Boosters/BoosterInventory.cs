using System;
using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    public enum BoosterType { Lift, ExtraSlot, Magnet }

    /// <summary>Cấu hình một booster: màn mở khóa (tính từ 1) và số lượt tặng lần đầu.</summary>
    [Serializable]
    public class BoosterSettings
    {
        public BoosterType type;
        [Min(1)] public int unlockLevel = 1;
        [Min(0)] public int startCount = 2;

        public BoosterSettings() { }
        public BoosterSettings(BoosterType type, int unlockLevel, int startCount)
        {
            this.type = type;
            this.unlockLevel = unlockLevel;
            this.startCount = startCount;
        }
    }

    /// <summary>Số lượt booster người chơi đang có, lưu bền giữa các lần chơi.</summary>
    public static class BoosterInventory
    {
        static string Key(BoosterType type) => "HoleOut.Booster." + type;
        static string AnnouncedKey(BoosterType type) => "HoleOut.BoosterAnnounced." + type;

        // HUD hỏi số lượt mỗi frame: giữ bản sao trong bộ nhớ, chỉ đọc PlayerPrefs lần đầu và ghi khi đổi.
        static readonly Dictionary<BoosterType, int> _counts = new Dictionary<BoosterType, int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearCache() => _counts.Clear();

        /// <summary>Đã giới thiệu booster này cho người chơi (bảng mở khóa chỉ hiện một lần).</summary>
        // Giá trị 1 thuộc bảng thông báo cũ, chưa có bước dùng thử.
        const int IntroVersion = 2;
        public static bool Announced(BoosterType type) => PlayerPrefs.GetInt(AnnouncedKey(type), 0) >= IntroVersion;

        public static void MarkAnnounced(BoosterType type)
        {
            PlayerPrefs.SetInt(AnnouncedKey(type), IntroVersion);
            PlayerPrefs.Save();
        }

        public static int Count(BoosterSettings s)
        {
            if (!_counts.TryGetValue(s.type, out int count))
            {
                string key = Key(s.type);
                // -1: chưa lưu, số mặc định đi theo cấu hình của lần hỏi.
                count = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : -1;
                _counts[s.type] = count;
            }
            return count < 0 ? s.startCount : count;
        }

        /// <summary>Xóa tiến độ giới thiệu và số lượt để chơi thử lại từ màn mở khóa.</summary>
        public static void ResetIntro(BoosterType type)
        {
            PlayerPrefs.DeleteKey(AnnouncedKey(type));
            PlayerPrefs.DeleteKey(Key(type));
            _counts.Remove(type);
            PlayerPrefs.Save();
        }

        public static bool TryConsume(BoosterSettings s)
        {
            int count = Count(s);
            if (count <= 0) return false;
            Set(s.type, count - 1);
            return true;
        }

        public static void Set(BoosterType type, int count)
        {
            count = Mathf.Max(0, count);
            PlayerPrefs.SetInt(Key(type), count);
            _counts[type] = count;
            PlayerPrefs.Save();
        }
    }
}
