using HoleOut.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace HoleOut.Tests
{
    public class LevelOutcomeTests
    {
        const string LevelKey = "HoleOut.Progress.Level";
        const string LevelIdKey = "HoleOut.Progress.LevelId";
        const string StreakKey = "HoleOut.Progress.Streak";

        sealed class FakeWallet : IWallet
        {
            public int Balance { get; private set; }
            public void Add(int amount) => Balance += amount;
            public bool TrySpend(int amount) => false;
        }

        int _level, _streak;
        string _levelId;
        bool _hadLevel, _hadLevelId, _hadStreak;
        EconomySO _economy;

        [SetUp]
        public void SaveProgress()
        {
            _hadLevel = PlayerPrefs.HasKey(LevelKey); _level = PlayerPrefs.GetInt(LevelKey, 0);
            _hadLevelId = PlayerPrefs.HasKey(LevelIdKey); _levelId = PlayerPrefs.GetString(LevelIdKey, "");
            _hadStreak = PlayerPrefs.HasKey(StreakKey); _streak = PlayerPrefs.GetInt(StreakKey, 0);
            PlayerProgress.WinStreak = 0;
            _economy = ScriptableObject.CreateInstance<EconomySO>();
        }

        [TearDown]
        public void RestoreProgress()
        {
            Restore(_hadLevel, LevelKey, () => PlayerPrefs.SetInt(LevelKey, _level));
            Restore(_hadLevelId, LevelIdKey, () => PlayerPrefs.SetString(LevelIdKey, _levelId));
            Restore(_hadStreak, StreakKey, () => PlayerPrefs.SetInt(StreakKey, _streak));
            PlayerPrefs.Save();
            Object.DestroyImmediate(_economy);
        }

        static void Restore(bool had, string key, System.Action set)
        {
            if (had) set(); else PlayerPrefs.DeleteKey(key);
        }

        [Test]
        public void WinIsRecordedOncePerRun()
        {
            var outcome = new LevelOutcome(_economy, new FakeWallet());
            Assert.IsTrue(outcome.TryRecordWin(1, 1, "L2", "Dễ"));
            Assert.IsFalse(outcome.TryRecordWin(1, 1, "L2", "Dễ"));
            Assert.AreEqual(1, PlayerProgress.WinStreak);
            Assert.AreEqual(1, PlayerProgress.LevelIndex);

            outcome.Reset();
            Assert.AreEqual(0, outcome.Reward.Coins);
            Assert.IsTrue(outcome.TryRecordWin(2, 2, "L3", "Dễ"));
            Assert.AreEqual(2, PlayerProgress.WinStreak);
        }

        [Test]
        public void RewardUsesTierStreakAndThemeBonus()
        {
            _economy.themeSize = 10;
            PlayerProgress.WinStreak = 2;
            var outcome = new LevelOutcome(_economy, new FakeWallet());
            outcome.TryRecordWin(10, 10, "L11", "Khó");
            int expected = _economy.WinCoins("Khó") + _economy.StreakBonus(3) + _economy.ThemeBonus(10);
            Assert.AreEqual(expected, outcome.Reward.Coins);
            Assert.AreEqual(expected * _economy.doubleMultiplier, outcome.Reward.DoubledCoins);
        }

        [Test]
        public void NoEconomyMeansNoReward()
        {
            var wallet = new FakeWallet();
            var outcome = new LevelOutcome(null, wallet);
            Assert.IsTrue(outcome.TryRecordWin(1, 1, "L2", "Dễ"));
            Assert.AreEqual(0, outcome.Reward.Coins);
            Assert.IsFalse(outcome.Reward.CanClaim);
            Assert.AreEqual(1, PlayerProgress.WinStreak);
            Assert.AreEqual(0, wallet.Balance);
        }

        [Test]
        public void JamIsRecordedOncePerEpisode()
        {
            PlayerProgress.WinStreak = 4;
            var outcome = new LevelOutcome(_economy, new FakeWallet());
            Assert.IsTrue(outcome.TryRecordJam());
            Assert.AreEqual(0, PlayerProgress.WinStreak);
            Assert.IsFalse(outcome.TryRecordJam());

            outcome.ClearJam();
            Assert.IsTrue(outcome.TryRecordJam());

            outcome.Reset();
            Assert.IsTrue(outcome.TryRecordJam());
        }
    }

    public class LevelTimerTests
    {
        [Test]
        public void Expire_TriggersTimeUpAndAllowsExtend()
        {
            var timer = new LevelTimer();
            timer.Begin(180f);

            Assert.IsTrue(timer.Expire());
            Assert.IsTrue(timer.Expired);
            Assert.AreEqual(0f, timer.Remaining);
            Assert.IsFalse(timer.Expire());

            Assert.IsTrue(timer.TryExtend(30f));
            Assert.IsFalse(timer.Expired);
            Assert.AreEqual(30f, timer.Remaining);
            Assert.IsFalse(timer.Tick(1f, true));
            Assert.AreEqual(29f, timer.Remaining);
        }

        [Test]
        public void Expire_ReturnsFalseWhenDisabled()
        {
            var timer = new LevelTimer();
            timer.Begin(0f);

            Assert.IsFalse(timer.Expire());
            Assert.IsFalse(timer.Expired);
        }
    }
}
