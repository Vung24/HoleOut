using System;
using System.Collections.Generic;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Âm thanh và rung cho một loại sự kiện mô phỏng.</summary>
    [Serializable]
    public class FeedbackCue
    {
        public GameEventType type;
        public AudioClip clip;
        [Range(0, 1)] public float volume = 1f;
        [Tooltip("Lệch cao độ ngẫu nhiên ±, giúp tiếng lặp nhiều lần đỡ đều.")]
        [Range(0, 0.3f)] public float pitchJitter;
        [Tooltip("Khoảng cách tối thiểu giữa hai lần phát tiếng (giây).")]
        public float minInterval;
        public HapticType haptic;
        [Tooltip("Khoảng cách tối thiểu giữa hai lần rung của sự kiện này (giây).")]
        public float hapticInterval;
        [Tooltip("Cao độ tăng thêm mỗi lần phát liên tiếp (trong 0,4 giây). 0 = không tăng.")]
        [Range(0, 0.1f)] public float chainPitchStep;
        [Tooltip("Cao độ tăng tối đa của chuỗi.")]
        [Range(0, 1f)] public float chainPitchMax = 0.5f;

        [NonSerialized] public float lastSound = -999f, lastHaptic = -999f;
        [NonSerialized] public int chain;

        public FeedbackCue() { }

        public FeedbackCue(GameEventType type, float volume, float pitchJitter, float minInterval, HapticType haptic, float hapticInterval)
        {
            this.type = type; this.volume = volume; this.pitchJitter = pitchJitter;
            this.minInterval = minInterval; this.haptic = haptic; this.hapticInterval = hapticInterval;
        }
    }

    /// <summary>
    /// Phản hồi âm thanh/rung: chỉ đọc sự kiện mô phỏng đã phát, không quyết định luật.
    /// Tôn trọng tùy chọn Âm thanh/Rung trong <see cref="Preferences"/>.
    /// </summary>
    public class GameFeedback : MonoBehaviour
    {
        [SerializeField] List<FeedbackCue> cues = new List<FeedbackCue>();
        [SerializeField] AudioClip buttonClick;
        [Range(0, 1)] [SerializeField] float buttonVolume = 0.7f;
        [SerializeField] AudioClip music;
        [Range(0, 1)] [SerializeField] float musicVolume = 0.35f;
        [Tooltip("Số kênh phát tiếng cùng lúc.")]
        [SerializeField] int voices = 8;
        [Tooltip("Khoảng cách tối thiểu giữa hai lần rung bất kỳ (giây).")]
        [SerializeField] float globalHapticInterval = 0.05f;

        [Header("Rung nghiền khi khối qua cổng")]
        [Tooltip("Rung lạo xạo suốt lúc thân khối bị nghiền qua cổng, dài theo cỡ khối.")]
        [SerializeField] bool exitGrind = true;
        [Tooltip("Chu kỳ một xung nghiền (giây).")]
        [SerializeField] float grindPeriod = 0.024f;
        [Tooltip("Độ dài một xung (giây), lấy ngẫu nhiên trong khoảng.")]
        [SerializeField] Vector2 grindPulse = new Vector2(0.006f, 0.011f);
        [Tooltip("Độ mạnh xung đầu → cuối lúc khối bị hút nhanh dần (1..255).")]
        [SerializeField] Vector2 grindAmplitude = new Vector2(55, 140);
        [Tooltip("Lệch ngẫu nhiên độ mạnh mỗi xung, cho cảm giác vụn không đều.")]
        [Range(0, 0.5f)] [SerializeField] float grindJitter = 0.25f;
        [Tooltip("Cú cắn đầu tiên khi khối chạm cổng và cú vỡ cuối khi thân qua hết: độ dài (giây), độ mạnh.")]
        [SerializeField] float grindBiteDuration = 0.014f, grindBiteAmplitude = 170, grindEndDuration = 0.03f, grindEndAmplitude = 230;

        AudioSource[] _voices;
        AudioSource _music;
        int _nextVoice;
        float _lastHaptic = -999f;
        float _grindUntil = -999f;
        readonly List<long> _grindTimings = new List<long>();
        readonly List<int> _grindAmplitudes = new List<int>();
        long[] _grindTimingBuffer = Array.Empty<long>();
        int[] _grindAmplitudeBuffer = Array.Empty<int>();
        readonly Dictionary<GameEventType, FeedbackCue> _byType = new Dictionary<GameEventType, FeedbackCue>();

        void Awake()
        {
            _voices = new AudioSource[Mathf.Max(1, voices)];
            for (int i = 0; i < _voices.Length; i++) _voices[i] = CreateSource(false);
            _music = CreateSource(true);
            foreach (var c in cues) _byType[c.type] = c;
        }

        void OnEnable()
        {
            Preferences.Changed += OnPreferenceChanged;
            UpdateMusic();
        }

        void OnDisable() => Preferences.Changed -= OnPreferenceChanged;

        AudioSource CreateSource(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            return s;
        }

        void OnPreferenceChanged(PreferenceKey p)
        {
            if (p == PreferenceKey.Music) UpdateMusic();
        }

        void UpdateMusic()
        {
            if (_music == null) return;
            if (music != null && Preferences.Music)
            {
                _music.clip = music;
                _music.volume = musicVolume;
                if (!_music.isPlaying) _music.Play();
            }
            else _music.Stop();
        }

        /// <summary>Đọc sự kiện gameplay để phát âm thanh và rung; thông tin khay giúp đồng bộ rung lúc khối qua cổng.</summary>
        /// <param name="dock">Khay chờ, để biết thời gian thân khối qua cổng cho rung nghiền.</param>
        public void Process(IReadOnlyList<GameEvent> events, Dock dock)
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i].Type == GameEventType.HoleLaunched) PlayExitGrind(dock, events[i].Id, now);
                if (!_byType.TryGetValue(events[i].Type, out var cue)) continue;
                if (cue.clip != null && now - cue.lastSound >= cue.minInterval)
                {
                    cue.chain = now - cue.lastSound <= ChainWindow ? cue.chain + 1 : 0;
                    cue.lastSound = now;
                    float rise = Mathf.Min(cue.chain * cue.chainPitchStep, cue.chainPitchMax);
                    PlaySound(cue.clip, cue.volume, cue.pitchJitter, 1f + rise);
                }
                if (cue.haptic != HapticType.None && now - cue.lastHaptic >= cue.hapticInterval)
                {
                    cue.lastHaptic = now;
                    Vibrate(cue.haptic, now);
                }
            }
        }

        public void PlayButtonClick()
        {
            if (buttonClick != null) PlaySound(buttonClick, buttonVolume, 0f, 1f);
        }

        const float ChainWindow = 0.4f;

        void PlaySound(AudioClip clip, float volume, float pitchJitter, float basePitch)
        {
            if (!Preferences.Sound) return;
            var s = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            s.pitch = basePitch + (pitchJitter > 0 ? UnityEngine.Random.Range(-pitchJitter, pitchJitter) : 0f);
            s.PlayOneShot(clip, volume);
        }

        void Vibrate(HapticType level, float now)
        {
            if (!Preferences.Vibration) return;
            // Rung mạnh luôn được phát; rung nhẹ bị gộp nếu quá dày, và nhường cho rung nghiền đang chạy
            // (rung mới sẽ cắt ngang chuỗi nghiền).
            if (level != HapticType.Heavy && (now - _lastHaptic < globalHapticInterval || now < _grindUntil)) return;
            _lastHaptic = now;
            _grindUntil = -999f;
            Haptics.Play(level);
        }

        /// <summary>
        /// Rung nghiền khớp với lúc thân khối trượt qua cổng: cú cắn khi chạm cổng, chuỗi xung nhỏ dày dần
        /// mạnh dần theo đà hút, rồi một cú vỡ khi thân qua hết. Khối nhấc thì chờ bay qua bàn trước.
        /// </summary>
        void PlayExitGrind(Dock dock, int holeId, float now)
        {
            // Máy không phát được chuỗi rung (iOS) thì dùng cú rung của BlockExited, không chặn các rung khác.
            if (!exitGrind || !Haptics.SupportsPattern || !Preferences.Vibration || dock == null) return;
            Hole hole = null;
            foreach (var h in dock.Flying) if (h.Id == holeId) { hole = h; break; }
            if (hole == null) return;
            float delay = (float)((hole.SlideStart - hole.LaunchStart) / Dock.FlightRate);
            float duration = (float)(-hole.SlideStart / Dock.FlightRate);
            if (duration <= 0) return;

            _grindTimings.Clear();
            _grindAmplitudes.Clear();
            float off = delay;
            if (delay > 0)
            {
                // Khối được nhấc: chạm nhẹ lúc nhấc, phần còn lại của chặng bay để yên.
                AddPulse(0, grindBiteDuration, grindBiteAmplitude * 0.8f);
                off = delay - grindBiteDuration;
            }
            AddPulse(off, grindBiteDuration, grindBiteAmplitude);
            float t = grindBiteDuration;
            float body = duration - grindEndDuration;
            while (t + grindPeriod <= body)
            {
                float progress = t / body;
                float pulse = UnityEngine.Random.Range(grindPulse.x, grindPulse.y);
                // Khối bị hút nhanh dần: xung dày và mạnh dần về cuối.
                float period = grindPeriod * Mathf.Lerp(1.15f, 0.8f, progress);
                float amp = Mathf.Lerp(grindAmplitude.x, grindAmplitude.y, progress) * (1 + UnityEngine.Random.Range(-grindJitter, grindJitter));
                AddPulse(Mathf.Max(0, period - pulse), pulse, amp);
                t += period;
            }
            AddPulse(Mathf.Max(0, body - t), grindEndDuration, grindEndAmplitude);

            if (_grindTimingBuffer.Length != _grindTimings.Count)
            {
                _grindTimingBuffer = new long[_grindTimings.Count];
                _grindAmplitudeBuffer = new int[_grindAmplitudes.Count];
            }
            _grindTimings.CopyTo(_grindTimingBuffer);
            _grindAmplitudes.CopyTo(_grindAmplitudeBuffer);
            Haptics.PlayPattern(_grindTimingBuffer, _grindAmplitudeBuffer);
            _lastHaptic = now;
            _grindUntil = now + delay + duration;
        }

        /// <summary>Thêm một cặp nghỉ/rung (giây) vào chuỗi rung nghiền.</summary>
        void AddPulse(float offSeconds, float onSeconds, float amplitude)
        {
            _grindTimings.Add((long)Mathf.Round(offSeconds * 1000));
            _grindAmplitudes.Add(0);
            _grindTimings.Add(System.Math.Max(1L, (long)Mathf.Round(onSeconds * 1000)));
            _grindAmplitudes.Add(Mathf.Clamp(Mathf.RoundToInt(amplitude), 1, 255));
        }
    }
}
