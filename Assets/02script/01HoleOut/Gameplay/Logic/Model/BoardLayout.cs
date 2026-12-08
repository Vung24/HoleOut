using System;

namespace HoleOut.Core
{
    public struct Vec2
    {
        public double X, Z;
        public Vec2(double x, double z) { X = x; Z = z; }
        public static double Distance(Vec2 a, Vec2 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    }

    /// <summary>
    /// Vị trí thế giới dùng để tính quãng chạy của nhân vật. View có thể cung cấp bản riêng
    /// nếu dùng đơn vị khác; mô phỏng chỉ cần khoảng cách.
    /// </summary>
    public interface IBoardLayout
    {
        Vec2 CellToWorld(int col, double visualRow);
        Vec2 DockSlot(int slot, int slotCount);
        /// <summary>Hai góc khung tranh của màn, cùng hệ toạ độ với <see cref="CellToWorld"/>; Z lớn là mép sát khay chờ.</summary>
        (Vec2 min, Vec2 max) FrameBounds();
    }

    /// <summary>
    /// Bố cục mặc định: ô tranh cố định ở mọi màn để nhân vật và hố giữ cùng tỉ lệ.
    /// Khung tranh ôm sát đúng số cột × số hàng hiện của tranh (tối đa <see cref="FrameColumns"/> × <see cref="FrameRows"/>);
    /// mép dưới tranh luôn nằm ở <see cref="GridBottomZ"/>, sát khay chờ.
    /// </summary>
    public sealed class DefaultBoardLayout : IBoardLayout
    {
        /// <summary>Cạnh ô tranh (đơn vị thế giới), cố định mọi màn để nhân vật và hố giữ cùng tỉ lệ.</summary>
        public const double FixedCell = 0.3;
        /// <summary>Số ô tối đa mỗi chiều; khung ôm theo đúng cỡ tranh nên tranh to thì khung to.</summary>
        public const int FrameColumns = 40;
        public const int FrameRows = 40;
        public const double GridBottomZ = -1.1;
        public const double DockZ = -0.3;

        /// <summary>
        /// Hệ số giãn khoảng cách hàng tranh (theo Z) để bù góc camera nhìn chéo, giúp ô hiện vuông trên màn hình.
        /// Bên hiển thị đặt trước khi tạo màn; 1 là không giãn.
        /// </summary>
        public static double RowStretch { get; set; } = 1;

        public readonly double Cell;
        readonly int _cols, _visibleRows;
        readonly double _centerZ;

        public DefaultBoardLayout(int columns, int visibleRows, double pictureScale = 1)
        {
            _cols = columns;
            _visibleRows = visibleRows;
            Cell = FixedCell * pictureScale;
            _centerZ = GridBottomZ - visibleRows * Cell * RowStretch / 2;
        }

        public Vec2 CellToWorld(int col, double visualRow) =>
            new Vec2((col - (_cols - 1) / 2.0) * Cell, _centerZ + (visualRow - (_visibleRows - 1) / 2.0) * Cell * RowStretch);

        public (Vec2 min, Vec2 max) FrameBounds() =>
            (new Vec2(-_cols * Cell / 2, GridBottomZ - _visibleRows * Cell * RowStretch),
             new Vec2(_cols * Cell / 2, GridBottomZ));

        /// <summary>Khung lớn nhất cho phép (<see cref="FrameColumns"/> × <see cref="FrameRows"/> ô).</summary>
        public static (Vec2 min, Vec2 max) MaxFrameBounds() =>
            (new Vec2(-FrameColumns * FixedCell / 2, GridBottomZ - FrameRows * FixedCell * RowStretch),
             new Vec2(FrameColumns * FixedCell / 2, GridBottomZ));

        public Vec2 DockSlot(int slot, int slotCount)
        {
            double spacing = slotCount <= 4 ? 1.7 : slotCount == 5 ? 1.48 : 1.26;
            return new Vec2((slot - (slotCount - 1) / 2.0) * spacing, DockZ);
        }
    }
}
