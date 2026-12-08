using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Hố trên khay chờ: thân khối thoát qua cổng thu dần thành hố, hố bay lên khay, mở/đóng cửa
    /// và cú nảy khi nhận nhân vật. Hiệu ứng hạt nằm ở <see cref="HoleEffects"/>.
    /// Pool hố giữ qua các màn; trạng thái hố đọc từ <see cref="Dock"/>.
    /// </summary>
    public sealed class HoleView
    {
        const float BlockHandoffStart = 0.6f;
        const float HoleTakeoffScale = 0.7f;
        const float HolePopAmount = 0.35f;
        // Hố đầy: phồng nhẹ khi cửa đóng, rồi co lại biến mất (theo Timer của trạng thái Closing).
        const float ClosePopDuration = 0.3f, ClosePopAmount = 0.12f, ShrinkStart = 0.48f, ShrinkDuration = 0.18f;
        // Booster nhấc: độ cao vòng bay của khối qua bàn.
        const float LiftArcHeight = 1.4f;
        const float SlideRate = 14f;
        // Vận tốc đầu khi thân bắt đầu qua cổng, theo tỉ lệ vận tốc trung bình (0 = đứng yên rồi mới tăng tốc).
        const float ExitCarry = 0.45f;

        // Đường bay lên khay (theo Timer 0 → 1): bật khỏi cổng → bay vòng như đĩa ném → khựng lấy đà trên hốc → đập xuống.
        const float LaunchEnd = 0.2f, ArcEnd = 0.64f, SlamStart = 0.8f;
        // Độ cao (theo FlightHeight): đỉnh cú bật, độ phồng thêm của vòng bay, phần nhích lên lúc lấy đà.
        const float LaunchRise = 0.5f, LaunchReach = 0.12f, ArcBump = 0.45f, WindUpLift = 0.16f;
        // Cỡ hố lúc bật xong (giữa cỡ cất cánh và cỡ chuẩn).
        const float LaunchSize = 0.86f;
        // Nén/giãn theo trục đứng: giãn khi bật lên, nén lấy đà, giãn khi lao xuống.
        const float LaunchStretch = 0.28f, WindUpSquash = 0.16f, SlamStretch = 0.26f;
        // Nảy đàn hồi sau cú đập: tần số, độ tắt dần, thời lượng (giây).
        const float LandFrequency = 26f, LandDamping = 9f, LandDuration = 0.5f;
        const float HopDuration = 0.2f;

        sealed class BlockExit
        {
            public BoardBlockRig Rig;
            public Vector3 Start;
            public Vector3 End;
            public Vector3 HoleOffset;
            public Vector3 Scale;
            /// <summary>Khối được nhấc: bay từ vị trí cũ qua bàn tới Start trước khi thoát.</summary>
            public bool Lifted;
            public Vector3 LiftFrom;
            /// <summary>Khối đang thoát: dùng hình dạng ô để biết chỗ nào trên mặt cắt cổng có thân khối.</summary>
            public BlockData Block;
            /// <summary>Bề dài thân theo hướng ra (ô) và bề ngang thân dọc theo miệng cổng (ô).</summary>
            public int Length;
            public int WidthCells;
            /// <summary>Mặt cắt ở mép ngoài cổng: tâm, hướng ra, nửa bề ngang cổng, bề cao thân (vector thế giới).</summary>
            public Vector3 Gate, Outward, Across, Height;
            /// <summary>Quãng thân đã đi qua mặt cắt (thế giới) ở frame trước, để phát mảnh theo phần mới qua.</summary>
            public float Crossed;
            public string ColorKey;
            public MaterialPropertyBlock Look;
            public bool SuctionStarted;
            public GateSuctionFx Suction;
        }

        readonly DockVisuals _visuals;
        readonly HoleEffects _effects;
        readonly Transform _poolRoot;
        readonly Stack<HoleRig> _pool = new Stack<HoleRig>();
        readonly Dictionary<int, HoleRig> _holes = new Dictionary<int, HoleRig>();
        readonly Dictionary<int, BlockExit> _exits = new Dictionary<int, BlockExit>();
        readonly Dictionary<int, string> _holeColors = new Dictionary<int, string>();
        /// <summary>Lúc hố đập xuống khay (để nén bẹp rồi nảy) và lúc hố đậu cạnh bị dội nảy lên.</summary>
        readonly Dictionary<int, float> _landedAt = new Dictionary<int, float>();
        readonly Dictionary<int, float> _hopAt = new Dictionary<int, float>();
        readonly Quaternion _baseRotation;

        GameSimulation _sim;
        Transform _parent;
        bool _targeting;

        /// <summary>Tỉ lệ đưa prefab hố về đường kính 1 đơn vị.</summary>
        public float UnitScale { get; }
        /// <summary>Tỉ lệ hố của màn hiện tại.</summary>
        public float Scale { get; private set; } = 1;

        public HoleView(DockVisuals visuals, HoleEffects effects, Transform poolRoot)
        {
            _visuals = visuals;
            _effects = effects;
            _poolRoot = poolRoot;
            var hole = visuals.HolePrefab;
            float holeSize = 1;
            if (hole.baseRenderer is SkinnedMeshRenderer smr && smr.sharedMesh)
            {
                var rel = hole.transform.worldToLocalMatrix * smr.transform.localToWorldMatrix;
                holeSize = smr.sharedMesh.bounds.size.x * rel.lossyScale.x;
            }
            UnitScale = 1 / Mathf.Max(0.01f, holeSize);
            _baseRotation = hole.transform.localRotation;
        }

        public void Bind(GameSimulation sim, Transform parent, float scale)
        {
            _sim = sim;
            _parent = parent;
            Scale = scale;
        }

        public void Clear()
        {
            foreach (var h in _holes.Values) ReleaseRig(h);
            _holes.Clear();
            _holeColors.Clear();
            _landedAt.Clear();
            _hopAt.Clear();
            _exits.Clear();
            _sim = null;
            _parent = null;
        }

        public bool TryGet(int holeId, out HoleRig rig) => _holes.TryGetValue(holeId, out rig);

        /// <summary>Mã màu của hố đang hiển thị; null nếu không có.</summary>
        public string ColorOf(int holeId) => _holeColors.TryGetValue(holeId, out var code) ? code : null;

        /// <summary>Nam châm đang chờ chọn hố: hố trên khay phập phồng.</summary>
        public void SetTargeting(bool on) => _targeting = on;

        /// <summary>
        /// Khối rời bàn qua cổng <paramref name="side"/>: thân khối trượt ra ngoài mép cổng trong lúc thu vào quanh miệng hố.
        /// <paramref name="extension"/> là phần thân đã vượt qua mép (đơn vị ô). <paramref name="holeId"/> là id hố vừa bay lên;
        /// không có rig (vành khối 2 lớp) thì chỉ hố trượt qua cổng, thân khối ở lại bàn.
        /// </summary>
        public void AddExit(int holeId, BlockData block, BoardBlockRig rig, GateSide side, Vector3 start, float extension, bool lifted)
        {
            var direction = BoardSpace.LeanRotation * (side switch
            {
                GateSide.Top => Vector3.forward,
                GateSide.Bottom => Vector3.back,
                GateSide.Left => Vector3.left,
                _ => Vector3.right
            });
            int length = BoardRig.IsHorizontal(side) ? block.h : block.w;
            int widthCells = BoardRig.IsHorizontal(side) ? block.w : block.h;
            // Đưa cả thân khối qua hẳn mặt cắt ở mép ngoài cổng; phần qua tới đâu vụn tới đó.
            float distance = ((length - extension) * BoardSpace.BoardCell + BoardRig.Margin) * BoardSpace.Scale;
            var end = start + direction * distance;
            var offset = Vector3.up * 0.3f;
            var scale = Vector3.one;
            var from = start;
            if (rig)
            {
                rig.ClearAxisMark();
                rig.SetSelected(true);
                from = rig.transform.position;
                rig.transform.position = start;
                offset = rig.HoleWorldPosition - start;
                rig.transform.position = lifted ? from : start;
                scale = rig.transform.localScale;
            }
            _exits[holeId] = new BlockExit
            {
                Rig = rig, Start = start, End = end, HoleOffset = offset, Scale = scale, Lifted = lifted, LiftFrom = from,
                Block = block,
                Length = length,
                WidthCells = widthCells,
                Gate = start + direction * (((length * 0.5f - extension) * BoardSpace.BoardCell + BoardRig.Margin) * BoardSpace.Scale),
                Outward = direction,
                Across = BoardSpace.LeanRotation * (BoardRig.IsHorizontal(side) ? Vector3.right : Vector3.forward)
                         * (widthCells * 0.5f * BoardSpace.BoardCell * BoardSpace.Scale),
                Height = BoardSpace.LeanRotation * Vector3.up * (0.3f * BoardSpace.BoardCell * BoardSpace.Scale),
                ColorKey = block.color,
                Look = ChipLook(rig, block.color)
            };
            if (rig) rig.SetClipPlane(_exits[holeId].Gate, direction);
        }

        /// <summary>Màu mặt của mảnh vụn: chép từ khối đang thoát; không có rig thì suy từ màu chuẩn như khối.</summary>
        MaterialPropertyBlock ChipLook(BoardBlockRig rig, string code)
        {
            var look = new MaterialPropertyBlock();
            Color top, edge;
            if (rig && rig.CopyFaceColors(look)) { top = look.GetColor("_Color"); edge = look.GetColor("_EdgeColor"); }
            else { top = _visuals.Palette.ColorOf(code); edge = top * 0.82f; }
            // Mảnh xoay lộn nên mặt nào cũng có thể quay lên: giữ màu thân khối làm chủ đạo,
            // các mặt bên chỉ sẫm nhẹ để vẫn thấy khối, tránh mặt trước tối làm lệch tông.
            top.a = edge.a = 1;
            look.SetColor("_Color", top);
            look.SetColor("_HighlightColor", Color.Lerp(top, Color.white, 0.18f));
            look.SetColor("_EdgeColor", Color.Lerp(top, edge, 0.5f));
            look.SetColor("_FrontColor", Color.Lerp(top, edge, 0.85f));
            return look;
        }

        // ───────────── Sự kiện ─────────────

        public void OnLaunched(int id)
        {
            var hole = Find(_sim.Dock.Flying, id) ?? Find(_sim.Dock.Docked, id);
            if (hole == null) return;
            var rig = _pool.Count > 0 ? _pool.Pop() : Object.Instantiate(_visuals.HolePrefab, _poolRoot);
            rig.transform.SetParent(_parent, false);
            rig.Spawn(_visuals.Palette.Get(hole.Color), _visuals.Palette.CharacterMaterial(hole.Color));
            rig.SetCount(hole.RemainingCapacity);
            _holes[id] = rig;
            _holeColors[id] = hole.Color;
        }

        public void OnDocked(int id)
        {
            if (!_holes.TryGetValue(id, out var rig)) return;
            rig.Open();
            rig.SetDocked(true);
            // Đập xuống hốc: nén bẹp rồi nảy đàn hồi, cùng nhịp với cú rung HoleDocked; hố đậu ngay cạnh bị dội nảy lên.
            float now = Time.time;
            _landedAt[id] = now;
            var landed = _sim.Dock.FindDocked(id);
            if (landed == null) return;
            // Khung bay cuối còn ở trên hốc: đặt ngay vào hốc để bụi và cú nén phát đúng chỗ.
            rig.transform.position = SeatPosition(landed.SlotIndex, _sim.Dock.SlotCount);
            if (_visuals.SlamNeighborPunch <= 0) return;
            foreach (var h in _sim.Dock.Docked)
                if (h.State == HoleState.Docked && Mathf.Abs(h.SlotIndex - landed.SlotIndex) == 1) _hopAt[h.Id] = now;
        }

        public void OnClosing(int id) { if (_holes.TryGetValue(id, out var rig)) rig.Close(); }

        public void OnReleased(int id)
        {
            if (!_holes.TryGetValue(id, out var rig)) return;
            ReleaseRig(rig);
            _holes.Remove(id);
            _holeColors.Remove(id);
            _landedAt.Remove(id);
            _hopAt.Remove(id);
        }

        // ───────────── Vẽ mỗi frame ─────────────

        /// <param name="viewRotation">Hướng camera: số trên hố quay theo để luôn nhìn thẳng.</param>
        public void Render(Quaternion viewRotation)
        {
            int slots = _sim.Dock.SlotCount;
            foreach (var h in _sim.Dock.Flying) Place(h, slots, viewRotation);
            foreach (var h in _sim.Dock.Docked) Place(h, slots, viewRotation);
        }

        /// <summary>
        /// Chỗ hố đậu trên hốc <paramref name="slot"/>: dời nhẹ về phía tranh (giãn theo khay) để thân hố dày
        /// không lòi khỏi mép gần của miệng hốc.
        /// </summary>
        Vector3 SeatPosition(int slot, int slots) =>
            BoardSpace.DockToWorld(_sim.Layout.DockSlot(slot, slots), 0.02f - _visuals.HoleSink)
            + Vector3.forward * (_visuals.HoleSeatZ * BoardSpace.DockStretch);

        void Place(Hole h, int slots, Quaternion viewRotation)
        {
            if (!_holes.TryGetValue(h.Id, out var rig)) return;
            var slot = SeatPosition(h.SlotIndex, slots);
            _exits.TryGetValue(h.Id, out var exit);
            float scale = 1;
            Vector3 pos = slot;
            var squash = Vector3.one;
            var rotation = _baseRotation;
            if (h.State == HoleState.Flying)
            {
                if (exit != null && exit.Lifted && h.Timer < h.SlideStart)
                {
                    // Nhấc: khối bay vòng qua bàn tới sát cổng, hố chưa hiện.
                    float k = BoardSpace.Smooth(Mathf.InverseLerp((float)h.LaunchStart, (float)h.SlideStart, (float)h.Timer));
                    var body = Vector3.Lerp(exit.LiftFrom, exit.Start, k) + Vector3.up * (LiftArcHeight * 4 * k * (1 - k));
                    if (exit.Rig) exit.Rig.transform.position = body;
                    pos = body + exit.HoleOffset;
                    scale = 0;
                }
                else if (h.Timer < 0)
                {
                    float slide = Mathf.InverseLerp((float)h.SlideStart, 0, (float)h.Timer);
                    float handoff = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(BlockHandoffStart, 1, slide));
                    if (exit != null)
                    {
                        if (!exit.SuctionStarted)
                        {
                            exit.SuctionStarted = true;
                            // Dùng màu của hố (giữ đúng màu vành khi khối 2 lớp vừa bóc lớp ngoài).
                            exit.Suction = _effects.BeginGateSuction(
                                h.Color,
                                exit.Gate,
                                exit.Outward,
                                exit.Height.normalized,
                                exit.WidthCells,
                                BoardSpace.BoardCell * BoardSpace.Scale,
                                BoardRig.Margin * BoardSpace.Scale);
                        }
                        // Lao ra: giữ đà từ cú kéo rồi tăng tốc bị hút qua cổng (không khựng lại lúc buông).
                        float travel = slide * (ExitCarry + (1 - ExitCarry) * slide);
                        pos = Vector3.Lerp(exit.Start, exit.End, travel) + exit.HoleOffset;
                        if (exit.Rig)
                        {
                            // Thân giữ nguyên cỡ; phần đã qua mặt cắt cổng bị shader ẩn, chỗ đó vỡ thành mảnh.
                            exit.Rig.transform.localScale = exit.Scale;
                            exit.Rig.transform.position = pos - exit.HoleOffset;
                            ShredAtGate(exit, exit.Rig.transform.position);
                        }
                    }
                    // Hố hiện ra nảy nhẹ trước khi cất cánh.
                    scale = HoleTakeoffScale * handoff * (1 + HolePopAmount * Mathf.Sin(Mathf.PI * handoff));
                }
                else
                {
                    FinishExit(exit);
                    var from = exit != null ? exit.End + exit.HoleOffset : slot;
                    AirPose(from, slot, Mathf.Clamp01((float)h.Timer), out pos, out scale, out squash, out rotation);
                }
            }
            else
            {
                FinishExit(exit);
                _exits.Remove(h.Id);
                bool landing = LandSquash(h.Id, out squash);
                float hop = Hop(h.Id);
                // Đang đập xuống hoặc bị dội: bám đúng hốc (không trượt dần), để cú đập dứt khoát.
                // Khay đổi số chỗ (booster thêm chỗ): hố đang đậu trượt êm sang chỗ mới thay vì nhảy.
                pos = landing || hop > 0
                    ? slot + Vector3.up * hop
                    : Vector3.Lerp(rig.transform.position, slot, 1 - Mathf.Exp(-SlideRate * Time.deltaTime));
                if (h.State == HoleState.Closing)
                {
                    float t = (float)h.Timer;
                    float pop = 1 + ClosePopAmount * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / ClosePopDuration));
                    scale = pop * (1 - Mathf.Clamp01((t - ShrinkStart) / ShrinkDuration));
                }
            }
            if (_targeting && h.State == HoleState.Docked) scale *= 1 + 0.07f * Mathf.Sin(Time.time * 8 + h.SlotIndex);
            rig.transform.position = pos;
            rig.transform.localRotation = rotation;
            rig.SetCount(h.RemainingCapacity);
            rig.FaceCount(viewRotation);
            rig.transform.localScale = squash * (Scale * scale * rig.CatchScale(_visuals.CatchPunch));
        }

        /// <summary>
        /// Tư thế hố trên đường bay lên khay theo tiến độ <paramref name="t"/> (0 → 1):
        /// bật khỏi cổng (giãn dọc) → bay vòng tới trên hốc, xoay quanh trục đứng và nghiêng theo đà như đĩa ném
        /// → khựng lại, nhích lên và nén lấy đà → lao thẳng xuống hốc, tăng tốc và giãn dọc.
        /// </summary>
        void AirPose(Vector3 from, Vector3 slot, float t, out Vector3 pos, out float size, out Vector3 squash, out Quaternion rotation)
        {
            float height = _visuals.FlightHeight;
            var up = Vector3.up;
            var launchTop = Vector3.Lerp(from, slot, LaunchReach) + up * (height * LaunchRise);
            var apex = slot + up * height;
            var windUp = apex + up * (height * WindUpLift);
            float stretch, tilt = 0, spin = 360f * _visuals.FlightSpin;
            if (t < LaunchEnd)
            {
                float k = t / LaunchEnd;
                float e = 1 - (1 - k) * (1 - k) * (1 - k);
                pos = Vector3.Lerp(from, launchTop, e);
                size = Mathf.Lerp(HoleTakeoffScale, LaunchSize, e);
                stretch = LaunchStretch * (1 - k);
                spin = 0;
            }
            else if (t < ArcEnd)
            {
                float k = (t - LaunchEnd) / (ArcEnd - LaunchEnd);
                float m = BoardSpace.Smooth(k);
                pos = Vector3.Lerp(launchTop, apex, m) + up * (height * ArcBump * Mathf.Sin(Mathf.PI * k));
                size = Mathf.Lerp(LaunchSize, 1, m);
                stretch = 0;
                spin *= m;
                // Ngóc mép trước khi lên, chúc mép trước khi xuống; về phẳng ở hai đầu.
                tilt = -_visuals.FlightTilt * Mathf.Sin(2 * Mathf.PI * k);
            }
            else if (t < SlamStart)
            {
                float k = BoardSpace.Smooth((t - ArcEnd) / (SlamStart - ArcEnd));
                pos = Vector3.Lerp(apex, windUp, k);
                size = 1;
                stretch = -WindUpSquash * k;
            }
            else
            {
                float k = (t - SlamStart) / (1 - SlamStart);
                pos = Vector3.Lerp(windUp, slot, k * k);
                size = 1;
                // Bung từ tư thế nén sang giãn dọc thật nhanh lúc lao xuống.
                stretch = Mathf.Lerp(-WindUpSquash, SlamStretch, Mathf.Clamp01(k * 3));
            }
            squash = Squash(stretch);
            // Xoay và nghiêng tính trong hệ cha của hố (khay có thể nằm dưới gốc nghiêng).
            var travel = slot - from;
            travel.y = 0;
            var tiltAxis = travel.sqrMagnitude > 1e-6f ? Vector3.Cross(up, travel.normalized) : Vector3.right;
            var localUp = up;
            if (_parent)
            {
                tiltAxis = _parent.InverseTransformDirection(tiltAxis);
                localUp = _parent.InverseTransformDirection(up);
            }
            rotation = Quaternion.AngleAxis(tilt, tiltAxis) * Quaternion.AngleAxis(spin, localUp) * _baseRotation;
        }

        /// <summary>Giãn dọc <paramref name="stretch"/> (âm = nén); bề ngang bù lại để giữ cảm giác cùng khối lượng.</summary>
        static Vector3 Squash(float stretch)
        {
            float xz = 1 - stretch * 0.5f;
            return new Vector3(xz, 1 + stretch, xz);
        }

        /// <summary>Nén bẹp ngay lúc đập xuống khay rồi nảy đàn hồi tắt dần về cỡ chuẩn.</summary>
        bool LandSquash(int id, out Vector3 squash)
        {
            squash = Vector3.one;
            if (!_landedAt.TryGetValue(id, out float at)) return false;
            float dt = Time.time - at;
            if (dt >= LandDuration) { _landedAt.Remove(id); return false; }
            float wave = Mathf.Cos(LandFrequency * dt) * Mathf.Exp(-LandDamping * dt);
            squash = Squash(-_visuals.SlamSquash * wave);
            return true;
        }

        /// <summary>Độ nảy lên của hố đậu cạnh khi hố bên cạnh đập xuống.</summary>
        float Hop(int id)
        {
            if (!_hopAt.TryGetValue(id, out float at)) return 0;
            float k = (Time.time - at) / HopDuration;
            if (k >= 1) { _hopAt.Remove(id); return 0; }
            return _visuals.SlamNeighborPunch * Mathf.Sin(Mathf.PI * k);
        }

        /// <summary>Renderer của các hố đã đáp lên khay (mục tiêu nam châm, để làm sáng trên lớp tối).</summary>
        public void CollectDocked(List<Renderer> into)
        {
            if (_sim == null) return;
            foreach (var h in _sim.Dock.Docked)
            {
                if (h.State != HoleState.Docked || !_holes.TryGetValue(h.Id, out var rig) || !rig) continue;
                rig.GetComponentsInChildren(false, _rigRenderers);
                into.AddRange(_rigRenderers);
            }
        }

        readonly List<Renderer> _rigRenderers = new List<Renderer>();

        /// <summary>Renderer của một hố (đang bay hay đã đáp), để làm sáng trên lớp tối.</summary>
        public void CollectHole(int holeId, List<Renderer> into)
        {
            if (!_holes.TryGetValue(holeId, out var rig) || !rig) return;
            rig.GetComponentsInChildren(false, _rigRenderers);
            into.AddRange(_rigRenderers);
        }

        /// <summary>Id hố đã đáp lên khay nằm dưới tia chạm; -1 nếu không trúng.</summary>
        public int HoleAt(Ray ray)
        {
            if (_sim == null) return -1;
            var dock = _sim.Dock;
            int count = dock.SlotCount;
            float radius = count > 1 ? (float)Vec2.Distance(_sim.Layout.DockSlot(0, count), _sim.Layout.DockSlot(1, count)) * 0.5f : 0.8f;
            int best = -1;
            float bestDistance = radius;
            foreach (var h in dock.Docked)
            {
                if (h.State != HoleState.Docked || !_holes.TryGetValue(h.Id, out var rig)) continue;
                var center = rig.transform.position;
                if (!new Plane(Vector3.up, center).Raycast(ray, out float enter)) continue;
                var hit = ray.GetPoint(enter);
                // Hố trên khay giãn theo Z cùng khay: đo khoảng cách theo tọa độ chưa giãn.
                float d = Vector2.Distance(new Vector2(hit.x, hit.z / BoardSpace.DockStretch), new Vector2(center.x, center.z / BoardSpace.DockStretch));
                if (d < bestDistance) { bestDistance = d; best = h.Id; }
            }
            return best;
        }

        // ───────────── Tiện ích ─────────────

        readonly List<Vector3> _chipPoints = new List<Vector3>();

        /// <summary>
        /// Phát mảnh vụn cho phần thân vừa đi qua mặt cắt cổng từ frame trước: rải điểm trên mặt cắt,
        /// chỉ giữ điểm nằm trên ô có thân khối (khối chữ L, T... vụn đúng theo hình).
        /// </summary>
        void ShredAtGate(BlockExit exit, Vector3 bodyCenter)
        {
            var b = exit.Block;
            float cell = BoardSpace.BoardCell * BoardSpace.Scale;
            // Mép sau của thân (tính theo hướng ra) đi được bao xa qua mặt cắt.
            int length = exit.Length;
            float lead = Vector3.Dot(bodyCenter - exit.Gate, exit.Outward) + length * 0.5f * cell;
            float crossed = Mathf.Clamp(lead, 0, length * cell);
            float delta = crossed - exit.Crossed;
            if (delta <= 0) return;
            exit.Crossed = crossed;
            float width = exit.Across.magnitude * 2;
            int candidates = Mathf.RoundToInt(_visuals.ExitChips * (delta / cell) * (width / cell) + Random.value);
            if (candidates <= 0) return;
            var center = BoardSpace.WorldToBoard(bodyCenter);
            _chipPoints.Clear();
            for (int i = 0; i < candidates; i++)
            {
                // Điểm nằm trong lát thân vừa qua cổng (ngay sau mặt cắt), lùi một chút để chắc chắn nằm trên ô.
                var p = exit.Gate + exit.Across * Random.Range(-1f, 1f) - exit.Outward * Random.Range(0, delta);
                var local = BoardSpace.WorldToBoard(p) - center + new Vector2(b.w * 0.5f, b.h * 0.5f);
                if (!b.ContainsCell(local.x, local.y)) continue;
                _chipPoints.Add(p + exit.Outward * 0.02f + exit.Height * Random.Range(-0.5f, 0.5f));
            }
            _effects.EmitChips(exit.ColorKey, exit.Look, _chipPoints, exit.Outward, exit.Across.normalized, exit.Height.normalized);
        }

        static void FinishExit(BlockExit exit)
        {
            if (exit == null) return;
            if (exit.Suction)
            {
                exit.Suction.EndSuction();
                exit.Suction = null;
            }
            if (!exit.Rig) return;
            // Chỉ ẩn: rig khối nằm dưới gốc màn và được hủy cùng màn, tránh Destroy giữa trận.
            exit.Rig.gameObject.SetActive(false);
            exit.Rig = null;
        }

        /// <summary>Tạo sẵn hố lúc nạp màn để hố bay lên khay không phải Instantiate giữa trận.</summary>
        public void Prewarm(int count)
        {
            for (int i = _pool.Count; i < count; i++)
                ReleaseRig(Object.Instantiate(_visuals.HolePrefab, _poolRoot));
        }

        void ReleaseRig(HoleRig rig)
        {
            if (!rig) return;
            rig.Despawn();
            rig.transform.SetParent(_poolRoot, false);
            _pool.Push(rig);
        }


        static Hole Find(List<Hole> list, int id)
        {
            foreach (var h in list) if (h.Id == id) return h;
            return null;
        }
    }
}
