using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    [Serializable]
    internal sealed class BoosterBar
    {
        [Tooltip("Nút booster theo thứ tự HoleOutBooster: Lift, ExtraSlot, Magnet.")]
        [SerializeField] BoosterButton[] _boosters = Array.Empty<BoosterButton>();
        [SerializeField] HintBubble _boosterHint;

        public void Bind(Action<Button, UnityAction> bind, Action<BoosterType> onBooster, Action onCancel)
        {
            if (_boosterHint && _boosterHint.Close) bind(_boosterHint.Close, () => onCancel());
            for (int i = 0; i < _boosters.Length; i++)
            {
                var type = (BoosterType)i;
                bind(_boosters[i].button, () => onBooster(type));
            }
        }

        public void SetBooster(BoosterType type, bool locked, int unlockLevel, int count, bool usable, bool selected, bool buyable)
        {
            int i = (int)type;
            if (i >= 0 && i < _boosters.Length)
                _boosters[i].Show(locked, unlockLevel, count, usable, selected, buyable);
        }

        /// <summary>Khung nút booster; null nếu thiếu nút.</summary>
        public RectTransform Face(BoosterType type) => Button(type) ? Button(type).Face : null;

        public RectTransform Icon(BoosterType type) => Button(type) ? Button(type).Icon : null;

        /// <summary>Mép trên của hàng nút booster theo pixel màn hình; âm nếu chưa có nút.</summary>
        public float TopScreenY(Vector3[] corners)
        {
            float top = -1f;
            for (int i = 0; i < _boosters.Length; i++)
            {
                var face = _boosters[i] ? _boosters[i].Face : null;
                if (!face) continue;
                face.GetWorldCorners(corners);
                top = Mathf.Max(top, corners[1].y);
            }
            return top;
        }

        public void SetHidden(BoosterType type, bool hidden)
        {
            if (Button(type)) Button(type).SetHidden(hidden);
        }

        public void SetSpotlight(BoosterType type, bool on)
        {
            if (Button(type)) Button(type).SetSpotlight(on);
        }

        BoosterButton Button(BoosterType type)
        {
            int i = (int)type;
            return i >= 0 && i < _boosters.Length ? _boosters[i] : null;
        }

        /// <summary>Bong bóng gợi ý, dùng làm mẫu cho thông báo nổi cùng kiểu.</summary>
        public HintBubble HintTemplate => _boosterHint;

        public void SetHint(string text)
        {
            if (_boosterHint == null) return;
            bool show = !string.IsNullOrEmpty(text);
            var go = _boosterHint.gameObject;
            if (go.activeSelf != show) go.SetActive(show);
            if (show && _boosterHint.Text.text != text) _boosterHint.Text.text = text;
        }
    }
}
