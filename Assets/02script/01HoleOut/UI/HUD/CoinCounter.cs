using TMPro;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Bộ đếm coin trên Home/HUD: hiện số dư của <see cref="CoinWallet"/>, đếm dần khi số dư đổi.</summary>
    public class CoinCounter : MonoBehaviour
    {
        [SerializeField] TMP_Text label;
        [Tooltip("Biểu tượng coin; là đích bay của coin khi nhận thưởng.")]
        [SerializeField] RectTransform icon;
        [Min(0.05f)] [SerializeField] float countTime = 0.5f;
        [Range(0, 0.6f), Tooltip("Icon nảy lên mỗi khi một đồng coin bay tới.")]
        [SerializeField] float arrivePunch = 0.25f;
        [Min(0.05f)] [SerializeField] float punchTime = 0.18f;
        [Tooltip("Thứ tự vẽ tạm thời khi coin đang bay về, để bộ đếm nổi trên lớp tối của popup.")]
        [SerializeField] int raisedSortingOrder = 11;

        int _shown, _target, _from;
        float _countStart = -1, _punchStart = -1;
        bool _holding;
        Canvas _raise;

        public RectTransform Icon => icon ? icon : (RectTransform)transform;

        void OnEnable()
        {
            CoinWallet.Changed += OnChanged;
            _shown = _target = CoinWallet.Shared.Balance;
            _countStart = -1;
            _holding = false;
            Show(_shown);
        }

        void OnDisable()
        {
            CoinWallet.Changed -= OnChanged;
            SetRaised(false);
        }

        void OnChanged(int balance)
        {
            _target = balance;
            if (_holding) return;
            _from = _shown;
            _countStart = Time.unscaledTime;
        }

        /// <summary>Giữ số đang hiện trong lúc coin bay về; số dư mới chỉ đếm lên khi gọi <see cref="Arrive"/>.</summary>
        public void Hold()
        {
            _holding = true;
            _countStart = -1;
            if (_shown != _target) Show(_shown);
        }

        /// <summary>Một đồng coin vừa chạm icon: icon nảy, đồng đầu tiên bắt đầu đếm lên số dư mới.</summary>
        public void Arrive()
        {
            _punchStart = Time.unscaledTime;
            if (!_holding) return;
            _holding = false;
            _from = _shown;
            _countStart = Time.unscaledTime;
        }

        /// <summary>Nâng bộ đếm lên trên lớp tối của popup trong lúc coin bay về.</summary>
        public void SetRaised(bool raised)
        {
            if (raised && !_raise)
            {
                _raise = gameObject.GetComponent<Canvas>();
                if (!_raise) _raise = gameObject.AddComponent<Canvas>();
            }
            if (!_raise) return;
            _raise.overrideSorting = raised;
            if (raised) _raise.sortingOrder = raisedSortingOrder;
        }

        void Update()
        {
            if (_punchStart >= 0 && icon)
            {
                float p = (Time.unscaledTime - _punchStart) / punchTime;
                if (p >= 1) { _punchStart = -1; icon.localScale = Vector3.one; }
                else icon.localScale = Vector3.one * (1 + arrivePunch * Mathf.Sin(p * Mathf.PI));
            }
            if (_countStart < 0) return;
            float k = Mathf.Clamp01((Time.unscaledTime - _countStart) / countTime);
            int value = Mathf.RoundToInt(Mathf.Lerp(_from, _target, 1 - (1 - k) * (1 - k)));
            if (value != _shown) Show(value);
            if (k >= 1) _countStart = -1;
        }

        void Show(int value)
        {
            _shown = value;
            if (label) label.text = value.ToString();
        }
    }
}
