using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Khối trên bàn của một màn: dựng rig theo kích thước/hình, bám vị trí kéo của mô phỏng
    /// và đổi màu theo trạng thái (bí ẩn, đang chọn). Khối rời bàn được giao cho <see cref="HoleView"/>.
    /// </summary>
    public sealed class BlockView
    {
        // Gốc thân nằm sát mặt bàn, nhấc nhẹ khi kéo.
        public const float RestY = 0.06f;
        public const float DragY = 0.2f;

        readonly GameSimulation _sim;
        readonly BoardVisuals _visuals;
        readonly BoardRig _board;
        readonly BlockMoveDust _moveDust;
        readonly BlockSelectionHighlight _selectionHighlight;
        readonly Dictionary<int, BoardBlockRig> _blocks = new Dictionary<int, BoardBlockRig>();
        readonly HashSet<int> _alive = new HashSet<int>();
        readonly List<int> _dead = new List<int>();
        // Tiến độ nâng/hạ của từng khối (0..1) và chiều hiện tại.
        readonly Dictionary<int, LiftState> _lift = new Dictionary<int, LiftState>();
        // Nhịp rơi lên bàn của khối mới: thời điểm bắt đầu rơi theo id.
        readonly Dictionary<int, float> _dropStart = new Dictionary<int, float>();
        bool _targeting;
        int _shakeId = -1;
        float _shakeStart;
        int _highlightBlockId = -1;

        struct LiftState { public float t; public bool up; }

        // Nghiêng lò xo của từng khối: góc (x quanh trục X, y quanh trục Z) và vận tốc góc.
        struct TiltState { public Vector2 angle, speed; public Vector3 lastPos; public bool hasPos; }
        readonly Dictionary<int, TiltState> _tilt = new Dictionary<int, TiltState>();

        public BlockView(GameSimulation sim, BoardVisuals visuals, BoardRig board)
        {
            _sim = sim;
            _visuals = visuals;
            _board = board;
            _moveDust = new BlockMoveDust(visuals, board.blocksRoot);
            var highlightPrefab = visuals.SelectionHighlight?.prefab;
            if (highlightPrefab)
            {
                _selectionHighlight = Object.Instantiate(highlightPrefab, board.blocksRoot);
                _selectionHighlight.name = "BlockSelectionHighlight";
                _selectionHighlight.Init(board.blocksRoot);
            }
            // Dựng sẵn khối của các đợt sau lúc nạp màn: đợt mới ra bàn chỉ bật rig lên,
            // không Instantiate và dựng mesh giữa trận.
            foreach (var b in sim.Board.PendingBlocks)
            {
                var rig = Build(b);
                if (!rig) continue;
                Dress(rig, b);
                rig.gameObject.SetActive(false);
                _prebuilt[b.id] = rig;
            }
        }

        readonly Dictionary<int, BoardBlockRig> _prebuilt = new Dictionary<int, BoardBlockRig>();

        /// <summary>Booster nhấc đang chờ chọn khối: khối nhấc được nhún nhẹ.</summary>
        public void SetTargeting(bool on) => _targeting = on;

        /// <summary>Màu khối người chơi đang kéo (null khi không kéo hoặc khối bí ẩn), cập nhật mỗi lần <see cref="Render"/>.</summary>
        public string DraggedColor { get; private set; }

        /// <summary>Còn khối đang rơi lên bàn (đầu màn hoặc đợt mới).</summary>
        public bool Dropping => _dropStart.Count > 0;

        int _focusId = -1;

        /// <summary>Khối được hướng dẫn chỉ vào: nhún và phồng nhịp, cổng cùng màu sáng theo; -1 để tắt.</summary>
        public void SetFocus(int blockId) => _focusId = blockId;

        readonly List<Renderer> _rigRenderers = new List<Renderer>();

        /// <summary>Renderer của khối đang được chỉ và các cổng cùng màu (để làm sáng riêng trên lớp tối).</summary>
        public void CollectFocus(List<Renderer> into) => CollectBlockFocus(_focusId, true, into);

        /// <summary>Renderer của một khối cụ thể (và tùy chọn cổng cùng màu) để làm sáng riêng trên lớp tối.</summary>
        public void CollectBlockFocus(int blockId, bool includeGates, List<Renderer> into)
        {
            var block = _sim.Board.Find(blockId);
            if (block == null || !_blocks.TryGetValue(blockId, out var rig) || !rig) return;
            rig.GetComponentsInChildren(false, _rigRenderers);
            into.AddRange(_rigRenderers);
            if (includeGates && !block.mystery && !block.Frozen) _board.CollectGateRenderers(block.color, into);
        }

        /// <summary>Renderer của mọi khối còn trên bàn (mục tiêu booster nhấc, để làm sáng trên lớp tối).</summary>
        public void CollectBlocks(List<Renderer> into)
        {
            foreach (var b in _sim.Board.Blocks)
            {
                if (!_blocks.TryGetValue(b.id, out var rig) || !rig) continue;
                rig.GetComponentsInChildren(false, _rigRenderers);
                into.AddRange(_rigRenderers);
            }
        }

        /// <summary>Khối chạm cổng khi khay đầy: lắc ngang ngắn như lắc đầu.</summary>
        public void PlayDockFull(int blockId)
        {
            _shakeId = blockId;
            _shakeStart = Time.time;
        }

        Vector3 ShakeOffset(int blockId)
        {
            float d = _visuals.DockFullAlertDuration;
            if (blockId != _shakeId || d <= 0) return Vector3.zero;
            float k = (Time.time - _shakeStart) / d;
            if (k >= 1) { _shakeId = -1; return Vector3.zero; }
            return Vector3.right * Mathf.Sin(k * Mathf.PI * 6) * (1 - k) * _visuals.DockFullShake;
        }

        /// <summary>Khối bí ẩn vừa lộ màu: phát particle tại tâm khối (chỉ hiển thị, luật lộ màu ở BlockBoard).</summary>
        public void PlayReveal(int blockId)
        {
            if (!_blocks.TryGetValue(blockId, out var rig) || !rig) return;
            OneShotEffect.Play(_visuals.MysteryRevealEffect, _board.blocksRoot, rig.HoleWorldPosition, rig.transform.rotation,
                rig.transform.lossyScale.x * _visuals.MysteryEffectScale);
        }

        // Vành màu A của khối 2 lớp theo id khối; thân khối hiện màu thân và số của vành.
        readonly Dictionary<int, LayerShell> _layers = new Dictionary<int, LayerShell>();

        /// <summary>Màu thân hiển thị: khối 2 lớp hiện màu thân bên trong, vành mang màu lớp đang dùng.</summary>
        VisualsSO.ColorVisual BodyLook(BlockData b) =>
            _visuals.Palette.Get(b.mystery ? "M" : b.Layered ? b.innerColor : b.color);

        /// <summary>Gắn vành cho khối 2 lớp (một lần, lúc dựng rig).</summary>
        void EnsureLayer(BoardBlockRig rig, BlockData b)
        {
            var settings = _visuals.Layer;
            if (!b.Layered || _layers.ContainsKey(b.id) || settings == null || !settings.shellPrefab || !rig.solid) return;
            var shell = Object.Instantiate(settings.shellPrefab, rig.solid.transform.parent);
            var look = _visuals.Palette.Get(b.color);
            shell.Attach(b.shape, new Vector2Int(b.w, b.h), rig.solid, rig.HoleWorldPosition, rig.LocalSolidCells(),
                look != null ? look.color : Color.white, look?.seated, settings);
            _layers[b.id] = shell;
        }

        /// <summary>Khối 2 lớp vừa qua cổng màu vành: vành vỡ, thân về kích thước gốc (số và màu cập nhật ở <see cref="Render"/>).</summary>
        public void PlayPeel(int blockId)
        {
            if (!_layers.TryGetValue(blockId, out var shell)) return;
            _layers.Remove(blockId);
            if (shell) shell.Peel();
        }

        /// <summary>Gỡ rig của khối vừa rời bàn để chuyển sang hiệu ứng thoát (có thể null nếu thiếu prefab).</summary>
        public BoardBlockRig Take(int blockId)
        {
            _moveDust.Stop(blockId);
            if (_highlightBlockId == blockId)
            {
                _highlightBlockId = -1;
                if (_selectionHighlight) _selectionHighlight.Hide();
            }
            _blocks.TryGetValue(blockId, out var rig);
            _blocks.Remove(blockId);
            _tilt.Remove(blockId);
            if (rig)
            {
                rig.SetTilt(Quaternion.identity);
                rig.SetSelectGlow(0f);
            }
            return rig;
        }

        /// <param name="viewRotation">Hướng camera: số trên khối quay theo để luôn nhìn thẳng.</param>
        public void Render(Quaternion viewRotation)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            bool hasMoveDust = false;
            _alive.Clear();
            string draggedColor = null, focusColor = null;
            float focusPulse = Mathf.Abs(Mathf.Sin(Time.time * 4));
            var highlightSettings = _visuals.SelectionHighlight;
            float bodyGlowMax = highlightSettings != null ? highlightSettings.bodyGlow : 0f;
            BlockData highlightBlock = null;
            BoardBlockRig highlightRig = null;
            float highlightAmount = 0f;
            foreach (var b in _sim.Board.Blocks)
            {
                _alive.Add(b.id);
                if (!_blocks.TryGetValue(b.id, out var rig)) _blocks[b.id] = rig = Create(b);
                if (!rig) continue;
                bool dragging = _sim.DraggingBlockId == b.id;
                rig.SetSelected(dragging);
                if (dragging && !b.mystery) draggedColor = b.color;
                float lift = UpdateLift(b.id, dragging, dt);
                float clampedLift = Mathf.Clamp01(lift);
                bool focused = b.id == _focusId && !dragging;
                if (focused && !b.mystery && !b.Frozen) focusColor = b.color;
                rig.SetLiftScale(focused ? lift + focusPulse * 1.5f : lift);
                bool moved = dragging && _sim.HasDragResult;
                double vx = moved ? _sim.LastDrag.VisualX : b.gx, vy = moved ? _sim.LastDrag.VisualY : b.gy;
                var target = BoardSpace.BoardToWorld(vx, vy, b.w, b.h, Mathf.Lerp(RestY, DragY, clampedLift));
                if (_targeting && !b.mystery && !b.Frozen) target += BoardSpace.LeanRotation * Vector3.up * Mathf.Abs(Mathf.Sin(Time.time * 6 + b.id)) * 0.12f;
                else if (focused) target += BoardSpace.LeanRotation * Vector3.up * focusPulse * 0.12f;
                target += ShakeOffset(b.id);
                if (dragging)
                {
                    // Bám vị trí kéo theo hàm mũ: xóa giật khi solver đẩy khối dọc vật cản.
                    _dropStart.Remove(b.id);
                    float k = 1 - Mathf.Exp(-_visuals.BlockDragSharpness * dt);
                    rig.transform.position = Vector3.Lerp(rig.transform.position, target, k);
                }
                else if (_dropStart.TryGetValue(b.id, out float dropStart))
                {
                    // Khối rơi thẳng từ trên xuống ô, nhanh dần theo trọng lực rồi nén nhẹ khi chạm bàn.
                    float d = _visuals.BlockDropDuration;
                    float k = d > 0 ? (Time.time - dropStart) / d : 1;
                    bool waiting = k < 0;
                    if (rig.gameObject.activeSelf == waiting) rig.gameObject.SetActive(!waiting);
                    if (k >= 1) _dropStart.Remove(b.id);
                    DropPose(Mathf.Clamp01(k), out float height, out float stretch);
                    rig.transform.position = target + BoardSpace.LeanRotation * Vector3.up * (_visuals.BlockDropHeight * height);
                    // Kéo dài khi rơi, bè ra khi chạm: giữ thể tích gần đúng.
                    float side = 1 / Mathf.Sqrt(stretch);
                    rig.transform.localScale = new Vector3(side, stretch, side) * BoardSpace.BoardCell;
                    ApplyState(rig, b, 0);
                    rig.SetSelectGlow(0f);
                    rig.FaceLabel(viewRotation);
                    continue;
                }
                else
                {
                    // Trượt về ô sau khi thả: giữ độ cao theo nhịp hạ, mặt phẳng bám dần không phụ thuộc FPS.
                    var p = rig.transform.position;
                    float k = 1 - Mathf.Exp(-_visuals.BlockSettleSharpness * dt);
                    rig.transform.position = Vector3.Lerp(p, target, k);
                }
                UpdateTilt(b.id, rig, dragging, dt);
                if (dragging)
                {
                    hasMoveDust = true;
                    _moveDust.Render(b.id, rig.transform.position, new Vector2Int(b.w, b.h), Time.deltaTime);
                }
                ApplyState(rig, b, dragging ? clampedLift : 0);
                rig.SetSelectGlow(clampedLift * bodyGlowMax);
                rig.FaceLabel(viewRotation);
                if (dragging)
                {
                    _highlightBlockId = b.id;
                    highlightBlock = b;
                    highlightRig = rig;
                    highlightAmount = clampedLift;
                }
                else if (b.id == _highlightBlockId && highlightRig == null && clampedLift > 0.002f)
                {
                    highlightBlock = b;
                    highlightRig = rig;
                    highlightAmount = clampedLift;
                }
            }
            if (_selectionHighlight)
            {
                if (highlightRig && highlightBlock != null && highlightAmount > 0.002f)
                {
                    _selectionHighlight.Attach(highlightRig, highlightBlock.shape, new Vector2Int(highlightBlock.w, highlightBlock.h), highlightSettings);
                    _selectionHighlight.SetState(highlightRig.ShownColor, highlightAmount, Time.time, highlightSettings);
                }
                else
                {
                    _highlightBlockId = -1;
                    _selectionHighlight.Hide();
                }
            }
            // Gợi ý đích: cổng cùng màu khối đang kéo (hoặc khối hướng dẫn) sáng nhịp nhẹ.
            if (!hasMoveDust) _moveDust.Stop();
            DraggedColor = draggedColor;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 7f);
            if (draggedColor != null) _board.SetGateHighlight(draggedColor, _visuals.GateDragHighlight * pulse);
            else _board.SetGateHighlight(focusColor, _visuals.GateDragHighlight * focusPulse);
            _dead.Clear();
            foreach (var id in _blocks.Keys) if (!_alive.Contains(id)) _dead.Add(id);
            // Chỉ ẩn: rig nằm dưới gốc màn và được hủy một lần khi dọn màn, tránh Destroy giữa trận.
            foreach (var id in _dead)
            {
                if (_highlightBlockId == id)
                {
                    _highlightBlockId = -1;
                    if (_selectionHighlight) _selectionHighlight.Hide();
                }
                if (_blocks[id]) _blocks[id].gameObject.SetActive(false);
                _blocks.Remove(id);
            }
            foreach (var id in _dead) { _lift.Remove(id); _tilt.Remove(id); _dropStart.Remove(id); _layers.Remove(id); }
        }

        /// <summary>
        /// Khối ngả theo hướng kéo như thạch; thả ra thì lò xo đưa về thẳng, lắc nhẹ vài nhịp.
        /// Chỉ là hiệu ứng hiển thị, đọc vị trí rig đã tính xong.
        /// </summary>
        void UpdateTilt(int id, BoardBlockRig rig, bool dragging, float dt)
        {
            _tilt.TryGetValue(id, out var s);
            var pos = rig.transform.position;
            Vector2 goal = Vector2.zero;
            if (dragging && s.hasPos && dt > 0)
            {
                var v = (pos - s.lastPos) / dt;
                // Ngả đầu theo hướng chạy: đi tới (+z) thì nghiêng quanh X dương, đi phải (+x) thì quanh Z âm.
                goal = new Vector2(v.z, -v.x) * _visuals.BlockTiltPerSpeed;
                goal = Vector2.ClampMagnitude(goal, _visuals.BlockTiltMax);
            }
            s.lastPos = pos;
            s.hasPos = true;
            // Lò xo tắt dần, bước nhỏ để ổn định khi FPS thấp.
            float k = _visuals.BlockTiltStiffness, c = _visuals.BlockTiltDamping;
            for (float left = dt; left > 0; left -= 1 / 120f)
            {
                float h = Mathf.Min(left, 1 / 120f);
                s.speed += ((goal - s.angle) * k - s.speed * c) * h;
                s.angle += s.speed * h;
            }
            if (!dragging && s.angle.sqrMagnitude < 1e-4f && s.speed.sqrMagnitude < 1e-3f) s.angle = s.speed = Vector2.zero;
            _tilt[id] = s;
            // Hình xoay quanh tâm đáy: mép thấp nhất chìm xuống nửa cạnh × sin góc, nhấc bù đúng chừng đó
            // (tính cả độ phóng khi nhấc) để khối nghiêng mạnh vẫn nằm trên bàn.
            var size = rig.size;
            float scale = rig.visual ? rig.visual.localScale.y : 1f;
            float lift = (Mathf.Abs(Mathf.Sin(s.angle.x * Mathf.Deg2Rad)) * size.y + Mathf.Abs(Mathf.Sin(s.angle.y * Mathf.Deg2Rad)) * size.x) * 0.5f * scale;
            rig.SetTilt(Quaternion.Euler(s.angle.x, 0, s.angle.y), lift);
        }

        /// <summary>Nhịp nâng/hạ: trả về 0 (nằm) → 1 (nhấc), có nảy nhẹ ở cuối mỗi chiều.</summary>
        float UpdateLift(int id, bool up, float dt)
        {
            // Khối mới bắt đầu ở trạng thái nằm yên.
            if (!_lift.TryGetValue(id, out var s)) s = new LiftState { t = 1, up = false };
            // Đổi chiều giữa chừng: giữ nguyên độ cao hiện tại.
            if (s.up != up) { s.up = up; s.t = 1 - s.t; }
            float duration = _visuals.BlockLiftDuration;
            s.t = duration > 0 ? Mathf.Min(1, s.t + dt / duration) : 1;
            _lift[id] = s;
            float eased = OutBack(s.t, _visuals.BlockLiftBounce);
            return up ? eased : 1 - eased;
        }

        /// <summary>
        /// Dáng rơi theo tiến độ 0..1: 75% đầu rơi nhanh dần (hơi kéo dài thân), phần còn lại
        /// nén xuống rồi bung về dáng chuẩn. Trả về độ cao (tỷ lệ) và hệ số co giãn chiều đứng.
        /// </summary>
        static void DropPose(float k, out float height, out float stretch)
        {
            const float fall = 0.75f;
            if (k < fall)
            {
                float f = k / fall;
                height = 1 - f * f;
                stretch = 1 + 0.1f * f;
                return;
            }
            float r = (k - fall) / (1 - fall);
            height = 0;
            stretch = 1 - 0.2f * Mathf.Sin(r * Mathf.PI) * (1 - 0.5f * r);
        }

        static float OutBack(float x, float c)
        {
            float u = x - 1;
            return 1 + (c + 1) * u * u * u + c * u * u;
        }

        /// <summary>Instantiate rig theo kích thước/hình và hướng xoay của khối.</summary>
        BoardBlockRig Build(BlockData b)
        {
            var prefab = _visuals.BoardBlock(b.w, b.h, b.shape, out int prefabTurns);
            if (!prefab)
            {
                Debug.LogError($"[HoleOut] Thiếu prefab khối {b.w}x{b.h} ({b.shape}) trong cấu hình prefab của HoleOutVisuals.");
                return null;
            }
            var rig = Object.Instantiate(prefab, _board.blocksRoot);
            rig.name = "Block" + b.id;
            rig.ApplyOrientation(prefabTurns + b.rotation, new Vector2Int(b.w, b.h));
            // Prefab dựng theo 1 đơn vị mỗi ô.
            rig.transform.localScale = Vector3.one * BoardSpace.BoardCell;
            return rig;
        }

        /// <summary>Màu, vỏ băng và dấu trục: tạo luôn object con lúc dựng sẵn để không Instantiate khi khối ra bàn.</summary>
        void Dress(BoardBlockRig rig, BlockData b)
        {
            EnsureLayer(rig, b);
            ApplyState(rig, b, 0);
        }

        /// <summary>Số trên khối, vỏ băng và dấu trục theo trạng thái khối; các hàm của rig tự bỏ qua khi không đổi.</summary>
        void ApplyState(BoardBlockRig rig, BlockData b, float axisGlow)
        {
            rig.SetLook(BodyLook(b), b.mystery, b.capacity, b.ice);
            rig.SetIce(b.ice, _visuals.Ice);
            rig.SetAxis(b.axis, _visuals.AxisMark, axisGlow);
        }

        BoardBlockRig Create(BlockData b)
        {
            if (!_prebuilt.TryGetValue(b.id, out var rig)) rig = Build(b);
            else _prebuilt.Remove(b.id);
            if (!rig) return null;
            EnsureLayer(rig, b);
            rig.gameObject.SetActive(true);
            var rest = BoardSpace.BoardToWorld(b.gx, b.gy, b.w, b.h, RestY);
            // Khối mới rơi xuống ô theo lượt chéo từ góc bàn: khối càng xa góc càng rơi sau, nối nhau như domino.
            if (_visuals.BlockDropDuration > 0)
            {
                _dropStart[b.id] = Time.time + _visuals.BlockDropStagger * (b.gx + b.gy);
                rest += BoardSpace.LeanRotation * Vector3.up * _visuals.BlockDropHeight;
                rig.gameObject.SetActive(false);
            }
            rig.transform.position = rest;
            return rig;
        }
    }
}
