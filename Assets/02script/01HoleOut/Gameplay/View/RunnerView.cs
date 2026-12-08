using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    [System.Serializable]
    public sealed class RunSettings
    {
        [Range(0, 1), Tooltip("Mức diễn khi chạy và phanh. 0 = dáng chạy gọn.")]
        public float expression = 1f;
        [Min(0), Tooltip("Nhịp lắc theo bước chân (rad/giây).")]
        public float stepRate = 18f;
        [Range(0, 35), Tooltip("Góc lắc người khi chạy lạch bạch (độ).")]
        public float waddleAngle = 26f;
        [Range(0, 30), Tooltip("Góc chúi người khi chạy cuống (độ).")]
        public float hurryLean = 28f;
        [Range(0, 140), Tooltip("Góc ngoái nhìn trong lúc chạy (độ).")]
        public float glanceAngle = 115f;
        [Range(0, 25), Tooltip("Góc chới với sang bên khi phanh (độ).")]
        public float brakeTilt = 24f;
        [Tooltip("Khoảng tốc độ clip chân của từng nhân vật; không đổi lịch tới hố.")]
        public Vector2 cadence = new Vector2(0.85f, 1.35f);
        [Min(0), Tooltip("Booster nam châm: độ cao điểm treo phía trên hố (đơn vị thế giới).")]
        public float magnetHeight = 1.3f;
        [Min(0), Tooltip("Booster nam châm: bán kính cụm 8 nhân vật bám dưới nam châm; cụm đông hơn nở theo căn bậc hai số nhân vật.")]
        public float magnetSpread = 0.22f;
        [Tooltip("Booster nam châm: tốc độ xoay của cụm treo (rad/giây).")]
        public float magnetSpin = 1.6f;
    }

    /// <summary>
    /// Diễn nhân vật rời tranh theo các pha mô phỏng đã lên lịch (độ dài pha nằm ở <see cref="MotionConfig"/>):
    /// giật mình → chạy (có thể vấp lộn một vòng) → phanh trượt ở mép → (con cuối) khựng ngó quanh rồi lộn vòng, hoặc trượt chân ngã ngửa → nhún → rơi vào hố.
    /// Chỉ đổi vị trí/góc/tỉ lệ gốc nhân vật; thời điểm do mô phỏng quyết định.
    /// </summary>
    public sealed class RunnerView
    {
        // Cú rơi vào hố: clip nhảy rời đất ở giây 1/3 (sự kiện OnJumpStart), bay parabol rồi chui xuống điểm đáp trong lòng hố.
        const float JumpArcHeight = 1.2f;
        const float HoleLandingDepth = 0.61f;
        // Điểm nhấn 2: con cuối trượt chân ngã ngửa xuống hố.
        const float SlipSlide = 0.12f;     // chân vọt ra trước qua mép (nhân tỉ lệ nhân vật)
        const float SlipHop = 0.1f;        // bị hất lên khi hẫng chân
        const float SlipLean = -70f;       // góc ngửa người lúc rời mép
        const float SlipArcHeight = 0.15f; // nhịp lơ lửng đầu cú rơi
        // Con cuối lộn vòng: vòng bay cao hơn cú nhảy thường để đủ chỗ xoay.
        const float FlipArcHeight = 1.7f;
        // Vấp ngã ở 45% quãng chạy.
        const float TripAt = 0.45f;
        // Quãng trôi tới trước trong lúc ngã và lăn, tính theo chiều cao thân.
        const float TripRollLength = 1.3f;
        const float StartledHop = 0.09f;
        // Độ lệch ngang tối đa khi cả đám chạy tỏa ra trên đoạn cuối tới hố.
        const float SpreadWidth = 0.8f;
        // Khoảng hở từ vành hố tới chỗ nhân vật đứng chờ nhảy (đơn vị thế giới).
        const float RimClearance = 0.14f;
        // Phần cuối quãng chạy dùng để dịch dần điểm đến ra ngoài vành hố.
        const float RimShiftBlend = 0.35f;

        readonly GameSimulation _sim;
        readonly CharacterPool _pool;
        readonly PictureView _picture;
        readonly HoleView _holes;
        readonly Transform _parent;
        readonly float _agentScale;
        readonly RunSettings _settings;
        readonly Dictionary<int, AgentRig> _runners = new Dictionary<int, AgentRig>();

        public RunnerView(GameSimulation sim, CharacterPool pool, PictureView picture,
            HoleView holes, Transform parent, float agentScale, RunSettings settings)
        {
            _sim = sim;
            _pool = pool;
            _picture = picture;
            _holes = holes;
            _parent = parent;
            _agentScale = agentScale;
            _settings = settings;
        }

        public void Clear()
        {
            foreach (var rig in _runners.Values) _pool.ReleaseAgent(rig);
            _runners.Clear();
        }

        public void OnDispatched(int runnerId)
        {
            Runner r = null;
            foreach (var x in _sim.Runners) if (x.Id == runnerId) { r = x; break; }
            if (r == null) return;
            int w = _sim.Picture.Rows - 1 - r.SourceRow;
            int idx = _sim.Picture.Index(r.Column, w);
            if (!_picture.TakeStanding(idx, out var rig)) rig = _pool.AcquireAgent(r.Color, _picture.Content, _agentScale);
            // Đặt về ô xuất phát: nhân vật lấy từ pool còn giữ vị trí lần nhảy trước.
            rig.transform.SetParent(_parent, true);
            rig.transform.SetPositionAndRotation(BoardSpace.ToWorld(r.Route[0]), BoardSpace.FaceCamera);
            rig.transform.localScale = Vector3.one * _agentScale;
            _runners[runnerId] = rig;
        }

        readonly List<Renderer> _rigRenderers = new List<Renderer>();

        /// <summary>Renderer của các nhân vật đang chạy về một hố, để làm sáng trên lớp tối.</summary>
        public void CollectForHole(int holeId, List<Renderer> into)
        {
            foreach (var r in _sim.Runners)
            {
                if (r.HoleId != holeId || !_runners.TryGetValue(r.Id, out var rig) || !rig) continue;
                rig.GetComponentsInChildren(false, _rigRenderers);
                into.AddRange(_rigRenderers);
            }
        }

        public void OnLanded(int runnerId)
        {
            if (!_runners.TryGetValue(runnerId, out var rig)) return;
            _pool.ReleaseAgent(rig);
            _runners.Remove(runnerId);
        }

        public void Render()
        {
            var m = _sim.Motion;
            var faceCamera = BoardSpace.FaceCamera;
            float ready = (float)m.Ready, brake = (float)m.Brake, crouch = (float)m.Crouch;
            float s = _agentScale;
            foreach (var r in _sim.Runners)
            {
                if (!_runners.TryGetValue(r.Id, out var rig)) continue;
                var tr = rig.transform;
                float t = (float)(r.Elapsed - r.StartDelay);
                float personality = Mathf.Repeat((r.Id + 1) * 0.618034f, 1f);
                int style = Mathf.Min(3, (int)(personality * 4));
                float side = personality < 0.5f ? -1 : 1;
                if (r.Lifted)
                {
                    RenderMagnet(r, rig, t, personality);
                    continue;
                }
                var start = BoardSpace.ToWorld(r.Route[0]);
                if (t < 0)
                {
                    // Chờ làn đáp tại ô xuất phát.
                    tr.SetPositionAndRotation(start, faceCamera);
                    tr.localScale = Vector3.one * s;
                    continue;
                }
                float pre = (float)r.PreAir, air = (float)r.AirDuration;
                float trip = r.Tripped ? (float)m.Trip : 0;
                float tease = !r.Finale ? 0 : r.FinaleFlip ? (float)m.FlipTease : (float)m.Tease;
                bool flip = r.Finale && r.FinaleFlip;
                float run = Mathf.Max(0.01f, pre - ready - trip - brake - tease - crouch);
                float runEnd = ready + run + trip, brakeEnd = runEnd + brake, teaseEnd = brakeEnd + tease;
                var end = BoardSpace.ToWorld(r.Route[r.Route.Count - 1]);
                var face = BoardSpace.ToWorld(r.Target) - end;
                face.y = 0;
                // Đường chạy vượt mép một đoạn để trượt phanh rồi lùi về mép.
                var ledge = end - (face.sqrMagnitude > 1e-6f ? face.normalized : Vector3.zero) * (float)MotionConfig.RouteOvershoot;
                // Hố vẽ trong khay đã giãn chiều sâu: đo chỗ đứng theo hình hố thật, lấn vào vành thì lùi ra và nhìn về tâm hố thật.
                var holeCenter = BoardSpace.DockToWorld(r.Target);
                var rimShift = RimShift(ledge, holeCenter);
                ledge += rimShift;
                end += rimShift;
                face = holeCenter - ledge;
                face.y = 0;
                var faceRot = face.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(face) : faceCamera;

                Vector3 pos;
                Quaternion rot;
                var squash = Vector3.one;
                if (t < ready)
                {
                    rig.Run();
                    var heading = RouteHeading(r, 0, faceRot);
                    if (style == 0 && t < StartledHop)
                    {
                        // Giật mình: bật nhẹ lên, quay về hướng chạy.
                        float k = t / StartledHop, pop = Mathf.Sin(k * Mathf.PI);
                        pos = start + Vector3.up * (0.1f * pop * s);
                        rot = Quaternion.Slerp(faceCamera, heading, Smooth(k));
                        squash = new Vector3(1 - 0.08f * pop, 1 + 0.18f * pop, 1 - 0.08f * pop);
                    }
                    else
                    {
                        // Đạp chân tại chỗ, người chúi về trước lấy đà.
                        float k = Mathf.Clamp01(t / Mathf.Max(0.01f, ready));
                        float windup = Mathf.Sin(k * Mathf.PI) * _settings.expression;
                        // Chân cuống tại chỗ, ngoái bạn hoặc nghiêng người lấy đà; phần lớn giữ chân sát đất.
                        pos = start;
                        rot = Quaternion.Slerp(faceCamera, heading, Smooth(k * 3)) *
                            Quaternion.Euler(8 + _settings.hurryLean * windup,
                                style == 3 ? -side * _settings.glanceAngle * windup : 0,
                                side * _settings.waddleAngle * windup * (style == 1 ? 1 : 0.3f));
                        squash = new Vector3(1 + 0.08f * windup, 1 - 0.16f * windup, 1 + 0.08f * windup);
                        rig.SetRunCadence(style == 2 ? _settings.cadence.y : 1);
                    }
                }
                else if (t < runEnd)
                {
                    float rt = t - ready, tripK = -1;
                    float ts = TripAt * run;
                    double dist = r.RunDistance, d;
                    if (trip > 0 && rt >= ts)
                    {
                        // Quán tính: trong lúc ngã và lăn vẫn trôi tới trước khoảng một thân người,
                        // phần đường còn lại dồn vào quãng chạy sau khi bật dậy nên vẫn tới mép đúng lịch.
                        float easeTs = RunEase(TripAt);
                        double dTs = dist * easeTs;
                        double roll = System.Math.Min(TripRollLength * rig.bodyHeight * s, (dist - dTs) * 0.6);
                        if (rt < ts + trip)
                        {
                            tripK = (rt - ts) / trip;
                            d = dTs + roll * (1 - (1 - tripK) * (1 - tripK));
                        }
                        else
                        {
                            float e = RunEase(Mathf.Clamp01((rt - trip) / run));
                            d = dTs + roll + (dist - dTs - roll) * (e - easeTs) / Mathf.Max(1e-4f, 1 - easeTs);
                        }
                    }
                    else d = dist * RunEase(Mathf.Clamp01(rt / run));
                    // Dịch dần ra ngoài vành hố ở đoạn cuối quãng chạy để tới mép đúng chỗ đứng, không giật.
                    float runK = dist > 1e-6 ? Mathf.Clamp01((float)(d / dist)) : 1;
                    var q = RouteAt(r, d) + SpreadOffset(r, d) + rimShift * Smooth((runK - (1 - RimShiftBlend)) / RimShiftBlend);
                    var heading = RouteHeading(r, d, faceRot);
                    rig.Run();
                    if (tripK >= 0)
                    {
                        // Vấp: chúi ngã quanh bàn chân → cuộn tròn lăn sát sàn → bật dậy hơi ngả ra sau rồi chạy tiếp.
                        float x = tripK;
                        rig.Stumble(x < 0.8f);
                        float pitch = 70 * Smooth(x / 0.22f) + 290 * Smooth((x - 0.18f) / 0.6f)
                                      - 12 * Mathf.Sin(Smooth((x - 0.78f) / 0.22f) * Mathf.PI);
                        float ball = Smooth((x - 0.2f) / 0.1f) * (1 - Smooth((x - 0.72f) / 0.1f));
                        // Trục xoay chuyển dần từ bàn chân lên tâm quả bóng (chạm sàn) rồi về lại bàn chân.
                        float pivot = 0.36f * rig.bodyHeight * s * Smooth((x - 0.12f) / 0.18f) * (1 - Smooth((x - 0.72f) / 0.14f));
                        float hop = Mathf.Sin(Smooth((x - 0.8f) / 0.2f) * Mathf.PI) * 0.06f * s;
                        rot = heading * Quaternion.Euler(pitch, 0, 0);
                        pos = q + Vector3.up * (pivot + hop) - rot * Vector3.up * pivot;
                        squash = new Vector3(1 + 0.12f * ball, 1 - 0.3f * ball, 1 + 0.12f * ball);
                        rig.AnchorShadow(q);
                    }
                    else
                    {
                        rig.Stumble(false);
                        pos = q;
                        float progress = dist > 1e-6 ? Mathf.Clamp01((float)(d / dist)) : 1;
                        PoseRunning(rig, heading, rt, progress, personality, style, pos, out rot, out squash);
                    }
                }
                else if (t < brakeEnd)
                {
                    // Trượt phanh ở mép, ngả người ra sau chới với rồi đứng vững. Con cuối vẫn đạp chân để nối liền sang nhịp chới với.
                    if (r.Finale && !flip) rig.Scramble(); else rig.Stop();
                    float k = (t - runEnd) / brake, wob = Mathf.Sin(k * Mathf.PI);
                    pos = Vector3.Lerp(end, ledge, Smooth(k));
                    float pitch = 0.3f * (1 - k) - 0.45f * wob + Mathf.Sin(k * Mathf.PI * 3) * 0.08f * wob;
                    rot = faceRot * Quaternion.Euler(pitch * Mathf.Rad2Deg, 0, 0);
                    squash = new Vector3(1 + 0.08f * wob, 1 - 0.08f * wob, 1 + 0.08f * wob);
                    // Mỗi kiểu phanh có nét riêng, lắng về cùng tư thế trước khi vào hố.
                    float acting = wob * _settings.expression;
                    float skid = style == 1 ? Mathf.Sin(k * Mathf.PI * 3) : side;
                    rot *= Quaternion.Euler(0, style == 3 ? _settings.glanceAngle * side * acting : 0,
                        _settings.brakeTilt * skid * acting * (style == 0 ? 0.25f : 1));
                }
                else if (t < teaseEnd && flip)
                {
                    // Con cuối đứng khựng: ngó trái, ngó phải xem còn ai không, quay lại nhìn hố rồi mới nhún.
                    rig.Stop();
                    float k = (t - brakeEnd) / tease;
                    float yaw = 38 * Smooth(k / 0.22f) - 76 * Smooth((k - 0.3f) / 0.25f) + 38 * Smooth((k - 0.64f) / 0.2f);
                    float nod = Mathf.Sin(Smooth((k - 0.86f) / 0.14f) * Mathf.PI);
                    pos = ledge;
                    rot = faceRot * Quaternion.Euler(14 * nod, yaw, 0);
                    squash = new Vector3(1 + 0.03f * nod, 1 - 0.06f * nod, 1 + 0.03f * nod);
                }
                else if (t < teaseEnd)
                {
                    // Con cuối khựng một nhịp: chúi qua mép chới với, chân cuống quýt đạp, giật người lại rồi nhảy.
                    rig.Scramble();
                    float k = (t - brakeEnd) / tease;
                    float lean = Smooth(k / 0.25f) * (1 - Smooth((k - 0.65f) / 0.3f));
                    float wobble = Mathf.Sin(k * Mathf.PI * 6) * lean;
                    float pitch = 30 * lean + 7 * wobble;
                    float tilt = 10 * Mathf.Sin(k * Mathf.PI * 4) * lean;
                    pos = ledge + faceRot * Vector3.forward * (0.05f * s * lean);
                    rot = faceRot * Quaternion.Euler(pitch, 0, tilt);
                    float pull = Mathf.Sin(Smooth((k - 0.65f) / 0.35f) * Mathf.PI);
                    squash = new Vector3(1 - 0.05f * pull, 1 + 0.1f * pull, 1 - 0.05f * pull);
                }
                else if (t < pre && r.Finale && !flip)
                {
                    // Con cuối không nhún: chân hẫng vọt ra trước qua mép, người bật ngửa ra sau, hơi bị hất lên.
                    rig.Scramble();
                    float k = Mathf.Clamp01((t - teaseEnd) / crouch);
                    float f = 1 - (1 - k) * (1 - k) * (1 - k);
                    rot = faceRot * Quaternion.Euler(SlipLean * f, 0, 0);
                    float mid = rig.bodyHeight * 0.5f * s;
                    pos = ledge + faceRot * Vector3.forward * (SlipSlide * s * f)
                          + Vector3.up * (mid + SlipHop * s * f) - rot * Vector3.up * mid;
                    float jolt = Mathf.Sin(k * Mathf.PI);
                    squash = new Vector3(1 - 0.06f * jolt, 1 + 0.12f * jolt, 1 - 0.06f * jolt);
                    rig.AnchorShadow(ledge);
                }
                else if (t < pre)
                {
                    // Nhún lấy đà; clip nhảy chạy sao cho lúc rời đất trùng lúc bắt đầu bay.
                    rig.Jump(AgentRig.JumpTakeoffTime / Mathf.Max(0.01f, crouch));
                    float press = Mathf.Sin((t - teaseEnd) / crouch * Mathf.PI * 0.5f);
                    pos = ledge;
                    rot = faceRot * Quaternion.Euler(0.2f * press * Mathf.Rad2Deg, 0, 0);
                    squash = new Vector3(1 + 0.12f * press, 1 - 0.26f * press, 1 + 0.12f * press);
                }
                else
                {
                    // Rơi vào hố: parabol từ mép tới điểm đáp nằm sâu trong lòng hố, lớp trong hố che dần khi chui xuống dưới mặt khay.
                    rig.Launch();
                    float k = Mathf.Clamp01((t - pre) / air);
                    var center = BoardSpace.DockToWorld(r.Target);
                    float lift = _holes.TryGet(r.HoleId, out var hole) ? hole.transform.position.y - center.y : 0;
                    // Đáp vào tâm hố để thân không quệt lên thành.
                    var landing = center + Vector3.up * (lift - HoleLandingDepth * _holes.Scale);
                    // Điểm nhấn duy nhất: con cuối trượt chân ngã ngửa; các con khác nhảy gọn vào giữa hố.
                    if (flip)
                    {
                        // Lộn một vòng ra trước quanh tâm người, cuộn gọn giữa không rồi duỗi ra chui vào hố.
                        rig.Jump(AgentRig.JumpTakeoffTime / Mathf.Max(0.01f, crouch));
                        var flat = Vector3.Lerp(ledge, landing, Smooth(k)) + Vector3.up * (4 * FlipArcHeight * k * (1 - k));
                        float spin = 360 * Smooth(Mathf.Clamp01((k - 0.08f) / 0.7f));
                        rot = faceRot * Quaternion.Euler(spin, 0, 0);
                        float mid = rig.bodyHeight * 0.5f * s;
                        pos = flat + Vector3.up * mid - rot * Vector3.up * mid;
                        float tuck = Mathf.Sin(Mathf.Clamp01((k - 0.08f) / 0.7f) * Mathf.PI);
                        squash = Vector3.Scale(Stretch(k), new Vector3(1 + 0.1f * tuck, 1 - 0.22f * tuck, 1 + 0.1f * tuck));
                    }
                    else if (r.Finale)
                    {
                        // Trượt chân: lơ lửng một nhịp chới với rồi rơi tuột, mông xuống trước, chân vẫn đạp loạn xạ.
                        rig.Scramble();
                        var from = ledge + faceRot * Vector3.forward * (SlipSlide * s) + Vector3.up * (SlipHop * s);
                        // Ngang tới tâm hố sớm (ease-out) trong khi rơi đứng theo k², nên đã ở trên giữa miệng hố trước khi tụt xuống ngang thành.
                        float h = 1 - (1 - k) * (1 - k);
                        var flat = Vector3.Lerp(from, landing, h);
                        // Rơi theo k² nên đầu cú rơi gần như đứng yên (khựng giữa không), về cuối tăng tốc.
                        flat.y = Mathf.Lerp(from.y, landing.y, k * k) + 4 * SlipArcHeight * k * (1 - k) * (1 - k);
                        float flail = Mathf.Sin(k * Mathf.PI * 5) * (1 - k);
                        // Gập về dáng ngồi khi rơi: thân gọn lại, không chìa đầu ra phía thành.
                        rot = faceRot * Quaternion.Euler(SlipLean + 40 * Smooth(k) + 6 * flail, 0, 10 * flail);
                        float mid = rig.bodyHeight * 0.5f * s;
                        pos = flat + Vector3.up * mid - rot * Vector3.up * mid;
                    }
                    else
                    {
                        rig.Jump(AgentRig.JumpTakeoffTime / Mathf.Max(0.01f, crouch));
                        pos = Vector3.Lerp(ledge, landing, k) + Vector3.up * (4 * JumpArcHeight * k * (1 - k));
                        rot = faceRot;
                        squash = Stretch(k);
                    }
                }
                tr.SetPositionAndRotation(pos, rot);
                tr.localScale = squash * s;
            }
        }

        /// <summary>Điểm treo của nam châm phía trên hố (đáy icon nam châm trên HUD nằm ở đây).</summary>
        public Vector3 MagnetPoint(Vector3 hole) => hole + Vector3.up * _settings.magnetHeight;

        /// <summary>
        /// Nhân vật bị nam châm hút: giật khỏi tranh, lao lên bám dưới nam châm, treo lủng lẳng chờ lượt
        /// rồi rơi thẳng xuống hố. Thời điểm bay lên, treo và thả do mô phỏng lên lịch.
        /// </summary>
        void RenderMagnet(Runner r, AgentRig rig, float t, float personality)
        {
            var m = _sim.Motion;
            float s = _agentScale, body = rig.bodyHeight * s;
            var faceCamera = BoardSpace.FaceCamera;
            var start = BoardSpace.ToWorld(r.Route[0]);
            var hole = _holes.TryGet(r.HoleId, out var holeRig) && holeRig
                ? holeRig.transform.position : BoardSpace.DockToWorld(r.Target);
            // Cụm treo gọn theo xoắn ốc hướng dương quanh tâm nam châm và xoay chậm; con ở rìa treo thấp hơn như chùm nho.
            float ring = Mathf.Sqrt((r.MagnetSlot + 0.5f) / 8f);
            float angle = r.MagnetSlot * 2.39996f + (float)_sim.Time * _settings.magnetSpin;
            var head = MagnetPoint(hole) + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (_settings.magnetSpread * ring)
                - Vector3.up * (_settings.magnetSpread * 0.35f * ring);
            var cling = head - Vector3.up * body;
            float pre = (float)r.PreAir, rise = Mathf.Min(pre, (float)m.MagnetRise);

            Vector3 pos;
            Quaternion rot;
            var squash = Vector3.one;
            rig.Scramble();
            if (t < rise)
            {
                // Bị giật khỏi chỗ rồi tăng tốc lao thẳng về nam châm, người vươn dài theo hướng hút.
                float k = Mathf.Clamp01(t / Mathf.Max(0.01f, rise)), e = k * k;
                pos = Vector3.Lerp(start, cling, e);
                // Lượn cong xoáy vào cụm thay vì bay thẳng, hai bên xen kẽ.
                var across = Vector3.Cross(cling - start, Vector3.up);
                if (across.sqrMagnitude > 1e-6f)
                    pos += across.normalized * (Mathf.Sin(k * Mathf.PI) * 0.3f * ((r.MagnetSlot & 1) == 0 ? 1 : -1));
                rot = faceCamera * Quaternion.Euler(-20 * Mathf.Sin(k * Mathf.PI), 0, 0);
                float pull = Mathf.Sin(k * Mathf.PI) * 0.22f;
                squash = new Vector3(1 - pull * 0.5f, 1 + pull, 1 - pull * 0.5f);
            }
            else if (t < pre)
            {
                // Treo lủng lẳng quanh điểm bám ở đỉnh đầu; vừa dính vào thì nảy dẹt một nhịp.
                float h = t - rise;
                float swing = Mathf.Sin(h * 7 + personality * Mathf.PI * 2) * Mathf.Lerp(10, 4, Smooth(h / 0.4f));
                rot = faceCamera * Quaternion.Euler(swing * 0.4f, 0, swing);
                pos = head - rot * Vector3.up * body;
                float snap = h < 0.18f ? Mathf.Sin(h / 0.18f * Mathf.PI) : 0;
                squash = new Vector3(1 + 0.12f * snap, 1 - 0.2f * snap, 1 + 0.12f * snap);
            }
            else
            {
                // Được thả: rơi theo trọng lực, trượt vào giữa miệng hố rồi chui xuống đáy.
                float k = Mathf.Clamp01((t - pre) / Mathf.Max(0.01f, (float)r.AirDuration));
                var landing = hole - Vector3.up * (HoleLandingDepth * _holes.Scale);
                pos = Vector3.Lerp(cling, landing, Smooth(k));
                pos.y = Mathf.Lerp(cling.y, landing.y, k * k);
                rot = faceCamera;
                squash = Stretch(k);
            }
            var tr = rig.transform;
            tr.SetPositionAndRotation(pos, rot);
            tr.localScale = squash * s;
            var ground = pos;
            ground.y = 0;
            rig.AnchorShadow(ground);
        }

        static float Smooth(float x) => BoardSpace.Smooth(x);

        /// <summary>
        /// Độ dịch đưa chỗ đứng ra ngoài vành hố: hố là elip (khay giãn chiều sâu), cộng thêm khoảng hở cho thân nhân vật.
        /// Trả về 0 khi chỗ đứng đã đủ xa.
        /// </summary>
        Vector3 RimShift(Vector3 ledge, Vector3 center)
        {
            float radius = 0.5f * _holes.Scale / Mathf.Max(0.01f, _holes.UnitScale);
            float rx = radius, rz = radius * BoardSpace.DockStretch;
            var offset = ledge - center;
            offset.y = 0;
            float dist = offset.magnitude;
            if (dist < 1e-4f) return Vector3.zero;
            var u = offset / dist;
            float rim = 1f / Mathf.Sqrt(u.x * u.x / (rx * rx) + u.z * u.z / (rz * rz));
            float need = rim + RimClearance;
            return dist >= need ? Vector3.zero : u * (need - dist);
        }

        void PoseRunning(AgentRig rig, Quaternion heading, float time, float progress,
            float personality, int style, Vector3 pos, out Quaternion rotation, out Vector3 scale)
        {
            // Chỉ diễn góc và nhịp chân trên đường đã tính. Không lệch ngang vào các ô đang có người.
            float envelope = Smooth(progress / 0.12f) * Smooth((1 - progress) / 0.16f);
            float amount = envelope * _settings.expression;
            float cadence = Mathf.Lerp(_settings.cadence.x, _settings.cadence.y, personality);
            float beat = time * _settings.stepRate * cadence + personality * Mathf.PI * 2;
            float step = Mathf.Sin(beat);
            float lean = 8, roll = 0, yaw = 0, stretch = 0;
            switch (style)
            {
                case 0:
                    // Hớn hở: chúi nhẹ, nảy theo bước; thân luôn nhìn theo hướng chạy.
                    lean += _settings.hurryLean * 0.25f * amount;
                    roll = step * _settings.waddleAngle * 0.5f * amount;
                    stretch = Mathf.Cos(beat * 2) * 0.1f * amount;
                    break;
                case 1:
                    // Lạch bạch: thân nghiêng theo chân, đầu lắc nhẹ theo nhịp.
                    roll = step * _settings.waddleAngle * amount;
                    yaw = -step * _settings.waddleAngle * 0.9f * amount;
                    stretch = Mathf.Cos(beat * 2) * 0.14f * amount;
                    break;
                case 2:
                    // Cuống quýt: chân tăng nhịp theo một đợt rướn tới rồi lấy lại thăng bằng.
                    float rush = 0.5f + 0.5f * Mathf.Sin(progress * Mathf.PI * 3);
                    cadence *= 1 + 0.3f * rush * amount;
                    lean += _settings.hurryLean * rush * amount;
                    roll = step * _settings.waddleAngle * 0.45f * amount;
                    stretch = 0.2f * rush * amount;
                    break;
                default:
                    // Tinh nghịch: ngoái sang bạn một lần giữa đường rồi quay lại phía hố.
                    float glance = Mathf.Sin(Smooth((progress - 0.18f) / 0.55f) * Mathf.PI);
                    float side = personality < 0.875f ? -1 : 1;
                    yaw = side * _settings.glanceAngle * glance * amount;
                    roll = (-side * 18 * glance + step * 7) * amount;
                    lean += 5 * glance * amount;
                    break;
            }
            // Nhịp chân chạy theo đồng hồ thật nên nhân thêm tốc độ nhân vật của mô phỏng (về đích chạy nhanh hơn).
            rig.SetRunCadence(Mathf.Lerp(1, cadence, _settings.expression) * (float)_sim.RunnerRate);
            rotation = heading * Quaternion.Euler(lean, yaw, roll);
            float height = 1 + stretch;
            float width = 1 / Mathf.Sqrt(height);
            scale = new Vector3(width, height, width);
            // Bóng luôn bám sàn dưới chân nhân vật.
            var ground = pos;
            ground.y = 0;
            rig.AnchorShadow(ground);
        }

        /// <summary>Vươn dài người lúc bật lên rồi trở lại dáng thường khi đang bay.</summary>
        static Vector3 Stretch(float k)
        {
            float stretch = 1 + 0.22f * Mathf.Sin(Mathf.Min(1, k * 4) * Mathf.PI);
            float thin = 1 / Mathf.Sqrt(stretch);
            return new Vector3(thin, stretch, thin);
        }

        /// <summary>Lao đi nhanh, chậm dần khi tới mép.</summary>
        static float RunEase(float k) => k * 0.55f + (1 - (1 - k) * (1 - k)) * 0.45f;

        /// <summary>
        /// Đoạn chạy cuối (từ mép tranh tới hố): mỗi nhân vật lệch sang một bên một chút theo đường cong,
        /// nên cả đám chạy tỏa ra rồi dồn về miệng hố thay vì nối một hàng. Hai đầu đoạn không lệch,
        /// nên điểm rời tranh và điểm đáp hố giữ đúng như mô phỏng.
        /// </summary>
        static Vector3 SpreadOffset(Runner r, double d)
        {
            int n = r.Route.Count;
            if (n < 2 || r.RunDistance <= 1e-4) return Vector3.zero;
            double last = Vec2.Distance(r.Route[n - 2], r.Route[n - 1]);
            if (last <= 1e-4) return Vector3.zero;
            float k = Mathf.Clamp01((float)((d - (r.RunDistance - last)) / last));
            var a = BoardSpace.ToWorld(r.Route[n - 2]);
            var b = BoardSpace.ToWorld(r.Route[n - 1]);
            var dir = b - a;
            dir.y = 0;
            var side = new Vector3(-dir.z, 0, dir.x).normalized;
            // Hệ số lệch cố định theo id: rải đều -1..1, không cần random.
            float lane = Mathf.Repeat(r.Id * 0.6180339f, 1f) * 2 - 1;
            float width = Mathf.Min(SpreadWidth, (float)last * 0.35f);
            return side * (lane * width * Mathf.Sin(Mathf.PI * k));
        }

        /// <summary>Hướng nhìn hơi về phía trước trên đường chạy thực tế (gồm cả độ tỏa ngang) để cua mượt.</summary>
        static Quaternion RouteHeading(Runner r, double d, Quaternion fallback)
        {
            double ahead = System.Math.Min(r.RunDistance, d + 0.3);
            var dir = RouteAt(r, ahead) + SpreadOffset(r, ahead) - RouteAt(r, d) - SpreadOffset(r, d);
            dir.y = 0;
            return dir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(dir) : fallback;
        }

        /// <summary>Điểm trên đường chạy sau quãng <paramref name="target"/> tính từ ô xuất phát.</summary>
        static Vector3 RouteAt(Runner r, double target)
        {
            double acc = 0;
            for (int i = 1; i < r.Route.Count; i++)
            {
                double seg = Vec2.Distance(r.Route[i - 1], r.Route[i]);
                if (acc + seg >= target && seg > 1e-6)
                    return Vector3.Lerp(BoardSpace.ToWorld(r.Route[i - 1]), BoardSpace.ToWorld(r.Route[i]), (float)((target - acc) / seg));
                acc += seg;
            }
            return BoardSpace.ToWorld(r.Route[r.Route.Count - 1]);
        }
    }
}
