using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Prefab vỏ băng (Mechanics/IceShell) gắn vào khối đóng băng. Chỉ phản ánh số lớp băng do mô phỏng giữ:
    /// <see cref="Attach"/> khi khối có băng, <see cref="Crack"/> khi mất một lớp, <see cref="Shatter"/> khi hết băng.
    /// Mesh dựng theo các ô của khối lúc gắn; material và thông số chỉnh trên prefab và HoleOutVisuals.
    /// </summary>
    public sealed class IceShell : MonoBehaviour
    {
        static readonly int CrackId = Shader.PropertyToID("_Crack");
        static readonly int FlashId = Shader.PropertyToID("_Flash");
        static readonly int CrackReachId = Shader.PropertyToID("_CrackReach");
        static readonly int CrackTopId = Shader.PropertyToID("_CrackTop");
        static readonly int IceBoundsId = Shader.PropertyToID("_IceBounds");
        static readonly int IceRectId = Shader.PropertyToID("_IceRect");

        [SerializeField] MeshRenderer shellRenderer;

        IceSettings _settings;
        MaterialPropertyBlock _props;
        Transform _label;
        Vector3 _labelBase;
        int _initial;
        float _crack, _crackFrom, _crackTo;
        float _animStart = -1;
        Mesh _mesh;

        /// <summary>Phủ vỏ lên khối: <paramref name="cells"/> là tâm các ô trong hệ gốc rig, <paramref name="top"/> là đỉnh vành hố.</summary>
        public void Attach(IReadOnlyList<Vector2> cells, float top, IceSettings settings, int layers, Transform label)
        {
            var center = Vector2.zero;
            foreach (var c in cells) center += c;
            center /= Mathf.Max(1, cells.Count);
            transform.localPosition = new Vector3(center.x, 0, center.y);
            transform.localRotation = Quaternion.identity;
            if (_mesh) Destroy(_mesh);
            _mesh = BuildMesh(cells, center, settings.margin, top + settings.topClearance, settings.cornerRadius, settings.bevelWidth);
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            Begin(settings, layers, label);
        }

        void Begin(IceSettings settings, int layers, Transform label)
        {
            _settings = settings;
            _label = label;
            _initial = Mathf.Max(1, layers);
            _crack = 0;
            _animStart = -1;
            transform.localScale = Vector3.one;
            if (_props == null) _props = new MaterialPropertyBlock();
            gameObject.SetActive(true);
            Apply(0, 0);
        }

        /// <summary>Mất một lớp: chớp sáng, nảy nhẹ, số phồng lên và vết nứt lan thêm.</summary>
        public void Crack(int layersLeft)
        {
            PlayEffect(_settings.crackEffect);
            if (_label && _animStart >= 0) _label.localScale = _labelBase;
            _crackFrom = _crack;
            _crackTo = _settings.maxCrack * (1 - Mathf.Clamp01((float)layersLeft / _initial));
            _animStart = Time.time;
            if (_label) _labelBase = _label.localScale;
        }

        /// <summary>Hết băng: vỏ biến mất, prefab mảnh băng văng ra rồi tự hủy.</summary>
        public void Shatter()
        {
            if (_label && _animStart >= 0) _label.localScale = _labelBase;
            _animStart = -1;
            PlayEffect(_settings.shatterEffect);
            if (_settings.shatterPrefab)
            {
                var root = transform.parent;
                var burst = Instantiate(_settings.shatterPrefab, root.parent);
                burst.transform.SetPositionAndRotation(root.position, root.rotation);
                burst.transform.localScale = root.localScale;
                var bounds = shellRenderer.localBounds;
                bounds.center = root.InverseTransformPoint(transform.TransformPoint(bounds.center));
                burst.Play(_settings, bounds, _crack);
            }
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
        }

        void Update()
        {
            if (_animStart < 0) return;
            float k = (Time.time - _animStart) / _settings.crackDuration;
            if (k >= 1)
            {
                _animStart = -1;
                _crack = _crackTo;
                transform.localScale = Vector3.one;
                if (_label) _label.localScale = _labelBase;
                Apply(_crack, 0);
                return;
            }
            // Phồng nhanh rồi về chậm.
            float punch = Mathf.Sin(Mathf.Min(1, k * 2.2f) * Mathf.PI) * (1 - k);
            _crack = Mathf.Lerp(_crackFrom, _crackTo, Mathf.SmoothStep(0, 1, Mathf.Min(1, k * 3)));
            transform.localScale = Scaled(_settings.shellPunch, punch);
            if (_label) _label.localScale = Vector3.Scale(_labelBase, Scaled(_settings.countPunch, punch));
            Apply(_crack, 1 - k);
        }

        /// <summary>Particle đặt ở tâm vỏ, ngoài rig khối để không bị nảy phồng theo vỏ và sống tiếp khi vỏ biến mất.</summary>
        void PlayEffect(GameObject prefab)
        {
            if (!prefab) return;
            var root = transform.parent;
            float cell = root.lossyScale.x;
            OneShotEffect.Play(prefab, root.parent, shellRenderer.bounds.center, root.rotation, cell * _settings.effectScale);
        }

        static Vector3 Scaled(float peak, float amount)
        {
            float s = 1 + (peak - 1) * amount;
            return new Vector3(s, s, s);
        }

        void Apply(float crack, float flash)
        {
            _props.SetFloat(CrackId, crack);
            _props.SetFloat(FlashId, flash);
            // Vết nứt tỏa từ tâm khối tới gần mép xa nhất, nên khối dài vẫn nứt kín.
            if (_mesh)
            {
                var b = _mesh.bounds;
                _props.SetFloat(CrackReachId, Mathf.Max(b.extents.x, b.extents.z) + 0.05f);
                _props.SetFloat(CrackTopId, b.max.y);
                _props.SetVector(IceBoundsId, new Vector4(b.min.z, b.max.z, b.min.y, b.max.y));
                // Khung mặt trên cho viền sáng bên trong và vệt bóng kính.
                _props.SetVector(IceRectId, new Vector4(b.min.x, b.max.x, b.min.z, b.max.z));
            }
            shellRenderer.SetPropertyBlock(_props);
        }

#if UNITY_EDITOR
        /// <summary>Gắn renderer khi dựng prefab trong Editor.</summary>
        public void EditorInit(MeshRenderer renderer) => shellRenderer = renderer;
#endif

        /// <summary>
        /// Bo góc ngoài, vát mép trên và bỏ mặt tiếp giáp giữa các ô để vỏ băng liền khối.
        /// Tọa độ tính từ <paramref name="origin"/> (tâm khối) để vỏ nảy phồng quanh tâm.
        /// </summary>
        public static Mesh BuildMesh(IReadOnlyList<Vector2> cells, Vector2 origin, float margin, float top,
            float cornerRadius = 0.14f, float bevelWidth = 0.045f)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            bool Has(Vector2 c)
            {
                foreach (var o in cells) if ((o - c).sqrMagnitude < 0.01f) return true;
                return false;
            }
            var shift = new Vector3(origin.x, 0, origin.y);
            void Triangle(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
            {
                var cross = Vector3.Cross(b - a, c - a);
                if (cross.sqrMagnitude < 1e-12f) return;
                int i = vertices.Count;
                vertices.Add(a - shift); vertices.Add(b - shift); vertices.Add(c - shift);
                var normal = cross.normalized;
                normals.Add(normal); normals.Add(normal); normals.Add(normal);
                colors.Add(ca); colors.Add(cb); colors.Add(cc);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float edge, float outerT, float innerT)
            {
                var cOuter = new Color(edge, outerT, 0, 1);
                var cInner = new Color(edge, innerT, 0, 1);
                Triangle(a, b, c, cOuter, cInner, cInner);
                Triangle(a, c, d, cOuter, cInner, cOuter);
            }
            float radius = Mathf.Clamp(cornerRadius, 0.04f, 0.24f);
            float bevel = Mathf.Clamp(bevelWidth, 0.005f, Mathf.Min(radius * 0.8f, top * 0.3f));
            foreach (var cell in cells)
            {
                bool l = Has(cell + Vector2.left), r = Has(cell + Vector2.right);
                bool d = Has(cell + Vector2.down), u = Has(cell + Vector2.up);
                float x0 = cell.x - 0.5f - (l ? 0 : margin), x1 = cell.x + 0.5f + (r ? 0 : margin);
                float z0 = cell.y - 0.5f - (d ? 0 : margin), z1 = cell.y + 0.5f + (u ? 0 : margin);
                var lower = new List<Vector3>();
                var upper = new List<Vector3>();
                for (int corner = 0; corner < 4; corner++)
                {
                    bool px = corner == 0 || corner == 3, pz = corner < 2;
                    bool exposedX = px ? !r : !l, exposedZ = pz ? !u : !d;
                    float cr = exposedX && exposedZ ? radius : 0;
                    float cx = px ? x1 - cr : x0 + cr, cz = pz ? z1 - cr : z0 + cr;
                    int steps = cr > 0 ? 5 : 0;
                    for (int step = 0; step <= steps; step++)
                    {
                        float angle = (corner * 90 + (steps > 0 ? step * 90f / steps : 0)) * Mathf.Deg2Rad;
                        var p = new Vector3(cx + Mathf.Cos(angle) * cr, 0.01f, cz + Mathf.Sin(angle) * cr);
                        lower.Add(p);
                        upper.Add(cr > 0
                            ? new Vector3(cx + Mathf.Cos(angle) * (cr - bevel), top, cz + Mathf.Sin(angle) * (cr - bevel))
                            : new Vector3(p.x + (exposedX ? (px ? -bevel : bevel) : 0), top,
                                p.z + (exposedZ ? (pz ? -bevel : bevel) : 0)));
                    }
                }
                var center = new Vector3(cell.x, top, cell.y);
                for (int i = 0; i < lower.Count; i++)
                {
                    int j = (i + 1) % lower.Count;
                    var a = lower[i]; var b = lower[j];
                    bool internalEdge = (l && Mathf.Abs(a.x - x0) < 0.001f && Mathf.Abs(b.x - x0) < 0.001f)
                        || (r && Mathf.Abs(a.x - x1) < 0.001f && Mathf.Abs(b.x - x1) < 0.001f)
                        || (d && Mathf.Abs(a.z - z0) < 0.001f && Mathf.Abs(b.z - z0) < 0.001f)
                        || (u && Mathf.Abs(a.z - z1) < 0.001f && Mathf.Abs(b.z - z1) < 0.001f);
                    if (!internalEdge)
                    {
                        var shoulderA = new Vector3(a.x, top - bevel, a.z);
                        var shoulderB = new Vector3(b.x, top - bevel, b.z);
                        Quad(a, shoulderA, shoulderB, b, 0.25f, 0f, 1f);
                        Quad(shoulderA, upper[i], upper[j], shoulderB, 1f, 0f, 1f);
                    }
                    var topColor = new Color(0, 0, 0, 1);
                    Triangle(center, upper[j], upper[i], topColor, topColor, topColor);
                }
            }
            var mesh = new Mesh { name = "IceShellMesh" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Mảnh băng: khối tám mặt nhỏ, góc cạnh như đá vụn.</summary>
        public static Mesh BuildShardMesh()
        {
            var v = new[]
            {
                new Vector3(0, 0.6f, 0), new Vector3(0, -0.5f, 0),
                new Vector3(0.5f, 0, 0), new Vector3(-0.45f, 0, 0.1f), new Vector3(0.05f, 0, 0.5f), new Vector3(-0.1f, 0, -0.45f),
            };
            int[] t = { 0, 4, 2, 0, 3, 4, 0, 5, 3, 0, 2, 5, 1, 2, 4, 1, 4, 3, 1, 3, 5, 1, 5, 2 };
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                // Quay mặt ra ngoài để không bị cull ở mặt trước.
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0) (b, c) = (c, b);
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            }
            var mesh = new Mesh { name = "IceShardMesh" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
