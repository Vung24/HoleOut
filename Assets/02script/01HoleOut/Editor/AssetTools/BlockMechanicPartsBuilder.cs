using System;
using System.Collections.Generic;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Tạo prefab hiển thị cơ chế khối trong Assets/03prefab/Gameplay/Mechanics và gắn vào HoleOutVisuals:
    /// IceShell (vỏ băng), IceShatter (mảnh băng vỡ), AxisMark (hai nửa mũi tên một trục).
    /// Khi chạy, khối gắn prefab tương ứng vào chính nó. Chạy lại an toàn: prefab có sẵn được ghi đè, giữ GUID.
    /// </summary>
    public static class BlockMechanicPartsBuilder
    {
        const string Folder = "Assets/03prefab/Gameplay/Mechanics";
        const string IceMaterialPath = "Assets/04art/Shared/Materials/Ice.mat";
        const string ArrowSpritePath = "Assets/04art/UI/Gameplay/Mechanics/AxisHalfArrow.png";
        const string ShardMeshPath = "Assets/04art/Gameplay/BoardBlock/IceShard.asset";
        const string BlockPrefabPrefix = "Assets/03prefab/Gameplay/BoardBlock_";
        const string CubePreviewMaterialPath = "Assets/04art/Gameplay/BoardBlock/CubePreview/CubePreview.mat";
        const string LayerArtFolder = "Assets/04art/Gameplay/BoardBlock/LayerShell";
        const string LayerMaterialPath = LayerArtFolder + "/LayerShell.mat";
        const string PeelShardMeshPath = LayerArtFolder + "/LayerPeelShard.asset";
        const string HighlightArtFolder = "Assets/04art/Gameplay/BoardBlock/SelectionHighlight";
        const string HighlightMaterialPath = HighlightArtFolder + "/BlockSelectionHighlight.mat";
        const string HighlightShaderName = "HoleOut/Block Highlight";
        const float RoundedRimRise = 0.035f;
        const int ShardCount = 10;
        // Mũi tên vẽ trên mặt khối, dưới chữ số (30) và trên thân khối.
        const int ArrowSortingOrder = 5;

        [MenuItem("Tools/HoleOut/Build Block Mechanic Prefabs")]
        public static void BuildAll()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsBuilder.VisualsPath);
            if (!visuals) { Debug.LogError("[HoleOut] Thiếu HoleOutVisuals."); return; }
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/03prefab/Gameplay", "Mechanics");
            var ice = Load<Material>(IceMaterialPath);

            visuals.ice.shellPrefab = BuildShell(ice);
            visuals.ice.shatterPrefab = BuildShatter(ice);
            visuals.axisMark.prefab = BuildAxisMark(LoadArrowSprite());
            BuildLayerPrefabs(visuals);
            BuildSelectionHighlightPrefab(visuals);
            EditorUtility.SetDirty(visuals);
            AssetDatabase.SaveAssets();
            Debug.Log("[HoleOut] Đã tạo prefab IceShell, IceShatter, AxisMark, LayerShell, LayerPeel, BlockSelectionHighlight trong " + Folder + " và gắn vào HoleOutVisuals.");
        }

        [MenuItem("Tools/HoleOut/Build Layer Shell Prefabs")]
        public static void BuildLayerOnly()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsBuilder.VisualsPath);
            if (!visuals) { Debug.LogError("[HoleOut] Thiếu HoleOutVisuals."); return; }
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/03prefab/Gameplay", "Mechanics");
            BuildLayerPrefabs(visuals);
            EditorUtility.SetDirty(visuals);
            AssetDatabase.SaveAssets();
            Debug.Log("[HoleOut] Đã tạo prefab LayerShell và LayerPeel trong " + Folder + " và gắn vào HoleOutVisuals.");
        }

        [MenuItem("Tools/HoleOut/Build Selection Highlight Prefab")]
        public static void BuildSelectionHighlightOnly()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsBuilder.VisualsPath);
            if (!visuals) { Debug.LogError("[HoleOut] Thiếu HoleOutVisuals."); return; }
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/03prefab/Gameplay", "Mechanics");
            BuildSelectionHighlightPrefab(visuals);
            EditorUtility.SetDirty(visuals);
            AssetDatabase.SaveAssets();
            Debug.Log("[HoleOut] Đã tạo prefab BlockSelectionHighlight trong " + Folder + " và gắn vào HoleOutVisuals.");
        }

        static void BuildSelectionHighlightPrefab(VisualsSO visuals)
        {
            if (!AssetDatabase.IsValidFolder(HighlightArtFolder))
                AssetDatabase.CreateFolder("Assets/04art/Gameplay/BoardBlock", "SelectionHighlight");
            var settings = visuals.selectionHighlight ?? new SelectionHighlightSettings();
            var material = SelectionHighlightMaterial(settings);

            visuals.selectionHighlight = settings;
            visuals.selectionHighlight.prefab = BuildSelectionHighlight(material,
                BakeHighlightMesh("1x1", settings), BakeHighlightMesh("1x2", settings), BakeHighlightMesh("1x3", settings),
                BakeHighlightMesh("1x4", settings), BakeHighlightMesh("2x2", settings), BakeHighlightMesh("L", settings),
                BakeHighlightMesh("T", settings), BakeHighlightMesh("Plus", settings));
        }

        static Material SelectionHighlightMaterial(SelectionHighlightSettings settings)
        {
            var shader = Shader.Find(HighlightShaderName);
            if (!shader) throw new InvalidOperationException("Thiếu shader " + HighlightShaderName);
            var material = AssetDatabase.LoadAssetAtPath<Material>(HighlightMaterialPath);
            if (!material)
            {
                material = new Material(shader) { name = "BlockSelectionHighlight" };
                AssetDatabase.CreateAsset(material, HighlightMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }
            material.SetColor("_Color", Color.white);
            material.SetColor("_HaloColor", new Color(1f, 0.92f, 0.72f, 1f));
            material.SetFloat("_Intensity", 1f);
            material.SetFloat("_OutlineWidth", settings.outlineWidth);
            material.SetFloat("_HaloScale", settings.haloScale);
            material.SetFloat("_OutlineAlpha", settings.outlineAlpha);
            material.SetFloat("_HaloAlpha", settings.haloAlpha);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Dựng vỏ kín mượt cho viền highlight 3D theo đúng hình và chiều cao của từng prefab khối.</summary>
        static Mesh BakeHighlightMesh(string shape, SelectionHighlightSettings settings)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockPrefabPrefix + shape + ".prefab");
            if (!prefab) throw new InvalidOperationException("Thiếu prefab khối: " + shape);
            var rig = prefab.GetComponent<BoardBlockRig>();
            var solid = rig.solid.transform;
            var cells = new List<Vector2>();
            foreach (var box in rig.GetComponents<BoxCollider>())
            {
                var c = new Vector3(Mathf.Round(box.center.x * 2f) * 0.5f, 0f, Mathf.Round(box.center.z * 2f) * 0.5f);
                var local = solid.InverseTransformPoint(rig.transform.TransformPoint(c));
                cells.Add(new Vector2(Mathf.Round(local.x * 2f) * 0.5f, Mathf.Round(local.z * 2f) * 0.5f));
            }
            float flatTop = rig.solid.sharedMesh.bounds.max.y - RoundedRimRise;
            var built = BlockSelectionHighlight.BuildHullMesh(cells, flatTop, settings.hullMargin);
            try { return PersistMesh(built, HighlightArtFolder + "/BlockHighlight_" + shape + ".asset", "BlockHighlight_" + shape); }
            finally { UnityEngine.Object.DestroyImmediate(built); }
        }

        static BlockSelectionHighlight BuildSelectionHighlight(Material material,
            Mesh m1x1, Mesh m1x2, Mesh m1x3, Mesh m1x4, Mesh m2x2, Mesh mL, Mesh mT, Mesh mPlus)
        {
            var root = new GameObject("BlockSelectionHighlight", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                var filter = root.GetComponent<MeshFilter>();
                var renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                root.AddComponent<BlockSelectionHighlight>().EditorInit(filter, renderer, m1x1, m1x2, m1x3, m1x4, m2x2, mL, mT, mPlus);
                return PrefabUtility.SaveAsPrefabAsset(root, Folder + "/BlockSelectionHighlight.prefab").GetComponent<BlockSelectionHighlight>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void BuildLayerPrefabs(VisualsSO visuals)
        {
            if (!AssetDatabase.IsValidFolder(LayerArtFolder))
                AssetDatabase.CreateFolder("Assets/04art/Gameplay/BoardBlock", "LayerShell");
            var settings = visuals.layer ?? new LayerSettings();
            var material = LayerShellMaterial();

            visuals.layer = settings;
            visuals.layer.shellPrefab = BuildLayerShell(material,
                BakeLayerMesh("1x1", settings), BakeLayerMesh("1x2", settings), BakeLayerMesh("1x3", settings),
                BakeLayerMesh("1x4", settings), BakeLayerMesh("2x2", settings), BakeLayerMesh("L", settings),
                BakeLayerMesh("T", settings), BakeLayerMesh("Plus", settings));
            visuals.layer.peelPrefab = BuildLayerPeel(material);
        }

        static Material LayerShellMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(LayerMaterialPath);
            var source = AssetDatabase.LoadAssetAtPath<Material>(CubePreviewMaterialPath);
            if (!material)
            {
                material = source
                    ? new Material(source) { name = "LayerShell" }
                    : new Material(Shader.Find("HoleOut/Cube Preview")) { name = "LayerShell" };
                // Màu mặc định để mở prefab trong Editor thấy rõ khối 3D bóng; khi chạy sẽ đổi theo màu khối qua PropertyBlock.
                var preview = new Color(0.95f, 0.34f, 0.24f, 1f);
                material.SetColor("_Color", preview);
                material.SetColor("_HighlightColor", Color.Lerp(preview, Color.white, 0.4f));
                material.SetColor("_EdgeColor", preview * 0.82f);
                material.SetColor("_FrontColor", preview * 0.58f);
                material.SetFloat("_BaseVertexGreen", 1f);
                material.SetFloat("_GradientHeight", 0.412f);
                material.SetVector("_FaceFrame", new Vector4(0f, 1f, 2f, 2f));
                AssetDatabase.CreateAsset(material, LayerMaterialPath);
            }
            else if (source && material.shader != source.shader)
            {
                material.shader = source.shader;
                material.SetFloat("_BaseVertexGreen", 1f);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Dựng mesh vành cho prefab khối theo hình; tâm thu nhỏ thân là tâm hố mặc định của prefab.</summary>
        static Mesh BakeLayerMesh(string shape, LayerSettings settings)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockPrefabPrefix + shape + ".prefab");
            if (!prefab) throw new InvalidOperationException("Thiếu prefab khối: " + shape);
            var rig = prefab.GetComponent<BoardBlockRig>();
            var solid = rig.solid.transform;
            var cells = new List<Vector2>();
            foreach (var box in rig.GetComponents<BoxCollider>())
            {
                var c = new Vector3(Mathf.Round(box.center.x * 2f) * 0.5f, 0f, Mathf.Round(box.center.z * 2f) * 0.5f);
                var local = solid.InverseTransformPoint(rig.transform.TransformPoint(c));
                cells.Add(new Vector2(Mathf.Round(local.x * 2f) * 0.5f, Mathf.Round(local.z * 2f) * 0.5f));
            }
            var pivot = solid.InverseTransformPoint(rig.HoleWorldPosition);
            var built = LayerShell.BuildMesh(cells, rig.solid.sharedMesh.bounds.max.y, new Vector2(pivot.x, pivot.z), settings);
            try { return PersistMesh(built, LayerArtFolder + "/LayerShell_" + shape + ".asset", "LayerShell_" + shape); }
            finally { UnityEngine.Object.DestroyImmediate(built); }
        }

        static LayerShell BuildLayerShell(Material material,
            Mesh m1x1, Mesh m1x2, Mesh m1x3, Mesh m1x4, Mesh m2x2, Mesh mL, Mesh mT, Mesh mPlus)
        {
            var root = new GameObject("LayerShell", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                var filter = root.GetComponent<MeshFilter>();
                var renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                root.AddComponent<LayerShell>().EditorInit(filter, renderer, m1x1, m1x2, m1x3, m1x4, m2x2, mL, mT, mPlus);
                return PrefabUtility.SaveAsPrefabAsset(root, Folder + "/LayerShell.prefab").GetComponent<LayerShell>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static LayerPeel BuildLayerPeel(Material material)
        {
            var builtShard = LayerShell.BuildPeelShardMesh();
            Mesh shardMesh;
            try { shardMesh = PersistMesh(builtShard, PeelShardMeshPath, "LayerPeelShard"); }
            finally { UnityEngine.Object.DestroyImmediate(builtShard); }

            var root = new GameObject("LayerPeel");
            try
            {
                var shards = new Renderer[ShardCount];
                for (int i = 0; i < ShardCount; i++)
                {
                    var go = new GameObject("Shard" + i, typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(root.transform, false);
                    go.GetComponent<MeshFilter>().sharedMesh = shardMesh;
                    var r = go.GetComponent<MeshRenderer>();
                    r.sharedMaterial = material;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    shards[i] = r;
                }
                root.AddComponent<LayerPeel>().EditorInit(shards);
                return PrefabUtility.SaveAsPrefabAsset(root, Folder + "/LayerPeel.prefab").GetComponent<LayerPeel>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static Mesh PersistMesh(Mesh source, string path, string name)
        {
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!saved)
            {
                saved = UnityEngine.Object.Instantiate(source);
                saved.name = name;
                AssetDatabase.CreateAsset(saved, path);
            }
            else
            {
                saved.Clear(false);
                saved.vertices = source.vertices;
                saved.normals = source.normals;
                saved.colors = source.colors;
                saved.subMeshCount = source.subMeshCount;
                for (int i = 0; i < source.subMeshCount; i++) saved.SetTriangles(source.GetTriangles(i), i);
                saved.RecalculateBounds();
                saved.name = name;
                EditorUtility.SetDirty(saved);
            }
            return saved;
        }

        static IceShell BuildShell(Material material)
        {
            var root = new GameObject("IceShell", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                var r = root.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                root.AddComponent<IceShell>().EditorInit(r);
                return PrefabUtility.SaveAsPrefabAsset(root, Folder + "/IceShell.prefab").GetComponent<IceShell>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static IceShatter BuildShatter(Material material)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ShardMeshPath);
            if (!mesh) { mesh = IceShell.BuildShardMesh(); mesh.name = "IceShard"; AssetDatabase.CreateAsset(mesh, ShardMeshPath); }
            var root = new GameObject("IceShatter");
            try
            {
                var shards = new Renderer[ShardCount];
                for (int i = 0; i < ShardCount; i++)
                {
                    var go = new GameObject("Shard" + i, typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(root.transform, false);
                    go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.GetComponent<MeshRenderer>();
                    r.sharedMaterial = material;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    shards[i] = r;
                }
                root.AddComponent<IceShatter>().EditorInit(shards);
                return PrefabUtility.SaveAsPrefabAsset(root, Folder + "/IceShatter.prefab").GetComponent<IceShatter>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static AxisMark BuildAxisMark(Sprite arrow)
        {
            var root = new GameObject("AxisMark");
            try
            {
                SpriteRenderer Half(string name)
                {
                    var go = new GameObject(name, typeof(SpriteRenderer));
                    go.transform.SetParent(root.transform, false);
                    var r = go.GetComponent<SpriteRenderer>();
                    r.sprite = arrow;
                    r.drawMode = SpriteDrawMode.Sliced;
                    r.sortingOrder = ArrowSortingOrder;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    return r;
                }
                root.AddComponent<AxisMark>().EditorInit(Half("Negative"), Half("Positive"));
                return PrefabUtility.SaveAsPrefabAsset(root, Folder + "/AxisMark.prefab").GetComponent<AxisMark>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        /// <summary>Sprite nửa mũi tên: 9-slice giữ nguyên đuôi bo tròn và đầu mũi tên, chỉ kéo dài thân.</summary>
        static Sprite LoadArrowSprite()
        {
            var importer = AssetImporter.GetAtPath(ArrowSpritePath) as TextureImporter;
            if (!importer) throw new InvalidOperationException("Thiếu " + ArrowSpritePath);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            bool dirty = importer.textureType != TextureImporterType.Sprite || settings.spriteMeshType != SpriteMeshType.FullRect
                || importer.spriteBorder != new Vector4(34, 0, 136, 0);
            if (dirty)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.spriteBorder = new Vector4(34, 0, 136, 0);
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            return Load<Sprite>(ArrowSpritePath);
        }

        static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new InvalidOperationException("Thiếu asset " + path);
            return asset;
        }
    }
}
