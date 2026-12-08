using System;
using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Một màu thay trên vật liệu khi dùng theme sáng (vật liệu gốc giữ nguyên cho theme tối).</summary>
    [Serializable]
    public sealed class MaterialTint
    {
        public Material material;
        [Tooltip("Thuộc tính màu của shader, ví dụ _BaseColor, _TopColor.")]
        public string property = "_BaseColor";
        public Color color = Color.white;
    }

    /// <summary>
    /// Bảng màu theme sáng của màn chơi. Theme tối dùng chính các màu nền trong <see cref="VisualsSO"/>
    /// và vật liệu gốc; theme sáng thay nền và một bản sao vật liệu với các màu dưới đây.
    /// </summary>
    [Serializable]
    public sealed class ThemePalette
    {
        [Header("Nền")]
        public Color backgroundColor = new Color(0.96f, 0.89f, 0.8f);
        public Color backgroundCenterColor = new Color(0.99f, 0.94f, 0.87f);
        public Color backgroundEdgeColor = new Color(0.95f, 0.84f, 0.72f);
        [Range(0f, 2f), Tooltip("Độ đậm vầng sáng tâm (texture vầng sáng của theme tối); 0 = nền phẳng.")]
        public float backgroundGlowStrength;
        [Range(0f, 2f), Tooltip("Độ đậm dải tối mép trên/dưới; 0 = tắt.")]
        public float backgroundEdgeFadeStrength;
        [Tooltip("Màu ô caro lớn phủ lên nền; alpha = độ đậm (0 = không caro).")]
        public Color backgroundCheckerColor = new Color(1f, 1f, 1f, 0f);
        [Min(1f), Tooltip("Số ô caro theo cạnh ngắn của màn hình.")]
        public float backgroundCheckerCells = 9f;

        [Header("Tờ giấy sau tranh")]
        [Tooltip("Hiện tấm giấy phẳng bo góc dưới tranh (không dựng gờ). Theme tối dùng cùng hình khối với vật liệu gốc của khay tranh.")]
        public bool picturePaper = true;
        public Color picturePaperColor = new Color(0.6f, 0.57f, 0.53f);
        [Min(0f), Tooltip("Bán kính bo góc giấy (đơn vị thế giới).")]
        public float picturePaperCorner = 0.45f;
        [Min(0.01f), Tooltip("Bề rộng mép giấy (lớp đế lộ ra quanh mặt giấy).")]
        public float picturePaperEdge = 0.06f;
        [Min(0f), Tooltip("Lề giấy nới ra quanh tranh (trái, phải, trên).")]
        public float picturePaperMargin = 0.25f;
        [Min(0f), Tooltip("Khoảng hở giữa mép dưới giấy và hàng ô hố chờ.")]
        public float picturePaperDockGap = 0.12f;

        [Tooltip("Ảnh 2D của theme sáng (board dưới tranh, hố khay chờ, ảnh nền); trống thì giữ cách dựng mặc định.")]
        public ThemeArt art = new ThemeArt();

        [Header("Vật liệu bàn, cổng, khay chờ")]
        public List<MaterialTint> materials = new List<MaterialTint>();
    }
}
