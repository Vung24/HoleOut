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
            EditorUtility.SetDirty(visuals);
            AssetDatabase.SaveAssets();
            Debug.Log("[HoleOut] Đã tạo prefab IceShell, IceShatter, AxisMark trong " + Folder + " và gắn vào HoleOutVisuals.");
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
