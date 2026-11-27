using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Dấu trục trên khối một trục. Luật trục nằm ở <see cref="Core.BlockData.MovesAlong"/>.
    /// Sprite và sắp xếp hai nửa mũi tên chỉnh trên prefab Mechanics/AxisMark.
    /// </summary>
    [Serializable]
    public class AxisMarkSettings
    {
        [Tooltip("Prefab dấu trục gắn vào khối một trục. Trống thì khối không có dấu (luật vẫn chạy).")]
        public AxisMark prefab;
        [Range(0f, 1f), Tooltip("Pha trắng vào màu khối để ra màu mũi tên.")]
        public float lighten = 0.8f;
        [Range(0f, 1f), Tooltip("Mũi tên sáng thêm (về trắng) khi đang kéo khối.")]
        public float dragGlow = 0.6f;
        [Range(0.08f, 0.4f), Tooltip("Bề dày mũi tên (đầu mũi tên cao bằng giá trị này, đơn vị ô).")]
        public float thickness = 0.22f;
        [Range(0f, 0.2f), Tooltip("Khoảng từ mép khối vào tới đầu mũi tên (đơn vị ô).")]
        public float edgeInset = 0.07f;
        [Range(0f, 0.15f), Tooltip("Khe giữa thân mũi tên và vành hố (đơn vị ô).")]
        public float rimGap = 0.03f;
        [Range(0.5f, 3f), Tooltip("Nửa mũi tên ngắn hơn (bề dày × tỉ lệ này) thì ẩn.")]
        public float minLengthRatio = 1.3f;
    }
}
