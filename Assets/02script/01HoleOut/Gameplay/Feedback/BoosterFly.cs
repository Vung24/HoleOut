using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>Cách icon diễn sau khi bay tới mục tiêu.</summary>
    public enum BoosterAct
    {
        /// <summary>Chạm đích thì nảy rồi tan (thêm chỗ khay).</summary>
        Drop,
        /// <summary>Lơ lửng ngay trên mục tiêu (đáy icon chạm điểm đích) và rung khi còn đang hút (nam châm).</summary>
        Hover
    }

    /// <summary>
    /// Icon booster bay từ nút tới mục tiêu trên màn hình rồi diễn theo <see cref="BoosterAct"/>.
    /// Chỉ là trình diễn: <c>apply</c> do <see cref="BoosterController"/> đưa vào và quyết định luật.
    /// Canvas HUD là Overlay nên vị trí thế giới của RectTransform trùng pixel màn hình.
    /// </summary>
    [Serializable]
    internal sealed class BoosterFly
    {
        [Min(0.05f)] [SerializeField] float popTime = 0.18f;
        [Min(0.05f)] [SerializeField] float flightTime = 0.42f;
        [Tooltip("Độ cong đường bay, theo phần chiều cao màn hình.")]
        [SerializeField] float arc = 0.12f;
        [SerializeField] float popScale = 1.3f;
        [Tooltip("Cỡ icon khi tới mục tiêu (so với cỡ trên nút).")]
        [SerializeField] float arriveScale = 0.8f;
        [Min(0.05f)] [SerializeField] float fadeTime = 0.22f;
        [Header("Nam châm")]
        [Tooltip("Khe hở giữa đáy icon và điểm treo nhân vật, theo phần chiều cao màn hình.")]
        [SerializeField] float hoverGap = 0.004f;
        [Tooltip("Cỡ icon khi lơ lửng trên hố (so với cỡ trên nút).")]
        [SerializeField] float hoverScale = 1.4f;
        [Tooltip("Hình nam châm riêng (cực quay xuống) bay ra treo trên hố; trống thì dùng bản sao nút.")]
        [SerializeField] Sprite magnetArt;
        [Tooltip("Màu từ trường: quầng sáng, sóng từ và hạt bị hút.")]
        [SerializeField] Color magnetFieldColor = new Color(0.62f, 0.86f, 1f, 1f);
        [Min(0.05f), Tooltip("Khoảng cách giữa hai đợt sóng từ (giây).")]
        [SerializeField] float magnetWaveInterval = 0.24f;
        [Range(0, 20), Tooltip("Số hạt sáng bị hút ngược lên cực nam châm.")]
        [SerializeField] int magnetSparks = 10;

        [Header("Booster mới về thanh")]
        [Min(0.05f)] [SerializeField] float arriveTime = 0.55f;
        [Tooltip("Cỡ icon khi chạm nút, so với chiều rộng mặt nút.")]
        [SerializeField] float arriveFill = 0.65f;
        [Tooltip("Cỡ icon cơ chế mới khi chạm khối trên bàn, theo phần chiều rộng màn hình.")]
        [SerializeField] float pointArriveWidth = 0.12f;

        [Header("VFX mở thêm ô khay")]
        [SerializeField] Sprite impactRing, impactGlow, impactSpark;
        [SerializeField] Color impactColor = new Color(0.6f, 1f, 0.78f, 1f);
        [Min(0.05f), SerializeField] float impactDuration = 0.45f;
        [Min(1f), SerializeField] float impactSize = 120f;
        [Range(0, 16), SerializeField] int impactSparks = 8;

        /// <summary>Chớp nhẹ, vòng lan và hạt lóe tại ô khay vừa mở; không chặn thao tác.</summary>
        public IEnumerator PlayImpact(RectTransform layer, Vector2 screenPosition)
        {
            if (!layer) yield break;
            var root = new GameObject("AddTrayImpact", typeof(RectTransform), typeof(CanvasGroup));
            var rect = (RectTransform)root.transform;
            rect.SetParent(layer, false);
            rect.position = new Vector3(screenPosition.x, screenPosition.y, layer.position.z);
            var group = root.GetComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            var glow = ImpactImage(rect, "Glow", impactGlow);
            var ring = ImpactImage(rect, "Ring", impactRing);
            var sparks = new Image[impactSparks];
            for (int i = 0; i < sparks.Length; i++) sparks[i] = ImpactImage(rect, "Spark", impactSpark);
            try
            {
                for (float t = 0; t < impactDuration; t += Time.unscaledDeltaTime)
                {
                    float k = t / impactDuration, ease = 1 - (1 - k) * (1 - k);
                    glow.rectTransform.sizeDelta = Vector2.one * impactSize * (1 + 0.6f * ease);
                    glow.color = Color.Lerp(Color.white, impactColor, 0.3f) * new Color(1, 1, 1, 0.4f * Mathf.Pow(1 - k, 3));
                    ring.rectTransform.sizeDelta = Vector2.one * impactSize * (0.55f + ease);
                    ring.color = impactColor * new Color(1, 1, 1, (1 - k) * (1 - k));
                    for (int i = 0; i < sparks.Length; i++)
                    {
                        float angle = (i + 0.35f) * Mathf.PI * 2 / sparks.Length;
                        var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                        var spark = sparks[i];
                        spark.rectTransform.anchoredPosition = direction * impactSize * (0.15f + 0.7f * ease);
                        spark.rectTransform.sizeDelta = Vector2.one * impactSize * Mathf.Lerp(0.16f, 0.025f, ease);
                        spark.rectTransform.localRotation = Quaternion.Euler(0, 0, i * 37 + ease * 60);
                        spark.color = Color.Lerp(Color.white, impactColor, i % 2 == 0 ? 0 : 0.7f)
                            * new Color(1, 1, 1, 1 - k);
                    }
                    yield return null;
                }
            }
            finally { if (root) UnityEngine.Object.Destroy(root); }
        }

        static Image ImpactImage(RectTransform parent, string name, Sprite sprite)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.sprite = sprite;
            image.raycastTarget = false;
            image.preserveAspect = true;
            return image;
        }

        /// <summary>
        /// Icon booster mới mở khóa bay từ hình trên popup về mặt nút trên thanh; chạm nút thì gọi <paramref name="landed"/>
        /// (nút tự nảy một nhịp). <paramref name="art"/> phải còn hiện lúc gọi vì bản sao lấy từ nó trước khi popup đóng.
        /// </summary>
        public IEnumerator Arrive(RectTransform art, RectTransform face, RectTransform layer, Action landed)
        {
            if (!face) { landed(); return Empty(); }
            return Fly(art, layer, () => face ? face.position : (Vector3?)null,
                () => face.rect.width * face.lossyScale.x * arriveFill, landed);
        }

        /// <summary>
        /// Icon cơ chế mới bay từ hình trên popup tới khối trên bàn (<paramref name="target"/>: pixel màn hình, gọi mỗi frame),
        /// chạm đích thì gọi <paramref name="landed"/>. Mất mục tiêu thì icon bay tới điểm cuối đã biết.
        /// </summary>
        public IEnumerator ArriveAt(RectTransform art, Func<Vector2?> target, RectTransform layer, Action landed)
        {
            Vector3? last = null;
            Vector3? End()
            {
                var p = target?.Invoke();
                if (p.HasValue) last = new Vector3(p.Value.x, p.Value.y, layer ? layer.position.z : 0);
                return last;
            }
            if (End() == null) { landed(); return Empty(); }
            return Fly(art, layer, End, () => pointArriveWidth * Screen.width, landed);
        }

        static IEnumerator Empty() { yield break; }

        IEnumerator Fly(RectTransform art, RectTransform layer, Func<Vector3?> end, Func<float> endWidth, Action landed)
        {
            if (!art || !layer || end() == null) { landed(); yield break; }
            var clone = UnityEngine.Object.Instantiate(art, layer, true);
            clone.SetAsLastSibling();
            foreach (var g in clone.GetComponentsInChildren<UnityEngine.UI.Graphic>()) g.raycastTarget = false;
            Vector3 start = clone.position, baseScale = clone.localScale;
            float startWidth = clone.rect.width * clone.lossyScale.x;
            Vector3 stop = end() ?? start;
            yield return null;

            for (float t = 0; t < arriveTime; t += Time.unscaledDeltaTime)
            {
                if (!clone) break;
                stop = end() ?? stop;
                float k = t / arriveTime, e = k * k * (3 - 2 * k), u = 1 - e;
                Vector3 control = (start + stop) * 0.5f + Vector3.up * (arc * Screen.height);
                clone.position = u * u * start + 2 * u * e * control + e * e * stop;
                float endScale = startWidth > 0 ? endWidth() / startWidth : 1;
                // Phồng nhẹ lúc rời popup rồi thu dần về cỡ ở đích.
                float lift = 1 + 0.15f * Mathf.Sin(Mathf.Min(1, k * 2) * Mathf.PI);
                clone.localScale = baseScale * Mathf.Lerp(1, endScale, e) * lift;
                yield return null;
            }
            if (clone) UnityEngine.Object.Destroy(clone.gameObject);
            landed();
        }

        /// <param name="target">Điểm màn hình của mục tiêu, gọi mỗi frame; null khi mục tiêu không còn.</param>
        /// <param name="apply">Áp dụng booster lúc chạm đích; false thì icon tan luôn.</param>
        /// <param name="busy">Booster còn đang tác dụng (nam châm còn hút); icon chờ tới khi false.</param>
        public IEnumerator Run(RectTransform face, RectTransform layer, BoosterAct act,
            Func<Vector2?> target, Func<bool> apply, Func<bool> busy)
        {
            Vector2? first = target();
            if (!face || !layer || first == null) { apply(); yield break; }
            bool hover = act == BoosterAct.Hover;
            var clone = hover && magnetArt ? MagnetImage(face, layer) : UnityEngine.Object.Instantiate(face, layer, true);
            clone.SetAsLastSibling();
            var group = clone.GetComponent<CanvasGroup>();
            if (!group) group = clone.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 1;
            Vector3 start = clone.position, baseScale = clone.localScale;
            Vector2 last = first.Value;
            float endScale = hover ? hoverScale : arriveScale;
            // Nâng icon nửa chiều cao (ở cỡ khi tới đích) để đáy icon nằm đúng trên điểm đích.
            float halfHeight = clone.rect.height * clone.lossyScale.y * endScale * 0.5f;
            Vector3 Hover() => Vector3.up * (hover ? halfHeight + hoverGap * Screen.height : 0);
            Vector3 At(Vector2 p) => new Vector3(p.x, p.y, start.z) + Hover();
            Vector2 Track() { var p = target(); if (p != null) last = p.Value; return last; }

            // Phồng tại nút.
            for (float t = 0; t < popTime; t += Time.unscaledDeltaTime)
            {
                if (!clone) { apply(); yield break; }
                clone.localScale = baseScale * Mathf.Lerp(1, popScale, Mathf.Sin(t / popTime * Mathf.PI * 0.5f));
                yield return null;
            }

            // Bay cong tới mục tiêu (bám theo nếu mục tiêu di chuyển).
            for (float t = 0; t < flightTime; t += Time.unscaledDeltaTime)
            {
                if (!clone) { apply(); yield break; }
                float k = t / flightTime, e = k * k * (3 - 2 * k), u = 1 - e;
                Vector3 end = At(Track());
                Vector3 control = (start + end) * 0.5f + Vector3.up * (arc * Screen.height);
                clone.position = u * u * start + 2 * u * e * control + e * e * end;
                clone.localScale = baseScale * Mathf.Lerp(popScale, endScale, e);
                yield return null;
            }
            clone.position = At(Track());
            Vector3 arrive = baseScale * endScale;

            bool applied = apply();
            if (!clone) yield break;

            if (applied && act == BoosterAct.Hover)
            {
                // Lơ lửng trên hố tới khi hút xong: chạm đích thì nảy một nhịp, rung nhẹ; từ trường tỏa xuống cụm nhân vật.
                var field = magnetArt ? new MagnetField(layer, clone, impactGlow, impactRing, impactSpark, magnetFieldColor, magnetSparks) : null;
                Quaternion rest = clone.localRotation;
                try
                {
                    for (float t = 0; busy(); t += Time.unscaledDeltaTime)
                    {
                        if (!clone) yield break;
                        float pop = t < 0.22f ? 1 + 0.16f * Mathf.Sin(t / 0.22f * Mathf.PI) : 1;
                        clone.localScale = arrive * pop;
                        clone.position = At(Track()) + Vector3.up * (0.006f * Screen.height * Mathf.Sin(t * 6));
                        clone.localRotation = rest * Quaternion.Euler(0, 0, (field != null ? 3 : 6) * Mathf.Sin(t * 22));
                        field?.Update(t, magnetWaveInterval);
                        yield return null;
                    }
                    if (clone) clone.localRotation = rest;

                    // Tan: nảy nhẹ rồi mờ đi cùng từ trường.
                    float alpha = group.alpha;
                    for (float t = 0; t < fadeTime && alpha > 0; t += Time.unscaledDeltaTime)
                    {
                        if (!clone) yield break;
                        float k = t / fadeTime;
                        clone.localScale = arrive * (1 + 0.3f * Mathf.Sin(k * Mathf.PI * 0.5f));
                        group.alpha = alpha * (1 - k);
                        field?.Fade(1 - k);
                        yield return null;
                    }
                }
                finally
                {
                    field?.Destroy();
                    if (clone) UnityEngine.Object.Destroy(clone.gameObject);
                }
                yield break;
            }

            // Tan: nảy nhẹ rồi mờ đi.
            float fade = group.alpha;
            for (float t = 0; t < fadeTime && fade > 0; t += Time.unscaledDeltaTime)
            {
                if (!clone) yield break;
                float k = t / fadeTime;
                clone.localScale = arrive * (1 + 0.3f * Mathf.Sin(k * Mathf.PI * 0.5f));
                group.alpha = fade * (1 - k);
                yield return null;
            }
            if (clone) UnityEngine.Object.Destroy(clone.gameObject);
        }

        /// <summary>Hình nam châm riêng, đặt tại nút và có bề ngang bằng mặt nút (tỉ lệ theo hình).</summary>
        RectTransform MagnetImage(RectTransform face, RectTransform layer)
        {
            var image = new GameObject("MagnetHover", typeof(RectTransform), typeof(CanvasGroup), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(layer, false);
            image.sprite = magnetArt;
            image.raycastTarget = false;
            image.preserveAspect = true;
            float width = face.rect.width * face.lossyScale.x / Mathf.Max(1e-4f, layer.lossyScale.x);
            var size = magnetArt.rect.size;
            rect.sizeDelta = new Vector2(width, width * size.y / Mathf.Max(1f, size.x));
            rect.position = face.position;
            return rect;
        }

        /// <summary>
        /// Từ trường quanh nam châm đang treo: quầng sáng phía sau, sóng từ dẹt tỏa xuống từ hai cực và hạt sáng bị hút ngược lên.
        /// Nằm ngay sau nam châm trên cùng lớp HUD; kích thước tính theo khung nam châm.
        /// </summary>
        sealed class MagnetField
        {
            const int Waves = 4;
            const float WaveLife = 0.7f;

            readonly RectTransform _root, _magnet;
            readonly CanvasGroup _group;
            readonly Image _glow, _burst;
            readonly Image[] _waves = new Image[Waves];
            readonly Image[] _sparks;
            readonly float[] _sparkSeed;
            readonly Color _color;

            public MagnetField(RectTransform layer, RectTransform magnet, Sprite glow, Sprite ring, Sprite spark, Color color, int sparks)
            {
                _magnet = magnet;
                _color = color;
                var go = new GameObject("MagnetField", typeof(RectTransform), typeof(CanvasGroup));
                _root = (RectTransform)go.transform;
                _root.SetParent(layer, false);
                _root.SetSiblingIndex(magnet.GetSiblingIndex());
                _group = go.GetComponent<CanvasGroup>();
                _group.interactable = _group.blocksRaycasts = false;
                _glow = ImpactImage(_root, "Glow", glow);
                for (int i = 0; i < Waves; i++) _waves[i] = ImpactImage(_root, "Wave", ring);
                _burst = ImpactImage(_root, "Burst", ring);
                _sparks = new Image[sparks];
                _sparkSeed = new float[sparks];
                for (int i = 0; i < sparks; i++)
                {
                    _sparks[i] = ImpactImage(_root, "Spark", spark);
                    _sparkSeed[i] = i * 0.618034f % 1f;
                }
            }

            public void Update(float t, float waveInterval)
            {
                if (!_root || !_magnet) return;
                _root.position = _magnet.position;
                _root.localScale = _magnet.localScale;
                float w = _magnet.rect.width, h = _magnet.rect.height;
                var poles = new Vector2(0, -h * 0.42f);

                // Quầng sáng phía sau thở theo nhịp.
                float breathe = 0.5f + 0.5f * Mathf.Sin(t * 5);
                _glow.rectTransform.anchoredPosition = new Vector2(0, -h * 0.1f);
                _glow.rectTransform.sizeDelta = Vector2.one * w * (1.7f + 0.15f * breathe);
                _glow.color = _color * new Color(1, 1, 1, 0.3f + 0.15f * breathe);

                // Vòng lóe lúc nam châm vừa tới.
                float b = Mathf.Clamp01(t / 0.35f), eb = 1 - (1 - b) * (1 - b);
                _burst.rectTransform.anchoredPosition = poles;
                _burst.rectTransform.sizeDelta = Vector2.one * w * (0.4f + 1.4f * eb);
                _burst.color = Color.Lerp(Color.white, _color, 0.4f) * new Color(1, 1, 1, (1 - b) * (1 - b));

                // Sóng từ dẹt nối tiếp nhau trôi xuống phía cụm nhân vật, nở rộng rồi tan.
                float period = waveInterval * Waves;
                for (int i = 0; i < Waves; i++)
                {
                    var wave = _waves[i];
                    float age = t - i * waveInterval;
                    float k = age < 0 ? -1 : (age % period) / WaveLife;
                    if (k < 0 || k > 1) { wave.enabled = false; continue; }
                    wave.enabled = true;
                    float e = 1 - (1 - k) * (1 - k), span = w * (0.55f + 0.9f * e);
                    var rt = wave.rectTransform;
                    rt.anchoredPosition = poles + new Vector2(0, -h * 0.9f * e);
                    rt.sizeDelta = new Vector2(span, span * 0.38f);
                    wave.color = _color * new Color(1, 1, 1, 0.75f * Mathf.Sin(k * Mathf.PI) * (1 - k * 0.5f));
                }

                // Hạt sáng từ dưới bị hút xoáy lên hai cực.
                for (int i = 0; i < _sparks.Length; i++)
                {
                    var sp = _sparks[i];
                    float k = (t * 1.6f + _sparkSeed[i]) % 1f, e = k * k;
                    float side = (i & 1) == 0 ? -1 : 1;
                    var target = new Vector2(side * w * 0.3f, poles.y);
                    var from = new Vector2(side * w * (0.25f + 0.55f * (i * 0.37f % 1f)), poles.y - h * (1.1f + 0.4f * (i * 0.53f % 1f)));
                    var rt = sp.rectTransform;
                    rt.anchoredPosition = Vector2.Lerp(from, target, e) + new Vector2(Mathf.Sin(k * 9 + i) * w * 0.04f, 0);
                    rt.sizeDelta = Vector2.one * w * Mathf.Lerp(0.09f, 0.03f, e);
                    rt.localRotation = Quaternion.Euler(0, 0, i * 41 + t * 180);
                    sp.color = Color.Lerp(Color.white, _color, i % 3 * 0.4f) * new Color(1, 1, 1, Mathf.Sin(k * Mathf.PI));
                }
            }

            public void Fade(float alpha) { if (_group) _group.alpha = alpha; }

            public void Destroy() { if (_root) UnityEngine.Object.Destroy(_root.gameObject); }
        }
    }
}
