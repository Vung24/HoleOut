using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>Bong bóng gợi ý (chữ + nút đóng); bản sao dùng làm thông báo nổi vẫn giữ sẵn reference.</summary>
    public sealed class HintBubble : MonoBehaviour
    {
        [SerializeField] TMP_Text text;
        [Tooltip("Nút X: hủy booster đang chờ chọn mục tiêu.")]
        [SerializeField] Button close;

        public TMP_Text Text => text;
        public Button Close => close;

#if UNITY_EDITOR
        public void EditorSetup(TMP_Text label, Button closeButton)
        {
            text = label;
            close = closeButton;
        }
#endif
    }
}
