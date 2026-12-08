using System.Collections.Generic;
using HoleOut.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Điểm vào của scene chơi: nạp màn, chạy vòng lặp mô phỏng → view → HUD mỗi frame và nối các phần:
    /// <see cref="BoardInput"/> (kéo khối), <see cref="BoosterController"/> (booster),
    /// <see cref="CameraFitter"/> (căn camera). Luật chơi nằm ở <see cref="GameSimulation"/>.
    /// </summary>
    public class GameController : MonoBehaviour
    {
        [Tooltip("Thứ tự màn của chiến dịch (dùng chung với Home và Level Editor).")]
        [SerializeField] CampaignSO campaign;
        // Bản sao chạy của danh sách màn; chơi thử từ Level Editor có thể chèn thêm mà không sửa asset.
        List<LevelSO> levels = new List<LevelSO>();
        [Tooltip("Tên scene Home để quay về từ Cài đặt.")]
        [SerializeField] string homeScene = "Home";
        [SerializeField] SceneFade sceneFade;
        [SerializeField] VisualsSO visuals;
        [SerializeField] Camera viewCamera;
        [SerializeField] GameplayBackdrop backdrop;
        [SerializeField] int seed = 1;
        [Tooltip("Giới hạn bước thời gian mỗi frame (giây).")]
        [SerializeField] float maxStep = 0.05f;
        [Tooltip("Góc nghiêng camera (độ).")]
        [SerializeField] float cameraPitch = 55f;
        [SerializeField, Range(0, 1), Tooltip("Mức dựng bàn khối về phía camera: 0 nằm phẳng như tranh, 1 thẳng mặt camera.")]
        float boardUpright = 1f;
        [SerializeField, Range(1, 90), Tooltip("Góc nhìn giữ cho khay chờ (độ): khi camera thấp hơn góc này, khay nằm phẳng nhưng giãn chiều sâu để khay và hố không bị dẹt.")]
        float dockViewPitch = 55f;
        [Tooltip("Phóng to/thu nhỏ bàn khối so với tranh (quanh mép trên của bàn). 1 = kích thước dựng sẵn.")]
        [SerializeField, Range(0.6f, 1.6f)] float boardScale = 1.1f;
        [Tooltip("Cỡ bàn nhỏ nhất khi bố cục tự co bàn theo tỉ lệ tranh/bàn.")]
        [SerializeField, Range(0.6f, 1.6f)] float minBoardScale = 0.85f;
        [Tooltip("Cỡ bàn lớn nhất khi bố cục tự phóng bàn để lấp phần chiều cao dành cho khay chờ và bàn.")]
        [SerializeField, Range(0.6f, 2.5f)] float maxBoardScale = 2f;
        [Tooltip("Tỉ lệ bề ngang bàn, khay chờ và khe hở giữa các phần trên màn hình.")]
        [SerializeField] ScreenLayoutSettings screenLayout = ScreenLayoutSettings.Default;
        [SerializeField, Range(0, 1), Tooltip("Mức giãn hàng tranh bù góc nhìn chéo: 0 giữ nguyên, 1 để ô tranh hiện vuông trên màn hình.")]
        float pictureSquareness = 1f;
        [Tooltip("Tốc độ tối đa khối đuổi theo tay khi kéo (ô/giây). Khi hết vướng, khối trượt tới tay thay vì nhảy ngay.")]
        [SerializeField, Min(1)] float dragFollowSpeed = 40f;
        [Tooltip("Chạm vào chỗ trống trên bàn vẫn chọn khối gần nhất nếu cách mép khối không quá bán kính này (ô). 0 = chỉ chọn khi chạm trúng khối.")]
        [SerializeField, Min(0)] float pickRadius = 0.6f;
        [SerializeField, Tooltip("Chữ khen bật lên khi một hố đầy (tùy chọn).")] PraisePopup praise;
        [Tooltip("Chờ sau khi thắng rồi mới hiện bảng, để hiệu ứng hố cuối diễn xong (giây).")]
        [SerializeField, Min(0)] float winPanelDelay = 0.3f;
        [Tooltip("Chờ từ lúc bàn sạch tới khi đợt khối kế tiếp xuất hiện (giây).")]
        [SerializeField, Min(0)] float waveDelay = 1.2f;
        [Tooltip("Cấu hình coin thưởng và giá booster. Trống thì bảng thắng chỉ có Màn tiếp/Chơi lại.")]
        [SerializeField] EconomySO economy;
        [Tooltip("Màn mở khóa và số lượt tặng ban đầu của từng booster.")]
        [SerializeField] List<BoosterSettings> boosters = new List<BoosterSettings>
        {
            new BoosterSettings(BoosterType.Magnet, 5, 2),
            new BoosterSettings(BoosterType.Lift, 7, 2),
            new BoosterSettings(BoosterType.ExtraSlot, 9, 2),
        };
        [SerializeField] GameHud _hud;
        [Tooltip("Âm thanh và rung theo sự kiện (tùy chọn).")]
        [SerializeField] GameFeedback _feedback;
        [Tooltip("Layer trống, chỉ dùng tạm khi chụp khối/cổng được làm sáng trong hướng dẫn.")]
        [SerializeField] string tutorialFocusLayer = "TutorialFocus";
        [Tooltip("Số màn đầu có gợi ý tay kéo khi người chơi không chạm bàn.")]
        [SerializeField, Min(0)] int idleHintLevels = 3;
        [Tooltip("Số màn tính từ màn mở khóa booster / màn đầu có cơ chế mà vẫn hiện giới thiệu; tới màn sau đó thì bỏ qua giới thiệu.")]
        [SerializeField, Min(1)] int introLevelWindow = 2;
        [Tooltip("Số giây không chạm bàn trước khi hiện gợi ý tay kéo.")]
        [SerializeField, Min(0.5f)] float idleHintDelay = 5f;
        [Tooltip("Giới hạn thời gian mặc định của màn (giây) khi màn không đặt riêng; 0 = không giới hạn.")]
        [SerializeField, Min(0)] float defaultTimeLimit = 180f;
        [Tooltip("Số giây cộng thêm khi hết giờ và chọn chơi tiếp (một lần mỗi màn, qua quảng cáo thưởng).")]
        [SerializeField, Min(1)] float extraTimeSeconds = 30f;

        /// <summary>Khóa SessionState: GUID màn Level Editor yêu cầu chơi thử ở lần Play kế tiếp.</summary>
        public const string EditorTestLevelKey = "HoleOut.EditorTestLevel";

        GameSimulation _sim;
        GameView _view;
        VisualsSO _activeVisuals;
        BoardInput _input;
        BoosterController _boosters;
        BoosterIntro _boosterIntro;
        MechanicIntro _mechanicIntro;
        DragTutorial _tutorial;
        IdleDragHint _idleHint;
        CameraFitter _cameraFitter;
        int _levelIndex;
        int _runId;
        // Màn (đếm từ 1) đầu tiên trong danh sách có từng cơ chế khối: chỉ giới thiệu cơ chế quanh màn này.
        readonly Dictionary<BlockMechanic, int> _mechanicIntroLevel = new Dictionary<BlockMechanic, int>();
        // Đợt chờ báo khi khối đã rơi xong lên bàn; 0 = không có.
        int _waveToAnnounce;
        LevelOutcome _outcome;
        readonly LevelTimer _timer = new LevelTimer();
        float _wonAt = -1;
        // Bảng thắng nạp bất đồng bộ: chỉ gọi hiện một lần, tránh phát lại pháo giấy mỗi frame khi popup chưa nạp xong.
        bool _wonShown;
        bool _skipWinDelay;
        bool _claiming;
        bool _levelTiersSent;
        Coroutine _autoSolve;
        WinReward Reward => _outcome.Reward;

        public GameSimulation Simulation => _sim;
        public LevelSO CurrentLevel => levels.Count > 0 ? levels[_levelIndex] : null;
        public int RunId => _runId;

        void Awake()
        {
            if (visuals == null) { Debug.LogError("[HoleOut] Chưa gán VisualsSO (Tools/HoleOut/Build Visuals)."); enabled = false; return; }
            if (!viewCamera || !_hud)
            {
                Debug.LogError("[HoleOut] Chưa gán camera hoặc HUD cho controller.", this);
                enabled = false;
                return;
            }
            _input = new BoardInput(viewCamera, dragFollowSpeed, pickRadius);
            int focusLayer = LayerMask.NameToLayer(tutorialFocusLayer);
            _boosters = new BoosterController(boosters, _hud, _input, viewCamera, focusLayer);
            _boosterIntro = new BoosterIntro(_hud, _boosters);
            _mechanicIntro = new MechanicIntro(_hud, viewCamera, focusLayer);
            _tutorial = new DragTutorial(_hud, viewCamera, focusLayer);
            _idleHint = new IdleDragHint(_hud, viewCamera);
            _cameraFitter = new CameraFitter(viewCamera, _hud);
            _outcome = new LevelOutcome(economy, CoinWallet.Shared);

            _hud.Init();
            _hud.OnPrev = () => LoadLevel(_levelIndex - 1);
            _hud.OnNext = () => LoadLevel(_levelIndex + 1);
            _hud.OnSelectLevel = LoadLevel;
            _hud.OnClaim = Claim;
            _boosters.Price = t => economy ? economy.Price(t) : 0;
            _hud.OnRetry = () => LoadLevel(_levelIndex);
            _hud.OnHome = () => SceneLoader.Load(homeScene, sceneFade, visuals ? visuals.BackgroundColor(Preferences.LightTheme) : Color.black);
            _hud.OnContinue = () =>
            {
                if (!_sim.TryContinueWithExtraSlot()) return;
                _outcome.ClearJam();
                _hud.HidePanel();
            };
            _hud.OnExtendTime = ExtendTime;
            _hud.OnBooster = _boosters.Press;
            _hud.OnBoosterCancel = _boosters.CancelPending;
            if (_feedback) _hud.OnButtonClick = _feedback.PlayButtonClick;
            viewCamera.backgroundColor = visuals.BackgroundColor(Preferences.LightTheme);
            if (backdrop) backdrop.Apply(visuals);
        }

        public CampaignSO Campaign => campaign;

        /// <summary>Hết giờ: xem quảng cáo thưởng để cộng giờ và chơi tiếp.</summary>
        void ExtendTime()
        {
            if (!_timer.CanExtend) return;
            // Callback quảng cáo chỉ được gia hạn đúng lượt chơi đã yêu cầu, kể cả khi người chơi đã nạp lại màn.
            int runId = _runId;
            RewardedAds.ShowRewarded("extra_time", watched =>
            {
                if (!watched || runId != _runId || !_timer.TryExtend(extraTimeSeconds)) return;
                _outcome.ClearJam();
                _hud.HidePanel();
            });
        }

        /// <summary>Nhận thưởng thắng (x2 qua quảng cáo thưởng) rồi sang màn tiếp.</summary>
        void Claim(bool doubled)
        {
            if (_claiming || !Reward.CanClaim) return;
            _claiming = true;
            int runId = _runId;
            if (!doubled) { Finish(false); return; }
            RewardedAds.ShowRewarded("win_double", watched => { if (runId == _runId) Finish(watched); });

            void Finish(bool asDouble)
            {
                // Sang màn tiếp chỉ khi coin đã bay xong về bộ đếm.
                if (Reward.Claim(asDouble) > 0)
                    _hud.PlayCoinGain(asDouble, () => { if (runId == _runId) LoadLevel(_levelIndex + 1); });
                else
                    LoadLevel(_levelIndex + 1);
            }
        }

        void Start()
        {
            levels = campaign ? new List<LevelSO>(campaign.levels) : new List<LevelSO>();
#if UNITY_EDITOR
            // Chơi thử từ Level Editor: chỉ áp dụng một lần, danh sách màn trong Play Mode không được lưu lại.
            string testGuid = UnityEditor.SessionState.GetString(EditorTestLevelKey, "");
            if (testGuid.Length > 0)
            {
                UnityEditor.SessionState.EraseString(EditorTestLevelKey);
                var test = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelSO>(UnityEditor.AssetDatabase.GUIDToAssetPath(testGuid));
                if (test != null)
                {
                    int index = levels.IndexOf(test);
                    if (index < 0) { levels.Insert(0, test); index = 0; }
                    LoadLevel(index);
                    return;
                }
            }
#endif
            if (levels.Count == 0) { Debug.LogWarning("[HoleOut] Chưa gán level nào."); return; }
            int first = PlayerProgress.ResolveIndex(levels.ConvertAll(l => l ? l.name : ""));
            LoadLevel(first);
            if (!PlayerProgress.HasSave) PlayerProgress.SaveNext(first, CurrentLevel.name);
            CoinWallet.Shared.EnsureSaved();
        }

        void OnDestroy()
        {
            _tutorial?.End();
            _mechanicIntro?.End();
            _idleHint?.End();
            _view?.Dispose();
        }

        public void LoadLevel(int index)
        {
            _levelIndex = ((index % levels.Count) + levels.Count) % levels.Count;
            StopAutoSolve();
            if (_mechanicIntroLevel.Count == 0) FindMechanicIntroLevels();
            // Danh sách màn chỉ đổi trong Start trước lần nạp đầu tiên.
            if (!_levelTiersSent) { _hud.SetLevelTiers(levels.ConvertAll(l => l ? l.targetTier : "")); _levelTiersSent = true; }
            _runId++;
            _input.Reset();
            var level = levels[_levelIndex];
            var levelVisuals = level.visuals ? level.visuals : visuals;
            if (_activeVisuals != levelVisuals)
            {
                _view?.Dispose();
                _activeVisuals = levelVisuals;
                _view = new GameView(transform, _activeVisuals);
                viewCamera.backgroundColor = _activeVisuals.BackgroundColor(Preferences.LightTheme);
                if (backdrop) backdrop.Apply(_activeVisuals);
            }
            // Đặt trước khi tạo mô phỏng: bố cục tranh đọc hệ số này lúc khởi tạo.
            DefaultBoardLayout.RowStretch = Mathf.Lerp(1f, 1f / Mathf.Sin(cameraPitch * Mathf.Deg2Rad), pictureSquareness);
            _sim = new GameSimulation(level.data, seed, screenLayout.CreatePictureLayout(level.data));
            _outcome.Reset();
            _claiming = false;
            _wonAt = -1;
            _wonShown = false;
            _skipWinDelay = false;
            _timer.Begin(level.timeLimit > 0 ? level.timeLimit : defaultTimeLimit);
            BoardSpace.SetLean(boardUpright * (90 - cameraPitch), cameraPitch, boardScale);
            float dockStretch = Mathf.Max(1, Mathf.Sin(dockViewPitch * Mathf.Deg2Rad) / Mathf.Max(0.01f, Mathf.Sin(cameraPitch * Mathf.Deg2Rad)));
            float dockFarEdge = DockView.FarEdgeZ(_activeVisuals.dockTrayDepth);
            float dockShift = _activeVisuals.dockShiftZ;
            BoardSpace.SetDockStretch(dockStretch, dockFarEdge, dockShift);
            _view.SetDockWidthFraction(screenLayout.dockWidthFraction, screenLayout.boardWidthFraction);
            _view.SetDockMinBoardWidth(screenLayout.dockMinBoardWidth);
            _view.Bind(_sim);
            // Chia vùng chơi giữa tranh và khay + bàn theo screenLayout; bàn chạm lề vuốt thì tranh nhận phần dư.
            float fitted = Mathf.Clamp(boardScale * _cameraFitter.BoardScaleFactor(_view, cameraPitch, screenLayout), minBoardScale, maxBoardScale);
            if (Mathf.Abs(fitted - BoardSpace.Scale) > 0.01f)
            {
                BoardSpace.SetLean(boardUpright * (90 - cameraPitch), cameraPitch, fitted);
                _view.Bind(_sim);
            }
            _boosters.Bind(_sim, _view, _levelIndex + 1);
            // Hướng dẫn màn đầu: tay chỉ và làm nổi khối/cổng tới khi khối đầu tiên ra cổng.
            _tutorial.Begin(level, _sim, _view);
            _idleHint.Begin(_levelIndex < idleHintLevels, idleHintDelay, _sim, level.solution);
            _hud.HidePanel();
            _hud.SetLevel(_levelIndex + 1);
            // Màn mở khóa booster: bảng giới thiệu, icon bay về thanh, rồi chỉ người chơi bấm dùng thử.
            _boosterIntro.End();
            _mechanicIntro.End();
            var unlocked = _boosters.TakeUnlock(introLevelWindow);
            if (unlocked.HasValue) _boosterIntro.Begin(unlocked.Value, _sim);
            else if (!_tutorial.Active) _mechanicIntro.Begin(_sim, _view, level.solution, MechanicIntroDue);
            _sim.WaveDelay = waveDelay;
            _waveToAnnounce = 1;
            UpdateHud();
            _cameraFitter.Fit(_view, cameraPitch, screenLayout);
        }

        /// <summary>Cơ chế chỉ được giới thiệu từ màn đầu tiên có nó tới hết <see cref="introLevelWindow"/> màn; nhảy tới màn xa hơn thì bỏ qua.</summary>
        bool MechanicIntroDue(BlockMechanic mechanic)
        {
            int level = _levelIndex + 1;
            return _mechanicIntroLevel.TryGetValue(mechanic, out int first) && level >= first && level - first < introLevelWindow;
        }

        void FindMechanicIntroLevels()
        {
            _mechanicIntroLevel.Clear();
            var blocks = new List<BlockData>();
            for (int i = 0; i < levels.Count; i++)
            {
                if (!levels[i] || levels[i].data == null) continue;
                blocks.Clear();
                foreach (var wave in levels[i].data.waves) blocks.AddRange(wave.blocks);
                // Dùng chung luật phát hiện của phần giới thiệu, coi các cơ chế đã gặp ở màn trước là đã biết.
                BlockMechanic? m;
                while ((m = MechanicIntro.DetectUnannounced(blocks, x => _mechanicIntroLevel.ContainsKey(x))).HasValue)
                    _mechanicIntroLevel[m.Value] = i + 1;
            }
        }

        /// <summary>Màn nhiều đợt: báo số đợt sau khi khối của đợt đó rơi xong lên bàn.</summary>
        void AnnounceWave(int wave)
        {
            int total = _sim.Board.WaveTotal;
            if (total > 1) _hud.ShowNotice($"Wave {wave}/{total}");
        }

        void Update()
        {
            if (_sim == null) return;
            HandleInput();
            if (_sim.DraggingBlockId >= 0) _timer.Start();
            // Giờ bắt đầu từ lần kéo khối đầu tiên và chỉ chạy khi người chơi thao tác được: không tính lúc nhân vật vào tranh, có bảng che hay đang hướng dẫn.
            _timer.Tick(Time.deltaTime, _boosters.BoardInputOpen && !_tutorial.Active && !_mechanicIntro.Active);
            using (SimMarker.Auto()) _sim.Step(Mathf.Min(Time.deltaTime, maxStep));
            var events = _sim.Events;
            using (EventsMarker.Auto()) _view.ProcessEvents(events);
            // Duyệt theo chỉ số: foreach trên IReadOnlyList đóng hộp enumerator mỗi frame.
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Type == GameEventType.WaveSpawned) _waveToAnnounce = e.Value;
                // Hướng dẫn kéo đã tự khen ở hố đầu nên không khen chồng.
                else if (e.Type == GameEventType.HoleClosing && praise && !_tutorial.Active) praise.Show();
            }
            // Booster chờ chạm mục tiêu sẽ đè lớp tối của hướng dẫn trong Refresh, nên hướng dẫn không cần tự ẩn.
            _tutorial.Tick(_sim.Events, _boosters.BoardInputOpen);
            _mechanicIntro.Tick(_sim.Events, _boosters.BoardInputOpen, _view.BlocksDropping);
            _idleHint.Tick(_input.IsPressing || _sim.DraggingBlockId >= 0, _boosters.BoardInputOpen, _tutorial.Active || _mechanicIntro.Active);
            if (_feedback) _feedback.Process(_sim.Events, _sim.Dock);
            _sim.ClearEvents();
            using (RenderMarker.Auto()) _view.Render(Time.time, viewCamera.transform.rotation);
            if (_waveToAnnounce > 0 && !_view.BlocksDropping)
            {
                AnnounceWave(_waveToAnnounce);
                _waveToAnnounce = 0;
            }
            using (HudMarker.Auto()) UpdateHud();
            // Sau UpdateHud: lớp tối chỉ nút booster không bị lớp tối chờ mục tiêu của booster đè mất.
            _boosterIntro.Tick(_boosters.BoardInputOpen);
        }

        // Nhãn trong Unity Profiler cho các bước chính của vòng lặp; không tốn gì khi Profiler không ghi.
        static readonly ProfilerMarker SimMarker = new ProfilerMarker("HoleOut.Sim.Step");
        static readonly ProfilerMarker EventsMarker = new ProfilerMarker("HoleOut.View.Events");
        static readonly ProfilerMarker RenderMarker = new ProfilerMarker("HoleOut.View.Render");
        static readonly ProfilerMarker HudMarker = new ProfilerMarker("HoleOut.Hud");

        void LateUpdate()
        {
            if (_sim != null && _cameraFitter.ScreenChanged) _cameraFitter.Fit(_view, cameraPitch, screenLayout);
        }

        void UpdateHud()
        {
            _boosters.Refresh();
            _hud.SetTime(_timer.Remaining, _timer.Enabled);
            if (_sim.Status == GameStatus.Won && !_hud.PanelVisible)
            {
                if (_wonAt < 0)
                {
                    _wonAt = Time.time;
                    int next = (_levelIndex + 1) % levels.Count;
                    _outcome.TryRecordWin(_levelIndex + 1, next, levels[next] ? levels[next].name : null, CurrentLevel.targetTier);
                }
                if (!_wonShown && (_skipWinDelay || Time.time - _wonAt >= winPanelDelay))
                {
                    _wonShown = true;
                    _hud.ShowWon(Reward.Coins, Reward.DoubledCoins);
                }
            }
            else if (_sim.Status == GameStatus.Jammed && !_hud.PanelVisible && _outcome.TryRecordJam())
                _hud.ShowJammed(_sim.Dock.CanAddSlot, DockColors());
            else if (_timer.Expired && _sim.Status == GameStatus.Playing && !_hud.PanelVisible && _outcome.TryRecordJam())
                _hud.ShowTimeUp(Mathf.RoundToInt(extraTimeSeconds), _timer.CanExtend);
        }

        /// <summary>Màu hố đang chiếm từng chỗ trên khay (gồm hố đang bay tới); chỗ trống là <see cref="Color.clear"/>.</summary>
        Color[] DockColors()
        {
            var dock = _sim.Dock;
            var colors = new Color[dock.SlotCount];
            void Fill(System.Collections.Generic.List<Hole> holes)
            {
                foreach (var hole in holes)
                {
                    if (hole.SlotIndex < 0 || hole.SlotIndex >= colors.Length) continue;
                    var visual = _activeVisuals ? _activeVisuals.Get(hole.Color) : null;
                    colors[hole.SlotIndex] = visual != null ? visual.color : Color.white;
                }
            }
            Fill(dock.Docked);
            Fill(dock.Flying);
            return colors;
        }

        /// <summary>Kết thúc màn theo hướng thắng ngay (dùng cho bảng công cụ kiểm thử).</summary>
        public bool ForceWin()
        {
            if (_sim == null || _sim.Status != GameStatus.Playing || _timer.Expired) return false;
            if (!_sim.ForceWin()) return false;
            _skipWinDelay = true;
            CancelOverlays();
            return true;
        }

        /// <summary>Kết thúc màn theo hướng hết chỗ trên khay ngay (dùng cho bảng công cụ kiểm thử).</summary>
        public bool ForceLose()
        {
            if (_sim == null || _sim.Status != GameStatus.Playing || _timer.Expired) return false;
            if (!_sim.ForceJam()) return false;
            CancelOverlays();
            return true;
        }

        /// <summary>Đưa đồng hồ màn chơi về hết giờ ngay (dùng cho bảng công cụ kiểm thử).</summary>
        public bool ForceTimeUp()
        {
            if (_sim == null || _sim.Status != GameStatus.Playing || _timer.Expired) return false;
            if (!_timer.Expire()) return false;
            CancelOverlays();
            return true;
        }

        /// <summary>Chơi lại màn hiện tại từ đầu rồi tự kéo theo lời giải lưu trong màn (dùng cho bảng công cụ kiểm thử).</summary>
        public bool AutoSolve(float cellSeconds)
        {
            var solution = CurrentLevel ? CurrentLevel.solution : null;
            if (solution == null || !solution.HasSteps) { Debug.LogWarning("[Solve] Màn này chưa có lời giải."); return false; }
            LoadLevel(_levelIndex);
            CancelOverlays();
            _autoSolve = StartCoroutine(SolutionPlayback.Play(_sim, solution, () => _boosters.BoardInputOpen, cellSeconds));
            return true;
        }

        void StopAutoSolve()
        {
            if (_autoSolve != null) StopCoroutine(_autoSolve);
            _autoSolve = null;
            _sim?.CancelDrag();
        }

        /// <summary>Thu hồi thao tác và hướng dẫn trước khi công cụ kiểm thử chuyển màn sang kết quả.</summary>
        void CancelOverlays()
        {
            _input.Cancel(_sim);
            _boosters.CancelPending();
            _tutorial.End();
            _mechanicIntro.End();
            _boosterIntro.End();
            _idleHint.End();
            _hud.HidePanel();
        }

        void HandleInput()
        {
            // Khoá thao tác khi nhân vật còn đang chạy vào tranh hoặc có bảng che bàn chơi.
            if (!_boosters.BoardInputOpen)
            {
                if (_input.IsPressing) { _input.Cancel(_sim); _boosters.CancelPending(); }
                return;
            }
            // Hướng dẫn đang phủ tối cả bàn (xem nhân vật chạy về hố, chỉ nút booster): không cho kéo khối dưới lớp tối.
            if (_tutorial.BlocksBoard || _boosterIntro.BlocksBoard)
            {
                if (_input.IsPressing) _input.Cancel(_sim);
                return;
            }

            var pointer = Pointer.current;
            if (pointer == null) return;
            var screen = pointer.position.ReadValue();
            if (_boosters.HasPending)
            {
                if (pointer.press.wasPressedThisFrame && !OverUi()) _boosters.HandleTarget(screen);
                return;
            }
            _input.Tick(_sim, _view, pointer, screen, pointer.press.wasPressedThisFrame && OverUi());
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus && _input != null && _input.IsPressing) { _input.Cancel(_sim); _boosters.CancelPending(); }
        }

        static bool OverUi()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }
    }
}
