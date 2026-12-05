using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Hiệu ứng của hố trên khay: bụi khi hố đập xuống khay, chấm sáng khi nhân vật lọt hố và hiệu ứng khi hố đầy.
    /// Chỉ trình diễn; không đổi trạng thái hố, nên tắt hay bỏ lớp này không ảnh hưởng số đếm, đóng hố và trả chỗ.
    /// Pool hiệu ứng giữ qua các màn.
    /// </summary>
    public sealed class HoleEffects
    {
        const float FxLifetime = 2.5f;

        readonly DockVisuals _visuals;
        readonly Transform _poolRoot;
        readonly List<GameObject> _fxPool = new List<GameObject>();
        readonly List<float> _fxUntil = new List<float>();
        readonly List<ParticleSystem> _fxSystems = new List<ParticleSystem>();
        readonly Dictionary<ParticleSystem, Color> _fxBaseColors = new Dictionary<ParticleSystem, Color>();
        readonly List<GateSuctionFx> _suctionPool = new List<GateSuctionFx>();
        ParticleSystem _catchSparks;

        public HoleEffects(DockVisuals visuals, Transform poolRoot)
        {
            _visuals = visuals;
            _poolRoot = poolRoot;
        }

        public void Clear()
        {
            for (int i = 0; i < _fxPool.Count; i++) { if (_fxPool[i]) _fxPool[i].SetActive(false); _fxUntil[i] = 0; }
            for (int i = 0; i < _suctionPool.Count; i++) { if (_suctionPool[i]) _suctionPool[i].StopImmediate(); }
        }

        /// <summary>Tạo sẵn hệ hạt và hiệu ứng hố đầy lúc nạp màn, tránh khựng ở lần phát đầu.</summary>
        public void Prewarm(int completeEffects)
        {
            if (_visuals.CatchSparks > 0 || _visuals.SlamDust > 0) CatchSparks();
            var suction = _visuals.GateSuction;
            if (suction != null && suction.enabled && suction.prefab)
            {
                for (int i = _suctionPool.Count; i < 2; i++)
                {
                    var fx = Object.Instantiate(suction.prefab, _poolRoot);
                    fx.name = "GateSuctionFx_" + i;
                    fx.StopImmediate();
                    _suctionPool.Add(fx);
                }
            }
            if (!_visuals.HoleCompleteEffect) return;
            for (int i = _fxPool.Count; i < completeEffects; i++)
            {
                var fx = Object.Instantiate(_visuals.HoleCompleteEffect, _poolRoot);
                fx.SetActive(false);
                _fxPool.Add(fx);
                _fxUntil.Add(0);
            }
        }

        /// <summary>Nhân vật lọt hố: tung vài chấm tròn màu hố từ miệng hố. Cú nảy của hố do rig hố lo.</summary>
        public void PlayCatch(HoleRig rig, string color, float holeScale)
        {
            int count = _visuals.CatchSparks;
            if (count <= 0 || !rig) return;
            var ps = CatchSparks();
            if (!ps) return;
            var tint = _visuals.Palette.ColorOf(color);
            float mouth = rig.MouthRadius > 0 ? rig.MouthRadius : 0.3f * holeScale;
            var center = rig.transform.position + Vector3.up * 0.1f;
            float speed = _visuals.CatchSparkSpeed, size = _visuals.CatchSparkSize * holeScale;
            var p = new ParticleSystem.EmitParams();
            float phase = Random.value * Mathf.PI * 2;
            for (int i = 0; i < count; i++)
            {
                // Tỏa đều quanh miệng hố, hơi lệch ngẫu nhiên để mỗi lần trông khác nhau.
                float a = phase + i * Mathf.PI * 2 / count + Random.Range(-0.25f, 0.25f);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                p.position = center + dir * (mouth * 0.6f);
                p.velocity = dir * (speed * Random.Range(0.35f, 0.6f)) + Vector3.up * (speed * Random.Range(0.8f, 1.2f));
                p.startSize = size * Random.Range(0.85f, 1.15f);
                p.startColor = tint;
                p.startLifetime = Random.Range(0.35f, 0.5f);
                ps.Emit(p, 1);
            }
        }

        /// <summary>
        /// Hố đập xuống khay: vòng bụi sáng tỏa ra sát mặt khay quanh miệng hố, kèm vài chấm màu hố bật lên.
        /// Dùng chung hệ hạt với hiệu ứng lọt hố.
        /// </summary>
        public void PlaySlam(HoleRig rig, string color, float holeScale)
        {
            int count = _visuals.SlamDust;
            if (count <= 0 || !rig) return;
            var ps = CatchSparks();
            if (!ps) return;
            var tint = _visuals.Palette.ColorOf(color);
            // Bụi gần trắng, ánh màu hố: nổi trên khay mà không lấn màu hố.
            var dust = Color.Lerp(Color.white, tint, 0.25f);
            float mouth = rig.MouthRadius > 0 ? rig.MouthRadius : 0.3f * holeScale;
            var center = rig.transform.position + Vector3.up * 0.04f;
            float speed = _visuals.SlamDustSpeed, size = _visuals.CatchSparkSize * holeScale;
            var p = new ParticleSystem.EmitParams();
            float phase = Random.value * Mathf.PI * 2;
            for (int i = 0; i < count; i++)
            {
                float a = phase + i * Mathf.PI * 2 / count + Random.Range(-0.12f, 0.12f);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                p.position = center + dir * (mouth * 1.05f);
                p.velocity = dir * (speed * Random.Range(0.8f, 1.15f)) + Vector3.up * (speed * Random.Range(0.12f, 0.25f));
                p.startSize = size * Random.Range(1.1f, 1.6f);
                p.startColor = dust;
                p.startLifetime = Random.Range(0.22f, 0.32f);
                ps.Emit(p, 1);
            }
            int sparks = Mathf.Max(0, _visuals.CatchSparks);
            for (int i = 0; i < sparks; i++)
            {
                float a = phase + (i + 0.5f) * Mathf.PI * 2 / Mathf.Max(1, sparks);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                p.position = center + dir * (mouth * 0.8f);
                p.velocity = dir * (speed * Random.Range(0.25f, 0.4f)) + Vector3.up * (speed * Random.Range(0.9f, 1.2f));
                p.startSize = size * Random.Range(0.8f, 1.1f);
                p.startColor = tint;
                p.startLifetime = Random.Range(0.4f, 0.55f);
                ps.Emit(p, 1);
            }
        }

        /// <summary>
        /// Phát mảnh hộp nhỏ tại các điểm trên mặt cắt cổng, tô cùng shader và màu mặt với khối.
        /// <paramref name="side"/> là hướng dọc cổng, <paramref name="up"/> là pháp tuyến mặt bàn (vector đơn vị).
        /// </summary>
        public void EmitChips(string colorKey, MaterialPropertyBlock look, List<Vector3> points, Vector3 outward, Vector3 side, Vector3 up)
        {
            if (points.Count == 0) return;
            var ps = ExitChips(colorKey, look);
            if (!ps) return;
            // Góc nghiêng bàn có thể khác giữa các màn: cập nhật hướng trọng lực mỗi lần phát.
            var gravity = ps.forceOverLifetime;
            var g = -up * 9.81f;
            gravity.x = g.x; gravity.y = g.y; gravity.z = g.z;
            float speed = _visuals.ExitChipSpeed;
            float size = _visuals.ExitChipSize * BoardSpace.BoardCell * BoardSpace.Scale;
            var p = new ParticleSystem.EmitParams { startColor = Color.white };
            foreach (var point in points)
            {
                p.position = point;
                // Giữ đà lao ra nhẹ, xòe hai bên ít, bật lên khỏi mặt bàn rồi rơi gần cổng.
                p.velocity = outward * (speed * Random.Range(0.25f, 0.5f))
                             + side * (speed * Random.Range(-0.25f, 0.25f))
                             + up * (speed * Random.Range(0.3f, 0.75f));
                // Phần lớn mảnh nhỏ, thỉnh thoảng một mảnh to: trông giống vụn thật hơn kích cỡ đều nhau.
                float r = Random.value;
                p.startSize3D = new Vector3(Random.Range(0.8f, 1.25f), Random.Range(0.6f, 1.1f), Random.Range(0.8f, 1.25f))
                                * size * Mathf.Lerp(0.45f, 1.3f, r * r);
                p.rotation3D = new Vector3(Random.Range(0, 360f), Random.Range(0, 360f), Random.Range(0, 360f));
                p.angularVelocity3D = Random.insideUnitSphere * 420f;
                p.startLifetime = Random.Range(0.35f, 0.55f);
                ps.Emit(p, 1);
            }
        }

        readonly Dictionary<string, ParticleSystem> _exitChips = new Dictionary<string, ParticleSystem>();

        /// <summary>Mỗi màu khối một hệ hạt mesh hộp (cùng material khối, khác bộ màu mặt), phát bằng Emit.</summary>
        ParticleSystem ExitChips(string colorKey, MaterialPropertyBlock look)
        {
            colorKey ??= "";
            if (_exitChips.TryGetValue(colorKey, out var cached) && cached)
            {
                // Màu mặt có thể đổi theo tranh của màn: luôn áp bộ màu của khối vừa thoát.
                if (look != null) cached.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(look);
                return cached;
            }
            if (!_visuals.ExitChipsPrefab)
            {
                Debug.LogWarning("HoleOut: chưa gán prefab mảnh vụn khi khối thoát cổng (HoleOutVisuals).");
                return null;
            }
            // Prefab đặt trọng lực của hệ hạt bằng 0; EmitChips đặt lực vuông góc mặt bàn nghiêng mỗi lần phát.
            var ps = Object.Instantiate(_visuals.ExitChipsPrefab, _poolRoot);
            ps.name = "ExitChips_" + colorKey;
            if (look != null) ps.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(look);
            ps.Play();
            _exitChips[colorKey] = ps;
            return ps;
        }

        /// <summary>
        /// Bắt đầu hiệu ứng hút tại mặt cắt cổng khi khối trượt qua; tái dùng bản rảnh trong pool.
        /// Trả về instance đang chạy để <see cref="HoleView"/> gọi <see cref="GateSuctionFx.EndSuction"/> khi khối thoát xong.
        /// </summary>
        public GateSuctionFx BeginGateSuction(
            string colorKey,
            Vector3 gateOuterCenter,
            Vector3 outward,
            Vector3 up,
            float widthCells,
            float boardCellWorld,
            float gateMarginWorld)
        {
            var settings = _visuals.GateSuction;
            if (settings == null || !settings.enabled || settings.intensity <= 0.001f || !settings.prefab) return null;

            GateSuctionFx fx = null;
            for (int i = 0; i < _suctionPool.Count; i++)
            {
                var candidate = _suctionPool[i];
                if (candidate && !candidate.IsBusy) { fx = candidate; break; }
            }
            if (!fx)
            {
                fx = Object.Instantiate(settings.prefab, _poolRoot);
                fx.name = "GateSuctionFx_" + _suctionPool.Count;
                _suctionPool.Add(fx);
            }
            var baseColor = _visuals.Palette.ColorOf(colorKey);
            var highlightColor = colorKey != null ? HighlightColor(colorKey) : Color.white;
            fx.Begin(gateOuterCenter, outward, up, widthCells, boardCellWorld, gateMarginWorld, baseColor, highlightColor, settings);
            return fx;
        }

        /// <summary>Hố đầy: tái dùng instance đã chạy xong, bật lại để particle phát từ đầu.</summary>
        public void PlayComplete(HoleRig rig, string color)
        {
            if (!_visuals.HoleCompleteEffect || !rig) return;
            var pos = rig.transform.position + Vector3.up * 0.2f;
            float now = Time.time;
            int slot = -1;
            for (int i = 0; i < _fxPool.Count; i++)
                if (_fxPool[i] && now >= _fxUntil[i]) { slot = i; break; }
            GameObject fx;
            if (slot < 0)
            {
                fx = Object.Instantiate(_visuals.HoleCompleteEffect, _poolRoot);
                _fxPool.Add(fx);
                _fxUntil.Add(0);
                slot = _fxPool.Count - 1;
            }
            else fx = _fxPool[slot];
            fx.SetActive(false);
            Tint(fx, color != null ? HighlightColor(color) : Color.white);
            fx.transform.SetPositionAndRotation(pos, Quaternion.identity);
            fx.SetActive(true);
            _fxUntil[slot] = now + FxLifetime;
        }

        /// <summary>Một hệ hạt billboard dùng chung cho mọi hố, phát bằng Emit; màu lấy theo hố qua startColor.</summary>
        ParticleSystem CatchSparks()
        {
            if (_catchSparks) return _catchSparks;
            if (!_visuals.CatchSparksPrefab)
            {
                Debug.LogWarning("HoleOut: chưa gán prefab hạt cho hiệu ứng nhân vật lọt hố (HoleOutVisuals).");
                return null;
            }
            // Prefab loop, không tự phát: chạy liên tục để hạt Emit lúc nào cũng được mô phỏng.
            _catchSparks = Object.Instantiate(_visuals.CatchSparksPrefab, _poolRoot);
            _catchSparks.name = "HoleCatchSparks";
            _catchSparks.Play();
            return _catchSparks;
        }

        /// <summary>Nhuộm hạt hiệu ứng theo màu hố, giữ độ trong suốt gốc của từng hệ hạt.</summary>
        void Tint(GameObject fx, Color tint)
        {
            fx.GetComponentsInChildren(true, _fxSystems);
            foreach (var ps in _fxSystems)
            {
                var main = ps.main;
                if (!_fxBaseColors.TryGetValue(ps, out var baseColor))
                    _fxBaseColors[ps] = baseColor = main.startColor.color;
                var c = tint;
                c.a = baseColor.a;
                main.startColor = c;
            }
        }

        /// <summary>Màu vạch sáng của màu chuẩn, dùng nhuộm hạt hiệu ứng hố đầy.</summary>
        Color HighlightColor(string code) =>
            PaletteSO.TryGetSwatch(code, out var swatch)
                ? PaletteSO.FromHex(swatch.highlight)
                : _visuals.Palette.ColorOf(code);
    }
}
