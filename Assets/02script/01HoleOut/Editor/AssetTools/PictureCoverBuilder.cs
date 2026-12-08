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
            var material = AssetDatabase.LoadAssetAtPath<Material>(ArtFolder + "/Cover.mat");
            if (!material)
            {
                material = new Material(visuals.Get("Y").agent) { name = "PictureColorCover" };
                AssetDatabase.CreateAsset(material, ArtFolder + "/Cover.mat");
            }
            var root = new GameObject("PictureColorCover");
            try
            {
                var body = new GameObject("RoundedLid", typeof(MeshFilter), typeof(MeshRenderer));
                body.transform.SetParent(root.transform, false);
                var renderer = body.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                string meshPath = ArtFolder + "/CoverPreview.asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (!mesh) { mesh = TrayRig.Panel(3, 3, 0.2f, 0, 0.12f, 0.06f, 0); AssetDatabase.CreateAsset(mesh, meshPath); }
                body.GetComponent<MeshFilter>().sharedMesh = mesh;

                var badge = new GameObject("LockAndCounter").transform;
                badge.SetParent(root.transform, false);
                badge.localPosition = Vector3.up * 0.15f;
                badge.localRotation = Quaternion.Euler(90, 0, 0);
                var font = visuals.font;
                var number = Label(badge, "Remaining", "24", visuals.numberFont ? visuals.numberFont : font, 11f, new Vector2(3, 2));
                number.transform.localPosition = new Vector3(0, -0.35f, 0);
                var hint = Label(badge, "Instruction", "HÚT CÙNG MÀU", font, 4f, new Vector2(5, 0.7f));
                hint.transform.localPosition = new Vector3(0, -1.4f, 0);
                // Biểu tượng khóa bằng nét trắng có sẵn trong prefab; không tìm child lúc chạy.
                var lockGo = new GameObject("LockIcon", typeof(LineRenderer));
                lockGo.transform.SetParent(badge, false);
                lockGo.transform.localPosition = new Vector3(0, 0.7f, 0);
                var line = lockGo.GetComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.sharedMaterial = material;
                line.startColor = line.endColor = Color.white;
                line.startWidth = line.endWidth = 0.09f;
                line.positionCount = 12;
                line.SetPositions(new[] {
                    new Vector3(-0.25f,0.65f,-0.01f), new Vector3(-0.25f,1.0f,-0.01f),
                    new Vector3(-0.15f,1.15f,-0.01f), new Vector3(0.15f,1.15f,-0.01f),
                    new Vector3(0.25f,1.0f,-0.01f), new Vector3(0.25f,0.65f,-0.01f),
                    new Vector3(-0.4f,0.65f,-0.01f), new Vector3(-0.4f,0.2f,-0.01f),
                    new Vector3(0.4f,0.2f,-0.01f), new Vector3(0.4f,0.65f,-0.01f),
                    new Vector3(-0.4f,0.65f,-0.01f), new Vector3(0.4f,0.65f,-0.01f) });
                var rig = root.AddComponent<PictureCoverRig>();
                rig.EditorInit(body.GetComponent<MeshFilter>(), renderer, badge, number, hint, line);
                visuals.pictureCoverPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath).GetComponent<PictureCoverRig>();
                EditorUtility.SetDirty(visuals);
                AssetDatabase.SaveAssets();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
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
