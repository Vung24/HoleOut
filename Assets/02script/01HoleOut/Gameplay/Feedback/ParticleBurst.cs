using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Phát lại hoặc dọn mọi hệ hạt con của một cụm hiệu ứng (dùng cho hiệu ứng UI đặt sẵn trong scene).</summary>
    public static class ParticleBurst
    {
        static readonly List<ParticleSystem> Systems = new List<ParticleSystem>();

        public static void Restart(GameObject root)
        {
            if (!root) return;
            root.SetActive(true);
            root.GetComponentsInChildren(true, Systems);
            foreach (var ps in Systems)
            {
                var main = ps.main;
                main.stopAction = ParticleSystemStopAction.None;
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Play(false);
            }
        }

        public static void Clear(GameObject root)
        {
            if (!root) return;
            root.GetComponentsInChildren(true, Systems);
            foreach (var ps in Systems) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
