using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Bụi nhỏ ở mép sau khối, dùng cùng hiệu ứng với bước chạy của nhân vật.</summary>
    public sealed class BlockMoveDust
    {
        readonly BoardVisuals _visuals;
        readonly Transform _root;
        ParticleSystem _dust;
        int _blockId = -1;
        Vector3 _lastPosition;
        float _distance;

        public BlockMoveDust(BoardVisuals visuals, Transform root)
        {
            _visuals = visuals;
            _root = root;
        }

        public void Stop(int blockId) { if (_blockId == blockId) Stop(); }
        public void Stop() { _blockId = -1; _distance = 0; }

        /// <summary>Phát bụi theo quãng đường kéo, ở mép sau khối; bỏ chuyển động quá chậm và bước nhảy vị trí lớn.</summary>
        public void Render(int blockId, Vector3 position, Vector2Int size, float dt)
        {
            if (!_visuals.BlockMoveDustPrefab || _visuals.BlockMoveDustScale <= 0 || _visuals.BlockMoveDustDensity <= 0)
            {
                Stop();
                return;
            }
            position = BoardSpace.BoardPlane(0.06f).ClosestPointOnPlane(position);
            if (_blockId != blockId)
            {
                _blockId = blockId;
                _lastPosition = position;
                _distance = 0;
                return;
            }
            var previous = _lastPosition;
            _lastPosition = position;
            float cell = BoardSpace.BoardCell * BoardSpace.Scale;
            float distance = Vector3.Distance(position, previous);
            if (dt <= 0 || distance <= _visuals.BlockMoveDustMinSpeed * cell * dt) return;
            if (distance > cell) { _distance = 0; return; }
            _distance += distance;
            float spacing = cell / _visuals.BlockMoveDustDensity;
            int count = Mathf.Min(8, Mathf.FloorToInt(_distance / spacing));
            if (count == 0) return;
            _distance %= spacing;
            if (!_dust) Create();

            var direction = (position - previous) / distance;
            var normal = BoardSpace.LeanRotation * Vector3.up;
            var side = Vector3.Cross(normal, direction);
            var local = Quaternion.Inverse(BoardSpace.LeanRotation) * direction;
            float edgeX = Mathf.Abs(local.x) > 0.001f ? size.x * 0.5f / Mathf.Abs(local.x) : float.PositiveInfinity;
            float edgeZ = Mathf.Abs(local.z) > 0.001f ? size.y * 0.5f / Mathf.Abs(local.z) : float.PositiveInfinity;
            var offset = direction * ((Mathf.Min(edgeX, edgeZ) + 0.03f) * cell);
            _dust.transform.SetPositionAndRotation(position - offset, Quaternion.LookRotation(-direction, normal));
            _dust.transform.localScale = Vector3.one * (BoardSpace.BoardCell * _visuals.BlockMoveDustScale);
            for (int i = 0; i < count; i++)
            {
                var particle = new ParticleSystem.EmitParams
                {
                    position = Vector3.Lerp(previous, position, (i + 1f) / count) - offset + side * Random.Range(-0.15f, 0.15f) * cell,
                    velocity = (-direction * 0.18f + normal * 0.18f + side * Random.Range(-0.12f, 0.12f)) * cell
                };
                _dust.Emit(particle, 1);
            }
        }

        void Create()
        {
            // Chỉ tạo phần bụi của prefab nhân vật, nhận root trực tiếp và được dọn cùng màn.
            _dust = Object.Instantiate(_visuals.BlockMoveDustPrefab, _root);
            _dust.name = "BlockMoveDust";
            _dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _dust.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;
            var emission = _dust.emission;
            emission.enabled = false;
            _dust.gameObject.SetActive(true);
            _dust.Play();
        }
    }
}
