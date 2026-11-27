using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Pháo giấy và pháo hoa trên HUD khi hiện bảng thắng. Chỉ trình diễn: phát lại mọi hệ hạt con khi gọi
    /// <see cref="Play"/>, dọn sạch khi <see cref="Stop"/>. Bỏ component này không ảnh hưởng luồng thắng.
    /// </summary>
    public sealed class WinCelebration : MonoBehaviour
    {
        [Tooltip("Các cụm hiệu ứng (UIParticle) phát cùng lúc khi thắng, ví dụ pháo giấy trái/phải.")]
        [SerializeField] List<GameObject> _bursts = new List<GameObject>();
        [Tooltip("Hiệu ứng phát trễ hơn một chút sau pháo giấy (tùy chọn).")]
        [SerializeField] List<GameObject> _followUps = new List<GameObject>();
        [SerializeField, Min(0)] float _followUpDelay = 0.35f;

        void Awake() => Stop();

        public void Play()
        {
            gameObject.SetActive(true);
            CancelInvoke(nameof(PlayFollowUps));
            _bursts.ForEach(ParticleBurst.Restart);
            _followUps.ForEach(ParticleBurst.Clear);
            if (_followUps.Count > 0) Invoke(nameof(PlayFollowUps), _followUpDelay);
        }

        public void Stop()
        {
            CancelInvoke(nameof(PlayFollowUps));
            _bursts.ForEach(ParticleBurst.Clear);
            _followUps.ForEach(ParticleBurst.Clear);
        }

        void PlayFollowUps() => _followUps.ForEach(ParticleBurst.Restart);
    }
}
