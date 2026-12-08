using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Bàn khối theo kích thước màn với tường liền giữa các cổng và trụ góc bo tròn.
    /// </summary>
    public class BoardRig : MonoBehaviour
    {
        /// <summary>Khe giữa mép ô và mặt trong tường (0 để ô sát khít thành viền).</summary>
        public const float WallGap = 0.00f;
        public const float WallThickness = 0.37f;
        /// <summary>Khoảng từ mép ô ngoài cùng tới mép ngoài khay, trùng mép ngoài tường.</summary>
        public const float Margin = WallGap + WallThickness;
        public const float WallTop = 0.30f;
        public const float GateTop = 0.10f;
        /// <summary>Góc kết thúc đúng tiếp tuyến tại mép ô ngoài cùng.</summary>
        public const float CornerRadius = Margin;

        [Tooltip("Cha của các khối kéo được trong màn.")]
        public Transform blocksRoot;
        [Tooltip("Bệ cổng theo thứ tự cạnh Top, Bottom, Left, Right; mỗi cạnh từ ô 0. Ô đầu cổng hiển thị cả cổng.")]
        public MeshFilter[] rim;
        [Tooltip("Renderer của bệ cổng, cùng thứ tự với rim.")]
        public MeshRenderer[] gateRenderers;
        [Tooltip("Mesh bệ cổng theo độ dài: phần tử i dài i + 1 ô.")]
        public Mesh[] gateMeshes;
        [Tooltip("Tường cùng thứ tự với bệ cổng. Tường ở ô đầu dải phủ các ô liền nhau tới cổng hoặc góc.")]
        public GameObject[] walls;
        [Tooltip("Hai lớp nền bàn gắn sẵn, giữ nguyên bo góc khi đổi số ô.")]
        public MeshFilter baseLayer, surfaceLayer;
        public Transform trayRoot;
        [Tooltip("Viền tím 9-slice gắn sẵn trên prefab, co giãn theo số ô và giữ nguyên góc bo.")]
        public SpriteRenderer frameArt;
        [Tooltip("Ô bàn theo thứ tự cột rồi hàng của prefab.")]
        public Transform[] cells;
        [Tooltip("Renderer ô cùng thứ tự với cells, gắn sẵn trên prefab.")]
        public MeshRenderer[] cellRenderers;
        public Material cellMaterial, alternateCellMaterial;
        [Tooltip("Trụ góc: trên trái, trên phải, dưới trái, dưới phải.")]
        public Transform[] corners;
        int _width = DragSolver.BoardWidth, _height = DragSolver.BoardHeight;
        readonly List<Mesh> _ownedMeshes = new List<Mesh>();
        GameObject _shapedFrame;
        Mesh _rectBaseMesh, _rectSurfaceMesh;
        bool[,] _blockedMask;
        IReadOnlyList<GateData> _lastGates;
        Vector3[] _pos;
        MaterialPropertyBlock _gateProperties;
        MaterialPropertyBlock _cellShadowProperties;
        /// <summary>Cổng đang hiện: renderer, mã màu, màu gốc, chỉ số trong danh sách cổng và trạng thái khóa.</summary>
        sealed class ShownGate
        {
            public MeshRenderer Renderer;
            public string Code;
            public Color Color;
            public int Index;
            public Transform Head;
            public bool Locked;
            public GateLock Lock;
            /// <summary>Thời điểm vừa mở khóa (Time.time); âm = không chuyển màu.</summary>
            public float UnlockedAt = -1;
        }
        readonly List<ShownGate> _shownGates = new List<ShownGate>();
        // Ổ khóa đang bật mở vẫn được quay theo camera tới khi tự hủy.
        readonly List<GateLock> _openingLocks = new List<GateLock>();
        GateLockSettings _lockSettings;
        bool _restoringColors;
        string _litCode;
        float _litAmount;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int WallShadowId = Shader.PropertyToID("_WallShadow");
        const float GateShadowWeight = 0.30f;

        /// <summary>Khoảng từ tâm ô mép tới đường tâm tường.</summary>
        public static float RimOffset => BoardSpace.BoardCell / 2 + WallGap + WallThickness / 2;
        public static bool IsHorizontal(GateSide side) => side == GateSide.Top || side == GateSide.Bottom;
        public static int SideLength(GateSide side) => IsHorizontal(side) ? DragSolver.BoardWidth : DragSolver.BoardHeight;

        /// <summary>Đặt số ô bằng art đã gắn trên prefab, trước khi áp tư thế và cổng.</summary>
        public void SetSize(int width, int height)
        {
            if (width == _width && height == _height) return;
            float dx = (width - _width) * BoardSpace.BoardCell;
            float dz = (height - _height) * BoardSpace.BoardCell;
            ResizePanel(baseLayer, dx, dz);
            ResizePanel(surfaceLayer, dx, dz);
            _rectBaseMesh = baseLayer ? baseLayer.sharedMesh : null;
            _rectSurfaceMesh = surfaceLayer ? surfaceLayer.sharedMesh : null;
            trayRoot.localPosition = FlatPosition(0, 0, width, height, width);
            frameArt.size = new Vector2(width * BoardSpace.BoardCell + 2f * Margin,
                height * BoardSpace.BoardCell + 2f * Margin);

            int count = width * height;
            var resizedCells = new Transform[Mathf.Max(count, cells.Length)];
            var resizedRenderers = new MeshRenderer[resizedCells.Length];
            for (int i = 0; i < resizedCells.Length; i++)
            {
                var cell = i < cells.Length ? cells[i] : Instantiate(cells[0], cells[0].parent);
                cell.gameObject.SetActive(i < count);
                if (i < count) cell.localPosition = FlatPosition(i / height, i % height, 1, 1, width);
                resizedCells[i] = cell;
                // Chỉ lấy component cho ô vừa tạo; ô cố định dùng reference trên prefab.
                var renderer = i < cells.Length ? cellRenderers[i] : cell.GetComponent<MeshRenderer>();
                if (i < count) renderer.sharedMaterial = ((i / height + i % height) & 1) == 0
                    ? cellMaterial : alternateCellMaterial;
                resizedRenderers[i] = renderer;
            }
            cells = resizedCells;
            cellRenderers = resizedRenderers;

            int perimeter = 2 * (width + height);
            var nextRim = new MeshFilter[perimeter];
            var nextRenderers = new MeshRenderer[perimeter];
            var nextWalls = new GameObject[perimeter];
            int oldStart = 0, next = 0;
            for (int side = 0; side < 4; side++)
            {
                var gs = (GateSide)side;
                bool horizontal = IsHorizontal(gs);
                int oldCount = horizontal ? _width : _height;
                int newCount = horizontal ? width : height;
                for (int i = 0; i < Mathf.Max(oldCount, newCount); i++)
                {
                    if (i >= newCount)
                    {
                        rim[oldStart + i].gameObject.SetActive(false);
                        walls[oldStart + i].SetActive(false);
                        continue;
                    }
                    bool reuse = i < oldCount;
                    var gate = reuse ? rim[oldStart + i] : Instantiate(rim[oldStart], rim[oldStart].transform.parent);
                    var wall = reuse ? walls[oldStart + i] : Instantiate(walls[oldStart], walls[oldStart].transform.parent);
                    // Component của cổng mới được lấy ngay từ object vừa tạo và truyền vào mảng quản lý.
                    nextRenderers[next] = reuse ? gateRenderers[oldStart + i] : gate.GetComponent<MeshRenderer>();
                    var pos = horizontal ? FlatPosition(i, gs == GateSide.Top ? 0 : height - 1, 1, 1, width)
                        : FlatPosition(gs == GateSide.Left ? 0 : width - 1, i, 1, 1, width);
                    if (horizontal) pos.z += gs == GateSide.Top ? RimOffset : -RimOffset;
                    else pos.x += gs == GateSide.Left ? -RimOffset : RimOffset;
                    gate.transform.localPosition = wall.transform.localPosition = pos;
                    gate.transform.localScale = wall.transform.localScale = Vector3.one;
                    gate.gameObject.SetActive(false);
                    wall.SetActive(false);
                    nextRim[next] = gate;
                    nextWalls[next++] = wall;
                }
                oldStart += oldCount;
            }
            rim = nextRim;
            gateRenderers = nextRenderers;
            walls = nextWalls;
            for (int c = 0; c < corners.Length; c++)
                corners[c].localPosition = new Vector3((c % 2 == 0 ? -1 : 1) * width * BoardSpace.BoardCell / 2,
                    0, -BoardSpace.BoardStartZ - (c < 2 ? 0 : height * BoardSpace.BoardCell));
            _width = width;
            _height = height;
            _pos = null;
        }

        static Vector3 FlatPosition(int x, int y, int w, int h, int width) =>
            new Vector3((x + w * 0.5f - width * 0.5f) * BoardSpace.BoardCell, 0,
                -BoardSpace.BoardStartZ - (y + h * 0.5f) * BoardSpace.BoardCell);

        /// <summary>
        /// Ẩn các ô bị khóa và dựng lại khay đáy, mặt sàn cùng thành viền 3D dày bo tròn ôm theo hình thật của bàn
        /// (gồm cả góc lõm ở mép lẫn lỗ khoét bên trong; gọi trước khi dựng nghiêng bàn).
        /// </summary>
        public void ApplyBlockedCells(IReadOnlyList<GridPoint> blocked)
        {
            if (!_rectBaseMesh && baseLayer) _rectBaseMesh = baseLayer.sharedMesh;
            if (!_rectSurfaceMesh && surfaceLayer) _rectSurfaceMesh = surfaceLayer.sharedMesh;

            var mask = new bool[_width, _height];
            bool hasBlocked = false;
            if (blocked != null)
            {
                for (int i = 0; i < blocked.Count; i++)
                {
                    var p = blocked[i];
                    if (p.x >= 0 && p.x < _width && p.y >= 0 && p.y < _height && !mask[p.x, p.y])
                    {
                        mask[p.x, p.y] = true;
                        hasBlocked = true;
                    }
                }
            }
            _blockedMask = hasBlocked ? mask : null;
            for (int x = 0; x < _width; x++)
                for (int y = 0; y < _height; y++)
                {
                    int idx = x * _height + y;
                    if (idx < cells.Length && cells[idx]) cells[idx].gameObject.SetActive(!mask[x, y]);
                }

            if (!hasBlocked)
            {
                if (baseLayer && _rectBaseMesh) baseLayer.sharedMesh = _rectBaseMesh;
                if (surfaceLayer && _rectSurfaceMesh) surfaceLayer.sharedMesh = _rectSurfaceMesh;
            }
            else
            {
                var contours = BoardShapeMesh.ExtractContours(_width, _height, mask, BoardSpace.BoardCell);
                if (contours.Count > 0)
                {
                    if (baseLayer)
                    {
                        var baseMesh = BoardShapeMesh.BuildBeveledPanel(contours, Margin, -0.118f, -0.001f, 0.035f, "ShapedBoardBase");
                        _ownedMeshes.Add(baseMesh);
                        baseLayer.sharedMesh = baseMesh;
                    }
                    if (surfaceLayer)
                    {
                        var surfaceMesh = BoardShapeMesh.BuildBeveledPanel(contours, BoardShapeMesh.SurfaceOffset, -0.008f, 0.001f, 0.004f, "ShapedBoardSurface");
                        _ownedMeshes.Add(surfaceMesh);
                        surfaceLayer.sharedMesh = surfaceMesh;
                    }
                }
            }
            // Thành bàn dựng cùng cổng trong ApplyGates; ở đây chỉ dựng lại khi cổng đã có.
            if (_lastGates != null) RebuildRimWall(_lastGates);
        }

        // Thành bàn lấy từ cùng mặt nạ ô khuyết và danh sách cổng, giữ phần hiển thị khớp vùng đi được.
        void RebuildRimWall(IReadOnlyList<GateData> gates)
        {
            if (_shapedFrame)
            {
                if (Application.isPlaying) Destroy(_shapedFrame);
                else DestroyImmediate(_shapedFrame);
                _shapedFrame = null;
            }
            var wallMat = gateRenderers != null && gateRenderers.Length > 0 && gateRenderers[0]
                ? gateRenderers[0].sharedMaterial
                : null;
            if (!wallMat || !trayRoot) return;

            var contours = BoardShapeMesh.ExtractContours(_width, _height, _blockedMask, BoardSpace.BoardCell);
            if (contours.Count == 0) return;

            var wallMesh = BoardShapeMesh.BuildRimWall(contours, gates, _width, _height, BoardSpace.BoardCell);
            _ownedMeshes.Add(wallMesh);
            _shapedFrame = new GameObject("ShapedFrame", typeof(MeshFilter), typeof(MeshRenderer));
            _shapedFrame.transform.SetParent(trayRoot, false);
            _shapedFrame.transform.localPosition = Vector3.zero;
            _shapedFrame.transform.localRotation = Quaternion.identity;
            _shapedFrame.transform.localScale = Vector3.one;
            _shapedFrame.GetComponent<MeshFilter>().sharedMesh = wallMesh;
            var mr = _shapedFrame.GetComponent<MeshRenderer>();
            mr.sharedMaterial = wallMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (frameArt) frameArt.gameObject.SetActive(false);
            UpdateCellWallShadows(gates);
        }

        /// <summary>Gán mặt nạ bóng đổ lòng khay cho từng ô sát tường hoặc ô khuyết; chỗ cổng thấp giảm nhẹ độ đậm bóng.</summary>
        void UpdateCellWallShadows(IReadOnlyList<GateData> gates)
        {
            if (cellRenderers == null || cellRenderers.Length == 0) return;
            _cellShadowProperties ??= new MaterialPropertyBlock();

            bool IsWallAt(int x, int y) =>
                x < 0 || x >= _width || y < 0 || y >= _height || (_blockedMask != null && _blockedMask[x, y]);

            bool HasGateAt(GateSide side, int index)
            {
                if (gates == null) return false;
                for (int i = 0; i < gates.Count; i++)
                {
                    var g = gates[i];
                    if (g.side == side && index >= g.start && index < g.start + g.len) return true;
                }
                return false;
            }

            for (int x = 0; x < _width; x++)
            {
                for (int y = 0; y < _height; y++)
                {
                    int idx = x * _height + y;
                    if (idx >= cellRenderers.Length || !cellRenderers[idx]) continue;
                    if (_blockedMask != null && _blockedMask[x, y]) continue;

                    float top = IsWallAt(x, y - 1) ? (y == 0 && HasGateAt(GateSide.Top, x) ? GateShadowWeight : 1f) : 0f;
                    float left = IsWallAt(x - 1, y) ? (x == 0 && HasGateAt(GateSide.Left, y) ? GateShadowWeight : 1f) : 0f;
                    float right = IsWallAt(x + 1, y) ? (x == _width - 1 && HasGateAt(GateSide.Right, y) ? GateShadowWeight : 1f) : 0f;
                    float bottom = IsWallAt(x, y + 1) ? (y == _height - 1 && HasGateAt(GateSide.Bottom, x) ? GateShadowWeight : 1f) : 0f;

                    _cellShadowProperties.SetVector(WallShadowId, new Vector4(top, left, right, bottom));
                    cellRenderers[idx].SetPropertyBlock(_cellShadowProperties);
                }
            }
        }

        void ResizePanel(MeshFilter layer, float dx, float dz)
        {
            var mesh = Instantiate(layer.sharedMesh);
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                if (Mathf.Abs(v.x) > 0.001f) v.x += Mathf.Sign(v.x) * dx * 0.5f;
                if (Mathf.Abs(v.z) > 0.001f) v.z += Mathf.Sign(v.z) * dz * 0.5f;
                vertices[i] = v;
            }
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            layer.sharedMesh = mesh;
            _ownedMeshes.Add(mesh);
        }

        void OnDestroy()
        {
            foreach (var mesh in _ownedMeshes)
                if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }

        void Cache()
        {
            if (_pos != null) return;
            _pos = new Vector3[rim.Length];
            for (int i = 0; i < rim.Length; i++) _pos[i] = rim[i].transform.localPosition;
        }

        /// <summary>Hiển thị một bệ có ký hiệu cho mỗi cổng và dựng lại thành viền 3D mở đúng khoảng trống cho các cổng.</summary>
        /// <param name="lockSettings">Hình ảnh cổng khóa; null thì cổng khóa hiện như cổng thường.</param>
        public void ApplyGates(IReadOnlyList<GateData> gates, ColorPalette palette, GateLockSettings lockSettings = null)
        {
            Cache();
            _lastGates = gates;
            foreach (var shown in _shownGates)
                if (shown.Lock) DestroyLock(shown.Lock);
            _shownGates.Clear();
            _lockSettings = lockSettings;
            _litCode = null;
            int sideStart = 0;
            for (int side = 0; side < 4; side++)
            {
                var gs = (GateSide)side;
                int count = IsHorizontal(gs) ? _width : _height;
                for (int i = 0; i < count; i++)
                {
                    int k = sideStart + i;
                    GateData gate = null;
                    int gateIndex = -1;
                    for (int gi = 0; gi < gates.Count; gi++)
                    {
                        var g = gates[gi];
                        if (g.side == gs && i >= g.start && i < g.start + g.len) { gate = g; gateIndex = gi; }
                    }
                    walls[k].SetActive(false);
                    bool head = gate != null && i == gate.start;
                    rim[k].gameObject.SetActive(head);
                    if (!head) continue;

                    int len = Mathf.Clamp(Mathf.Min(gate.len, count - i), 1, gateMeshes.Length);
                    var r = rim[k];
                    r.sharedMesh = gateMeshes[len - 1];
                    r.transform.localPosition = (_pos[k] + _pos[k + len - 1]) / 2;
                    var shown = new ShownGate
                    {
                        Renderer = gateRenderers[k], Code = gate.color, Color = palette.ColorOf(gate.color),
                        Index = gateIndex, Head = r.transform, Locked = gate.Locked && lockSettings != null,
                    };
                    if (shown.Locked && lockSettings.prefab)
                    {
                        shown.Lock = Instantiate(lockSettings.prefab, r.transform.parent);
                        shown.Lock.Show(gate.lockCount, len, gs, r.transform.localPosition, lockSettings);
                    }
                    PaintGate(shown, 0);
                    _shownGates.Add(shown);
                }
                sideStart += count;
            }
            RebuildRimWall(gates);
        }

        static void DestroyLock(GateLock gateLock)
        {
            if (Application.isPlaying) Destroy(gateLock.gameObject); else DestroyImmediate(gateLock.gameObject);
        }

        /// <summary>Tô bệ cổng: màu gốc, pha màu khóa khi còn khóa, chuyển dần về màu gốc khi vừa mở, rồi pha trắng theo <paramref name="light"/>.</summary>
        void PaintGate(ShownGate g, float light)
        {
            var color = g.Color;
            if (g.Locked) color = Color.Lerp(color, _lockSettings.lockedTint, _lockSettings.lockedDim);
            else if (g.UnlockedAt >= 0)
            {
                float t = Mathf.Clamp01((Time.time - g.UnlockedAt) / _lockSettings.colorRestoreDuration);
                var locked = Color.Lerp(g.Color, _lockSettings.lockedTint, _lockSettings.lockedDim);
                color = Color.Lerp(locked, g.Color, Mathf.SmoothStep(0, 1, t));
                light = Mathf.Max(light, _lockSettings.unlockFlash * Mathf.Sin(t * Mathf.PI));
                if (t >= 1) g.UnlockedAt = -1;
            }
            _gateProperties ??= new MaterialPropertyBlock();
            _gateProperties.SetColor(BaseColorId, Color.Lerp(color, Color.white, light));
            g.Renderer.SetPropertyBlock(_gateProperties, 1);
        }

        /// <summary>
        /// Phản ánh số khóa còn lại của cổng thứ <paramref name="gateIndex"/> (theo danh sách cổng của bàn):
        /// còn khóa thì ổ khóa nảy và đổi số, về 0 thì ổ khóa bật mở và bệ cổng chuyển về màu gốc.
        /// </summary>
        public void SetGateLock(int gateIndex, int left)
        {
            foreach (var g in _shownGates)
            {
                if (g.Index != gateIndex || !g.Locked) continue;
                if (left > 0) { if (g.Lock) g.Lock.Tick(left); continue; }
                g.Locked = false;
                g.UnlockedAt = Time.time;
                _restoringColors = true;
                if (g.Lock) { g.Lock.Open(); _openingLocks.Add(g.Lock); }
                g.Lock = null;
                if (_lockSettings.unlockEffect)
                {
                    var fxPos = g.Head.position + g.Head.up * (_lockSettings.doorHeight * BoardSpace.Scale);
                    OneShotEffect.Play(_lockSettings.unlockEffect, g.Head.parent, fxPos, Quaternion.identity, _lockSettings.effectScale * BoardSpace.BoardCell);
                }
            }
        }

        /// <summary>Quay ổ khóa theo camera và chạy chuyển màu bệ cổng vừa mở; view gọi mỗi frame.</summary>
        public void RenderGateLocks(Quaternion viewRotation)
        {
            bool restoring = false;
            foreach (var g in _shownGates)
            {
                if (g.Lock) g.Lock.Face(viewRotation);
                if (!_restoringColors || g.UnlockedAt < 0) continue;
                PaintGate(g, g.Code == _litCode ? _litAmount : 0);
                restoring |= g.UnlockedAt >= 0;
            }
            _restoringColors = restoring;
            for (int i = _openingLocks.Count - 1; i >= 0; i--)
            {
                if (!_openingLocks[i]) { _openingLocks.RemoveAt(i); continue; }
                _openingLocks[i].Face(viewRotation);
            }
        }

        /// <summary>
        /// Làm sáng các cổng mã <paramref name="code"/> theo <paramref name="amount"/> (0..1, pha trắng);
        /// code null hoặc amount 0 trả mọi cổng về màu gốc.
        /// </summary>
        public void SetGateHighlight(string code, float amount)
        {
            if (code == null) amount = 0;
            if (code == _litCode && Mathf.Abs(amount - _litAmount) < 0.004f) return;
            string previous = _litCode;
            _litCode = amount > 0 ? code : null;
            _litAmount = amount;
            foreach (var g in _shownGates)
            {
                if (g.Code != code && g.Code != previous) continue;
                // Cổng còn khóa không nhận khối nên không sáng theo khối đang kéo.
                PaintGate(g, g.Code == _litCode && !g.Locked ? amount : 0);
            }
        }

        /// <summary>Thêm renderer của các cổng mã <paramref name="code"/> vào danh sách.</summary>
        public void CollectGateRenderers(string code, List<Renderer> into)
        {
            foreach (var g in _shownGates)
                if (g.Code == code && !g.Locked) into.Add(g.Renderer);
        }
    }
}
