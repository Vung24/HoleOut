namespace HoleOut.Runtime
{
    /// <summary>
    /// Ghi nhận kết quả một lượt chơi: thắng thì lưu màn kế tiếp, tăng chuỗi thắng và chốt thưởng;
    /// kẹt thì xóa chuỗi thắng. Mỗi kết quả chỉ ghi một lần để popup nạp bất đồng bộ không làm ghi lặp.
    /// </summary>
    public sealed class LevelOutcome
    {
        readonly EconomySO _economy;
        bool _won, _jammed;

        public LevelOutcome(EconomySO economy, IWallet wallet)
        {
            _economy = economy;
            Reward = new WinReward(wallet);
        }

        public WinReward Reward { get; }

        /// <summary>Gọi khi vào màn mới.</summary>
        public void Reset()
        {
            Reward.Reset();
            _won = _jammed = false;
        }

        /// <summary>Ghi nhận thắng; trả false nếu lượt này đã ghi.</summary>
        public bool TryRecordWin(int levelNumber, int nextIndex, string nextLevelId, string tier)
        {
            if (_won) return false;
            _won = true;
            // Thắng thì lần mở sau vào thẳng màn kế tiếp.
            PlayerProgress.SaveNext(nextIndex, nextLevelId);
            int streak = PlayerProgress.WinStreak + 1;
            PlayerProgress.WinStreak = streak;
            if (_economy)
                Reward.Prepare(_economy.WinCoins(tier) + _economy.StreakBonus(streak) + _economy.ThemeBonus(levelNumber),
                    _economy.doubleMultiplier);
            return true;
        }

        /// <summary>Ghi nhận kẹt; trả false nếu đợt kẹt này đã ghi.</summary>
        public bool TryRecordJam()
        {
            if (_jammed) return false;
            _jammed = true;
            PlayerProgress.WinStreak = 0;
            return true;
        }

        /// <summary>Gọi khi tiếp tục được sau kẹt, để lần kẹt sau được ghi lại.</summary>
        public void ClearJam() => _jammed = false;
    }
}
