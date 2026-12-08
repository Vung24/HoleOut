using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Khay bo góc theo kích thước thật, giữ nguyên bề rộng viền và bán kính góc.</summary>
    public class TrayRig : MonoBehaviour
    {
        public MeshFilter baseLayer, rimLayer, surfaceLayer;
        [Tooltip("Khung PNG 9-slice gắn sẵn trên prefab; chỉ thay đổi kích thước theo khay.")]
        public SpriteRenderer frameArt;
        [Min(0.02f), Tooltip("Bán kính bo góc ngoài của khay; viền dựng theo thành bàn cũng bo theo bán kính này (tối thiểu bằng bề rộng viền).")]
        public float cornerRadius = 0.22f;
        [Min(0.01f)] public float borderWidth = 0.11f;
        [Tooltip("Khi không có frameArt: rimLayer dựng thành viền cùng tiết diện thành bàn, thu vừa dải borderWidth. Đây là tỉ lệ độ cao so với thành bàn.")]
        [Range(0.2f, 1f)] public float wallHeight = 1f;
        [Tooltip("Bỏ cạnh viền phía gần camera (mép dưới) để nhân vật đi thẳng ra khỏi khay; hai đầu viền bo tròn khép lại.")]
        public bool openBottom;
        readonly List<Mesh> _ownedMeshes = new List<Mesh>();
        Vector2 _size;

        /// <summary>Bề dày viền theo trục Z cục bộ (cạnh trên/dưới) ở lần SetBounds gần nhất: phần mép khay bị viền chiếm.</summary>
        public float BorderDepth { get; private set; }

        /// <summary>Tám góc hộp vùng khay đã đặt (theo thế giới), dùng để căn bố cục kể cả khi các lớp hiển thị bị ẩn.</summary>
        public void CollectAreaCorners(List<Vector3> corners)
        {
            for (int i = 0; i < 8; i++)
                corners.Add(transform.TransformPoint(new Vector3((i & 1) == 0 ? -_size.x / 2 : _size.x / 2,
                    (i & 2) == 0 ? -0.095f : 0.035f, (i & 4) == 0 ? -_size.y / 2 : _size.y / 2)));
        }

        public void HideFill()
        {
            if (baseLayer) baseLayer.gameObject.SetActive(false);
            if (surfaceLayer) surfaceLayer.gameObject.SetActive(false);
        }

        public void SetBounds(float minX, float maxX, float minZ, float maxZ)
        {
            transform.localPosition = new Vector3((minX + maxX) / 2, 0, (minZ + maxZ) / 2);
            transform.localScale = Vector3.one;
            ReleaseMeshes();
            float width = Mathf.Max(0.1f, maxX - minX), depth = Mathf.Max(0.1f, maxZ - minZ);
            _size = new Vector2(width, depth);
            float border = Mathf.Min(borderWidth, Mathf.Min(width, depth) * 0.2f);
            float radius = Mathf.Clamp(cornerRadius, border, Mathf.Min(width, depth) / 2);
            Assign(baseLayer, Panel(width, depth, radius, -0.095f, -0.04f, 0.025f, 0));
            if (frameArt) frameArt.size = new Vector2(width, depth);
            float borderZ = border;
            if (!frameArt && rimLayer) borderZ = AssignWall(width, depth, border, radius);
            BorderDepth = borderZ;
            // Mặt khay bo theo mép trong của viền để không lộ khe ở góc.
            float surfaceRadius = Mathf.Max(0.01f, radius - border);
            Assign(surfaceLayer, Panel(width - border * 2, depth - borderZ * 2,
                surfaceRadius, -0.055f, -0.005f, 0.012f, 0));
        }

        /// <summary>
        /// Thành viền dùng chung tiết diện và cách bo góc với thành bàn (<see cref="BoardShapeMesh.BuildRimWall"/>).
        /// Khay nằm phẳng dưới camera nghiêng nên viền được giãn trục Z theo <see cref="BoardSpace.FlatViewStretch"/>:
        /// góc bo hiện tròn và các cạnh viền dày đều trên màn hình như thành bàn dựng nghiêng.
        /// Nhóm cha có thể đã giãn trục Z (khay chờ) nên mesh dựng theo kích thước thật rồi bù lại tỉ lệ.
        /// </summary>
        /// <returns>Bề dày viền theo trục Z cục bộ của khay, để mặt khay khớp mép trong viền.</returns>
        float AssignWall(float width, float depth, float border, float radius)
        {
            var scale = transform.lossyScale;
            float stretch = Mathf.Abs(scale.x) > 1e-4f ? Mathf.Abs(scale.z / scale.x) : 1f;
            if (stretch < 1e-4f) stretch = 1f;
            float view = BoardSpace.FlatViewStretch;
            // Cạnh trên/dưới dày hơn theo thế giới nên giới hạn để viền không vượt nửa chiều sâu khay.
            view = Mathf.Min(view, depth * stretch * 0.4f / border);
            // Thu đều tiết diện thành bàn cho vừa dải viền: mép ngoài trùng mép khay, không lấn sang khay bên cạnh.
            float k = Mathf.Min(1f, border / BoardRig.Margin);
            // Mép khay quy ra lưới ô rất nhỏ để dùng phần chừa khoảng cổng của thành bàn làm chỗ hở mép dưới.
            const float cell = 0.01f;
            int cols = Mathf.Max(2, Mathf.RoundToInt((width - border * 2) / k / cell));
            int rows = Mathf.Max(2, Mathf.RoundToInt((depth * stretch - border * view * 2) / (k * view) / cell));
            float halfW = cols * cell / 2, halfD = rows * cell / 2;
            var points = new List<Vector2>
            {
                new Vector2(-halfW, -halfD), new Vector2(halfW, -halfD),
                new Vector2(halfW, halfD), new Vector2(-halfW, halfD),
            };
            var contour = new BoardShapeMesh.Contour(points, 4 * halfW * halfD);
            var opening = openBottom
                ? new[] { new HoleOut.Core.GateData { side = HoleOut.Core.GateSide.Bottom, start = 0, len = cols } }
                : null;
            // Bán kính góc ngoài = bo tại mép trong + bề dày viền; quy về đơn vị mesh trước khi thu theo k.
            float convexRadius = Mathf.Max(0f, radius - border) / k;
            var mesh = BoardShapeMesh.BuildRimWall(new[] { contour }, opening, cols, rows, cell, "TrayWall", convexRadius);
            Assign(rimLayer, mesh);
            rimLayer.transform.localScale = new Vector3(k, wallHeight, k * view / stretch);
            return border * view / stretch;
        }

        void Assign(MeshFilter target, Mesh mesh)
        {
            _ownedMeshes.Add(mesh);
            if (target) target.sharedMesh = mesh;
        }

        void ReleaseMeshes()
        {
            foreach (var mesh in _ownedMeshes)
                if (mesh) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            _ownedMeshes.Clear();
        }

        void OnDestroy() => ReleaseMeshes();

        /// <summary>Mặt bo góc với cạnh vát; border > 0 tạo viền rỗng.</summary>
        public static Mesh Panel(float width, float depth, float radius, float bottom, float top, float bevel, float border) =>
            Panel(width, depth, new Vector4(radius, radius, radius, radius), bottom, top, bevel, border);

        /// <summary>Như trên nhưng bán kính riêng từng góc theo thứ tự (+x,+z), (-x,+z), (-x,-z), (+x,-z).</summary>
        public static Mesh Panel(float width, float depth, Vector4 radii, float bottom, float top, float bevel, float border)
        {
            const int steps = 8, count = (steps + 1) * 4;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            AddRing(width, depth, 0, bottom);
            AddRing(width, depth, 0, top - bevel);
            AddRing(width - bevel * 2, depth - bevel * 2, bevel, top);
            if (border > 0)
            {
                AddRing(width - border * 2, depth - border * 2, border, top);
                AddRing(width - border * 2, depth - border * 2, border, bottom);
            }
            int rings = vertices.Count / count;
            for (int ring = 0; ring < rings - 1; ring++)
                for (int i = 0; i < count; i++)
                {
                    int a = ring * count + i, b = ring * count + (i + 1) % count;
                    int c = a + count, d = b + count;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            if (border <= 0)
            {
                int center = vertices.Count;
                vertices.Add(new Vector3(0, top, 0));
                for (int i = 0; i < count; i++)
                {
                    triangles.Add(center); triangles.Add(2 * count + (i + 1) % count); triangles.Add(2 * count + i);
                }
            }
            var mesh = new Mesh { name = border > 0 ? "RoundedTrayRim" : "RoundedTrayPanel" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;

            // inset: lượng co vào so với khối ngoài, bán kính góc giảm theo tương ứng.
            void AddRing(float w, float d, float inset, float y)
            {
                for (int corner = 0; corner < 4; corner++)
                {
                    float r = Mathf.Max(0.001f, radii[corner] - inset);
                    float cx = (corner == 0 || corner == 3 ? 1 : -1) * (w / 2 - r);
                    float cz = (corner < 2 ? 1 : -1) * (d / 2 - r);
                    for (int step = 0; step <= steps; step++)
                    {
                        float angle = (corner * 90f + step * 90f / steps) * Mathf.Deg2Rad;
                        vertices.Add(new Vector3(cx + Mathf.Cos(angle) * r, y, cz + Mathf.Sin(angle) * r));
                    }
                }
            }
        }
    }
}
