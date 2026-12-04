using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Coin bay từ một điểm UI về icon bộ đếm: mỗi đồng phồng 1,2→1 rồi bay (ease vào) và nhỏ dần.
    /// </summary>
    public class CoinFly : MonoBehaviour
    {
        [SerializeField] RectTransform layer;
        [Tooltip("Đồng coin bay (Assets/03prefab/UI/HUD/FlyCoin): sprite, màu và kích thước lấy từ prefab.")]
        [SerializeField] RectTransform coinPrefab;
        [Min(1)] [SerializeField] int count = 6;
        [Min(0)] [SerializeField] float spread = 70f;
        [Min(0)] [SerializeField] float stagger = 0.05f;
        [Min(0.05f)] [SerializeField] float popTime = 0.26f;
        [Min(0.05f)] [SerializeField] float flightTime = 0.45f;
        [Tooltip("Hiệu ứng tia sáng (UIParticle) đặt tại icon đích, phát khi đồng coin đầu tiên chạm tới (tùy chọn).")]
        [SerializeField] GameObject arrivalEffect;

        // Coin đã bay xong được giữ lại dưới layer để lần sau dùng tiếp.
        readonly Stack<RectTransform> _idle = new Stack<RectTransform>();

        void Awake() => ParticleBurst.Clear(arrivalEffect);

        /// <param name="onDone">Gọi khi đồng coin cuối đã tới đích (gọi ngay nếu không bay được).</param>
        /// <param name="onArrive">Gọi mỗi khi một đồng coin chạm đích.</param>
        public void Play(RectTransform from, RectTransform to, Action onDone = null, Action onArrive = null)
        {
            if (!layer || !coinPrefab || !from || !to) { onArrive?.Invoke(); onDone?.Invoke(); return; }
            Vector2 start = layer.InverseTransformPoint(from.TransformPoint(from.rect.center));
            Vector2 end = layer.InverseTransformPoint(to.TransformPoint(to.rect.center));
            StartCoroutine(Run(start, end, onDone, onArrive));
        }

        IEnumerator Run(Vector2 start, Vector2 end, Action onDone, Action onArrive)
        {
            var coins = new RectTransform[count];
            var offsets = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                var rt = _idle.Count > 0 ? _idle.Pop() : Instantiate(coinPrefab, layer, false);
                rt.anchorMin = rt.anchorMax = layer.pivot;
                rt.anchoredPosition = start;
                rt.localScale = Vector3.zero;
                rt.SetAsLastSibling();
                rt.gameObject.SetActive(true);
                coins[i] = rt;
                offsets[i] = UnityEngine.Random.insideUnitCircle * spread;
            }
            // Chạy được cả khi popup tạm dừng gameplay; mỗi coin báo chạm đích một lần, coin đầu bật tia sáng.
            float total = popTime + flightTime + stagger * (count - 1), t0 = Time.unscaledTime;
            bool arrived = false;
            while (true)
            {
                float t = Time.unscaledTime - t0;
                for (int i = 0; i < count; i++)
                {
                    float local = t - stagger * i;
                    Vector2 burst = start + offsets[i];
                    if (local < popTime)
                    {
                        float k = Mathf.Clamp01(local / popTime);
                        coins[i].anchoredPosition = Vector2.Lerp(start, burst, 1 - (1 - k) * (1 - k));
                        coins[i].localScale = Vector3.one * (k < 0.6f ? Mathf.Lerp(0, 1.2f, k / 0.6f) : Mathf.Lerp(1.2f, 1f, (k - 0.6f) / 0.4f));
                    }
                    else
                    {
                        float k = Mathf.Clamp01((local - popTime) / flightTime);
                        float e = k * k * k;
                        coins[i].anchoredPosition = Vector2.Lerp(burst, end, e);
                        coins[i].localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, e);
                        if (k >= 1 && coins[i].gameObject.activeSelf)
                        {
                            coins[i].gameObject.SetActive(false);
                            onArrive?.Invoke();
                            if (!arrived) { arrived = true; ParticleBurst.Restart(arrivalEffect); }
                        }
                    }
                }
                if (t >= total) break;
                yield return null;
            }
            foreach (var c in coins)
            {
                if (!c) continue;
                c.gameObject.SetActive(false);
                _idle.Push(c);
            }
            onDone?.Invoke();
        }
    }
}
