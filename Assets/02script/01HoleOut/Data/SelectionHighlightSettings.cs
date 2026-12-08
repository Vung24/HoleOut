using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Cấu hình hiệu ứng highlight 3D khi chọn/kéo khối trên bàn:
    /// gồm làm sáng thân khối (_SelectGlow) và viền phát sáng 3D ôm quanh chu vi (BlockSelectionHighlight).
    /// </summary>
    [Serializable]
    public class SelectionHighlightSettings
    {
        [Tooltip("Prefab viền sáng 3D dựng sẵn 8 hình khối (Assets/03prefab/Gameplay/Mechanics/BlockSelectionHighlight).")]
        public BlockSelectionHighlight prefab;
        [Range(0f, 1f), Tooltip("Độ sáng bật lên trên thân khối khi đang chọn/kéo. 0 = tắt.")]
        public float bodyGlow = 0.55f;
        [Range(0f, 1f), Tooltip("Tỉ lệ pha trắng vào màu khối cho viền lõi sắc nét.")]
        public float coreWhiteMix = 0.78f;
        [Range(0f, 1f), Tooltip("Tỉ lệ pha trắng vào màu khối cho quầng sáng mềm phía ngoài.")]
        public float haloWhiteMix = 0.38f;
        [Range(0.005f, 0.08f), Tooltip("Độ dày viền lõi (tính theo ô bàn).")]
        public float outlineWidth = 0.034f;
        [Range(1.1f, 3.0f), Tooltip("Độ rộng quầng sáng ngoài so với viền lõi.")]
        public float haloScale = 2.0f;
        [Range(0f, 1f), Tooltip("Độ đậm viền lõi khi đang kéo tối đa.")]
        public float outlineAlpha = 0.95f;
        [Range(0f, 1f), Tooltip("Độ đậm quầng sáng ngoài khi đang kéo tối đa.")]
        public float haloAlpha = 0.42f;
        [Range(0f, 12f), Tooltip("Tốc độ nhịp thở của viền sáng khi giữ khối (rad/giây). 0 = đứng yên.")]
        public float pulseSpeed = 5.5f;
        [Range(0f, 0.35f), Tooltip("Biên độ dao động nhịp thở của viền sáng.")]
        public float pulseAmount = 0.14f;
        [Range(0f, 0.03f), Tooltip("Độ nới nền của vỏ highlight ra ngoài thân khối chuẩn (dùng khi dựng mesh).")]
        public float hullMargin = 0.006f;
    }
}
