using System;
using System.Collections.Generic;
using HoleOut.Core;
using TMPro;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Asset hình ảnh của Hole Out: prefab nhân vật/hố/khay/hiệu ứng và material theo mã màu tranh.
    /// Tạo bằng Tools/HoleOut/Build Visuals; đổi art chỉ cần đổi asset này.
    /// </summary>
    [CreateAssetMenu(menuName = "HoleOut/Visuals", fileName = "HoleOutVisuals")]
    public class VisualsSO : ScriptableObject
    {
        [Serializable]
        public class ColorVisual
        {
            public string code;
            public Color color = Color.white;
            [Tooltip("Thân nhân vật khi đứng/chạy; cũng dùng cho khối trên bàn và cổng.")]
            public Material agent;
            [Tooltip("Nhân vật đang ngồi trong tranh.")]
            public Material seated;
            public Material hole;
            public Material holeStencil;
            public List<Material> holeDoors = new List<Material>();
            public List<Material> holeCylinder = new List<Material>();
            [Tooltip("Thanh cổng nằm ngang (dọc theo cạnh trên/dưới). Trống thì dùng hộp màu.")]
            public Sprite gateBarX;
            [Tooltip("Thanh cổng nằm dọc (dọc theo cạnh trái/phải).")]
            public Sprite gateBarZ;
            [Tooltip("Mũi tên theo hướng thoát: lên, xuống, trái, phải (theo GateSide Top, Bottom, Left, Right).")]
            public Sprite arrowUp, arrowDown, arrowLeft, arrowRight;
            [Tooltip("Mảnh ghép thân khối trên bàn, theo thứ tự BoardBlockPart.")]
            public Sprite[] blockParts = new Sprite[0];
            [Tooltip("Nhân với sprite khối. Trắng nếu bộ sprite đã đúng màu; màu riêng khi mượn bộ sprite trắng.")]
            public Color blockTint = Color.white;
        }

        [Header("Prefab")]
        public AgentRig agentPrefab;
        [Tooltip("Nắp màu che vùng tranh; reference bắt buộc khi level có nắp.")]
        public PictureCoverRig pictureCoverPrefab;
        [Tooltip("Số nhân vật có xương tạo sẵn khi nạp màn (đủ cho lượng nhân vật đứng/chạy cùng lúc), tránh khựng khi spawn giữa trận.")]
        [Min(0)] public int agentPrewarm = 48;
        public HoleRig holePrefab;
        public DockSocket dockSlotPrefab;
        public GameObject holeCompleteEffect;
        [Tooltip("Art bàn khối; số ô được bố trí theo level. Tạo bằng Tools/HoleOut/Build Level Prefabs.")]
        public BoardRig boardPrefab;
        public BlockRig blockPrefab;
        [Tooltip("Khối trên bàn có thân mesh, mỗi kích thước w×h một prefab. Tạo bằng Tools/HoleOut/Build Board Blocks.")]
        public List<BoardBlockRig> boardBlocks = new List<BoardBlockRig>();
        public BoardBlockRig lBoardBlock;
        public BoardBlockRig tBoardBlock;
        public BoardBlockRig plusBoardBlock;
        public TrayRig pictureTrayPrefab;
        public TrayRig dockTrayPrefab;
        [Range(0.1f, 1f), Tooltip("Khoảng từ mép ô tranh ngoài cùng tới mép ngoài khung tranh (gồm cả bề dày viền).")]
        public float pictureTrayMargin = 0.28f;

        [Header("Ô màu trong tranh")]
        public bool useSeatedMaterial;
        [Tooltip("Mesh ô màu trong tranh (cạnh đứng vuông để các ô khít nhau). Để trống thì dùng mesh ngồi của prefab nhân vật.")]
        public Mesh pictureCellMesh;
        [Range(0.8f, 1.15f), Tooltip("Bề rộng ô màu so với ô lưới; trên 1 để các ô chồng nhẹ, lấp khe ở mép bo.")]
        public float pictureCellFill = 0.94f;
        [Range(0.7f, 1f), Tooltip("Chiều sâu ô nhân vật ngồi so với bề rộng, dùng để tạo khe giữa các hàng.")]
        public float pictureCellDepthRatio = 0.84f;
        [Range(0f, 40f), Tooltip("Góc ngả ô tranh về phía camera (độ) để lộ mặt trước khối.")]
        public float pictureCellTilt = 0f;
        [Range(0.1f, 1.2f), Tooltip("Chiều cao ô màu so với kích thước ô lưới.")]
        public float pictureCellHeight = 0.24f;
        [Range(0, 0.25f), Tooltip("Pha trắng nhẹ để màu tranh dịu hơn.")]
        public float pictureColorSoftness = 0.08f;

        [Header("Intro")]
        [Tooltip("Nhân vật chạy từ ngoài màn hình vào tranh khi bắt đầu màn.")]
        public IntroSettings intro = new IntroSettings();
        [Tooltip("Nhân vật đã có đường ra hố: nhổm/đứng, thở, đung đưa, quay về khay chờ.")]
        public StandSettings stand = new StandSettings();
        [Header("Diễn khi chạy")]
        public RunSettings run = new RunSettings();

        [Header("Khay chờ")]
        [Min(1), Tooltip("Chiều sâu khay chờ theo đơn vị thế giới.")]
        public float dockTrayDepth = 2.35f;
        [Tooltip("Độ dời ban đầu của khay chờ về phía bàn (đơn vị thế giới). Lúc nạp màn khay tự dời thêm để hàng hố nằm giữa nền tranh và bàn khối.")]
        public float dockShiftZ;
        [Range(0.4f, 1.5f), Tooltip("Khay chờ rộng bằng khung tranh. Đây là khoảng tối thiểu từ tâm hốc ngoài cùng tới mép khay "
            + "(theo khoảng cách giữa hai hốc), chỉ dùng để nới khay khi tranh quá hẹp so với số hốc.")]
        public float dockTrayEdgePad = 0.5f;
        [Min(0.01f), Tooltip("Cỡ tham chiếu của hố trên khay, độc lập với số vị trí chờ.")]
        public float dockHoleSize = 1.26f;
        [Range(0.4f, 0.95f), Tooltip("Đường kính hố so với khoảng cách giữa các vị trí chờ.")]
        public float dockHoleFill = 0.68f;
        [Tooltip("Vật liệu chỉ ghi depth (shader HoleOut/Depth Mask) làm mặt khay vô hình quanh miệng hốc. Có thì miệng hốc hạ ngang mặt khay "
            + "và hố đậu lún vào lòng hốc được (phần dưới mặt khay bị che). Trống = hố nằm trên miệng hốc.")]
        public Material dockPitMask;
        [Range(0f, 1f), Tooltip("Độ lún của hố vào lòng hốc khi đậu (đơn vị thế giới); chỉ có tác dụng khi có dockPitMask.")]
        public float dockHoleSink = 0.2f;
        [Range(-0.5f, 0.5f), Tooltip("Dời chỗ hố đậu trên hốc về phía tranh (đơn vị thế giới, trước khi giãn khay): bù độ dày hố để hố nằm giữa miệng hốc trên màn hình.")]
        public float dockHoleSeatZ;
        [Range(0.4f, 0.95f), Tooltip("Đường kính hốc nền so với khoảng cách giữa các vị trí chờ.")]
        public float dockSocketFill = 0.72f;
        [Range(0.5f, 5f), Tooltip("Độ sâu lòng hốc chờ (nhân chiều cao mesh hốc, giữ nguyên mặt miệng). Lớn hơn = thấy nhiều thành sau hơn.")]
        public float dockPitDepth = 1f;
        [Tooltip("Bóng tròn dưới hốc chờ; tắt khi hốc khoét thẳng xuống nền (gờ mềm đã làm nền).")]
        public bool dockSocketShadow = true;
        [Tooltip("Ô đứng riêng dưới mỗi hốc chờ (dùng lớp đáy + mặt của khay bo góc, không dựng viền). Trống = không có ô.")]
        public TrayRig dockSlotTilePrefab;
        [Range(0, 1), Tooltip("Cạnh ô đứng so với khoảng cách giữa các vị trí chờ. 0 = tắt.")]
        public float dockSlotTileFill = 0.9f;
        [Range(0.02f, 0.5f), Tooltip("Bán kính bo góc ô đứng so với cạnh ô.")]
        public float dockSlotTileCorner = 0.16f;
        [Range(0, 0.2f), Tooltip("Dải đáy lộ quanh mặt ô (so với cạnh ô), tạo mép tối nhẹ như ô trên bàn.")]
        public float dockSlotTileEdge = 0.05f;
        [Min(0), Tooltip("Độ nhấc tối đa của hố trên đường bay vào khay chờ.")]
        public float dockFlightHeight = 0.9f;
        [Range(0, 60), Tooltip("Góc nghiêng tối đa của hố khi bay vòng như đĩa ném (độ). 0 = bay phẳng.")]
        public float holeFlightTilt = 22f;
        [Range(0, 3), Tooltip("Số vòng hố xoay quanh trục đứng trên đường bay (số nguyên để hố đáp xuống đúng chiều số đếm).")]
        public int holeFlightSpin = 1;
        [Range(0, 0.6f), Tooltip("Độ nén bẹp của hố lúc đập xuống khay (rồi nảy đàn hồi về cỡ chuẩn). 0 = không nén.")]
        public float holeSlamSquash = 0.34f;
        [Min(0), Tooltip("Độ lún của hốc trên khay khi hố đập xuống (đơn vị thế giới).")]
        public float dockSlamDip = 0.07f;
        [Range(0, 40), Tooltip("Số hạt bụi tỏa sát mặt khay khi hố đập xuống. 0 = tắt.")]
        public int holeSlamDust = 16;
        [Min(0), Tooltip("Tốc độ tỏa ra của bụi khi hố đập xuống khay.")]
        public float holeSlamDustSpeed = 3.2f;
        [Range(0, 0.4f), Tooltip("Biên độ nảy của các hố đang đậu ngay cạnh khi một hố đập xuống. 0 = tắt.")]
        public float holeSlamNeighborPunch = 0.06f;
        [Tooltip("Màu hốc trống cuối cùng ửng lên khi khay chỉ còn một chỗ.")]
        public Color dockWarnColor = new Color(0.55f, 0.14f, 0.2f);
        [Range(0, 1), Tooltip("Mức ửng màu cảnh báo tối đa. 0 = tắt.")]
        public float dockWarnStrength = 0.7f;
        [Min(0), Tooltip("Thời gian báo khay đầy khi khối chạm cổng: khối lắc ngang, viền khay chớp màu cảnh báo.")]
        public float dockFullAlertDuration = 0.4f;
        [Min(0.1f), Tooltip("Chu kỳ nhịp đỏ của các hốc khi khay đã kẹt (giây).")]
        public float dockJamPulsePeriod = 0.9f;
        [Range(0, 0.3f), Tooltip("Biên độ lắc ngang của khối khi khay đầy. 0 = không lắc.")]
        public float dockFullShake = 0.1f;
        [Range(0, 0.4f), Tooltip("Biên độ nảy của hố mỗi khi nhận một nhân vật.")]
        public float holeCatchPunch = 0.1f;
        [Range(0, 24), Tooltip("Số hạt sáng bắn lên từ miệng hố mỗi khi nhận một nhân vật. 0 = tắt.")]
        public int holeCatchSparks = 5;
        [Min(0), Tooltip("Tốc độ bắn lên của hạt khi nhân vật lọt hố.")]
        public float holeCatchSparkSpeed = 2.2f;
        [Min(0), Tooltip("Kích thước hạt khi nhân vật lọt hố.")]
        public float holeCatchSparkSize = 0.14f;
        [Tooltip("Hệ hạt billboard khi nhân vật lọt hố (Assets/03prefab/Gameplay/HoleCatchSparks); màu hố truyền qua startColor khi phát.")]
        public ParticleSystem holeCatchSparksPrefab;
        [Range(0, 120), Tooltip("Số mảnh vụn khối vuông văng ra khi thân khối đi qua cổng (cho một khối 1 ô). 0 = tắt.")]
        public int exitChips = 28;
        [Min(0), Tooltip("Tốc độ văng của mảnh vụn khi khối đi qua cổng.")]
        public float exitChipSpeed = 2.6f;
        [Min(0), Tooltip("Cạnh mảnh vụn, tính theo ô bàn.")]
        public float exitChipSize = 0.22f;
        [Tooltip("Hệ hạt mảnh vụn mesh hộp (Assets/03prefab/Gameplay/ExitChips); mỗi màu khối một bản, nhận bộ màu mặt của khối.")]
        public ParticleSystem exitChipsPrefab;
        [Tooltip("Hiệu ứng hút khối qua cổng (quầng miệng cổng, tia gai khe cắt, vệt tốc độ và hạt sáng hội tụ).")]
        public GateSuctionSettings gateSuction = new GateSuctionSettings();

        [Header("Chữ")]
        public TMP_FontAsset font;
        [Tooltip("Font số trên khối (sức chứa, lớp băng). Để trống thì dùng font chung.")]
        public TMP_FontAsset numberFont;

        [Header("Bàn")]
        public Material boardMaterial;
        public Material pictureMaterial;
        [Tooltip("Hiện khay lõm (đáy, mặt và viền) phía sau tranh.")]
        public bool showPictureTrayFill = true;
        [Tooltip("Mặt đất toon phía dưới toàn cảnh (Assets/03prefab/Gameplay/Ground). Trống = không có mặt đất, chỉ dùng nền gradient.")]
        public MeshRenderer groundPrefab;
        [Tooltip("Màu nhân riêng cho mặt nền.")]
        public Color groundTint = Color.white;
        [Tooltip("Mặt khay tranh/bàn khối/khay chờ.")]
        public Material trayMaterial;
        [Tooltip("Viền khay.")]
        public Material rimMaterial;
        [Range(0, 0.6f), Tooltip("Độ sáng tối đa (pha trắng) của cổng cùng màu khi đang kéo khối. 0 = tắt.")]
        public float gateDragHighlight = 0.3f;
        [Tooltip("Thời gian khối nâng lên/hạ xuống khi bắt đầu/kết thúc kéo (giây); 0 = tức thì.")]
        [Range(0, 0.3f)] public float blockLiftDuration = 0.1f;
        [Tooltip("Độ nảy khi nhấc/đặt khối (vượt quá rồi về); 0 = không nảy.")]
        [Range(0, 3f)] public float blockLiftBounce = 1.6f;
        [Tooltip("Độ bám khi khối trượt về ô sau khi thả (càng lớn càng nhanh, không phụ thuộc FPS).")]
        [Range(5, 60)] public float blockSettleSharpness = 28f;
        [Tooltip("Độ bám của khối theo vị trí kéo (làm mượt chỗ trượt dọc vật cản; càng lớn càng sát tay, không phụ thuộc FPS).")]
        [Range(10, 240)] public float blockDragSharpness = 180f;
        [Tooltip("Khối mới lên bàn (đầu màn, đợt mới) rơi thẳng xuống, nối nhau như domino: thời gian rơi của mỗi khối (giây); 0 = hiện ngay.")]
        [Range(0, 2f)] public float blockDropDuration = 0.4f;
        [Tooltip("Độ cao bắt đầu rơi (đơn vị thế giới, theo hướng vuông góc mặt bàn).")]
        [Range(0, 20f)] public float blockDropHeight = 4f;
        [Tooltip("Độ trễ rơi theo mỗi ô chéo tính từ góc bàn (giây).")]
        [Range(0, 0.3f)] public float blockDropStagger = 0.035f;
        [Tooltip("Góc nghiêng khối theo tốc độ kéo (độ trên mỗi đơn vị/giây); 0 = tắt.")]
        [Range(0, 6f)] public float blockTiltPerSpeed = 2.2f;
        [Tooltip("Góc nghiêng tối đa của khối khi kéo (độ).")]
        [Range(0, 20f)] public float blockTiltMax = 10f;
        [Tooltip("Độ cứng lò xo nghiêng: lớn thì bám nhanh, lắc ngắn.")]
        [Range(20, 600f)] public float blockTiltStiffness = 260f;
        [Tooltip("Độ tắt dần của lò xo nghiêng: nhỏ thì lắc nhiều nhịp như thạch.")]
        [Range(2, 40f)] public float blockTiltDamping = 11f;
        [Header("Bụi khi kéo khối")]
        [Tooltip("Phần bụi chạy từ prefab nhân vật, dùng chung kiểu hạt và chất liệu.")]
        public ParticleSystem blockMoveDustPrefab;
        [Range(0, 2f)] public float blockMoveDustScale = 0.65f;
        [Range(0, 12f), Tooltip("Số hạt phát khi khối đi được một ô. 0 = tắt.")]
        public float blockMoveDustDensity = 5f;
        [Min(0), Tooltip("Tốc độ tối thiểu để phát bụi, theo ô/giây.")]
        public float blockMoveDustMinSpeed = 0.08f;
        [Tooltip("Ô nền bàn khối, lát mỗi ô một sprite. Trống thì chỉ dùng mặt khay.")]
        public Sprite boardCellSprite;
        [Tooltip("Vỏ băng phủ khối đóng băng: nứt khi khối khác rời bàn, vỡ khi hết lớp.")]
        public IceSettings ice = new IceSettings();
        [Tooltip("Vỏ màu ngoài của khối 2 lớp / lõi lồng màu: bóc lớp ngoài khi qua cổng cùng màu để lộ lõi bên trong.")]
        public LayerSettings layer = new LayerSettings();
        [Tooltip("Particle phát khi khối bí ẩn lộ màu (VFX/BlockMechanics/Hidden/BurstSecret).")]
        public GameObject mysteryRevealEffect;
        [Range(0.1f, 3f), Tooltip("Tỉ lệ particle lộ màu so với một ô của bàn.")]
        public float mysteryEffectScale = 0.8f;
        [Tooltip("Mũi tên khắc chìm hai đầu trên khối chỉ trượt theo một trục.")]
        public AxisMarkSettings axisMark = new AxisMarkSettings();
        [Tooltip("Cổng khóa: ổ khóa đếm số khối còn phải rời bàn, bệ cổng tối màu tới khi mở.")]
        public GateLockSettings gateLock = new GateLockSettings();
        [Tooltip("Hiệu ứng sáng thân và viền 3D phát sáng khi chọn/kéo khối trên bàn.")]
        public SelectionHighlightSettings selectionHighlight = new SelectionHighlightSettings();

        [Header("UI")]
        [Tooltip("Sprite bo góc 9-slice cho panel và nút.")]
        public Sprite roundedSprite;
        [Tooltip("Màu nền cơ sở của màn chơi, camera dự phòng và màn chuyển scene.")]
        public Color backgroundColor = new Color(0.14901961f, 0.13333334f, 0.34509805f);

        [Header("Nền gameplay")]
        [Tooltip("Vầng sáng mềm ở tâm màn chơi (để trống cả hai texture nền để dùng lại gradient tròn).")]
        public Texture2D backgroundGlowTexture;
        public Vector2 backgroundGlowScale = new Vector2(1.18f, 1.06f);
        [Range(0f, 2f)] public float backgroundGlowStrength = 1.3f;
        [Tooltip("Dải chuyển sắc tối ở mép trên và mép dưới màn chơi.")]
        public Texture2D backgroundEdgeFadeTexture;
        [Range(0f, 0.5f)] public float backgroundTopFadeHeight = 0.23f;
        [Range(0f, 0.5f)] public float backgroundBottomFadeHeight = 0.21f;
        [Range(0f, 2f)] public float backgroundEdgeFadeStrength = 1f;
        [Tooltip("Dùng khi chưa gán texture nền.")]
        public Color backgroundCenterColor = new Color(0.20f, 0.13f, 0.38f);
        public Color backgroundEdgeColor = new Color(0.43f, 0.34f, 0.66f);
        public Vector2 backgroundCenter = new Vector2(0.5f, 0.5f);
        [Min(0.01f), Tooltip("Bán kính theo chiều ngắn màn hình; 0.5 bằng nửa chiều ngắn.")]
        public float backgroundRadius = 1.15f;
        [Range(0.1f, 4f), Tooltip("Số mũ của khoảng cách: lớn hơn giữ vùng tâm đậm rộng hơn.")]
        public float backgroundFalloff = 1.2f;

        [Header("Theme sáng")]
        [Tooltip("Màu nền và màu vật liệu khi người chơi chọn theme sáng (Preferences.LightTheme). Theme tối dùng các màu nền ở trên và vật liệu gốc.")]
        public ThemePalette lightTheme = new ThemePalette();

        [Tooltip("Ảnh 2D của theme tối (board dưới tranh, hố khay chờ, ảnh nền); trống thì giữ cách dựng mặc định.")]
        public ThemeArt darkArt = new ThemeArt();

        /// <summary>Ảnh 2D theo theme.</summary>
        public ThemeArt Art(bool light) => light ? lightTheme.art : darkArt;

        /// <summary>Màu nền cơ sở theo theme.</summary>
        public Color BackgroundColor(bool light) => light ? lightTheme.backgroundColor : backgroundColor;

        [Header("Màu")]
        public List<ColorVisual> colors = new List<ColorVisual>();

        public ColorVisual Get(string code)
        {
            foreach (var c in colors) if (c.code == code) return c;
            return colors.Count > 0 ? colors[0] : null;
        }

        /// <summary>Cùng một material cho ô tranh và nhân vật đứng, chạy, nhảy.</summary>
        public Material GetCharacterMaterial(string code)
        {
            var look = Get(code);
            return useSeatedMaterial && look?.seated ? look.seated : look?.agent;
        }

        public BoardBlockRig GetBoardBlock(int w, int h, BlockShape shape = BlockShape.Rectangle) =>
            GetBoardBlock(w, h, shape, out _);

        public BoardBlockRig GetBoardBlock(int w, int h, BlockShape shape, out int prefabQuarterTurns)
        {
            prefabQuarterTurns = 0;
            var frame = BlockData.FrameOf(shape, 0);
            if (frame.HasValue)
            {
                bool same = frame.Value.w == w && frame.Value.h == h;
                bool swapped = frame.Value.w == h && frame.Value.h == w;
                if (!same && !swapped) return null;
                return shape == BlockShape.L ? lBoardBlock : shape == BlockShape.T ? tBoardBlock : plusBoardBlock;
            }
            foreach (var b in boardBlocks) if (b && b.size.x == w && b.size.y == h) return b;
            foreach (var b in boardBlocks)
                if (b && b.size.x == h && b.size.y == w) { prefabQuarterTurns = 1; return b; }
            return null;
        }
    }
}
