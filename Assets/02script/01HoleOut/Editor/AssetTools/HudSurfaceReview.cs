using System;
using System.IO;
using System.Reflection;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

static class HudSurfaceReview
{
    const string Folder = "Captures/UIStyle/";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static int step;
    static double due;
    static T Field<T>(object o, string name) => (T)o.GetType().GetField(name, Flags).GetValue(o);
    [InitializeOnLoadMethod] static void Init()
    {
        EditorApplication.delayCall += Import;
        EditorApplication.update += Begin;
    }
    static void Import()
    {
        const string path = "Assets/04art/UI/Gameplay/ButtonBoosterBase.png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer || importer.textureType == TextureImporterType.Sprite) return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100;
        importer.spriteBorder = new Vector4(430, 430, 430, 430);
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        File.WriteAllText(Folder + "label-import.txt", AssetDatabase.AssetPathToGUID(path));
    }
    static void Begin()
    {
        if (!File.Exists(Folder + "label-start") || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Folder + "label-start");
        step = 0;
        due = EditorApplication.timeSinceStartup + 8;
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < due) return;
        try
        {
            // Temporary Editor-only inspection of the active scene.
            var hud = UnityEngine.Object.FindFirstObjectByType<GameHud>();
            var settings = Field<object>(hud, "_settingsView");
            if (step == 0)
            {
                hud.Init(); hud.HidePanel(); hud.HideTutorial();
                UnityEngine.Object.FindFirstObjectByType<GameController>().enabled = false;
                hud.SetBooster(BoosterType.Magnet, true, 5, 0, false, false);
                hud.SetBooster(BoosterType.Lift, true, 7, 0, false, false);
                hud.SetBooster(BoosterType.ExtraSlot, true, 14, 0, false, false);
                ScreenCapture.CaptureScreenshot(Folder + "label-locked.png");
            }
            if (step == 1)
            {
                UnityEngine.Object.FindFirstObjectByType<GameController>().enabled = false;
                hud.SetBooster(BoosterType.Magnet, false, 5, 2, true, false);
                hud.SetBooster(BoosterType.Lift, false, 7, 0, true, false, true);
                hud.SetBooster(BoosterType.ExtraSlot, false, 9, 1, true, false);
                ScreenCapture.CaptureScreenshot(Folder + "label-ready.png");
            }
            if (step == 2)
            {
                Field<Button>(settings, "_settings").onClick.Invoke();
                if (!hud.BlocksBoardInput || Time.timeScale != 0) throw new Exception("Settings did not pause");
                ScreenCapture.CaptureScreenshot(Folder + "label-settings.png");
            }
            if (step == 3)
            {
                Field<Button>(settings, "_closeSettings").onClick.Invoke();
                if (hud.BlocksBoardInput || Time.timeScale <= 0) throw new Exception("Settings did not resume");
                File.WriteAllText(Folder + "label-result.txt", "PASS: scene, booster states, settings pause/resume.");
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode(); return;
            }
            step++; due = EditorApplication.timeSinceStartup + 2;
        }
        catch (Exception e)
        {
            File.WriteAllText(Folder + "label-result.txt", e.ToString());
            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }
    }
}
