using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Ảnh nút Chơi theo cấp khó của màn sắp vào (<see cref="LevelSO.targetTier"/>).
    /// Cấp không có trong danh sách dùng <see cref="_default"/>.
    /// </summary>
    [Serializable]
    internal sealed class PlayButtonSkin
    {
        [Serializable]
        struct Style
        {
            [Tooltip("Các tên cấp dùng kiểu này, trùng DifficultyTier (Khó, Rất khó...).")]
            public string[] tiers;
            public Sprite normal;
            [Tooltip("Ảnh lúc nhấn; để trống thì giữ hiệu ứng màu của Button.")]
            public Sprite pressed;
            [Tooltip("Chữ trên phần lồi phía trên nút (ví dụ HARD); để trống thì ẩn.")]
            public string tag;
        }

        [Tooltip("Kiểu cho màn thường (Dễ, Thường...).")]
        [SerializeField] Style _default;
        [SerializeField] Style[] _styles = Array.Empty<Style>();
        [Tooltip("Chữ cấp khó nằm trên phần lồi phía trên nút.")]
        [SerializeField] TMP_Text _tagLabel;

        public void Apply(Button button, string tier)
        {
            var style = Find(tier);
            if (_tagLabel)
            {
                _tagLabel.text = style.tag;
                _tagLabel.gameObject.SetActive(!string.IsNullOrEmpty(style.tag));
            }
            if (!button || !button.image || !style.normal) return;
            button.image.sprite = style.normal;
            if (!style.pressed) return;
            var state = button.spriteState;
            state.pressedSprite = style.pressed;
            state.highlightedSprite = null;
            state.selectedSprite = null;
            button.spriteState = state;
            button.transition = Selectable.Transition.SpriteSwap;
        }

        Style Find(string tier)
        {
            if (!string.IsNullOrEmpty(tier))
                foreach (var s in _styles)
                    if (s.tiers != null && Array.IndexOf(s.tiers, tier) >= 0) return s;
            return _default;
        }
    }
}
