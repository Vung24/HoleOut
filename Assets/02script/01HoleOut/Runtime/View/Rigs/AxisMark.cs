using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Hai mũi tên khắc chìm ở hai đầu khối theo trục được phép trượt. Chỉ hiển thị trục của dữ liệu khối;
    /// luật trục nằm ở <see cref="BlockData.MovesAlong"/>. Dựng trong hệ tọa độ của Visual (1 đơn vị = 1 ô).
    /// </summary>
    public sealed class AxisMark : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // Nửa bề rộng thân khối trong một ô (cùng số đo mesh thân khối).
        const float BodyHalfWidth = 0.46f;
        const float SurfaceLift = 0.004f;
        const float RimGap = 0.02f;
        const float MinLength = 0.04f;

        AxisMarkSettings _settings;
        MeshRenderer _renderer;
        MaterialPropertyBlock _props;
        Color _color;
        float _glow = -1;

        /// <param name="cells">Tâm các ô của khối trong hệ Visual (x, z).</param>
        /// <param name="top">Độ cao mặt trên khối trong hệ Visual.</param>
        public static AxisMark Create(Transform visual, IReadOnlyList<Vector2> cells, float top, Vector2 hole, float rimRadius,
            BlockAxis axis, AxisMarkSettings settings)
        {
            if (axis == BlockAxis.Free || cells.Count == 0 || settings == null || !settings.material) return null;
            var go = new GameObject("AxisMark", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(visual, false);
            var mark = go.AddComponent<AxisMark>();
            mark._settings = settings;
            go.GetComponent<MeshFilter>().sharedMesh = BuildMesh(cells, top + SurfaceLift, hole, rimRadius, axis, settings);
            mark._renderer = go.GetComponent<MeshRenderer>();
            mark._renderer.sharedMaterial = settings.material;
            mark._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mark._renderer.receiveShadows = false;
            mark._props = new MaterialPropertyBlock();
            return mark;
        }

        /// <summary>Màu rãnh theo màu khối; <paramref name="glow"/> 0..1 làm mũi tên sáng lên khi đang kéo.</summary>
        public void SetColor(Color blockColor, float glow)
        {
            if (blockColor == _color && Mathf.Approximately(glow, _glow)) return;
            _color = blockColor;
            _glow = glow;
            var c = Color.Lerp(blockColor * _settings.shade, Color.white, _settings.dragGlow * Mathf.Clamp01(glow));
            c.a = 1;
            _props.SetColor(BaseColorId, c);
            _renderer.SetPropertyBlock(_props);
        }

        void OnDestroy()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh) Destroy(mf.sharedMesh);
        }

        static Mesh BuildMesh(IReadOnlyList<Vector2> cells, float y, Vector2 hole, float rimRadius, BlockAxis axis, AxisMarkSettings s)
        {
            bool horizontal = axis == BlockAxis.Horizontal;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (int sign in new[] { -1, 1 })
            {
                // Ô ở đầu khối theo hướng này; nhiều ô cùng đầu thì lấy ô gần tâm hố nhất theo trục vuông góc.
                Vector2 end = cells[0];
                foreach (var c in cells)
                {
                    float a = horizontal ? c.x : c.y, best = horizontal ? end.x : end.y;
                    float side = horizontal ? Mathf.Abs(c.y - hole.y) : Mathf.Abs(c.x - hole.x);
                    float bestSide = horizontal ? Mathf.Abs(end.y - hole.y) : Mathf.Abs(end.x - hole.x);
                    if (a * sign > best * sign + 0.01f || (Mathf.Abs(a - best) < 0.01f && side < bestSide)) end = c;
                }
                var dir = horizontal ? new Vector2(sign, 0) : new Vector2(0, sign);
                var across = new Vector2(-dir.y, dir.x);
                var tip = end + dir * (BodyHalfWidth - s.edgeInset);
                float length = s.length;
                // Đáy mũi tên không lấn vào vành hố.
                var baseCenter = tip - dir * length;
                float clearance = rimRadius + RimGap;
                float toHole = Vector2.Distance(baseCenter, hole);
                if (toHole < clearance) length = Mathf.Max(MinLength, length - (clearance - toHole));
                baseCenter = tip - dir * length;
                var left = baseCenter + across * (s.width * 0.5f);
                var right = baseCenter - across * (s.width * 0.5f);
                int i = vertices.Count;
                vertices.Add(new Vector3(tip.x, y, tip.y));
                vertices.Add(new Vector3(left.x, y, left.y));
                vertices.Add(new Vector3(right.x, y, right.y));
                // Mặt hướng lên: thứ tự theo chiều kim đồng hồ khi nhìn từ trên.
                var cross = Vector3.Cross(vertices[i + 1] - vertices[i], vertices[i + 2] - vertices[i]);
                if (cross.y > 0) { triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2); }
                else { triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 1); }
            }
            var mesh = new Mesh { name = "AxisMarkMesh" };
            mesh.SetVertices(vertices);
            var normals = new List<Vector3>();
            for (int k = 0; k < vertices.Count; k++) normals.Add(Vector3.up);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
