using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Thông số hình ảnh của cổng băng khóa. Luật mở khóa nằm ở <see cref="Core.BlockBoard.UnlockGatesAfterExit"/>.
    /// Khối băng, số đếm và hiệu ứng băng tuyết nằm trên prefab Mechanics/GateLock (tạo bằng Tools/HoleOut/Build Gate Lock Prefab).
    /// </summary>
    [Serializable]
    public class GateLockSettings
    {
        [Tooltip("Prefab khối băng đặt trên cổng đang khóa. Trống thì cổng chỉ tối màu (luật vẫn chạy).")]
        public GateLock prefab;
        [Tooltip("Particle phát khi cổng băng vỡ tung (mảnh băng xanh-trắng, tia tuyết và sương lạnh).")]
        public GameObject unlockEffect;
        [Range(0.1f, 3f), Tooltip("Tỉ lệ particle vỡ băng so với một ô của bàn.")]
        public float effectScale = 0.95f;

        [Header("Khối băng chặn cổng")]
        [Tooltip("Màu pha vào bệ cổng dưới lớp băng khi đang khóa.")]
        public Color lockedTint = new Color(0.16f, 0.14f, 0.34f, 1f);
        [Range(0f, 0.5f), Tooltip("Mức pha nhẹ màu cổng thật vào khối băng (0 = băng trắng-xanh tinh khiết).")]
        public float gateColorTint = 0f;
        [Range(0f, 1f), Tooltip("Mức pha màu khóa vào bệ cổng dưới lớp băng (0 = giữ màu cổng).")]
        public float lockedDim = 0.35f;
        [Range(0.1f, 1f), Tooltip("Chiều cao khối băng (đơn vị thế giới; tường viền cao 0,30).")]
        public float doorHeight = 0.52f;
        [Range(0.1f, 0.6f), Tooltip("Bề dày khối băng (đơn vị thế giới; tường viền dày 0,37).")]
        public float doorThickness = 0.48f;
        [Range(-0.08f, 0.3f), Tooltip("Độ thụt hai đầu khối băng so với chiều dài cổng (âm nhẹ để ôm khít mép tường).")]
        public float doorInset = -0.02f;
        [Range(0.02f, 0.3f), Tooltip("Bán kính bo góc khối băng nhìn từ trên xuống.")]
        public float doorRadius = 0.16f;
        [Range(0.01f, 0.2f), Tooltip("Độ vát tròn mép trên khối băng.")]
        public float doorBevel = 0.10f;
        [Range(0f, 1f), Tooltip("Mức vết nứt tối đa hiện dần trên mặt băng trước khi vỡ hẳn.")]
        public float maxCrack = 0.65f;

        [Header("Số đếm trên khối băng")]
        [Range(0f, 0.5f), Tooltip("Chữ số nhô cao hơn mặt băng chừng này.")]
        public float labelLift = 0.07f;
        [Range(0.1f, 1.5f), Tooltip("Cỡ chữ số đếm trên khối băng.")]
        public float labelSize = 0.9f;

        [Header("Giảm một nấc")]
        [Range(0.05f, 0.6f), Tooltip("Thời gian nảy khi một khối rời bàn (giây).")]
        public float tickDuration = 0.30f;
        [Range(1f, 2f), Tooltip("Chữ số phồng tới tỉ lệ này rồi nảy về.")]
        public float countPunch = 1.48f;
        [Range(1f, 1.3f), Tooltip("Khối băng phồng nhẹ tới tỉ lệ này khi nứt thêm.")]
        public float bodyPunch = 1.06f;
        [Range(0f, 20f), Tooltip("Góc rung nhẹ của số khi giảm một nấc (độ).")]
        public float tickShake = 8f;

        [Header("Vỡ băng mở cổng")]
        [Range(0.1f, 0.8f), Tooltip("Thời gian khối băng chớp sáng và tan vỡ khi mở cổng (giây).")]
        public float unlockDuration = 0.24f;
        [Range(0f, 1.2f), Tooltip("Chữ số nảy nhẹ lên chừng này khi vỡ băng.")]
        public float unlockRise = 0.26f;
        [Range(1f, 2f), Tooltip("Tỉ lệ phồng của chữ số lúc vỡ băng.")]
        public float unlockPunch = 1.35f;
        [Range(0f, 1f), Tooltip("Độ chớp sáng trắng của khối băng và bệ cổng khi vừa mở.")]
        public float unlockFlash = 0.72f;
        [Range(0.1f, 1.5f), Tooltip("Thời gian bệ cổng chuyển từ màu khóa về màu gốc (giây).")]
        public float colorRestoreDuration = 0.38f;
    }
}
