using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    public sealed class HomeShowcase : MonoBehaviour
    {
        [Serializable]
        sealed class Character
        {
            public string color;
            public bool outerRing;
            public float angle;
        }

        enum Phase { Walking, Pulling, Dropping }

        sealed class Actor
        {
            public AgentRig rig;
            public Material body, eyes;
            public HomeGardenExpression expression;
            public Phase phase;
            public float angle, clock, radius, speed, opacity = 1;
            public float nearbyReaction = -1;
        }

        static readonly int ColorId = Shader.PropertyToID("_BaseColor");
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        static readonly int ShadowColorId = Shader.PropertyToID("_Color");

        [Header("Scene")]
        [SerializeField] RawImage output;
        [SerializeField] Camera showcaseCamera;
        [SerializeField] Transform stage;
        [SerializeField] VisualsSO visuals;
        [SerializeField] Shader characterShader;
        [SerializeField] Texture2D alarmFace;
        [SerializeField] HomeGardenScenery.Settings garden = new HomeGardenScenery.Settings();
        [SerializeField, Range(0.35f, 0.55f)] float islandScreenHeight = 0.445f;

        [Header("Characters")]
        [SerializeField] Character[] characters =
        {
            new Character { color = "R", angle = 30 }, new Character { color = "B", angle = 150 },
            new Character { color = "Y", angle = 270 },
        };
        [SerializeField, Min(0.1f)] float actorScale = 0.52f;
        [SerializeField, Min(0.1f)] float innerRadius = 0.88f;
        [SerializeField, Min(0.1f)] float outerRadius = 1.48f;
        [SerializeField, Min(0)] float innerSpeed = 20;
        [SerializeField, Min(0)] float outerSpeed = 14;
        [SerializeField, Range(0.1f, 1)] float walkAnimationSpeed = 0.40f;
        [SerializeField, Min(0)] float stepHeight = 0.021f;
        [SerializeField, Range(0.5f, 1)] float ringDepth = 0.83f;
        [SerializeField, Min(0)] float walkingClearance = 0.06f;
        [SerializeField, Min(0)] float dropHeight = 0.86f;
        [SerializeField, Min(0)] float nearbyDistance = 1.46f;
        [SerializeField, Min(0)] float retreatDistance = 0.24f;

        [Header("Hole")]
        [Tooltip("Bán kính miệng hố trong ảnh nền; dùng làm thước đo cả cảnh, không đổi kích thước hố hiển thị.")]
        [SerializeField, Min(0.1f)] float mouthRadius = 0.69f;
        [Tooltip("Thu nhỏ miệng hố hiển thị so với ảnh nền; nhân vật đi sát vành hố theo kích thước này.")]
        [SerializeField, Range(0.5f, 1)] float holeScale = 0.8f;
        [SerializeField, Min(0.1f)] float breathDuration = 4;
        [SerializeField, Range(0, 0.2f)] float breathAmount = 0.04f;
        [SerializeField, Range(0, 0.5f)] float pullExpansion = 0.22f;
        [SerializeField, Min(0.1f)] float pullInterval = 2.4f;
        [SerializeField, Min(0.1f)] float pullDuration = 2.6f;
        [SerializeField, Range(0.05f, 0.4f)] float recognitionPortion = 0.16f;
        [SerializeField, Range(0.45f, 0.7f)] float spiralStartsAt = 0.53f;
        [SerializeField, Min(0)] float pullTurn = 200;
        [SerializeField, Min(0.1f)] float dropDuration = 1.1f;

        readonly System.Random _random = new System.Random();
        Actor[] _actors;
        Sprite _faceSprite;
        HomeGardenScenery _scenery;
        RenderTexture _texture;
        Vector3 _cameraOrigin;
        float _time, _nextPull;
        int _nextActor, _width, _height;
        bool _playing, _popupOpen, _leaving, _redraw;

        void Awake()
        {
            _cameraOrigin = showcaseCamera.transform.localPosition;
            showcaseCamera.backgroundColor = Color.clear;
            _scenery = new HomeGardenScenery(garden, stage, showcaseCamera, mouthRadius);
            _faceSprite = Sprite.Create(alarmFace, new Rect(0, 0, alarmFace.width, alarmFace.height),
                new Vector2(0.5f, 0.5f), alarmFace.width);

            _actors = new Actor[characters != null ? characters.Length : 0];
            for (int i = 0; i < _actors.Length; i++)
                _actors[i] = CreateActor(characters[i]);
            ResetPose();
        }

        Actor CreateActor(Character character)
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
            float configuredRadius = character.outerRing ? Mathf.Max(outerRadius, innerRadius + 0.30f) : innerRadius;
            float noEntryRadius = MaxMouthRadius + WalkingBodyRadius(rig) + walkingClearance;
            float innerSafeRadius = noEntryRadius / ringDepth;
            return new Actor
            {
                rig = rig, body = body, eyes = eyes,
                expression = new HomeGardenExpression(rig.transform, garden.sphere, _faceSprite, body),
                radius = character.outerRing ? Mathf.Max(configuredRadius, innerSafeRadius + 0.30f)
                    : Mathf.Max(configuredRadius, innerSafeRadius),
                speed = character.outerRing ? outerSpeed : -innerSpeed
            };
        }

        float OpeningRadius => mouthRadius * holeScale;
        float MaxMouthRadius => OpeningRadius * (1 + breathAmount + pullExpansion);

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
            if (_faceSprite) Destroy(_faceSprite);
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
            foreach (var actor in _actors)
                actor.rig.animator.speed = _playing ? walkAnimationSpeed : 0;
            if (!animate)
            {
                ResetPose();
                _redraw = true;
            }
        }

        void ResetPose()
        {
            _time = 0;
            _nextPull = pullInterval;
            _nextActor = 0;
            for (int i = 0; i < _actors.Length; i++)
            {
                var actor = _actors[i];
                actor.phase = Phase.Walking;
                actor.clock = 0;
                actor.angle = characters[i].angle;
                actor.nearbyReaction = -1;
                actor.rig.Stop();
                actor.rig.animator.Rebind();
                actor.rig.animator.speed = 0;
                actor.rig.animator.Update(0);
                SetPose(actor, actor.angle, actor.radius, 0, 1, 1);
            }
            _scenery.SetOpening(OpeningRadius);
        }

        void Update()
        {
            if (!_playing) return;

            float dt = Time.unscaledDeltaTime;
            _time += dt;
            if (_time >= _nextPull && _actors.Length > 0)
            {
                var selected = _actors[_nextActor];
                if (selected.phase == Phase.Walking)
                {
                    selected.phase = Phase.Pulling;
                    selected.clock = 0;
                    var location = GroundPosition(selected.angle, selected.radius);
                    foreach (var other in _actors)
                        if (other.phase == Phase.Walking && (location - GroundPosition(other.angle, other.radius)).sqrMagnitude
                            < nearbyDistance * nearbyDistance)
                            other.nearbyReaction = 0;
                }
                _nextActor = (_nextActor + 1) % _actors.Length;
                _nextPull += Mathf.Max(pullInterval, pullDuration);
            }

            float influence = 0;
            foreach (var actor in _actors)
                influence = Mathf.Max(influence, AnimateActor(actor, dt));

            float breath = Mathf.Sin(_time * 2 * Mathf.PI / breathDuration) * breathAmount;
            _scenery.SetOpening(OpeningRadius * (1 + breath + influence * pullExpansion));
        }

        float AnimateActor(Actor actor, float dt)
        {
            actor.clock += dt;
            switch (actor.phase)
            {
                case Phase.Pulling:
                    return AnimatePull(actor);

                case Phase.Dropping:
                    float drop = Mathf.Clamp01(actor.clock / dropDuration);
                    SetPose(actor, actor.angle, actor.radius, dropHeight * (1 - drop) * (1 - drop), 1,
                        Mathf.SmoothStep(0, 1, Mathf.Clamp01(drop * 5)));
                    if (drop >= 1) actor.phase = Phase.Walking;
                    return 0;

                default:
                    float fright = NearbyFright(actor, dt);
                    actor.angle = Mathf.Repeat(actor.angle + actor.speed * dt * (1 - fright), 360);
                    float step = Mathf.Sin(actor.clock * 8) * stepHeight;
                    SetPose(actor, actor.angle, actor.radius + retreatDistance * fright,
                        Mathf.Max(0, step) * (1 - fright), 1, 1, fright, fright * 0.70f, 1 - fright * 0.64f);
                    return 0;
            }
        }

        float NearbyFright(Actor actor, float dt)
        {
            if (actor.nearbyReaction < 0) return 0;
            actor.nearbyReaction += dt;
            float phase = Mathf.InverseLerp(0.08f, 1.12f, actor.nearbyReaction);
            if (phase >= 1) actor.nearbyReaction = -1;
            return Mathf.Sin(Mathf.PI * phase);
        }

        float AnimatePull(Actor actor)
        {
            float pull = Mathf.Clamp01(actor.clock / pullDuration);
            float turn = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, recognitionPortion, pull));
            float drag = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(recognitionPortion, spiralStartsAt, pull));
            float spiralPhase = Mathf.InverseLerp(spiralStartsAt, 1, pull);
            float spiral = (1 - Mathf.Cos(spiralPhase * Mathf.PI)) * 0.5f;
            float edge = Mathf.Min(actor.radius, (MaxMouthRadius + WalkingBodyRadius(actor.rig) * 0.8f) / ringDepth);
            float radius = Mathf.Lerp(actor.radius, edge, drag) * (1 - spiral);
            float opacity = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.85f, 1, pull));
            float alarm = turn * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.75f, 1, pull)));
            float gait = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(recognitionPortion, recognitionPortion + 0.10f, pull))
                * (1 - spiral) * 2.8f;
            SetPose(actor, actor.angle + Mathf.Sign(actor.speed) * pullTurn * spiral, radius,
                -0.46f * spiral, Mathf.Lerp(1, 0.2f, spiral), opacity, turn, alarm, gait);
            if (pull >= 1)
            {
                actor.phase = Phase.Dropping;
                actor.angle = PickDropAngle(actor);
                actor.clock = 0;
                SetPose(actor, actor.angle, actor.radius, dropHeight, 1, 0);
            }
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, 0.22f, pull))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.72f, 1, pull)));
        }

        float PickDropAngle(Actor actor)
        {
            float bestAngle = 0, bestClearance = -1;
            for (int i = 0; i < 5; i++)
            {
                float candidate = (float)_random.NextDouble() * 360;
                float clearance = 180;
                foreach (var other in _actors)
                    if (other != actor && other.radius == actor.radius)
                        clearance = Mathf.Min(clearance, Mathf.Abs(Mathf.DeltaAngle(candidate, other.angle)));
                if (clearance <= bestClearance) continue;
                bestClearance = clearance;
                bestAngle = candidate;
            }
            return bestAngle;
        }

        Vector3 GroundPosition(float angle, float radius)
        {
            float radians = angle * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(radians) * radius, 0.012f, Mathf.Sin(radians) * radius * ringDepth);
        }

        void SetPose(Actor actor, float angle, float radius, float height, float scale, float opacity,
            float turn = 0, float alarm = 0, float gait = 1)
        {
            var ground = GroundPosition(angle, radius);
            float radians = angle * Mathf.Deg2Rad;
            var inward = new Vector3(-Mathf.Cos(radians), 0, -Mathf.Sin(radians) * ringDepth);
            var direction = new Vector3(-Mathf.Sin(radians), 0, Mathf.Cos(radians) * ringDepth) * Mathf.Sign(actor.speed);
            var rotation = Quaternion.Slerp(Quaternion.LookRotation(direction), Quaternion.LookRotation(inward), turn);
            rotation *= Quaternion.Euler(-alarm * 16, 0, alarm * 4);
            var rig = actor.rig;
            rig.transform.SetLocalPositionAndRotation(ground + Vector3.up * height, rotation);
            rig.transform.localScale = Vector3.one * (actorScale * scale);
            rig.AnchorShadow(stage.TransformPoint(ground));
            if (_playing && actor.phase != Phase.Dropping)
            {
                if (rig.Current != AgentRig.Pose.Running)
                {
                    rig.Run();
                    rig.dust.gameObject.SetActive(false);
                }
                rig.animator.speed = walkAnimationSpeed * gait;
            }
            else if (rig.Current == AgentRig.Pose.Running)
            {
                rig.Stop();
            }

            // Giữ mặt mắt thường khi hoảng/bị hút; không đổi sang mặt có miệng.
            actor.expression.Show(0, opacity);
            actor.eyes.SetFloat(OpacityId, opacity);
            rig.shadow.enabled = opacity > 0.5f && actor.phase != Phase.Dropping
                && (actor.phase != Phase.Pulling || ground.x * ground.x + ground.z * ground.z > MaxMouthRadius * MaxMouthRadius);
            if (actor.opacity != opacity)
            {
                actor.body.SetFloat(OpacityId, opacity);
                actor.opacity = opacity;
            }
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
