using System;
using HoleOut.Runtime;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace HoleOut.EditorTools
{
    public static class PictureCoverBuilder
    {
        public const string PrefabPath = "Assets/03prefab/Gameplay/Mechanics/PictureColorCover.prefab";
        const string ArtFolder = "Assets/04art/Gameplay/PictureCover";

        [MenuItem("Tools/HoleOut/Build Picture Cover Prefab")]
        public static void Build()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsBuilder.VisualsPath);
            if (!visuals) throw new InvalidOperationException("Thiếu bộ art HoleOut.");
            if (!AssetDatabase.IsValidFolder(ArtFolder)) AssetDatabase.CreateFolder("Assets/04art/Gameplay", "PictureCover");
            if (!AssetDatabase.IsValidFolder("Assets/03prefab/Gameplay/Mechanics"))
                AssetDatabase.CreateFolder("Assets/03prefab/Gameplay", "Mechanics");
            var lidSprite = LoadSprite(ArtFolder + "/CoverLid.png", new Vector4(128, 128, 128, 128));
            var lockSprite = LoadSprite(ArtFolder + "/CoverLock.png", Vector4.zero);
            var root = new GameObject("PictureColorCover");
            try
            {
                var face = Layer(root.transform, "Lid", lidSprite, 30);

                var badge = new GameObject("LockAndCounter").transform;
                badge.SetParent(root.transform, false);
                badge.localPosition = Vector3.up * 0.15f;
                badge.localRotation = Quaternion.Euler(90, 0, 0);
                var font = visuals.font;
                var number = Label(badge, "Remaining", "24", visuals.numberFont ? visuals.numberFont : font, 11f, new Vector2(3, 2));
                number.transform.localPosition = new Vector3(0, -0.5f, 0);
                // Ổ khóa trắng giữ màu gốc trên mọi màu nắp.
                var padlock = new GameObject("LockIcon", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                padlock.transform.SetParent(badge, false);
                padlock.transform.localPosition = new Vector3(0, 0.55f, -0.01f);
                padlock.transform.localScale = Vector3.one * 0.42f;
                padlock.sprite = lockSprite;
                padlock.sortingOrder = 34;
                padlock.shadowCastingMode = ShadowCastingMode.Off;
                padlock.receiveShadows = false;
                var rig = root.AddComponent<PictureCoverRig>();
                rig.EditorInit(face, badge, number);
                visuals.pictureCoverPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath).GetComponent<PictureCoverRig>();
                EditorUtility.SetDirty(visuals);
                AssetDatabase.SaveAssets();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static SpriteRenderer Layer(Transform parent, string name, Sprite sprite, int order)
        {
            var layer = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            layer.transform.SetParent(parent, false);
            layer.transform.localRotation = Quaternion.Euler(90, 0, 0);
            layer.sprite = sprite;
            layer.drawMode = SpriteDrawMode.Sliced;
            layer.size = new Vector2(3, 3);
            layer.sortingOrder = order;
            layer.shadowCastingMode = ShadowCastingMode.Off;
            layer.receiveShadows = false;
            return layer;
        }

        static Sprite LoadSprite(string path, Vector4 border)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new InvalidOperationException("Thiếu " + path);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteBorder != border
                || settings.spriteMeshType != SpriteMeshType.FullRect || importer.mipmapEnabled)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.spriteBorder = border;
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (!sprite) throw new InvalidOperationException("Thiếu sprite " + path);
            return sprite;
        }

        static TextMeshPro Label(Transform parent, string name, string value, TMP_FontAsset font, float size, Vector2 area)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshPro>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = FontStyles.Bold;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.rectTransform.sizeDelta = area;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sortingOrder = 35;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return text;
        }
    }
}
