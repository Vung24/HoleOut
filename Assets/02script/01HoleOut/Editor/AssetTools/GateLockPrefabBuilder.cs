using System;
using HoleOut.Runtime;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Tạo prefab cổng băng khóa (Assets/03prefab/Gameplay/Mechanics/GateLock.prefab),
    /// prefab hiệu ứng vỡ băng (GateLockUnlockFx.prefab), các material URP đi kèm và gắn vào HoleOutVisuals.
    /// Chạy lại an toàn: prefab có sẵn được ghi đè tại chỗ, giữ nguyên GUID.
    /// </summary>
    public static class GateLockPrefabBuilder
    {
        const string PrefabFolder = "Assets/03prefab/Gameplay/Mechanics";
        const string PrefabPath = PrefabFolder + "/GateLock.prefab";
        const string UnlockFxPrefabPath = PrefabFolder + "/GateLockUnlockFx.prefab";
        const string ArtFolder = "Assets/04art/Gameplay/Mechanics/GateLock";
        const string DoorShaderName = "HoleOut/Gate Lock Door";
        const string ParticleShaderName = "Universal Render Pipeline/Particles/Unlit";

        const string IceMaterialPath = ArtFolder + "/HoleOutGateLockIce.mat";
        const string CountMaterialPath = ArtFolder + "/GateLockIceCount.mat";
        const string ShardsMaterialPath = ArtFolder + "/GateLockIceShards.mat";
        const string SparkleMaterialPath = ArtFolder + "/GateLockFrostSparkle.mat";
        const string MistMaterialPath = ArtFolder + "/GateLockFrostMist.mat";

        const string ShardsTexturePath = ArtFolder + "/GateLockIceShards.png";
        const string SparkleTexturePath = ArtFolder + "/GateLockFrostSparkle.png";
        const string MistTexturePath = ArtFolder + "/GateLockFrostMist.png";

        const int AmbientFrostSortingOrder = 25;
        const int CountSortingOrder = 31;
        const int TickFrostSortingOrder = 33;
        const int FxSortingOrder = 36;

        [MenuItem("Tools/HoleOut/Build Gate Lock Prefab")]
        public static void Build()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsBuilder.VisualsPath);
            if (!visuals) { Debug.LogError("[HoleOut] Thiếu HoleOutVisuals."); return; }
            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/03prefab/Gameplay", "Mechanics");

            visuals.gateLock ??= new GateLockSettings();
            SyncIceDefaults(visuals.gateLock);

            var font = visuals.numberFont ? visuals.numberFont : visuals.font;
            var iceMat = EnsureIceMaterial();
            var countMat = EnsureCountMaterial(font);
            var shardsMat = EnsureParticleMaterial(ShardsMaterialPath, "GateLockIceShards", ShardsTexturePath, additive: false, renderQueue: 3000);
            var sparkleMat = EnsureParticleMaterial(SparkleMaterialPath, "GateLockFrostSparkle", SparkleTexturePath, additive: true, renderQueue: 3010);
            var mistMat = EnsureParticleMaterial(MistMaterialPath, "GateLockFrostMist", MistTexturePath, additive: false, renderQueue: 2995);

            visuals.gateLock.prefab = BuildLockPrefab(iceMat, countMat, font, sparkleMat, shardsMat, visuals.gateLock);

            var unlockFx = BuildUnlockFxPrefab(shardsMat, sparkleMat, mistMat);
            visuals.gateLock.unlockEffect = unlockFx;

            EditorUtility.SetDirty(visuals);
            AssetDatabase.SaveAssets();
            Debug.Log("[HoleOut] Đã dựng cổng băng " + PrefabPath + " và " + UnlockFxPrefabPath + ", gắn vào HoleOutVisuals.");
        }

        static void SyncIceDefaults(GateLockSettings s)
        {
            // Đồng bộ thông số chuẩn của cổng băng 3D (khớp bề dày tường viền và kích cỡ số nổi trên mặt băng).
            s.doorHeight = 0.52f;
            s.doorThickness = 0.48f;
            s.doorInset = -0.02f;
            s.doorRadius = 0.16f;
            s.doorBevel = 0.10f;
            if (s.maxCrack <= 0.01f) s.maxCrack = 0.65f;
            s.labelLift = 0.07f;
            s.labelSize = 0.9f;
            s.tickDuration = 0.30f;
            s.countPunch = 1.48f;
            s.bodyPunch = 1.06f;
            s.tickShake = 8f;
            s.unlockDuration = 0.24f;
            s.unlockRise = 0.26f;
            s.unlockPunch = 1.35f;
            s.unlockFlash = 0.72f;
            s.colorRestoreDuration = 0.38f;
            s.effectScale = 0.95f;
        }

        static Material EnsureIceMaterial()
        {
            var shader = Shader.Find(DoorShaderName);
            if (!shader) throw new InvalidOperationException("Thiếu shader " + DoorShaderName);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(IceMaterialPath);
            if (!mat)
            {
                mat = new Material(shader) { name = "HoleOutGateLockIce" };
                AssetDatabase.CreateAsset(mat, IceMaterialPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", new Color(0.82f, 0.94f, 0.99f, 1f));
            mat.SetFloat("_GateTint", 0f);
            mat.SetColor("_CrownTopColor", new Color(0.97f, 0.99f, 1.0f, 1f));
            mat.SetColor("_CrownMidColor", new Color(0.56f, 0.85f, 0.98f, 1f));
            mat.SetColor("_RimCyanColor", new Color(0.32f, 0.73f, 0.96f, 1f));
            mat.SetColor("_DripMidColor", new Color(0.20f, 0.62f, 0.92f, 1f));
            mat.SetColor("_DripDeepColor", new Color(0.06f, 0.38f, 0.78f, 1f));
            mat.SetVector("_LightDir", new Vector4(-0.30f, 0.95f, 0f, 0f));
            mat.SetFloat("_DoorTop", 0.52f);
            mat.SetFloat("_FrostEdge", 0.05f);
            mat.SetFloat("_FrostSpeckle", 0.18f);
            mat.SetFloat("_SheenSpeed", 0.32f);
            mat.SetFloat("_SheenPeriod", 3.4f);
            mat.SetFloat("_SheenWidth", 0.12f);
            mat.SetFloat("_SheenStrength", 0.32f);
            mat.SetFloat("_Crack", 0f);
            mat.SetFloat("_CrackReach", 1.3f);
            mat.SetFloat("_CrackWidth", 0.022f);
            mat.SetFloat("_Flash", 0f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material EnsureCountMaterial(TMP_FontAsset font)
        {
            if (!font || !font.material) return null;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(CountMaterialPath);
            if (!mat)
            {
                mat = new Material(font.material) { name = "GateLockIceCount" };
                AssetDatabase.CreateAsset(mat, CountMaterialPath);
            }
            else
            {
                mat.CopyPropertiesFromMaterial(font.material);
            }

            // Chữ trắng kem nổi viền nâu ấm + bóng khối vàng nâu phía dưới để tương phản sắc nét trên nền băng trắng xanh.
            mat.SetColor("_FaceColor", new Color(1f, 0.97f, 0.92f, 1f));
            mat.SetFloat("_FaceDilate", 0.16f);
            mat.SetColor("_OutlineColor", new Color(0.38f, 0.16f, 0.03f, 1f));
            mat.SetFloat("_OutlineWidth", 0.30f);
            mat.SetFloat("_OutlineSoftness", 0.025f);
            mat.EnableKeyword("OUTLINE_ON");

            mat.SetColor("_UnderlayColor", new Color(0.60f, 0.27f, 0.03f, 0.98f));
            mat.SetFloat("_UnderlayOffsetX", 0f);
            mat.SetFloat("_UnderlayOffsetY", -0.95f);
            mat.SetFloat("_UnderlayDilate", 0.38f);
            mat.SetFloat("_UnderlaySoftness", 0.05f);
            mat.EnableKeyword("UNDERLAY_ON");

            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material EnsureParticleMaterial(string path, string name, string texturePath, bool additive, int renderQueue)
        {
            var shader = Shader.Find(ParticleShaderName);
            if (!shader) throw new InvalidOperationException("Thiếu shader " + ParticleShaderName);

            var tex = LoadParticleTexture(texturePath);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_BlendOp", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.SetFloat("_ColorMode", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = renderQueue;
            mat.enableInstancing = false;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GateLock BuildLockPrefab(Material iceMaterial, Material countMaterial, TMP_FontAsset font,
            Material sparkleMaterial, Material shardsMaterial, GateLockSettings settings)
        {
            var root = new GameObject("GateLock");
            try
            {
                // 1. Khối băng 3D (mesh xem trước dài một ô; lúc chạy dựng lại theo độ dài cổng).
                var doorGo = new GameObject("Door", typeof(MeshFilter), typeof(MeshRenderer));
                doorGo.transform.SetParent(root.transform, false);
                var doorFilter = doorGo.GetComponent<MeshFilter>();
                var preview = GateLock.BuildDoorMesh(BoardSpace.BoardCell - 2f * settings.doorInset, settings.doorThickness,
                    settings.doorHeight, settings.doorRadius, settings.doorBevel);
                preview.name = "GateLockIcePreview";
                doorFilter.sharedMesh = preview;
                var doorRenderer = doorGo.GetComponent<MeshRenderer>();
                doorRenderer.sharedMaterial = iceMaterial;
                doorRenderer.shadowCastingMode = ShadowCastingMode.Off;
                doorRenderer.receiveShadows = false;

                // 2. Chữ số đếm nổi viền nâu ấm đặt trực tiếp giữa mặt khối băng.
                var label = new GameObject("Label").transform;
                label.SetParent(root.transform, false);
                label.localPosition = Vector3.up * (settings.doorHeight + settings.labelLift);
                label.localScale = Vector3.one * settings.labelSize;

                var countGo = new GameObject("Count");
                countGo.transform.SetParent(label, false);
                countGo.transform.localPosition = Vector3.zero;
                var count = countGo.AddComponent<TextMeshPro>();
                if (font) count.font = font;
                if (countMaterial) count.fontSharedMaterial = countMaterial;
                count.text = "4";
                count.fontSize = 5.4f;
                count.fontStyle = FontStyles.Bold;
                count.color = Color.white;
                count.alignment = TextAlignmentOptions.Center;
                count.rectTransform.sizeDelta = new Vector2(1.1f, 0.8f);
                var countRenderer = countGo.GetComponent<MeshRenderer>();
                countRenderer.sortingOrder = CountSortingOrder;
                countRenderer.shadowCastingMode = ShadowCastingMode.Off;
                countRenderer.receiveShadows = false;

                // 3. Hạt tuyết nhấp nháy nhẹ quanh khối băng lúc đang khóa.
                var ambientFrost = CreateAmbientFrost(root.transform, sparkleMaterial, settings);

                // 4. Hạt vụn băng bắn nhẹ mỗi lần số giảm một nấc.
                var tickFrost = CreateTickFrost(root.transform, shardsMaterial, settings);

                root.AddComponent<GateLock>().EditorInit(doorFilter, doorRenderer, label, count, ambientFrost, tickFrost);

                var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                foreach (var sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(PrefabPath))
                    if (sub is Mesh) AssetDatabase.RemoveObjectFromAsset(sub);
                AssetDatabase.AddObjectToAsset(preview, saved);
                saved.GetComponentInChildren<MeshFilter>().sharedMesh = preview;
                PrefabUtility.SavePrefabAsset(saved);
                return saved.GetComponent<GateLock>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static ParticleSystem CreateAmbientFrost(Transform parent, Material sparkleMaterial, GateLockSettings settings)
        {
            var go = new GameObject("AmbientFrost", typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, settings.doorHeight + 0.03f, 0f);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 2f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.11f, 0.21f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 90f * Mathf.Deg2Rad);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 14;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 2.2f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(BoardSpace.BoardCell * 0.85f, 0.08f, settings.doorThickness * 0.72f);

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0f)));

            ApplyFadeOut(ps, fadeStart: 0.45f, new Color(0.82f, 0.96f, 1f, 0.85f));

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = sparkleMaterial;
            r.sortingOrder = AmbientFrostSortingOrder;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static ParticleSystem CreateTickFrost(Transform parent, Material shardsMaterial, GateLockSettings settings)
        {
            var go = new GameObject("TickFrost", typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, settings.doorHeight + 0.02f, 0f);
            var ps = go.GetComponent<ParticleSystem>();
            ConfigureBurstSystem(ps, duration: 0.45f, lifeMin: 0.25f, lifeMax: 0.42f,
                speedMin: 1.2f, speedMax: 2.6f, sizeMin: 0.10f, sizeMax: 0.18f, gravity: 1.4f,
                burstCount: 7, radius: 0.25f, mat: shardsMaterial, sortingOrder: TickFrostSortingOrder);
            var main = ps.main;
            main.playOnAwake = false;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(BoardSpace.BoardCell * 0.75f, 0.06f, settings.doorThickness * 0.6f);
            ConfigureShardSheet(ps);
            ApplyFadeOut(ps, fadeStart: 0.55f, new Color(0.92f, 0.98f, 1f, 1f));
            return ps;
        }

        static GameObject BuildUnlockFxPrefab(Material shardsMaterial, Material sparkleMaterial, Material mistMaterial)
        {
            var root = new GameObject("GateLockUnlockFx");
            try
            {
                // 1. Mảnh băng tinh thể xanh-trắng văng bung khi vỡ cửa băng.
                var shardsGo = new GameObject("IceShards", typeof(ParticleSystem));
                shardsGo.transform.SetParent(root.transform, false);
                var shards = shardsGo.GetComponent<ParticleSystem>();
                ConfigureBurstSystem(shards, duration: 0.78f, lifeMin: 0.42f, lifeMax: 0.68f,
                    speedMin: 2.2f, speedMax: 4.8f, sizeMin: 0.18f, sizeMax: 0.34f, gravity: 1.55f,
                    burstCount: 16, radius: 0.36f, mat: shardsMaterial, sortingOrder: FxSortingOrder + 1);
                var shardsMain = shards.main;
                shardsMain.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
                var shardsRot = shards.rotationOverLifetime;
                shardsRot.enabled = true;
                shardsRot.z = new ParticleSystem.MinMaxCurve(-420f * Mathf.Deg2Rad, 420f * Mathf.Deg2Rad);
                ConfigureShardSheet(shards);
                ApplyFadeOut(shards, fadeStart: 0.60f, Color.white);

                // 2. Bụi tuyết và tia băng trắng-xanh tung tóe quanh cổng.
                var sprayGo = new GameObject("FrostSpray", typeof(ParticleSystem));
                sprayGo.transform.SetParent(root.transform, false);
                var spray = sprayGo.GetComponent<ParticleSystem>();
                ConfigureBurstSystem(spray, duration: 0.62f, lifeMin: 0.28f, lifeMax: 0.54f,
                    speedMin: 1.6f, speedMax: 4.2f, sizeMin: 0.16f, sizeMax: 0.36f, gravity: 0.35f,
                    burstCount: 22, radius: 0.32f, mat: sparkleMaterial, sortingOrder: FxSortingOrder + 2);
                var sprayMain = spray.main;
                sprayMain.startRotation = new ParticleSystem.MinMaxCurve(0f, 180f * Mathf.Deg2Rad);
                var spraySize = spray.sizeOverLifetime;
                spraySize.enabled = true;
                spraySize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.3f), new Keyframe(0.22f, 1f), new Keyframe(1f, 0f)));
                ApplyFadeOut(spray, fadeStart: 0.40f, new Color(0.74f, 0.95f, 1f, 1f));

                // 3. Làn sương lạnh trắng xanh tỏa nhanh.
                var mistGo = new GameObject("FrostMist", typeof(ParticleSystem));
                mistGo.transform.SetParent(root.transform, false);
                var mist = mistGo.GetComponent<ParticleSystem>();
                ConfigureBurstSystem(mist, duration: 0.45f, lifeMin: 0.28f, lifeMax: 0.42f,
                    speedMin: 0.5f, speedMax: 1.4f, sizeMin: 0.55f, sizeMax: 0.90f, gravity: -0.1f,
                    burstCount: 6, radius: 0.28f, mat: mistMaterial, sortingOrder: FxSortingOrder);
                var mistSize = mist.sizeOverLifetime;
                mistSize.enabled = true;
                mistSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.55f), new Keyframe(1f, 1.35f)));
                ApplyFadeOut(mist, fadeStart: 0.20f, new Color(0.80f, 0.95f, 1f, 0.52f));

                // 4. Quầng chớp sáng trắng băng ngay khoảnh khắc vỡ.
                var flashGo = new GameObject("IceFlash", typeof(ParticleSystem));
                flashGo.transform.SetParent(root.transform, false);
                var flash = flashGo.GetComponent<ParticleSystem>();
                ConfigureBurstSystem(flash, duration: 0.28f, lifeMin: 0.18f, lifeMax: 0.22f,
                    speedMin: 0f, speedMax: 0f, sizeMin: 1.15f, sizeMax: 1.25f, gravity: 0f,
                    burstCount: 1, radius: 0.01f, mat: sparkleMaterial, sortingOrder: FxSortingOrder + 3);
                var flashSize = flash.sizeOverLifetime;
                flashSize.enabled = true;
                flashSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.4f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.35f)));
                ApplyFadeOut(flash, fadeStart: 0.12f, new Color(0.86f, 0.98f, 1f, 0.90f));

                return PrefabUtility.SaveAsPrefabAsset(root, UnlockFxPrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void ConfigureShardSheet(ParticleSystem ps)
        {
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = 3;
            sheet.numTilesY = 3;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.99f);
        }

        static void ConfigureBurstSystem(ParticleSystem ps, float duration, float lifeMin, float lifeMax,
            float speedMin, float speedMax, float sizeMin, float sizeMax, float gravity, short burstCount,
            float radius, Material mat, int sortingOrder)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = duration;
            main.loop = false;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = Mathf.Max(8, burstCount * 2);

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, burstCount) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = mat;
            r.sortingOrder = sortingOrder;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        static void ApplyFadeOut(ParticleSystem ps, float fadeStart, Color tint)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(tint, 0f), new GradientColorKey(tint, 1f) },
                new[] { new GradientAlphaKey(tint.a, 0f), new GradientAlphaKey(tint.a, fadeStart), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
        }

        static Texture2D LoadParticleTexture(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new InvalidOperationException("Thiếu texture VFX: " + path);
            bool dirty = importer.textureType != TextureImporterType.Default
                || !importer.alphaIsTransparency
                || importer.wrapMode != TextureWrapMode.Clamp
                || importer.mipmapEnabled
                || importer.npotScale != TextureImporterNPOTScale.None
                || !importer.sRGBTexture;
            if (dirty)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.sRGBTexture = true;
                importer.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!tex) throw new InvalidOperationException("Không nạp được texture VFX: " + path);
            return tex;
        }
    }
}
