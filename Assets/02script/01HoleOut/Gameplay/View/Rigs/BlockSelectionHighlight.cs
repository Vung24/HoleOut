using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Viền sáng 3D ôm quanh khối đang chọn/kéo (prefab Mechanics/BlockSelectionHighlight).
    /// Dùng một vỏ kín mượt kết hợp shader Cull Front để tạo viền sáng sắc nét + quầng sáng mềm ngoài chu vi
    /// cho đủ 8 hình khối (kể cả 1×4/4×1 và góc lõm L/T/Plus) mà không che mặt khối hay chữ số.
    /// Một màn chỉ cần một bản dùng chung trong BlockView vì mỗi lúc chỉ kéo một khối.
    /// </summary>
    public sealed class BlockSelectionHighlight : MonoBehaviour
    {
        // Nửa bề rộng thân khối chuẩn trong một ô (đồng bộ với SoftBlockMeshBuilder và LayerShell).
        const float BodyHalfWidth = 0.46f;
        const float BodyBaseInset = 0.5f - BodyHalfWidth;

        static readonly SelectionHighlightSettings DefaultSettings = new SelectionHighlightSettings();
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int HaloColorId = Shader.PropertyToID("_HaloColor");
        static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        static readonly int HaloScaleId = Shader.PropertyToID("_HaloScale");
        static readonly int OutlineAlphaId = Shader.PropertyToID("_OutlineAlpha");
        static readonly int HaloAlphaId = Shader.PropertyToID("_HaloAlpha");

        [SerializeField] MeshFilter highlightFilter;
        [SerializeField] MeshRenderer highlightRenderer;

        [Header("Mesh vỏ highlight dựng sẵn theo hình khối")]
        [SerializeField] Mesh mesh1x1;
        [SerializeField] Mesh mesh1x2;
        [SerializeField] Mesh mesh1x3;
        [SerializeField] Mesh mesh1x4;
        [SerializeField] Mesh mesh2x2;
        [SerializeField] Mesh meshL;
        [SerializeField] Mesh meshT;
        [SerializeField] Mesh meshPlus;

        MaterialPropertyBlock _props;
        Mesh _runtimeMesh;
        Transform _poolParent;
        BoardBlockRig _attachedRig;

        public MeshRenderer Renderer => highlightRenderer;

        /// <summary>Gắn gốc lưu tạm để khi khối thoát cổng hoặc hết kéo, highlight trả về gốc mà không bị hủy theo khối.</summary>
        public void Init(Transform poolParent)
        {
            _poolParent = poolParent;
            Hide();
        }

        /// <summary>Gắn viền sáng vào thân hiển thị của khối đang chọn, khớp đúng hình dạng và hướng xoay 90°.</summary>
        public void Attach(BoardBlockRig rig, BlockShape shape, Vector2Int frameSize, SelectionHighlightSettings settings = null)
        {
            if (!rig || !rig.visual || !rig.solid || !highlightFilter)
            {
                Hide();
                return;
            }
            if (_attachedRig != rig)
            {
                _attachedRig = rig;
                transform.SetParent(rig.visual, false);
                transform.localPosition = rig.SolidBaseLocalPosition;
                transform.localRotation = rig.SolidLocalRotation;
                transform.localScale = rig.SolidBaseLocalScale;

                if (_runtimeMesh)
                {
                    DestroyMesh(_runtimeMesh);
                    _runtimeMesh = null;
                }
                var preset = FindPresetMesh(shape, frameSize);
                if (preset) highlightFilter.sharedMesh = preset;
                else
                {
                    var localCells = rig.LocalSolidCells();
                    if (localCells.Count > 0)
                    {
                        var s = settings ?? DefaultSettings;
                        _runtimeMesh = BuildHullMesh(localCells, rig.SolidFlatTop, s.hullMargin);
                        highlightFilter.sharedMesh = _runtimeMesh;
                    }
                }
            }
            else
            {
                transform.localRotation = rig.SolidLocalRotation;
            }
        }

        /// <summary>Cập nhật màu, độ sáng và nhịp thở của viền highlight theo tỉ lệ nhấc (0..1).</summary>
        public void SetState(Color blockColor, float amount, float time, SelectionHighlightSettings settings = null)
        {
            var s = settings ?? DefaultSettings;
            float clamped = Mathf.Clamp01(amount);
            if (!highlightRenderer || clamped <= 0.002f)
            {
                Hide();
                return;
            }
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            float pulse = s.pulseSpeed > 0f && s.pulseAmount > 0f
                ? 1f + Mathf.Sin(time * s.pulseSpeed) * s.pulseAmount
                : 1f;
            float widthScale = 0.72f + 0.28f * clamped;
            if (_props == null) _props = new MaterialPropertyBlock();

            var coreColor = Color.Lerp(blockColor, Color.white, s.coreWhiteMix);
            var haloColor = Color.Lerp(blockColor, Color.white, s.haloWhiteMix);
            coreColor.a = 1f;
            haloColor.a = 1f;

            _props.SetColor(ColorId, coreColor);
            _props.SetColor(HaloColorId, haloColor);
            _props.SetFloat(IntensityId, clamped * Mathf.Clamp01(0.92f + (pulse - 1f) * 0.6f));
            _props.SetFloat(OutlineWidthId, s.outlineWidth * widthScale * pulse);
            _props.SetFloat(HaloScaleId, s.haloScale);
            _props.SetFloat(OutlineAlphaId, s.outlineAlpha);
            _props.SetFloat(HaloAlphaId, s.haloAlpha);
            highlightRenderer.SetPropertyBlock(_props);
        }

        /// <summary>
        /// Ẩn viền sáng và tách khỏi khối để tránh bị hủy hoặc bị cắt ClipPlane khi khối rời bàn;
        /// viền dùng chung được thu hồi để lần kéo sau gắn sang khối khác.
        /// </summary>
        public void Hide()
        {
            _attachedRig = null;
            if (gameObject.activeSelf) gameObject.SetActive(false);
            if (_poolParent && transform.parent != _poolParent)
                transform.SetParent(_poolParent, false);
        }

        /// <summary>Trả về mesh dựng sẵn khớp với hình và kích thước (kể cả bản xoay 90° như 2×1 dùng chung 1×2).</summary>
        public Mesh FindPresetMesh(BlockShape shape, Vector2Int size)
        {
            switch (shape)
            {
                case BlockShape.L: return meshL;
                case BlockShape.T: return meshT;
                case BlockShape.Plus: return meshPlus;
                default:
                    int lo = Mathf.Min(size.x, size.y), hi = Mathf.Max(size.x, size.y);
                    if (lo == 1 && hi == 1) return mesh1x1;
                    if (lo == 1 && hi == 2) return mesh1x2;
                    if (lo == 1 && hi == 3) return mesh1x3;
                    if (lo == 1 && hi == 4) return mesh1x4;
                    if (lo == 2 && hi == 2) return mesh2x2;
                    return null;
            }
        }

        void OnDestroy()
        {
            if (_runtimeMesh) DestroyMesh(_runtimeMesh);
        }

        static void DestroyMesh(Mesh mesh)
        {
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }

#if UNITY_EDITOR
        /// <summary>Gắn renderer và đủ 8 mesh vỏ highlight dựng sẵn khi build prefab trong Editor.</summary>
        public void EditorInit(MeshFilter filter, MeshRenderer renderer,
            Mesh m1x1, Mesh m1x2, Mesh m1x3, Mesh m1x4, Mesh m2x2, Mesh mL, Mesh mT, Mesh mPlus)
        {
            highlightFilter = filter;
            highlightRenderer = renderer;
            mesh1x1 = m1x1;
            mesh1x2 = m1x2;
            mesh1x3 = m1x3;
            mesh1x4 = m1x4;
            mesh2x2 = m2x2;
            meshL = mL;
            meshT = mT;
            meshPlus = mPlus;
            if (highlightFilter && mesh1x1) highlightFilter.sharedMesh = mesh1x1;
        }
#endif

        // ───────────── Dựng mesh vỏ kín mượt cho shader Cull Front ─────────────

        /// <summary>
        /// Dựng vỏ kín có pháp tuyến liên tục bám sát dáng bo tròn của khối (kể cả góc lõm L/T/Plus).
        /// Mọi đỉnh đều chia sẻ giữa các vòng và nắp trên/dưới để khi đẩy dọc pháp tuyến không hở khe ở góc.
        /// </summary>
        public static Mesh BuildHullMesh(IReadOnlyList<Vector2> cells, float solidFlatTop,
            float margin = 0.006f, float cornerRadius = 0.19f, float shoulderWidth = 0.095f, float shoulderHeight = 0.135f)
        {
            var contour = LayerShell.BuildContour(cells);
            float outerInset = BodyBaseInset - margin;
            float top = Mathf.Max(0.14f, solidFlatTop);
            float shoulderH = Mathf.Min(shoulderHeight, top - 0.08f);
            float shoulderStart = top - shoulderH;

            const int cornerSteps = 8;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            int ringStride = 0;
            List<Vector2> bottomRing2D = null;
            List<Vector2> topRing2D = null;
            int bottomStart = 0;
            int topStart = 0;

            List<Vector2> AddRing(float inset, float y, float outWeight, float upWeight)
            {
                var ring = LayerShell.SampleRoundedRing(contour, inset, cornerRadius, cornerSteps);
                int n = ring.Count;
                int first = vertices.Count;
                for (int i = 0; i < n; i++)
                {
                    var p = ring[i];
                    var tangent = ring[(i + 1) % n] - ring[(i + n - 1) % n];
                    if (tangent.sqrMagnitude < 1e-10f) tangent = ring[(i + 1) % n] - p;
                    tangent = tangent.normalized;
                    // Đường bao CCW nhìn từ +Y → pháp tuyến hướng ra ngoài là (t.y, -t.x).
                    var out2 = new Vector2(tangent.y, -tangent.x);
                    var n3 = new Vector3(out2.x * outWeight, upWeight, out2.y * outWeight);
                    if (n3.sqrMagnitude < 1e-8f) n3 = Vector3.up;
                    vertices.Add(new Vector3(p.x, y, p.y));
                    normals.Add(n3.normalized);
                }
                if (ringStride > 0)
                {
                    int prevStart = first - ringStride;
                    for (int i = 0; i < n; i++)
                    {
                        int j = (i + 1) % n;
                        triangles.Add(prevStart + i); triangles.Add(first + i); triangles.Add(first + j);
                        triangles.Add(prevStart + i); triangles.Add(first + j); triangles.Add(prevStart + j);
                    }
                }
                ringStride = n;
                return ring;
            }

            // Vát đáy liền mạch → thành ngoài hơi loe rất nhẹ (0.006) để mặt trái/phải luôn nhận Cull Front dưới camera trực giao → vai cong lên mặt trên.
            bottomStart = vertices.Count;
            bottomRing2D = AddRing(outerInset + 0.022f, 0.01f, 0.25f, -0.97f);
            AddRing(outerInset + 0.005f, 0.035f, 0.78f, -0.62f);
            AddRing(outerInset + 0.006f, 0.06f, 1f, -0.025f);
            AddRing(outerInset, shoulderStart, 1f, 0f);

            const int shoulderSteps = 6;
            for (int step = 1; step <= shoulderSteps; step++)
            {
                float a = step * Mathf.PI * 0.5f / shoulderSteps;
                topStart = vertices.Count;
                topRing2D = AddRing(outerInset + shoulderWidth * (1f - Mathf.Cos(a)),
                    shoulderStart + shoulderH * Mathf.Sin(a),
                    shoulderH * Mathf.Cos(a), shoulderWidth * Mathf.Sin(a));
            }

            // Đóng nắp đáy (-Y) và nắp trên (+Y) dùng chung đỉnh với vòng đầu/cuối để vỏ kín tuyệt đối.
            TriangulateSimpleCcwPolygon(bottomRing2D, bottomStart, flipUpward: false, triangles);
            TriangulateSimpleCcwPolygon(topRing2D, topStart, flipUpward: true, triangles);

            var mesh = new Mesh { name = "BlockHighlightHull" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Chia đa giác đơn CCW (trên mặt phẳng XZ) thành tam giác bằng cắt tai (ear clipping),
        /// xử lý đúng cả hình lõm như L, T và dấu cộng.
        /// flipUpward = true cho pháp tuyến +Y (nắp trên); false cho pháp tuyến -Y (nắp đáy).
        /// </summary>
        static void TriangulateSimpleCcwPolygon(List<Vector2> poly, int vertexOffset, bool flipUpward, List<int> triangles)
        {
            int count = poly.Count;
            if (count < 3) return;
            var remaining = new List<int>(count);
            for (int i = 0; i < count; i++) remaining.Add(i);

            int guard = count * count;
            while (remaining.Count > 3 && guard-- > 0)
            {
                int m = remaining.Count;
                bool clipped = false;
                for (int i = 0; i < m; i++)
                {
                    int prevIdx = remaining[(i + m - 1) % m];
                    int currIdx = remaining[i];
                    int nextIdx = remaining[(i + 1) % m];
                    var a = poly[prevIdx];
                    var b = poly[currIdx];
                    var c = poly[nextIdx];

                    if (Cross2D(b - a, c - b) <= 1e-7f) continue;

                    bool containsAny = false;
                    for (int k = 0; k < m; k++)
                    {
                        int pIdx = remaining[k];
                        if (pIdx == prevIdx || pIdx == currIdx || pIdx == nextIdx) continue;
                        if (PointInTriangle2D(poly[pIdx], a, b, c))
                        {
                            containsAny = true;
                            break;
                        }
                    }
                    if (containsAny) continue;

                    AddCapTriangle(vertexOffset + prevIdx, vertexOffset + currIdx, vertexOffset + nextIdx, flipUpward, triangles);
                    remaining.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped)
                {
                    // Dự phòng khi góc gần thẳng hàng do làm tròn số thực: cắt góc lồi đầu tiên.
                    int pick = 0;
                    float best = float.NegativeInfinity;
                    for (int i = 0; i < m; i++)
                    {
                        var a = poly[remaining[(i + m - 1) % m]];
                        var b = poly[remaining[i]];
                        var c = poly[remaining[(i + 1) % m]];
                        float cross = Cross2D(b - a, c - b);
                        if (cross > best) { best = cross; pick = i; }
                    }
                    AddCapTriangle(
                        vertexOffset + remaining[(pick + m - 1) % m],
                        vertexOffset + remaining[pick],
                        vertexOffset + remaining[(pick + 1) % m],
                        flipUpward, triangles);
                    remaining.RemoveAt(pick);
                }
            }
            if (remaining.Count == 3)
                AddCapTriangle(vertexOffset + remaining[0], vertexOffset + remaining[1], vertexOffset + remaining[2], flipUpward, triangles);
        }

        static void AddCapTriangle(int a, int b, int c, bool flipUpward, List<int> triangles)
        {
            if (flipUpward) { triangles.Add(a); triangles.Add(c); triangles.Add(b); }
            else { triangles.Add(a); triangles.Add(b); triangles.Add(c); }
        }

        static float Cross2D(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        static bool PointInTriangle2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            const float eps = -1e-7f;
            return Cross2D(b - a, p - a) >= eps
                && Cross2D(c - b, p - b) >= eps
                && Cross2D(a - c, p - c) >= eps;
        }
    }
}
