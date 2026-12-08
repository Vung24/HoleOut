using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Đổi tọa độ giữa mô phỏng và Unity. Tọa độ mô phỏng (x, z) đổi sang Unity là (x, y, -z)
    /// để tranh nằm phía xa camera; bàn khối dùng lưới ô riêng với gốc ở góc trên trái.
    /// </summary>
    public static class BoardSpace
    {
        public const float BoardCell = 1.24f;
        public const float BoardStartZ = 1.77f;
        public static int Width { get; private set; } = DragSolver.BoardWidth;
        public static int Height { get; private set; } = DragSolver.BoardHeight;
        public static float BoardCenterZ => BoardStartZ + Height * BoardCell / 2;
        public static float BoardStartX => -Width * BoardCell / 2;
        /// <summary>Hướng nhân vật/ô tranh nhìn về camera.</summary>
        public static readonly Quaternion FaceCamera = Quaternion.Euler(0, 180, 0);

        public static Vector3 ToWorld(Vec2 p, float y = 0) => new Vector3((float)p.X, y, -(float)p.Z);

        /// <summary>Bàn khối dựng nghiêng về phía camera: đổi từ mặt bàn phẳng sang thế giới.</summary>
        static Matrix4x4 _lean = Matrix4x4.identity, _leanInverse = Matrix4x4.identity;
        static float _leanAngle, _cameraPitch;
        public static Quaternion LeanRotation { get; private set; } = Quaternion.identity;
        /// <summary>Hệ số phóng bàn khối (quanh mép trên, phía khay chờ) so với kích thước dựng sẵn; tranh và khay không đổi.</summary>
        public static float Scale { get; private set; } = 1;
        /// <summary>Độ dịch thêm của bàn theo trục Z thế giới để neo sát thanh booster trên màn hình dài.</summary>
        public static float ZOffset { get; private set; }
        /// <summary>
        /// Hệ số giãn trục Z để hình tròn nằm phẳng trên nền vẫn tròn trên màn hình dưới camera nghiêng (1 / sin góc nhìn).
        /// </summary>
        public static float FlatViewStretch => _cameraPitch > 5f ? 1f / Mathf.Sin(_cameraPitch * Mathf.Deg2Rad) : 1f;

        /// <summary>
        /// Xoay bàn khối quanh mép trên (phía khay) để mặt bàn hướng về camera, rồi đẩy theo hướng nhìn
        /// để mép dưới không chìm dưới nền; camera trực giao nên vị trí trên màn hình không đổi.
        /// </summary>
        /// <param name="scale">Phóng to/thu nhỏ bàn khối quanh mép trên so với kích thước dựng sẵn.</param>
        public static void SetLean(float angle, float cameraPitch, float scale = 1)
        {
            _leanAngle = angle;
            _cameraPitch = cameraPitch;
            LeanRotation = Quaternion.Euler(-angle, 0, 0);
            Scale = Mathf.Max(0.1f, scale);
            ZOffset = 0;
            RebuildMatrix();
        }

        public static void SetSize(int width, int height)
        {
            Width = width;
            Height = height;
            RebuildMatrix();
        }

        public static void SetZOffset(float zOffset)
        {
            ZOffset = zOffset;
            RebuildMatrix();
        }

        static void RebuildMatrix()
        {
            var pivot = new Vector3(0, 0, -BoardStartZ);
            float depth = (Height + 1) * BoardCell * Scale;
            var back = Quaternion.Euler(_cameraPitch, 0, 0) * Vector3.back;
            var shift = back.y > 0.01f ? back * (depth * Mathf.Sin(_leanAngle * Mathf.Deg2Rad) / back.y) : Vector3.zero;
            shift.z += ZOffset;
            _lean = Matrix4x4.Translate(pivot + shift) * Matrix4x4.Rotate(LeanRotation) * Matrix4x4.Scale(Vector3.one * Scale) * Matrix4x4.Translate(-pivot);
            _leanInverse = _lean.inverse;
        }

        public static Vector3 BoardToWorld(double vx, double vy, int w, int h, float y = 0) =>
            _lean.MultiplyPoint3x4(new Vector3(BoardStartX + (float)(vx + w / 2.0) * BoardCell, y, -(BoardStartZ + (float)(vy + h / 2.0) * BoardCell)));

        /// <summary>Hệ số giãn chiều sâu (trục Z) của nhóm khay chờ; 1 là không giãn.</summary>
        public static float DockStretch { get; private set; } = 1;
        /// <summary>Vị trí nhóm khay chờ sau khi giãn quanh mép xa, cộng độ dời căn giữa (<see cref="SetDockCentering"/>).</summary>
        public static Vector3 DockPosition => _dockBase + new Vector3(0, 0, -DockCentering);
        static Vector3 _dockBase;
        /// <summary>Độ dời thêm về phía bàn (đơn vị thế giới) để hàng hố nằm giữa nền tranh và bàn; camera đặt lại mỗi lần căn.</summary>
        public static float DockCentering { get; private set; }

        public static void SetDockCentering(float shiftZ) => DockCentering = shiftZ;

        /// <summary>
        /// Khay chờ nằm phẳng trên nền; giãn chiều sâu <paramref name="stretch"/> lần quanh mép xa (phía tranh, Z = <paramref name="farEdgeZ"/>)
        /// để bù góc camera thấp: khay và hố hiện tròn như ở góc nhìn cao hơn, mép sát tranh không đổi, phần dôi ra lấn về phía bàn.
        /// </summary>
        /// <paramref name="shiftZ"/> dời cả khay về phía bàn (đơn vị thế giới) để miệng hố không lấn lên tranh.
        public static void SetDockStretch(float stretch, float farEdgeZ, float shiftZ = 0)
        {
            DockStretch = Mathf.Max(0.1f, stretch);
            _dockBase = new Vector3(0, 0, farEdgeZ * (1 - DockStretch) - shiftZ);
            DockCentering = 0;
        }

        /// <summary>Điểm trên khay chờ (tọa độ mô phỏng, độ cao <paramref name="y"/>) sang thế giới.</summary>
        public static Vector3 DockToWorld(Vec2 p, float y = 0)
        {
            var flat = ToWorld(p, y);
            flat.z *= DockStretch;
            return DockPosition + flat;
        }

        public static Vector2 WorldToBoard(Vector3 world)
        {
            var flat = _leanInverse.MultiplyPoint3x4(world);
            return new Vector2((flat.x - BoardStartX) / BoardCell, (-flat.z - BoardStartZ) / BoardCell);
        }

        /// <summary>Mặt phẳng song song mặt bàn ở độ cao <paramref name="y"/> so với bàn.</summary>
        public static Plane BoardPlane(float y) =>
            new Plane(LeanRotation * Vector3.up, _lean.MultiplyPoint3x4(new Vector3(0, y, 0)));

        /// <summary>Đặt object dựng sẵn theo mặt bàn phẳng sang vị trí bàn đã dựng nghiêng.</summary>
        public static void ApplyLean(Transform t)
        {
            t.SetPositionAndRotation(_lean.MultiplyPoint3x4(t.position), LeanRotation * t.rotation);
            t.localScale *= Scale;
        }

        public static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3 - 2 * x);
        }
    }
}
