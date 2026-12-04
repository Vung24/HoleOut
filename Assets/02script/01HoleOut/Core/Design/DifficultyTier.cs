using System;
using System.Collections.Generic;

namespace HoleOut.Core
{
    public struct TierCheck
    {
        public string metric, measured, target;
        public bool ok;
    }

    /// <summary>
    /// Ngưỡng của một cấp độ khó. Mọi ngưỡng đều là "ít nhất khó chừng này":
    /// màn đạt một cấp khi đạt mọi ngưỡng của cấp đó.
    /// </summary>
    [Serializable]
    public class DifficultyTier
    {
        public string name;
        public int suggestedDockSlots = 4;
        public int suggestedWaves = 1;
        public float maxRandomWinRate = 1f;
        public int minGreedyLosses;
        public int minWrongCapacityTraps;
        public int minWave1Traps;
        public float minBaitStepRatio;
        public int maxBreather = 999;
        public int minTotalUnlockMoves;
        public float minUnlockStepRatio;
        public int minMultiMoveUnlockSteps;
        public int minTightDockSteps;
        public int minDelayedTrapSteps;
        public int minPictureColors;
        public int minColorOrderSteps;
        public int minColorUnlockSteps;
        public int minFirstUnlockMoves;
        public int minInitialUnlockMoves;
        public int minFirstUnlockBlockers;
        public int minOpeningUnlockMoves;
        public int minOpeningBaitSteps;

        public List<TierCheck> Check(DifficultyReport r)
        {
            var list = new List<TierCheck>();
            void Add(string metric, string measured, string target, bool ok) =>
                list.Add(new TierCheck { metric = metric, measured = measured, target = target, ok = ok });

            Add("Có lời giải bền", r.solvable ? (r.robust ? "có" : "có, không bền") : "không", "có", r.solvable && r.robust);
            Add("Thắng ngẫu nhiên", $"{100f * r.RandomWinRate:0.##}%", $"≤ {100f * maxRandomWinRate:0.##}%", r.RandomWinRate <= maxRandomWinRate);
            Add("Người chơi tham thua", $"{r.greedyLosses}/{r.greedy.Count}", $"≥ {minGreedyLosses}", r.greedyLosses >= minGreedyLosses);
            Add("Bẫy sai số", r.wrongCapacityTraps.ToString(), $"≥ {minWrongCapacityTraps}", r.wrongCapacityTraps >= minWrongCapacityTraps);
            Add("Bẫy sai số đợt 1", r.wrongCapacityTrapsWave1.ToString(), $"≥ {minWave1Traps}", r.wrongCapacityTrapsWave1 >= minWave1Traps);
            Add("Quyết định khay sát đầy", r.tightDockSteps.ToString(), $"≥ {minTightDockSteps}", r.tightDockSteps >= minTightDockSteps);
            Add("Bẫy chưa kẹt ngay", r.delayedTrapSteps.ToString(), $"≥ {minDelayedTrapSteps}", r.delayedTrapSteps >= minDelayedTrapSteps);
            Add("Số màu trên tranh", r.pictureColors.ToString(), $"≥ {minPictureColors}", r.pictureColors >= minPictureColors);
            Add("Chọn đúng thứ tự màu", r.colorOrderSteps.ToString(), $"≥ {minColorOrderSteps}", r.colorOrderSteps >= minColorOrderSteps);
            Add("Mở màu mới", r.colorUnlockSteps.ToString(), $"≥ {minColorUnlockSteps}", r.colorUnlockSteps >= minColorUnlockSteps);
            var first = r.steps.Count > 0 ? r.steps[0] : null;
            Add("Lựa chọn đầu dễ nhất", r.boardAnalyzed ? r.initialUnlockMoves.ToString() : "chưa đo bàn", $"≥ {minInitialUnlockMoves}",
                minInitialUnlockMoves <= 0 || (r.boardAnalyzed && r.initialUnlockMoves >= minInitialUnlockMoves));
            Add("Dời trước khối đầu", r.boardAnalyzed && first != null ? first.unlockMoves.ToString() : "chưa đo bàn", $"≥ {minFirstUnlockMoves}",
                minFirstUnlockMoves <= 0 || (r.boardAnalyzed && first != null && first.unlockMoves >= minFirstUnlockMoves));
            Add("Khối chắn đầu màn", r.boardAnalyzed && first != null ? first.unlockBlockers.ToString() : "chưa đo bàn", $"≥ {minFirstUnlockBlockers}",
                minFirstUnlockBlockers <= 0 || (r.boardAnalyzed && first != null && first.unlockBlockers >= minFirstUnlockBlockers));
            Add("Dời trong 3 khối đầu", r.boardAnalyzed ? r.openingUnlockMoves.ToString() : "chưa đo bàn", $"≥ {minOpeningUnlockMoves}",
                minOpeningUnlockMoves <= 0 || (r.boardAnalyzed && r.openingUnlockMoves >= minOpeningUnlockMoves));
            Add("Mồi trong 3 khối đầu", r.boardAnalyzed ? r.openingBaitSteps.ToString() : "chưa đo bàn", $"≥ {minOpeningBaitSteps}",
                minOpeningBaitSteps <= 0 || (r.boardAnalyzed && r.openingBaitSteps >= minOpeningBaitSteps));
            if (r.boardAnalyzed)
            {
                Add("Bước có mồi", $"{100f * r.BaitStepRatio:0}%", $"≥ {100f * minBaitStepRatio:0}%", r.BaitStepRatio >= minBaitStepRatio);
                Add("Khoảng thở dài nhất", r.longestBreather.ToString(), $"≤ {maxBreather}", r.longestBreather <= maxBreather);
                Add("Tổng lần dời", r.totalUnlockMoves.ToString(), $"≥ {minTotalUnlockMoves}", r.totalUnlockMoves >= minTotalUnlockMoves);
                Add("Bước cần mở đường", $"{100f * r.UnlockStepRatio:0}%", $"≥ {100f * minUnlockStepRatio:0}%", r.UnlockStepRatio >= minUnlockStepRatio);
                Add("Mở đường ≥2 ô", r.multiMoveUnlockSteps.ToString(), $"≥ {minMultiMoveUnlockSteps}", r.multiMoveUnlockSteps >= minMultiMoveUnlockSteps);
            }
            else
            {
                Add("Bước có mồi", "chưa đo bàn", $"≥ {100f * minBaitStepRatio:0}%", minBaitStepRatio <= 0);
                Add("Khoảng thở dài nhất", "chưa đo bàn", $"≤ {maxBreather}", maxBreather >= 999);
                Add("Tổng lần dời", "chưa đo bàn", $"≥ {minTotalUnlockMoves}", minTotalUnlockMoves <= 0);
                Add("Bước cần mở đường", "chưa đo bàn", $"≥ {100f * minUnlockStepRatio:0}%", minUnlockStepRatio <= 0);
                Add("Mở đường ≥2 ô", "chưa đo bàn", $"≥ {minMultiMoveUnlockSteps}", minMultiMoveUnlockSteps <= 0);
            }
            return list;
        }

        public bool IsMet(DifficultyReport r)
        {
            foreach (var c in Check(r)) if (!c.ok) return false;
            return true;
        }

        /// <summary>Chỉ số cấp khó nhất màn đạt (danh sách xếp từ dễ tới khó); -1 nếu không đạt cấp nào.</summary>
        public static int Measure(IList<DifficultyTier> tiers, DifficultyReport r)
        {
            int best = -1;
            if (r == null || tiers == null) return best;
            for (int i = 0; i < tiers.Count; i++) if (tiers[i].IsMet(r)) best = i;
            return best;
        }

        public static List<DifficultyTier> Defaults() => new List<DifficultyTier>
        {
            new DifficultyTier { name = "Dễ", suggestedDockSlots = Dock.MaxSlotsLimit, suggestedWaves = 1 },
            new DifficultyTier
            {
                name = "Thường", suggestedDockSlots = 4, suggestedWaves = 1, maxRandomWinRate = 0.2f,
                minGreedyLosses = 1, minWrongCapacityTraps = 0, minBaitStepRatio = 0.3f, maxBreather = 6,
                minTotalUnlockMoves = 2, minUnlockStepRatio = 0.05f,
                minPictureColors = 4, minColorOrderSteps = 1, minColorUnlockSteps = 1
            },
            new DifficultyTier
            {
                name = "Khó", suggestedDockSlots = 4, suggestedWaves = 1, maxRandomWinRate = 0.01f,
                minGreedyLosses = 4, minWrongCapacityTraps = 0, minWave1Traps = 0, minBaitStepRatio = 0.7f, maxBreather = 2,
                minTotalUnlockMoves = 6, minUnlockStepRatio = 0.15f, minMultiMoveUnlockSteps = 2,
                minTightDockSteps = 2, minDelayedTrapSteps = 2,
                minPictureColors = 6, minColorOrderSteps = 3, minColorUnlockSteps = 2,
                minInitialUnlockMoves = 1, minFirstUnlockMoves = 2, minFirstUnlockBlockers = 1, minOpeningUnlockMoves = 4, minOpeningBaitSteps = 1
            },
            new DifficultyTier
            {
                name = "Rất khó", suggestedDockSlots = 4, suggestedWaves = 1, maxRandomWinRate = 0.003f,
                minGreedyLosses = 4, minWrongCapacityTraps = 0, minWave1Traps = 0, minBaitStepRatio = 0.85f, maxBreather = 2,
                minTotalUnlockMoves = 10, minUnlockStepRatio = 0.2f, minMultiMoveUnlockSteps = 3,
                minTightDockSteps = 3, minDelayedTrapSteps = 3,
                minPictureColors = 7, minColorOrderSteps = 4, minColorUnlockSteps = 3,
                minInitialUnlockMoves = 2, minFirstUnlockMoves = 3, minFirstUnlockBlockers = 2, minOpeningUnlockMoves = 7, minOpeningBaitSteps = 2
            },
            new DifficultyTier
            {
                name = "Cực khó", suggestedDockSlots = 3, suggestedWaves = 1, maxRandomWinRate = 0.003f,
                minGreedyLosses = 4, minWrongCapacityTraps = 0, minWave1Traps = 0, minBaitStepRatio = 0.85f, maxBreather = 2,
                minTotalUnlockMoves = 14, minUnlockStepRatio = 0.3f, minMultiMoveUnlockSteps = 4,
                minTightDockSteps = 4, minDelayedTrapSteps = 4,
                minPictureColors = 8, minColorOrderSteps = 5, minColorUnlockSteps = 3,
                minInitialUnlockMoves = 2, minFirstUnlockMoves = 4, minFirstUnlockBlockers = 2, minOpeningUnlockMoves = 10, minOpeningBaitSteps = 2
            },
        };
    }
}
