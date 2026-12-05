using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Thông số hình ảnh và prefab của khối 2 lớp màu: vành thấp màu A bao quanh chân, thân khối màu B
    /// (mang mesh hố) thu nhỏ nhô lên giữa vành. Số trên hố là của vành; phá vành thì thân trở lại kích thước gốc.
    /// Material vành và mảnh vỡ chỉnh trực tiếp trên prefab Mechanics/LayerShell và Mechanics/LayerPeel.
    /// </summary>
    [Serializable]
    public class LayerSettings
    {
        [Tooltip("Prefab vành màu A gắn lên khối 2 lớp. Trống thì không dựng vành.")]
        public LayerShell shellPrefab;
        [Tooltip("Prefab mảnh văng ra khi phá vành (tùy chọn).")]
        public LayerPeel peelPrefab;
        [Tooltip("Particle phát thêm khi phá vành (tùy chọn).")]
        public GameObject peelEffect;
        [Range(0.1f, 3f), Tooltip("Tỉ lệ particle so với một ô của bàn.")]
        public float effectScale = 0.85f;

        [Header("Vành và thân")]
        [Range(0.7f, 0.92f), Tooltip("Tỉ lệ thu nhỏ thân khối (màu B, mang hố) theo mặt ngang quanh tâm hố; phần còn lại lộ vành màu A.")]
        public float coreScale = 0.8f;
        [Range(0.35f, 0.85f), Tooltip("Chiều cao vành màu A so với chiều cao thân khối.")]
        public float ringHeight = 0.62f;
        [Range(0f, 0.035f), Tooltip("Độ mở rộng vành ra ngoài thân khối mỗi phía (đơn vị ô); giữ < 0.035 để không chạm ô kề.")]
        public float outerMargin = 0.018f;
        [Range(0f, 0.03f), Tooltip("Khe giữa mép trong vành và chân thân khối (đơn vị ô).")]
        public float coreGap = 0.008f;
        [Range(0.08f, 0.24f), Tooltip("Bán kính bo góc ngoài của vành (đơn vị ô, đồng bộ với thân khối).")]
        public float cornerRadius = 0.19f;
        [Range(0.02f, 0.12f), Tooltip("Bề rộng vai bo cong phía ngoài của vành (đơn vị ô); tự kẹp theo bề rộng vành.")]
        public float shoulderWidth = 0.06f;
        [Range(0.04f, 0.18f), Tooltip("Chiều cao vai bo cong phía ngoài của vành (đơn vị ô).")]
        public float shoulderHeight = 0.1f;

        [Header("Hiệu ứng phá vành")]
        [Range(0.2f, 1.2f), Tooltip("Thời gian mảnh văng ra và tan biến (giây).")]
        public float peelDuration = 0.48f;
        [Range(0.5f, 6f), Tooltip("Tốc độ văng ra của mảnh (ô/giây).")]
        public float shardSpeed = 2.6f;
        [Range(0.05f, 0.35f), Tooltip("Cỡ mảnh (đơn vị ô).")]
        public float shardSize = 0.16f;
        [Min(0f), Tooltip("Gia tốc rơi của mảnh (ô/giây²).")]
        public float shardGravity = 9.5f;
        [Range(1f, 1.3f), Tooltip("Biên độ nảy nhẹ của thân khối khi vành vừa vỡ.")]
        public float corePopPunch = 1.12f;
    }
}
