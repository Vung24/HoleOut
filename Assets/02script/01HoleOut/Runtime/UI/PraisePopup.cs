using UnityEngine;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Chữ khen (Good, Great, Perfect...) bật lên khi một hố đầy. Hố đầy liên tiếp trong
    /// <see cref="_comboWindow"/> giây thì lên bậc khen kế tiếp. Chỉ trình diễn, không đổi gameplay.
    /// </summary>
    public sealed class PraisePopup : MonoBehaviour
    {
        [SerializeField, Tooltip("Image hiển thị chữ khen; nên đặt giữa vùng tranh, tắt Raycast Target.")]
        Image _image;
        [SerializeField, Tooltip("Sprite khen theo bậc tăng dần: Good, Great, Perfect...")]
        Sprite[] _tiers = new Sprite[0];
        [SerializeField, Min(0), Tooltip("Khoảng thời gian (giây) giữa hai hố đầy để tính là liên tiếp.")]
        float _comboWindow = 2.5f;
        [SerializeField, Min(0.1f)] float _duration = 0.9f;
        [SerializeField, Range(0, 1)] float _overshoot = 0.25f;

        int _combo;
        float _lastTime = -999f, _shownAt = -999f;

        void Awake() { if (_image) _image.enabled = false; }

        public void Show()
        {
            if (!_image || _tiers.Length == 0) return;
            float now = Time.time;
            _combo = now - _lastTime <= _comboWindow ? _combo + 1 : 0;
            _lastTime = now;
            _image.sprite = _tiers[Mathf.Min(_combo, _tiers.Length - 1)];
            _image.SetNativeSize();
            _image.enabled = true;
            _image.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(-6f, 6f));
            _shownAt = now;
        }

        void Update()
        {
            if (!_image || !_image.enabled) return;
            float t = (Time.time - _shownAt) / _duration;
            if (t >= 1) { _image.enabled = false; return; }
            // Bật phồng vượt rồi về cỡ chuẩn, giữ, cuối cùng bay lên nhẹ và mờ dần.
            float pop = Mathf.Clamp01(t / 0.2f);
            float scale = pop < 1 ? Mathf.LerpUnclamped(0.3f, 1, 1 + _overshoot * Mathf.Sin(Mathf.PI * pop) - (1 - pop) * (1 - pop)) : 1;
            float fade = Mathf.Clamp01((t - 0.7f) / 0.3f);
            _image.transform.localScale = Vector3.one * scale;
            _image.rectTransform.anchoredPosition = new Vector2(0, fade * 40f);
            var c = _image.color; c.a = 1 - fade; _image.color = c;
        }
    }
}
