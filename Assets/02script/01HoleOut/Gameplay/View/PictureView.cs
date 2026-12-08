using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Trình diễn tranh của một màn: ô ngồi, nhân vật đứng dậy chờ hố, cuộn tranh và cảnh chạy vào lúc mở màn.
    /// Chỉ đọc <see cref="Picture"/>; nhân vật rời tranh được giao cho <see cref="RunnerView"/>.
    /// </summary>
    public sealed class PictureView
    {
        readonly GameSimulation _sim;
        readonly PictureVisuals _visuals;
        readonly CharacterPool _pool;
        readonly Transform _content;
        readonly float _cell;
        readonly List<PictureCoverRig> _covers = new List<PictureCoverRig>();
        readonly float _agentScale;
        readonly Vector3 _seatedScale;
        // Unity mặc định nhận tối đa 511 ma trận trong mỗi lượt vẽ instancing.
        const int InstancesPerBatch = 511;
        readonly List<Matrix4x4> _seatShadows = new List<Matrix4x4>();
        readonly AgentRig _shadowSource;
        readonly Mesh _shadowMesh;
        readonly RenderParams _shadowParams;
        readonly Quaternion _shadowRotation;
        readonly Vector3 _shadowScale;

        // Ô ngồi vẽ gộp theo material bằng instancing (cả lúc chạy vào): hàng trăm ô chỉ còn vài lượt vẽ.
        // Renderer của từng ô chỉ dùng khi máy/material không hỗ trợ instancing.
        readonly Dictionary<Material, List<Matrix4x4>> _seatBatches = new Dictionary<Material, List<Matrix4x4>>();
        int _seatLayer;
        // Danh sách instancing và bóng của ô ngồi yên chỉ dựng lại khi có ô đổi trạng thái hoặc gốc tranh di chuyển.
        bool _seatsDirty = true;
        Matrix4x4 _seatsContent;

        // Trạng thái theo chỉ số ô (Picture.Index), cấp một lần theo kích thước tranh lúc nạp màn.
        readonly MeshRenderer[] _seated;
        // Ô đã ngồi yên (hết cảnh chạy vào): transform đặt một lần, ma trận lưu theo gốc tranh;
        // khi dựng lại danh sách chỉ nhân với ma trận gốc (tranh cuộn bằng gốc) thay vì đọc/ghi transform của hàng trăm ô.
        struct SeatPose { public bool Valid; public Vector3 Pos; public Matrix4x4 Body; public Material Material; public bool Batched; }
        readonly SeatPose[] _seatPoses;
        readonly AgentRig[] _standing;
        // Frame gần nhất ô còn hiện (ngồi / đứng); ô không được đánh dấu trong frame thì trả về pool.
        readonly int[] _seatedStamp;
        readonly int[] _standingStamp;
        int _stamp;

        // Trạng thái diễn của từng nhân vật đứng (lò xo đứng dậy, hướng nhìn, nhảy tưng); chỉ là hiển thị.
        struct StandState { public bool Valid; public float Height, Velocity, Yaw, HopTimer, HopLeft, Seed; }
        readonly StandState[] _standStates;
        float _lastTime = -1;

        // Phản ứng đám đông: gợn khi một con rời tranh, cả nhóm cùng màu nhảy reo khi hố đầy. Chỉ là độ lệch hiển thị.
        struct Reaction { public float Col, Row, Start, Height, Radius; public string Color; }
        readonly List<Reaction> _reactions = new List<Reaction>();
        const int MaxReactions = 12;

        // Intro: nhân vật chạy từ ngoài màn hình vào ô của mình (lịch trong CrowdIntro).
        CrowdIntro _intro;
        float _introStart = -1;
        bool _introDone;
        readonly List<CrowdIntro.Cell> _introCells = new List<CrowdIntro.Cell>();
        // Vùng nhìn thấy trên mặt đất (x, z thế giới), cập nhật khi camera căn lại.
        Rect _viewArea;
        bool _hasViewArea;

        /// <summary>Gốc nội dung tranh, cuộn theo tranh; khay tranh nằm ngoài gốc này nên đứng yên.</summary>
        public Transform Content => _content;
        public bool IntroPlaying => !_introDone;

        public PictureView(GameSimulation sim, PictureVisuals visuals, CharacterPool pool,
            Transform content, float cell, float agentScale, Vector3 seatedScale, bool playIntro)
        {
            _sim = sim;
            _visuals = visuals;
            _pool = pool;
            _content = content;
            _cell = cell;
            _agentScale = agentScale;
            _seatedScale = seatedScale;
            _introDone = !playIntro;
            if (sim.Picture.Covers.Count > 0)
            {
                if (!visuals.CoverPrefab) throw new System.InvalidOperationException("Thiếu prefab nắp màu trong VisualsSO.");
                foreach (var cover in sim.Level.pictureCovers)
                {
                    var rig = Object.Instantiate(visuals.CoverPrefab, content);
                    rig.Init(cover, sim, cell, visuals.Palette.ColorOf(cover.color));
                    _covers.Add(rig);
                }
            }
            int cells = sim.Picture.Columns * sim.Picture.Rows;
            _seated = new MeshRenderer[cells];
            _seatPoses = new SeatPose[cells];
            _standing = new AgentRig[cells];
            _standStates = new StandState[cells];
            _seatedStamp = new int[cells];
            _standingStamp = new int[cells];
            _seatShadows.Capacity = cells;
            _shadowSource = visuals.AgentPrefab;
            if (_shadowSource.shadow)
            {
                var shadow = _shadowSource.shadow;
                if (shadow.TryGetComponent<MeshFilter>(out var filter))
                    _shadowMesh = filter.sharedMesh;
                _shadowParams = new RenderParams(shadow.sharedMaterial)
                {
                    layer = shadow.gameObject.layer,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false
                };
                _shadowRotation = Quaternion.Euler(_shadowSource.shadowRotation);
                _shadowScale = shadow.transform.localScale;
            }
        }

        public void SetViewArea(Rect area)
        {
            _viewArea = area;
            _hasViewArea = true;
        }

        /// <summary>Lấy nhân vật đang đứng ở ô <paramref name="index"/> (nếu có) để chuyển sang đường chạy.</summary>
        public bool TakeStanding(int index, out AgentRig rig)
        {
            rig = index >= 0 && index < _standing.Length ? _standing[index] : null;
            if (rig is null) return false;
            // Nhân vật chuyển sang đường chạy, không trả về pool.
            _standing[index] = null;
            _standStates[index] = default;
            return true;
        }

        /// <summary>Một con vừa rời ô (<paramref name="col"/>, <paramref name="w"/>): các con quanh đó nhún lan ra.</summary>
        public void Flinch(int col, int w, float time)
        {
            var cfg = _visuals.Stand;
            if (cfg.flinchHeight > 0) AddReaction(new Reaction { Col = col, Row = w, Start = time, Height = cfg.flinchHeight, Radius = cfg.flinchRadius });
        }

        /// <summary>Hố màu <paramref name="color"/> vừa đầy: mọi con cùng màu còn trong tranh nhảy reo, lan từ mép dưới lên.</summary>
        public void Cheer(string color, float time)
        {
            var cfg = _visuals.Stand;
            if (cfg.cheerHeight > 0 && color != null)
                AddReaction(new Reaction { Col = -1, Row = _sim.Picture.WindowLow, Start = time, Height = cfg.cheerHeight, Radius = float.MaxValue, Color = color });
        }

        void AddReaction(Reaction r)
        {
            if (_reactions.Count >= MaxReactions) _reactions.RemoveAt(0);
            _reactions.Add(r);
        }

        /// <summary>Tổng độ nhún phản ứng của ô (c, w) lúc <paramref name="time"/>, tính theo ô.</summary>
        float ReactionLift(int c, int w, string color, float time)
        {
            if (_reactions.Count == 0) return 0;
            var cfg = _visuals.Stand;
            float lift = 0;
            for (int i = 0; i < _reactions.Count; i++)
            {
                var r = _reactions[i];
                if (r.Color != null && r.Color != color) continue;
                // Reo theo màu lan từ mép dưới lên (chỉ theo hàng); gợn lan tròn quanh ô vừa trống.
                float d = r.Col < 0 ? Mathf.Abs(w - r.Row) : Mathf.Sqrt((c - r.Col) * (c - r.Col) + (w - r.Row) * (w - r.Row));
                if (d > r.Radius || (r.Col >= 0 && d < 0.5f)) continue;
                float t = (time - r.Start - d * cfg.reactDelayPerCell) / cfg.reactDuration;
                if (t <= 0 || t >= 1) continue;
                float falloff = r.Col < 0 ? 1 : 1 - d / (r.Radius + 1);
                lift += Mathf.Sin(t * Mathf.PI) * r.Height * falloff;
            }
            return lift;
        }

        void PruneReactions(float time)
        {
            var cfg = _visuals.Stand;
            float rows = _sim.Picture.Rows;
            for (int i = _reactions.Count - 1; i >= 0; i--)
            {
                var r = _reactions[i];
                float reach = Mathf.Min(r.Radius, rows);
                if (time - r.Start > cfg.reactDuration + reach * cfg.reactDelayPerCell) _reactions.RemoveAt(i);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < _standing.Length; i++)
            {
                ReleaseStanding(i);
                ReleaseSeated(i);
            }
            foreach (var cover in _covers) if (cover) Object.Destroy(cover.gameObject);
            _covers.Clear();
            _reactions.Clear();
            ClearSeatInstances();
        }

        void ReleaseStanding(int idx)
        {
            if (_standing[idx] is null) return;
            _pool.ReleaseAgent(_standing[idx]);
            _standing[idx] = null;
            _standStates[idx] = default;
        }

        void ReleaseSeated(int idx)
        {
            if (_seated[idx] is null) return;
            _pool.ReleaseSeated(_seated[idx]);
            _seated[idx] = null;
            _seatPoses[idx] = default;
            _seatsDirty = true;
        }

        void ClearSeatInstances()
        {
            _seatShadows.Clear();
            foreach (var list in _seatBatches.Values) list.Clear();
            _seatsDirty = true;
        }

        /// <param name="draggedColor">Màu khối người chơi đang kéo (null nếu không có): con cùng màu đang ngóng bật dậy chờ.</param>
        public void Render(float time, string draggedColor)
        {
            var p = _sim.Picture;
            bool hopeOn = _visuals.Stand.dragHopeHeight > 0;
            int vis = p.VisibleRows;
            var faceCamera = BoardSpace.FaceCamera;
            float dt = _lastTime < 0 ? 0 : Mathf.Min(0.05f, time - _lastTime);
            _lastTime = time;
            for (int i = 0; i < _covers.Count; i++)
            {
                _covers[i].gameObject.SetActive(!_introDone ? false : _sim.Picture.Covers.Remaining(i) > 0 || _covers[i].gameObject.activeSelf);
                _covers[i].Render(_sim.Picture.Covers.Remaining(i), dt);
            }
            PruneReactions(time);
            // Ô ngồi ngả về phía camera để lộ mặt trước khối, bàn kéo khối vẫn giữ góc nhìn dốc.
            float tilt = _visuals.CellTilt;
            var seatedRotation = Quaternion.Euler(tilt, 0, 0) * faceCamera;
            // Cuộn toàn bộ tranh bằng root riêng; khay luôn đứng yên.
            _content.localPosition = Vector3.back * (float)(p.ScrollVisual * _cell);
            if (!_introDone && _intro == null) { _intro = BuildIntro(); _introStart = time; }
            float introT = time - _introStart;
            if (!_introDone && introT >= _intro.Duration) { _introDone = true; _intro = null; }
            bool intro = !_introDone;
            _stamp++;
            // Lúc chạy vào mọi ô di chuyển: bóng và ô ngồi dựng lại từng frame.
            if (intro) ClearSeatInstances();
            bool canBatchSeats = SystemInfo.supportsInstancing && _pool.SeatedMesh;
            float contentScale = _content.lossyScale.x;
            var contentMatrix = _content.localToWorldMatrix;

            for (int w = p.WindowLow; w < p.Rows && w <= p.WindowHigh + 1; w++)
            {
                double visualRow = (vis - 1) - w + p.ScrollVisual;
                if (visualRow < -0.99 || visualRow > vis - 1 + 0.01) continue;
                for (int c = 0; c < p.Columns; c++)
                {
                    if (!p.Occupied(c, w) || p.IsCovered(c, w)) continue;
                    var pos = BoardSpace.ToWorld(_sim.Layout.CellToWorld(c, (vis - 1) - w));
                    int idx = p.Index(c, w);
                    float stand = (float)p.Stand(c, w);
                    if (stand <= 0.01f)
                    {
                        // Ngồi: khối instancing; trả nhân vật về pool nếu vừa ngồi xuống.
                        ReleaseStanding(idx);
                        var seat = _seated[idx];
                        if (seat is null)
                            _seated[idx] = seat = _pool.AcquireSeated(p.ColorAt(c, w), _content, _seatedScale);
                        _seatedStamp[idx] = _stamp;
                        if (!intro)
                        {
                            ref var pose = ref _seatPoses[idx];
                            if (!pose.Valid || pose.Pos != pos)
                            {
                                pose = PlaceSeat(seat, pos, seatedRotation, canBatchSeats);
                                _seatsDirty = true;
                            }
                            continue;
                        }
                        _seatPoses[idx].Valid = false;
                        // Ô ngồi đóng vai nhân vật chạy (nhẹ hơn nhân vật có xương khi cả tranh cùng chạy vào).
                        var ip = _intro.Sample(idx, introT);
                        bool show = ip.Phase != CrowdIntro.Phase.Hidden;
                        var introRotation = Quaternion.Euler(tilt * ip.Seat, 0, 0) * ip.Rotation;
                        var introScale = Vector3.Scale(Vector3.LerpUnclamped(Vector3.one * _agentScale, _seatedScale, ip.Seat), ip.Squash);
                        var mat = seat.sharedMaterial;
                        if (Batchable(mat, canBatchSeats))
                        {
                            // Vẽ gộp cả lúc chạy vào: không ghi transform, không mỗi ô một lượt vẽ.
                            if (seat.enabled) seat.enabled = false;
                            _seatLayer = seat.gameObject.layer;
                            if (show)
                                AddSeatInstance(mat, contentMatrix * Matrix4x4.TRS(ip.Position, introRotation, introScale) * _pool.SeatedLocal);
                        }
                        else
                        {
                            var seatRoot = seat.transform.parent;
                            if (seatRoot.gameObject.activeSelf != show) seatRoot.gameObject.SetActive(show);
                            if (!seat.enabled) seat.enabled = true;
                            seatRoot.SetLocalPositionAndRotation(ip.Position, introRotation);
                            seatRoot.localScale = introScale;
                        }
                        if (_shadowMesh && show)
                        {
                            float scale = contentScale * introScale.x;
                            var center = _shadowSource.ShadowPosition(contentMatrix.MultiplyPoint3x4(new Vector3(ip.Position.x, 0, ip.Position.z)), scale);
                            _seatShadows.Add(Matrix4x4.TRS(center, _shadowRotation, _shadowScale * scale));
                        }
                        continue;
                    }
                    _standingStamp[idx] = _stamp;
                    var rig = _standing[idx];
                    if (rig is null)
                        _standing[idx] = rig = _pool.AcquireAgent(p.ColorAt(c, w), _content, _agentScale);
                    if (intro)
                    {
                        // Ô đứng sẵn: chạy vào như mọi ô nhưng giữ dáng đứng khi tới nơi.
                        var ip = _intro.Sample(idx, introT);
                        bool show = ip.Phase != CrowdIntro.Phase.Hidden;
                        if (rig.gameObject.activeSelf != show) rig.gameObject.SetActive(show);
                        if (ip.Phase == CrowdIntro.Phase.Running) rig.Run(); else rig.Stop();
                        rig.transform.localPosition = ip.Position;
                        rig.AnchorShadow(_content.TransformPoint(new Vector3(ip.Position.x, 0, ip.Position.z)));
                        rig.transform.localRotation = ip.Rotation;
                        rig.transform.localScale = ip.Phase == CrowdIntro.Phase.Running ? ip.Squash * _agentScale : Vector3.one * _agentScale;
                        continue;
                    }
                    if (!rig.gameObject.activeSelf) rig.gameObject.SetActive(true);
                    string color = p.ColorAt(c, w);
                    int readyHole = p.ReadyHole(c, w);
                    bool hoping = hopeOn && readyHole < 0 && Hoping(color, draggedColor);
                    PoseStanding(idx, rig, pos + Vector3.up * (ReactionLift(c, w, color, time) * _cell), stand, readyHole, hoping, time, dt);
                }
            }

            // Ô không còn hiện trong frame này (đã rời tranh, đổi giữa ngồi/đứng hoặc tranh vừa trượt): trả về pool.
            for (int i = 0; i < _standing.Length; i++)
            {
                if (_standingStamp[i] != _stamp) ReleaseStanding(i);
                if (_seatedStamp[i] != _stamp) ReleaseSeated(i);
            }

            if (!intro && (_seatsDirty || !contentMatrix.Equals(_seatsContent)))
                RebuildSeatInstances(contentMatrix, contentScale);

            DrawSeats();
            DrawSeatShadows();
        }

        /// <summary>Đặt ô ngồi yên vào vị trí một lần và trả về ma trận của nó theo gốc tranh.</summary>
        SeatPose PlaceSeat(MeshRenderer seat, Vector3 pos, Quaternion rotation, bool canBatch)
        {
            var mat = seat.sharedMaterial;
            bool batched = Batchable(mat, canBatch);
            if (seat.enabled == batched) seat.enabled = !batched;
            var body = Matrix4x4.TRS(pos, rotation, _seatedScale) * _pool.SeatedLocal;
            if (batched)
            {
                // Ô vẽ gộp không cần transform: chỉ tính ma trận, tránh ghi transform hàng nghìn ô ở frame hết intro.
                _seatLayer = seat.gameObject.layer;
            }
            else
            {
                var root = seat.transform.parent;
                if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
                root.SetLocalPositionAndRotation(pos, rotation);
                root.localScale = _seatedScale;
            }
            return new SeatPose { Valid = true, Pos = pos, Body = body, Material = mat, Batched = batched };
        }

        static bool Batchable(Material mat, bool canBatch) => canBatch && mat && mat.enableInstancing;

        /// <summary>Dựng lại ma trận instancing và bóng của mọi ô ngồi yên theo vị trí hiện tại của gốc tranh.</summary>
        void RebuildSeatInstances(Matrix4x4 contentMatrix, float contentScale)
        {
            // Bóng của ô ngồi yên cùng cỡ: dựng phần xoay/co giãn một lần, mỗi ô chỉ thay vị trí.
            var seatShadowBase = Matrix4x4.TRS(Vector3.zero, _shadowRotation, _shadowScale * (contentScale * _seatedScale.x));
            _seatShadows.Clear();
            foreach (var list in _seatBatches.Values) list.Clear();
            for (int i = 0; i < _seatPoses.Length; i++)
            {
                var pose = _seatPoses[i];
                if (!pose.Valid) continue;
                if (pose.Batched) AddSeatInstance(pose.Material, contentMatrix * pose.Body);
                if (_shadowMesh)
                {
                    var center = _shadowSource.ShadowPosition(contentMatrix.MultiplyPoint3x4(new Vector3(pose.Pos.x, 0, pose.Pos.z)),
                        contentScale * _seatedScale.x);
                    var shadowMatrix = seatShadowBase;
                    shadowMatrix.m03 = center.x; shadowMatrix.m13 = center.y; shadowMatrix.m23 = center.z;
                    _seatShadows.Add(shadowMatrix);
                }
            }
            _seatsDirty = false;
            _seatsContent = contentMatrix;
        }

        void AddSeatInstance(Material material, Matrix4x4 matrix)
        {
            if (!_seatBatches.TryGetValue(material, out var list))
                _seatBatches[material] = list = new List<Matrix4x4>();
            list.Add(matrix);
        }

        void DrawSeats()
        {
            foreach (var kv in _seatBatches)
            {
                var list = kv.Value;
                if (list.Count == 0) continue;
                var rp = new RenderParams(kv.Key)
                {
                    layer = _seatLayer,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false
                };
                for (int start = 0; start < list.Count; start += InstancesPerBatch)
                    Graphics.RenderMeshInstanced(rp, _pool.SeatedMesh, 0, list, Mathf.Min(InstancesPerBatch, list.Count - start), start);
            }
        }

        /// <summary>
        /// Con chưa có hố vẫn có hy vọng khi người chơi đang kéo khối cùng màu, hoặc hố cùng màu đang bay về khay
        /// (giữ dáng chờ liền mạch từ lúc khối ra cổng tới lúc hố đáp).
        /// </summary>
        bool Hoping(string color, string draggedColor)
        {
            if (color == null) return false;
            if (color == draggedColor) return true;
            var flying = _sim.Dock.Flying;
            for (int i = 0; i < flying.Count; i++) if (flying[i].Color == color) return true;
            return false;
        }

        /// <summary>
        /// Diễn nhân vật đã có đường ra hố: nhổm khi chưa có hố cùng màu, đứng hẳn và nhún khi có
        /// (hoặc khi đang có hy vọng, xem <see cref="Hoping"/>);
        /// bật dậy bằng lò xo, thở và đung đưa lệch nhịp, ngó nghiêng xung quanh, thỉnh thoảng nhảy tưng.
        /// </summary>
        void PoseStanding(int idx, AgentRig rig, Vector3 pos, float stand, int readyHole, bool hoping, float time, float dt)
        {
            var cfg = _visuals.Stand;
            var st = _standStates[idx];
            if (!st.Valid)
            {
                // Nhịp riêng của mỗi con lấy từ chỉ số ô để cả hàng không đều tăm tắp.
                float seed = Mathf.Repeat(idx * 0.618034f, 1f) * 10f;
                st = new StandState { Valid = true, Seed = seed, HopTimer = NextHop(cfg, seed) };
            }
            bool ready = readyHole >= 0;
            // Đang hy vọng: đứng như đã có hố (thẳng người, nhún), nhìn thẳng về khay thay vì ngó quanh.
            bool eagerPose = ready || hoping;
            float height = ready ? 1f : hoping ? Mathf.Max(cfg.waitingHeight, cfg.dragHopeHeight) : cfg.waitingHeight;
            float target = height * stand;
            st.Velocity += ((target - st.Height) * cfg.springStiffness - st.Velocity * cfg.springDamping) * dt;
            st.Height += st.Velocity * dt;

            // Đứng thẳng, thỉnh thoảng ngó nghiêng sang một hướng ngẫu nhiên rồi giữ một lúc.
            float glanceTime = time / Mathf.Max(0.1f, cfg.glanceInterval) + st.Seed;
            float glance = Mathf.Floor(glanceTime);
            float pick = Mathf.Repeat(Mathf.Sin((glance + st.Seed * 7.13f) * 12.9898f) * 43758.5453f, 1f);
            // Khoảng một phần ba số lần quay lại nhìn thẳng để không ngó liên tục.
            float yawGoal = hoping || pick < 0.33f ? 0 : Mathf.Lerp(-cfg.lookAngle, cfg.lookAngle, (pick - 0.33f) / 0.67f);
            st.Yaw = Mathf.LerpAngle(st.Yaw, yawGoal, 1 - Mathf.Exp(-cfg.lookSharpness * dt));

            // Nhảy tưng hiếm theo hẹn giờ ngẫu nhiên của từng con.
            float hop = 0;
            if (cfg.hopInterval.x > 0)
            {
                if (st.HopLeft > 0)
                {
                    st.HopLeft -= dt;
                    hop = Mathf.Sin((1 - Mathf.Max(0, st.HopLeft) / cfg.hopDuration) * Mathf.PI) * cfg.hopHeight * _cell;
                }
                else if ((st.HopTimer -= dt) <= 0)
                {
                    st.HopLeft = cfg.hopDuration;
                    st.HopTimer = NextHop(cfg, st.Seed + time);
                }
            }
            _standStates[idx] = st;

            float h = Mathf.Max(0.05f, st.Height);
            float eager = eagerPose ? Mathf.Abs(Mathf.Sin(time * cfg.eagerSpeed + st.Seed)) * cfg.eagerHop * _cell * Mathf.Clamp01(h) : 0;
            float breath = 1 + cfg.breathAmount * Mathf.Sin(time * cfg.breathSpeed + st.Seed);
            float stretch = 1 + Mathf.Clamp(st.Velocity * cfg.springStretch, -0.25f, 0.25f);
            float crouch = Mathf.LerpUnclamped(0.45f, 1f, h);
            float sy = crouch * breath * stretch;
            float sx = 1 / Mathf.Sqrt(Mathf.Max(0.3f, breath * stretch));
            float sway = Mathf.Sin(time * cfg.swaySpeed + st.Seed * 1.7f) * cfg.swayAngle;
            float lean = eagerPose ? 0 : cfg.waitingLean * Mathf.Clamp01(h / Mathf.Max(0.01f, cfg.waitingHeight));

            rig.transform.localPosition = pos + Vector3.up * (eager + hop);
            rig.AnchorShadow(_content.TransformPoint(pos));
            rig.transform.localRotation = Quaternion.AngleAxis(st.Yaw, Vector3.up) * BoardSpace.FaceCamera * Quaternion.Euler(lean, 0, sway);
            rig.transform.localScale = new Vector3(sx, sy, sx) * _agentScale;
        }

        static float NextHop(StandSettings cfg, float seed) =>
            Mathf.Lerp(cfg.hopInterval.x, Mathf.Max(cfg.hopInterval.x, cfg.hopInterval.y), Mathf.Repeat(Mathf.Sin(seed * 12.9898f) * 43758.5453f, 1f));

        void DrawSeatShadows()
        {
            if (_seatShadows.Count == 0 || !_shadowParams.material) return;
            if (SystemInfo.supportsInstancing && _shadowParams.material.enableInstancing)
            {
                for (int start = 0; start < _seatShadows.Count; start += InstancesPerBatch)
                {
                    int count = Mathf.Min(InstancesPerBatch, _seatShadows.Count - start);
                    Graphics.RenderMeshInstanced(_shadowParams, _shadowMesh, 0, _seatShadows, count, start);
                }
            }
            else
            {
                foreach (var matrix in _seatShadows)
                    Graphics.RenderMesh(_shadowParams, _shadowMesh, 0, matrix);
            }
        }

        /// <summary>Lập lịch chạy vào cho mọi ô đang hiện; vùng màn hình đổi sang không gian cục bộ của gốc tranh.</summary>
        CrowdIntro BuildIntro()
        {
            var p = _sim.Picture;
            int vis = p.VisibleRows;
            _introCells.Clear();
            for (int w = p.WindowLow; w <= p.WindowHigh && w < p.Rows; w++)
                for (int c = 0; c < p.Columns; c++)
                    if (p.Occupied(c, w))
                        _introCells.Add(new CrowdIntro.Cell
                        {
                            Index = p.Index(c, w),
                            Column = c,
                            Target = BoardSpace.ToWorld(_sim.Layout.CellToWorld(c, (vis - 1) - w))
                        });

            Rect area;
            if (_hasViewArea)
            {
                var a = _content.InverseTransformPoint(new Vector3(_viewArea.xMin, 0, _viewArea.yMin));
                var b = _content.InverseTransformPoint(new Vector3(_viewArea.xMax, 0, _viewArea.yMax));
                area = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
            }
            else
            {
                // Chưa căn camera: lấy khung tranh nới rộng làm vùng nhìn thấy.
                var (fMin, fMax) = _sim.Layout.FrameBounds();
                var c0 = BoardSpace.ToWorld(fMin);
                var c1 = BoardSpace.ToWorld(fMax);
                area = Rect.MinMaxRect(Mathf.Min(c0.x, c1.x) - 1, Mathf.Min(c0.z, c1.z) - 1, Mathf.Max(c0.x, c1.x) + 1, Mathf.Max(c0.z, c1.z) + 1);
            }
            int seed = p.Columns * 7919 + p.Rows * 104729 + p.Total;
            return new CrowdIntro(_visuals.Intro, _introCells, p.Columns, area, _cell, seed);
        }
    }
}
