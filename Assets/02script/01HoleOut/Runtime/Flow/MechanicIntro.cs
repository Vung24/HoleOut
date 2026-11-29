using System.Collections.Generic;
using HoleOut.Core;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Câu giới thiệu cơ chế khối ở màn đầu tiên của campaign có cơ chế đó (băng, khóa trục, bí ẩn).
    /// Màn sau gặp lại cơ chế cũ thì không nhắc nữa.
    /// </summary>
    public static class MechanicIntro
    {
        const string Ice = "Ice blocks melt as other blocks leave the board!";
        const string Axis = "Blocks with arrows only slide one way!";
        const string Mystery = "Mystery blocks show their color once they can move!";

        /// <summary>Câu giới thiệu cho màn <paramref name="index"/>; null nếu màn không có cơ chế mới.</summary>
        public static string For(IReadOnlyList<LevelSO> levels, int index)
        {
            if (index < 0 || index >= levels.Count || !levels[index]) return null;
            var current = Mechanics(levels[index]);
            if (current == 0) return null;
            for (int i = 0; i < index; i++)
                if (levels[i]) current &= ~Mechanics(levels[i]);
            // Hiếm khi một màn mở hai cơ chế cùng lúc; chỉ nhắc cái đầu theo thứ tự campaign.
            if ((current & 1) != 0) return Ice;
            if ((current & 2) != 0) return Axis;
            if ((current & 4) != 0) return Mystery;
            return null;
        }

        static int Mechanics(LevelSO level)
        {
            int mask = 0;
            if (level.data?.waves == null) return mask;
            foreach (var w in level.data.waves)
                foreach (var b in w.blocks)
                {
                    if (b.Frozen) mask |= 1;
                    if (b.axis != BlockAxis.Free) mask |= 2;
                    if (b.mystery) mask |= 4;
                }
            return mask;
        }
    }
}
