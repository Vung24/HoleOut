using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Prefab mảnh băng văng ra khi vỏ băng vỡ: mỗi con là một mảnh (mesh và material chỉnh trong prefab).
    /// Mảnh rải ngẫu nhiên trong khối vỏ, văng ra ngoài, rơi theo trọng lực, thu nhỏ rồi cả prefab tự hủy.
    /// </summary>
    public sealed class IceShatter : MonoBehaviour
    {
        static readonly int CrackId = Shader.PropertyToID("_Crack");
        static readonly int FlashId = Shader.PropertyToID("_Flash");

        [SerializeField, Tooltip("Các mảnh băng; số con là số mảnh.")]
        Renderer[] shards = new Renderer[0];

        struct Shard
        {
            public Transform t;
            public Vector3 velocity, spin;
            public float size;
        }

        readonly List<Shard> _live = new List<Shard>();
        IceSettings _settings;
        float _start;

        /// <param name="bounds">Khối vỏ băng trong hệ tọa độ của prefab này (cùng hệ gốc rig khối).</param>
        public void Play(IceSettings settings, Bounds bounds, float crack)
        {
            _settings = settings;
            _start = Time.time;
            var props = new MaterialPropertyBlock();
            props.SetFloat(CrackId, crack);
            props.SetFloat(FlashId, 0.4f);
            var center = bounds.center;
            foreach (var r in shards)
            {
                if (!r) continue;
                var t = r.transform;
                var p = new Vector3(
                    Random.Range(bounds.min.x, bounds.max.x),
                    Random.Range(bounds.center.y, bounds.max.y),
                    Random.Range(bounds.min.z, bounds.max.z));
                t.localPosition = p;
                t.localRotation = Random.rotation;
                r.SetPropertyBlock(props);
                var outward = new Vector3(p.x - center.x, 0, p.z - center.z);
                if (outward.sqrMagnitude < 1e-4f) outward = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f));
                var dir = (outward.normalized + Vector3.up * Random.Range(0.8f, 1.5f)).normalized;
                float size = settings.shardSize * Random.Range(0.6f, 1.3f);
                t.localScale = Vector3.one * size;
                _live.Add(new Shard
                {
                    t = t,
                    velocity = dir * settings.shardSpeed * Random.Range(0.7f, 1.2f),
                    spin = Random.insideUnitSphere * 720f,
                    size = size,
                });
            }
        }

        void Update()
        {
            if (_settings == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float k = (Time.time - _start) / _settings.shatterDuration;
            if (k >= 1) { Destroy(gameObject); return; }
            float scale = 1 - k * k;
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
