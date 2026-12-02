using System.Collections.Generic;
using HoleOut.Core;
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
        [Tooltip("Phóng to/thu nhỏ bàn khối so với tranh (quanh mép trên của bàn). 1 = kích thước dựng sẵn.")]
        [SerializeField, Range(0.6f, 1.6f)] float boardScale = 0.9f;
        [Tooltip("Tỉ lệ bề ngang bàn, khay chờ và khe hở giữa các phần trên màn hình.")]
        [SerializeField] ScreenLayoutSettings screenLayout = ScreenLayoutSettings.Default;
        [SerializeField, Range(0, 1), Tooltip("Mức giãn hàng tranh bù góc nhìn chéo: 0 giữ nguyên, 1 để ô tranh hiện vuông trên màn hình.")]
        float pictureSquareness = 1f;
        [Tooltip("Tốc độ tối đa khối đuổi theo tay khi kéo (ô/giây). Khi hết vướng, khối trượt tới tay thay vì nhảy ngay.")]
        [SerializeField, Min(1)] float dragFollowSpeed = 40f;
        [SerializeField, Tooltip("Chữ khen bật lên khi một hố đầy (tùy chọn).")] PraisePopup praise;
        [Tooltip("Chờ sau khi thắng rồi mới hiện bảng, để hiệu ứng hố cuối diễn xong (giây).")]
        [SerializeField, Min(0)] float winPanelDelay = 0.8f;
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
        [Tooltip("Số giây không chạm bàn trước khi hiện gợi ý tay kéo.")]
        [SerializeField, Min(0.5f)] float idleHintDelay = 5f;

        /// <summary>Khóa SessionState: GUID màn Level Editor yêu cầu chơi thử ở lần Play kế tiếp.</summary>
        public const string EditorTestLevelKey = "HoleOut.EditorTestLevel";

        GameSimulation _sim;
        GameView _view;
        VisualsSO _activeVisuals;
        BoardInput _input;
        BoosterController _boosters;
        BoosterIntro _boosterIntro;
        DragTutorial _tutorial;
        IdleDragHint _idleHint;
        CameraFitter _cameraFitter;
        int _levelIndex;
        int _runId;
        // Đợt chờ báo khi khối đã rơi xong lên bàn; 0 = không có.
        int _waveToAnnounce;
        // Câu giới thiệu cơ chế khối mới của màn, báo sau khi khối rơi xong; null = không có.
        string _mechanicIntro;
        LevelOutcome _outcome;
        float _wonAt = -1;
        // Bảng thắng nạp bất đồng bộ: chỉ gọi hiện một lần, tránh phát lại pháo giấy mỗi frame khi popup chưa nạp xong.
        bool _wonShown;
        bool _claiming;
        WinReward Reward => _outcome.Reward;

        public GameSimulation Simulation => _sim;
        public LevelSO CurrentLevel => levels.Count > 0 ? levels[_levelIndex] : null;
        public int RunId => _runId;

        void Awake()
        {
            if (visuals == null) { Debug.LogError("[HoleOut] Chưa gán HoleOutVisualsSO (Tools/HoleOut/Build Visuals)."); enabled = false; return; }
            if (!viewCamera || !_hud)
            {
                Debug.LogError("[HoleOut] Chưa gán camera hoặc HUD cho controller.", this);
                enabled = false;
                return;
            }
            _input = new BoardInput(viewCamera, dragFollowSpeed);
            int focusLayer = LayerMask.NameToLayer(tutorialFocusLayer);
            _boosters = new BoosterController(boosters, _hud, _input, viewCamera, focusLayer);
            _boosterIntro = new BoosterIntro(_hud, _boosters);
            _tutorial = new DragTutorial(_hud, viewCamera, focusLayer);
            _idleHint = new IdleDragHint(_hud, viewCamera);
            _cameraFitter = new CameraFitter(viewCamera, _hud);
            _outcome = new LevelOutcome(economy, CoinWallet.Shared);

            _hud.Init();
            _hud.OnPrev = () => LoadLevel(_levelIndex - 1);
            _hud.OnNext = () => LoadLevel(_levelIndex + 1);
            _hud.OnClaim = Claim;
            _boosters.Price = t => economy ? economy.Price(t) : 0;
            _hud.OnRetry = () => LoadLevel(_levelIndex);
            _hud.OnHome = () => SceneLoader.Load(homeScene, visuals ? visuals.backgroundColor : Color.black, _hud.LevelFont);
            _hud.OnContinue = () =>
            {
                if (!_sim.TryContinueWithExtraSlot()) return;
                _outcome.ClearJam();
                _hud.HidePanel();
            };
            _hud.OnBooster = _boosters.Press;
            _hud.OnBoosterCancel = _boosters.CancelPending;
            if (_feedback) _hud.OnButtonClick = _feedback.PlayButtonClick;
            viewCamera.backgroundColor = visuals.backgroundColor;
            if (backdrop) backdrop.Apply(visuals);
        }

        public CampaignSO Campaign => campaign;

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
            _idleHint?.End();
            _view?.Dispose();
        }

        public void LoadLevel(int index)
        {
            _levelIndex = ((index % levels.Count) + levels.Count) % levels.Count;
            _runId++;
            _input.Reset();
            var level = levels[_levelIndex];
            var levelVisuals = level.visuals ? level.visuals : visuals;
            if (_activeVisuals != levelVisuals)
            {
                _view?.Dispose();
                _activeVisuals = levelVisuals;
                _view = new GameView(transform, _activeVisuals);
                viewCamera.backgroundColor = _activeVisuals.backgroundColor;
                if (backdrop) backdrop.Apply(_activeVisuals);
            }
            // Đặt trước khi tạo mô phỏng: bố cục tranh đọc hệ số này lúc khởi tạo.
            DefaultBoardLayout.RowStretch = Mathf.Lerp(1f, 1f / Mathf.Sin(cameraPitch * Mathf.Deg2Rad), pictureSquareness);
            _sim = new GameSimulation(level.data, seed, screenLayout.CreatePictureLayout(level.data));
            _outcome.Reset();
            _claiming = false;
            _wonAt = -1;
            _wonShown = false;
            BoardSpace.SetLean(boardUpright * (90 - cameraPitch), cameraPitch, boardScale);
            _view.SetDockWidthFraction(screenLayout.dockWidthFraction, screenLayout.boardWidthFraction);
            _view.Bind(_sim);
            _boosters.Bind(_sim, _view, _levelIndex + 1);
            // Hướng dẫn màn đầu: tay chỉ và làm nổi khối/cổng tới khi khối đầu tiên ra cổng.
            _tutorial.Begin(level, _sim, _view);
            _idleHint.Begin(_levelIndex < idleHintLevels, idleHintDelay, _sim, level.solution);
            _hud.HidePanel();
            _hud.SetLevel(_levelIndex + 1);
            // Màn mở khóa booster: bảng giới thiệu, icon bay về thanh, rồi chỉ người chơi bấm dùng thử.
            _boosterIntro.End();
            var unlocked = _boosters.TakeUnlock();
            if (unlocked.HasValue) _boosterIntro.Begin(unlocked.Value, _sim);
            _sim.WaveDelay = waveDelay;
            _waveToAnnounce = 1;
            _mechanicIntro = MechanicIntro.For(levels, _levelIndex);
            UpdateHud();
            _cameraFitter.Fit(_view, cameraPitch, screenLayout);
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
            _sim.Step(Mathf.Min(Time.deltaTime, maxStep));
            _view.ProcessEvents(_sim.Events);
            foreach (var e in _sim.Events)
            {
                if (e.Type == GameEventType.WaveSpawned) _waveToAnnounce = e.Value;
                else if (e.Type == GameEventType.HoleClosing && praise) praise.Show();
            }
            // Booster chờ chạm mục tiêu sẽ đè lớp tối của hướng dẫn trong Refresh, nên hướng dẫn không cần tự ẩn.
            _tutorial.Tick(_sim.Events, _boosters.BoardInputOpen);
            _idleHint.Tick(_input.IsPressing || _sim.DraggingBlockId >= 0, _boosters.BoardInputOpen, _tutorial.Active);
            if (_feedback) _feedback.Process(_sim.Events);
            _sim.ClearEvents();
            _view.Render(Time.time);
            if (_waveToAnnounce > 0 && !_view.BlocksDropping)
            {
                AnnounceWave(_waveToAnnounce);
                _waveToAnnounce = 0;
                if (_mechanicIntro != null) { _hud.ShowNotice(_mechanicIntro); _mechanicIntro = null; }
            }
            UpdateHud();
            // Sau UpdateHud: lớp tối chỉ nút booster không bị lớp tối chờ mục tiêu của booster đè mất.
            _boosterIntro.Tick(_boosters.BoardInputOpen);
        }

        void LateUpdate()
        {
            if (_sim != null && _cameraFitter.ScreenChanged) _cameraFitter.Fit(_view, cameraPitch, screenLayout);
        }

        void UpdateHud()
        {
            _boosters.Refresh();
            if (_sim.Status == GameStatus.Won && !_hud.PanelVisible)
            {
                if (_wonAt < 0)
                {
                    _wonAt = Time.time;
                    int next = (_levelIndex + 1) % levels.Count;
                    _outcome.TryRecordWin(_levelIndex + 1, next, levels[next] ? levels[next].name : null, CurrentLevel.targetTier);
                }
                if (!_wonShown && Time.time - _wonAt >= winPanelDelay)
                {
                    _wonShown = true;
                    _hud.ShowWon(Reward.Coins, Reward.DoubledCoins);
                }
            }
            else if (_sim.Status == GameStatus.Jammed && !_hud.PanelVisible && _outcome.TryRecordJam())
                _hud.ShowJammed(_sim.Dock.CanAddSlot);
        }

        void HandleInput()
        {
            // Khoá thao tác khi nhân vật còn đang chạy vào tranh hoặc có bảng che bàn chơi.
            if (!_boosters.BoardInputOpen)
            {
                if (_input.IsPressing) { _input.Cancel(_sim); _boosters.CancelPending(); }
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
