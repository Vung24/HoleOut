using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Mức rung. Thêm mức mới ở cuối để không lệch giá trị đã lưu trong scene.
    /// Tick: gõ rất ngắn như bánh cóc (khối qua từng ô). Light/Medium: cú click giòn. Heavy: hai nhịp đậm (thắng/thua).
    /// </summary>
    public enum HapticType { None, Light, Medium, Heavy, Tick }

    /// <summary>
    /// Rung ngắn theo mức. Android 10+ dùng hiệu ứng dựng sẵn của máy (giòn, gọn hơn rung một phát);
    /// Android 8–9 dùng rung một phát có độ mạnh; iOS dùng Taptic Engine qua plugin HapticFeedback.mm.
    /// </summary>
    public static class Haptics
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        // android.os.VibrationEffect
        const int EffectClick = 0, EffectTick = 2, EffectHeavyClick = 5;

        static AndroidJavaObject _vibrator;
        static AndroidJavaClass _effectClass;
        static int _sdk;
        static bool _ready;

        static void Init()
        {
            if (_ready) return;
            _ready = true;
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION")) _sdk = version.GetStatic<int>("SDK_INT");
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                if (_sdk >= 26) _effectClass = new AndroidJavaClass("android.os.VibrationEffect");
            }
            catch (System.Exception e) { Debug.LogWarning("[HoleOut] Không khởi tạo được rung: " + e.Message); }
        }

        // Tham chiếu để Unity tự thêm quyền VIBRATE vào manifest Android.
        static void RequireVibratePermission() => Handheld.Vibrate();

        static readonly long[] HeavyTimings = { 0, 45, 70, 60 };
        static readonly int[] HeavyAmplitudes = { 0, 255, 0, 190 };
#elif UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void HapticFeedbackPlay(int style);
#endif

        /// <summary>Máy phát được chuỗi rung nhiều xung (<see cref="PlayPattern"/>). iOS không hỗ trợ.</summary>
#if UNITY_ANDROID && !UNITY_EDITOR
        public static bool SupportsPattern => true;
#else
        public static bool SupportsPattern => false;
#endif

        public static void Play(HapticType level)
        {
            if (level == HapticType.None) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            Init();
            if (_vibrator == null) return;
            if (level == HapticType.Heavy) { PlayPattern(HeavyTimings, HeavyAmplitudes); return; }
            try
            {
                if (_sdk >= 29)
                {
                    int id = level == HapticType.Tick ? EffectTick : level == HapticType.Light ? EffectClick : EffectHeavyClick;
                    using (var effect = _effectClass.CallStatic<AndroidJavaObject>("createPredefined", id))
                        _vibrator.Call("vibrate", effect);
                    return;
                }
                // Máy cũ: xung ngắn nhưng đủ mạnh để cảm thấy rõ, tránh rung yếu kéo dài bị "nhòe".
                long ms = level == HapticType.Tick ? 8 : level == HapticType.Light ? 14 : 22;
                int amplitude = level == HapticType.Tick ? 110 : level == HapticType.Light ? 160 : 230;
                if (_sdk >= 26)
                {
                    using (var effect = _effectClass.CallStatic<AndroidJavaObject>("createOneShot", ms, amplitude))
                        _vibrator.Call("vibrate", effect);
                }
                else _vibrator.Call("vibrate", ms);
            }
            catch (System.Exception) { }
#elif UNITY_IOS && !UNITY_EDITOR
            HapticFeedbackPlay((int)level);
#endif
        }

        /// <summary>
        /// Phát chuỗi rung: <paramref name="timings"/> xen kẽ nghỉ/rung (ms, bắt đầu bằng nghỉ),
        /// <paramref name="amplitudes"/> cùng độ dài (0 = nghỉ, 1..255). Gọi rung mới sẽ cắt chuỗi đang phát.
        /// Android API 26+ giữ độ mạnh từng xung; máy cũ rung bật/tắt theo thời gian. iOS bỏ qua.
        /// </summary>
        public static void PlayPattern(long[] timings, int[] amplitudes)
        {
            if (timings == null || timings.Length == 0) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            Init();
            if (_vibrator == null) return;
            try
            {
                if (_sdk >= 26)
                {
                    using (var effect = _effectClass.CallStatic<AndroidJavaObject>("createWaveform", timings, amplitudes, -1))
                        _vibrator.Call("vibrate", effect);
                }
                else _vibrator.Call("vibrate", timings, -1);
            }
            catch (System.Exception) { }
#endif
        }
    }
}
