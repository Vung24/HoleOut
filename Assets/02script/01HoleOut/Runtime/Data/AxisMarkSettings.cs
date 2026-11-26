using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Mũi tên khắc chìm trên mặt khối một trục. Luật trục nằm ở <see cref="Core.BlockData.MovesAlong"/>.</summary>
    [Serializable]
    public class AxisMarkSettings
    {
        [Tooltip("Material dùng shader HoleOut/Surface; màu lấy theo màu khối. Trống thì khối một trục không có dấu (luật vẫn chạy).")]
        public Material material;
        [Range(0.04f, 0.2f), Tooltip("Chiều dài mũi tên theo trục (đơn vị ô).")]
        public float length = 0.08f;
        [Range(0.06f, 0.3f), Tooltip("Bề ngang đáy mũi tên (đơn vị ô).")]
        public float width = 0.16f;
        [Range(0.02f, 0.15f), Tooltip("Khoảng từ mép khối vào tới đầu mũi tên (đơn vị ô).")]
        public float edgeInset = 0.075f;
        [Range(0.3f, 1f), Tooltip("Độ tối của rãnh khắc so với màu khối.")]
        public float shade = 0.72f;
        [Range(0f, 0.8f), Tooltip("Mũi tên sáng lên (pha trắng) khi đang kéo khối.")]
        public float dragGlow = 0.35f;
    }
}
