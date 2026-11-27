using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Bảng tạm dừng trong màn: mở là dừng thời gian chơi, đóng/tiếp tục thì trả lại tốc độ cũ.
    /// Bật/tắt nhạc, âm thanh, rung do <see cref="PreferenceToggle"/> trên từng nút đảm nhận.
    /// </summary>
    [Serializable]
    internal sealed class SettingsView
    {
        [SerializeField] GameObject _settingsPanel;
        [SerializeField] Button _settings, _closeSettings, _prev, _next, _retry;
        [Tooltip("Nút Tiếp tục: đóng bảng và chơi tiếp (tùy chọn).")]
        [SerializeField] Button _resume;
        [Tooltip("Nút về Home trong bảng.")]
        [SerializeField] Button _home;
        [SerializeField] TMP_Text _settingsLevel;
        [Tooltip("Chỉ hiện trong Editor/bản dev (ví dụ bộ chọn màn trong bảng).")]
        [SerializeField] GameObject[] _devOnly = Array.Empty<GameObject>();

        float _timeScaleBeforePause = 1;
        bool _ownsPause;

        public bool Visible => _settingsPanel != null && _settingsPanel.activeSelf;

        public void Bind(Action<Button, UnityAction> bind, UnityAction onPrev, UnityAction onNext, UnityAction onRetry, UnityAction onHome)
        {
            if (!Debug.isDebugBuild)
            {
                foreach (var item in _devOnly)
                    if (item) item.SetActive(false);
            }

            bind(_settings, Show);
            bind(_closeSettings, Hide);
            if (_resume) bind(_resume, Hide);
            bind(_prev, () => { Hide(); onPrev(); });
            bind(_next, () => { Hide(); onNext(); });
            bind(_retry, onRetry);
            bind(_home, () => { Hide(); onHome(); });
        }

        void Show()
        {
            _settingsPanel.SetActive(true);
            if (_ownsPause) return;
            _timeScaleBeforePause = Time.timeScale;
            Time.timeScale = 0;
            _ownsPause = true;
        }

        public void Hide()
        {
            if (Visible) _settingsPanel.SetActive(false);
            if (!_ownsPause) return;
            Time.timeScale = _timeScaleBeforePause;
            _ownsPause = false;
        }

        public void SetLevel(string label)
        {
            if (_settingsLevel != null && _settingsLevel.text != label)
                _settingsLevel.text = label;
        }
    }
}
