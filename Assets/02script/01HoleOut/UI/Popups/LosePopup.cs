using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Popup thua giữa màn: hết chỗ trên khay (thêm chỗ/chơi lại) hoặc hết giờ (cộng giờ/chơi lại). Nạp từ prefab qua Addressables.
    /// Hết chỗ thì thẻ hiện trễ một nhịp để người chơi thấy khay đầy trước, có chip chỉ vào khay.
    /// Giữ ngón tay ở vùng ngoài thẻ thì thẻ mờ đi để xem bàn; nhả tay thẻ hiện lại.
    /// Popup chỉ hiển thị và phát callback; quyền thêm chỗ/cộng giờ do controller quyết định.
    /// </summary>
    public sealed class LosePopup : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [Tooltip("Gốc popup: bật/tắt cả popup. Ảnh trên gốc là lớp chặn chạm trong suốt.")]
        [SerializeField] GameObject _panel;
        [Tooltip("Nhóm lớp tối + gợi ý; mờ đi cùng thẻ khi giữ để xem bàn. Bật trễ ở popup hết chỗ.")]
        [SerializeField] CanvasGroup _shade;
        [Tooltip("Thẻ popup (nằm trên lớp tối); mờ và bật trễ cùng nhóm lớp tối.")]
        [SerializeField] CanvasGroup _card;
        [Tooltip("Lớp tối: chạm giữ vào đây (vùng ngoài thẻ) để xem bàn.")]
        [SerializeField] Graphic _dim;

        [Header("Thẻ")]
        [SerializeField] TMP_Text _title;
        [SerializeField] TMP_Text _headline, _note;
        [Tooltip("Khay thu nhỏ trong ô nội dung (popup hết chỗ).")]
        [SerializeField] GameObject _trayPreview;
        [Tooltip("Các đĩa slot của khay thu nhỏ, theo thứ tự trái sang phải.")]
        [SerializeField] Image[] _traySlots = Array.Empty<Image>();
        [Tooltip("Ô slot sẽ được thêm (nét đứt xanh), chỉ hiện khi còn thêm được.")]
        [SerializeField] GameObject _newSlot;
        [Tooltip("Màu đĩa slot trống.")]
        [SerializeField] Color _emptySlotColor = new Color32(26, 22, 80, 255);
        [Tooltip("Hình đồng hồ trong ô nội dung (popup hết giờ).")]
        [SerializeField] GameObject _clockArt;

        [Header("Nút")]
        [SerializeField] Button _primary, _secondary;
        [SerializeField] TMP_Text _primaryText, _secondaryText;
        [SerializeField] Image _primaryImage;
        [SerializeField] Sprite _primarySprite, _disabledPrimarySprite;
        [Tooltip("Huy hiệu quảng cáo ở góc trên phải nút chính.")]
        [SerializeField] GameObject _adBadge;
        [Tooltip("Cỡ mỗi nút khi hai nút xếp ngang.")]
        [SerializeField] Vector2 _buttonSize = new Vector2(364, 150);
        [SerializeField, Min(0)] float _buttonGap = 20;
        [Tooltip("Bề ngang nút chính khi chỉ có một nút.")]
        [SerializeField, Min(0)] float _singleButtonWidth = 480;

        [Header("Xem bàn")]
        [Tooltip("Nhãn hiện khi đang giữ xem bàn.")]
        [SerializeField] CanvasGroup _peekLabel;
        [Tooltip("Thời gian thẻ mờ đi/hiện lại khi giữ/nhả.")]
        [SerializeField, Min(0.01f)] float _peekFade = 0.15f;
        [Tooltip("Nhịp cho thấy khay đầy trước khi thẻ hết chỗ hiện ra (giây).")]
        [SerializeField, Min(0)] float _jamRevealDelay = 0.8f;

        const int NoPointer = int.MinValue;
        Action _onPrimary, _onSecondary;
        bool _revealed, _peeking;
        float _revealAt;
        int _pointerId = NoPointer;

        public bool Visible => _panel != null && _panel.activeSelf;

        /// <summary>Khung nút chính hoặc nút phụ, làm điểm bắt đầu cho hiệu ứng coin bay.</summary>
        public RectTransform ButtonRect(bool primary) => (RectTransform)(primary ? _primary : _secondary).transform;

        public void Bind(Action<Button, UnityAction> bind)
        {
            bind(_primary, () => _onPrimary?.Invoke());
            bind(_secondary, () => _onSecondary?.Invoke());
        }

        /// <param name="slotColors">Màu hố theo từng chỗ trên khay; <see cref="Color.clear"/> = chỗ trống.</param>
        public void ShowJammed(bool canContinue, IReadOnlyList<Color> slotColors, Action onContinue, Action onRetry)
        {
            SetArt(tray: true, clock: false);
            for (int i = 0; i < _traySlots.Length; i++)
            {
                bool used = slotColors != null && i < slotColors.Count;
                _traySlots[i].gameObject.SetActive(used);
                if (used) _traySlots[i].color = slotColors[i].a > 0 ? slotColors[i] : _emptySlotColor;
            }
            if (_newSlot) _newSlot.SetActive(canContinue);
            Show("Out of Space!", "The tray is full!", canContinue ? "Add 1 slot to keep playing" : "No more slots left",
                canContinue ? "Add Slot" : "Maxed Out", canContinue, false, onContinue, "Retry", onRetry, _jamRevealDelay);
        }

        /// <summary>Hiện lựa chọn gia hạn theo quyền do controller cung cấp; popup chỉ phát callback khi bấm.</summary>
        public void ShowTimeUp(int extraSeconds, bool canExtend, Action onExtend, Action onRetry)
        {
            SetArt(tray: false, clock: true);
            Show("Time's Up!", "You ran out of time!", canExtend ? $"Add {extraSeconds}s to keep playing" : "No more time left",
                canExtend ? $"+{extraSeconds}s" : "No More Time", canExtend, canExtend, onExtend, "Retry", onRetry, 0);
        }

        public void Hide()
        {
            if (Visible) _panel.SetActive(false);
        }

        void SetArt(bool tray, bool clock)
        {
            if (_trayPreview) _trayPreview.SetActive(tray);
            if (_clockArt) _clockArt.SetActive(clock);
        }

        void Show(string title, string headline, string note, string primary, bool primaryEnabled, bool primaryAd, Action onPrimary,
            string secondary, Action onSecondary, float revealDelay)
        {
            _title.text = title;
            _headline.text = headline;
            _note.text = note;
            _primaryText.text = primary;
            if (_primaryImage) _primaryImage.sprite = primaryEnabled || !_disabledPrimarySprite ? _primarySprite : _disabledPrimarySprite;
            _primary.interactable = primaryEnabled;
            if (_adBadge) _adBadge.SetActive(primaryAd);

            bool hasSecondary = secondary != null;
            _secondary.gameObject.SetActive(hasSecondary);
            if (hasSecondary) _secondaryText.text = secondary;
            LayoutButtons(hasSecondary);
            _onPrimary = onPrimary;
            _onSecondary = onSecondary;

            _peeking = false;
            _pointerId = NoPointer;
            _revealed = revealDelay <= 0;
            _revealAt = Time.unscaledTime + revealDelay;
            SetFade(1);
            // Thẻ bật trễ thì hoạt cảnh mở (PopupAnim trên nhóm lớp tối) phát đúng lúc thẻ hiện.
            SetLayersActive(_revealed);
            _panel.SetActive(true);
            Refresh();
        }

        /// <summary>Hai nút xếp ngang bằng nhau (nút phụ bên trái); một nút thì nút chính nằm giữa.</summary>
        void LayoutButtons(bool pair)
        {
            var primary = (RectTransform)_primary.transform;
            float y = primary.anchoredPosition.y;
            if (pair)
            {
                float offset = (_buttonSize.x + _buttonGap) / 2;
                var secondary = (RectTransform)_secondary.transform;
                secondary.sizeDelta = _buttonSize;
                secondary.anchoredPosition = new Vector2(-offset, y);
                primary.sizeDelta = _buttonSize;
                primary.anchoredPosition = new Vector2(offset, y);
            }
            else
            {
                primary.sizeDelta = new Vector2(_singleButtonWidth, _buttonSize.y);
                primary.anchoredPosition = new Vector2(0, y);
            }
        }

        void Update() => Refresh();

        void Refresh()
        {
            if (!Visible) return;
            if (!_revealed && Time.unscaledTime >= _revealAt)
            {
                _revealed = true;
                // Đang giữ xem bàn lúc thẻ tới lượt hiện: thẻ chờ tới khi nhả tay.
                SetFade(_peeking ? 0 : 1);
                SetLayersActive(true);
            }
            if (_revealed)
            {
                SetFade(Mathf.MoveTowards(_shade.alpha, _peeking ? 0 : 1, Time.unscaledDeltaTime / _peekFade));
            }
            if (_peekLabel) _peekLabel.alpha = _revealed ? 1 - _shade.alpha : 0;
        }

        void SetLayersActive(bool active)
        {
            _shade.gameObject.SetActive(active);
            _card.gameObject.SetActive(active);
        }

        void SetFade(float alpha)
        {
            _shade.alpha = _card.alpha = alpha;
            // Thẻ đang mờ thì nút không nhận bấm, tránh bấm nhầm lúc vừa nhả tay.
            _card.interactable = alpha > 0.99f;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != NoPointer) return;
            // Chỉ vùng ngoài thẻ (lớp tối, hoặc lớp chặn khi thẻ chưa hiện) mới mở xem bàn.
            var hit = eventData.pointerCurrentRaycast.gameObject;
            if (hit != _panel && (!_dim || hit != _dim.gameObject)) return;
            _pointerId = eventData.pointerId;
            _peeking = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            _pointerId = NoPointer;
            _peeking = false;
        }

        void OnDisable()
        {
            _pointerId = NoPointer;
            _peeking = false;
        }
    }
}
