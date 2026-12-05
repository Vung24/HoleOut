using System;
using HoleOut.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>Popup chung có thẻ: hết chỗ trên khay (thêm khay/chơi lại). Nạp từ prefab qua Addressables.</summary>
    public sealed class GameplayPopup : MonoBehaviour
    {
        [SerializeField] GameObject _panel;
        [SerializeField] TMP_Text _panelTitle, _panelBody;
        [SerializeField] Button _primary, _secondary;
        [SerializeField] TMP_Text _primaryText, _secondaryText;
        [SerializeField] Image _primaryImage;
        [SerializeField] Color _primaryColor = new Color32(119, 88, 204, 255);
        [SerializeField] Color _disabledPrimaryColor = new Color32(170, 170, 190, 255);

        [Tooltip("Thẻ popup; khi chỉ có một nút, thẻ thu ngắn bằng khoảng cách giữa hai nút xếp dọc.")]
        [SerializeField] RectTransform _card;
        [Tooltip("Icon đồng hồ trên nút chính, chỉ hiện ở popup hết giờ.")]
        [SerializeField] GameObject _primaryIcon;
        [Tooltip("Lề trái chữ nút chính khi có icon, để icon và chữ cân giữa nút.")]
        [SerializeField] float _primaryIconTextOffset = 64f;

        Action _onPrimary, _onSecondary;
        RectTransform _primaryRect, _secondaryRect;
        Vector2 _primaryBasePos, _secondaryBasePos, _cardBaseSize;

        public bool Visible => _panel != null && _panel.activeSelf;

        /// <summary>Khung nút chính hoặc nút phụ, làm điểm bắt đầu cho hiệu ứng coin bay.</summary>
        public RectTransform ButtonRect(bool primary) => (RectTransform)(primary ? _primary : _secondary).transform;

        public void Bind(Action<Button, UnityAction> bind)
        {
            bind(_primary, () => _onPrimary?.Invoke());
            bind(_secondary, () => _onSecondary?.Invoke());
        }

        public void ShowWaves(int waveCount)
        {
            Show("Multiple Waves!", $"This level has {waveCount} block waves.\nClear the board to bring in the next wave.",
                "Play", true, Hide, null, null);
        }

        public void ShowJammed(bool canContinue, Action onContinue, Action onRetry)
        {
            Show("Out of Space!", canContinue ? "The tray is full.\nAdd 1 slot to keep playing?" : "The tray is full and no more slots can be added.",
                canContinue ? "Extra Slot" : "Maxed Out", canContinue, onContinue, "Retry", onRetry);
        }

        /// <summary>Hiện lựa chọn gia hạn theo quyền do controller cung cấp; popup chỉ phát callback khi bấm.</summary>
        public void ShowTimeUp(int extraSeconds, bool canExtend, Action onExtend, Action onRetry)
        {
            Show("Time's Up!", canExtend ? $"You ran out of time!\nAdd {extraSeconds} seconds to keep playing?" : "You ran out of time!",
                canExtend ? $"+{extraSeconds}s" : "No More Time", canExtend, onExtend, "Retry", onRetry, canExtend);
        }

        public void Hide()
        {
            if (Visible) _panel.SetActive(false);
        }

        void Show(string title, string body, string primary, bool primaryEnabled, Action onPrimary, string secondary, Action onSecondary, bool primaryIcon = false)
        {
            _panelTitle.text = title;
            _panelBody.text = body;
            _primaryText.text = primary;
            bool icon = primaryIcon && _primaryIcon;
            if (_primaryIcon) _primaryIcon.SetActive(icon);
            var margin = _primaryText.margin;
            margin.x = icon ? _primaryIconTextOffset : 0f;
            _primaryText.margin = margin;
            _primaryImage.color = primaryEnabled ? _primaryColor : _disabledPrimaryColor;
            _primary.interactable = primaryEnabled;

            if (!_primaryRect)
            {
                _primaryRect = (RectTransform)_primary.transform;
                _secondaryRect = (RectTransform)_secondary.transform;
                _primaryBasePos = _primaryRect.anchoredPosition;
                _secondaryBasePos = _secondaryRect.anchoredPosition;
                if (_card) _cardBaseSize = _card.sizeDelta;
            }

            bool hasSecondary = secondary != null;
            _secondary.gameObject.SetActive(hasSecondary);
            // Hai nút xếp dọc: thiếu nút phụ thì nút chính xuống chỗ nút phụ và thẻ ngắn lại tương ứng.
            _primaryRect.anchoredPosition = hasSecondary ? _primaryBasePos : _secondaryBasePos;
            if (_card)
                _card.sizeDelta = hasSecondary ? _cardBaseSize
                    : _cardBaseSize - new Vector2(0, Mathf.Abs(_primaryBasePos.y - _secondaryBasePos.y));
            if (hasSecondary) _secondaryText.text = secondary;
            _onPrimary = onPrimary;
            _onSecondary = onSecondary;
            _panel.SetActive(true);
        }
    }
}
