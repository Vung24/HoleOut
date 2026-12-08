using System;
using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Vành màu A của khối 2 lớp (prefab Mechanics/LayerShell): vành thấp bao quanh chân khối, còn thân khối thật
    /// (màu B, giữ nguyên mesh hố và số) được thu nhỏ quanh tâm hố để nhô lên giữa vành. Số trên hố là của vành;
    /// phá vành thì thân khối trở lại kích thước gốc.
    /// Gắn sẵn 8 mesh vành dựng trước (1×1, 1×2/2×1, 1×3/3×1, 1×4/4×1, 2×2, L, T, Plus), kèm hàm dựng dự phòng cho hình khác.
    /// </summary>
    public sealed class LayerShell : MonoBehaviour
    {
        // Nửa bề rộng thân khối chuẩn trong một ô (đồng bộ với SoftBlockMeshBuilder).
        const float BodyHalfWidth = 0.46f;
        const float BodyBaseInset = 0.5f - BodyHalfWidth;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
        static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        static readonly int FrontColorId = Shader.PropertyToID("_FrontColor");
        static readonly int BaseVertexGreenId = Shader.PropertyToID("_BaseVertexGreen");
        static readonly int GradientHeightId = Shader.PropertyToID("_GradientHeight");
        static readonly int FaceFrameId = Shader.PropertyToID("_FaceFrame");

        [SerializeField] MeshFilter shellFilter;
        [SerializeField] MeshRenderer shellRenderer;

        [Header("Mesh vành dựng sẵn theo hình khối")]
        [SerializeField] Mesh mesh1x1;
        [SerializeField] Mesh mesh1x2;
        [SerializeField] Mesh mesh1x3;
        [SerializeField] Mesh mesh1x4;
        [SerializeField] Mesh mesh2x2;
        [SerializeField] Mesh meshL;
        [SerializeField] Mesh meshT;
        [SerializeField] Mesh meshPlus;

        LayerSettings _settings;
        MaterialPropertyBlock _props;
        Mesh _runtimeMesh;
        Color _outerColor = Color.white;
        Material _outerPictureMaterial;
        Vector2Int _frameSize = Vector2Int.one;
        Transform _solid;
        Vector3 _solidScale, _solidPosition;

        public MeshRenderer Renderer => shellRenderer;

        /// <summary>
        /// Gắn vành màu A quanh thân khối <paramref name="solid"/> và thu nhỏ thân khối quanh tâm hố
        /// (<paramref name="holeWorldPosition"/>) để thân nhô lên giữa vành mà hố vẫn nằm đúng chỗ số.
        /// Prefab phải được tạo cùng cha với thân khối. Mesh vành dựng sẵn lấy tâm hố mặc định của prefab khối;
        /// chỉ dựng mesh lúc chạy khi hình khối chưa có sẵn.
        /// </summary>
        public void Attach(BlockShape shape, Vector2Int frameSize, MeshFilter solid, Vector3 holeWorldPosition,
            IReadOnlyList<Vector2> localCells, Color outerColor, Material outerPictureMaterial, LayerSettings settings)
        {
            _settings = settings ?? new LayerSettings();
            _frameSize = new Vector2Int(Mathf.Max(1, frameSize.x), Mathf.Max(1, frameSize.y));
            var st = solid.transform;
            transform.localPosition = st.localPosition;
            transform.localRotation = st.localRotation;
            transform.localScale = st.localScale;

            var pivot3 = st.InverseTransformPoint(holeWorldPosition);
            var pivot = new Vector2(pivot3.x, pivot3.z);

            if (_runtimeMesh)
            {
                DestroyMesh(_runtimeMesh);
                _runtimeMesh = null;
            }
            var preset = FindPresetMesh(shape, _frameSize);
            if (preset) shellFilter.sharedMesh = preset;
            else if (localCells != null && localCells.Count > 0)
            {
                _runtimeMesh = BuildMesh(localCells, solid.sharedMesh.bounds.max.y, pivot, _settings);
                shellFilter.sharedMesh = _runtimeMesh;
            }

            // Thu nhỏ thân khối theo mặt ngang quanh tâm hố: hố và số giữ nguyên vị trí.
            _solid = st;
            _solidScale = st.localScale;
            _solidPosition = st.localPosition;
            float k = _settings.coreScale;
            st.localScale = new Vector3(_solidScale.x * k, _solidScale.y, _solidScale.z * k);
            var offset = Vector3.Scale(new Vector3(pivot.x, 0f, pivot.y), _solidScale) * (1f - k);
            st.localPosition = _solidPosition + st.localRotation * offset;

            gameObject.SetActive(true);
            SetColor(outerColor, outerPictureMaterial);
        }

        /// <summary>Cập nhật bảng 4 màu vành đồng bộ với shader CubePreview của khối trên bàn.</summary>
        public void SetColor(Color outerColor, Material outerPictureMaterial = null)
        {
            _outerColor = outerColor;
            _outerPictureMaterial = outerPictureMaterial;
            if (!shellRenderer) return;
            if (_props == null) _props = new MaterialPropertyBlock();

            bool hasPictureColors = outerPictureMaterial && outerPictureMaterial.shader.name == "HoleOut/Picture Cell";
            _props.SetColor(ColorId, hasPictureColors ? outerPictureMaterial.GetColor("_BaseColor") : outerColor);
            _props.SetColor(HighlightColorId, hasPictureColors ? outerPictureMaterial.GetColor("_HighlightColor") : Color.Lerp(outerColor, Color.white, 0.4f));
            _props.SetColor(EdgeColorId, hasPictureColors ? outerPictureMaterial.GetColor("_EdgeColor") : outerColor * 0.82f);
            _props.SetColor(FrontColorId, hasPictureColors ? outerPictureMaterial.GetColor("_FrontColor") : outerColor * 0.58f);
            _props.SetFloat(BaseVertexGreenId, 1f);
            float height = shellFilter && shellFilter.sharedMesh ? shellFilter.sharedMesh.bounds.max.y : 0.3f;
            _props.SetFloat(GradientHeightId, Mathf.Max(0.05f, height));
            var forward = Quaternion.Inverse(transform.localRotation) * Vector3.forward;
            _props.SetVector(FaceFrameId, new Vector4(forward.x, forward.z, 2f / _frameSize.x, 2f / _frameSize.y));
            shellRenderer.SetPropertyBlock(_props);
        }

        /// <summary>Phá vành màu A: mảnh vành văng ra, thân khối trở lại kích thước gốc.</summary>
        public void Peel()
        {
            var root = transform.parent ? transform.parent.parent : null;
            if (_settings != null && _settings.peelEffect && root && shellRenderer)
            {
                float cell = root.lossyScale.x;
                OneShotEffect.Play(_settings.peelEffect, root.parent, shellRenderer.bounds.center, root.rotation, cell * _settings.effectScale);
            }
            if (_settings != null && _settings.peelPrefab && root && shellRenderer)
            {
                var burst = Instantiate(_settings.peelPrefab, root.parent);
                burst.transform.SetPositionAndRotation(root.position, root.rotation);
                burst.transform.localScale = root.localScale;
                var bounds = shellRenderer.localBounds;
                bounds.center = root.InverseTransformPoint(transform.TransformPoint(bounds.center));
                burst.Play(_settings, bounds, _outerColor, _outerPictureMaterial);
            }
            // Chỉ khôi phục hình dáng; màu và sức chứa lớp trong đã được simulation cập nhật qua sự kiện bóc lớp.
            if (_solid)
            {
                _solid.localScale = _solidScale;
                _solid.localPosition = _solidPosition;
                _solid = null;
            }
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        /// <summary>Trả về mesh vành dựng sẵn khớp với hình và kích thước (kể cả bản xoay 90° như 2×1 dùng chung 1×2).</summary>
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
        /// <summary>Gắn renderer và đủ 8 mesh vành dựng sẵn khi build prefab trong Editor.</summary>
        public void EditorInit(MeshFilter filter, MeshRenderer renderer,
            Mesh m1x1, Mesh m1x2, Mesh m1x3, Mesh m1x4, Mesh m2x2, Mesh mL, Mesh mT, Mesh mPlus)
        {
            shellFilter = filter;
            shellRenderer = renderer;
            mesh1x1 = m1x1;
            mesh1x2 = m1x2;
            mesh1x3 = m1x3;
            mesh1x4 = m1x4;
            mesh2x2 = m2x2;
            meshL = mL;
            meshT = mT;
            meshPlus = mPlus;
            if (shellFilter && mesh1x1) shellFilter.sharedMesh = mesh1x1;
        }
#endif

        // ───────────── Dựng mesh vành 3D bo tròn ─────────────

        struct Edge { public Vector2 a, b; public Edge(Vector2 a, Vector2 b) { this.a = a; this.b = b; } }

        /// <summary>
        /// Dựng mesh vành thấp màu A: thành ngoài ôm đường bao khối, mép trong ôm sát thân khối đã thu nhỏ
        /// theo <see cref="LayerSettings.coreScale"/> quanh <paramref name="pivot"/> (tâm hố, hệ tọa độ thân khối).
        /// </summary>
        public static Mesh BuildMesh(IReadOnlyList<Vector2> cells, float solidTop, Vector2 pivot, LayerSettings settings = null)
        {
            var s = settings ?? new LayerSettings();
            float k = s.coreScale;
            var contour = BuildContour(cells);
            var inner = new List<Vector2>(contour.Count);
            foreach (var p in contour) inner.Add(pivot + (p - pivot) * k);

            float outerInset = BodyBaseInset - s.outerMargin;
            float shellTop = Mathf.Clamp(solidTop * s.ringHeight, 0.1f, solidTop - 0.04f);
            // Vành hẹp nhất ở cạnh gần tâm hố nhất (tâm hố luôn trong một ô, cách cạnh ít nhất ~0.4 ô).
            float minRing = (1f - k) * 0.4f + s.outerMargin - s.coreGap;
            float shoulderW = Mathf.Clamp(s.shoulderWidth, 0.01f, minRing * 0.75f);
            float shoulderH = Mathf.Min(s.shoulderHeight, shellTop - 0.06f);
            float shoulderStart = shellTop - shoulderH;
            float lipInset = BodyBaseInset * k - s.coreGap;

            const int cornerSteps = 8;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            int ringStride = 0;

            void AddRing(List<Vector2> path, float inset, float radius, float y, float outWeight, float upWeight, Color vertColor)
            {
                var ring = SampleRoundedRing(path, inset, radius, cornerSteps);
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
                    colors.Add(vertColor);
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
            }

            var white = Color.white;
            float r = s.cornerRadius, ri = s.cornerRadius * k;
            // Đáy vát mềm và thành đứng bên ngoài (đồng bộ dáng khối SoftBlockMeshBuilder).
            AddRing(contour, outerInset + 0.025f, r, 0f, 0f, -1f, white);
            AddRing(contour, outerInset + 0.005f, r, 0.025f, 0.7071f, -0.7071f, white);
            AddRing(contour, outerInset, r, 0.05f, 1f, 0f, white);
            AddRing(contour, outerInset, r, shoulderStart, 1f, 0f, white);
            const int outerSteps = 6;
            for (int step = 1; step <= outerSteps; step++)
            {
                float a = step * Mathf.PI * 0.5f / outerSteps;
                AddRing(contour, outerInset + shoulderW * (1f - Mathf.Cos(a)), r,
                    shoulderStart + shoulderH * Mathf.Sin(a), shoulderH * Mathf.Cos(a), shoulderW * Mathf.Sin(a), white);
            }
            // Mặt vành phẳng chạy vào sát chân thân khối đã thu nhỏ.
            AddRing(inner, lipInset, ri, shellTop, 0f, 1f, white);
            // Thành trong tối dần xuống đáy (bị thân khối che gần hết) và đóng kín đáy.
            var seam = new Color(0.55f, 0.55f, 0.55f, 0.35f);
            AddRing(inner, lipInset, ri, shellTop, -1f, 0f, seam);
            AddRing(inner, lipInset, ri, 0f, -1f, 0f, seam);
            AddRing(inner, lipInset, ri, 0f, 0f, -1f, seam);
            AddRing(contour, outerInset + 0.025f, r, 0f, 0f, -1f, white);

            var mesh = new Mesh { name = "LayerShellMesh" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Mảnh vỡ vành (hình hộp vát gọn, dùng cho prefab LayerPeel).</summary>
        public static Mesh BuildPeelShardMesh()
        {
            // Khối lập phương hơi dẹt như mảnh vỏ nhựa dày.
            var v = new[]
            {
                new Vector3(-0.5f, -0.28f, -0.5f), new Vector3(0.5f, -0.28f, -0.5f),
                new Vector3(0.5f, -0.28f, 0.5f), new Vector3(-0.5f, -0.28f, 0.5f),
                new Vector3(-0.42f, 0.28f, -0.42f), new Vector3(0.42f, 0.28f, -0.42f),
                new Vector3(0.42f, 0.28f, 0.42f), new Vector3(-0.42f, 0.28f, 0.42f),
            };
            int[][] faces =
            {
                new[] { 4, 7, 6, 5 }, // Top
                new[] { 0, 1, 2, 3 }, // Bottom
                new[] { 0, 4, 5, 1 }, // Front (-Z)
                new[] { 2, 6, 7, 3 }, // Back (+Z)
                new[] { 3, 7, 4, 0 }, // Left (-X)
                new[] { 1, 5, 6, 2 }, // Right (+X)
            };
            var verts = new List<Vector3>(24);
            var norms = new List<Vector3>(24);
            var cols = new List<Color>(24);
            var tris = new List<int>(36);
            foreach (var f in faces)
            {
                int i = verts.Count;
                var a = v[f[0]]; var b = v[f[1]]; var c = v[f[2]]; var d = v[f[3]];
                var n = Vector3.Cross(b - a, c - a).normalized;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                for (int q = 0; q < 4; q++) { norms.Add(n); cols.Add(Color.white); }
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            var mesh = new Mesh { name = "LayerPeelShard" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        internal static List<Vector2> BuildContour(IReadOnlyList<Vector2> cells)
        {
            var edges = new List<Edge>();
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                bool Has(Vector2 offset)
                {
                    for (int k = 0; k < cells.Count; k++)
                        if ((cells[k] - c - offset).sqrMagnitude < 0.001f) return true;
                    return false;
                }
                if (!Has(Vector2.down)) edges.Add(new Edge(c + new Vector2(-0.5f, -0.5f), c + new Vector2(0.5f, -0.5f)));
                if (!Has(Vector2.right)) edges.Add(new Edge(c + new Vector2(0.5f, -0.5f), c + new Vector2(0.5f, 0.5f)));
                if (!Has(Vector2.up)) edges.Add(new Edge(c + new Vector2(0.5f, 0.5f), c + new Vector2(-0.5f, 0.5f)));
                if (!Has(Vector2.left)) edges.Add(new Edge(c + new Vector2(-0.5f, 0.5f), c + new Vector2(-0.5f, -0.5f)));
            }
            if (edges.Count == 0) throw new InvalidOperationException("Khối 2 lớp không có dữ liệu ô.");
            var result = new List<Vector2>();
            var edge = edges[0]; edges.RemoveAt(0); result.Add(edge.a);
            while (edges.Count > 0)
            {
                result.Add(edge.b);
                int next = edges.FindIndex(e => (e.a - edge.b).sqrMagnitude < 0.001f);
                if (next < 0) throw new InvalidOperationException("Đường bao khối 2 lớp không liên tục.");
                edge = edges[next]; edges.RemoveAt(next);
            }
            for (int i = result.Count - 1; i >= 0; i--)
            {
                var a = result[(i + result.Count - 1) % result.Count];
                var b = result[i]; var c = result[(i + 1) % result.Count];
                if (Vector2.Dot((b - a).normalized, (c - b).normalized) > 0.999f) result.RemoveAt(i);
            }
            return result;
        }

        internal static List<Vector2> SampleRoundedRing(List<Vector2> contour, float inset, float radius, int cornerSteps)
        {
            int n = contour.Count;
            var offsetCorners = new Vector2[n];
            var incomingDirs = new Vector2[n];
            var outgoingDirs = new Vector2[n];
            var isConvex = new bool[n];

            for (int i = 0; i < n; i++)
            {
                var corner = contour[i];
                var incoming = (corner - contour[(i + n - 1) % n]).normalized;
                var outgoing = (contour[(i + 1) % n] - corner).normalized;
                incomingDirs[i] = incoming;
                outgoingDirs[i] = outgoing;
                isConvex[i] = incoming.x * outgoing.y - incoming.y * outgoing.x > 0f;
                offsetCorners[i] = corner + new Vector2(-incoming.y - outgoing.y, incoming.x + outgoing.x) * inset;
            }

            var radii = new float[n];
            for (int i = 0; i < n; i++)
                radii[i] = isConvex[i]
                    ? Mathf.Max(0.05f, radius - inset * 0.45f)
                    : Mathf.Max(0.06f, radius + inset * 0.25f);

            // Kẹp bán kính để không bao giờ tự cắt trên cạnh ngắn.
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float edgeLen = Vector2.Distance(offsetCorners[i], offsetCorners[j]);
                float sum = radii[i] + radii[j];
                float maxSum = Mathf.Max(0.01f, edgeLen * 0.92f);
                if (sum > maxSum && sum > 1e-5f)
                {
                    float scale = maxSum / sum;
                    radii[i] *= scale;
                    radii[j] *= scale;
                }
            }

            var result = new List<Vector2>(n * (cornerSteps + 1));
            for (int i = 0; i < n; i++)
            {
                var corner = offsetCorners[i];
                var start = corner - incomingDirs[i] * radii[i];
                var end = corner + outgoingDirs[i] * radii[i];
                for (int step = 0; step <= cornerSteps; step++)
                {
                    float t = (float)step / cornerSteps;
                    result.Add((1f - t) * (1f - t) * start + 2f * t * (1f - t) * corner + t * t * end);
                }
            }
            return result;
        }
    }
}
