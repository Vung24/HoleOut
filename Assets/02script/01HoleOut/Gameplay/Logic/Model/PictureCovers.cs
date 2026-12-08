using System;
using System.Collections.Generic;

namespace HoleOut.Core
{
    /// <summary>Vùng nắp tính theo cột/hàng nguồn của grid (gốc trên trái).</summary>
    [Serializable]
    public class PictureCoverData
    {
        public int x, y, width = 4, height = 4;
        public string color;
        public int required = 12;
        public PictureCoverData Copy() => (PictureCoverData)MemberwiseClone();
    }

    /// <summary>Luật nắp dùng chung cho mô phỏng thật và bộ tìm lời giải.</summary>
    public sealed class PictureCovers
    {
        readonly PictureCoverData[] _data;
        readonly int _columns, _rows;
        public readonly bool[] Mask;
        readonly int[] _remaining;
        public int Count => _data.Length;
        public int Remaining(int index) => _remaining[index];

        public PictureCovers(LevelData level)
        {
            _columns = level.Columns;
            _rows = level.Rows;
            _data = level.pictureCovers?.ConvertAll(c => c.Copy()).ToArray() ?? Array.Empty<PictureCoverData>();
            _remaining = new int[Count];
            Mask = Count == 0 ? null : new bool[_columns * _rows];
            for (int i = 0; i < Count; i++)
            {
                _remaining[i] = _data[i].required;
                SetMask(i, true);
            }
        }

        PictureCovers(PictureCovers source)
        {
            _data = source._data;
            _columns = source._columns;
            _rows = source._rows;
            _remaining = (int[])source._remaining.Clone();
            Mask = source.Mask == null ? null : (bool[])source.Mask.Clone();
        }

        public PictureCovers Clone() => Count == 0 ? this : new PictureCovers(this);

        /// <summary>Mỗi nhân vật rời tranh chỉ tính một lần. Các nắp cùng màu cùng nhận tiến độ.</summary>
        public void OnRemoved(string color)
        {
            for (int i = 0; i < Count; i++)
                if (_remaining[i] > 0 && _data[i].color == color && --_remaining[i] == 0)
                    SetMask(i, false);
        }

        void SetMask(int index, bool value)
        {
            var c = _data[index];
            for (int row = c.y; row < c.y + c.height; row++)
                for (int col = c.x; col < c.x + c.width; col++)
                    if (col >= 0 && col < _columns && row >= 0 && row < _rows)
                        Mask[(_rows - 1 - row) * _columns + col] = value;
        }

        /// <summary>Kiểm tra vùng hợp lệ và đủ người mở nắp bên ngoài mọi vùng che.</summary>
        public static void Validate(LevelData level, List<string> errors)
        {
            if (level.pictureCovers == null || level.pictureCovers.Count == 0) return;
            var mask = new HashSet<int>();
            foreach (var c in level.pictureCovers)
            {
                if (c == null || c.width < 1 || c.height < 1 || c.x < 0 || c.y < 0 ||
                    c.x + c.width > level.Columns || c.y + c.height > level.Rows)
                { errors.Add("Nắp màu phải nằm trọn trong tranh và có kích thước dương."); continue; }
                if (string.IsNullOrEmpty(c.color) || c.color.Length != 1 || c.required <= 0)
                    errors.Add("Nắp cần một mã màu và số người mở lớn hơn 0.");
                if (level.displayMode != PictureDisplayMode.FullPicture)
                    errors.Add("Nắp màu hiện dùng cho chế độ hiện trọn tranh.");
                for (int y = c.y; y < c.y + c.height; y++)
                    for (int x = c.x; x < c.x + c.width; x++)
                        if (!mask.Add(y * level.Columns + x)) errors.Add("Các nắp màu không được chồng lên nhau.");
            }
            foreach (var c in level.pictureCovers)
            {
                if (c == null) continue;
                int outside = 0;
                for (int y = 0; y < level.Rows; y++)
                    for (int x = 0; x < level.grid[y].Length; x++)
                        if (!mask.Contains(y * level.Columns + x) && level.grid[y][x].ToString() == c.color) outside++;
                if (outside < c.required) errors.Add("Không đủ người cùng màu ngoài các nắp để mở nắp " + c.color + ".");
            }
        }
    }
}
