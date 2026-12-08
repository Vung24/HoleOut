using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Ảnh 2D riêng của một theme: tấm board dưới tranh, hố ở khay chờ và ảnh nền.
    /// Trường nào để trống thì phần đó giữ cách hiển thị mặc định (giấy dựng mesh, hốc 3D, nền chuyển sắc).
    /// </summary>
    [Serializable]
    public sealed class ThemeArt
    {
        [Header("Board dưới tranh")]
        [Tooltip("Sprite 9-slice (đã đặt border) trải dưới tranh. Trống = dùng tờ giấy dựng mesh.")]
        public Sprite pictureBoard;
        [Tooltip("Màu phủ lên sprite khung tranh của chế độ này.")]
        public Color pictureBoardTint = Color.white;
        [Min(0.01f), Tooltip("Tỉ lệ thu phần viền 9-slice của sprite (1 = đúng pixel/đơn vị của sprite). Nhỏ hơn = viền và bo góc mảnh hơn.")]
        public float pictureBoardBorderScale = 0.25f;
        [Tooltip("Lề board nới ra quanh tranh (đơn vị thế giới): x = trái/phải, y = trên, z = dưới.")]
        public Vector3 pictureBoardMargin = new Vector3(0.3f, 0.3f, 0.3f);

        [Header("Hố ở khay chờ")]
        [Tooltip("Sprite hố (nhìn chéo sẵn) thay cho hốc 3D. Trống = dùng hốc 3D.")]
        public Sprite dockPit;
        [Range(0.5f, 2f), Tooltip("Bề ngang hố so với đường kính hốc 3D.")]
        public float dockPitSize = 1.15f;
        [Range(0.5f, 2f), Tooltip("Kéo dài hố theo chiều sâu khay để bù góc nhìn nghiêng (ảnh đã vẽ sẵn dạng elip).")]
        public float dockPitStretch = 1.2f;

        [Header("Ảnh nền")]
        [Tooltip("Ảnh nền màn chơi. Trống = nền chuyển sắc theo màu.")]
        public Texture2D background;
        [Min(0f), Tooltip("0 = phủ kín màn hình giữ tỉ lệ ảnh; > 0 = lặp ảnh, số ô theo cạnh ngắn màn hình (ảnh phải đặt Wrap = Repeat).")]
        public float backgroundTiles;
        public Color backgroundTint = Color.white;
    }
}
