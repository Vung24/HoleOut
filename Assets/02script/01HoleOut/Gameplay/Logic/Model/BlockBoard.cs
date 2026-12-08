using System.Collections.Generic;

namespace HoleOut.Core
{
    /// <summary>Bàn khối theo kích thước màn với các đợt khối và cổng màu.</summary>
    public sealed class BlockBoard
    {
        public const int MysteryRevealBlockCount = 7;

        public readonly List<BlockData> Blocks = new List<BlockData>();
        public readonly List<GateData> Gates = new List<GateData>();
        public readonly List<GridPoint> BlockedCells = new List<GridPoint>();
        readonly Queue<List<BlockData>> _pendingWaves = new Queue<List<BlockData>>();

        public int Width { get; }
        public int Height { get; }
        public int WaveTotal { get; }
        public int WaveNumber { get; private set; }
        public int PendingWaves => _pendingWaves.Count;

        /// <summary>Khối của các đợt chưa ra bàn (chỉ đọc), để view dựng sẵn lúc nạp màn.</summary>
        public IEnumerable<BlockData> PendingBlocks
        {
            get
            {
                foreach (var wave in _pendingWaves)
                foreach (var b in wave) yield return b;
            }
        }

        public BlockBoard(LevelData level)
        {
            Width = level.boardWidth;
            Height = level.boardHeight;
            if (level.blockedCells != null) BlockedCells.AddRange(level.blockedCells);
            // Cổng khóa đổi trạng thái trong lúc chơi nên bàn giữ bản sao, dữ liệu màn không đổi.
            foreach (var g in level.gates) Gates.Add(g.Copy());
            for (int i = 0; i < level.waves.Count; i++)
            {
                var list = new List<BlockData>();
                foreach (var b in level.waves[i].blocks) list.Add(b.Copy());
                if (i == 0) Blocks.AddRange(list);
                else _pendingWaves.Enqueue(list);
            }
            WaveTotal = level.waves.Count;
            WaveNumber = 1;
        }

        public BlockData Find(int id)
        {
            for (int i = 0; i < Blocks.Count; i++) if (Blocks[i].id == id) return Blocks[i];
            return null;
        }

        public GateData FindExitGate(BlockData b, GateSide? preferred)
        {
            if (preferred.HasValue) return DragSolver.FindGate(b, b.gx, b.gy, Gates, preferred.Value, Blocks, width: Width, height: Height, blocked: BlockedCells);
            for (int s = 0; s < 4; s++)
            {
                var g = DragSolver.FindGate(b, b.gx, b.gy, Gates, (GateSide)s, Blocks, width: Width, height: Height, blocked: BlockedCells);
                if (g != null) return g;
            }
            return null;
        }

        public void Remove(BlockData b) => Blocks.Remove(b);

        /// <summary>Khi khối cuối đợt rời bàn thì đợt kế tiếp xuất hiện.</summary>
        public bool TrySpawnNextWave()
        {
            if (Blocks.Count > 0 || _pendingWaves.Count == 0) return false;
            Blocks.AddRange(_pendingWaves.Dequeue());
            WaveNumber++;
            return true;
        }

        /// <summary>
        /// Luật băng: mỗi khi một khối rời bàn, mọi khối đóng băng còn lại trên bàn giảm một lớp.
        /// Khối của đợt sau chưa lên bàn nên không bị tính. Ghi id khối vừa giảm vào <paramref name="changed"/> nếu có.
        /// </summary>
        public static void ThawAfterExit(List<BlockData> blocks, List<int> changed = null)
        {
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (!b.Frozen) continue;
                b.ice--;
                changed?.Add(b.id);
            }
        }

        /// <summary>
        /// Luật cổng khóa: mỗi khi một khối rời bàn, mọi cổng còn khóa giảm một nấc; về 0 thì cổng mở.
        /// Bóc vành khối 2 lớp không tính vì khối vẫn ở lại bàn. Ghi chỉ số cổng vừa giảm vào <paramref name="changed"/> nếu có.
        /// </summary>
        public static void UnlockGatesAfterExit(List<GateData> gates, List<int> changed = null)
        {
            for (int i = 0; i < gates.Count; i++)
            {
                var g = gates[i];
                if (!g.Locked) continue;
                g.lockCount--;
                changed?.Add(i);
            }
        }

        /// <summary>Bản sao cổng của màn để mô phỏng việc mở khóa mà không đổi dữ liệu gốc.</summary>
        public static List<GateData> CopyGates(IReadOnlyList<GateData> gates)
        {
            var list = new List<GateData>(gates.Count);
            foreach (var g in gates) list.Add(g.Copy());
            return list;
        }

        /// <summary>
        /// Khối bí ẩn lộ màu khi dịch được ít nhất một ô theo một hướng, hoặc bàn còn tối đa 7 khối.
        /// Ghi id khối vừa lộ vào <paramref name="revealed"/>.
        /// </summary>
        public void RevealMysteries(List<int> revealed)
        {
            for (int i = 0; i < Blocks.Count; i++)
            {
                var b = Blocks[i];
                if (!b.mystery) continue;
                bool canMove =
                    (b.MovesAlong(1, 0) && (DragSolver.Free(b, b.gx - 1, b.gy, Blocks, width: Width, height: Height, blocked: BlockedCells) || DragSolver.Free(b, b.gx + 1, b.gy, Blocks, width: Width, height: Height, blocked: BlockedCells))) ||
                    (b.MovesAlong(0, 1) && (DragSolver.Free(b, b.gx, b.gy - 1, Blocks, width: Width, height: Height, blocked: BlockedCells) || DragSolver.Free(b, b.gx, b.gy + 1, Blocks, width: Width, height: Height, blocked: BlockedCells)));
                if (canMove || Blocks.Count <= MysteryRevealBlockCount)
                {
                    b.mystery = false;
                    revealed.Add(b.id);
                }
            }
        }
    }
}
