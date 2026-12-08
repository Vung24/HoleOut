using System.ComponentModel;
using HoleOut.Runtime;
using UnityEngine;

/// <summary>Mục "Tool" trong bảng Options của SRDebugger: chỉnh coin, booster, màn chơi, thắng/thua khi test.</summary>
public partial class SROptions
{
    const string ToolCategory = "Tool";

    int _toolLevel = 1;

    [Category(ToolCategory), DisplayName("Coins"), Sort(0)]
    public int ToolCoins => CoinWallet.Shared.Balance;

    [Category(ToolCategory), DisplayName("+1000 Coins"), Sort(1)]
    public void ToolAddCoins()
    {
        CoinWallet.Shared.Add(1000);
        OnPropertyChanged(nameof(ToolCoins));
    }

    [Category(ToolCategory), DisplayName("Reset Coins"), Sort(2)]
    public void ToolResetCoins()
    {
        CoinWallet.Shared.TrySpend(CoinWallet.Shared.Balance);
        OnPropertyChanged(nameof(ToolCoins));
    }

    [Category(ToolCategory), DisplayName("Boosters x99"), Sort(3)]
    public void ToolFillBoosters()
    {
        foreach (BoosterType type in System.Enum.GetValues(typeof(BoosterType)))
            BoosterInventory.Set(type, 99);
        // Nạp lại màn để thanh booster đọc số lượt mới.
        ToolRestartLevel();
    }

    [Category(ToolCategory), DisplayName("Level"), NumberRange(1, 9999), Sort(10)]
    public int ToolLevel
    {
        get => _toolLevel;
        set { _toolLevel = value; OnPropertyChanged(nameof(ToolLevel)); }
    }

    [Category(ToolCategory), DisplayName("Go To Level"), Sort(11)]
    public void ToolGoToLevel() => Controller()?.LoadLevel(_toolLevel - 1);

    [Category(ToolCategory), DisplayName("Next Level"), Sort(12)]
    public void ToolNextLevel() => Step(1);

    [Category(ToolCategory), DisplayName("Previous Level"), Sort(13)]
    public void ToolPreviousLevel() => Step(-1);

    [Category(ToolCategory), DisplayName("Restart Level"), Sort(14)]
    public void ToolRestartLevel() => Step(0);

    [Category(ToolCategory), DisplayName("Win"), Sort(20)]
    public void ToolWin()
    {
        if (Controller()?.ForceWin() == true) HideDebugPanel();
    }

    float _solveCellSeconds = 0.35f;

    /// <summary>Thời gian kéo qua một ô khi tự giải; số lớn = chậm hơn. Giữa hai bước nghỉ gấp đôi số này.</summary>
    [Category(ToolCategory), DisplayName("Solve Speed (s/cell)"), NumberRange(0.05, 2), Increment(0.05), Sort(18)]
    public float ToolSolveCellSeconds
    {
        get => _solveCellSeconds;
        set { _solveCellSeconds = value; OnPropertyChanged(nameof(ToolSolveCellSeconds)); }
    }

    [Category(ToolCategory), DisplayName("Solve (Auto Play)"), Sort(19)]
    public void ToolSolve()
    {
        if (Controller()?.AutoSolve(_solveCellSeconds) == true) HideDebugPanel();
    }

    [Category(ToolCategory), DisplayName("Lose"), Sort(21)]
    public void ToolLose()
    {
        if (Controller()?.ForceLose() == true) HideDebugPanel();
    }

    [Category(ToolCategory), DisplayName("Lose (Time Up)"), Sort(22)]
    public void ToolLoseTimeUp()
    {
        if (Controller()?.ForceTimeUp() == true) HideDebugPanel();
    }

    static void HideDebugPanel()
    {
#if !DISABLE_SRDEBUGGER
        SRDebug.Instance?.HideDebugPanel();
#endif
    }

    void Step(int delta)
    {
        var gc = Controller();
        if (gc == null || gc.CurrentLevel == null || gc.Campaign == null) return;
        int index = gc.Campaign.levels.IndexOf(gc.CurrentLevel);
        if (index < 0) index = 0;
        gc.LoadLevel(index + delta);
    }

    // SROptions là lớp thường, không gắn được reference qua Inspector; GameController chỉ có ở scene chơi.
    // Chỉ tìm khi bấm nút debug nên không cần cache.
    static GameController Controller()
    {
        var gc = Object.FindFirstObjectByType<GameController>();
        if (gc == null) Debug.LogWarning("[Tool] Chỉ dùng được trong scene chơi.");
        return gc;
    }
}
