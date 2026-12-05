using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Cảnh vườn ở Home: nhân vật đi dạo quanh hố. Thỉnh thoảng hố "ợ" gọi, cả nhóm quay lại nhún nôn nóng
    /// rồi lần lượt lao vào hố; hố nín một nhịp rồi phun từng con ra, đáp bằng chân và đi dạo tiếp.
    /// Chỉ là trình diễn, không dùng luật gameplay.
    /// </summary>
    public sealed class HomeShowcase : MonoBehaviour
    {
        [Serializable]
        sealed class Character
        {
            public string color;
            public float angle;
        }

        enum Phase { Rest, Stroll, Alert, RunUp, Teeter, Crouch, Dive, Hidden, Pop, Land }

        enum Show { Idle, Gathering, Holding, Fountain }

        sealed class Actor
        {
            public AgentRig rig;
            public Material body, eyes;
            public Phase phase;
            public float clock, duration;
            // Vị trí chân trên mặt cỏ (tọa độ local của stage, y = 0) và hướng mặt (độ).
            public Vector3 position, from, to;
            public float yaw, restYaw;
            // Chặng đi theo góc/bán kính của dải đi.
            public float angle, radius, fromAngle, toAngle, fromRadius, toRadius;
            public float personality, speedFactor, step, bodyRadius, opacity = 1;
            public int preferredTurn;
            public bool swallowed, teeter;
            // Lúc hố gọi: chờ bao lâu (tính từ lúc giật mình) mới chạy, để cả nhóm vào hố lần lượt.
            public float wait, takeoffAngle;
            public Actor watching;
            public float watchUntil;
        }

        static readonly int ColorId = Shader.PropertyToID("_BaseColor");
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        static readonly int ShadowColorId = Shader.PropertyToID("_Color");
        const float GroundLift = 0.012f;
        const float BreathPeriod = 1.6f, BreathAmount = 0.025f, GlancePeriod = 5f;

        [Header("Scene")]
        [SerializeField] RawImage output;
        [SerializeField] Camera showcaseCamera;
        [SerializeField] Transform stage;
        [SerializeField] VisualsSO visuals;
        [SerializeField] Shader characterShader;
        [SerializeField] HomeGardenScenery.Settings garden = new HomeGardenScenery.Settings();
        [SerializeField, Range(0.35f, 0.55f)] float islandScreenHeight = 0.445f;

        [Header("Characters")]
        [SerializeField] Character[] characters =
        {
            new Character { color = "R", angle = 30 }, new Character { color = "B", angle = 120 },
            new Character { color = "Y", angle = 210 }, new Character { color = "L", angle = 300 },
        };
        [SerializeField, Min(0.1f)] float actorScale = 0.52f;
        [SerializeField, Min(0.1f)] float innerRadius = 0.88f;
        [SerializeField, Min(0.1f)] float outerRadius = 1.48f;
        [SerializeField, Range(0.5f, 1)] float ringDepth = 0.83f;
        [SerializeField, Min(0)] float walkingClearance = 0.06f;

        [Header("Stroll")]
        [SerializeField, Min(0.05f)] float strollSpeed = 0.42f;
        [Tooltip("Độ đổi góc mỗi chặng đi (độ).")]
        [SerializeField] Vector2 strollStep = new Vector2(25, 70);
        [Tooltip("Thời gian đứng nghỉ giữa hai chặng (giây).")]
        [SerializeField] Vector2 restTime = new Vector2(0.8f, 2.4f);
        [SerializeField, Min(0.05f)] float strollCadence = 0.9f;
        [SerializeField, Min(0)] float personalSpace = 0.55f;
        [SerializeField, Range(0, 20)] float waddleAngle = 6;
        [SerializeField, Range(0, 60)] float glanceAngle = 28;
        [SerializeField, Range(0, 1)] float cameraFacing = 0.5f;

        [Header("Call")]
        [Tooltip("Lượt hố gọi đầu tiên sau khi vào Home (giây).")]
        [SerializeField, Min(0)] float firstCall = 2.5f;
        [Tooltip("Khoảng nghỉ giữa hai lượt, tính từ lúc con cuối cùng đáp (giây).")]
        [SerializeField] Vector2 callInterval = new Vector2(6, 9);
        [Tooltip("Cú \"ợ\" của hố khi gọi cả nhóm.")]
        [SerializeField, Min(0)] float callKick = 1.6f;
        [Tooltip("Thời gian giật mình quay về phía hố, nhảy nhỏ.")]
        [SerializeField, Min(0.05f)] float alertDuration = 0.4f;
        [Tooltip("Độ trễ giữa hai con chạy vào hố.")]
        [SerializeField, Min(0)] float gatherStagger = 0.35f;
        [Tooltip("Hai con có điểm dậm nhảy gần nhau hơn góc này thì con sau chờ thêm.")]
        [SerializeField, Range(0, 90)] float rimSpacing = 40;
        [Tooltip("Xác suất con cuối khựng ở mép, chân đạp cuống quýt rồi mới nhảy.")]
        [SerializeField, Range(0, 1)] float teeterChance = 0.3f;
        [SerializeField, Min(0.05f)] float teeterDuration = 0.6f;

        [Header("Dive")]
        [SerializeField, Min(0.05f)] float runUpSpeed = 1.0f;
        [SerializeField, Min(0.05f)] float runUpCadence = 1.25f;
        [SerializeField, Min(0.05f)] float crouchDuration = 0.2f;
        [SerializeField, Min(0.05f)] float diveDuration = 0.6f;
        [SerializeField, Min(0)] float diveArc = 0.32f;
        [SerializeField, Min(0)] float diveDepth = 1.0f;
        [Tooltip("Hố nín bao lâu sau khi nuốt con cuối rồi mới phun.")]
        [SerializeField, Min(0)] float holdTime = 0.7f;

        [Header("Pop")]
        [Tooltip("Độ trễ giữa hai con được phun ra.")]
        [SerializeField, Min(0.05f)] float spitStagger = 0.4f;
        [Tooltip("Số độ xoay quanh trục đứng khi bay ra; người luôn thẳng, đáp bằng chân.")]
        [SerializeField] float popSpin = 360;
        [SerializeField, Min(0.05f)] float popDuration = 0.9f;
        [SerializeField, Min(0)] float popArc = 1.0f;
        [SerializeField, Min(0)] float popDepth = 0.8f;
        [SerializeField, Min(0.05f)] float landDuration = 0.5f;
        [SerializeField, Range(0, 0.6f)] float landSquash = 0.28f;
        [Tooltip("Số hạt bụi khi đáp; 0 để tắt nếu bụi lệch màu với nền cỏ.")]
        [SerializeField, Min(0)] int landDust = 6;

        [Header("Hole")]
        [Tooltip("Bán kính miệng hố trong ảnh nền; dùng làm thước đo cả cảnh, không đổi kích thước hố hiển thị.")]
        [SerializeField, Min(0.1f)] float mouthRadius = 0.69f;
        [Tooltip("Thu nhỏ miệng hố hiển thị so với ảnh nền; nhân vật đi sát vành hố theo kích thước này.")]
        [SerializeField, Range(0.5f, 1)] float holeScale = 0.8f;
        [SerializeField, Min(0.1f)] float breathDuration = 4;
        [SerializeField, Range(0, 0.2f)] float breathAmount = 0.04f;
        [Tooltip("Biên độ co giãn lớn nhất của lò xo miệng hố (tỉ lệ bán kính).")]
        [SerializeField, Range(0, 0.4f)] float holeFlex = 0.14f;
        [Tooltip("Hố hé mở chờ khi có con đang nhún hoặc đang nhảy vào.")]
        [SerializeField, Range(0, 0.3f)] float holeOpen = 0.06f;
        [SerializeField, Min(0.1f)] float holeFrequency = 2.2f;
        [SerializeField, Range(0, 1)] float holeDamping = 0.28f;
        [SerializeField, Min(0)] float gulpKick = 2.0f;
        [SerializeField, Min(0)] float spitKick = 2.4f;

        readonly System.Random _random = new System.Random();
        Actor[] _actors;
        HomeGardenScenery _scenery;
        RenderTexture _texture;
        Vector3 _cameraOrigin, _cameraLocal;
        float _time, _nextCall, _nextSpit, _holeX, _holeV;
        Show _show;
        // Thứ tự vào hố trong lượt hiện tại; phun ra cũng theo thứ tự này.
        Actor[] _queue;
        Actor[] _order;
        int _divers, _queued, _spat, _width, _height;
        bool _playing, _popupOpen, _leaving, _redraw;

        void Awake()
        {
            _cameraOrigin = showcaseCamera.transform.localPosition;
            showcaseCamera.backgroundColor = Color.clear;
            _scenery = new HomeGardenScenery(garden, stage, showcaseCamera, mouthRadius);

            _actors = new Actor[characters != null ? characters.Length : 0];
            for (int i = 0; i < _actors.Length; i++)
                _actors[i] = CreateActor(characters[i], i);
            _queue = new Actor[_actors.Length];
            _order = new Actor[_actors.Length];
            ResetPose();
        }

        Actor CreateActor(Character character, int index)
        {
            var rig = Instantiate(visuals.agentPrefab, stage);
            var materials = rig.body.sharedMaterials;
            var body = CreateFadingMaterial(visuals.GetCharacterMaterial(character.color));
            var eyes = CreateFadingMaterial(body);
            var eye = materials[1].GetColor(ColorId);
            eyes.SetColor(ColorId, eye);
            eyes.SetColor("_FrontColor", eye);
            eyes.SetColor("_EdgeColor", eye);
            eyes.SetColor("_HighlightColor", eye);
            materials[0] = body;
            materials[1] = eyes;
            rig.body.sharedMaterials = materials;
            rig.body.gameObject.SetActive(true);
            rig.body.enabled = true;
            rig.seated.gameObject.SetActive(false);
            rig.dust.gameObject.SetActive(false);
            rig.shadowOffset = new Vector3(0.21f, 0, -0.15f);
            rig.shadowRotation = new Vector3(270, -25, 0);
            var shadow = new MaterialPropertyBlock();
            rig.shadow.GetPropertyBlock(shadow);
            shadow.SetColor(ShadowColorId, new Color(0.19f, 0.25f, 0.16f, 0.36f));
            rig.shadow.SetPropertyBlock(shadow);
            rig.animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            float personality = Mathf.Repeat((index + 1) * 0.618f, 1);
            return new Actor
            {
                rig = rig, body = body, eyes = eyes,
                personality = personality,
                speedFactor = Mathf.Lerp(0.85f, 1.15f, personality),
                preferredTurn = personality < 0.5f ? -1 : 1,
                bodyRadius = WalkingBodyRadius(rig)
            };
        }

        float OpeningRadius => mouthRadius * holeScale;
        float MaxMouthRadius => OpeningRadius * (1 + breathAmount + holeFlex);
        float BandMin => Mathf.Max(innerRadius, (MaxMouthRadius + MaxBodyRadius + walkingClearance) / ringDepth);
        float BandMax => Mathf.Max(outerRadius, BandMin + 0.02f);

        float MaxBodyRadius
        {
            get
            {
                float radius = 0;
                foreach (var actor in _actors) radius = Mathf.Max(radius, actor.bodyRadius);
                return radius;
            }
        }

        float WalkingBodyRadius(AgentRig rig)
        {
            var bounds = rig.body.localBounds;
            float x = Mathf.Abs(bounds.center.x) + bounds.extents.x;
            float z = Mathf.Abs(bounds.center.z) + bounds.extents.z;
            return Mathf.Max(rig.bodyHalfSize * 1.414214f, Mathf.Sqrt(x * x + z * z)) * actorScale;
        }

        Material CreateFadingMaterial(Material source)
        {
            var material = new Material(characterShader);
            material.SetColor(ColorId, source.GetColor(ColorId));
            material.SetColor("_FrontColor", source.GetColor("_FrontColor"));
            material.SetColor("_EdgeColor", source.GetColor("_EdgeColor"));
            material.SetColor("_HighlightColor", source.GetColor("_HighlightColor"));
            material.SetFloat(OpacityId, 1);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        void OnEnable()
        {
            Preferences.Changed += OnPreferenceChanged;
            RefreshPlayback();
            _redraw = true;
        }

        void OnDisable()
        {
            Preferences.Changed -= OnPreferenceChanged;
            if (showcaseCamera) showcaseCamera.enabled = false;
            _playing = false;
            if (_actors == null) return;
            foreach (var actor in _actors)
                if (actor.rig) actor.rig.animator.speed = 0;
        }

        void OnDestroy()
        {
            if (showcaseCamera) showcaseCamera.targetTexture = null;
            ReleaseTexture();
            _scenery?.Dispose();
            if (_actors == null) return;
            foreach (var actor in _actors)
            {
                Destroy(actor.body);
                Destroy(actor.eyes);
            }
        }

        public void SetPopupOpen(bool open)
        {
            _popupOpen = open;
            RefreshPlayback();
        }

        public void StopForSceneChange()
        {
            _leaving = true;
            RefreshPlayback();
        }

        void OnPreferenceChanged(PreferenceKey key)
        {
            if (key == PreferenceKey.EntranceAnimation) RefreshPlayback();
        }

        void RefreshPlayback()
        {
            bool animate = Preferences.EntranceAnimation;
            _playing = isActiveAndEnabled && animate && !_popupOpen && !_leaving;
            // Stop() không đặt lại tốc độ khi rig đang đứng, nên chạy lại phải trả tốc độ về 1.
            foreach (var actor in _actors)
                actor.rig.animator.speed = _playing ? 1 : 0;
            if (!animate)
            {
                ResetPose();
                _redraw = true;
            }
        }

        void ResetPose()
        {
            _time = 0;
            _nextCall = firstCall;
            _show = Show.Idle;
            _divers = _queued = _spat = 0;
            _holeX = _holeV = 0;
            _cameraLocal = stage.InverseTransformPoint(showcaseCamera.transform.position);
            float radius = (BandMin + BandMax) * 0.5f;
            for (int i = 0; i < _actors.Length; i++)
            {
                var actor = _actors[i];
                actor.angle = characters[i].angle;
                actor.radius = radius;
                actor.position = GroundPosition(actor.angle, actor.radius);
                actor.yaw = actor.restYaw = TangentYaw(actor.angle, actor.preferredTurn);
                actor.watching = null;
                actor.swallowed = actor.teeter = false;
                actor.rig.Stop();
                actor.rig.animator.Rebind();
                actor.rig.animator.speed = 0;
                actor.rig.animator.Update(0);
                actor.rig.shadow.gameObject.SetActive(true);
                StartRest(actor, Range(0.3f, 1.8f));
                actor.yaw = RestYaw(actor);
                SetPose(actor, 0, actor.yaw, 0, 0, Vector3.one, 1);
            }
            _scenery.SetOpening(OpeningRadius);
        }

        void Update()
        {
            if (!_playing) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _time += dt;
            _cameraLocal = stage.InverseTransformPoint(showcaseCamera.transform.position);
            RunShow();

            bool holeWaiting = false;
            foreach (var actor in _actors)
            {
                Animate(actor, dt);
                holeWaiting |= actor.phase == Phase.Teeter || actor.phase == Phase.Crouch || actor.phase == Phase.Dive && !actor.swallowed;
            }
            AnimateHole(dt, holeWaiting);
        }

        /// <summary>Một lượt diễn: hố gọi → cả nhóm lần lượt vào hố → hố nín → phun từng con ra.</summary>
        void RunShow()
        {
            switch (_show)
            {
                case Show.Idle:
                    if (_time >= _nextCall) StartCall();
                    break;
                case Show.Gathering:
                    if (_queued < _divers) break;
                    _show = Show.Holding;
                    _nextSpit = _time + holdTime;
                    break;
                case Show.Holding:
                    if (_time < _nextSpit) break;
                    _show = Show.Fountain;
                    _spat = 0;
                    break;
                case Show.Fountain:
                    if (_spat < _queued && _time >= _nextSpit)
                    {
                        StartPop(_queue[_spat++]);
                        _nextSpit = _time + spitStagger;
                    }
                    else if (_spat == _queued && _queue[_queued - 1].phase != Phase.Pop)
                    {
                        _show = Show.Idle;
                        _nextCall = _time + Range(callInterval.x, callInterval.y);
                    }
                    break;
            }
        }

        void StartCall()
        {
            int count = 0;
            foreach (var actor in _actors)
                if (IsIdle(actor)) _order[count++] = actor;
            if (count == 0)
            {
                _nextCall = _time + 0.5f;
                return;
            }

            // Con gần mép hố chạy trước; sắp xếp chèn vì chỉ có vài con.
            for (int i = 1; i < count; i++)
            {
                var actor = _order[i];
                int j = i - 1;
                for (; j >= 0 && RimDistance(_order[j]) > RimDistance(actor); j--) _order[j + 1] = _order[j];
                _order[j + 1] = actor;
            }

            Actor last = null;
            for (int i = 0; i < count; i++)
            {
                var actor = _order[i];
                actor.teeter = false;
                actor.takeoffAngle = OutwardAngle(actor.position);
                // Điểm dậm nhảy quá gần con trước thì chờ con đó lao xuống hẳn rồi mới tới mép.
                float arrive = alertDuration + i * gatherStagger + RunUpTime(actor);
                for (int j = 0; j < i; j++)
                {
                    var before = _order[j];
                    if (Mathf.Abs(Mathf.DeltaAngle(actor.takeoffAngle, before.takeoffAngle)) >= rimSpacing) continue;
                    arrive = Mathf.Max(arrive, before.wait + RunUpTime(before) + crouchDuration + diveDuration * 0.6f);
                }
                actor.wait = arrive - RunUpTime(actor);
                if (last == null || arrive > last.wait + RunUpTime(last)) last = actor;
            }
            // Điểm nhấn duy nhất: con tới mép sau cùng thỉnh thoảng khựng lại.
            if (count > 1 && _random.NextDouble() < teeterChance) last.teeter = true;

            for (int i = 0; i < count; i++) StartAlert(_order[i]);
            _holeV += callKick;
            _divers = count;
            _queued = _spat = 0;
            _show = Show.Gathering;
        }

        float RimDistance(Actor actor) =>
            new Vector2(actor.position.x, actor.position.z).magnitude - OpeningRadius - actor.bodyRadius * 0.6f;

        float RunUpTime(Actor actor) => Mathf.Max(0, RimDistance(actor)) / runUpSpeed;

        static bool IsIdle(Actor actor) => actor.phase == Phase.Rest || actor.phase == Phase.Stroll;

        void Animate(Actor actor, float dt)
        {
            actor.clock += dt;
            float k = Mathf.Clamp01(actor.clock / actor.duration);
            switch (actor.phase)
            {
                case Phase.Rest: AnimateRest(actor, dt); break;
                case Phase.Stroll: AnimateStroll(actor, dt, k); break;

                case Phase.Alert:
                {
                    // Giật mình nhảy nhỏ quay về phía hố, sau đó nhún nôn nóng tới lượt mình.
                    float startle = Mathf.Clamp01(actor.clock / alertDuration);
                    float hop = startle < 1 ? Mathf.Sin(startle * Mathf.PI) : 0;
                    float bounce = startle < 1 ? 0
                        : Mathf.Abs(Mathf.Sin(2 * Mathf.PI * (2.2f * (actor.clock - alertDuration) + actor.personality)));
                    actor.yaw = SmoothYaw(actor.yaw, YawToward(actor.position, Vector3.zero), dt, 14);
                    SetPose(actor, 0.08f * hop + 0.025f * bounce, actor.yaw, 6 * bounce, 0,
                        Thin(1 + 0.14f * hop + 0.05f * bounce), 1);
                    if (k >= 1) StartRunUp(actor);
                    break;
                }

                case Phase.RunUp:
                {
                    actor.position = Vector3.Lerp(actor.from, actor.to, k);
                    actor.rig.SetRunCadence(runUpCadence);
                    actor.yaw = SmoothYaw(actor.yaw, YawToward(actor.from, Vector3.zero), dt, 14);
                    actor.step += dt * runUpCadence * Mathf.PI * 3;
                    SetPose(actor, 0, actor.yaw, 10, Mathf.Sin(actor.step) * waddleAngle * 0.5f, Vector3.one, 1);
                    if (k < 1) break;
                    if (actor.teeter)
                    {
                        actor.rig.Scramble();
                        StartPhase(actor, Phase.Teeter, teeterDuration);
                    }
                    else StartPhase(actor, Phase.Crouch, crouchDuration);
                    break;
                }

                case Phase.Teeter:
                {
                    // Điểm nhấn: khựng ở mép, chúi tới chúi lui, chân đạp cuống quýt rồi mới nhảy.
                    float t = actor.clock;
                    float pitch = 22 * Mathf.Sin(2 * Mathf.PI * 2.5f * t) * (1 - 0.4f * k);
                    float roll = 9 * Mathf.Sin(2 * Mathf.PI * 3.5f * t);
                    SetPose(actor, 0, actor.yaw, pitch, roll, Vector3.one, 1);
                    if (k >= 1)
                    {
                        actor.teeter = false;
                        StartPhase(actor, Phase.Crouch, crouchDuration);
                    }
                    break;
                }

                case Phase.Crouch:
                {
                    actor.rig.Jump(AgentRig.JumpTakeoffTime / crouchDuration);
                    float press = Mathf.Sin(k * Mathf.PI * 0.5f);
                    SetPose(actor, 0, actor.yaw, 10 + 0.2f * press * Mathf.Rad2Deg, 0,
                        new Vector3(1 + 0.12f * press, 1 - 0.26f * press, 1 + 0.12f * press), 1);
                    if (k >= 1)
                    {
                        actor.swallowed = false;
                        StartPhase(actor, Phase.Dive, diveDuration);
                    }
                    break;
                }

                case Phase.Dive:
                {
                    float h = 1 - (1 - k) * (1 - k);
                    actor.position = Vector3.Lerp(actor.to, Vector3.zero, h);
                    float y = Mathf.Lerp(0, -diveDepth, k * k) + 4 * diveArc * k * (1 - k);
                    if (!actor.swallowed && y < -0.15f)
                    {
                        actor.swallowed = true;
                        _holeV -= gulpKick;
                    }
                    float pitch = 40 * Smooth((k - 0.35f) / 0.5f);
                    SetPose(actor, y, actor.yaw, pitch, 0, Stretch(k), 1 - Smooth((k - 0.75f) / 0.25f));
                    if (k >= 1) StartHidden(actor);
                    break;
                }

                case Phase.Hidden:
                    SetPose(actor, -diveDepth, actor.yaw, 0, 0, Vector3.one, 0);
                    break;

                case Phase.Pop:
                {
                    float h = k * k * (2 - k);
                    actor.position = Vector3.Lerp(Vector3.zero, actor.to, h);
                    float y = Mathf.Lerp(-popDepth, 0, k) + 4 * popArc * k * (1 - k);
                    // Bay ra người thẳng, xoay một vòng quanh trục đứng, đáp bằng chân.
                    actor.yaw = actor.restYaw + popSpin * Smooth(k / 0.85f);
                    SetPose(actor, y, actor.yaw, 0, 0, Stretch(k), Smooth(k / 0.12f));
                    if (k >= 1) StartLand(actor);
                    break;
                }

                case Phase.Land:
                {
                    float t = actor.clock;
                    float scaleY = 1 - landSquash * Mathf.Exp(-6 * t) * Mathf.Cos(2 * Mathf.PI * 3 * t);
                    float settle = Mathf.Clamp01((t - 0.2f) / 0.3f);
                    float roll = t < 0.2f ? 0 : 8 * Mathf.Sin(settle * Mathf.PI * 4) * (1 - settle);
                    SetPose(actor, 0, actor.yaw, 0, roll, Thin(scaleY), 1);
                    if (k >= 1) StartRest(actor, Range(restTime.x, restTime.y));
                    break;
                }
            }
        }

        void AnimateRest(Actor actor, float dt)
        {
            if (actor.watching != null)
            {
                if (!IsIdle(actor.watching)) actor.watchUntil = _time + 0.4f;
                if (_time > actor.watchUntil) actor.watching = null;
            }

            actor.yaw = SmoothYaw(actor.yaw, RestYaw(actor), dt, 8);
            float breath = 1 + BreathAmount * Mathf.Sin(2 * Mathf.PI * (_time / BreathPeriod + actor.personality));
            SetPose(actor, 0, actor.yaw, 0, 0, Thin(breath), 1);
            if (actor.clock >= actor.duration && actor.watching == null) StartStroll(actor);
        }

        float RestYaw(Actor actor)
        {
            if (actor.watching != null)
            {
                var target = actor.watching;
                bool inHole = target.phase == Phase.Hidden || target.phase == Phase.Dive && target.swallowed;
                return YawToward(actor.position, inHole ? Vector3.zero : target.position);
            }
            float glance = glanceAngle * Mathf.Sin(2 * Mathf.PI * (_time / GlancePeriod + actor.personality * 0.73f));
            return Mathf.LerpAngle(actor.restYaw, YawToward(actor.position, _cameraLocal), cameraFacing) + glance;
        }

        void AnimateStroll(Actor actor, float dt, float k)
        {
            float s = Mathf.SmoothStep(0, 1, k);
            actor.angle = Mathf.Lerp(actor.fromAngle, actor.toAngle, s);
            actor.radius = Mathf.Lerp(actor.fromRadius, actor.toRadius, s);
            var next = GroundPosition(actor.angle, actor.radius);
            var delta = next - actor.position;
            actor.position = next;

            float speed = delta.magnitude / Mathf.Max(dt, 1e-4f);
            float cadence = Mathf.Clamp(strollCadence * speed / strollSpeed, 0.35f, 1.3f);
            actor.rig.SetRunCadence(cadence);
            actor.step += dt * cadence * Mathf.PI * 3;
            if (delta.sqrMagnitude > 1e-8f)
                actor.yaw = SmoothYaw(actor.yaw, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, dt, 10);
            SetPose(actor, 0, actor.yaw, 4, Mathf.Sin(actor.step) * waddleAngle, Vector3.one, 1);

            if (k >= 1 || actor.clock > 0.2f && Blocked(actor))
                StartRest(actor, Range(restTime.x, restTime.y));
        }

        bool Blocked(Actor actor)
        {
            float radians = actor.yaw * Mathf.Deg2Rad;
            var forward = new Vector3(Mathf.Sin(radians), 0, Mathf.Cos(radians));
            foreach (var other in _actors)
            {
                if (other == actor || other.opacity < 0.5f) continue;
                var offset = other.position - actor.position;
                if (offset.sqrMagnitude < personalSpace * personalSpace && Vector3.Dot(offset, forward) > 0)
                    return true;
            }
            return false;
        }

        void StartPhase(Actor actor, Phase phase, float duration)
        {
            actor.phase = phase;
            actor.clock = 0;
            actor.duration = Mathf.Max(0.01f, duration);
        }

        void StartRest(Actor actor, float duration)
        {
            actor.rig.Stop();
            actor.restYaw = actor.yaw;
            StartPhase(actor, Phase.Rest, duration);
        }

        void StartStroll(Actor actor)
        {
            int turn = _random.NextDouble() < 0.3 ? -actor.preferredTurn : actor.preferredTurn;
            float bestAngle = actor.angle, bestRadius = actor.radius, bestScore = -1;
            for (int i = 0; i < 4; i++)
            {
                float angle = actor.angle + turn * Range(strollStep.x, strollStep.y);
                float radius = Range(BandMin, BandMax);
                float score = Clearance(actor, GroundPosition(angle, radius));
                if (score <= bestScore) continue;
                bestScore = score;
                bestAngle = angle;
                bestRadius = radius;
            }

            actor.fromAngle = actor.angle;
            actor.fromRadius = actor.radius;
            actor.toAngle = bestAngle;
            actor.toRadius = bestRadius;
            float length = 0;
            var previous = actor.position;
            for (int i = 1; i <= 8; i++)
            {
                float t = i / 8f;
                var point = GroundPosition(Mathf.Lerp(actor.fromAngle, bestAngle, t), Mathf.Lerp(actor.fromRadius, bestRadius, t));
                length += (point - previous).magnitude;
                previous = point;
            }
            actor.to = GroundPosition(bestAngle, bestRadius);
            StartPhase(actor, Phase.Stroll, length / (strollSpeed * actor.speedFactor));
            RunWithoutDust(actor.rig);
        }

        void StartAlert(Actor actor)
        {
            actor.watching = null;
            actor.rig.Stop();
            StartPhase(actor, Phase.Alert, actor.wait);
        }

        void StartHidden(Actor actor)
        {
            // Đưa animator về dáng đứng: clip Jump là cú lao đầu, giữ nó thì lúc bật ra sẽ đáp bằng đầu.
            actor.rig.Stop();
            actor.rig.animator.Rebind();
            actor.rig.animator.speed = 1;
            actor.rig.animator.Update(0);
            StartPhase(actor, Phase.Hidden, float.MaxValue);
            _queue[_queued++] = actor;
        }

        void StartRunUp(Actor actor)
        {
            actor.from = actor.position;
            var outward = new Vector3(actor.position.x, 0, actor.position.z).normalized;
            actor.to = outward * (OpeningRadius + actor.bodyRadius * 0.6f);
            StartPhase(actor, Phase.RunUp, (actor.to - actor.from).magnitude / runUpSpeed);
            RunWithoutDust(actor.rig);
        }

        void StartPop(Actor actor)
        {
            float bestAngle = 0, bestRadius = BandMin, bestScore = -1;
            for (int i = 0; i < 6; i++)
            {
                float angle = Range(0, 360);
                float radius = Range(BandMin, BandMax);
                float score = Clearance(actor, GroundPosition(angle, radius));
                if (score <= bestScore) continue;
                bestScore = score;
                bestAngle = angle;
                bestRadius = radius;
            }
            actor.angle = bestAngle;
            actor.radius = bestRadius;
            actor.to = GroundPosition(bestAngle, bestRadius);
            actor.position = Vector3.zero;
            actor.restYaw = actor.yaw = YawToward(Vector3.zero, actor.to);
            _holeV += spitKick;
            StartPhase(actor, Phase.Pop, popDuration);
            Notify(actor);
        }

        void StartLand(Actor actor)
        {
            actor.position = actor.to;
            actor.rig.Stop();
            if (landDust > 0)
            {
                actor.rig.dust.gameObject.SetActive(true);
                actor.rig.dust.Emit(landDust);
                actor.rig.dust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            StartPhase(actor, Phase.Land, landDuration);
        }

        /// <summary>Mọi con đang đi hoặc nghỉ dừng lại, quay sang theo dõi con vừa nhảy hoặc vừa bật ra.</summary>
        void Notify(Actor performer)
        {
            foreach (var other in _actors)
            {
                if (other == performer || !IsIdle(other)) continue;
                if (other.phase == Phase.Stroll) StartRest(other, Range(restTime.x, restTime.y));
                other.watching = performer;
                other.watchUntil = _time + 0.4f;
            }
        }

        static void RunWithoutDust(AgentRig rig)
        {
            rig.Run();
            rig.dust.gameObject.SetActive(false);
        }

        /// <summary>Khoảng cách tới con gần nhất, tính cả điểm đích chặng đi và điểm đáp của chúng.</summary>
        float Clearance(Actor actor, Vector3 point)
        {
            float clearance = float.MaxValue;
            foreach (var other in _actors)
            {
                if (other == actor) continue;
                clearance = Mathf.Min(clearance, (other.position - point).sqrMagnitude);
                if (other.phase == Phase.Stroll || other.phase == Phase.Pop || other.phase == Phase.Hidden)
                    clearance = Mathf.Min(clearance, (other.to - point).sqrMagnitude);
            }
            return clearance;
        }

        void AnimateHole(float dt, bool waiting)
        {
            float omega = 2 * Mathf.PI * holeFrequency;
            float target = waiting ? holeOpen : 0;
            _holeV += (-omega * omega * (_holeX - target) - 2 * holeDamping * omega * _holeV) * dt;
            _holeX = Mathf.Clamp(_holeX + _holeV * dt, -holeFlex, holeFlex);
            float breath = Mathf.Sin(_time * 2 * Mathf.PI / breathDuration) * breathAmount;
            _scenery.SetOpening(OpeningRadius * (1 + breath + _holeX));
        }

        Vector3 GroundPosition(float angle, float radius)
        {
            float radians = angle * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(radians) * radius, 0, Mathf.Sin(radians) * radius * ringDepth);
        }

        float TangentYaw(float angle, int turn)
        {
            float radians = angle * Mathf.Deg2Rad;
            return Mathf.Atan2(-Mathf.Sin(radians) * turn, Mathf.Cos(radians) * ringDepth * turn) * Mathf.Rad2Deg;
        }

        static float OutwardAngle(Vector3 point) => Mathf.Atan2(point.z, point.x) * Mathf.Rad2Deg;

        static float YawToward(Vector3 from, Vector3 to)
        {
            float dx = to.x - from.x, dz = to.z - from.z;
            return Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
        }

        static float SmoothYaw(float yaw, float target, float dt, float sharpness) =>
            Mathf.LerpAngle(yaw, target, 1 - Mathf.Exp(-sharpness * dt));

        static float Smooth(float x) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(x));

        static Vector3 Thin(float scaleY)
        {
            float thin = 1 / Mathf.Sqrt(scaleY);
            return new Vector3(thin, scaleY, thin);
        }

        /// <summary>Vươn dài người lúc bật lên rồi trở lại dáng thường khi đang bay.</summary>
        static Vector3 Stretch(float k) => Thin(1 + 0.22f * Mathf.Sin(Mathf.Min(1, k * 4) * Mathf.PI));

        float Range(float min, float max) => min + (float)_random.NextDouble() * (max - min);

        void SetPose(Actor actor, float height, float yaw, float pitch, float roll, Vector3 scale, float opacity)
        {
            var rig = actor.rig;
            var ground = actor.position + Vector3.up * GroundLift;
            rig.transform.SetLocalPositionAndRotation(ground + Vector3.up * height,
                Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(pitch, 0, roll));
            rig.transform.localScale = scale * actorScale;
            rig.AnchorShadow(stage.TransformPoint(ground));

            float footDistance = actor.position.x * actor.position.x + actor.position.z * actor.position.z;
            float mouth = OpeningRadius * (1 + _holeX);
            rig.shadow.enabled = opacity >= 0.5f && footDistance > mouth * mouth;
            if (actor.opacity == opacity) return;
            actor.body.SetFloat(OpacityId, opacity);
            actor.eyes.SetFloat(OpacityId, opacity);
            actor.opacity = opacity;
        }

        void LateUpdate()
        {
            if (!_leaving) ResizeOutput();
            showcaseCamera.enabled = !_leaving && (_playing || _redraw || !_texture.IsCreated());
            _redraw = false;
        }

        void ResizeOutput()
        {
            int width = Mathf.Max(1, Screen.width), height = Mathf.Max(1, Screen.height);
            if (width == _width && height == _height) return;
            _width = width;
            _height = height;

            float aspect = (float)width / height;
            int renderWidth = Mathf.Min(width, 720);
            int renderHeight = Mathf.Max(1, Mathf.RoundToInt(renderWidth / aspect));
            ReleaseTexture();
            _texture = new RenderTexture(renderWidth, renderHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "Home Garden",
                filterMode = FilterMode.Bilinear
            };
            output.texture = _texture;
            output.enabled = true;
            showcaseCamera.targetTexture = _texture;
            showcaseCamera.aspect = aspect;
            Quaternion localRotation = showcaseCamera.transform.localRotation;
            float distance = Vector3.Dot(-_cameraOrigin, localRotation * Vector3.forward);
            float widthAtGround = _scenery.ViewWidth;
            float heightAtGround = widthAtGround / aspect;
            float halfHeight = heightAtGround / (2 * distance);
            showcaseCamera.fieldOfView = 2 * Mathf.Atan(halfHeight) * Mathf.Rad2Deg;
            showcaseCamera.transform.localPosition = _cameraOrigin
                + localRotation * new Vector3((0.5f - _scenery.MouthCenterX) * widthAtGround,
                    (0.5f - islandScreenHeight) * heightAtGround, 0);
            _scenery.Layout(showcaseCamera, aspect, islandScreenHeight);
            _redraw = true;
        }

        void ReleaseTexture()
        {
            if (!_texture) return;
            _texture.Release();
            Destroy(_texture);
        }
    }
}
