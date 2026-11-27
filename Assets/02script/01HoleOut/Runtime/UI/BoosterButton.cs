using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>Nút booster trên thanh dưới: chỉ hiển thị trạng thái HUD đưa vào.</summary>
    public class BoosterButton : MonoBehaviour
    {
        public Button button;
        [SerializeField] RectTransform _face;
        [SerializeField] GameObject _countBadge;
        [SerializeField] TMP_Text _count;
        [Tooltip("Nền huy hiệu khi còn lượt và khi hết lượt nhưng mua được (đã có dấu + trong ảnh).")]
        [SerializeField] Image _countImage;
        [SerializeField] Sprite _countSprite, _buySprite;
        [SerializeField] GameObject _lockBadge;
        [SerializeField] TMP_Text _lockLevel;
        [SerializeField] GameObject _selected;
        [SerializeField] CanvasGroup _group;

        public RectTransform Face => _face;

        // Ảnh booster nằm trên chính _face; lấy một lần khi cần.
        Image _faceImage;

        const float DisabledAlpha = 0.55f;

        /// <param name="unlockLevel">Màn mở khóa; chỉ hiện khi <paramref name="locked"/>.</param>
        /// <param name="buyable">Hết lượt nhưng mua được bằng coin: huy hiệu đổi sang ảnh mua thêm và nút vẫn bấm được.</param>
        public void Show(bool locked, int unlockLevel, int count, bool usable, bool selected, bool buyable = false)
        {
            _lockBadge.SetActive(locked);
            _countBadge.SetActive(!locked);
            if (locked) SetText(_lockLevel, "Level " + unlockLevel);
            else
            {
                bool buy = count <= 0 && buyable;
                SetText(_count, count.ToString());
                if (_count.enabled == buy) _count.enabled = !buy;
                var sprite = buy ? _buySprite : _countSprite;
                if (_countImage && sprite && _countImage.sprite != sprite) _countImage.sprite = sprite;
            }
            button.interactable = true;
            // Nút khóa: mặt khóa che kín, không lộ ảnh booster phía sau và không làm mờ cả nút.
            if (!_faceImage) _faceImage = _face.GetComponent<Image>();
            if (_faceImage.enabled == locked) _faceImage.enabled = !locked;
            bool available = (count > 0 || buyable) && (usable || selected);
            _group.alpha = locked || available ? 1 : DisabledAlpha;
            if (_selected.activeSelf != selected) _selected.SetActive(selected);
            // Nút đang chọn nhún nhẹ để báo đang chờ chạm mục tiêu.
            float pulse = selected ? 1 + 0.05f * Mathf.Sin(Time.unscaledTime * 8) : 1;
            _face.localScale = Vector3.one * pulse;
        }

        static void SetText(TMP_Text t, string s) { if (t.text != s) t.text = s; }
    }
}
