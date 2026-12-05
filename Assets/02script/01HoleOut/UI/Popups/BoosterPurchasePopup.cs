using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Bảng mua thêm lượt booster: tiêu đề, icon booster lớn trên nền kem kèm mô tả, nút nhận miễn phí và nút mua bằng coin.
    /// Chỉ hiển thị; trừ coin và cộng lượt do <see cref="BoosterController"/> làm qua <c>onPurchase</c>.
    /// </summary>
    public class BoosterPurchasePopup : MonoBehaviour
    {
        [SerializeField] GameObject _root;
        [SerializeField] TMP_Text _title, _description, _price;
        [SerializeField] Image _icon;
        [Tooltip("Icon theo thứ tự BoosterType: Lift, ExtraSlot, Magnet.")]
        [SerializeField] Sprite[] _icons = Array.Empty<Sprite>();
        [SerializeField] Button _buy, _free, _close;
        [SerializeField] Image _buyImage;
        [SerializeField] Sprite _buySprite, _buyDisabledSprite;

        Action _onPurchase, _onFree;
        RectTransform _buyRect;
        Vector2 _buyPos;

        public bool Visible => _root && _root.activeSelf;

        /// <summary>Gắn nút qua hàm của HUD để dùng chung tiếng bấm.</summary>
        public void Bind(Action<Button, UnityAction> bind)
        {
            bind(_buy, () => Run(_onPurchase));
            bind(_free, () => Run(_onFree));
            bind(_close, Hide);
            _buyRect = (RectTransform)_buy.transform;
            _buyPos = _buyRect.anchoredPosition;
        }

        /// <param name="onFree">Nhận miễn phí (ví dụ xem quảng cáo); null thì ẩn nút và đưa nút mua ra giữa.</param>
        public void Show(BoosterType type, int price, bool affordable, Action onPurchase, Action onFree = null)
        {
            int i = (int)type;
            _title.text = Title(type);
            _description.text = Describe(type);
            if (i >= 0 && i < _icons.Length && _icons[i]) _icon.sprite = _icons[i];
            _price.text = price.ToString();
            _buy.interactable = affordable;
            if (_buyImage && _buySprite && _buyDisabledSprite) _buyImage.sprite = affordable ? _buySprite : _buyDisabledSprite;
            _onPurchase = onPurchase;
            _onFree = onFree;
            bool free = onFree != null;
            _free.gameObject.SetActive(free);
            _buyRect.anchoredPosition = free ? _buyPos : new Vector2(0, _buyPos.y);
            _root.SetActive(true);
        }

        public void Hide()
        {
            if (Visible) _root.SetActive(false);
        }

        void Run(Action action)
        {
            Hide();
            action?.Invoke();
        }

        static string Title(BoosterType type) => type switch
        {
            BoosterType.Lift => "Gate Pass",
            BoosterType.ExtraSlot => "Extra Slot",
            _ => "Magnet"
        };

        static string Describe(BoosterType type) => type switch
        {
            BoosterType.Lift => "Send a block straight to the gate!",
            BoosterType.ExtraSlot => "Add one more tray slot!",
            _ => "Instantly pull matching characters!"
        };
    }
}
