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
        readonly float _socketFill;
        readonly DockVisuals _visuals;
        readonly Renderer[] _socketRenderers = new Renderer[Dock.MaxSlotsLimit];
        readonly MaterialPropertyBlock _warnProps = new MaterialPropertyBlock();
        Color _socketColor;
        int _warnSlot = -1;
        readonly Renderer _rim;
        readonly MaterialPropertyBlock _rimProps = new MaterialPropertyBlock();
        Color _rimColor;
        float _fullStart = -999f;
        bool _rimTinted;

        readonly Transform _root;
        readonly TrayRig _tray;
        readonly Transform[] _slots = new Transform[Dock.MaxSlotsLimit];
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
            _rim = tray.rimLayer ? tray.rimLayer.GetComponent<MeshRenderer>() : null;
            var rimMaterial = _rim ? _rim.sharedMaterial : null;
            if (rimMaterial && rimMaterial.HasProperty(BaseColorId)) _rimColor = rimMaterial.GetColor(BaseColorId);
            else _rim = null;

            var probe = visuals.SlotPrefab.Socket;
            _slotUnit = probe ? Mathf.Max(0.01f, probe.bounds.size.x) : 1;
            for (int i = 0; i < _slots.Length; i++)
            {
                var socket = Object.Instantiate(visuals.SlotPrefab, _root);
                var slot = socket.transform;
                slot.name = "Socket" + (i + 1);
                _slots[i] = slot;
                // Hốc là renderer gắn sẵn trong DockSocket; bóng tròn bên dưới không đổi màu.
                _socketRenderers[i] = socket.Socket;
            }
            var socketMaterial = _socketRenderers[0] ? _socketRenderers[0].sharedMaterial : null;
            _socketColor = socketMaterial && socketMaterial.HasProperty(BaseColorId) ? socketMaterial.GetColor(BaseColorId) : Color.black;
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
            if (slot != _warnSlot && _warnSlot >= 0) SetSocketColor(_warnSlot, _socketColor);
            _warnSlot = slot;
            if (slot < 0) return;
            float pulse = 0.5f - 0.5f * Mathf.Cos(time * Mathf.PI * 2 / 1.2f);
            SetSocketColor(slot, Color.Lerp(_socketColor, _visuals.WarnColor, pulse * _visuals.WarnStrength));
        }

        /// <summary>Khối bị chặn vì khay đầy: viền khay chớp màu cảnh báo hai nhịp.</summary>
        public void PlayFull(float time) => _fullStart = time;

        public void RenderFullAlert(float time)
        {
            if (!_rim) return;
            float d = _visuals.FullAlertDuration;
            float k = d > 0 ? (time - _fullStart) / d : 1;
            if (k >= 1)
            {
                if (_rimTinted) { _rim.SetPropertyBlock(null); _rimTinted = false; }
                return;
            }
            float flash = Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2)) * (1 - 0.4f * k);
            _rim.GetPropertyBlock(_rimProps);
            _rimProps.SetColor(BaseColorId, Color.Lerp(_rimColor, _visuals.WarnColor, flash));
            _rim.SetPropertyBlock(_rimProps);
            _rimTinted = true;
        }

        void SetSocketColor(int slot, Color color)
        {
            var r = _socketRenderers[slot];
            if (!r) return;
            r.GetPropertyBlock(_warnProps);
            _warnProps.SetColor(BaseColorId, color);
            r.SetPropertyBlock(_warnProps);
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
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (i >= count) { _slots[i].gameObject.SetActive(false); continue; }
                    _toPos[i] = BoardSpace.ToWorld(sim.Layout.DockSlot(i, count), 0.01f);
                    _appearing[i] = animate && i >= _shownCount;
                    _fromPos[i] = animate && !_appearing[i] ? _slots[i].localPosition : _toPos[i];
                    _slots[i].gameObject.SetActive(true);
                }
                _relayoutStart = animate ? Time.time : -999f;
                _shownCount = count;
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
            }
        }

        bool _relayoutDone;

        // Hố đập xuống: hốc lún xuống rồi bật lên quá một chút trước khi về chỗ.
        const float PressDuration = 0.32f;
        readonly float[] _pressStart = { -999f, -999f, -999f, -999f };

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
