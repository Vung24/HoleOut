using System;
using System.Collections;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Cách icon diễn sau khi bay tới mục tiêu.</summary>
    public enum BoosterAct
    {
        /// <summary>Chạm đích thì nảy rồi tan (thêm chỗ khay).</summary>
        Drop,
        /// <summary>Lơ lửng rung trên mục tiêu khi còn đang hút (nam châm).</summary>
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
        [Tooltip("Độ cao lơ lửng trên hố, theo phần chiều cao màn hình.")]
        [SerializeField] float hoverHeight = 0.05f;

        [Header("Booster mới về thanh")]
        [Min(0.05f)] [SerializeField] float arriveTime = 0.55f;
        [Tooltip("Cỡ icon khi chạm nút, so với chiều rộng mặt nút.")]
        [SerializeField] float arriveFill = 0.65f;

        /// <summary>
        /// Icon booster mới mở khóa bay từ hình trên popup về mặt nút trên thanh; chạm nút thì gọi <paramref name="landed"/>
        /// (nút tự nảy một nhịp). <paramref name="art"/> phải còn hiện lúc gọi vì bản sao lấy từ nó trước khi popup đóng.
        /// </summary>
        public IEnumerator Arrive(RectTransform art, RectTransform face, RectTransform layer, Action landed)
        {
            if (!art || !face || !layer) { landed(); yield break; }
            var clone = UnityEngine.Object.Instantiate(art, layer, true);
            clone.SetAsLastSibling();
            foreach (var g in clone.GetComponentsInChildren<UnityEngine.UI.Graphic>()) g.raycastTarget = false;
            Vector3 start = clone.position, baseScale = clone.localScale;
            float startWidth = clone.rect.width * clone.lossyScale.x;
            yield return null;

            for (float t = 0; t < arriveTime; t += Time.unscaledDeltaTime)
            {
                if (!clone || !face) break;
                float k = t / arriveTime, e = k * k * (3 - 2 * k), u = 1 - e;
                Vector3 end = face.position;
                Vector3 control = (start + end) * 0.5f + Vector3.up * (arc * Screen.height);
                clone.position = u * u * start + 2 * u * e * control + e * e * end;
                float endScale = startWidth > 0 ? face.rect.width * face.lossyScale.x * arriveFill / startWidth : 1;
                // Phồng nhẹ lúc rời popup rồi thu dần về cỡ icon trên nút.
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
            var clone = UnityEngine.Object.Instantiate(face, layer, true);
            clone.SetAsLastSibling();
            var group = clone.GetComponent<CanvasGroup>();
            if (!group) group = clone.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 1;
            Vector3 start = clone.position, baseScale = clone.localScale;
            Vector2 last = first.Value;
            Vector3 Hover() => Vector3.up * (act == BoosterAct.Hover ? hoverHeight * Screen.height : 0);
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
                clone.localScale = baseScale * Mathf.Lerp(popScale, arriveScale, e);
                yield return null;
            }
            clone.position = At(Track());
            Vector3 arrive = baseScale * arriveScale;

            bool applied = apply();
            if (!clone) yield break;

            if (applied && act == BoosterAct.Hover)
            {
                // Lơ lửng rung nhẹ trên hố tới khi hút xong.
                Quaternion rest = clone.localRotation;
                for (float t = 0; busy(); t += Time.unscaledDeltaTime)
                {
                    if (!clone) yield break;
                    clone.position = At(Track()) + Vector3.up * (0.006f * Screen.height * Mathf.Sin(t * 6));
                    clone.localRotation = rest * Quaternion.Euler(0, 0, 6 * Mathf.Sin(t * 22));
                    yield return null;
                }
                if (clone) clone.localRotation = rest;
            }

            // Tan: nảy nhẹ rồi mờ đi.
            float alpha = group.alpha;
            for (float t = 0; t < fadeTime && alpha > 0; t += Time.unscaledDeltaTime)
            {
                if (!clone) yield break;
                float k = t / fadeTime;
                clone.localScale = arrive * (1 + 0.3f * Mathf.Sin(k * Mathf.PI * 0.5f));
                group.alpha = alpha * (1 - k);
                yield return null;
            }
            if (clone) UnityEngine.Object.Destroy(clone.gameObject);
        }
    }
}
