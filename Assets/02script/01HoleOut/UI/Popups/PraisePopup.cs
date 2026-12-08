using UnityEngine;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Chữ khen (Good, Great, Perfect...) khi hố đầy. Hố đầy liên tiếp trong <see cref="_comboWindow"/>
    /// giây luôn được khen và lên bậc. Hố đầy lẻ chỉ thỉnh thoảng được khen (xác suất + thời gian nghỉ),
    /// chọn ngẫu nhiên trong các bậc thấp và không lặp lại chữ vừa hiện. Chỉ trình diễn, không đổi gameplay.
    /// </summary>
    public sealed class PraisePopup : MonoBehaviour
    {
        [SerializeField, Tooltip("Image hiển thị chữ khen; nên đặt giữa vùng tranh, tắt Raycast Target.")]
        Image _image;
        [SerializeField, Tooltip("Sprite khen theo bậc tăng dần: Good, Great, Perfect...")]
        Sprite[] _tiers = new Sprite[0];
        [SerializeField, Min(0), Tooltip("Khoảng thời gian (giây) giữa hai hố đầy để tính là liên tiếp.")]
        float _comboWindow = 2.5f;
        [SerializeField, Range(0, 1), Tooltip("Xác suất khen khi hố đầy lẻ (không nằm trong combo).")]
        float _singleChance = 0.4f;
        [SerializeField, Min(0), Tooltip("Thời gian nghỉ tối thiểu (giây) giữa hai lần khen hố đầy lẻ.")]
        float _singleCooldown = 6f;
        [SerializeField, Min(1), Tooltip("Số bậc thấp nhất được chọn ngẫu nhiên cho hố đầy lẻ.")]
        int _singleTiers = 3;
        [SerializeField, Tooltip("Giọng đọc theo cùng thứ tự với sprite khen (tùy chọn).")]
        AudioClip[] _voices = new AudioClip[0];
        [SerializeField, Tooltip("Nguồn phát giọng đọc; tôn trọng tùy chọn Âm thanh.")]
        AudioSource _voiceSource;
        [SerializeField, Range(0, 1)] float _voiceVolume = 1f;
        [SerializeField, Min(0.05f), Tooltip("Thời gian bật vào và nảy về cỡ chuẩn (giây).")] float _popIn = 0.45f;
        [SerializeField, Min(0), Tooltip("Thời gian giữ (giây), chữ phập phồng nhẹ.")] float _hold = 0.55f;
        [SerializeField, Min(0.05f), Tooltip("Thời gian phồng ra và tan đi (giây).")] float _fadeOut = 0.2f;
        [SerializeField, Range(1, 6), Tooltip("Số nhịp nảy lúc bật vào (nửa chu kỳ).")] float _bounces = 3.5f;
        [SerializeField, Range(2, 12), Tooltip("Độ tắt nhanh của nhịp nảy; nhỏ thì nảy vượt cỡ nhiều hơn.")] float _damping = 6f;
        [SerializeField, Range(0, 0.4f), Tooltip("Độ bẹp/giãn ngang dọc khi nảy.")] float _squash = 0.15f;
        [SerializeField, Range(0, 0.1f), Tooltip("Biên độ phập phồng khi giữ.")] float _pulse = 0.03f;
        [SerializeField, Tooltip("Quãng trồi lên lúc vào (px canvas).")] float _drift = 30f;

        int _combo, _lastTier = -1;
        float _lastTime = -999f, _shownAt = -999f;

        void Awake() { if (_image) _image.enabled = false; }

        public void Show()
        {
            if (!_image || _tiers.Length == 0) return;
            float now = Time.time;
            _combo = now - _lastTime <= _comboWindow ? _combo + 1 : 0;
            _lastTime = now;

            int tier;
            if (_combo > 0)
                tier = Mathf.Min(_combo, _tiers.Length - 1);
            else
            {
                if (now - _shownAt < _singleCooldown || Random.value > _singleChance) return;
                tier = PickSingleTier();
            }
            _lastTier = tier;
            _image.sprite = _tiers[tier];
            if (_voiceSource && Preferences.Sound && tier < _voices.Length && _voices[tier])
                _voiceSource.PlayOneShot(_voices[tier], _voiceVolume);
            _image.SetNativeSize();
            _image.enabled = true;
            _shownAt = now;
            Apply(0);
        }

        /// <summary>Bậc ngẫu nhiên trong nhóm thấp, tránh trùng chữ vừa hiện.</summary>
        int PickSingleTier()
        {
            int n = Mathf.Min(_singleTiers, _tiers.Length);
            if (n <= 1) return 0;
            if (_lastTier < 0 || _lastTier >= n) return Random.Range(0, n);
            int t = Random.Range(0, n - 1);
            return t >= _lastTier ? t + 1 : t;
        }

        void Update()
        {
            if (!_image || !_image.enabled) return;
            float e = Time.time - _shownAt;
            if (e >= _popIn + _hold + _fadeOut) { _image.enabled = false; return; }
            Apply(e);
        }

        /// <summary>
        /// Bật mạnh từ không lên vượt cỡ rồi nảy tắt dần về cỡ chuẩn (kèm bẹp/giãn), trồi nhẹ lên;
        /// giữ thì phập phồng nhẹ; cuối cùng phồng ra và tan đi.
        /// </summary>
        void Apply(float e)
        {
            float sx, sy, alpha = 1, y = 0;
            if (e < _popIn)
            {
                float k = e / _popIn;
                float wave = Mathf.Exp(-_damping * k);
                float phase = k * Mathf.PI * _bounces;
                // Ở k = 0 cỡ bằng 0; nảy vượt cỡ rồi tắt dần về 1.
                float s = 1 - Mathf.Cos(phase) * wave;
                float q = _squash * Mathf.Sin(phase) * wave;
                sx = s * (1 + q);
                sy = s * (1 - q);
                alpha = Mathf.Clamp01(k * 6f);
                y = -_drift * (1 - k) * (1 - k);
            }
            else if (e < _popIn + _hold)
            {
                // Một nhịp phập phồng trọn trong thời gian giữ để nối liền với lúc tan.
                float p = 1 + _pulse * Mathf.Sin((e - _popIn) / _hold * Mathf.PI * 2f);
                sx = sy = p;
            }
            else
            {
                float k = Mathf.Clamp01((e - _popIn - _hold) / _fadeOut);
                sx = sy = 1 + 0.25f * k;
                alpha = 1 - k;
            }
            _image.transform.localScale = new Vector3(sx, sy, 1);
            _image.rectTransform.anchoredPosition = new Vector2(0, y);
            var c = _image.color; c.a = alpha; _image.color = c;
        }
    }
}
