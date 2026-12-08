using System;
using System.Collections.Generic;

namespace HoleOut.Core
{
    public enum GateSide { Top, Bottom, Left, Right }

    public enum PictureDisplayMode { WindowedScroll, FullPicture }
    /// <summary>L: khung 2×2 thiếu ô trên phải. T: khung 3×2, hàng dưới đủ và ô giữa hàng trên. Plus: khung 3×3 hình dấu cộng.</summary>
    public enum BlockShape { Rectangle, L, T, Plus }
    /// <summary>Hướng khối được phép trượt. Horizontal: chỉ trái/phải; Vertical: chỉ lên/xuống.</summary>
    public enum BlockAxis { Free, Horizontal, Vertical }

    /// <summary>Một khối trên bàn. Màu là mã một ký tự trong tranh.</summary>
    [Serializable]
    public class BlockData
    {
        public int id;
        public int gx;
        public int gy;
        public int w = 1;
        public int h = 1;
        public BlockShape shape;
        /// <summary>Số góc vuông xoay theo chiều kim đồng hồ (0..3).</summary>
        public int rotation;
        public string color;
        public int capacity;
        public bool mystery;
        /// <summary>Số khối khác còn phải rời bàn trước khi khối này kéo được. 0 = không đóng băng.</summary>
        public int ice;

        public bool Frozen => ice > 0;

        /// <summary>
        /// Khối 2 lớp: màu và sức chứa của thân bên trong. Vành ngoài dùng <see cref="color"/>/<see cref="capacity"/>;
        /// khi khối qua cổng cùng màu vành, hố của vành lên khay, khối ở lại bàn với màu/sức chứa này. Trống = khối 1 lớp.
        /// </summary>
        public string innerColor;
        public int innerCapacity;

        public bool Layered => !string.IsNullOrEmpty(innerColor) && innerCapacity > 0;

        /// <summary>Cộng thêm vào id khối để ra id hố của vành, tránh trùng id hố của thân khối.</summary>
        public const int LayerHoleIdOffset = 100000;
        public int LayerHoleId => id + LayerHoleIdOffset;

        /// <summary>Phá vành: thân bên trong thành lớp đang dùng. Đây là nơi duy nhất đổi màu/sức chứa khối 2 lớp.</summary>
        public void PeelLayer()
        {
            if (!Layered) return;
            color = innerColor;
            capacity = innerCapacity;
            innerColor = null;
            innerCapacity = 0;
        }

        /// <summary>Khối chỉ trượt theo một trục; cổng ở hai cạnh còn lại không nhận khối. Trục cho phép theo hình: xem <see cref="AllowsAxis"/>.</summary>
        public BlockAxis axis;

        /// <summary>
        /// Trục hình này được khóa: 1×1 và chữ L không khóa trục; chữ T khóa dọc theo thanh đủ ba ô (ngang ở góc 0/2, dọc ở góc 1/3);
        /// khối chữ nhật dài khóa theo chiều dài (nằm ngang → ngang, đứng → dọc); dấu + và khối vuông khóa được cả hai trục.
        /// </summary>
        public bool AllowsAxis(BlockAxis a)
        {
            if (a == BlockAxis.Free) return true;
            if (w == 1 && h == 1) return false;
            switch (shape)
            {
                case BlockShape.L: return false;
                case BlockShape.T: return (rotation & 1) == 1 ? a == BlockAxis.Vertical : a == BlockAxis.Horizontal;
                case BlockShape.Rectangle when w != h: return w > h ? a == BlockAxis.Horizontal : a == BlockAxis.Vertical;
                default: return true;
            }
        }

        public bool CanLockAxis => AllowsAxis(BlockAxis.Horizontal) || AllowsAxis(BlockAxis.Vertical);

        /// <summary>Khối được dịch theo hướng (dx, dy) không. Đây là nơi duy nhất quyết định luật trục.</summary>
        public bool MovesAlong(double dx, double dy) =>
            axis == BlockAxis.Free || (axis == BlockAxis.Horizontal ? dy == 0 : dx == 0);

        /// <summary>Khối thoát được qua cạnh <paramref name="side"/> theo luật trục.</summary>
        public bool CanExitThrough(GateSide side) =>
            side == GateSide.Left || side == GateSide.Right ? axis != BlockAxis.Vertical : axis != BlockAxis.Horizontal;

        public bool ContainsCell(double localX, double localY) =>
            localX >= 0 && localX < w && localY >= 0 && localY < h && ShapeContains((int)localX, (int)localY);

        bool ShapeContains(int x, int y)
        {
            int bx = x, by = y;
            switch (rotation & 3)
            {
                case 1: bx = y; by = w - 1 - x; break;
                case 2: bx = w - 1 - x; by = h - 1 - y; break;
                case 3: bx = h - 1 - y; by = x; break;
            }
            switch (shape)
            {
                case BlockShape.L: return bx < 1 || by >= 1;
                case BlockShape.T: return by == 1 || bx == 1;
                case BlockShape.Plus: return bx == 1 || by == 1;
                default: return true;
            }
        }

        /// <summary>Khung w×h bắt buộc của hình đặc biệt theo góc xoay; Rectangle trả về null.</summary>
        public static (int w, int h)? FrameOf(BlockShape shape, int rotation = 0) => shape switch
        {
            BlockShape.L => (2, 2),
            BlockShape.T => (rotation & 1) == 1 ? (2, 3) : (3, 2),
            BlockShape.Plus => (3, 3),
            _ => ((int, int)?)null,
        };

        public BlockData Copy() => (BlockData)MemberwiseClone();
    }

    /// <summary>Cổng trên biên bàn. start/len đo theo cạnh mà cổng nằm trên.</summary>
    [Serializable]
    public class GateData
    {
        public string color;
        public GateSide side;
        public int start;
        public int len = 1;
        /// <summary>Cổng khóa: số khối còn phải rời bàn (qua bất kỳ cổng nào) trước khi cổng mở. 0 = cổng mở.</summary>
        public int lockCount;

        public bool Locked => lockCount > 0;

        public GateData Copy() => (GateData)MemberwiseClone();
    }

    [Serializable]
    public class WaveData
    {
        public List<BlockData> blocks = new List<BlockData>();
    }

    /// <summary>Dữ liệu đầu vào bất biến của một màn. waves[0] là đợt đầu.</summary>
    [Serializable]
    public class LevelData
    {
        public string levelId;
        public string[] grid;
        public List<PictureCoverData> pictureCovers = new List<PictureCoverData>();
        public PictureDisplayMode displayMode = PictureDisplayMode.WindowedScroll;
        public int visibleRows = 10;
        public float pictureScale = 1f;
        public int dockSlots = Dock.MaxSlotsLimit;
        public const int MaxBoardSide = 8;
        public int boardWidth = DragSolver.BoardWidth;
        public int boardHeight = DragSolver.BoardHeight;
        /// <summary>Các ô đóng vai trò tường/khuyết bên trong khung bàn; khối không đi vào và cổng không mở qua các ô này.</summary>
        public List<GridPoint> blockedCells = new List<GridPoint>();
        public List<WaveData> waves = new List<WaveData>();
        public List<GateData> gates = new List<GateData>();

        public bool IsBlockedCell(int x, int y)
        {
            if (blockedCells == null) return false;
            for (int i = 0; i < blockedCells.Count; i++)
                if (blockedCells[i].x == x && blockedCells[i].y == y) return true;
            return false;
        }

        public int Rows => grid?.Length ?? 0;
        public int Columns => Rows > 0 ? grid[0].Length : 0;

        /// <summary>Số hàng được xét/vẽ: FullPicture luôn bao phủ toàn tranh.</summary>
        public int EffectiveVisibleRows =>
            displayMode == PictureDisplayMode.FullPicture ? Rows : Math.Max(1, Math.Min(visibleRows, Rows));
    }
}
