using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Nút Bật/Tắt cho một tùy chọn trong <see cref="Preferences"/>. Hiển thị bằng chữ Bật/Tắt + màu nút,
    /// hoặc bằng cặp object hình bật/tắt (nút tròn có icon); các phần không gán thì bỏ qua.
    /// </summary>
    public sealed class PreferenceToggle : MonoBehaviour
    {
        [SerializeField] PreferenceKey preference;
        [SerializeField] Button button;
        [SerializeField] TMP_Text value;
        [SerializeField] Color onColor = Color.white;
        [SerializeField] Color offColor = Color.gray;
        [Tooltip("Hình khi đang bật (tùy chọn); khi có cặp hình thì không đổi màu nút.")]
        [SerializeField] GameObject onObject;
        [Tooltip("Hình khi đang tắt (tùy chọn).")]
        [SerializeField] GameObject offObject;

        void Awake() => button.onClick.AddListener(Toggle);
        void OnEnable() => Refresh();

        void Toggle()
        {
            Preferences.Set(preference, !Preferences.Get(preference));
            Refresh();
        }

        void Refresh()
        {
            bool on = Preferences.Get(preference);
            if (value) value.text = on ? "On" : "Off";
            if (onObject || offObject)
            {
                if (onObject) onObject.SetActive(on);
                if (offObject) offObject.SetActive(!on);
            }
            else button.image.color = on ? onColor : offColor;
        }
    }
}
