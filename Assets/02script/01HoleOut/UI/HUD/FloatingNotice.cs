using System.Collections;
using TMPro;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Thông báo nổi giữa màn (vd. "Wave 2/3"): bật lên giữa màn, giữ một nhịp, trôi lên rồi mờ dần.
    /// Dùng lại hình bong bóng gợi ý booster làm mẫu để cùng kiểu hiển thị; không chặn thao tác.
    /// </summary>
    [System.Serializable]
    public class FloatingNotice
    {
        [SerializeField, Min(0)] float _popIn = 0.2f;
        [SerializeField, Min(0)] float _hold = 0.7f;
        [SerializeField, Min(0)] float _rise = 0.6f;
        [Tooltip("Quãng trôi lên (px canvas).")]
        [SerializeField] float _riseDistance = 220f;
        [Tooltip("Vị trí xuất hiện theo tỷ lệ chiều cao vùng chứa (0,5 = giữa).")]
        [SerializeField, Range(0, 1)] float _startHeight = 0.5f;

        RectTransform _rect;
        CanvasGroup _group;
        TMP_Text _text;
        Coroutine _run;

        public float Duration => _popIn + _hold + _rise;
        public bool Visible => _rect && _rect.gameObject.activeInHierarchy;

        /// <param name="template">Bong bóng mẫu; bản sao tạo một lần rồi giữ reference.</param>
        public void Show(MonoBehaviour host, RectTransform parent, HintBubble template, string message)
        {
            if (!parent || !template) return;
            if (!_rect && !Create(parent, template)) return;
            _text.text = message;
            if (_run != null) host.StopCoroutine(_run);
            _run = host.StartCoroutine(Play());
        }

        bool Create(RectTransform parent, HintBubble template)
        {
            var bubble = Object.Instantiate(template, parent, false);
            var go = bubble.gameObject;
            go.name = "FloatingNotice";
            _rect = (RectTransform)go.transform;
            _rect.anchorMin = _rect.anchorMax = new Vector2(0.5f, _startHeight);
            _rect.pivot = new Vector2(0.5f, 0.5f);
            // Bản sao chỉ để hiển thị: bỏ nút đóng và chặn chạm.
            if (bubble.Close) bubble.Close.gameObject.SetActive(false);
            if (!go.TryGetComponent(out _group)) _group = go.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.interactable = false;
            _text = bubble.Text;
            go.SetActive(false);
            return _text;
        }

        IEnumerator Play()
        {
            _rect.gameObject.SetActive(true);
            _rect.SetAsLastSibling();
            _rect.anchoredPosition = Vector2.zero;
            for (float e = 0; e < _popIn; e += Time.unscaledDeltaTime)
            {
                float k = e / _popIn;
                _rect.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, BackOut(k));
                _group.alpha = k;
                yield return null;
            }
            _rect.localScale = Vector3.one;
            _group.alpha = 1;
            for (float e = 0; e < _hold; e += Time.unscaledDeltaTime) yield return null;
            for (float e = 0; e < _rise; e += Time.unscaledDeltaTime)
            {
                float k = e / _rise;
                _rect.anchoredPosition = new Vector2(0, _riseDistance * (1 - (1 - k) * (1 - k)));
                _group.alpha = 1 - k * k;
                yield return null;
            }
            _rect.gameObject.SetActive(false);
            _run = null;
        }

        static float BackOut(float t)
        {
            const float s = 1.70158f;
            t -= 1;
            return t * t * ((s + 1) * t + s) + 1;
        }
    }
}
