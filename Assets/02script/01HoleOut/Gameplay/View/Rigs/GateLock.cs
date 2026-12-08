using System;
using System.Collections.Generic;
using HoleOut.Core;
using TMPro;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Prefab cổng băng khóa (Mechanics/GateLock): khối băng 3D trắng tuyết – xanh lam có viền băng chảy
    /// bao phủ lối ra cổng, chữ số đếm nổi viền nâu ấm đặt giữa mặt băng, kèm tia tuyết nhấp nháy nhẹ
    /// và hiệu ứng nứt/vỡ băng khi số giảm dần về 0.
    /// Chỉ phản ánh số nhận từ <see cref="BoardRig.SetGateLock"/>; luật mở khóa nằm ở <see cref="BlockBoard.UnlockGatesAfterExit"/>.
    /// </summary>
    public sealed class GateLock : MonoBehaviour
    {
        [SerializeField, Tooltip("Khối băng 3D; mesh dựng theo độ dài cổng lúc chạy.")] MeshFilter door;
        [SerializeField] MeshRenderer doorRenderer;
        [SerializeField, Tooltip("Gốc chữ số đếm, luôn quay theo camera.")] Transform label;
        [SerializeField] TMP_Text count;
        [SerializeField, Tooltip("Hạt tuyết nhấp nháy nhẹ quanh khối băng khi đang đóng băng.")] ParticleSystem ambientFrost;
        [SerializeField, Tooltip("Hạt băng vụn văng nhẹ mỗi lần số giảm một nấc.")] ParticleSystem tickFrost;

        readonly struct DoorMeshKey : IEquatable<DoorMeshKey>
        {
            public readonly int Length;
            readonly int _inset, _thickness, _height, _radius, _bevel;

            public DoorMeshKey(int length, GateLockSettings s)
            {
                Length = length;
                _inset = Mathf.RoundToInt(s.doorInset * 1000f);
                _thickness = Mathf.RoundToInt(s.doorThickness * 1000f);
                _height = Mathf.RoundToInt(s.doorHeight * 1000f);
                _radius = Mathf.RoundToInt(s.doorRadius * 1000f);
                _bevel = Mathf.RoundToInt(s.doorBevel * 1000f);
            }

            public bool Equals(DoorMeshKey other) =>
                Length == other.Length && _inset == other._inset && _thickness == other._thickness
                && _height == other._height && _radius == other._radius && _bevel == other._bevel;

            public override bool Equals(object obj) => obj is DoorMeshKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = Length;
                    h = (h * 397) ^ _inset;
                    h = (h * 397) ^ _thickness;
                    h = (h * 397) ^ _height;
                    h = (h * 397) ^ _radius;
                    h = (h * 397) ^ _bevel;
                    return h;
                }
            }
        }

        static readonly Dictionary<DoorMeshKey, Mesh> DoorMeshes = new Dictionary<DoorMeshKey, Mesh>();
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int GateTintId = Shader.PropertyToID("_GateTint");
        static readonly int DoorTopId = Shader.PropertyToID("_DoorTop");
        static readonly int DoorHalfTId = Shader.PropertyToID("_DoorHalfT");
        static readonly int CrackId = Shader.PropertyToID("_Crack");
        static readonly int CrackReachId = Shader.PropertyToID("_CrackReach");
        static readonly int FlashId = Shader.PropertyToID("_Flash");

        GateLockSettings _settings;
        MaterialPropertyBlock _props;
        Color _gateColor = Color.white;
        float _crackReach = 1.3f;
        Color _countColor = Color.white;
        Vector3 _labelBase, _countBaseScale = Vector3.one;
        int _initialCount = 1;
        float _crack, _crackFrom, _crackTo;
        bool _capturedDefaults;
        float _tickStart = -1f, _openStart = -1f;

        public string CountText => count ? count.text : string.Empty;

        public void EditorInit(MeshFilter doorFilter, MeshRenderer doorMeshRenderer,
            Transform labelRoot, TMP_Text countLabel,
            ParticleSystem ambientFrostFx, ParticleSystem tickFrostFx)
        {
            door = doorFilter;
            doorRenderer = doorMeshRenderer;
            label = labelRoot;
            count = countLabel;
            ambientFrost = ambientFrostFx;
            tickFrost = tickFrostFx;
        }

        /// <param name="localCenter">Tâm cổng trên đường tường, trong hệ của cha.</param>
        /// <param name="length">Độ dài cổng (số ô).</param>
        public void Show(int left, int length, GateSide side, Vector3 localCenter, GateLockSettings settings)
        {
            Show(left, length, side, localCenter, Color.white, settings);
        }

        public void Show(int left, int length, GateSide side, Vector3 localCenter, Color gateColor, GateLockSettings settings)
        {
            _settings = settings;
            CaptureDefaultsOnce();

            transform.localPosition = localCenter;
            transform.localRotation = side == GateSide.Left || side == GateSide.Right ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
            transform.localScale = Vector3.one;

            _gateColor = gateColor;
            _initialCount = Mathf.Max(1, left);
            _crack = _crackFrom = _crackTo = 0f;

            if (door)
            {
                door.sharedMesh = DoorMesh(length, settings);
                door.transform.localScale = Vector3.one;
            }
            PaintDoor(0f, 0f);

            float doorLen = Mathf.Max(0.4f, length * BoardSpace.BoardCell - 2f * settings.doorInset);
            // Vết nứt tỏa từ tâm tới gần hai đầu khối băng.
            _crackReach = doorLen * 0.5f + 0.05f;
            ConfigureFrostZones(doorLen, settings);

            _labelBase = Vector3.up * (settings.doorHeight + settings.labelLift);
            if (label)
            {
                label.localPosition = _labelBase;
                label.localScale = Vector3.one * settings.labelSize;
            }
            if (count) count.color = _countColor;

            _tickStart = -1f;
            _openStart = -1f;
            SetText(left);
        }

        void CaptureDefaultsOnce()
        {
            if (_capturedDefaults) return;
            _capturedDefaults = true;
            if (count)
            {
                _countColor = count.color;
                _countBaseScale = count.transform.localScale;
            }
        }

        void ConfigureFrostZones(float doorLen, GateLockSettings s)
        {
            if (ambientFrost)
            {
                ambientFrost.transform.localPosition = new Vector3(0f, s.doorHeight + 0.03f, 0f);
                var shape = ambientFrost.shape;
                shape.scale = new Vector3(Mathf.Max(0.35f, doorLen - 0.18f), 0.08f, Mathf.Max(0.16f, s.doorThickness * 0.72f));
                var em = ambientFrost.emission;
                em.rateOverTime = Mathf.Clamp(doorLen * 1.45f, 1.6f, 6.5f);
                if (Application.isPlaying) ambientFrost.Play();
            }
            if (tickFrost)
            {
                tickFrost.transform.localPosition = new Vector3(0f, s.doorHeight + 0.02f, 0f);
                var shape = tickFrost.shape;
                shape.scale = new Vector3(Mathf.Max(0.30f, doorLen * 0.75f), 0.06f, Mathf.Max(0.14f, s.doorThickness * 0.6f));
            }
        }

        /// <summary>Một khối vừa rời bàn, cổng băng vẫn đóng: giảm số, nứt thêm và bắn bụi băng.</summary>
        public void Tick(int left) => TickAt(left, Time.time);

        public void TickAt(int left, float now)
        {
            SetText(left);
            _crackFrom = _crack;
            float progress = 1f - Mathf.Clamp01((float)left / _initialCount);
            _crackTo = (_settings != null ? _settings.maxCrack : 0.65f) * progress;
            _tickStart = now;
            if (tickFrost && Application.isPlaying) tickFrost.Play();
        }

        /// <summary>Cổng băng vừa mở: chớp trắng, nứt vỡ và biến mất nhanh để lộ cổng bên dưới.</summary>
        public void Open() => OpenAt(Time.time);

        public void OpenAt(float now)
        {
            if (_openStart >= 0f) return;
            _openStart = now;
            if (ambientFrost) ambientFrost.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void SetText(int left)
        {
            if (!count) return;
            count.text = left > 0 ? left.ToString() : "";
            float digitFit = left >= 10 ? 0.84f : 1f;
            count.transform.localScale = _countBaseScale * digitFit;
        }

        void PaintDoor(float crack, float flash)
        {
            if (!doorRenderer) return;
            _props ??= new MaterialPropertyBlock();
            _props.SetColor(BaseColorId, _gateColor);
            _props.SetFloat(GateTintId, _settings != null ? _settings.gateColorTint : 0f);
            _props.SetFloat(DoorTopId, _settings != null ? _settings.doorHeight : 0.36f);
            _props.SetFloat(DoorHalfTId, _settings != null ? _settings.doorThickness * 0.5f : 0.21f);
            _props.SetFloat(CrackId, crack);
            _props.SetFloat(CrackReachId, _crackReach);
            _props.SetFloat(FlashId, flash);
            doorRenderer.SetPropertyBlock(_props);
        }

        /// <summary>Quay chữ số theo camera và diễn hoạt khối băng; view gọi mỗi frame.</summary>
        public void Face(Quaternion viewRotation) => EvaluateAt(Time.time, viewRotation, destroyOnFinish: true);

        /// <summary>Cập nhật trạng thái diễn hoạt tại mốc thời gian <paramref name="now"/> (dùng chung cho runtime và kiểm thử).</summary>
        public void EvaluateAt(float now, Quaternion viewRotation, bool destroyOnFinish = false)
        {
            if (_settings == null) return;
            Vector3 doorScale = Vector3.one;
            float flash = 0f, countScale = 1f, rise = 0f, alpha = 1f, angle = 0f;

            if (_tickStart >= 0f)
            {
                float t = (now - _tickStart) / Mathf.Max(0.01f, _settings.tickDuration);
                if (t >= 1f)
                {
                    _tickStart = -1f;
                    _crack = _crackTo;
                }
                else
                {
                    // Nảy bật nhanh rồi nhún nhẹ về 1 (tương đồng nhịp chữ số IceDoor).
                    float bounce = t < 0.30f
                        ? Mathf.Sin((t / 0.30f) * Mathf.PI * 0.5f)
                        : Mathf.Cos(((t - 0.30f) / 0.70f) * Mathf.PI * 1.15f) * (1f - t) * 1.25f;
                    countScale = 1f + (_settings.countPunch - 1f) * bounce;
                    float bodyBump = Mathf.Sin(Mathf.Min(1f, t * 2.2f) * Mathf.PI) * (1f - t);
                    float bs = 1f + (_settings.bodyPunch - 1f) * bodyBump;
                    doorScale = new Vector3(bs, 1f + (_settings.bodyPunch - 1f) * 1.4f * bodyBump, bs);
                    _crack = Mathf.Lerp(_crackFrom, _crackTo, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 3f)));
                    flash = 0.55f * (1f - t) * (1f - t);
                    angle = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * _settings.tickShake;
                }
            }

            if (_openStart >= 0f)
            {
                float t = Mathf.Clamp01((now - _openStart) / Mathf.Max(0.01f, _settings.unlockDuration));
                if (t >= 1f)
                {
                    if (destroyOnFinish)
                    {
                        if (Application.isPlaying) Destroy(gameObject);
                        else DestroyImmediate(gameObject);
                    }
                    return;
                }

                // Chớp sáng vỡ băng nhanh: phồng nhẹ ở nhịp đầu rồi tan vụn biến mất để lộ cổng.
                _crack = 1f;
                flash = _settings.unlockFlash * (1f - t * 0.65f);
                float pop = t < 0.32f
                    ? 1f + 0.08f * Mathf.Sin((t / 0.32f) * Mathf.PI)
                    : Mathf.Lerp(1.04f, 0.001f, Mathf.SmoothStep(0f, 1f, (t - 0.32f) / 0.68f));
                doorScale = new Vector3(Mathf.Lerp(1f, 1.06f, Mathf.Min(1f, t * 2.5f)), Mathf.Max(0.001f, pop), Mathf.Max(0.001f, pop));
                countScale = Mathf.Lerp(1f, _settings.unlockPunch, Mathf.Sin(Mathf.Min(1f, t * 2.5f) * Mathf.PI * 0.5f));
                rise = _settings.unlockRise * (1f - (1f - t) * (1f - t));
                alpha = 1f - Mathf.SmoothStep(0.18f, 0.85f, t);
            }

            if (door) door.transform.localScale = doorScale;
            PaintDoor(_crack, flash);

            if (!label) return;
            label.localPosition = _labelBase + Vector3.up * rise;
            label.rotation = viewRotation * Quaternion.Euler(0f, 0f, angle);
            label.localScale = Vector3.one * _settings.labelSize;
            if (count)
            {
                float digitFit = count.text.Length >= 2 ? 0.84f : 1f;
                count.transform.localScale = _countBaseScale * Mathf.Max(0.01f, digitFit * countScale);
                count.color = new Color(_countColor.r, _countColor.g, _countColor.b, _countColor.a * alpha);
            }
        }

        static Mesh DoorMesh(int length, GateLockSettings s)
        {
            var key = new DoorMeshKey(length, s);
            if (DoorMeshes.TryGetValue(key, out var cached) && cached) return cached;
            var mesh = BuildDoorMesh(length * BoardSpace.BoardCell - 2f * s.doorInset, s.doorThickness, s.doorHeight, s.doorRadius, s.doorBevel);
            mesh.name = "GateLockIce" + length;
            DoorMeshes[key] = mesh;
            return mesh;
        }

        /// <summary>
        /// Khối bo góc dài theo trục X, dày theo Z, đáy y = 0: thân thẳng đứng, mép trên vát tròn, mặt trên phẳng.
        /// </summary>
        public static Mesh BuildDoorMesh(float length, float thickness, float height, float radius, float bevel)
        {
            const int CornerSteps = 6, BevelSteps = 5;
            radius = Mathf.Clamp(radius, 0.01f, Mathf.Min(length, thickness) * 0.5f - 0.001f);
            bevel = Mathf.Clamp(bevel, 0.005f, Mathf.Min(radius, height) - 0.001f);
            float hx = length * 0.5f - radius, hz = thickness * 0.5f - radius;

            var ring = new List<(Vector2 center, Vector2 dir)>();
            Vector2[] centers = { new Vector2(hx, hz), new Vector2(-hx, hz), new Vector2(-hx, -hz), new Vector2(hx, -hz) };
            for (int c = 0; c < 4; c++)
                for (int k = 0; k <= CornerSteps; k++)
                {
                    float a = (c + k / (float)CornerSteps) * Mathf.PI * 0.5f;
                    ring.Add((centers[c], new Vector2(Mathf.Cos(a), Mathf.Sin(a))));
                }
            int n = ring.Count;

            var layers = new List<(float inset, float y, float up)> { (0f, 0f, 0f) };
            for (int k = 0; k <= BevelSteps; k++)
            {
                float a = k / (float)BevelSteps * Mathf.PI * 0.5f;
                layers.Add((bevel * (1f - Mathf.Cos(a)), height - bevel + bevel * Mathf.Sin(a), Mathf.Sin(a)));
            }

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (var (inset, y, up) in layers)
                for (int i = 0; i < n; i++)
                {
                    var (center, dir) = ring[i];
                    var p = center + dir * (radius - inset);
                    vertices.Add(new Vector3(p.x, y, p.y));
                    float side = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                    normals.Add(new Vector3(dir.x * side, up, dir.y * side).normalized);
                    uvs.Add(new Vector2(p.x / length + 0.5f, y / height));
                }
            for (int l = 0; l < layers.Count - 1; l++)
                for (int i = 0; i < n; i++)
                {
                    int a = l * n + i, b = l * n + (i + 1) % n, c = a + n, d = b + n;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }

            int top = vertices.Count;
            vertices.Add(new Vector3(0f, height, 0f));
            normals.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 1f));
            int last = (layers.Count - 1) * n;
            for (int i = 0; i < n; i++)
            {
                vertices.Add(vertices[last + i]);
                normals.Add(Vector3.up);
                uvs.Add(uvs[last + i]);
            }
            for (int i = 0; i < n; i++)
            {
                triangles.Add(top);
                triangles.Add(top + 1 + (i + 1) % n);
                triangles.Add(top + 1 + i);
            }

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
