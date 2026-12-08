using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    // Các nhóm cấu hình chỉ đọc theo nơi dùng, dựng từ VisualsSO.
    // Mỗi nhóm đọc thẳng từ asset nên giá trị chỉnh trên Inspector trong Play Mode vẫn áp dụng ngay.

    /// <summary>Tra màu theo mã, dùng chung cho mọi phần.</summary>
    public sealed class ColorPalette
    {
        readonly VisualsSO _source;

        public ColorPalette(VisualsSO source) => _source = source;

        public VisualsSO.ColorVisual Get(string code) => _source.Get(code);
        public Material CharacterMaterial(string code) => _source.GetCharacterMaterial(code);
        public Color ColorOf(string code) => _source.Get(code)?.color ?? Color.white;
    }

    /// <summary>Bàn khối, khối kéo và cổng.</summary>
    public sealed class BoardVisuals
    {
        readonly VisualsSO _source;

        public BoardVisuals(VisualsSO source, ColorPalette palette)
        {
            _source = source;
            Palette = palette;
        }

        public ColorPalette Palette { get; }
        public BoardRig BoardPrefab => _source.boardPrefab;
        public float GateDragHighlight => _source.gateDragHighlight;
        public float BlockLiftDuration => _source.blockLiftDuration;
        public float BlockLiftBounce => _source.blockLiftBounce;
        public float BlockSettleSharpness => _source.blockSettleSharpness;
        public float BlockDragSharpness => _source.blockDragSharpness;
        public float BlockDropDuration => _source.blockDropDuration;
        public float BlockDropHeight => _source.blockDropHeight;
        public float BlockDropStagger => _source.blockDropStagger;
        public float BlockTiltPerSpeed => _source.blockTiltPerSpeed;
        public float BlockTiltMax => _source.blockTiltMax;
        public float BlockTiltStiffness => _source.blockTiltStiffness;
        public float BlockTiltDamping => _source.blockTiltDamping;
        public ParticleSystem BlockMoveDustPrefab => _source.blockMoveDustPrefab;
        public float BlockMoveDustScale => _source.blockMoveDustScale;
        public float BlockMoveDustDensity => _source.blockMoveDustDensity;
        public float BlockMoveDustMinSpeed => _source.blockMoveDustMinSpeed;
        public float DockFullAlertDuration => _source.dockFullAlertDuration;
        public float DockFullShake => _source.dockFullShake;
        public IceSettings Ice => _source.ice;
        public AxisMarkSettings AxisMark => _source.axisMark;
        public GateLockSettings GateLock => _source.gateLock;
        public SelectionHighlightSettings SelectionHighlight => _source.selectionHighlight;
        public LayerSettings Layer => _source.layer;
        public GameObject MysteryRevealEffect => _source.mysteryRevealEffect;
        public float MysteryEffectScale => _source.mysteryEffectScale;

        public BoardBlockRig BoardBlock(int w, int h, BlockShape shape) => _source.GetBoardBlock(w, h, shape);
        public BoardBlockRig BoardBlock(int w, int h, BlockShape shape, out int prefabQuarterTurns) =>
            _source.GetBoardBlock(w, h, shape, out prefabQuarterTurns);
    }

    /// <summary>Khay tranh, ô ngồi, nhân vật và cảnh chạy vào.</summary>
    public sealed class PictureVisuals
    {
        readonly VisualsSO _source;

        public PictureVisuals(VisualsSO source, ColorPalette palette)
        {
            _source = source;
            Palette = palette;
        }

        public ColorPalette Palette { get; }
        public AgentRig AgentPrefab => _source.agentPrefab;
        public PictureCoverRig CoverPrefab => _source.pictureCoverPrefab;
        public int AgentPrewarm => _source.agentPrewarm;
        public TrayRig TrayPrefab => _source.pictureTrayPrefab;
        public bool ShowTrayFill => _source.showPictureTrayFill;
        public float TrayMargin => _source.pictureTrayMargin;
        public Mesh CellMesh => _source.pictureCellMesh;
        public float CellFill => _source.pictureCellFill;
        public float CellHeight => _source.pictureCellHeight;
        public float CellDepthRatio => _source.pictureCellDepthRatio;
        public float CellTilt => _source.pictureCellTilt;
        public IntroSettings Intro => _source.intro;
        public StandSettings Stand => _source.stand;
        public RunSettings Run => _source.run;
    }

    /// <summary>Khay chờ, hố trên khay và hiệu ứng khi hố nhận nhân vật.</summary>
    public sealed class DockVisuals
    {
        readonly VisualsSO _source;

        public DockVisuals(VisualsSO source, ColorPalette palette)
        {
            _source = source;
            Palette = palette;
        }

        public ColorPalette Palette { get; }
        public TrayRig TrayPrefab => _source.dockTrayPrefab ? _source.dockTrayPrefab : _source.pictureTrayPrefab;
        public DockSocket SlotPrefab => _source.dockSlotPrefab;
        public HoleRig HolePrefab => _source.holePrefab;
        public GameObject HoleCompleteEffect => _source.holeCompleteEffect;
        public float HoleFill => _source.dockHoleFill;
        public float HoleSize => _source.dockHoleSize;
        public float SocketFill => _source.dockSocketFill;
        public bool SocketShadow => _source.dockSocketShadow;
        public float PitDepth => _source.dockPitDepth;
        public TrayRig SlotTilePrefab => _source.dockSlotTilePrefab;
        public float SlotTileFill => _source.dockSlotTileFill;
        public float SlotTileCorner => _source.dockSlotTileCorner;
        public float SlotTileEdge => _source.dockSlotTileEdge;
        public float TrayDepth => _source.dockTrayDepth;
        public float TrayEdgePad => _source.dockTrayEdgePad;
        public float FlightHeight => _source.dockFlightHeight;
        public float HoleSeatZ => _source.dockHoleSeatZ;
        public Material PitMask => _source.dockPitMask;
        /// <summary>Độ lún của hố khi đậu; 0 khi không có mặt che (lún sẽ lòi thân hố ra ngoài miệng hốc).</summary>
        public float HoleSink => _source.dockPitMask ? _source.dockHoleSink : 0f;
        public float FlightTilt => _source.holeFlightTilt;
        public int FlightSpin => _source.holeFlightSpin;
        public float SlamSquash => _source.holeSlamSquash;
        public float SlamDip => _source.dockSlamDip;
        public int SlamDust => _source.holeSlamDust;
        public float SlamDustSpeed => _source.holeSlamDustSpeed;
        public float SlamNeighborPunch => _source.holeSlamNeighborPunch;
        public Color WarnColor => _source.dockWarnColor;
        public float WarnStrength => _source.dockWarnStrength;
        public float FullAlertDuration => _source.dockFullAlertDuration;
        public float JamPulsePeriod => _source.dockJamPulsePeriod;
        public float CatchPunch => _source.holeCatchPunch;
        public int CatchSparks => _source.holeCatchSparks;
        public float CatchSparkSpeed => _source.holeCatchSparkSpeed;
        public float CatchSparkSize => _source.holeCatchSparkSize;
        public ParticleSystem CatchSparksPrefab => _source.holeCatchSparksPrefab;
        public int ExitChips => _source.exitChips;
        public float ExitChipSpeed => _source.exitChipSpeed;
        public float ExitChipSize => _source.exitChipSize;
        public ParticleSystem ExitChipsPrefab => _source.exitChipsPrefab;
        public GateSuctionSettings GateSuction => _source.gateSuction;
    }
}
