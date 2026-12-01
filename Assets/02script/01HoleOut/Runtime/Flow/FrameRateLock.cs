using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Khóa tốc độ khung hình của bản build ở 60 FPS (tắt VSync để <see cref="Application.targetFrameRate"/> có hiệu lực).
    /// Chạy một lần trước khi scene đầu tiên tải; trong Editor giữ nguyên để không ảnh hưởng lúc làm việc.
    /// </summary>
    public static class FrameRateLock
    {
        public const int TargetFps = 60;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
#if !UNITY_EDITOR
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = TargetFps;
#endif
        }
    }
}
