using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Mảnh sprite ghép thân khối trên bàn; thứ tự trùng với <see cref="VisualsSO.ColorVisual.blockParts"/>.</summary>
    public enum BoardBlockPart
    {
        ConvexUpLeft, LinearXUp, ConvexUpRight,
        LinearYLeft, Close, LinearYRight,
        ConvexDownLeft, LinearXDown, ConvexDownRight,
        ConcaveUpLeft, ConcaveUpRight, ConcaveDownLeft, ConcaveDownRight,
        ShadowDownLeft, ShadowX, ShadowDownRight,
    }

    /// <summary>
    /// Hiển thị màu, sức chứa và trạng thái kéo trên prefab khối của bàn.
    /// </summary>
    public class BoardBlockRig : MonoBehaviour
    {
        const float LightBodyLuminance = 0.8f;
        // Khối đang kéo vẽ trên mọi khối khác và hơi phóng to.
        const int SelectedSortingOffset = 100;
        const float SelectedScale = 1.06f;

        public Vector2Int size = Vector2Int.one;
        [Tooltip("Gốc chứa toàn bộ hình của khối; phóng to quanh tâm khi đang kéo.")]
        public Transform visual;
        [SerializeField] Transform holeRoot;
        public SpriteRenderer[] parts;
        public BoardBlockPart[] kinds;
        public TMP_Text label;
        [Tooltip("Thành ngoài và mặt vành hố; tô theo màu khối.")]
        public Renderer[] rimRenderers;
        [Tooltip("Thành trong và đáy hố; tô theo màu khối với độ tối từ mesh.")]
        public Renderer[] interiorRenderers;
        [Range(0f, 1f), Tooltip("Tỉ lệ pha trắng vào màu vành hố.")]
        public float rimLighten = 0.35f;

        public MeshFilter solid;
        [SerializeField] MeshRenderer solidRenderer;
        [SerializeField] Renderer[] selectionRenderers;
        [SerializeField, Tooltip("Tâm miệng hố trong hệ tọa độ của Visual.")]
        Vector3 holeCenter;
        [SerializeField, Min(0.01f)] float labelDiameter;
        [SerializeField, Min(0f), Tooltip("Kênh xanh lá của màu thân trong mesh bo góc, dùng để lấy sắc độ. Đặt 0 cho material dùng màu mặt riêng.")]
        float baseVertexGreen;
        const float RoundedRimRise = 0.035f;
        static readonly int SelectGlowId = Shader.PropertyToID("_SelectGlow");
        MaterialPropertyBlock _solidColor;
        MaterialPropertyBlock _holeColor;
        float _selectGlow;
        Vector3 _solidBasePosition;
        Vector3 _solidBaseScale = Vector3.one;
        bool _hasSolidBase;

        [Header("Hình khối dùng khi tạo mẫu trong Editor")]
        [Min(0.08f)] public float bodyHeight = 0.25f;
        [Range(0.01f, 0.08f)] public float bevelWidth = 0.045f;
        [Tooltip("Lệch tâm hố so với tâm khối, theo trục X và Z.")]
        public Vector2 holeOffset = new Vector2(0, -0.04f);
        [Tooltip("Cỡ hố trên khối một ô.")]
        [Range(0.5f, 1f)] public float holeScale = 0.88f;
        [Tooltip("Cỡ hố tăng thêm theo mỗi ô của cạnh ngắn (khối 2×2 có hố lớn hơn).")]
        [Range(0f, 1f)] public float holeGrowthPerCell = 0.6f;

        [Header("Mặt khối")]
        [Tooltip("Khoảng từ mép mặt trên vào viền tấm lõm.")]
        [Range(0f, 0.15f)] public float panelInset = 0.05f;
        [Range(0.005f, 0.04f)] public float lineWidth = 0.016f;
        [Tooltip("Độ sáng viền tấm lõm và rãnh giữa các ô so với mặt khối.")]
        [Range(0.5f, 1f)] public float lineShade = 0.84f;

        public const float HoleOpeningRadius = 0.255f;
        public const float HoleRimHeight = 0.11f;
        public const float HoleRimRadius = 0.34f;

        public Vector3 HoleWorldPosition => visual.TransformPoint(holeCenter);
        public Vector3 SolidBaseLocalPosition { get { CacheSolidBase(); return _solidBasePosition; } }
        public Vector3 SolidBaseLocalScale { get { CacheSolidBase(); return _solidBaseScale; } }
        public Quaternion SolidLocalRotation => solid ? solid.transform.localRotation : Quaternion.identity;
        public float SolidFlatTop => solid && solid.sharedMesh ? solid.sharedMesh.bounds.max.y - (baseVertexGreen > 0 ? RoundedRimRise : 0f) : 0.39f;
        public Color ShownColor => _shownLook != null ? _shownLook.color : Color.white;

        void CacheSolidBase()
        {
            if (_hasSolidBase || !solid) return;
            _hasSolidBase = true;
            _solidBasePosition = solid.transform.localPosition;
            _solidBaseScale = solid.transform.localScale;
        }

        // Giới hạn vùng chữ theo miệng hố của khối một ô để giữ kích thước nhất quán.
        const float LabelFitDiameter = 0.4f;
        // Chiều cao chữ số theo đường kính vùng chữ; mọi số dùng cùng một cỡ.
        const float LabelHeightRatio = 0.53f;
        // Số mẫu dài nhất thường gặp: cỡ chung chọn sao cho số ba chữ số vẫn vừa miệng hố.
        const string LabelSizeSample = "888";

        Bounds MeasureLabel()
        {
            label.ForceMeshUpdate(ignoreActiveState: true);
            var min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, 0);
            var max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, 0);
            var textInfo = label.textInfo;
            for (int i = 0; i < textInfo.characterCount; i++)
            {
                var character = textInfo.characterInfo[i];
                if (!character.isVisible) continue;
                min = Vector3.Min(min, character.bottomLeft);
                max = Vector3.Max(max, character.topRight);
            }
            return float.IsInfinity(min.x) ? new Bounds() : new Bounds((min + max) * 0.5f, max - min);
        }

        TMP_FontAsset _sampleFont;
        float _sampleFontSize;
        Vector2 _sampleSize;

        /// <summary>Kích thước số mẫu với font hiện tại, đo một lần rồi giữ lại.</summary>
        Vector2 SampleLabelSize()
        {
            if (_sampleFont == label.font && _sampleFontSize == label.fontSize) return _sampleSize;
            string text = label.text;
            label.text = LabelSizeSample;
            _sampleSize = MeasureLabel().size;
            label.text = text;
            _sampleFont = label.font;
            _sampleFontSize = label.fontSize;
            return _sampleSize;
        }

        bool UpdateLabelLayout()
        {
            var sample = SampleLabelSize();
            var bounds = MeasureLabel();
            float width = bounds.size.x, height = bounds.size.y;
            if (width <= 0 || height <= 0 || sample.x <= 0 || sample.y <= 0) return false;
            float diameter = labelDiameter > 0 ? Mathf.Min(labelDiameter, LabelFitDiameter) : LabelFitDiameter;
            // Một cỡ chung cho mọi số, lấy theo số mẫu ba chữ số; chỉ số dài hơn mẫu mới thu nhỏ đều cho vừa hố.
            float scale = Mathf.Min(diameter * LabelHeightRatio / sample.y, diameter / sample.magnitude);
            scale = Mathf.Min(scale, diameter / Mathf.Sqrt(width * width + height * height)) * _labelBoost;
            // Đặt chữ ngay dưới miệng hố để vành không che số khi nhìn nghiêng.
            var labelTransform = label.transform;
            var labelScale = new Vector3(scale, scale, scale);
            labelTransform.localScale = labelScale;
            _labelOffset = Vector3.Scale(bounds.center, labelScale);
            labelTransform.localPosition = holeCenter - labelTransform.localRotation * _labelOffset;
            return true;
        }

        Vector3 _labelOffset;

        /// <summary>Xoay số song song mặt phẳng camera (quanh tâm miệng hố) để chữ không méo theo độ nghiêng của bàn và khối.</summary>
        public void FaceLabel(Quaternion viewRotation)
        {
            if (!label || !label.enabled) return;
            var labelTransform = label.transform;
            labelTransform.rotation = viewRotation;
            labelTransform.localPosition = holeCenter - labelTransform.localRotation * _labelOffset;
        }

#if UNITY_EDITOR
        const int HoleSegments = 64;
        const float BodyHalfWidth = 0.46f;
        const float CornerRadius = 0.10f;
        const float PanelCornerOffset = 0.17f;
        const float LineLift = 0.003f;
        const float LabelClearance = 0.025f;

        /// <summary>Tạo mesh cho một prefab mới trong Editor.</summary>
        public void BuildSolidGeometry(Transform hole, Material material)
        {
            holeRoot = hole;
            var boxes = GetComponents<BoxCollider>();
            // Tâm collider ở cạnh ngoài có thể lệch 0,02 ô so với tâm ô lưới.
            var cells = new List<Vector3>();
            foreach (var box in boxes)
                cells.Add(new Vector3(Mathf.Round(box.center.x * 2) * 0.5f, 0, Mathf.Round(box.center.z * 2) * 0.5f));
            Vector3 min = cells[0], max = cells[0];
            foreach (var cell in cells) { min = Vector3.Min(min, cell); max = Vector3.Max(max, cell); }
            int columns = Mathf.RoundToInt(max.x - min.x) + 1, rows = Mathf.RoundToInt(max.z - min.z) + 1;
            bool rectangular = cells.Count == columns * rows;

            // Khối chữ nhật: một hố ở tâm, lớn dần theo cạnh ngắn. Hình khác giữ hố trong ô trên cùng bên trái.
            Vector3 holeCenter;
            float scale = holeScale;
            if (rectangular)
            {
                holeCenter = (min + max) * 0.5f;
                scale *= 1 + (Mathf.Min(columns, rows) - 1) * holeGrowthPerCell;
            }
            else
            {
                holeCenter = cells[0];
                foreach (var cell in cells)
                    if (cell.z > holeCenter.z + 0.1f || (Mathf.Abs(cell.z - holeCenter.z) < 0.1f && cell.x < holeCenter.x)) holeCenter = cell;
            }
            holeCenter += new Vector3(holeOffset.x, bodyHeight, holeOffset.y);
            hole.localPosition = holeCenter + Vector3.up * 0.05f;
            hole.localScale = Vector3.one * scale;
            float cutRadius = HoleOpeningRadius * scale + 0.0014f;
            this.holeCenter = hole.localPosition + Vector3.up * (HoleRimHeight * hole.localScale.y - 0.01f);
            labelDiameter = 2 * (HoleOpeningRadius * hole.localScale.x - LabelClearance);
            label.color = Color.white;
            label.rectTransform.sizeDelta = new Vector2(0.72f, 0.4f);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontSize = 3.2f;
            UpdateLabelLayout();

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var colors = new List<Color>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float shade)
            {
                int i = vertices.Count;
                vertices.AddRange(new[] { a, b, c, d });
                for (int k = 0; k < 4; k++) colors.Add(new Color(shade, shade, shade, 1));
                triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            bool HasCell(Vector3 position)
            {
                foreach (var other in cells)
                    if (Mathf.Abs(other.x - position.x) < 0.1f && Mathf.Abs(other.z - position.z) < 0.1f) return true;
                return false;
            }
            // Dựng một mảnh thân: thành đứng, mặt vát và mặt trên (khoét hố nếu tâm hố nằm trong mảnh).
            void Piece(Vector3 origin, float halfX, float halfZ, bool left, bool right, bool down, bool up)
            {
                float x0 = left ? -0.5f : -halfX, x1 = right ? 0.5f : halfX;
                float z0 = down ? -0.5f : -halfZ, z1 = up ? 0.5f : halfZ;
                var lower = new List<Vector3>();
                var upper = new List<Vector3>();
                // Các góc nối ô giữ vuông; chỉ bo góc ngoài của toàn bộ hình.
                for (int corner = 0; corner < 4; corner++)
                {
                    bool positiveX = corner == 0 || corner == 3;
                    bool positiveZ = corner < 2;
                    bool exposedX = positiveX ? !right : !left;
                    bool exposedZ = positiveZ ? !up : !down;
                    float radius = exposedX && exposedZ ? CornerRadius : 0;
                    float cx = positiveX ? x1 - radius : x0 + radius;
                    float cz = positiveZ ? z1 - radius : z0 + radius;
                    float insetX = exposedX ? bevelWidth : 0, insetZ = exposedZ ? bevelWidth : 0;
                    for (int step = 0; step <= 5; step++)
                    {
                        float angle = (corner * 90 + step * 18) * Mathf.Deg2Rad;
                        var p = new Vector3(cx + Mathf.Cos(angle) * radius, 0, cz + Mathf.Sin(angle) * radius);
                        lower.Add(origin + p);
                        var q = radius > 0
                            ? new Vector3(cx + Mathf.Cos(angle) * (radius - bevelWidth), bodyHeight, cz + Mathf.Sin(angle) * (radius - bevelWidth))
                            : new Vector3(p.x + (positiveX ? -insetX : insetX), bodyHeight, p.z + (positiveZ ? -insetZ : insetZ));
                        upper.Add(origin + q);
                    }
                }
                bool hasHole = holeCenter.x > origin.x + x0 && holeCenter.x < origin.x + x1
                    && holeCenter.z > origin.z + z0 && holeCenter.z < origin.z + z1;
                var topCenter = hasHole ? holeCenter : origin + Vector3.up * bodyHeight;
                for (int i = 0; i < lower.Count; i++)
                {
                    int j = (i + 1) % lower.Count;
                    var a = lower[i]; var b = lower[j];
                    bool internalEdge = (left && Mathf.Abs(a.x - origin.x - x0) < 0.001f && Mathf.Abs(b.x - origin.x - x0) < 0.001f)
                        || (right && Mathf.Abs(a.x - origin.x - x1) < 0.001f && Mathf.Abs(b.x - origin.x - x1) < 0.001f)
                        || (down && Mathf.Abs(a.z - origin.z - z0) < 0.001f && Mathf.Abs(b.z - origin.z - z0) < 0.001f)
                        || (up && Mathf.Abs(a.z - origin.z - z1) < 0.001f && Mathf.Abs(b.z - origin.z - z1) < 0.001f);
                    if (!internalEdge)
                    {
                        var shoulderA = a + Vector3.up * (bodyHeight - bevelWidth);
                        var shoulderB = b + Vector3.up * (bodyHeight - bevelWidth);
                        Quad(a, b, shoulderB, shoulderA, 0.58f);
                        Quad(shoulderA, shoulderB, upper[j], upper[i], 0.82f);
                    }
                    if (hasHole)
                    {
                        var start = upper[i] - topCenter;
                        var end = upper[j] - topCenter;
                        float angle = Mathf.Atan2(start.x * end.z - start.z * end.x, Vector3.Dot(start, end));
                        int steps = Mathf.Max(1, Mathf.CeilToInt(angle / (Mathf.PI * 2 / HoleSegments)));
                        for (int step = 0; step < steps; step++)
                        {
                            var outerA = Vector3.Lerp(upper[i], upper[j], (float)step / steps);
                            var outerB = Vector3.Lerp(upper[i], upper[j], (float)(step + 1) / steps);
                            var innerA = topCenter + (outerA - topCenter).normalized * cutRadius;
                            var innerB = topCenter + (outerB - topCenter).normalized * cutRadius;
                            Quad(outerA, outerB, innerB, innerA, 1);
                        }
                    }
                    else Quad(upper[i], upper[j], topCenter, topCenter, 1);
                }
            }

            if (rectangular)
            {
                // Cả khối là một mảnh liền để mặt trên không bị chia cắt quanh hố.
                var center = (min + max) * 0.5f;
                float halfX = (max.x - min.x) * 0.5f + BodyHalfWidth, halfZ = (max.z - min.z) * 0.5f + BodyHalfWidth;
                Piece(center, halfX, halfZ, false, false, false, false);
                AddPanelLines(center, halfX, halfZ, columns, rows, min, HoleRimRadius * scale);
            }
            else
                foreach (var cell in cells)
                    Piece(cell, BodyHalfWidth, BodyHalfWidth, HasCell(cell + Vector3.left), HasCell(cell + Vector3.right),
                        HasCell(cell + Vector3.back), HasCell(cell + Vector3.forward));
            foreach (var box in boxes)
            {
                box.center = new Vector3(box.center.x, bodyHeight * 0.5f, box.center.z);
                box.size = new Vector3(box.size.x, bodyHeight, box.size.z);
            }

            // Viền tấm lõm chạy sát mép mặt trên; rãnh mảnh giữa các ô dừng trước vành hố.
            void AddPanelLines(Vector3 center, float halfX, float halfZ, int cols, int rowCount, Vector3 firstCell, float rimRadius)
            {
                float y = bodyHeight + LineLift;
                float outerRadius = PanelCornerOffset - bevelWidth - panelInset;
                if (outerRadius > lineWidth)
                {
                    var outer = RoundRect(center, halfX, halfZ, outerRadius, y);
                    var inner = RoundRect(center, halfX, halfZ, outerRadius - lineWidth, y);
                    for (int i = 0; i < outer.Count; i++)
                    {
                        int j = (i + 1) % outer.Count;
                        Quad(outer[i], outer[j], inner[j], inner[i], lineShade);
                    }
                }
                float reachX = halfX - bevelWidth - panelInset - lineWidth, reachZ = halfZ - bevelWidth - panelInset - lineWidth;
                float clearance = rimRadius + 0.03f;
                for (int c = 1; c < cols; c++)
                {
                    float x = firstCell.x + c - 0.5f;
                    Groove(new Vector3(x, y, center.z - reachZ), new Vector3(x, y, center.z + reachZ), clearance);
                }
                for (int r = 1; r < rowCount; r++)
                {
                    float z = firstCell.z + r - 0.5f;
                    Groove(new Vector3(center.x - reachX, y, z), new Vector3(center.x + reachX, y, z), clearance);
                }
            }
            List<Vector3> RoundRect(Vector3 center, float halfX, float halfZ, float radius, float y)
            {
                var points = new List<Vector3>();
                for (int corner = 0; corner < 4; corner++)
                {
                    float cx = center.x + (corner == 0 || corner == 3 ? halfX - PanelCornerOffset : PanelCornerOffset - halfX);
                    float cz = center.z + (corner < 2 ? halfZ - PanelCornerOffset : PanelCornerOffset - halfZ);
                    for (int step = 0; step <= 5; step++)
                    {
                        float angle = (corner * 90 + step * 18) * Mathf.Deg2Rad;
                        points.Add(new Vector3(cx + Mathf.Cos(angle) * radius, y, cz + Mathf.Sin(angle) * radius));
                    }
                }
                return points;
            }
            void Groove(Vector3 from, Vector3 to, float clearance)
            {
                // Cắt đoạn thẳng quanh hình tròn vành hố.
                var direction = (to - from).normalized;
                float length = Vector3.Distance(from, to);
                var toHole = new Vector3(holeCenter.x - from.x, 0, holeCenter.z - from.z);
                float along = Vector3.Dot(toHole, direction);
                float side = (toHole - direction * along).magnitude;
                if (side >= clearance) { Line(from, to); return; }
                float gap = Mathf.Sqrt(clearance * clearance - side * side);
                if (along - gap > 0) Line(from, from + direction * Mathf.Min(along - gap, length));
                if (along + gap < length) Line(from + direction * Mathf.Max(along + gap, 0), to);
            }
            void Line(Vector3 from, Vector3 to)
            {
                var direction = (to - from).normalized;
                var normal = new Vector3(direction.z, 0, -direction.x) * (lineWidth * 0.5f);
                Quad(from - normal, from + normal, to + normal, to - normal, lineShade);
            }
            var go = new GameObject("SolidBody", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(visual, false);
            solid = go.GetComponent<MeshFilter>();
            solidRenderer = go.GetComponent<MeshRenderer>();
            solidRenderer.sharedMaterial = material;
            var mesh = new Mesh { name = name + "BodyMesh" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            solid.sharedMesh = mesh;
            foreach (var part in parts) part.enabled = false;
            selectionRenderers = GetComponentsInChildren<Renderer>(true);
        }
#endif

        void SetSolidColor(Color color, Material pictureMaterial = null)
        {
            if (_solidColor == null) _solidColor = new MaterialPropertyBlock();
            bool hasPictureColors = pictureMaterial && pictureMaterial.shader.name == "HoleOut/Picture Cell";
            if (hasPictureColors) solidRenderer.sharedMaterial = pictureMaterial;
            _solidColor.SetFloat("_BlockSurface", hasPictureColors ? 1 : 0);
            _solidColor.SetColor("_Color", hasPictureColors ? pictureMaterial.GetColor("_BaseColor") : color);
            _solidColor.SetColor("_HighlightColor", hasPictureColors ? pictureMaterial.GetColor("_HighlightColor") : Color.Lerp(color, Color.white, 0.4f));
            _solidColor.SetColor("_EdgeColor", hasPictureColors ? pictureMaterial.GetColor("_EdgeColor") : color * 0.82f);
            _solidColor.SetColor("_FrontColor", hasPictureColors ? pictureMaterial.GetColor("_FrontColor") : color * 0.58f);
            if (baseVertexGreen > 0)
            {
                _solidColor.SetFloat("_BaseVertexGreen", baseVertexGreen);
                _solidColor.SetFloat("_GradientHeight", solid.sharedMesh.bounds.max.y - RoundedRimRise);
                var forward = Quaternion.Inverse(solid.transform.localRotation) * Vector3.forward;
                _solidColor.SetVector("_FaceFrame", new Vector4(forward.x, forward.z, 2f / size.x, 2f / size.y));
            }
            if (_selectGlow > 0f) _solidColor.SetFloat(SelectGlowId, _selectGlow);
            solidRenderer.SetPropertyBlock(_solidColor);
        }

        /// <summary>Độ sáng nổi lên trên thân khối (0..1) khi đang được chọn/kéo.</summary>
        public void SetSelectGlow(float amount)
        {
            amount = Mathf.Clamp01(amount);
            if (!solidRenderer) return;
            if (amount == _selectGlow || (amount > 0f && amount < 1f && Mathf.Abs(amount - _selectGlow) < 0.004f)) return;
            _selectGlow = amount;
            if (_solidColor == null)
            {
                _solidColor = new MaterialPropertyBlock();
                solidRenderer.GetPropertyBlock(_solidColor);
            }
            _solidColor.SetFloat(SelectGlowId, _selectGlow);
            solidRenderer.SetPropertyBlock(_solidColor);
        }

        static readonly int[] FaceColorIds =
        {
            Shader.PropertyToID("_Color"), Shader.PropertyToID("_HighlightColor"),
            Shader.PropertyToID("_EdgeColor"), Shader.PropertyToID("_FrontColor")
        };

        /// <summary>Chép 4 màu mặt khối đang hiển thị (trên, vát, cạnh, trước) sang <paramref name="into"/>.</summary>
        public bool CopyFaceColors(MaterialPropertyBlock into)
        {
            if (_solidColor == null) return false;
            foreach (int id in FaceColorIds) into.SetColor(id, _solidColor.GetColor(id));
            return true;
        }

        static readonly int ClipPlaneId = Shader.PropertyToID("_ClipPlane");
        MaterialPropertyBlock _clipBlock;
        Renderer[] _clipRenderers;

        /// <summary>
        /// Ẩn phần thân nằm phía trước mặt phẳng (thế giới) qua <paramref name="point"/> với pháp tuyến <paramref name="normal"/>:
        /// dùng khi khối đi qua cổng. Số trên khối được ẩn luôn.
        /// </summary>
        public void SetClipPlane(Vector3 point, Vector3 normal)
        {
            if (label) label.enabled = false;
            _clipRenderers ??= GetComponentsInChildren<Renderer>(false);
            _clipBlock ??= new MaterialPropertyBlock();
            var plane = new Vector4(normal.x, normal.y, normal.z, Vector3.Dot(normal, point));
            foreach (var r in _clipRenderers)
            {
                if (!r || r == (Renderer)label?.GetComponent<Renderer>()) continue;
                r.GetPropertyBlock(_clipBlock);
                _clipBlock.SetVector(ClipPlaneId, plane);
                r.SetPropertyBlock(_clipBlock);
            }
        }

        void SetHoleColor(Color color)
        {
            // Khối sáng (trắng, vàng nhạt) dùng vành tối hơn một chút để vẫn tách khỏi mặt khối.
            var rim = color.grayscale >= LightBodyLuminance ? color * 0.82f : Color.Lerp(color, Color.white, rimLighten);
            if (_holeColor == null) _holeColor = new MaterialPropertyBlock();
            ApplyTint(rimRenderers, rim);
            ApplyTint(interiorRenderers, color);

            void ApplyTint(Renderer[] renderers, Color tint)
            {
                if (renderers == null) return;
                tint.a = 1;
                _holeColor.SetColor("_Color", tint);
                foreach (var renderer in renderers)
                    if (renderer) renderer.SetPropertyBlock(_holeColor);
            }
        }

        int[] _baseOrders;
        bool _selected;
        VisualsSO.ColorVisual _shownLook;
        bool _hasShownLabel;
        int _labelIce, _labelCapacity;
        bool _labelMystery;
        int _shownIce;
        IceShell _ice;
        AxisMark _axisMark;
        bool _axisShown;

        Vector3 _visualBase;

        void Awake()
        {
            _visualBase = visual.localPosition;
            CacheSolidBase();
            _baseOrders = new int[selectionRenderers.Length];
            for (int i = 0; i < selectionRenderers.Length; i++) _baseOrders[i] = selectionRenderers[i].sortingOrder;
        }

        public void SetSelected(bool selected)
        {
            if (_selected == selected) return;
            _selected = selected;
            for (int i = 0; i < selectionRenderers.Length; i++)
                selectionRenderers[i].sortingOrder = _baseOrders[i] + (selected ? SelectedSortingOffset : 0);
            visual.localScale = Vector3.one * (selected ? SelectedScale : 1);
        }

        /// <summary>Độ phóng khi nhấc theo tỉ lệ 0 (nằm) → 1 (đang kéo); có thể vượt nhẹ ngoài [0, 1] để nảy.</summary>
        public void SetLiftScale(float amount) => visual.localScale = Vector3.one * (1 + (SelectedScale - 1) * amount);

        /// <summary>Nghiêng thân khối (chỉ phần hiển thị, không đổi vị trí logic).</summary>
        /// <param name="lift">Nhấc thêm phần hình (đơn vị ô) để mép đáy không chìm xuống bàn khi nghiêng.</param>
        public void SetTilt(Quaternion tilt, float lift = 0f)
        {
            visual.localRotation = tilt;
            visual.localPosition = _visualBase + Vector3.up * lift;
        }

        /// <summary>Áp góc xoay bội số 90° quanh trục Y và khung kích thước của khối lúc tạo.</summary>
        public void ApplyOrientation(int quarterTurns, Vector2Int frameSize)
        {
            size = frameSize;
            quarterTurns = ((quarterTurns % 4) + 4) % 4;
            if (quarterTurns == 0) return;
            var q = Quaternion.Euler(0, quarterTurns * 90f, 0);
            if (solid) solid.transform.localRotation = q * solid.transform.localRotation;
            if (holeRoot)
            {
                holeRoot.localPosition = q * holeRoot.localPosition;
                holeRoot.localRotation = q * holeRoot.localRotation;
            }
            holeCenter = q * holeCenter;
            foreach (var box in GetComponents<BoxCollider>())
            {
                box.center = q * box.center;
                if ((quarterTurns & 1) == 1) box.size = new Vector3(box.size.z, box.size.y, box.size.x);
            }
            UpdateLabelLayout();
        }

        /// <summary>Số trên khối: số lớp băng khi còn băng, "?" khi bí ẩn, còn lại là sức chứa.</summary>
        public void SetLook(VisualsSO.ColorVisual look, bool mystery, int capacity, int ice = 0)
        {
            if (look != null && look != _shownLook)
            {
                _shownLook = look;
                SetSolidColor(look.color, look.seated);
                if (holeRoot && holeRoot.gameObject.activeSelf) SetHoleColor(look.color);
            }
            if (_hasShownLabel && ice == _labelIce && mystery == _labelMystery && capacity == _labelCapacity) return;
            label.text = ice > 0 ? ice.ToString() : mystery ? "?" : capacity.ToString();
            if (UpdateLabelLayout())
            {
                _hasShownLabel = true;
                _labelIce = ice;
                _labelMystery = mystery;
                _labelCapacity = capacity;
            }
        }

        /// <summary>
        /// Vỏ băng theo số lớp còn lại: gắn prefab vỏ khi khối có băng, nứt khi giảm, vỡ khi về 0.
        /// Gọi sau <see cref="SetLook"/> để số trên khối đã cập nhật trước nhịp phồng.
        /// </summary>
        public void SetIce(int ice, IceSettings settings)
        {
            if (ice == _shownIce) return;
            int before = _shownIce;
            _shownIce = ice;
            if (ice > 0 && before == 0)
            {
                if (!settings.shellPrefab) return;
                _ice = Instantiate(settings.shellPrefab, transform);
                SetIceCount(settings);
                // Vỏ băng bám theo mặt trên thân khối để cao bằng khối thường.
                var body = solid.sharedMesh.bounds;
                float bodyTop = transform.InverseTransformPoint(solid.transform.TransformPoint(new Vector3(body.center.x, body.max.y, body.center.z))).y;
                _ice.Attach(Cells(), bodyTop, settings, ice, label.transform);
            }
            else if (_ice && ice > 0) _ice.Crack(ice);
            else if (_ice) { _ice.Shatter(); _ice = null; SetIceCount(null); }
        }

        Material _plainLabelMaterial;
        float _labelBoost = 1;

        /// <summary>Số trên băng dùng material và cỡ riêng của băng; <paramref name="settings"/> null trả về số thường.</summary>
        void SetIceCount(IceSettings settings)
        {
            if (settings != null && settings.countMaterial)
            {
                if (!_plainLabelMaterial) _plainLabelMaterial = label.fontSharedMaterial;
                label.fontSharedMaterial = settings.countMaterial;
            }
            else if (_plainLabelMaterial) label.fontSharedMaterial = _plainLabelMaterial;
            _labelBoost = settings != null ? settings.countScale : 1;
            UpdateLabelLayout();
        }

        /// <summary>
        /// Dấu trục của khối một trục: gắn prefab một lần theo trục của khối.
        /// <paramref name="glow"/> 0..1 làm mũi tên sáng hơn khi đang kéo.
        /// </summary>
        public void SetAxis(Core.BlockAxis axis, AxisMarkSettings settings, float glow)
        {
            if (!_axisShown)
            {
                _axisShown = true;
                if (axis != Core.BlockAxis.Free && settings.prefab && solid && solid.sharedMesh)
                {
                    _axisMark = Instantiate(settings.prefab, visual);
                    var cells = new List<Vector2>();
                    foreach (var c in Cells())
                    {
                        var p = visual.InverseTransformPoint(transform.TransformPoint(new Vector3(c.x, 0, c.y)));
                        cells.Add(new Vector2(p.x, p.z));
                    }
                    _axisMark.Attach(axis, cells, SurfaceTop(), new Vector2(holeCenter.x, holeCenter.z), RimRadius(), settings);
                }
            }
            if (_axisMark && _shownLook != null) _axisMark.SetColor(_shownLook.color, glow);
        }

        /// <summary>Khối rời bàn: bỏ dấu trục để thân co quanh miệng hố không kéo méo mũi tên.</summary>
        public void ClearAxisMark()
        {
            if (_axisMark) Destroy(_axisMark.gameObject);
            _axisMark = null;
        }

        /// <summary>Tâm các ô của khối trong hệ tọa độ của <see cref="solid"/>, dùng dự phòng khi hình khối chưa có mesh highlight dựng sẵn.</summary>
        public List<Vector2> LocalSolidCells()
        {
            var cells = new List<Vector2>();
            if (!solid) return cells;
            var st = solid.transform;
            foreach (var box in GetComponents<BoxCollider>())
            {
                var c = new Vector3(Mathf.Round(box.center.x * 2f) * 0.5f, 0f, Mathf.Round(box.center.z * 2f) * 0.5f);
                var local = st.InverseTransformPoint(transform.TransformPoint(c));
                cells.Add(new Vector2(Mathf.Round(local.x * 2f) * 0.5f, Mathf.Round(local.z * 2f) * 0.5f));
            }
            return cells;
        }

        /// <summary>Tâm các ô của khối trong hệ gốc rig, lấy từ BoxCollider (cùng nguồn với BuildSolidGeometry).</summary>
        List<Vector2> Cells()
        {
            var cells = new List<Vector2>();
            foreach (var box in GetComponents<BoxCollider>())
                cells.Add(new Vector2(Mathf.Round(box.center.x * 2) * 0.5f, Mathf.Round(box.center.z * 2) * 0.5f));
            return cells;
        }

        /// <summary>Mặt trên thân khối trong hệ Visual: đỉnh mesh trừ phần vành nhô quanh hố của mesh bo góc.</summary>
        float SurfaceTop()
        {
            var bounds = solid.sharedMesh.bounds;
            float topLocal = bounds.max.y - (baseVertexGreen > 0 ? RoundedRimRise : 0);
            return visual.InverseTransformPoint(solid.transform.TransformPoint(new Vector3(bounds.center.x, topLocal, bounds.center.z))).y;
        }

        /// <summary>Bán kính ngoài của vành hố trong hệ Visual, đo từ renderer vành.</summary>
        float RimRadius()
        {
            float radius = 0;
            float unit = Mathf.Max(1e-4f, visual.lossyScale.x);
            if (rimRenderers != null)
                foreach (var r in rimRenderers)
                    if (r) radius = Mathf.Max(radius, r.bounds.extents.x / unit);
            return radius;
        }
    }
}
