namespace HoleOut.Core
{
    public enum GameEventType
    {
        BlockMoved,
        /// <summary>Khối chạm cổng cùng màu nhưng khay chờ đầy (Id = khối).</summary>
        BlockBlocked,
        BlockExited,
        BlockRevealed,
        WaveSpawned,
        HoleLaunched,
        HoleDocked,
        RunnerDispatched,
        RunnerLanded,
        HoleClosing,
        HoleReleased,
        PictureScrolled,
        Won,
        Jammed,
        Continued,
        BlockLifted,
        SlotAdded,
        MagnetPulled,
        /// <summary>Khối băng giảm một lớp, vẫn còn băng (Id = khối, Value = số lớp còn lại).</summary>
        BlockIceCracked,
        /// <summary>Khối băng tan hẳn, từ giờ kéo được (Id = khối).</summary>
        BlockThawed,
        /// <summary>Bàn vừa sạch, đợt kế tiếp sắp xuất hiện sau <see cref="GameSimulation.WaveDelay"/> (Value = số đợt sắp tới).</summary>
        WaveIncoming,
        /// <summary>Người chơi chạm chọn một khối kéo được (Id = khối).</summary>
        BlockSelected,
        /// <summary>Thả khối và khối khớp vào ô mới (Id = khối).</summary>
        BlockDropped,
        /// <summary>Khối 2 lớp qua cổng màu vành: vành vỡ, hố vành lên khay, khối ở lại với màu/số thân (Id = khối, Value = cạnh cổng).</summary>
        BlockPeeled,
        /// <summary>Cổng khóa giảm một nấc, vẫn còn khóa (Id = chỉ số cổng trong Board.Gates, Value = số khối còn phải ra).</summary>
        GateLockTicked,
        /// <summary>Cổng khóa vừa mở, từ giờ nhận khối cùng màu (Id = chỉ số cổng trong Board.Gates).</summary>
        GateUnlocked,
    }

    /// <summary>Sự kiện mô phỏng. Id/Value tùy loại: id khối/hố/nhân vật, số đợt, hàng cuộn...</summary>
    public readonly struct GameEvent
    {
        public readonly GameEventType Type;
        public readonly int Id;
        public readonly int Value;
        public readonly double Time;

        public GameEvent(GameEventType type, int id, int value, double time)
        {
            Type = type; Id = id; Value = value; Time = time;
        }

        public override string ToString() => $"{Type}({Id},{Value})@{Time:0.000}";
    }
}
