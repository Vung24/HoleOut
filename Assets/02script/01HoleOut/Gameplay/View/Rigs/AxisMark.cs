using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Prefab dấu trục (Mechanics/AxisMark) gắn vào khối một trục: luôn đủ hai đầu mũi tên có thân, không đè lên hố và số
    /// (hai nửa hai bên hố, hoặc mũi tên liền thân ở đoạn trống dài nhất).
    /// Chỉ hiển thị trục của dữ liệu khối; luật trục nằm ở <see cref="BlockData.MovesAlong"/>.
    /// </summary>
    public sealed class AxisMark : MonoBehaviour
    {
        // Nửa bề rộng thân khối trong một ô (cùng số đo mesh thân khối).
        const float BodyHalfWidth = 0.46f;
        const float SurfaceLift = 0.006f;

        [SerializeField, Tooltip("Nửa mũi tên hướng về phía âm của trục (trái hoặc xuống).")] SpriteRenderer negative;
        [SerializeField, Tooltip("Nửa mũi tên hướng về phía dương của trục (phải hoặc lên).")] SpriteRenderer positive;

        AxisMarkSettings _settings;
        Color _color;
        float _glow = -1;

        /// <param name="cells">Tâm các ô của khối trong hệ Visual (x, z).</param>
        /// <param name="top">Độ cao mặt trên thân khối trong hệ Visual.</param>
        /// <param name="hole">Tâm hố trong hệ Visual (x, z).</param>
        /// <param name="rimRadius">Bán kính ngoài của vành hố trong hệ Visual.</param>
        public void Attach(BlockAxis axis, IReadOnlyList<Vector2> cells, float top, Vector2 hole, float rimRadius, AxisMarkSettings settings)
        {
            _settings = settings;
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            bool horizontal = axis == BlockAxis.Horizontal;
            if (!Layout(horizontal, cells, hole, rimRadius, out float line, out float negTip, out float negStart, out float posStart, out float posTip))
            {
                if (negative) negative.gameObject.SetActive(false);
                if (positive) positive.gameObject.SetActive(false);
                return;
            }
            Place(negative, -1, horizontal, line, negStart, negTip, top);
            Place(positive, 1, horizontal, line, posStart, posTip, top);
        }

        /// <summary>
        /// Chọn đường đặt mũi tên sao cho luôn đủ hai đầu và không đè lên hố. Xét đường qua hố và từng hàng (cột) ô:
        /// nếu hố nằm giữa đường và hai bên đều đủ dài thì mỗi bên một nửa; nếu không thì mũi tên hai đầu liền thân
        /// nằm trong đoạn trống dài nhất. Ưu tiên kiểu hai bên hố, rồi đoạn dài hơn.
        /// </summary>
        bool Layout(bool horizontal, IReadOnlyList<Vector2> cells, Vector2 hole, float rim,
            out float line, out float negTip, out float negStart, out float posStart, out float posTip)
        {
            line = negTip = negStart = posStart = posTip = 0;
            float minHalf = _settings.thickness * _settings.minLengthRatio;
            float holeAlong = horizontal ? hole.x : hole.y, holeAcross = horizontal ? hole.y : hole.x;
            var lines = new List<float> { holeAcross };
            foreach (var c in cells)
            {
                float across = horizontal ? c.y : c.x;
                if (!lines.Exists(v => Mathf.Abs(v - across) < 0.01f)) lines.Add(across);
            }
            int bestRank = -1;
            float bestScore = 0;
            foreach (float l in lines)
            {
                // Đoạn ô liền nhau trên đường này chứa vị trí gần hố nhất.
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var c in cells)
                {
                    if (Mathf.Abs((horizontal ? c.y : c.x) - l) > 0.6f) continue;
                    float along = horizontal ? c.x : c.y;
                    lo = Mathf.Min(lo, along); hi = Mathf.Max(hi, along);
                }
                if (lo > hi) continue;
                float a = lo - (BodyHalfWidth - _settings.edgeInset), b = hi + (BodyHalfWidth - _settings.edgeInset);
                // Đường chạm vành hố khi khoảng cách tới tâm hố nhỏ hơn bán kính vành cộng nửa bề dày mũi tên.
                bool holeOnLine = Mathf.Abs(l - holeAcross) < rim + _settings.thickness * 0.5f && holeAlong > a && holeAlong < b;
                float gapLo = holeAlong - rim - _settings.rimGap, gapHi = holeAlong + rim + _settings.rimGap;
                int rank; float score; float nt, ns, ps, pt;
                if (holeOnLine && gapLo - a >= minHalf && b - gapHi >= minHalf)
                {
                    rank = 2; score = (gapLo - a) + (b - gapHi);
                    nt = a; ns = gapLo; ps = gapHi; pt = b;
                }
                else
                {
                    // Đoạn trống dài nhất (cả đường nếu hố không nằm trên nó); hai nửa quay lưng ở giữa đoạn.
                    float s0 = a, s1 = b;
                    if (holeOnLine) { if (gapLo - a >= b - gapHi) s1 = gapLo; else s0 = gapHi; }
                    float length = s1 - s0;
                    if (length < minHalf * 2) continue;
                    float mid = (s0 + s1) * 0.5f, overlap = _settings.thickness * 0.25f;
                    rank = 1; score = length;
                    nt = s0; ns = mid + overlap; ps = mid - overlap; pt = s1;
                }
                if (rank > bestRank || (rank == bestRank && score > bestScore))
                {
                    bestRank = rank; bestScore = score;
                    line = l; negTip = nt; negStart = ns; posStart = ps; posTip = pt;
                }
            }
            return bestRank > 0;
        }

        void Place(SpriteRenderer half, int sign, bool horizontal, float line, float start, float tip, float top)
        {
            if (!half) return;
            float length = Mathf.Abs(tip - start);
            float mid = (tip + start) * 0.5f;
            var t = half.transform;
            t.localPosition = horizontal ? new Vector3(mid, top + SurfaceLift, line) : new Vector3(line, top + SurfaceLift, mid);
            // Sprite vẽ mũi tên hướng +x; nằm phẳng trên mặt khối.
            float yaw = horizontal ? (sign > 0 ? 0 : 180) : (sign > 0 ? -90 : 90);
            t.localRotation = Quaternion.Euler(90, yaw, 0);
            float height = half.sprite.bounds.size.y;
            float scale = _settings.thickness / height;
            t.localScale = new Vector3(scale, scale, 1);
            half.drawMode = SpriteDrawMode.Sliced;
            half.size = new Vector2(length / scale, height);
            half.gameObject.SetActive(true);
        }

        /// <summary>Màu mũi tên sáng theo màu khối; <paramref name="glow"/> 0..1 làm mũi tên sáng hơn khi đang kéo.</summary>
        public void SetColor(Color blockColor, float glow)
        {
            if (_settings == null || (blockColor == _color && Mathf.Approximately(glow, _glow))) return;
            _color = blockColor;
            _glow = glow;
            var c = Color.Lerp(blockColor, Color.white, Mathf.Lerp(_settings.lighten, 1, _settings.dragGlow * Mathf.Clamp01(glow)));
            c.a = 1;
            if (negative) negative.color = c;
            if (positive) positive.color = c;
        }

#if UNITY_EDITOR
        /// <summary>Gắn hai nửa mũi tên khi dựng prefab trong Editor.</summary>
        public void EditorInit(SpriteRenderer negativeHalf, SpriteRenderer positiveHalf)
        {
            negative = negativeHalf;
            positive = positiveHalf;
        }
#endif
    }
}
