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
        [SerializeField, Tooltip("Icon riêng bên trong khung booster.")]
        Image _iconImage;
        [SerializeField] GameObject _countBadge;
        [SerializeField] TMP_Text _count;
        [Tooltip("Nền huy hiệu khi còn lượt và khi hết lượt nhưng mua được (đã có dấu + trong ảnh).")]
        [SerializeField] Image _countImage;
        [SerializeField] Sprite _countSprite, _buySprite;
        [Header("Khoảng hiển thị badge")]
        [SerializeField] Vector2 _badgePosition = new Vector2(66, 66);
        [Tooltip("Cỡ ảnh đỏ đã bù lề trong suốt để phần hình bằng badge xanh.")]
        [SerializeField] Vector2 _countBadgeSize = new Vector2(70.65f, 73.98f);
        [SerializeField] Vector2 _countBadgeOffset = new Vector2(0.63f, -2.46f);
        [SerializeField] Vector2 _buyBadgeSize = new Vector2(56, 56);
        [SerializeField] GameObject _lockBadge;
        [SerializeField] TMP_Text _lockLevel;
        [SerializeField] GameObject _selected;
        [SerializeField] CanvasGroup _group;

        [Tooltip("Thời gian nhịp nảy khi icon booster mới bay về nút (giây).")]
        [SerializeField, Min(0.05f)] float _popTime = 0.35f;
        [Tooltip("Độ phồng tối đa của nhịp nảy (0.12 = to thêm 12%).")]
        [SerializeField, Range(0, 0.15f)] float _popAmount = 0.12f;

        public RectTransform Face => _face;
        public RectTransform Icon => _iconImage.rectTransform;

        // Ảnh khung trên _face; icon con cùng nảy và bay theo khung.
        Image _faceImage;
        // Canvas con để nút vẽ nổi trên lớp tối của hướng dẫn; chỉ tạo khi cần làm sáng nút.
        Canvas _spotlight;
        bool _hidden;
        float _popAt = float.NegativeInfinity;
        Vector3 _faceScale;
        bool _faceScaleReady;
        // Số đang hiện: HUD gọi Show mỗi frame, chỉ tạo chuỗi mới khi số đổi.
        int _shownCount = int.MinValue, _shownUnlock = int.MinValue;

        /// <summary>Ẩn nút trong lúc icon booster mới đang bay về; hiện lại thì nảy một nhịp.</summary>
        public void SetHidden(bool hidden)
        {
            if (_hidden && !hidden) _popAt = Time.unscaledTime;
            _hidden = hidden;
        }

        /// <summary>Vẽ nút nổi trên lớp tối của hướng dẫn (dùng khi chỉ người chơi bấm booster).</summary>
        public void SetSpotlight(bool on)
        {
            if (!on && !_spotlight) return;
            if (!_spotlight)
            {
                _spotlight = gameObject.AddComponent<Canvas>();
                // Canvas lồng có thứ tự riêng chỉ nhận chạm khi có raycaster riêng.
                gameObject.AddComponent<GraphicRaycaster>();
            }
            _spotlight.overrideSorting = on;
            if (on && _spotlight.rootCanvas) _spotlight.sortingOrder = _spotlight.rootCanvas.sortingOrder + 1;
        }

        /// <param name="unlockLevel">Màn mở khóa; chỉ hiện khi <paramref name="locked"/>.</param>
        /// <param name="buyable">Hết lượt nhưng mua được bằng coin: huy hiệu đổi sang ảnh mua thêm và nút vẫn bấm được.</param>
        public void Show(bool locked, int unlockLevel, int count, bool usable, bool selected, bool buyable = false)
        {
            if (!_faceScaleReady) { _faceScale = _face.localScale; _faceScaleReady = true; }
            if (_lockBadge.activeSelf != locked) _lockBadge.SetActive(locked);
            if (_countBadge.activeSelf == locked) _countBadge.SetActive(!locked);
            if (locked)
            {
                if (unlockLevel != _shownUnlock) { _shownUnlock = unlockLevel; SetText(_lockLevel, "Level " + unlockLevel); }
            }
            else
            {
                bool buy = count <= 0 && buyable;
                if (count != _shownCount) { _shownCount = count; SetText(_count, count.ToString()); }
                if (_count.enabled == buy) _count.enabled = !buy;
                var sprite = buy ? _buySprite : _countSprite;
                if (_countImage && sprite && _countImage.sprite != sprite) _countImage.sprite = sprite;
                if (_countImage)
                {
                    var badge = _countImage.rectTransform;
                    // Chỉ ghi khi đổi để canvas không phải dựng lại mỗi frame.
                    SetSize(badge, buy ? _buyBadgeSize : _countBadgeSize);
                    SetPosition(badge, _badgePosition + (buy ? Vector2.zero : _countBadgeOffset));
                    SetPosition(_count.rectTransform, buy ? Vector2.zero : -_countBadgeOffset);
                    if (_count.alignment != TextAlignmentOptions.MidlineGeoAligned) _count.alignment = TextAlignmentOptions.MidlineGeoAligned;
                }
            }
            if (!button.interactable) button.interactable = true;
            // Nút khóa: mặt khóa che kín, không lộ ảnh booster phía sau và không làm mờ cả nút.
            if (!_faceImage) _faceImage = _face.GetComponent<Image>();
            if (_faceImage.enabled == locked) _faceImage.enabled = !locked;
            if (_iconImage && _iconImage.enabled == locked) _iconImage.enabled = !locked;
            // Nút luôn nhận chạm; controller kiểm tra điều kiện và báo lý do khi bấm liên tục.
            float alpha = _hidden ? 0 : 1;
            if (_group.alpha != alpha) _group.alpha = alpha;
            if (_selected.activeSelf != selected) _selected.SetActive(selected);
            // Nút đang chọn nhún nhẹ để báo đang chờ chạm mục tiêu.
            float pulse = selected ? 1 + 0.05f * Mathf.Sin(Time.unscaledTime * 8) : 1;
            float pop = (Time.unscaledTime - _popAt) / _popTime;
            if (pop >= 0 && pop < 1) pulse *= 1 + Mathf.Min(_popAmount, 0.15f) * Mathf.Sin(pop * Mathf.PI);
            var scale = _faceScale * pulse;
            if (_face.localScale != scale) _face.localScale = scale;
        }

        static void SetText(TMP_Text t, string s) { if (t.text != s) t.text = s; }
        static void SetSize(RectTransform r, Vector2 v) { if (r.sizeDelta != v) r.sizeDelta = v; }
        static void SetPosition(RectTransform r, Vector2 v) { if (r.anchoredPosition != v) r.anchoredPosition = v; }
    }
}
