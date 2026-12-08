using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Tab chọn màn trong bảng Cài đặt: lưới nút số màn, bấm để nhảy thẳng tới màn đó.
    /// Mỗi nút lấy kiểu theo cấp khó của màn (<see cref="LevelSO.targetTier"/>); nút được tạo từ <see cref="_itemTemplate"/> khi mở tab.
    /// </summary>
    [Serializable]
    internal sealed class LevelSelectView
    {
        [Serializable]
        struct TierStyle
        {
            [Tooltip("Các tên cấp dùng kiểu này, trùng DifficultyTier (Dễ, Thường, Khó...).")]
            public string[] tiers;
            public Sprite tile;
            [Tooltip("Hiện huy hiệu khó ở góc nút.")]
            public bool badge;
        }

        [Tooltip("Nút mở tab (ví dụ nhãn Level trong bảng).")]
        [SerializeField] Button _open;
        [Tooltip("Gốc tab chọn màn; ẩn khi không dùng.")]
        [SerializeField] GameObject _panel;
        [SerializeField] Button _close;
        [Tooltip("Nơi chứa các nút màn (content của ScrollRect, có GridLayoutGroup).")]
        [SerializeField] RectTransform _content;
        [Tooltip("Mẫu nút màn: Button có TMP_Text con và (tùy chọn) con tên Badge; để tắt trong scene.")]
        [SerializeField] Button _itemTemplate;
        [Tooltip("Kiểu nút theo cấp khó; cấp không có trong danh sách dùng ảnh của mẫu nút.")]
        [SerializeField] TierStyle[] _styles = Array.Empty<TierStyle>();
        [Tooltip("Phóng to nút của màn đang chơi.")]
        [SerializeField, Min(1)] float _currentScale = 1.18f;

        readonly List<Button> _items = new();
        IReadOnlyList<string> _tiers = Array.Empty<string>();
        Action<int> _onSelect;
        Action<Button, UnityAction> _bind;
        int _current = -1;
        Sprite _defaultTile;

        public bool Visible => _panel && _panel.activeSelf;

        public void Bind(Action<Button, UnityAction> bind, Action<int> onSelect)
        {
            _onSelect = onSelect;
            _bind = bind;
            if (_itemTemplate)
            {
                _itemTemplate.gameObject.SetActive(false);
                if (_itemTemplate.image) _defaultTile = _itemTemplate.image.sprite;
            }
            if (_panel) _panel.SetActive(false);
            bind(_open, Show);
            bind(_close, Hide);
        }

        /// <summary>Cấp khó của từng màn theo thứ tự chơi; số phần tử là số màn.</summary>
        public void SetTiers(IReadOnlyList<string> tiers)
        {
            _tiers = tiers ?? Array.Empty<string>();
            if (Visible) Refresh();
        }

        /// <summary>Màn đang chơi (chỉ số từ 0).</summary>
        public void SetCurrent(int index)
        {
            _current = index;
            if (Visible) Refresh();
        }

        void Show()
        {
            if (!_panel || !_content || !_itemTemplate || _tiers.Count == 0) return;
            _panel.SetActive(true);
            Refresh();
        }

        public void Hide()
        {
            if (Visible) _panel.SetActive(false);
        }

        void Refresh()
        {
            int count = _tiers.Count;
            while (_items.Count < count)
            {
                int index = _items.Count;
                var item = UnityEngine.Object.Instantiate(_itemTemplate, _content);
                item.name = "Level" + (index + 1);
                var label = item.GetComponentInChildren<TMP_Text>(true);
                if (label) label.text = (index + 1).ToString();
                _bind(item, () => Select(index));
                _items.Add(item);
            }
            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                bool active = i < count;
                if (item.gameObject.activeSelf != active) item.gameObject.SetActive(active);
                if (!active) continue;
                var style = StyleOf(_tiers[i]);
                if (item.image) item.image.sprite = style.tile ? style.tile : _defaultTile;
                var badge = item.transform.Find("Badge");
                if (badge && badge.gameObject.activeSelf != style.badge) badge.gameObject.SetActive(style.badge);
                item.transform.localScale = Vector3.one * (i == _current ? _currentScale : 1f);
            }
        }

        TierStyle StyleOf(string tier)
        {
            foreach (var style in _styles)
                if (style.tiers != null && Array.IndexOf(style.tiers, tier) >= 0) return style;
            return default;
        }

        void Select(int index)
        {
            Hide();
            _onSelect?.Invoke(index);
        }
    }
}
