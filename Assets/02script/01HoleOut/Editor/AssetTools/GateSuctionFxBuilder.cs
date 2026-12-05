using System;
using System.IO;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Dựng mesh quad, material URP Particles/Unlit Additive và prefab Assets/03prefab/Gameplay/GateSuctionFx.prefab,
    /// đồng thời gắn sẵn vào HoleOutVisuals.asset. Chạy lại an toàn: ghi đè tài sản hiện có và giữ nguyên GUID.
    /// </summary>
    public static class GateSuctionFxBuilder
    {
        const string ArtRoot = "Assets/04art/Gameplay/GateSuction";
        const string TextureFolder = ArtRoot + "/Textures";
        const string MaterialFolder = ArtRoot + "/Materials";
        const string QuadMeshPath = ArtRoot + "/GateSuctionQuad.asset";
        const string PrefabPath = "Assets/03prefab/Gameplay/GateSuctionFx.prefab";
        const string ParticleShaderName = "Universal Render Pipeline/Particles/Unlit";

        [MenuItem("Tools/HoleOut/Build Gate Suction FX")]
        public static void Build()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsBuilder.VisualsPath);
            if (!visuals) { Debug.LogError("[HoleOut] Thiếu HoleOutVisuals tại " + VisualsBuilder.VisualsPath); return; }

            EnsureFolder(TextureFolder);
            EnsureFolder(MaterialFolder);
            EnsureFolder("Assets/03prefab/Gameplay");

            var quad = BuildOrUpdateQuadMesh();
            var mouthMat = AdditiveMaterial("GateSuctionMouth", "GateSuctionMouth.png", 3012);
            var spikesMat = AdditiveMaterial("GateSuctionSpikes", "GateSuctionSpikes.png", 3014);
            var glowMat = AdditiveMaterial("GateSuctionGlow", "GateSuctionGlow.png", 3015);
            var streakMat = AdditiveMaterial("GateSuctionStreak", "GateSuctionStreak.png", 3016);
            var sparkMat = AdditiveMaterial("GateSuctionSpark", "GateSuctionSpark.png", 3018);

            var prefab = BuildPrefab(quad, mouthMat, spikesMat, streakMat, glowMat, sparkMat);
            if (visuals.gateSuction == null) visuals.gateSuction = new GateSuctionSettings();
            visuals.gateSuction.prefab = prefab;
            EditorUtility.SetDirty(visuals);
            AssetDatabase.SaveAssets();
            Debug.Log("[HoleOut] Đã dựng prefab GateSuctionFx và gắn vào HoleOutVisuals.");
        }

        /// <summary>
        /// Quad phẳng 1x1 trên mặt phẳng XZ (pháp tuyến +Y); cạnh v=0 nằm tại +Z (mép khe cổng),
        /// cạnh v=1 hướng về -Z (vào trong lòng bàn) để gradient và tia gai bám đúng mép cổng.
        /// </summary>
        static Mesh BuildOrUpdateQuadMesh()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(QuadMeshPath);
            bool created = !mesh;
            if (created) mesh = new Mesh { name = "GateSuctionQuad" };
            else mesh.Clear(false);

            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f, -0.5f),
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            mesh.name = "GateSuctionQuad";

            if (created) AssetDatabase.CreateAsset(mesh, QuadMeshPath);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Material AdditiveMaterial(string name, string textureFile, int renderQueue)
        {
            var shader = Shader.Find(ParticleShaderName);
            if (!shader) throw new InvalidOperationException("Thiếu shader " + ParticleShaderName);

            var texture = LoadParticleTexture(TextureFolder + "/" + textureFile);
            string path = MaterialFolder + "/" + name + ".mat";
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

            // Cấu hình Transparent Additive chuẩn URP 17 (khớp BaseShaderGUI.SetupMaterialBlendMode).
            mat.SetTexture("_BaseMap", texture);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_BlendOp", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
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

        static Texture2D LoadParticleTexture(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new InvalidOperationException("Thiếu texture VFX: " + path);
            bool dirty = importer.textureType != TextureImporterType.Default
                || !importer.alphaIsTransparency
                || importer.wrapMode != TextureWrapMode.Clamp
                || importer.mipmapEnabled
                || !importer.sRGBTexture;
            if (dirty)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.sRGBTexture = true;
                importer.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!tex) throw new InvalidOperationException("Không nạp được texture VFX: " + path);
            return tex;
        }

        static GateSuctionFx BuildPrefab(
            Mesh quad,
            Material mouthMat,
            Material spikesMat,
            Material streakMat,
            Material glowMat,
            Material sparkMat)
        {
            var root = new GameObject("GateSuctionFx");
            try
            {
                var mouth = CreateMouthGlow(root.transform, quad, mouthMat);
                var spikes = CreateSlitSpikes(root.transform, quad, spikesMat);
                var streaks = CreateSuctionStream(
                    root.transform, "SuctionStreaks", streakMat,
                    ParticleSystemRenderMode.Stretch, 0.055f, 1.55f,
                    0.13f, 0.18f, 48, 3016,
                    Curve(0.72f, 1.55f),
                    AlphaGradient((0f, 0f), (0.14f, 1f), (0.72f, 1f), (1f, 0f)),
                    Curve3(0.55f, 0.24f, 1f, 0.35f));
                var glowLines = CreateSuctionStream(
                    root.transform, "SuctionGlowLines", glowMat,
                    ParticleSystemRenderMode.Stretch, 0.06f, 1.85f,
                    0.14f, 0.20f, 48, 3015,
                    Curve(0.75f, 1.50f),
                    AlphaGradient((0f, 0f), (0.18f, 1f), (0.68f, 0.85f), (1f, 0f)),
                    Curve3(0.50f, 0.28f, 1f, 0.20f));
                var sparks = CreateSuctionStream(
                    root.transform, "SuctionSparks", sparkMat,
                    ParticleSystemRenderMode.Billboard, 0f, 1f,
                    0.15f, 0.23f, 48, 3018,
                    Curve(0.70f, 1.45f),
                    AlphaGradient((0f, 0f), (0.15f, 1f), (0.72f, 0.90f), (1f, 0f)),
                    Curve3(0.40f, 0.20f, 1f, 0f));
                var spill = CreateExitSpill(root.transform, sparkMat);

                var fx = root.AddComponent<GateSuctionFx>();
                fx.EditorInit(mouth, spikes, streaks, glowLines, sparks, spill);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath).GetComponent<GateSuctionFx>();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static ParticleSystem CreateMouthGlow(Transform parent, Mesh quad, Material mat)
        {
            var ps = CreateBaseSystem(parent, "MouthGlow", mat, 12, true, 0.5f);
            var main = ps.main;
            main.startLifetime = 0.34f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = 1.4f;
            main.startSizeY = 1f;
            main.startSizeZ = 1.4f;

            var em = ps.emission;
            em.rateOverTime = 3f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.001f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = AlphaGradient((0f, 0f), (0.18f, 1f), (0.55f, 0.82f), (1f, 0f));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, Curve3(0.88f, 0.50f, 1.06f, 1.02f));

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = quad;
            r.alignment = ParticleSystemRenderSpace.Local;
            r.sortingFudge = 0f;
            return ps;
        }

        static ParticleSystem CreateSlitSpikes(Transform parent, Mesh quad, Material mat)
        {
            var ps = CreateBaseSystem(parent, "SlitSpikes", mat, 16, true, 0.4f);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.30f);
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = 1.3f;
            main.startSizeY = 1f;
            main.startSizeZ = 0.85f;

            var em = ps.emission;
            em.rateOverTime = 5.5f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.05f, 0.02f, 0.02f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = AlphaGradient((0f, 0f), (0.12f, 1f), (0.48f, 0.72f), (1f, 0f));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = true;
            size.x = new ParticleSystem.MinMaxCurve(1f, Curve(0.95f, 1.04f));
            size.y = new ParticleSystem.MinMaxCurve(1f);
            size.z = new ParticleSystem.MinMaxCurve(1f, Curve3(0.42f, 0.32f, 1.15f, 0.82f));

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = quad;
            r.alignment = ParticleSystemRenderSpace.Local;
            r.sortingFudge = -0.1f;
            return ps;
        }

        static ParticleSystem CreateSuctionStream(
            Transform parent,
            string name,
            Material mat,
            ParticleSystemRenderMode renderMode,
            float velocityScale,
            float lengthScale,
            float minLife,
            float maxLife,
            int maxParticles,
            int renderQueueHint,
            AnimationCurve speedCurve,
            Gradient alphaGradient,
            AnimationCurve sizeCurve)
        {
            var ps = CreateBaseSystem(parent, name, mat, maxParticles, true, 0.5f);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);

            var em = ps.emission;
            em.rateOverTime = 50f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.1f, 0.3f, 0.4f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, speedCurve);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = alphaGradient;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = renderMode;
            if (renderMode == ParticleSystemRenderMode.Stretch)
            {
                r.velocityScale = velocityScale;
                r.lengthScale = lengthScale;
                r.cameraVelocityScale = 0f;
            }
            r.sortingFudge = -(renderQueueHint - 3012) * 0.05f;
            return ps;
        }

        static ParticleSystem CreateExitSpill(Transform parent, Material mat)
        {
            var ps = CreateBaseSystem(parent, "ExitSpill", mat, 32, false, 0.45f);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 3.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);

            var em = ps.emission;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.0f, 0.2f, 0.06f);
            shape.randomDirectionAmount = 0.28f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.85f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, Curve(1.25f, 0.22f));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = AlphaGradient((0f, 1f), (0.55f, 0.85f), (1f, 0f));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, Curve3(1f, 0.55f, 0.65f, 0f));

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortingFudge = -0.3f;
            return ps;
        }

        static ParticleSystem CreateBaseSystem(Transform parent, string name, Material mat, int maxParticles, bool loop, float duration)
        {
            var go = new GameObject(name, typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            var ps = go.GetComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = loop;
            main.duration = duration;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = maxParticles;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static AnimationCurve Curve(float start, float end) =>
            new AnimationCurve(new Keyframe(0f, start), new Keyframe(1f, end));

        static AnimationCurve Curve3(float start, float midTime, float midValue, float end) =>
            new AnimationCurve(new Keyframe(0f, start), new Keyframe(midTime, midValue), new Keyframe(1f, end));

        static Gradient AlphaGradient(params (float time, float alpha)[] keys)
        {
            var g = new Gradient();
            var alphas = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++) alphas[i] = new GradientAlphaKey(keys[i].alpha, keys[i].time);
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphas);
            return g;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
