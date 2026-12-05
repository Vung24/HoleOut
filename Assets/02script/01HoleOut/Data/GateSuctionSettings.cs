using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Cấu hình hiệu ứng hút khối qua cổng (Assets/03prefab/Gameplay/GateSuctionFx):
    /// gồm quầng sáng miệng cổng, tia gai tại khe cắt, luồng vệt tốc độ và hạt sáng bị hút hội tụ vào cổng.
    /// </summary>
    [Serializable]
    public class GateSuctionSettings
    {
        [Tooltip("Prefab hiệu ứng hút cổng 3D dựng sẵn (Assets/03prefab/Gameplay/GateSuctionFx).")]
        public GateSuctionFx prefab;
        [Tooltip("Bật/tắt hiệu ứng hút khối qua cổng.")]
        public bool enabled = true;
        [Range(0f, 2f), Tooltip("Độ đậm/sáng tổng thể của các lớp hiệu ứng hút. 0 = tắt.")]
        public float intensity = 1f;
        [Range(0.4f, 2f), Tooltip("Hệ số tỉ lệ kích thước hạt và vùng hút.")]
        public float scale = 1f;
        [Range(0f, 0.9f), Tooltip("Tỉ lệ pha trắng vào màu sáng của khối cho lõi vệt hút tốc độ.")]
        public float whiteHighlightMix = 0.45f;
        [Range(0.4f, 2.5f), Tooltip("Hệ số tốc độ các vệt sáng bị hút vào cổng.")]
        public float streakSpeed = 1f;
        [Range(0.2f, 2.5f), Tooltip("Hệ số mật độ hạt phát ra trong lúc khối trượt qua cổng.")]
        public float emitRateScale = 1f;
        [Range(0f, 2.5f), Tooltip("Hệ số số lượng tia sáng phụt nhẹ ở mép ngoài cổng.")]
        public float spillBurstScale = 1f;
    }
}
