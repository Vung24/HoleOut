using System.Collections.Generic;

namespace HoleOut.Core
{
    /// <summary>
    /// Kiểm tra dữ liệu màn. Đạt validation chưa chứng minh màn có lời giải;
    /// khả năng giải được kiểm bằng <see cref="SolutionReplayer"/>.
    /// </summary>
    public static class LevelValidator
    {
        public static List<string> Validate(LevelData level)
        {
            var errors = new List<string>();
            if (level.boardWidth < 1 || level.boardWidth > LevelData.MaxBoardSide || level.boardHeight < 1 || level.boardHeight > LevelData.MaxBoardSide)
                errors.Add($"Kích thước bàn cần nằm trong 1..{LevelData.MaxBoardSide} ô mỗi cạnh.");
            if (level.grid == null || level.grid.Length == 0) { errors.Add("Tranh trống."); return errors; }

            int cols = level.grid[0].Length;
            var pixels = new Dictionary<string, int>();
            for (int r = 0; r < level.grid.Length; r++)
            {
                if (level.grid[r].Length != cols) errors.Add($"Hàng {r} dài {level.grid[r].Length}, cần {cols}.");
                foreach (char ch in level.grid[r])
                {
                    if (char.IsWhiteSpace(ch) || ch == '.') { errors.Add($"Hàng {r} có ô trống '{ch}'."); continue; }
                    string k = ch.ToString();
                    pixels[k] = pixels.TryGetValue(k, out var n) ? n + 1 : 1;
                }
            }

            if (level.displayMode == PictureDisplayMode.WindowedScroll && level.visibleRows <= 0)
                errors.Add("visibleRows phải lớn hơn 0.");
            if (level.pictureScale <= 0 || float.IsNaN(level.pictureScale) || float.IsInfinity(level.pictureScale))
                errors.Add("pictureScale phải là số hữu hạn lớn hơn 0.");
            if (cols * level.pictureScale > DefaultBoardLayout.FrameColumns)
                errors.Add($"Tranh rộng {cols} cột, khung tranh chỉ có {DefaultBoardLayout.FrameColumns} cột.");
            if (level.EffectiveVisibleRows * level.pictureScale > DefaultBoardLayout.FrameRows)
                errors.Add($"Tranh hiện {level.EffectiveVisibleRows} hàng, khung tranh chỉ có {DefaultBoardLayout.FrameRows} hàng.");
            if (level.dockSlots < 1 || level.dockSlots > Dock.MaxSlotsLimit)
                errors.Add($"dockSlots {level.dockSlots} ngoài khoảng 1..{Dock.MaxSlotsLimit}.");
            if (level.waves == null || level.waves.Count == 0 || level.waves[0].blocks.Count == 0)
                errors.Add("Không có đợt khối đầu tiên.");

            var blockedSet = new HashSet<(int x, int y)>();
            if (level.blockedCells != null)
            {
                foreach (var p in level.blockedCells)
                {
                    if (p.x < 0 || p.x >= level.boardWidth || p.y < 0 || p.y >= level.boardHeight)
                        errors.Add($"Ô tường ({p.x},{p.y}) nằm ngoài bàn {level.boardWidth}×{level.boardHeight}.");
                    else if (!blockedSet.Add((p.x, p.y)))
                        errors.Add($"Ô tường ({p.x},{p.y}) bị trùng.");
                }
            }

            var capacity = new Dictionary<string, int>();
            var ids = new HashSet<int>();
            for (int wi = 0; wi < (level.waves?.Count ?? 0); wi++)
            {
                var blocks = level.waves[wi].blocks;
                bool hasFreeBlock = blocks.Count == 0;
                for (int i = 0; i < blocks.Count; i++)
                {
                    var b = blocks[i];
                    if (!ids.Add(b.id)) errors.Add($"ID khối {b.id} bị trùng.");
                    if (b.rotation < 0 || b.rotation > 3) errors.Add($"Khối {b.id} có góc xoay {b.rotation} ngoài 0..3.");
                    if (b.ice < 0 || b.ice >= blocks.Count)
                        errors.Add($"Khối {b.id} có {b.ice} lớp băng; đợt {wi + 1} có {blocks.Count} khối nên cần 0..{blocks.Count - 1}.");
                    hasFreeBlock |= b.ice == 0;
                    if (!b.AllowsAxis(b.axis))
                        errors.Add($"Khối {b.id} ({(b.w == 1 && b.h == 1 ? "1×1" : b.shape.ToString())}) không được khóa trục {(b.axis == BlockAxis.Horizontal ? "ngang" : "dọc")}.");
                    if (b.w < 1 || b.h < 1 || b.gx < 0 || b.gy < 0 || b.gx + b.w > level.boardWidth || b.gy + b.h > level.boardHeight)
                        errors.Add($"Khối {b.id} ở ({b.gx},{b.gy}) cỡ {b.w}×{b.h} nằm ngoài bàn.");
                    var frame = BlockData.FrameOf(b.shape, b.rotation);
                    if (frame.HasValue && (b.w != frame.Value.w || b.h != frame.Value.h))
                        errors.Add($"Khối {b.shape} {b.id} cần khung {frame.Value.w}×{frame.Value.h}.");
                    if (b.capacity <= 0) errors.Add($"Khối {b.id} có sức chứa {b.capacity}.");
                    if (string.IsNullOrEmpty(b.color) || !pixels.ContainsKey(b.color)) errors.Add($"Khối {b.id} màu '{b.color}' không có trong tranh.");
                    else capacity[b.color] = (capacity.TryGetValue(b.color, out var c) ? c : 0) + b.capacity;
                    if (b.Layered)
                    {
                        if (b.mystery) errors.Add($"Khối 2 lớp {b.id} không dùng cùng khối bí ẩn.");
                        if (b.innerColor == b.color) errors.Add($"Khối 2 lớp {b.id} có vành và thân cùng màu '{b.color}'.");
                        if (!pixels.ContainsKey(b.innerColor)) errors.Add($"Khối {b.id} thân màu '{b.innerColor}' không có trong tranh.");
                        else capacity[b.innerColor] = (capacity.TryGetValue(b.innerColor, out var ci) ? ci : 0) + b.innerCapacity;
                    }
                    else if (!string.IsNullOrEmpty(b.innerColor) || b.innerCapacity != 0)
                        errors.Add($"Khối {b.id} khai báo thân '{b.innerColor}' sức chứa {b.innerCapacity}: khối 2 lớp cần đủ màu và sức chứa > 0.");

                    if (level.blockedCells != null)
                        foreach (var p in level.blockedCells)
                            if (b.ContainsCell(p.x - b.gx, p.y - b.gy))
                            {
                                errors.Add($"Đợt {wi + 1}: khối {b.id} đè lên ô tường ({p.x},{p.y}).");
                                break;
                            }

                    for (int j = 0; j < i; j++)
                    {
                        var o = blocks[j];
                        if (DragSolver.Overlaps(b, b.gx, b.gy, o))
                            errors.Add($"Đợt {wi + 1}: khối {b.id} chồng khối {o.id}.");
                    }

                    CheckGate(level, b, b.color, errors);
                    if (b.Layered) CheckGate(level, b, b.innerColor, errors);
                }
                if (!hasFreeBlock) errors.Add($"Đợt {wi + 1}: mọi khối đều đóng băng, không khối nào kéo được đầu tiên.");
            }

            foreach (var kv in pixels)
            {
                capacity.TryGetValue(kv.Key, out var cap);
                if (cap != kv.Value) errors.Add($"Màu {kv.Key}: tranh có {kv.Value} nhân vật, tổng sức chứa {cap}.");
            }

            for (int i = 0; i < level.gates.Count; i++)
            {
                var a = level.gates[i];
                for (int j = 0; j < i; j++)
                {
                    var b = level.gates[j];
                    if (a.side == b.side && a.start < b.start + b.len && b.start < a.start + a.len)
                        errors.Add($"Cổng {a.color} và {b.color} trên cạnh {a.side} chồng nhau.");
                }
            }

            int totalBlocks = 0;
            foreach (var w in level.waves) totalBlocks += w.blocks.Count;
            bool hasOpenGate = level.gates.Count == 0;
            foreach (var g in level.gates)
            {
                hasOpenGate |= !g.Locked;
                if (g.lockCount < 0 || g.lockCount >= totalBlocks)
                    errors.Add($"Cổng {g.color} {g.side} {g.start} khóa {g.lockCount}; màn có {totalBlocks} khối nên cần 0..{System.Math.Max(0, totalBlocks - 1)}.");
            }
            if (!hasOpenGate) errors.Add("Mọi cổng đều khóa, không khối nào ra được đầu tiên.");

            foreach (var g in level.gates)
            {
                int limit = g.side == GateSide.Top || g.side == GateSide.Bottom ? level.boardWidth : level.boardHeight;
                if (g.len < 1 || g.start < 0 || g.start + g.len > limit)
                {
                    errors.Add($"Cổng {g.color} {g.side} {g.start}+{g.len} nằm ngoài cạnh.");
                    continue;
                }
                for (int k = g.start; k < g.start + g.len; k++)
                {
                    int ex = g.side == GateSide.Top || g.side == GateSide.Bottom ? k : (g.side == GateSide.Left ? 0 : level.boardWidth - 1);
                    int ey = g.side == GateSide.Left || g.side == GateSide.Right ? k : (g.side == GateSide.Top ? 0 : level.boardHeight - 1);
                    if (blockedSet.Contains((ex, ey)))
                    {
                        errors.Add($"Cổng {g.color} {g.side} {g.start}+{g.len} chạm ô tường ({ex},{ey}).");
                        break;
                    }
                }
            }
            PictureCovers.Validate(level, errors);
            return errors;
        }

        static void CheckGate(LevelData level, BlockData b, string color, List<string> errors)
        {
            bool hasGate = false;
            foreach (var g in level.gates) hasGate |= g.color == color && DragSolver.Fits(b, g) && b.CanExitThrough(g.side);
            if (!hasGate) errors.Add(b.axis == BlockAxis.Free
                ? $"Khối {b.id} ({color} {b.w}×{b.h}) không có cổng cùng màu đủ rộng."
                : $"Khối {b.id} ({color} {b.w}×{b.h}, chỉ {(b.axis == BlockAxis.Horizontal ? "ngang" : "dọc")}) không có cổng cùng màu đủ rộng trên cạnh theo trục của nó.");
        }
    }
}
