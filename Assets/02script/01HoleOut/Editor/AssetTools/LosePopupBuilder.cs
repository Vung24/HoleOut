using System.Linq;
using HoleOut.Runtime;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Dựng bố cục popup thua giữa màn (hết chỗ/hết giờ) trên prefab có sẵn: thẻ có tab tiêu đề, ô nội dung minh họa,
    /// hai nút ngang bằng nhau, gợi ý giữ để xem bàn, chip chỉ vào khay. Giữ nguyên GUID prefab, nút và chữ tiêu đề cũ.
    /// Kích thước theo canvas tham chiếu 1080×1920.
    /// </summary>
    static class LosePopupBuilder
    {
        const string PrefabPath = "Assets/03prefab/UI/Popups/LosePopup.prefab";
        const string Art = "Assets/04art/UI/Gameplay/";
        const string NewArt = Art + "OutOfSpace/";

        static readonly Color Headline = new Color32(75, 58, 168, 255);
        static readonly Color Note = new Color32(138, 127, 201, 255);
        static readonly Color DimColor = new Color32(11, 10, 38, 205);
        static readonly Color PeekLabelColor = new Color32(20, 18, 60, 217);

        const float CardWidth = 860, CardHeight = 830, CardY = 60;
        /// <summary>Khoảng từ đáy màn hình lên dòng gợi ý (đơn vị canvas).</summary>
        const float HintBottom = 220;

        [MenuItem("Tools/HoleOut/Build Lose Popup")]
        static void Build()
        {
            ImportSprites();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Layout(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("[LosePopupBuilder] Đã dựng lại " + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static void ImportSprites()
        {
            SetSprite("TraySlotDisc", Vector4.zero);
            SetSprite("TraySlotNew", Vector4.zero);
            SetSprite("PillSolid", new Vector4(50, 49, 50, 49));
            SetSprite("MiniTrayBar", new Vector4(75, 74, 75, 74));
        }

        static void SetSprite(string name, Vector4 border)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(NewArt + name + ".png");
            if (importer.textureType == TextureImporterType.Sprite && importer.spriteBorder == border && !importer.mipmapEnabled) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.spriteBorder = border;
            importer.SaveAndReimport();
        }

        static Sprite Sprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path + ".png");

        static void Layout(GameObject root)
        {
            var popup = root.GetComponent<LosePopup>();
            var card = Find(root.transform, "Card");
            var titleBg = Find(card, "Title Bg");
            var title = Find(card, "Title").GetComponent<TMP_Text>();
            var contentBg = Find(card, "Content Bg");
            var primary = Find(card, "PrimaryButton").GetComponent<Button>();
            var secondary = Find(card, "SecondaryButton").GetComponent<Button>();
            var font = title.font;
            var plainMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/04art/Gameplay/Materials/HoleOut Nunito Black SDF Plain.mat") ?? font.material;
            var strokeMaterial = primary.GetComponentInChildren<TMP_Text>(true).fontSharedMaterial;

            // Gốc: lớp chặn chạm trong suốt; lớp tối và hoạt cảnh mở chuyển xuống nhóm Shade để mờ khi giữ xem bàn.
            var blocker = root.GetComponent<Image>();
            blocker.color = new Color(0, 0, 0, 0);
            blocker.raycastTarget = true;
            var oldAnim = root.GetComponent<PopupAnim>();
            if (oldAnim) Object.DestroyImmediate(oldAnim);

            var shade = Child(root.transform, "Shade");
            Stretch(shade);
            var shadeGroup = Get<CanvasGroup>(shade);
            shade.SetSiblingIndex(0);
            var dim = Child(shade, "Dim");
            Stretch(dim);
            dim.SetSiblingIndex(0);
            var dimImage = Get<Image>(dim);
            dimImage.sprite = null;
            dimImage.color = DimColor;
            dimImage.raycastTarget = true;
            // Thẻ thuộc prefab gốc nên giữ chỗ cũ (ngay trên Shade) và mờ bằng CanvasGroup riêng.
            card.SetSiblingIndex(1);
            var cardGroup = Get<CanvasGroup>(card);
            var anim = Get<PopupAnim>(shade);
            anim.Init((RectTransform)card, dimImage);

            // Thẻ và tab tiêu đề.
            Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, CardY), new Vector2(CardWidth, CardHeight));
            titleBg.gameObject.SetActive(true);
            Place(titleBg, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, 34), new Vector2(600, 170));
            // Chữ tiêu đề nằm cùng cấp với tab (thuộc prefab gốc), đặt trùng phần trên của tab.
            title.transform.SetSiblingIndex(titleBg.GetSiblingIndex() + 1);
            // Vùng chữ chỉ trong dải phẳng giữa tab (hai bên tab cong xuống), chữ dài thì tự thu nhỏ.
            Place(title.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, 30), new Vector2(430, 108));
            title.margin = Vector4.zero;
            title.fontSize = 66;
            title.enableAutoSizing = true; title.fontSizeMin = 44; title.fontSizeMax = 66;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.alignment = TextAlignmentOptions.Center;
            title.raycastTarget = false;

            // Ô nội dung: minh họa (khay thu nhỏ hoặc đồng hồ) + hai dòng chữ, xếp dọc giữa ô.
            var content = (RectTransform)contentBg;
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = new Vector2(0, -156);
            content.sizeDelta = new Vector2(-112, 440);
            var column = Get<VerticalLayoutGroup>(contentBg);
            column.childAlignment = TextAnchor.MiddleCenter;
            column.padding = new RectOffset(0, 0, 20, 30);
            column.spacing = 20;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandWidth = column.childForceExpandHeight = false;

            foreach (var name in new[] { "Ribbon", "Picture", "Body", "TimeIcon", "TrayPreview", "Clock", "Headline", "Note", "AdBadge", "Hint", "PeekLabel", "Callout" })
                for (var t = Find(root.transform, name); t; t = Find(root.transform, name)) Object.DestroyImmediate(t.gameObject);

            var tray = Child(contentBg, "TrayPreview");
            var trayImage = Get<Image>(tray);
            trayImage.sprite = Sprite(NewArt + "MiniTrayBar");
            trayImage.type = Image.Type.Sliced;
            trayImage.raycastTarget = false;
            var row = Get<HorizontalLayoutGroup>(tray);
            row.padding = new RectOffset(34, 34, 26, 26);
            row.spacing = 22;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var oldRim = tray.Find("FullRim");
            if (oldRim) Object.DestroyImmediate(oldRim.gameObject);
            var slots = new Image[Core.Dock.MaxSlotsLimit];
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = Child(tray, "Slot" + (i + 1));
                slots[i] = Get<Image>(slot);
                slots[i].sprite = Sprite(NewArt + "TraySlotDisc");
                slots[i].raycastTarget = false;
                Size(slot, 98, 98);
            }
            var newSlot = Child(tray, "NewSlot");
            var newSlotImage = Get<Image>(newSlot);
            newSlotImage.sprite = Sprite(NewArt + "TraySlotNew");
            newSlotImage.raycastTarget = false;
            Size(newSlot, 98, 98);

            var clock = Child(contentBg, "Clock");
            var clockImage = Get<Image>(clock);
            clockImage.sprite = Sprite(Art + "IconClock");
            clockImage.preserveAspect = true;
            clockImage.raycastTarget = false;
            Size(clock, 190, 190);

            var headline = Text(contentBg, "Headline", font, plainMaterial, 58, Headline, "The tray is full!");
            Get<LayoutElement>(headline.transform).preferredWidth = 660;
            headline.enableAutoSizing = true; headline.fontSizeMin = 44; headline.fontSizeMax = 58;
            var note = Text(contentBg, "Note", font, plainMaterial, 42, Note, "Add 1 slot to keep playing");
            Get<LayoutElement>(note.transform).preferredWidth = 640;
            note.enableAutoSizing = true; note.fontSizeMin = 32; note.fontSizeMax = 42;

            // Hai nút ngang: nút phụ trái, nút chính phải (popup tự xếp lại khi chỉ có một nút).
            foreach (var (button, x) in new[] { (secondary, -192f), (primary, 192f) })
            {
                Place(button.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(x, -630), new Vector2(364, 150));
                var label = button.GetComponentInChildren<TMP_Text>(true);
                // Chữ nằm trong phần mặt nút (trừ viền bo và gờ đáy), dài thì tự thu nhỏ thay vì tràn mép.
                var labelRect = (RectTransform)label.transform;
                labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
                labelRect.pivot = new Vector2(0.5f, 0.5f);
                labelRect.anchoredPosition = Vector2.zero;
                labelRect.offsetMin = new Vector2(40, 16); labelRect.offsetMax = new Vector2(-40, -8);
                label.margin = Vector4.zero;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.alignment = TextAlignmentOptions.Center;
                label.enableAutoSizing = true; label.fontSizeMin = 34; label.fontSizeMax = 58;
                label.raycastTarget = false;
            }
            var badge = Child(primary.transform, "AdBadge");
            var badgeImage = Get<Image>(badge);
            badgeImage.sprite = Sprite(Art + "IconAd");
            badgeImage.preserveAspect = true;
            badgeImage.raycastTarget = false;
            Place(badge, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(-21, -14), new Vector2(86, 96));
            badge.localRotation = Quaternion.Euler(0, 0, -8);

            // Gợi ý chỉ là dòng chữ, đặt gần đáy màn hình.
            var hint = Text(shade, "Hint", font, strokeMaterial, 46, Color.white, "Hold outside to view board");
            Place(hint.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, HintBottom), new Vector2(900, 80));

            // Nhãn khi đang giữ xem bàn (ngoài Shade nên không mờ theo thẻ).
            var peek = Pill(root.transform, "PeekLabel", NewArt + "PillSolid", PeekLabelColor, new RectOffset(46, 46, 16, 16));
            Place(peek, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -170), Vector2.zero);
            var peekGroup = Get<CanvasGroup>(peek);
            peekGroup.alpha = 0; peekGroup.blocksRaycasts = false;
            Text(peek, "Text", font, strokeMaterial, 46, Color.white, "Release to continue");

            var so = new SerializedObject(popup);
            Set(so, "_panel", root);
            Set(so, "_shade", shadeGroup);
            Set(so, "_card", cardGroup);
            Set(so, "_dim", dimImage);
            Set(so, "_title", title);
            Set(so, "_headline", headline);
            Set(so, "_note", note);
            Set(so, "_trayPreview", tray.gameObject);
            var slotsProp = so.FindProperty("_traySlots");
            slotsProp.arraySize = slots.Length;
            for (int i = 0; i < slots.Length; i++) slotsProp.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
            Set(so, "_newSlot", newSlot.gameObject);
            Set(so, "_clockArt", clock.gameObject);
            Set(so, "_primary", primary);
            Set(so, "_secondary", secondary);
            Set(so, "_primaryText", primary.GetComponentInChildren<TMP_Text>(true));
            Set(so, "_secondaryText", secondary.GetComponentInChildren<TMP_Text>(true));
            Set(so, "_primaryImage", primary.GetComponent<Image>());
            Set(so, "_primarySprite", Sprite(Art + "ButtonGreen"));
            Set(so, "_disabledPrimarySprite", Sprite(Art + "ButtonGray"));
            Set(so, "_adBadge", badge.gameObject);
            Set(so, "_peekLabel", peekGroup);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static RectTransform Pill(Transform parent, string name, string sprite, Color color, RectOffset padding)
        {
            var pill = Child(parent, name);
            var image = Get<Image>(pill);
            image.sprite = Sprite(sprite);
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            var row = Get<HorizontalLayoutGroup>(pill);
            row.padding = padding;
            row.spacing = 20;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var fit = Get<ContentSizeFitter>(pill);
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return pill;
        }

        static TMP_Text Text(Transform parent, string name, TMP_FontAsset font, Material material, float size, Color color, string text)
        {
            var t = Get<TextMeshProUGUI>(Child(parent, name));
            t.font = font;
            t.fontSharedMaterial = material;
            t.fontSize = size;
            t.color = color;
            t.text = text;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        static void Size(Transform t, float w, float h)
        {
            var e = Get<LayoutElement>(t);
            e.preferredWidth = e.minWidth = w;
            e.preferredHeight = e.minHeight = h;
        }

        static void Set(SerializedObject so, string name, Object value)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogError("[LosePopupBuilder] Thiếu field " + name); return; }
            p.objectReferenceValue = value;
        }

        static RectTransform Child(Transform parent, string name)
        {
            var existing = parent.Find(name);
            if (existing) return (RectTransform)existing;
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static T Get<T>(Transform t) where T : Component
        {
            var c = t.GetComponent<T>();
            return c ? c : t.gameObject.AddComponent<T>();
        }

        static Transform Find(Transform root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != root && t.name == name);

        static void Stretch(Transform t, float inset = 0)
        {
            var r = (RectTransform)t;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset);
        }

        static void Place(Transform t, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var r = (RectTransform)t;
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = pivot;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
        }
    }
}
