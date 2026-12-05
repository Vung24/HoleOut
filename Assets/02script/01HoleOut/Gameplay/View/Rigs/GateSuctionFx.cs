using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Hiệu ứng 3D hút khối qua cổng: quầng sáng miệng hút, tia gai khe cắt, vệt sáng tốc độ,
    /// hạt sáng hội tụ vào khe cổng và tia sáng phụt nhẹ ở mép ngoài.
    /// Các hệ hạt con được gắn sẵn từ prefab; hệ tọa độ cục bộ đặt +Z là hướng thoát, +Y là pháp tuyến bàn, +X là dọc miệng cổng.
    /// </summary>
    public sealed class GateSuctionFx : MonoBehaviour
    {
        static readonly GateSuctionSettings DefaultSettings = new GateSuctionSettings();

        // Hệ số alpha chuẩn của từng lớp (giữ màu cổng rực rỡ, tránh cháy trắng khi cộng dồn Additive).
        const float MouthGlowAlpha = 0.30f;
        const float SlitSpikesAlpha = 0.38f;
        const float StreakAlpha = 0.90f;
        const float GlowLineAlpha = 0.52f;
        const float SparkAlpha = 0.88f;
        const float SpillAlpha = 0.85f;

        // Mật độ và tốc độ gốc cho một cổng rộng 1 ô (tự nhân theo bề ngang thực tế khi phát).
        const float BaseMouthRate = 3f;
        const float BaseSpikesRate = 5.5f;
        const float BaseStreakRate = 48f;
        const float BaseGlowLineRate = 50f;
        const float BaseSparkRate = 52f;
        const int BaseSpillBurst = 14;

        [SerializeField] ParticleSystem mouthGlow;
        [SerializeField] ParticleSystem slitSpikes;
        [SerializeField] ParticleSystem suctionStreaks;
        [SerializeField] ParticleSystem suctionGlowLines;
        [SerializeField] ParticleSystem suctionSparks;
        [SerializeField] ParticleSystem exitSpill;

        bool _emitting;

        public ParticleSystem MouthGlow => mouthGlow;
        public ParticleSystem SlitSpikes => slitSpikes;
        public ParticleSystem SuctionStreaks => suctionStreaks;
        public ParticleSystem SuctionGlowLines => suctionGlowLines;
        public ParticleSystem SuctionSparks => suctionSparks;
        public ParticleSystem ExitSpill => exitSpill;

        /// <summary>Còn đang phát hoặc còn hạt bay chưa tan hết (dùng để pool tái sử dụng an toàn).</summary>
        public bool IsBusy => _emitting
            || Alive(mouthGlow) || Alive(slitSpikes) || Alive(suctionStreaks)
            || Alive(suctionGlowLines) || Alive(suctionSparks) || Alive(exitSpill);

        /// <summary>
        /// Bắt đầu hút khối tại mặt cắt cổng <paramref name="gateOuterCenter"/> (mép ngoài nơi thân khối bị cắt).
        /// <paramref name="outward"/> là hướng khối thoát ra, <paramref name="up"/> là pháp tuyến mặt bàn nghiêng.
        /// </summary>
        public void Begin(
            Vector3 gateOuterCenter,
            Vector3 outward,
            Vector3 up,
            float widthCells,
            float boardCellWorld,
            float gateMarginWorld,
            Color baseColor,
            Color highlightColor,
            GateSuctionSettings settings = null)
        {
            var s = settings ?? DefaultSettings;
            if (!s.enabled || s.intensity <= 0.001f)
            {
                StopImmediate();
                return;
            }

            Vector3 fwd = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.forward;
            Vector3 normal = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            transform.SetPositionAndRotation(gateOuterCenter, Quaternion.LookRotation(fwd, normal));
            transform.localScale = Vector3.one;
            if (!gameObject.activeSelf) gameObject.SetActive(true);

            float cell = Mathf.Max(0.1f, boardCellWorld);
            float margin = Mathf.Max(0.05f, gateMarginWorld);
            float span = Mathf.Max(1f, widthCells);
            float widthWorld = span * cell;
            float sizeMul = Mathf.Clamp(s.scale, 0.4f, 2f);
            float speedMul = Mathf.Clamp(s.streakSpeed, 0.4f, 2.5f);
            float rateMul = Mathf.Clamp(s.emitRateScale, 0.2f, 2.5f) * Mathf.Lerp(1f, span, 0.72f);
            float intensity = Mathf.Clamp(s.intensity, 0f, 2f);

            // Màu additive cần độ sáng tối thiểu để các khối tối (đen, xanh đậm) vẫn nổi rõ luồng hút.
            Color vividBase = EnsureAdditiveVisible(baseColor, highlightColor, 0.46f);
            Color vividHi = EnsureAdditiveVisible(highlightColor, Color.white, 0.70f);
            Color mouthCol = WithAlpha(Color.Lerp(vividBase, vividHi, 0.25f), MouthGlowAlpha * intensity);
            Color spikesCol = WithAlpha(Color.Lerp(vividBase, vividHi, 0.55f), SlitSpikesAlpha * intensity);
            Color streakCol = WithAlpha(Color.Lerp(vividHi, Color.white, s.whiteHighlightMix), StreakAlpha * intensity);
            Color glowLineCol = WithAlpha(Color.Lerp(vividBase, vividHi, 0.42f), GlowLineAlpha * intensity);
            Color sparkCol = WithAlpha(Color.Lerp(vividHi, Color.white, Mathf.Clamp01(s.whiteHighlightMix + 0.12f)), SparkAlpha * intensity);
            Color spillCol = WithAlpha(Color.Lerp(vividHi, Color.white, 0.42f), SpillAlpha * intensity);

            // 1. Quầng sáng chữ V mở vào lòng bàn ngay miệng cổng (nằm gọn trong bề rộng cổng, không tràn tường).
            if (mouthGlow)
            {
                float mouthDepth = (margin + 0.88f * cell) * sizeMul;
                mouthGlow.transform.localPosition = new Vector3(0f, -0.04f * cell, -mouthDepth * 0.5f - 0.04f * cell);
                var main = mouthGlow.main;
                main.startColor = mouthCol;
                main.startSizeX = widthWorld * 1.04f * sizeMul;
                main.startSizeY = 1f;
                main.startSizeZ = mouthDepth;
                var em = mouthGlow.emission;
                em.rateOverTime = BaseMouthRate * Mathf.Clamp(s.emitRateScale, 0.2f, 2.5f);
                RestartSystem(mouthGlow);
                mouthGlow.Emit(1);
            }

            // 2. Dải tia gai năng lượng lóe dọc khe cắt cổng (nằm ngang vai khối 3D để ôm lấy mép cắt).
            if (slitSpikes)
            {
                float spikeDepth = 0.64f * cell * sizeMul;
                slitSpikes.transform.localPosition = new Vector3(0f, 0.28f * cell, -spikeDepth * 0.5f - 0.03f * cell);
                var main = slitSpikes.main;
                main.startColor = spikesCol;
                main.startSizeX = widthWorld * 0.98f * sizeMul;
                main.startSizeY = 1f;
                main.startSizeZ = spikeDepth;
                var em = slitSpikes.emission;
                em.rateOverTime = BaseSpikesRate * Mathf.Clamp(s.emitRateScale, 0.2f, 2.5f);
                RestartSystem(slitSpikes);
                slitSpikes.Emit(1);
            }

            // Vùng hút phía trong bàn: sinh hạt trước cổng và kéo nhanh qua khe tới z ≈ 0.
            float suctionOriginZ = -(margin + 0.68f * cell);
            float suctionBoxDepth = 0.50f * cell;
            float suctionBoxHeight = 0.34f * cell;
            float suctionY = 0.30f * cell;
            float pullSpeed = (margin + 0.80f * cell) / 0.16f * speedMul;

            // 3. Tia tốc độ kéo dài (magic_line StretchedBillboard) lao vào khe cổng.
            if (suctionStreaks)
            {
                ConfigureSuctionStream(
                    suctionStreaks,
                    new Vector3(0f, suctionY, suctionOriginZ),
                    new Vector3(widthWorld * 0.90f, suctionBoxHeight, suctionBoxDepth),
                    streakCol,
                    pullSpeed * 0.85f, pullSpeed * 1.25f,
                    0.12f * cell * sizeMul, 0.26f * cell * sizeMul,
                    BaseStreakRate * rateMul,
                    Mathf.RoundToInt(8 * Mathf.Lerp(1f, span, 0.65f)));
            }

            // 4. Vệt sáng màu mềm kéo dài (glow1 StretchedBillboard) tạo luồng năng lượng bao quanh tia trắng.
            if (suctionGlowLines)
            {
                ConfigureSuctionStream(
                    suctionGlowLines,
                    new Vector3(0f, suctionY, suctionOriginZ),
                    new Vector3(widthWorld * 0.96f, suctionBoxHeight, suctionBoxDepth),
                    glowLineCol,
                    pullSpeed * 0.78f, pullSpeed * 1.15f,
                    0.07f * cell * sizeMul, 0.17f * cell * sizeMul,
                    BaseGlowLineRate * rateMul,
                    Mathf.RoundToInt(10 * Mathf.Lerp(1f, span, 0.65f)));
            }

            // 5. Hạt lấp lánh bị hút cuốn vào khe cổng.
            if (suctionSparks)
            {
                ConfigureSuctionStream(
                    suctionSparks,
                    new Vector3(0f, suctionY + 0.04f * cell, suctionOriginZ),
                    new Vector3(widthWorld * 0.98f, suctionBoxHeight * 1.1f, suctionBoxDepth * 1.1f),
                    sparkCol,
                    pullSpeed * 0.72f, pullSpeed * 1.12f,
                    0.055f * cell * sizeMul, 0.115f * cell * sizeMul,
                    BaseSparkRate * rateMul,
                    Mathf.RoundToInt(8 * Mathf.Lerp(1f, span, 0.65f)));
            }

            // 6. Tia sáng phụt nhẹ ra mép ngoài cổng ngay lúc bắt đầu trượt qua (phối hợp với ExitChips 3D).
            if (exitSpill)
            {
                exitSpill.transform.localPosition = new Vector3(0f, 0.20f * cell, 0.02f * cell);
                var shape = exitSpill.shape;
                shape.scale = new Vector3(widthWorld * 0.82f, 0.18f * cell, 0.06f * cell);
                var main = exitSpill.main;
                main.startColor = spillCol;
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f * cell * speedMul, 3.2f * cell * speedMul);
                main.startSize = new ParticleSystem.MinMaxCurve(0.06f * cell * sizeMul, 0.14f * cell * sizeMul);
                RestartSystem(exitSpill);
                int count = Mathf.RoundToInt(BaseSpillBurst * Mathf.Lerp(1f, span, 0.6f) * Mathf.Max(0f, s.spillBurstScale));
                if (count > 0) exitSpill.Emit(count);
            }

            _emitting = true;
        }

        /// <summary>Ngừng phát hạt hút mới khi thân khối đã rời hẳn cổng; các hạt đang bay tiếp tục tan mượt.</summary>
        public void EndSuction()
        {
            if (!_emitting) return;
            _emitting = false;
            StopEmitting(mouthGlow);
            StopEmitting(slitSpikes);
            StopEmitting(suctionStreaks);
            StopEmitting(suctionGlowLines);
            StopEmitting(suctionSparks);
            StopEmitting(exitSpill);
        }

        /// <summary>Dọn tức thì mọi hạt (dùng khi đổi màn hoặc làm lại màn).</summary>
        public void StopImmediate()
        {
            _emitting = false;
            ClearSystem(mouthGlow);
            ClearSystem(slitSpikes);
            ClearSystem(suctionStreaks);
            ClearSystem(suctionGlowLines);
            ClearSystem(suctionSparks);
            ClearSystem(exitSpill);
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        static void ConfigureSuctionStream(
            ParticleSystem ps,
            Vector3 localPos,
            Vector3 boxScale,
            Color color,
            float minSpeed,
            float maxSpeed,
            float minSize,
            float maxSize,
            float rate,
            int initialBurst)
        {
            ps.transform.localPosition = localPos;
            var shape = ps.shape;
            shape.scale = boxScale;
            var main = ps.main;
            main.startColor = color;
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            var em = ps.emission;
            em.rateOverTime = rate;
            RestartSystem(ps);
            if (initialBurst > 0) ps.Emit(initialBurst);
        }

        static void RestartSystem(ParticleSystem ps)
        {
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.Play(false);
        }

        static void StopEmitting(ParticleSystem ps)
        {
            if (ps) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        static void ClearSystem(ParticleSystem ps)
        {
            if (ps) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        static bool Alive(ParticleSystem ps) => ps && ps.IsAlive(false);

        static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, Mathf.Clamp01(a));

        static Color EnsureAdditiveVisible(Color primary, Color fallback, float minBrightness)
        {
            Color.RGBToHSV(primary, out float h, out float s, out float v);
            if (v >= minBrightness) return new Color(primary.r, primary.g, primary.b, 1f);
            Color blended = Color.Lerp(primary, fallback, 0.35f);
            Color.RGBToHSV(blended, out float bh, out float bs, out float bv);
            Color lifted = Color.HSVToRGB(s > 0.05f ? h : bh, Mathf.Min(bs, 0.72f), Mathf.Max(bv, minBrightness));
            lifted.a = 1f;
            return lifted;
        }

#if UNITY_EDITOR
        /// <summary>Gắn sẵn toàn bộ hệ hạt con lúc dựng prefab trong Editor.</summary>
        public void EditorInit(
            ParticleSystem mouth,
            ParticleSystem spikes,
            ParticleSystem streaks,
            ParticleSystem glowLines,
            ParticleSystem sparks,
            ParticleSystem spill)
        {
            mouthGlow = mouth;
            slitSpikes = spikes;
            suctionStreaks = streaks;
            suctionGlowLines = glowLines;
            suctionSparks = sparks;
            exitSpill = spill;
        }
#endif
    }
}
