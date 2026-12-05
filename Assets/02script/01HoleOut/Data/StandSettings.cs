using System;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Thông số diễn của nhân vật đã có đường ra hố: nhổm khi chưa có hố cùng màu, đứng hẳn và nhún khi có,
    /// bật dậy bằng lò xo, thở và đung đưa lệch nhịp, quay về phía khay chờ, thỉnh thoảng nhảy tưng.
    /// Chỉ là hiển thị, không ảnh hưởng luật chơi.
    /// </summary>
    [Serializable]
    public class StandSettings
    {
        [Header("Nhân vật đứng chờ")]
        [Range(0.3f, 1), Tooltip("Mức đứng khi chưa có hố cùng màu (1 = đứng hẳn).")]
        public float waitingHeight = 0.6f;
        [Range(0, 30), Tooltip("Góc ngả người về phía khay chờ khi đang ngóng (độ).")]
        public float waitingLean = 10f;
        [Range(0, 1), Tooltip("Người chơi đang kéo khối cùng màu: con đang ngóng (chưa có hố) bật lên mức đứng này, "
            + "đứng thẳng nhìn về khay và nhún như đã có hố; thả khối thì ngồi về mức ngóng. 0 = tắt.")]
        public float dragHopeHeight = 1f;

        [Min(1), Tooltip("Độ cứng lò xo khi bật dậy/ngồi xuống: lớn thì nhanh.")]
        public float springStiffness = 170f;
        [Min(0), Tooltip("Độ tắt dần của lò xo: nhỏ thì vọt quá đà nhiều.")]
        public float springDamping = 13f;
        [Range(0, 0.1f), Tooltip("Mức co giãn theo vận tốc lò xo (dẹt khi lấy đà, vươn dài khi bật).")]
        public float springStretch = 0.04f;

        [Range(0, 0.1f), Tooltip("Biên độ thở (co giãn trục dọc).")]
        public float breathAmount = 0.03f;
        [Min(0), Tooltip("Tốc độ thở (rad/giây).")]
        public float breathSpeed = 2.6f;
        [Range(0, 15), Tooltip("Biên độ đung đưa hai bên (độ).")]
        public float swayAngle = 4f;
        [Min(0), Tooltip("Tốc độ đung đưa (rad/giây).")]
        public float swaySpeed = 1.7f;

        [Range(0, 0.3f), Tooltip("Độ cao nhún hăng hái khi đã có hố cùng màu (tính theo ô).")]
        public float eagerHop = 0.04f;
        [Min(0), Tooltip("Tốc độ nhún hăng hái (rad/giây).")]
        public float eagerSpeed = 9f;

        [Range(0, 60), Tooltip("Góc ngó nghiêng tối đa sang hai bên (độ).")]
        public float lookAngle = 35f;
        [Min(0), Tooltip("Tốc độ quay đầu sang hướng ngó mới.")]
        public float lookSharpness = 6f;
        [Min(0.1f), Tooltip("Thời gian giữ mỗi hướng ngó trước khi đổi (giây).")]
        public float glanceInterval = 1.6f;

        [Tooltip("Khoảng thời gian ngẫu nhiên giữa hai lần nhảy tưng của một con (giây). x = 0 để tắt.")]
        public Vector2 hopInterval = new Vector2(8f, 15f);
        [Min(0.05f), Tooltip("Thời gian một cú nhảy tưng (giây).")]
        public float hopDuration = 0.45f;
        [Range(0, 0.5f), Tooltip("Độ cao nhảy tưng (tính theo ô).")]
        public float hopHeight = 0.16f;

        [Header("Phản ứng đám đông")]
        [Range(0, 0.5f), Tooltip("Một con rời tranh: các con quanh đó nhún lan ra (độ cao tính theo ô). 0 = tắt.")]
        public float flinchHeight = 0.14f;
        [Min(0), Tooltip("Bán kính gợn khi một con rời tranh (ô).")]
        public float flinchRadius = 2.5f;
        [Range(0, 1), Tooltip("Hố đầy: mọi con cùng màu còn trong tranh cùng nhảy reo (độ cao tính theo ô). 0 = tắt.")]
        public float cheerHeight = 0.4f;
        [Min(0.05f), Tooltip("Thời gian một cú nhún phản ứng (giây).")]
        public float reactDuration = 0.32f;
        [Min(0), Tooltip("Độ trễ lan theo khoảng cách (giây mỗi ô), tạo cảm giác gợn sóng.")]
        public float reactDelayPerCell = 0.04f;
    }
}
