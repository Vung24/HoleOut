using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HoleOut.Core;

namespace HoleOut.EditorTools
{
    /// <summary>Thông số dựng màn mặc định cho một cấp độ khó.</summary>
    public sealed class LevelDesignPreset
    {
        public string Tier;
        public int Dock;
        public int Waves;
        public double Seconds;
        public int MinPerWave = 11, MaxPerWave = 16;
        /// <summary>Số mảnh tối đa của một màu; màn khó chia nhiều mảnh hơn để người chơi thao tác nhiều hơn.</summary>
        public int MaxPiecesPerColor = 4;
        /// <summary>Mảnh nhỏ nhất khi chia một màu và độ lệch cho phép quanh trung bình mỗi mảnh.
        /// Màn dễ chia đều; màn khó cho lệch mạnh để có mảnh mồi cùng màu khác số.</summary>
        public int MinSplitPiece = 8;
        public double MinPieceRatio = 0.85, MaxPieceRatio = 1.15;
        /// <summary>Hình khối mỗi đợt, gán cho các khối số lớn nhất (hình to cho số to).</summary>
        public BoardPiece[] Shapes = { BoardPiece.Square, BoardPiece.Tall };
        /// <summary>Số lần dựng thử (mỗi lần một seed); giữ bản khó nhất, dừng sớm khi đạt cấp.</summary>
        public int Attempts = 1;
        /// <summary>Tổng số bước dọn đường tối thiểu trong lời giải.</summary>
        public int MinUnlockMoves;
        /// <summary>Số khối mồi tối thiểu trên bàn: cùng màu khác số, lấy nhầm là kẹt khay.</summary>
        public int MinWrongCapacityBait;
        /// <summary>Độ lệch số tối thiểu giữa hai khối cùng màu cùng đợt.</summary>
        public int MinGap = 0;
        /// <summary>Trọng số chôn khối cần lấy sớm (xem BoardDesignOptions.BuryWeight).</summary>
        public int BuryWeight;
        /// <summary>Trọng số thêm khi chia số khối (xem CapsDesignOptions.GreedyLossWeight / TrapWeight).</summary>
        public double GreedyLossWeight, TrapWeight;
        public string Hint;
    }

    /// <summary>
    /// Dựng trọn một màn từ tranh: chia số khối → xếp bàn và cổng → dựng lời giải → phát lại kiểm chứng.
    /// Dùng chung cho Level Editor (tab Bắt đầu nhanh) và công cụ dựng hàng loạt từ file tranh. Chạy được ở luồng nền.
    /// </summary>
    public static class LevelDesign
    {
        public const int MaxSide = DefaultBoardLayout.FrameColumns;
        public const int MaxColors = 8;
        /// <summary>Số seed thử thêm khi một lần dựng không ra lời giải.</summary>
        public const int SeedAttempts = 3;

        public static BoardPiece[] BasicShapesFor(int campaignIndex)
        {
            switch (campaignIndex)
            {
                case 0: return new[] { BoardPiece.Long, BoardPiece.Tall, BoardPiece.Wide, BoardPiece.Tall };
                case 1: return new[] { BoardPiece.Long, BoardPiece.Long, BoardPiece.Tall, BoardPiece.Wide, BoardPiece.Tall };
                case 2: return new[] { BoardPiece.Line4, BoardPiece.Long, BoardPiece.Long, BoardPiece.Tall, BoardPiece.Wide };
                default: return new[] { BoardPiece.Line4, BoardPiece.Long, BoardPiece.Long, BoardPiece.Tall, BoardPiece.Wide, BoardPiece.Tall };
            }
        }

        public static readonly LevelDesignPreset[] Presets =
        {
            new LevelDesignPreset { Tier = "Dễ", Dock = 5, Waves = 1, Seconds = 40, MinPerWave = 9, MaxPerWave = 12, Attempts = 1,
                MaxPiecesPerColor = 4, Shapes = new[] { BoardPiece.Square, BoardPiece.L, BoardPiece.Tall, BoardPiece.Wide, BoardPiece.Tall },
                Hint = "Khay 5 chỗ, một đợt trên bàn 8×6, khối vừa phải. Hợp màn dạy chơi và màn nghỉ sau màn khó." },
            new LevelDesignPreset { Tier = "Thường", Dock = 4, Waves = 1, Seconds = 60, MinPerWave = 13, MaxPerWave = 16, Attempts = 1,
                MaxPiecesPerColor = 5, MinSplitPiece = 6, BuryWeight = 1,
                Shapes = new[] { BoardPiece.T, BoardPiece.Square, BoardPiece.L, BoardPiece.L, BoardPiece.Long, BoardPiece.Wide, BoardPiece.Tall },
                Hint = "Khay 4 chỗ, một đợt dày vừa trên bàn 8×6, nhiều khối T/L/2×2. Cần để ý thứ tự và mở lối." },
            new LevelDesignPreset { Tier = "Khó", Dock = 4, Waves = 1, Seconds = 120, MinPerWave = 15, MaxPerWave = 18, Attempts = 3,
                MaxPiecesPerColor = 7, MinSplitPiece = 6, MinPieceRatio = 0.85, MaxPieceRatio = 1.15, MinGap = 0, BuryWeight = 2,
                Shapes = new[] { BoardPiece.Plus, BoardPiece.T, BoardPiece.Square, BoardPiece.L, BoardPiece.L, BoardPiece.Long, BoardPiece.Wide, BoardPiece.Tall },
                Hint = "Khay 4 chỗ, một đợt dày trên bàn 8×6, nhiều mảnh cùng màu khác số và khối dấu +/T: chọn sai số là kẹt, chơi tham luôn thua." },
            new LevelDesignPreset { Tier = "Rất khó", Dock = 4, Waves = 1, Seconds = 150, MinPerWave = 16, MaxPerWave = 19, Attempts = 3,
                MaxPiecesPerColor = 8, MinSplitPiece = 6, MinPieceRatio = 0.85, MaxPieceRatio = 1.15, MinGap = 0, BuryWeight = 4,
                Shapes = new[] { BoardPiece.Plus, BoardPiece.T, BoardPiece.T, BoardPiece.Square, BoardPiece.L, BoardPiece.L, BoardPiece.Long, BoardPiece.Wide, BoardPiece.Tall },
                Hint = "Như Khó nhưng kín bàn và nhiều bẫy hơn, hầu như mọi bước đều có khối mồi. Dùng cho màn chốt mỗi 10 màn." },
            new LevelDesignPreset { Tier = "Cực khó", Dock = 3, Waves = 1, Seconds = 90, MinPerWave = 20, MaxPerWave = 23, Attempts = 2,
                MaxPiecesPerColor = 6, MinSplitPiece = 5, MinPieceRatio = 0.85, MaxPieceRatio = 1.15, MinGap = 0,
                BuryWeight = 6, GreedyLossWeight = 8, TrapWeight = 0,
                Shapes = new[] { BoardPiece.Plus, BoardPiece.T, BoardPiece.T, BoardPiece.L, BoardPiece.L, BoardPiece.Square, BoardPiece.Long, BoardPiece.Long, BoardPiece.Wide, BoardPiece.Tall },
                Hint = "Khay 3 chỗ, một đợt kín bàn 8×6: mỗi màu nhiều mảnh lệch số làm mồi, bàn khóa chéo phải dọn đường trước. Màn thử thách." },
        };

        public static LevelDesignPreset Preset(string tier) => Presets.FirstOrDefault(p => p.Tier == tier) ?? Presets[1];

        static readonly (int seed, double dt)[] Checks = { (1, 1 / 30.0), (2, 1 / 60.0), (9, 1 / 20.0) };

        public sealed class Result
        {
            public LevelData Data;
            public LevelSolution Solution;
            public DifficultyReport Report;
            public int Seed;
            /// <summary>Cấp đo được theo bộ ngưỡng (rỗng nếu không đạt cấp nào).</summary>
            public string MeasuredTier;
            public bool TierMet;
            /// <summary>Tóm tắt dễ đọc cho người dùng.</summary>
            public string Message;
            public bool Ok => Data != null && Solution != null;
        }

        /// <summary>Lỗi tranh khiến không dựng được màn; danh sách rỗng là hợp lệ.</summary>
        public static List<string> PictureProblems(string[] grid)
        {
            var list = new List<string>();
            if (grid == null || grid.Length == 0) { list.Add("Tranh đang trống."); return list; }
            int cols = grid[0].Length;
            if (grid.Any(r => r.Length != cols)) list.Add("Các hàng tranh không cùng độ dài.");
            if (cols > MaxSide || grid.Length > MaxSide) list.Add($"Tranh {cols}×{grid.Length} lớn hơn khung {MaxSide}×{MaxSide}. Thu nhỏ ở tab Tranh.");
            int colors = grid.SelectMany(r => r).Distinct().Count();
            if (colors < 2) list.Add("Tranh cần ít nhất 2 màu.");
            if (colors > MaxColors) list.Add($"Tranh có {colors} màu; tối đa {MaxColors} màu để bàn đủ chỗ cho cổng. Gộp bớt màu ít ô.");
            return list;
        }

        /// <summary>
        /// Dựng màn theo cấp mục tiêu: dựng nhiều lần (mỗi lần seed khác), đo độ khó đầy đủ, giữ bản khó nhất
        /// và dừng sớm khi đạt ngưỡng cấp trong <paramref name="tiers"/>.
        /// </summary>
        public static Result Run(string id, string[] grid, string targetTier, IList<DifficultyTier> tiers, int seed, CancellationToken token,
            int dock = 0, int waves = 0, double seconds = 0)
        {
            var preset = Preset(targetTier);
            dock = dock > 0 ? dock : preset.Dock;
            waves = waves > 0 ? waves : preset.Waves;
            seconds = seconds > 0 ? seconds : preset.Seconds;
            tiers = tiers ?? DifficultyTier.Defaults();
            int found = IndexOf(tiers, preset.Tier);
            // Cấp vượt bộ ngưỡng (ví dụ Cực khó): nhắm cấp cao nhất và luôn thử đủ số lần để giữ bản khó nhất.
            int target = found >= 0 ? found : tiers.Count;
            var requirements = found >= 0 ? tiers[found] : tiers.LastOrDefault();

            var problems = PictureProblems(grid);
            if (problems.Count > 0) return new Result { Message = string.Join(" ", problems) };
            int pictureColors = grid.SelectMany(row => row).Distinct().Count();
            if (requirements != null && pictureColors < requirements.minPictureColors)
                return new Result { Message = $"Tranh có {pictureColors} màu; cấp {preset.Tier} cần ít nhất {requirements.minPictureColors} màu. " +
                    "Bổ sung màu có vai trò mở đường trong tranh hoặc chọn cấp thấp hơn." };
            Result best = null, lastFail = null;
            int bestRank = -2, bestProgress = -1, tries = 0, next = seed;
            while (tries < preset.Attempts || (best == null && tries < preset.Attempts + SeedAttempts))
            {
                token.ThrowIfCancellationRequested();
                tries++;
                var r = RunOnce(id, grid, dock, waves, seconds, next++, token, preset, requirements);
                if (!r.Ok) { lastFail = r; continue; }
                r.Report = DifficultyAnalyzer.Analyze(r.Data, r.Solution, new DifficultyOptions { RandomSamples = 1500, Cancel = token });
                int rank = DifficultyTier.Measure(tiers, r.Report);
                int progress = requirements?.Check(r.Report).Count(c => c.ok) ?? 0;
                if (best == null || rank > bestRank || (rank == bestRank &&
                    (progress > bestProgress || (progress == bestProgress && r.Report.DesignScore > best.Report.DesignScore))))
                {
                    best = r;
                    bestRank = rank;
                    bestProgress = progress;
                }
                if (bestRank >= target) break;
            }
            if (best == null) return lastFail;
            best.MeasuredTier = bestRank >= 0 ? tiers[bestRank].name : "";
            best.TierMet = bestRank >= target;
            string tierText = best.TierMet ? $"Đạt cấp {preset.Tier} (đo được: {best.MeasuredTier})."
                : $"Chưa đạt cấp {preset.Tier} sau {tries} lần thử; giữ bản khó nhất (đo được: {(best.MeasuredTier == "" ? "dưới Dễ" : best.MeasuredTier)}). Bấm \"Thử cách khác\" hoặc dùng tranh nhiều màu hơn.";
            best.Message = tierText + " " + Summary(best);
            return best;
        }

        static int IndexOf(IList<DifficultyTier> tiers, string name)
        {
            for (int i = 0; i < tiers.Count; i++) if (tiers[i].name == name) return i;
            return -1;
        }

        static string Summary(Result r)
        {
            int blocks = r.Data.waves.Sum(w => w.blocks.Count);
            var rep = r.Report;
            return $"{blocks} khối, {r.Solution.steps.Count} bước, chơi lại 3 lần đều thắng. Chọn bừa thắng {100 * rep.RandomWinRate:0.#}% · " +
                   $"bẫy sai số {rep.wrongCapacityTraps} · chơi tham thua {rep.greedyLosses}/{rep.greedy.Count}.";
        }

        /// <summary>
        /// Số khối mỗi đợt theo cấp, kẹp vào khoảng tranh chia được: ít nhất mỗi màu một khối,
        /// nhiều nhất là tổng số mảnh mỗi màu được phép chia (mảnh không nhỏ hơn mức tối thiểu).
        /// </summary>
        static (int min, int max) BlocksPerWave(string[] grid, int waves, LevelDesignPreset preset)
        {
            var counts = grid.SelectMany(r => r).GroupBy(c => c).Select(g => g.Count()).ToList();
            var capsOpts = new CapsDesignOptions
            {
                Waves = waves, MaxPiecesPerColor = preset.MaxPiecesPerColor,
                MinSplitPiece = preset.MinSplitPiece, MinPieceRatio = preset.MinPieceRatio, MaxPieceRatio = preset.MaxPieceRatio,
                MinGap = preset.MinGap
            };
            int possible = 0;
            foreach (int n in counts)
            {
                int maxK = 1;
                for (int k = 2; k <= preset.MaxPiecesPerColor; k++)
                    if (CapsDesigner.CanSplitColor(n, k, capsOpts)) maxK = k;
                possible += maxK;
            }
            int lo = (counts.Count + waves - 1) / waves, hi = Math.Max(lo, possible / waves);
            int min = Math.Max(lo, Math.Min(preset.MinPerWave, hi));
            return (min, Math.Max(min, Math.Min(preset.MaxPerWave, hi)));
        }

        static Result RunOnce(string id, string[] grid, int dock, int waves, double seconds, int seed, CancellationToken token,
            LevelDesignPreset preset, DifficultyTier requirements)
        {
            var (minPerWave, maxPerWave) = BlocksPerWave(grid, waves, preset);
            var result = new Result { Seed = seed };
            var picture = new LevelData
            {
                levelId = id, grid = grid, displayMode = PictureDisplayMode.FullPicture,
                visibleRows = grid.Length, pictureScale = 1, dockSlots = dock
            };
            // Tranh ít màu chia được ít mảnh đều nhau: không tìm ra lời giải thì bớt dần số khối tối thiểu mỗi đợt.
            CapsDesignResult caps = null;
            for (int relax = 0; caps == null && relax <= 2 && minPerWave - relax >= 1; relax++)
                caps = CapsDesigner.Run(picture, null, new CapsDesignOptions
                {
                    Seconds = seconds, Seed = seed, Waves = waves, MinPerWave = minPerWave - relax,
                    MaxPerWave = maxPerWave, MaxPiecesPerColor = preset.MaxPiecesPerColor, MinSplitPiece = preset.MinSplitPiece,
                    MinPieceRatio = preset.MinPieceRatio, MaxPieceRatio = preset.MaxPieceRatio, MinGap = preset.MinGap,
                    GreedyLossWeight = preset.GreedyLossWeight, TrapWeight = preset.TrapWeight, Cancel = token
                });
            if (caps == null) { result.Message = "Không tìm được cách chia số khối có lời giải chắc chắn. Thử độ khó thấp hơn hoặc tranh ít màu hơn."; return result; }
            var level = CapsDesigner.NumbersLevel(picture, caps.Blocks, waves);
            var order = caps.Order.ToList();

            var board = BoardDesigner.Run(level, order, new BoardDesignOptions
            {
                Seconds = seconds, Seed = seed, Shapes = preset.Shapes,
                MinUnlockMoves = Math.Max(preset.MinUnlockMoves, requirements?.minTotalUnlockMoves ?? 0),
                MinUnlockStepRatio = requirements?.minUnlockStepRatio ?? 0,
                MinMultiMoveUnlockSteps = requirements?.minMultiMoveUnlockSteps ?? 0,
                MinFirstUnlockMoves = requirements?.minFirstUnlockMoves ?? 0,
                MinInitialUnlockMoves = requirements?.minInitialUnlockMoves ?? 0,
                MinFirstUnlockBlockers = requirements?.minFirstUnlockBlockers ?? 0,
                MinOpeningUnlockMoves = requirements?.minOpeningUnlockMoves ?? 0,
                MinOpeningBaitSteps = requirements?.minOpeningBaitSteps ?? 0,
                MinWrongCapacityBait = preset.MinWrongCapacityBait, BuryWeight = preset.BuryWeight,
                AllowBestEffort = true, Cancel = token
            });
            if (board == null) { result.Message = "Không xếp được bàn để mọi khối ra được cổng. Thử lại hoặc giảm độ khó."; return result; }
            level.waves = board.Waves;
            level.gates = board.Gates;

            var built = SolutionBuilder.Build(level, order);
            if (!built.Success) { result.Message = "Không dựng được lời giải: " + built.Error; return result; }
            var failed = new List<string>();
            foreach (var (s, dt) in Checks)
            {
                token.ThrowIfCancellationRequested();
                var r = SolutionReplayer.Run(level, built.Solution, dt, s);
                if (!r.Success) failed.Add($"seed {s}, dt 1/{1 / dt:0}: {r}");
            }
            if (failed.Count > 0) { result.Message = "Lời giải không chạy lại được: " + string.Join("; ", failed); return result; }

            result.Data = level;
            result.Solution = built.Solution;
            result.Report = caps.Report;
            result.Message = Summary(result);
            return result;
        }
    }
}


