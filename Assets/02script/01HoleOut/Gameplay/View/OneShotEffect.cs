using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Pool particle theo prefab, thuộc gốc hiệu ứng và được hủy cùng màn.</summary>
    public sealed class OneShotEffect : MonoBehaviour
    {
        const int MaxIdlePerPrefab = 4;
        sealed class Instance
        {
            public GameObject Object;
            public ParticleSystem[] Systems;
            public float Until;
            public bool Playing;
        }

        sealed class PrefabPool
        {
            public float Lifetime;
            public readonly List<Instance> Instances = new List<Instance>();
        }

        readonly Dictionary<GameObject, PrefabPool> _pools = new Dictionary<GameObject, PrefabPool>();
        static OneShotEffect _unparented;

        public static GameObject Play(GameObject prefab, Transform parent, Vector3 position, Quaternion rotation, float scale)
        {
            if (!prefab) return null;
            // Gốc do view tạo lúc chạy: chỉ lấy component ngay trên gốc được truyền vào,
            // không tìm trong scene/hierarchy. Component và các instance sống cùng gốc này.
            OneShotEffect owner;
            if (parent)
            {
                owner = parent.GetComponent<OneShotEffect>();
                if (!owner) owner = parent.gameObject.AddComponent<OneShotEffect>();
            }
            else
            {
                if (!_unparented) _unparented = new GameObject("OneShotEffects").AddComponent<OneShotEffect>();
                owner = _unparented;
            }
            return owner.PlayPooled(prefab, position, rotation, scale);
        }

        GameObject PlayPooled(GameObject prefab, Vector3 position, Quaternion rotation, float scale)
        {
            if (!_pools.TryGetValue(prefab, out var pool))
            {
                pool = new PrefabPool { Lifetime = 0.1f };
                foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    pool.Lifetime = Mathf.Max(pool.Lifetime, main.startDelay.constantMax + main.duration + main.startLifetime.constantMax);
                }
                _pools.Add(prefab, pool);
            }
            Instance instance = null;
            foreach (var candidate in pool.Instances)
                if (!candidate.Playing && candidate.Object) { instance = candidate; break; }
            if (instance == null)
            {
                var created = Instantiate(prefab, transform);
                instance = new Instance { Object = created, Systems = created.GetComponentsInChildren<ParticleSystem>(true) };
                foreach (var ps in instance.Systems)
                {
                    var main = ps.main;
                    main.loop = false;
                    main.stopAction = ParticleSystemStopAction.None;
                }
                pool.Instances.Add(instance);
            }
            var go = instance.Object;
            go.transform.SetPositionAndRotation(position, rotation);
            // Scale là kích thước thế giới; gốc bàn có thể được co theo màn hình.
            var parentScale = transform.lossyScale;
            go.transform.localScale = new Vector3(
                scale / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
                scale / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
                scale / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
            go.SetActive(true);
            foreach (var ps in instance.Systems)
            {
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Play(false);
            }
            instance.Playing = true;
            instance.Until = Time.time + pool.Lifetime;
            return go;
        }

        void Update()
        {
            foreach (var pool in _pools.Values)
            {
                int idle = 0;
                for (int i = pool.Instances.Count - 1; i >= 0; i--)
                {
                    var instance = pool.Instances[i];
                    if (!instance.Object) { pool.Instances.RemoveAt(i); continue; }
                    if (instance.Playing && Time.time >= instance.Until)
                    {
                        foreach (var ps in instance.Systems) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                        instance.Object.SetActive(false);
                        instance.Playing = false;
                    }
                    if (!instance.Playing && ++idle > MaxIdlePerPrefab)
                    {
                        Destroy(instance.Object);
                        pool.Instances.RemoveAt(i);
                    }
                }
            }
        }
    }
}
