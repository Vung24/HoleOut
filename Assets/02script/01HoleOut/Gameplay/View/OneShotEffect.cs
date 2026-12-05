using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Phát một prefab particle một lần tại chỗ rồi tự hủy khi mọi hệ hạt đã tắt.</summary>
    public static class OneShotEffect
    {
        public static GameObject Play(GameObject prefab, Transform parent, Vector3 position, Quaternion rotation, float scale)
        {
            if (!prefab) return null;
            var go = Object.Instantiate(prefab, parent);
            go.transform.SetPositionAndRotation(position, rotation);
            // Scale là kích thước thế giới; gốc bàn có thể được co theo màn hình.
            var parentScale = parent ? parent.lossyScale : Vector3.one;
            go.transform.localScale = new Vector3(
                scale / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
                scale / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
                scale / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
            float life = 0;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.loop = false;
                life = Mathf.Max(life, main.startDelay.constantMax + main.duration + main.startLifetime.constantMax);
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Play(false);
            }
            Object.Destroy(go, Mathf.Max(0.1f, life));
            return go;
        }
    }
}
