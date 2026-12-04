using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Prefab mảnh vỏ văng ra khi lớp màu ngoài của khối 2 lớp được bóc (Mechanics/LayerPeel):
    /// các mảnh nhựa màu vỏ bung tỏa quanh chu vi khối, xoay và thu nhỏ rồi tự hủy.
    /// </summary>
    public sealed class LayerPeel : MonoBehaviour
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
        static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        static readonly int FrontColorId = Shader.PropertyToID("_FrontColor");
        static readonly int BaseVertexGreenId = Shader.PropertyToID("_BaseVertexGreen");
        static readonly int GradientHeightId = Shader.PropertyToID("_GradientHeight");
        static readonly int FaceFrameId = Shader.PropertyToID("_FaceFrame");

        [SerializeField, Tooltip("Các mảnh vỏ; số con là số mảnh bung ra khi bóc lớp.")]
        Renderer[] shards = new Renderer[0];

        struct Shard
        {
            public Transform t;
            public Vector3 velocity, spin;
            public float size;
        }

        readonly List<Shard> _live = new List<Shard>();
        LayerSettings _settings;
        float _start;

        /// <param name="bounds">Khối vỏ trong hệ tọa độ của prefab này (cùng hệ gốc rig khối).</param>
        public void Play(LayerSettings settings, Bounds bounds, Color outerColor, Material outerPictureMaterial = null)
        {
            _settings = settings;
            _start = Time.time;

            var props = new MaterialPropertyBlock();
            bool hasPictureColors = outerPictureMaterial && outerPictureMaterial.shader.name == "HoleOut/Picture Cell";
            props.SetColor(ColorId, hasPictureColors ? outerPictureMaterial.GetColor("_BaseColor") : outerColor);
            props.SetColor(HighlightColorId, hasPictureColors ? outerPictureMaterial.GetColor("_HighlightColor") : Color.Lerp(outerColor, Color.white, 0.4f));
            props.SetColor(EdgeColorId, hasPictureColors ? outerPictureMaterial.GetColor("_EdgeColor") : outerColor * 0.82f);
            props.SetColor(FrontColorId, hasPictureColors ? outerPictureMaterial.GetColor("_FrontColor") : outerColor * 0.58f);
            props.SetFloat(BaseVertexGreenId, 1f);
            props.SetFloat(GradientHeightId, 0.56f);
            props.SetVector(FaceFrameId, new Vector4(0f, 1f, 2f, 2f));

            var center = bounds.center;
            int count = shards.Length;
            for (int i = 0; i < count; i++)
            {
                var r = shards[i];
                if (!r) continue;
                var t = r.transform;
                // Phân bố đều quanh viền vỏ ngoài để hiệu ứng bóc mở tỏa đẹp mọi phía.
                float angle = (count > 0 ? (i + Random.Range(-0.25f, 0.25f)) / count : 0f) * Mathf.PI * 2f;
                var ringDir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var p = new Vector3(
                    center.x + ringDir.x * bounds.extents.x * Random.Range(0.75f, 1.0f),
                    Random.Range(bounds.center.y, bounds.max.y),
                    center.z + ringDir.z * bounds.extents.z * Random.Range(0.75f, 1.0f));
                t.localPosition = p;
                t.localRotation = Random.rotation;
                r.SetPropertyBlock(props);

                var dir = (ringDir + Vector3.up * Random.Range(0.75f, 1.35f)).normalized;
                float size = settings.shardSize * Random.Range(0.75f, 1.25f);
                t.localScale = Vector3.one * size;
                _live.Add(new Shard
                {
                    t = t,
                    velocity = dir * settings.shardSpeed * Random.Range(0.8f, 1.2f),
                    spin = Random.insideUnitSphere * 640f,
                    size = size,
                });
            }
        }

        void Update()
        {
            if (_settings == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float k = (Time.time - _start) / Mathf.Max(0.05f, _settings.peelDuration);
            if (k >= 1f) { Destroy(gameObject); return; }
            float scale = 1f - k * k;
            for (int i = 0; i < _live.Count; i++)
            {
                var s = _live[i];
                s.velocity += Vector3.down * _settings.shardGravity * dt;
                s.t.localPosition += s.velocity * dt;
                s.t.localRotation *= Quaternion.Euler(s.spin * dt);
                s.t.localScale = Vector3.one * (s.size * scale);
                _live[i] = s;
            }
        }

#if UNITY_EDITOR
        /// <summary>Gắn danh sách mảnh khi dựng prefab trong Editor.</summary>
        public void EditorInit(Renderer[] parts) => shards = parts;
#endif
    }
}
