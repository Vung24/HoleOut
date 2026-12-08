using System;
using HoleOut.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    public class GameHud : MonoBehaviour
    {
        public Action OnPrev, OnRetry, OnNext, OnContinue, OnHome, OnExtendTime;
        public Action<BoosterType> OnBooster;
        public Action<int> OnSelectLevel;
        public Action OnBoosterCancel;
        public Action<bool> OnClaim;
        public Action OnButtonClick;

        [SerializeField] TMP_Text _level;
        [Tooltip("Ô đếm giờ giữa thanh trên.")]
        [SerializeField] TMP_Text _time;
        [Tooltip("Màu chữ giờ khi sắp hết.")]
        [SerializeField] Color _timeWarningColor = new Color32(255, 92, 92, 255);
        [Tooltip("Số giây cuối đổi màu cảnh báo.")]
        [SerializeField, Min(0)] float _timeWarningSeconds = 10f;
        [Tooltip("Nút chơi lại màn ở góc trên.")]
        [SerializeField] Button _retryButton;
        [SerializeField] RectTransform _topBarBottom, _bottomBar, _safe;
        [Tooltip("Nền thanh booster: kéo dài qua vùng an toàn phía dưới để phủ tới đáy màn hình.")]
        [SerializeField] RectTransform _boosterBackground;
        [Tooltip("Khoảng tối thiểu (đơn vị canvas) từ đáy màn hình tới thanh booster. Máy có vùng an toàn dưới lớn hơn thì dùng vùng an toàn.")]
        [SerializeField, Min(0)] float _minBottomGap = 40f;
        [SerializeField] SettingsView _settingsView = new();
        [SerializeField] BoosterBar _boosterBar = new();
        [Tooltip("Lớp UI chứa các popup nạp từ Addressables (đặt dưới lớp coin bay).")]
        [SerializeField] RectTransform _popupLayer;
        [Tooltip("Prefab popup thua giữa màn: hết chỗ trên khay, hết giờ.")]
        [SerializeField, FormerlySerializedAs("_gameplayPopup")] AddressablePopup<LosePopup> _losePopup = new();
        [Tooltip("Lớp hướng dẫn: phủ tối, ngón tay, lời nhắn (tùy chọn).")]
        [SerializeField] TutorialOverlay _tutorial;
        [Tooltip("Pháo giấy/pháo hoa phát khi hiện bảng thắng (tùy chọn).")]
        [SerializeField] WinCelebration _winCelebration;
        [Tooltip("Coin bay từ nút nhận thưởng về bộ đếm (tùy chọn).")]
        [SerializeField] CoinFly _coinFly;
        [Tooltip("Bảng mua thêm lượt booster.")]
        [SerializeField] AddressablePopup<BoosterPurchasePopup> _boosterPurchase = new();
        [Tooltip("Màn thông báo lớn cho bảng thắng và mở khóa booster (tùy chọn; trống thì dùng popup chung).")]
        [SerializeField] AddressablePopup<ShowcasePopup> _showcase = new();
        [Tooltip("Icon booster bay từ nút tới điểm tác dụng khi dùng.")]
        [SerializeField] BoosterFly _boosterFly = new();
        [Tooltip("Bộ đếm coin dùng chung (CoinHUD.prefab), cùng chỗ với Home. Trong màn chơi nó ẩn vì trùng góc nút chơi lại; chỉ hiện nổi trên lớp tối khi có bảng thắng.")]
        [SerializeField] CoinCounter _coinCounter;
        [Tooltip("Thông báo nổi giữa màn (đợt khối...).")]
        [SerializeField] FloatingNotice _notice = new();
        static readonly Vector3[] Corners = new Vector3[4];
        int _shownSeconds = -1;
        Color _timeColor;
        bool _timeColorCached;

        public bool PanelVisible => IsVisible(_losePopup.Instance) || IsVisible(_boosterPurchase.Instance) || IsVisible(_showcase.Instance);
        public bool BlocksBoardInput => PanelVisible || _settingsView.Visible;

        public void Init()
        {
            _settingsView.Bind(Bind, () => OnPrev?.Invoke(), () => OnNext?.Invoke(), Retry, () => OnHome?.Invoke(), index => OnSelectLevel?.Invoke(index));
            Bind(_retryButton, Retry);
            _boosterBar.Bind(Bind, type => OnBooster?.Invoke(type), () => OnBoosterCancel?.Invoke());
            _losePopup.Preload(_popupLayer, p => p.Bind(Bind));
            _boosterPurchase.Preload(_popupLayer, p => p.Bind(Bind));
            _showcase.Preload(_popupLayer, p => p.Bind(Bind));
            ShowCoins(false);
            ApplySafeArea();
        }

        /// <summary>Hiện/ẩn bộ đếm coin; khi hiện thì nổi trên lớp tối của popup.</summary>
        void ShowCoins(bool visible)
        {
            if (!_coinCounter) return;
            if (_coinCounter.gameObject.activeSelf != visible) _coinCounter.gameObject.SetActive(visible);
            if (visible) _coinCounter.SetRaised(true);
        }

        /// <summary>Cấp khó của từng màn theo thứ tự chơi, cho tab chọn màn.</summary>
        public void SetLevelTiers(System.Collections.Generic.IReadOnlyList<string> tiers) => _settingsView.SetLevelTiers(tiers);

        public void SetLevel(int levelNumber)
        {
            string label = "Level " + levelNumber;
            if (_level.text != label) _level.text = label;
            _settingsView.SetLevel(label, levelNumber - 1);
        }

        /// <summary>Hiện giờ còn lại dạng m:ss; <paramref name="visible"/> false thì ẩn ô giờ (màn không giới hạn).</summary>
        public void SetTime(float remaining, bool visible)
        {
            if (!_time) return;
            var pill = _time.transform.parent ? _time.transform.parent.gameObject : _time.gameObject;
            if (pill.activeSelf != visible) pill.SetActive(visible);
            if (!visible) return;
            if (!_timeColorCached) { _timeColor = _time.color; _timeColorCached = true; }
            int seconds = Mathf.CeilToInt(remaining);
            if (seconds == _shownSeconds) return;
            _shownSeconds = seconds;
            _time.text = $"{seconds / 60}:{seconds % 60:00}";
            _time.color = seconds <= _timeWarningSeconds ? _timeWarningColor : _timeColor;
        }

        public void SetBooster(BoosterType type, bool locked, int unlockLevel, int count, bool usable, bool selected, bool buyable = false)
        {
            _boosterBar.SetBooster(type, locked, unlockLevel, count, usable, selected, buyable);
        }

        /// <summary>Icon booster bay từ nút tới mục tiêu và diễn tác dụng; xem <see cref="BoosterFly"/>.</summary>
        public void PlayBoosterFly(BoosterType type, BoosterAct act, Func<Vector2?> target, Func<bool> apply, Func<bool> busy)
        {
            // Chỉ icon bay đi, không kèm khung nút.
            var source = _boosterBar.Icon(type);
            var layer = _safe ? _safe : transform as RectTransform;
            bool Apply()
            {
                bool applied = apply();
                if (applied && type == BoosterType.ExtraSlot)
                {
                    var point = target();
                    if (point.HasValue) StartCoroutine(_boosterFly.PlayImpact(layer, point.Value));
                }
                return applied;
            }
            StartCoroutine(_boosterFly.Run(source, layer, act, target, Apply, busy));
        }

        public void SetBoosterHint(string text) => _boosterBar.SetHint(text);

        public bool NoticeVisible => _notice.Visible;

        /// <summary>Thông báo nổi giữa màn rồi trôi lên, mờ dần (cùng kiểu bong bóng gợi ý booster).</summary>
        public void ShowNotice(string message) =>
            _notice.Show(this, _safe ? _safe : transform as RectTransform, _boosterBar.HintTemplate, message);

        /// <summary>
        /// Hiện hướng dẫn: ảnh vật thể làm sáng trên lớp tối và đường kéo theo pixel màn hình; null để bỏ từng phần.
        /// <paramref name="dim"/> giữ lớp tối kể cả khi không có ảnh vật thể (ví dụ chỉ làm sáng nút UI).
        /// </summary>
        public void ShowTutorial(string message, Texture focus, System.Collections.Generic.IReadOnlyList<Vector2> fingerPath, bool dim = false)
        {
            if (_tutorial) _tutorial.Show(message, focus, fingerPath, dim);
        }

        public void HideTutorial()
        {
            if (_tutorial) _tutorial.Hide();
        }

        public void ShowWon(int coins = 0, int doubledCoins = 0)
        {
            _settingsView.Hide();
            ShowCoins(true);
            _showcase.Use(p => p.ShowWon(coins, doubledCoins,
                doubled => OnClaim?.Invoke(doubled), () => OnNext?.Invoke(), () => OnRetry?.Invoke()));
            if (_winCelebration) _winCelebration.Play();
        }

        /// <summary>Coin bay từ đống vàng trên bảng thắng về bộ đếm; <paramref name="onDone"/> chạy khi bay xong, nút bị khóa trong lúc bay.</summary>
        public void PlayCoinGain(bool doubled, Action onDone = null)
        {
            var showcase = _showcase.Instance;
            if (!_coinFly || !_coinCounter || !_coinCounter.isActiveAndEnabled || !showcase) { onDone?.Invoke(); return; }
            showcase.SetButtonsInteractable(false);
            // Bộ đếm (đã nổi trên lớp tối từ lúc hiện bảng thắng) giữ số cũ tới khi coin bay về.
            _coinCounter.Hold();
            _coinFly.Play(showcase.CoinSource(!doubled), _coinCounter.Icon, onDone, _coinCounter.Arrive);
        }

        /// <summary>
        /// Bảng mở khóa booster; bấm Tiếp tục thì icon bay về nút trên thanh, nút nảy một nhịp rồi gọi <paramref name="landed"/>.
        /// </summary>
        public void ShowBoosterUnlocked(BoosterType type, Action landed)
        {
            _settingsView.Hide();
            _showcase.Use(p => p.ShowBoosterUnlocked(type, art =>
            {
                _boosterBar.SetHidden(type, true);
                StartCoroutine(_boosterFly.Arrive(art, _boosterBar.Face(type), _safe ? _safe : transform as RectTransform, () =>
                {
                    _boosterBar.SetHidden(type, false);
                    landed?.Invoke();
                }));
            }));
        }

        /// <summary>
        /// Bảng giới thiệu cơ chế khối mới; bấm Tiếp tục thì icon bay tới khối trên bàn (<paramref name="target"/>: pixel màn hình),
        /// lóe một nhịp ở đó rồi gọi <paramref name="landed"/>.
        /// </summary>
        public void ShowMechanicUnlocked(BlockMechanic mechanic, Func<Vector2?> target, Action landed)
        {
            _settingsView.Hide();
            var layer = _safe ? _safe : transform as RectTransform;
            _showcase.Use(p => p.ShowMechanicUnlocked(mechanic, art =>
                StartCoroutine(_boosterFly.ArriveAt(art, target, layer, () =>
                {
                    var point = target?.Invoke();
                    if (point.HasValue) StartCoroutine(_boosterFly.PlayImpact(layer, point.Value));
                    landed?.Invoke();
                }))));
        }

        /// <summary>Vẽ nút booster nổi trên lớp tối của hướng dẫn.</summary>
        public void SetBoosterSpotlight(BoosterType type, bool on) => _boosterBar.SetSpotlight(type, on);

        /// <summary>Tâm nút booster theo pixel màn hình (canvas HUD là Overlay); null nếu thiếu nút.</summary>
        public Vector2? BoosterScreenPoint(BoosterType type)
        {
            var face = _boosterBar.Face(type);
            return face ? RectTransformUtility.WorldToScreenPoint(null, face.position) : (Vector2?)null;
        }

        public void ShowBoosterPurchase(BoosterType type, int price, bool affordable, Action onPurchase)
        {
            _settingsView.Hide();
            if (_losePopup.Instance) _losePopup.Instance.Hide();
            _boosterPurchase.Use(p => p.Show(type, price, affordable, onPurchase));
        }

        /// <param name="slotColors">Màu hố theo từng chỗ trên khay; <see cref="Color.clear"/> = chỗ trống.</param>
        public void ShowJammed(bool canContinue, System.Collections.Generic.IReadOnlyList<Color> slotColors)
        {
            _settingsView.Hide();
            _losePopup.Use(p => p.ShowJammed(canContinue, slotColors, () => OnContinue?.Invoke(), () => OnRetry?.Invoke()));
        }

        public void ShowTimeUp(int extraSeconds, bool canExtend)
        {
            _settingsView.Hide();
            _losePopup.Use(p => p.ShowTimeUp(extraSeconds, canExtend, () => OnExtendTime?.Invoke(), () => OnRetry?.Invoke()));
        }

        public void HidePanel()
        {
            if (_losePopup.Instance) _losePopup.Instance.Hide();
            if (_boosterPurchase.Instance) _boosterPurchase.Instance.Hide();
            if (_showcase.Instance) _showcase.Instance.Hide();
            if (_winCelebration) _winCelebration.Stop();
            ShowCoins(false);
        }

        void OnDestroy()
        {
            _losePopup.Release();
            _boosterPurchase.Release();
            _showcase.Release();
        }

        static bool IsVisible(LosePopup p) => p && p.Visible;
        static bool IsVisible(BoosterPurchasePopup p) => p && p.Visible;
        static bool IsVisible(ShowcasePopup p) => p && p.Visible;

        /// <summary>Phần chiều cao màn hình (tính từ đỉnh) mà thanh HUD trên đang chiếm.</summary>
        public float TopBarFraction()
        {
            if (_topBarBottom == null || Screen.height <= 0) return 0.18f;
            ApplySafeArea();
            Canvas.ForceUpdateCanvases();
            _topBarBottom.GetWorldCorners(Corners); // Overlay: tọa độ màn hình.
            float bottomY = Mathf.Min(Corners[0].y, Corners[3].y);
            return Mathf.Clamp01(1 - bottomY / Screen.height);
        }

        public float BottomBarFraction()
        {
            if (Screen.height <= 0) return 0.14f;
            ApplySafeArea();
            Canvas.ForceUpdateCanvases();
            float boosterTop = _boosterBar.TopScreenY(Corners);
            if (_boosterBackground)
            {
                _boosterBackground.GetWorldCorners(Corners);
                boosterTop = Mathf.Max(boosterTop, Corners[1].y);
            }
            if (boosterTop >= 0f) return Mathf.Clamp01(boosterTop / Screen.height);
            if (_bottomBar == null) return 0.14f;
            _bottomBar.GetWorldCorners(Corners);
            return Mathf.Clamp01(Corners[1].y / Screen.height);
        }

        void Retry()
        {
            _settingsView.Hide();
            OnRetry?.Invoke();
        }

        void Bind(Button button, UnityAction action)
        {
            if (!button) return;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => OnButtonClick?.Invoke());
            button.onClick.AddListener(action);
        }

        void Update() => ApplySafeArea();

        void ApplySafeArea()
        {
            SafeAreaLayout.Apply(_safe);
            if (!_bottomBar || Screen.height <= 0) return;
            float scale = _bottomBar.lossyScale.y;
            if (scale <= 0f) return;
            // Máy không có vùng an toàn dưới (Game View, Android, iPhone có nút Home) vẫn chừa một khoảng ở đáy.
            float inset = Mathf.Clamp(Screen.safeArea.yMin, 0, Screen.height) / scale;
            float lift = Mathf.Max(0f, _minBottomGap - inset);
            var position = new Vector2(_bottomBar.anchoredPosition.x, lift);
            if (_bottomBar.anchoredPosition != position) _bottomBar.anchoredPosition = position;
            if (!_boosterBackground) return;
            var offset = new Vector2(0, -(inset + lift));
            if (_boosterBackground.offsetMin != offset) _boosterBackground.offsetMin = offset;
        }
    }

    internal static class SafeAreaLayout
    {
        public static void Apply(RectTransform rect)
        {
            if (!rect || Screen.width <= 0 || Screen.height <= 0) return;
            Rect area = Screen.safeArea;
            // Simulator có thể trả vùng an toàn của thiết bị trong lúc Game View vừa đổi kích thước.
            var min = new Vector2(Mathf.Clamp01(area.xMin / Screen.width), Mathf.Clamp01(area.yMin / Screen.height));
            var max = new Vector2(Mathf.Clamp01(area.xMax / Screen.width), Mathf.Clamp01(area.yMax / Screen.height));
            if (rect.anchorMin == min && rect.anchorMax == max) return;
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
