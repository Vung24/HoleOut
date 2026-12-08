using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Màn thông báo không có thẻ: tiêu đề lớn, hình minh họa ở giữa, tên nổi bật, dòng phụ, mô tả và một hoặc hai nút.
    /// Dùng cho bảng thắng (phần thưởng coin) và thông báo mở khóa booster. Chỉ hiển thị; luật do nơi gọi xử lý.
    /// </summary>
    public class ShowcasePopup : MonoBehaviour
    {
        [SerializeField] GameObject _root;
        [SerializeField] TMP_Text _title, _heading, _subheading, _body;
        [SerializeField] Image _art;
        [Tooltip("Nhóm phần thưởng của bảng thắng: chữ Phần thưởng và đống vàng; thay cho hình và chữ thường.")]
        [SerializeField] GameObject _reward;
        [Tooltip("Đống vàng: điểm xuất phát của coin bay về bộ đếm.")]
        [SerializeField] RectTransform _rewardCoins;
        [Tooltip("Icon booster (không nền) theo thứ tự BoosterType: Lift, ExtraSlot, Magnet.")]
        [SerializeField] Sprite[] _boosterArt = Array.Empty<Sprite>();
        [Tooltip("Icon cơ chế khối theo thứ tự BlockMechanic: Ice, Axis, Mystery, Layered.")]
        [SerializeField] Sprite[] _mechanicArt = Array.Empty<Sprite>();
        [Tooltip("Hiệu ứng sáng phía sau icon, chỉ bật ở bảng mở khóa booster hoặc cơ chế mới.")]
        [SerializeField] GameObject _boosterGlow;
        [SerializeField] Button _primary, _secondary;
        [SerializeField] TMP_Text _primaryText, _secondaryText;
        [Tooltip("Nội dung nút nhận x2 (chữ, icon coin, số coin, nhãn quảng cáo); thay chữ thường của nút phụ.")]
        [SerializeField] GameObject _claimDouble;
        [SerializeField] TMP_Text _claimDoubleAmount;

        Action _onPrimary, _onSecondary;
        RectTransform _primaryRect;
        Vector2 _primaryPos;

        public bool Visible => _root && _root.activeSelf;

        /// <summary>Điểm coin bay đi: đống vàng nếu có, không thì nút vừa bấm.</summary>
        public RectTransform CoinSource(bool primary) =>
            _rewardCoins ? _rewardCoins : (RectTransform)(primary ? _primary : _secondary).transform;

        /// <summary>Khóa hai nút trong lúc coin đang bay để không bấm lặp.</summary>
        public void SetButtonsInteractable(bool value)
        {
            _primary.interactable = value;
            _secondary.interactable = value;
        }

        public void Bind(Action<Button, UnityAction> bind)
        {
            bind(_primary, () => _onPrimary?.Invoke());
            bind(_secondary, () => _onSecondary?.Invoke());
            _primaryRect = (RectTransform)_primary.transform;
            _primaryPos = _primaryRect.anchoredPosition;
        }

        /// <summary>Bảng thắng: có coin thì nút chính nhận thường, nút phụ nhận x2; không có coin thì Màn tiếp/Chơi lại.</summary>
        public void ShowWon(int coins, int doubledCoins, Action<bool> onClaim, Action onNext, Action onRetry)
        {
            if (coins > 0)
            {
                Show("Complete!", null, null, null, null,
                    "Continue", () => onClaim(false), "", () => onClaim(true), true);
                if (_claimDoubleAmount) _claimDoubleAmount.text = doubledCoins.ToString();
            }
            else
                Show("Complete!", null, null, null, "The whole crowd made it home!",
                    "Next Level", onNext, "Retry", onRetry);
        }

        /// <param name="onContinue">Gọi khi bấm Tiếp tục, trước khi bảng đóng, kèm hình icon để làm bản sao bay về thanh.</param>
        public void ShowBoosterUnlocked(BoosterType type, Action<RectTransform> onContinue)
        {
            int i = (int)type;
            var art = i >= 0 && i < _boosterArt.Length ? _boosterArt[i] : null;
            Show(BoosterName(type), art, null, "New Booster Unlocked!", BoosterUse(type), "Continue", () =>
            {
                onContinue?.Invoke(_art.gameObject.activeSelf ? (RectTransform)_art.transform : null);
                Hide();
            }, null, null);
            if (_boosterGlow) _boosterGlow.SetActive(art);
        }

        /// <param name="onContinue">Gọi khi bấm Tiếp tục, trước khi bảng đóng, kèm hình icon (null nếu thiếu) để làm bản sao bay về khối.</param>
        public void ShowMechanicUnlocked(BlockMechanic mechanic, Action<RectTransform> onContinue)
        {
            int i = (int)mechanic;
            var art = i >= 0 && i < _mechanicArt.Length ? _mechanicArt[i] : null;
            Show(MechanicName(mechanic), art, null, "New Feature Unlocked!", MechanicUse(mechanic), "Continue", () =>
            {
                onContinue?.Invoke(_art.gameObject.activeSelf ? (RectTransform)_art.transform : null);
                Hide();
            }, null, null);
            if (_boosterGlow) _boosterGlow.SetActive(art);
        }

        public void Hide()
        {
            if (Visible) _root.SetActive(false);
        }

        void Show(string title, Sprite art, string heading, string subheading, string body,
            string primary, Action onPrimary, string secondary, Action onSecondary, bool reward = false)
        {
            _title.text = title;
            if (_reward) _reward.SetActive(reward);
            if (_boosterGlow) _boosterGlow.SetActive(false);
            SetButtonsInteractable(true);
            SetText(_heading, heading);
            SetText(_subheading, subheading);
            SetText(_body, body);
            _art.gameObject.SetActive(art);
            if (art) _art.sprite = art;

            _primaryText.text = primary;
            bool hasSecondary = secondary != null;
            _secondary.gameObject.SetActive(hasSecondary);
            if (hasSecondary) _secondaryText.text = secondary;
            _secondaryText.gameObject.SetActive(!reward);
            if (_claimDouble) _claimDouble.SetActive(reward);
            _primaryRect.anchoredPosition = hasSecondary ? _primaryPos : new Vector2(0, _primaryPos.y);
            _onPrimary = onPrimary;
            _onSecondary = onSecondary;
            _root.SetActive(true);
        }

        static void SetText(TMP_Text text, string value)
        {
            if (!text) return;
            text.gameObject.SetActive(!string.IsNullOrEmpty(value));
            text.text = value;
        }

        static string BoosterName(BoosterType type) => type switch
        {
            BoosterType.Lift => "Gate Pass",
            BoosterType.ExtraSlot => "Extra Slot",
            _ => "Magnet"
        };

        static string BoosterUse(BoosterType type) => type switch
        {
            BoosterType.Lift => "Tap a block to send it straight to the gate",
            BoosterType.ExtraSlot => "Open one more tray slot",
            _ => "Tap a hole to pull matching characters"
        };

        static string MechanicName(BlockMechanic mechanic) => mechanic switch
        {
            BlockMechanic.Ice => "Frozen Block",
            BlockMechanic.Axis => "Arrow Block",
            BlockMechanic.Layered => "Layered Block",
            _ => "Mystery Block"
        };

        static string MechanicUse(BlockMechanic mechanic) => mechanic switch
        {
            BlockMechanic.Ice => "Exit other blocks to crack and melt the ice",
            BlockMechanic.Axis => "Slides only along the direction of its arrows",
            BlockMechanic.Layered => "Exits twice: outer color first, then the inner color",
            _ => "Clear space around it to reveal its color"
        };
    }
}
