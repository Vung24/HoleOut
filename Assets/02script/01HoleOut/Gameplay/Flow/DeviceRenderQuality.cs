using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Giảm tải GPU theo máy trong bản build: giới hạn cạnh ngắn của ảnh 3D (UI overlay vẫn vẽ đủ độ phân giải màn hình),
    /// máy yếu dùng MSAA 2x và bản đồ bóng nhỏ hơn. Chạy một lần trước scene đầu tiên; Editor giữ nguyên asset.
    /// </summary>
    public static class DeviceRenderQuality
    {
        /// <summary>Cạnh ngắn tối đa của ảnh 3D trên máy thường (màn 1440p trở lên được hạ xuống mức này).</summary>
        const int MaxShortSide = 1080;
        /// <summary>Cạnh ngắn tối đa trên máy yếu.</summary>
        const int LowEndShortSide = 720;
        /// <summary>RAM (MB) từ mức này trở xuống được xem là máy yếu.</summary>
        const int LowEndMemoryMb = 3072;
        const int LowEndCores = 4;
        const int LowEndMsaa = 2;
        const int LowEndShadowmap = 1024;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
#if !UNITY_EDITOR
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) Apply(urp);
#endif
        }

        static void Apply(UniversalRenderPipelineAsset urp)
        {
            bool lowEnd = IsLowEnd();
            int shortSide = Mathf.Min(Screen.width, Screen.height);
            int cap = lowEnd ? LowEndShortSide : MaxShortSide;
            if (shortSide > cap) urp.renderScale = Mathf.Clamp((float)cap / shortSide, 0.5f, 1f);
            if (lowEnd)
            {
                urp.msaaSampleCount = Mathf.Min(urp.msaaSampleCount, LowEndMsaa);
                urp.mainLightShadowmapResolution = Mathf.Min(urp.mainLightShadowmapResolution, LowEndShadowmap);
            }
            Debug.Log($"[DeviceRenderQuality] lowEnd={lowEnd} screen={Screen.width}x{Screen.height} renderScale={urp.renderScale:0.##} msaa={urp.msaaSampleCount}");
        }

        static bool IsLowEnd() =>
            SystemInfo.systemMemorySize <= LowEndMemoryMb || SystemInfo.processorCount <= LowEndCores;
    }
}
