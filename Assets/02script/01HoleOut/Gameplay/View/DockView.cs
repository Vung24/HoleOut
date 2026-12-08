using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Khay chờ: khay bo góc từ prefab và một hốc (prefab ô chờ) cho mỗi vị trí đặt hố.</summary>
    public sealed class DockView
    {
        // Hốc nhô thấp hơn mặt khay nên trên màn hình trông lệch xuống; dời khay theo để hốc nằm giữa viền.
        const float TrayOffsetZ = -0.08f;

        /// <summary>Mép xa (phía tranh) của khay chờ theo trục Z thế giới, trước khi giãn.</summary>
        public static float FarEdgeZ(float trayDepth) => -(float)DefaultBoardLayout.DockZ + TrayOffsetZ + trayDepth / 2;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // Viền khay dùng vật liệu thành bàn (không có _BaseColor): chớp cảnh báo qua màu mặt trên.
        static readonly int TopColorId = Shader.PropertyToID("_TopColor");
        readonly float _socketFill;
        readonly DockVisuals _visuals;
        readonly Renderer[] _socketRenderers = new Renderer[Dock.MaxSlotsLimit];
        readonly DockSocket[] _sockets = new DockSocket[Dock.MaxSlotsLimit];
        // Hố sprite của theme (ThemeArt.dockPit) nằm dưới mỗi chỗ chờ; có sprite thì hốc 3D thôi vẽ.
        readonly SpriteRenderer[] _pits = new SpriteRenderer[Dock.MaxSlotsLimit];
        readonly MaterialPropertyBlock _warnProps = new MaterialPropertyBlock();
        int _warnSlot = -1;
        readonly Renderer _rim;
        readonly MaterialPropertyBlock _rimProps = new MaterialPropertyBlock();
        Color _rimColor;
        int _rimColorId;
        float _fullStart = -999f;
        bool _rimTinted;

        readonly Transform _root;
        readonly TrayRig _tray;
        readonly Transform[] _slots = new Transform[Dock.MaxSlotsLimit];
        // Ô đứng riêng dưới mỗi hốc (thay cho dải khay chung); null khi không cấu hình.
        readonly TrayRig[] _tiles = new TrayRig[Dock.MaxSlotsLimit];
        readonly float _slotUnit;
        int _shownCount = -1;

        public TrayRig Tray => _tray;

        readonly float _trayZ;
        readonly float _alignMinX, _alignMaxX;
        float _trayWidth;

        /// <param name="alignMinX">Mép trái khung tranh; khay chờ căn thẳng mép với khung tranh.</param>
        /// <param name="alignMaxX">Mép phải khung tranh.</param>
        public DockView(Transform parent, DockVisuals visuals, float alignMinX, float alignMaxX)
        {
            _socketFill = visuals.SocketFill;
            _visuals = visuals;
            _alignMinX = alignMinX;
            _alignMaxX = alignMaxX;
            _root = new GameObject("WaitingDock").transform;
            _root.SetParent(parent, false);
            float z = -(float)DefaultBoardLayout.DockZ;

            var tray = Object.Instantiate(visuals.TrayPrefab, _root);
            tray.name = "Tray";
            _trayZ = z + TrayOffsetZ;
            _tray = tray;
            // Khay chỉ còn hốc (các lớp nền/viền tắt trên prefab): cảnh báo khay đầy chớp trên các hốc thay cho viền.
            _rim = tray.rimLayer && tray.rimLayer.gameObject.activeInHierarchy ? tray.rimLayer.GetComponent<MeshRenderer>() : null;
            var rimMaterial = _rim ? _rim.sharedMaterial : null;
            _rimColorId = rimMaterial && rimMaterial.HasProperty(BaseColorId) ? BaseColorId : TopColorId;
            if (rimMaterial && rimMaterial.HasProperty(_rimColorId)) _rimColor = rimMaterial.GetColor(_rimColorId);
            else _rim = null;

            var probe = visuals.SlotPrefab.Socket;
            _slotUnit = probe ? Mathf.Max(0.01f, probe.bounds.size.x) : 1;
            bool tiles = visuals.SlotTilePrefab && visuals.SlotTileFill > 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (tiles)
                {
                    var tile = Object.Instantiate(visuals.SlotTilePrefab, _root);
                    tile.name = "SlotTile" + (i + 1);
                    // Ô phẳng: chỉ giữ đáy + mặt, không dựng viền để nhân vật đứng mép hố không lấn vào thành.
                    if (tile.rimLayer) tile.rimLayer.gameObject.SetActive(false);
                    if (tile.frameArt) tile.frameArt.gameObject.SetActive(false);
                    _tiles[i] = tile;
                }
                var socket = Object.Instantiate(visuals.SlotPrefab, _root);
                var slot = socket.transform;
                slot.name = "Socket" + (i + 1);
                _slots[i] = slot;
                // Hốc là renderer gắn sẵn trong DockSocket; bóng tròn bên dưới không đổi màu.
                _socketRenderers[i] = socket.Socket;
                _sockets[i] = socket;
                DeepenPit(socket.Socket, visuals.PitDepth);
                if (visuals.PitMask) AddSurfaceMask(socket.Socket, slot, visuals);
                _pits[i] = FlatSprite.Create(slot, "Pit");
                _pits[i].gameObject.SetActive(false);
                // Hốc khoét vào ô riêng hoặc thẳng xuống nền: không cần bóng tròn đỡ bên dưới.
                if (socket.Shadow) socket.Shadow.enabled = visuals.SocketShadow && !tiles;
            }
        }

        static readonly int PitTopId = Shader.PropertyToID("_PitTop");
        static readonly int PitRadiusId = Shader.PropertyToID("_PitRadius");
        // Mặt che dùng chung theo (nửa cạnh ô, bán kính miệng); giữ suốt phiên chạy.
        static Mesh _maskMesh;
        static Vector2 _maskKey;

        static float PitFloat(Renderer socket, int id, float fallback)
        {
            foreach (var m in socket.sharedMaterials)
                if (m && m.HasProperty(id)) return m.GetFloat(id);
            return fallback;
        }

        /// <summary>
        /// Hạ miệng hốc ngang gốc chỗ chờ (mặt khay) và đặt mặt che vô hình hình vuông khoét tròn đúng miệng hốc:
        /// phần hố lún và nhân vật nhảy xuống nằm dưới mặt khay, ngoài miệng hốc, bị che như bị thành hốc khuất.
        /// </summary>
        void AddSurfaceMask(Renderer socket, Transform slot, DockVisuals visuals)
        {
            if (!socket) return;
            float top = PitFloat(socket, PitTopId, 0f);
            float radius = PitFloat(socket, PitRadiusId, 0.385f) * socket.transform.localScale.x;
            var t = socket.transform;
            t.localPosition -= new Vector3(0, top * t.localScale.y / Mathf.Max(0.001f, visuals.PitDepth), 0);
            // Ô vuông bằng khoảng cách giữa hai chỗ (đo trong đơn vị của chỗ chờ) để các mặt che liền nhau, không đè miệng hốc bên cạnh.
            float half = 0.5f * _slotUnit / Mathf.Max(0.01f, _socketFill);
            var mask = new GameObject("SurfaceMask");
            mask.transform.SetParent(slot, false);
            // Nhỉnh dưới mặt miệng để gờ (vẽ trong suốt sau) không chập depth với mặt che.
            mask.transform.localPosition = new Vector3(0, -0.004f, 0);
            mask.AddComponent<MeshFilter>().sharedMesh = MaskMesh(half, radius);
            var renderer = mask.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = visuals.PitMask;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>Lưới phẳng XZ: hình vuông nửa cạnh <paramref name="half"/> khoét tròn bán kính <paramref name="radius"/>.</summary>
        static Mesh MaskMesh(float half, float radius)
        {
            var key = new Vector2(half, radius);
            if (_maskMesh && _maskKey == key) return _maskMesh;
            const int segments = 64;
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2 / segments;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                // Điểm trên cạnh vuông cùng hướng: chia cho thành phần lớn nhất.
                float edge = half / Mathf.Max(Mathf.Abs(dir.x), Mathf.Abs(dir.y));
                vertices[i * 2] = new Vector3(dir.x * radius, 0, dir.y * radius);
                vertices[i * 2 + 1] = new Vector3(dir.x * edge, 0, dir.y * edge);
                int n = (i + 1) % segments;
                int o = i * 6;
                triangles[o] = i * 2; triangles[o + 1] = n * 2; triangles[o + 2] = i * 2 + 1;
                triangles[o + 3] = i * 2 + 1; triangles[o + 4] = n * 2; triangles[o + 5] = n * 2 + 1;
            }
            _maskMesh = new Mesh { name = "PitSurfaceMask", vertices = vertices, triangles = triangles };
            _maskMesh.RecalculateBounds();
            _maskKey = key;
            return _maskMesh;
        }

        /// <summary>Kéo sâu lòng hốc theo trục Y quanh mặt miệng (_PitTop của vật liệu thành), gờ và miệng giữ nguyên độ cao.</summary>
        static void DeepenPit(Renderer socket, float depth)
        {
            if (!socket || Mathf.Approximately(depth, 1f)) return;
            float top = 0f;
            foreach (var m in socket.sharedMaterials)
                if (m && m.HasProperty(PitTopId)) { top = m.GetFloat(PitTopId); break; }
            var t = socket.transform;
            var s = t.localScale;
            t.localScale = new Vector3(s.x, s.y * depth, s.z);
            // Điểm miệng (y = top) đứng yên: dời xuống phần mesh vừa kéo dài.
            t.localPosition -= new Vector3(0, top * s.y * (depth - 1f), 0);
        }

        /// <summary>Áp ảnh hố của theme: có sprite thì hiện hố 2D và tắt vẽ hốc 3D (giữ bounds để đo), không có thì trả hốc 3D.</summary>
        public void ApplyArt(ThemeArt art)
        {
            var sprite = art != null ? art.dockPit : null;
            float width = sprite ? Mathf.Max(0.001f, sprite.bounds.size.x) : 1;
            float scale = sprite ? _slotUnit * art.dockPitSize / width : 1;
            for (int i = 0; i < _slots.Length; i++)
            {
                var pit = _pits[i];
                pit.gameObject.SetActive(sprite);
                if (_socketRenderers[i]) _socketRenderers[i].forceRenderingOff = sprite;
                if (_sockets[i].Shadow) _sockets[i].Shadow.forceRenderingOff = sprite;
                if (!sprite) continue;
                pit.sprite = sprite;
                pit.transform.localScale = new Vector3(scale, scale * art.dockPitStretch, 1);
            }
        }

        /// <summary>
        /// Còn đúng một chỗ trống (và không hố nào sắp đóng trả chỗ): hốc trống đó ửng màu cảnh báo theo nhịp chậm.
        /// </summary>
        public void RenderWarning(GameSimulation sim, float time)
        {
            var dock = sim.Dock;
            int slot = -1;
            if (_visuals.WarnStrength > 0 && sim.Status == GameStatus.Playing
                && dock.SlotCount - dock.Occupied == 1 && !dock.AnyClosing())
                slot = dock.FirstFreeSlot();
            if (slot != _warnSlot && _warnSlot >= 0) RestoreSocket(_warnSlot);
            _warnSlot = slot;
            if (slot < 0) return;
            float pulse = 0.5f - 0.5f * Mathf.Cos(time * Mathf.PI * 2 / 1.2f);
            SetSocketWarn(slot, pulse * _visuals.WarnStrength);
        }

        /// <summary>Khối bị chặn vì khay đầy: viền khay (hoặc các hốc khi khay không có viền) chớp màu cảnh báo hai nhịp.</summary>
        public void PlayFull(float time) => _fullStart = time;

        public void RenderFullAlert(float time)
        {
            float d = _visuals.FullAlertDuration;
            float k = d > 0 ? (time - _fullStart) / d : 1;
            if (k >= 1)
            {
                if (_rimTinted)
                {
                    if (_rim) _rim.SetPropertyBlock(null);
                    else for (int i = 0; i < _shownCount; i++) RestoreSocket(i);
                    _rimTinted = false;
                }
                return;
            }
            float flash = Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2)) * (1 - 0.4f * k);
            _rimTinted = true;
            if (!_rim)
            {
                for (int i = 0; i < _shownCount; i++) SetSocketWarn(i, flash);
                return;
            }
            _rim.GetPropertyBlock(_rimProps);
            _rimProps.SetColor(_rimColorId, Color.Lerp(_rimColor, _visuals.WarnColor, flash));
            _rim.SetPropertyBlock(_rimProps);
        }

        bool _jamTinted;

        /// <summary>
        /// Khay đã kẹt: mọi hốc nhịp đỏ liên tục để người chơi thấy chỗ hết slot (cả khi đang giữ xem bàn sau popup).
        /// Hết kẹt thì trả màu gốc.
        /// </summary>
        public void RenderJammed(bool jammed, float time)
        {
            if (!jammed)
            {
                if (!_jamTinted) return;
                for (int i = 0; i < _shownCount; i++) RestoreSocket(i);
                _jamTinted = false;
                return;
            }
            _jamTinted = true;
            float pulse = 0.5f - 0.5f * Mathf.Cos(time * Mathf.PI * 2 / _visuals.JamPulsePeriod);
            float jam = Mathf.Lerp(0.45f, 1f, pulse);
            for (int i = 0; i < _shownCount; i++) SetSocketWarn(i, jam);
        }

        /// <summary>Màu gốc vành hốc theo vật liệu đang gắn (đổi theo theme sáng/tối).</summary>
        Color SocketColor(int slot)
        {
            var r = _socketRenderers[slot];
            var m = r ? r.sharedMaterial : null;
            return m && m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.black;
        }

        /// <summary>Bỏ màu cảnh báo: khối thuộc tính rỗng để vành hốc lấy lại màu của vật liệu hiện hành.</summary>
        void RestoreSocket(int slot)
        {
            if (_pits[slot]) _pits[slot].color = Color.white;
            var r = _socketRenderers[slot];
            if (!r) return;
            _warnProps.Clear();
            r.SetPropertyBlock(_warnProps, 0);
        }

        /// <summary>Ửng màu cảnh báo lên hốc (0 = màu gốc, 1 = màu cảnh báo); hố sprite nhuốm cùng mức.</summary>
        void SetSocketWarn(int slot, float amount)
        {
            if (_pits[slot]) _pits[slot].color = Color.Lerp(Color.white, _visuals.WarnColor, amount);
            SetSocketColor(slot, Color.Lerp(SocketColor(slot), _visuals.WarnColor, amount));
        }

        /// <summary>Tô màu vành hốc (material đầu); thành trong và đáy hốc giữ màu riêng.</summary>
        void SetSocketColor(int slot, Color color)
        {
            var r = _socketRenderers[slot];
            if (!r) return;
            r.GetPropertyBlock(_warnProps, 0);
            _warnProps.SetColor(BaseColorId, color);
            r.SetPropertyBlock(_warnProps, 0);
        }

        // Đổi số chỗ giữa màn (booster thêm chỗ): các hốc cũ trượt sang chỗ mới, hốc mới phồng ra.
        const float RelayoutTime = 0.35f;
        readonly Vector3[] _fromPos = new Vector3[Dock.MaxSlotsLimit];
        readonly Vector3[] _toPos = new Vector3[Dock.MaxSlotsLimit];
        readonly bool[] _appearing = new bool[Dock.MaxSlotsLimit];
        float _slotScale, _relayoutStart = -999f;

        /// <summary>Đặt lại hốc (tọa độ chưa giãn trong nhóm khay) khi số vị trí thay đổi; lần đầu đặt thẳng, các lần sau chuyển động mượt.</summary>
        public void Render(GameSimulation sim)
        {
            int count = sim.Dock.SlotCount;
            if (count != _shownCount)
            {
                bool animate = _shownCount > 0 && count > _shownCount;
                float spacing = count > 1 ? (float)Vec2.Distance(sim.Layout.DockSlot(0, count), sim.Layout.DockSlot(1, count)) : 1.2f;
                _slotScale = spacing * _socketFill / _slotUnit;
                // Khay bằng bề ngang khung tranh; chỉ nới ra khi tranh quá hẹp so với số hốc
                // (giữ tối thiểu một khoảng tỉ lệ theo khoảng cách hốc từ tâm hốc ngoài cùng tới mép khay).
                float outer = Mathf.Abs(BoardSpace.ToWorld(sim.Layout.DockSlot(0, count)).x);
                SetTrayWidth(Mathf.Max(_alignMaxX - _alignMinX, 2 * (outer + spacing * _visuals.TrayEdgePad)));
                SizeTiles(spacing * _visuals.SlotTileFill);
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_tiles[i]) _tiles[i].gameObject.SetActive(i < count);
                    if (i >= count) { _slots[i].gameObject.SetActive(false); continue; }
                    _toPos[i] = BoardSpace.ToWorld(sim.Layout.DockSlot(i, count), 0.01f);
                    _appearing[i] = animate && i >= _shownCount;
                    _fromPos[i] = animate && !_appearing[i] ? _slots[i].localPosition : _toPos[i];
                    _slots[i].gameObject.SetActive(true);
                }
                _relayoutStart = animate ? Time.time : -999f;
                _shownCount = count;
                // Luôn đặt lại vị trí ít nhất một lần sau khi đổi số chỗ (ô đứng vừa dựng lại nằm ở gốc).
                _relayoutDone = false;
            }
            float now = Time.time;
            float k = Mathf.Clamp01((now - _relayoutStart) / RelayoutTime);
            bool pressing = false;
            for (int i = 0; i < count; i++) pressing |= now - _pressStart[i] < PressDuration + 0.1f;
            if (k >= 1 && _relayoutDone && !pressing) return;
            _relayoutDone = k >= 1;
            float move = BoardSpace.Smooth(k);
            // Hốc mới: phồng quá 1 một chút rồi về đúng cỡ.
            float pop = k < 0.7f ? Mathf.Lerp(0, 1.15f, k / 0.7f) : Mathf.Lerp(1.15f, 1, (k - 0.7f) / 0.3f);
            for (int i = 0; i < count; i++)
            {
                float press = Press(i, now);
                _slots[i].localPosition = Vector3.Lerp(_fromPos[i], _toPos[i], move) + Vector3.down * (_visuals.SlamDip * press);
                // Lún xuống thì hốc bè ra một chút, như mặt khay bị dội.
                _slots[i].localScale = Vector3.one * _slotScale * (_appearing[i] ? pop : 1) * (1 + 0.06f * press);
                if (_tiles[i])
                {
                    // Ô đứng đi theo hốc (cả lúc trượt chỗ và lúc lún khi hố đập xuống).
                    var tile = _tiles[i].transform;
                    var at = _slots[i].localPosition;
                    tile.localPosition = new Vector3(at.x, at.y - _toPos[i].y, at.z);
                    tile.localScale = Vector3.one * (_appearing[i] ? pop : 1);
                }
            }
        }

        static readonly int OuterRadiusId = Shader.PropertyToID("_OuterRadius");

        /// <summary>
        /// Điểm biên (thế giới) của phần hố nhìn thấy ở mỗi chỗ chờ: hố sprite nếu có; hốc 3D thì lấy vòng miệng + gờ
        /// (lòng hốc kéo sâu nằm khuất dưới miệng nên không tính, tránh làm hàng hố trông lệch khi căn giữa).
        /// </summary>
        public void CollectSlotCorners(System.Collections.Generic.List<Vector3> corners)
        {
            corners.Clear();
            for (int i = 0; i < _shownCount; i++)
            {
                bool pit = _pits[i] && _pits[i].gameObject.activeSelf && _pits[i].sprite;
                Renderer r = pit ? _pits[i] : _socketRenderers[i];
                if (!r) continue;
                if (!pit)
                {
                    float top = PitFloat(r, PitTopId, 0f);
                    float rim = PitFloat(r, OuterRadiusId, PitFloat(r, PitRadiusId, 0.5f));
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * Mathf.PI / 4;
                        corners.Add(r.transform.TransformPoint(new Vector3(Mathf.Cos(a) * rim, top, Mathf.Sin(a) * rim)));
                    }
                    continue;
                }
                // Hố sprite đo theo khung sprite (bounds renderer chỉ cập nhật sau khi vẽ).
                var lb = pit ? _pits[i].sprite.bounds : r.localBounds;
                for (int k = 0; k < 8; k++)
                    corners.Add(r.transform.TransformPoint(lb.center + Vector3.Scale(lb.extents,
                        new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))));
            }
        }

        /// <summary>Mép xa nhất (trục Z của <paramref name="space"/>) của các hốc đang hiện, để vật khác chừa chỗ cho miệng hố.</summary>
        public float SocketTop(Transform space)
        {
            float top = float.MinValue;
            for (int i = 0; i < _shownCount; i++)
            {
                var r = _socketRenderers[i];
                if (!r) continue;
                var b = r.bounds;
                top = Mathf.Max(top, space.InverseTransformPoint(b.center + new Vector3(0, 0, b.extents.z)).z);
            }
            return top;
        }

        /// <summary>Dựng lại ô đứng theo cạnh mới (đổi số chỗ làm đổi khoảng cách hốc).</summary>
        void SizeTiles(float size)
        {
            if (size <= 0) return;
            float half = size / 2;
            foreach (var tile in _tiles)
            {
                if (!tile) continue;
                tile.cornerRadius = size * _visuals.SlotTileCorner;
                tile.borderWidth = Mathf.Max(0.01f, size * _visuals.SlotTileEdge);
                tile.SetBounds(-half, half, -half, half);
            }
        }

        bool _relayoutDone;

        // Hố đập xuống: hốc lún xuống rồi bật lên quá một chút trước khi về chỗ.
        const float PressDuration = 0.32f;
        readonly float[] _pressStart = NewPressTimes();

        static float[] NewPressTimes()
        {
            var times = new float[Dock.MaxSlotsLimit];
            for (int i = 0; i < times.Length; i++) times[i] = -999f;
            return times;
        }

        /// <summary>Hố vừa đập xuống hốc <paramref name="slot"/>.</summary>
        public void PlayLand(int slot, float time)
        {
            if (slot >= 0 && slot < _pressStart.Length) _pressStart[slot] = time;
        }

        /// <summary>Độ lún của hốc (1 = lún hết, âm = bật lên quá), tắt dần về 0.</summary>
        float Press(int slot, float now)
        {
            float k = (now - _pressStart[slot]) / PressDuration;
            if (k < 0 || k >= 1) return 0;
            return Mathf.Sin(k * Mathf.PI * 1.5f) * (1 - k) * 1.4f;
        }

        void SetTrayWidth(float width)
        {
            if (Mathf.Approximately(width, _trayWidth)) return;
            _trayWidth = width;
            float depth = _visuals.TrayDepth;
            float centerX = (_alignMinX + _alignMaxX) / 2;
            _tray.SetBounds(centerX - width / 2, centerX + width / 2, _trayZ - depth / 2, _trayZ + depth / 2);
        }

        public void Clear()
        {
            if (_root) { if (Application.isPlaying) Object.Destroy(_root.gameObject); else Object.DestroyImmediate(_root.gameObject); }
        }
    }
}
