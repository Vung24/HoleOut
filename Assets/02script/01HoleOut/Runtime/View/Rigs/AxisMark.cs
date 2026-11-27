using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Prefab dấu trục (Mechanics/AxisMark) gắn vào khối một trục: hai nửa mũi tên có thân nằm hai bên hố,
    /// thân dừng trước vành hố nên không đè lên hố và số. Nửa nào quá ngắn thì ẩn.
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
            Place(negative, -1, axis, cells, top, hole, rimRadius);
            Place(positive, 1, axis, cells, top, hole, rimRadius);
        }

        void Place(SpriteRenderer half, int sign, BlockAxis axis, IReadOnlyList<Vector2> cells, float top, Vector2 hole, float rimRadius)
        {
            if (!half) return;
            bool horizontal = axis == BlockAxis.Horizontal;
            float holeAxis = horizontal ? hole.x : hole.y;
            // Ô xa nhất theo hướng này, trên cùng hàng (hoặc cột) với hố.
            float far = holeAxis;
            foreach (var c in cells)
            {
                bool sameLine = horizontal ? Mathf.Abs(c.y - hole.y) < 0.6f : Mathf.Abs(c.x - hole.x) < 0.6f;
                float a = horizontal ? c.x : c.y;
                if (sameLine && a * sign > far * sign) far = a;
            }
            float tip = far + sign * (BodyHalfWidth - _settings.edgeInset);
            float start = holeAxis + sign * (rimRadius + _settings.rimGap);
            float length = (tip - start) * sign;
            if (length < _settings.thickness * _settings.minLengthRatio) { half.gameObject.SetActive(false); return; }

            float mid = (tip + start) * 0.5f;
            var t = half.transform;
            t.localPosition = horizontal ? new Vector3(mid, top + SurfaceLift, hole.y) : new Vector3(hole.x, top + SurfaceLift, mid);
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
