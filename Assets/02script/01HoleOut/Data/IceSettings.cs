using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Thông số hình ảnh của vỏ băng trên khối đóng băng. Luật băng nằm ở <see cref="Core.BlockBoard.ThawAfterExit"/>.
    /// Material vỏ và mảnh băng chỉnh trên prefab Mechanics/IceShell và Mechanics/IceShatter.
    /// </summary>
    [Serializable]
    public class IceSettings
    {
        [Tooltip("Prefab vỏ băng gắn vào khối đóng băng. Trống thì khối không có vỏ (luật vẫn chạy).")]
        public IceShell shellPrefab;
        [Tooltip("Prefab mảnh băng dạng mesh văng ra khi vỡ (tùy chọn).")]
        public IceShatter shatterPrefab;
        [Tooltip("Particle phát khi băng mất một lớp (VFX/BlockMechanics/Ice/IceCubeSmall).")]
        public GameObject crackEffect;
        [Tooltip("Particle phát khi băng vỡ hẳn (VFX/BlockMechanics/Ice/IceCube).")]
        public GameObject shatterEffect;
        [Range(0.1f, 3f), Tooltip("Tỉ lệ particle so với một ô của bàn.")]
        public float effectScale = 0.8f;
        [Range(0f, 1f), Tooltip("Độ nứt tối đa ngay trước khi vỡ; nứt tăng đều theo số lớp đã mất.")]
        public float maxCrack = 0.85f;

        [Header("Số trên băng")]
        [Tooltip("Material chữ số khi khối còn băng (chữ kem viền nâu). Trống thì giữ material số thường.")]
        public Material countMaterial;
        [Range(1f, 3f), Tooltip("Số trên băng to hơn số thường theo tỉ lệ này.")]
        public float countScale = 2.2f;

        [Header("Hình vỏ")]
        [Range(-0.1f, 0.1f), Tooltip("Mép vỏ băng so với mép ô mỗi phía (đơn vị ô). Thân khối thường lùi vào 0.04, nên -0.035 là vừa phủ khít thân.")]
        public float margin = 0.035f;
        [Range(0f, 0.2f), Tooltip("Mặt trên vỏ băng cao hơn mặt trên thân khối (đơn vị ô).")]
        public float topClearance = 0.05f;
        [Range(0.04f, 0.24f), Tooltip("Bán kính bo góc ngoài của vỏ băng (đơn vị ô).")]
        public float cornerRadius = 0.14f;
        [Range(0.01f, 0.08f), Tooltip("Bề rộng mặt vát bắt sáng quanh mép băng (đơn vị ô).")]
        public float bevelWidth = 0.045f;

        [Header("Nứt")]
        [Range(0.05f, 0.6f), Tooltip("Thời gian chớp sáng và nảy khi mất một lớp (giây).")]
        public float crackDuration = 0.28f;
        [Range(1f, 2f), Tooltip("Số trên khối phồng tới tỉ lệ này rồi về.")]
        public float countPunch = 1.45f;
        [Range(1f, 1.15f), Tooltip("Vỏ băng phồng nhẹ tới tỉ lệ này rồi về.")]
        public float shellPunch = 1.05f;

        [Header("Vỡ")]
        [Range(0.2f, 1.2f), Tooltip("Thời gian mảnh băng bay và tan (giây).")]
        public float shatterDuration = 0.55f;
        [Range(0.5f, 6f), Tooltip("Tốc độ văng ra của mảnh băng (ô/giây).")]
        public float shardSpeed = 2.4f;
        [Range(0.05f, 0.4f), Tooltip("Cỡ mảnh băng (đơn vị ô).")]
        public float shardSize = 0.16f;
        [Min(0f), Tooltip("Gia tốc rơi của mảnh băng (ô/giây²).")]
        public float shardGravity = 9f;
    }
}
