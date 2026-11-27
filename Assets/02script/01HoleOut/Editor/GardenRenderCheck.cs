using System;
using System.Collections;
using System.IO;
using System.Reflection;
using HoleOut.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
static class GardenRenderCheck
{
    const string Folder = "Captures/HomeGardenFinal/";
    const string Key = "GardenRenderCheck";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static IEnumerator _steps;
    static double _deadline;
    static EditorWindow _view;
    static object _group;
    static int _oldSize, _testSize;

    static GardenRenderCheck()
    {
        EditorApplication.update += Begin;
        EditorApplication.playModeStateChanged += StateChanged;
    }

    static void Begin()
    {
        if (!File.Exists(Folder + "start") || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        if (SceneManager.GetActiveScene().isDirty)
        {
            File.WriteAllText(Folder + "result.txt", "Waiting for unsaved scene");
            return;
        }
        File.Delete(Folder + "start");
        File.WriteAllText(Folder + "result.txt", "Starting\n");
        SessionState.SetString(Key + "Scene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        SessionState.SetBool(Key + "Pref", Preferences.EntranceAnimation);
        SessionState.SetBool(Key, true);
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/01scene/Home.unity");
        EditorApplication.EnterPlaymode();
    }

    static void StateChanged(PlayModeStateChange mode)
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (mode == PlayModeStateChange.EnteredPlayMode)
        {
            _steps = Verify();
            _deadline = EditorApplication.timeSinceStartup + 45;
            EditorApplication.update += Tick;
        }
        else if (mode == PlayModeStateChange.EnteredEditMode)
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SessionState.GetString(Key + "Scene", ""));
            SessionState.EraseBool(Key);
        }
    }

    static void Tick()
    {
        try
        {
            Require(EditorApplication.timeSinceStartup < _deadline, "Play Mode check timed out");
            if (_steps.MoveNext()) return;
            Log("PASS");
        }
        catch (Exception e) { Log(e.ToString()); }
        EditorApplication.update -= Tick;
        Preferences.EntranceAnimation = SessionState.GetBool(Key + "Pref", true);
        if (_view)
        {
            _view.GetType().GetProperty("selectedSizeIndex", Flags).SetValue(_view, _oldSize);
            _group.GetType().GetMethod("RemoveCustomSize", Flags).Invoke(_group, new object[] { _testSize });
        }
        EditorApplication.ExitPlaymode();
    }

    static void Log(string line) => File.AppendAllText(Folder + "result.txt", line + "\n");
    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Flags).GetValue(target);

    static void SetView()
    {
        var editor = typeof(EditorWindow).Assembly;
        var sizesType = editor.GetType("UnityEditor.GameViewSizes");
        var sizes = typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance").GetValue(null);
        _group = sizesType.GetProperty("currentGroup", Flags).GetValue(sizes);
        var type = _group.GetType();
        _testSize = (int)type.GetMethod("GetBuiltinCount", Flags).Invoke(_group, null)
            + (int)type.GetMethod("GetCustomCount", Flags).Invoke(_group, null);
        var gameView = editor.GetType("UnityEditor.GameView");
        _view = EditorWindow.GetWindow(gameView);
        _oldSize = (int)gameView.GetProperty("selectedSizeIndex", Flags).GetValue(_view);
        var size = Activator.CreateInstance(editor.GetType("UnityEditor.GameViewSize"), Flags, null,
            new[] { Enum.ToObject(editor.GetType("UnityEditor.GameViewSizeType"), 1), (object)630, 1365, "Garden Final" }, null);
        type.GetMethod("AddCustomSize", Flags).Invoke(_group, new[] { size });
        gameView.GetProperty("selectedSizeIndex", Flags).SetValue(_view, _testSize);
        _view.Focus();
    }

    static Color Sample(RenderTexture rt, float x, float y)
    {
        var current = RenderTexture.active;
        var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        RenderTexture.active = rt;
        pixel.ReadPixels(new Rect((int)(rt.width * x), (int)(rt.height * y), 1, 1), 0, 0, false);
        Color color = pixel.GetPixel(0, 0);
        RenderTexture.active = current;
        UnityEngine.Object.Destroy(pixel);
        return color;
    }

    static IEnumerator Verify()
    {
        SetView();
        var stage = UnityEngine.Object.FindFirstObjectByType<HomeShowcase>();
        var home = UnityEngine.Object.FindFirstObjectByType<HomeScreen>();
        Require(stage && home, "Home not active");
        Preferences.EntranceAnimation = false;
        Preferences.EntranceAnimation = true;
        while (Screen.width != 630 || Screen.height != 1365 || Field<float>(stage, "_time") < 1.2f) yield return null;
        var rt = Field<RenderTexture>(stage, "_texture");
        Require(rt && rt.IsCreated(), "Camera frame missing");
        var sc = Field<object>(stage, "_scenery");
        var art = Field<Material>(sc, "_art");
        var artRect = Field<Transform>(sc, "_backdrop");
        var cam = Field<Camera>(stage, "showcaseCamera");
        var origin = cam.WorldToViewportPoint(artRect.position);
        var corner = cam.WorldToViewportPoint(artRect.TransformPoint(new Vector3(0.5f, 0.5f)));
        Log($"camera enabled {cam.enabled}, mask {cam.cullingMask}, far {cam.farClipPlane}, viewport center {origin}, corner {corner}, clear {cam.backgroundColor}, camera target {cam.targetTexture == rt}");
        Log($"art tex {art.mainTexture} {art.mainTexture?.width}x{art.mainTexture?.height}, shader {art.shader}, supported {art.shader.isSupported}, queue {art.renderQueue}, uv {art.GetVector("_ArtworkUv")}");
        var copy = RenderTexture.GetTemporary(32, 32, 0, RenderTextureFormat.ARGB32);
        Graphics.Blit(art.mainTexture, copy);
        Log("Source sample " + Sample(copy, 0.57f, 0.90f));
        Graphics.Blit(art.mainTexture, copy, art);
        Log("Shader blit sample " + Sample(copy, 0.57f, 0.90f));
        RenderTexture.ReleaseTemporary(copy);
        ScreenCapture.CaptureScreenshot(Folder + "Debug.png");
        for (int i = 0; i < 4; i++) yield return null;
        var sky = Sample(rt, 0.57f, 0.90f);
        var turf = Sample(rt, 0.65f, 0.35f);
        Log("Sky " + sky + ", turf " + turf);
        Require(sky.b > 0.6f && sky.b > sky.r && turf.g > 0.4f, "Backdrop pixels are not visible");
        ScreenCapture.CaptureScreenshot(Folder + "Home-Walking-9x19.5.png");
        while (Field<float>(stage, "_time") < 3.72f) yield return null;
        ScreenCapture.CaptureScreenshot(Folder + "Home-Alarm-9x19.5.png");
        while (Field<float>(stage, "_time") < 5.15f) yield return null;
        ScreenCapture.CaptureScreenshot(Folder + "Home-Pull-9x19.5.png");
        for (int i = 0; i < 6; i++) yield return null;
        var button = Field<Button>(home, "playButton");
        var rect = (RectTransform)button.transform;
        var canvas = button.GetComponentInParent<Canvas>();
        var data = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, rect.TransformPoint(rect.rect.center)),
            button = PointerEventData.InputButton.Left
        };
        var hits = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(data, hits);
        Require(hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == button.gameObject, "Home artwork intercepts Play");
        ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler);
        while (SceneManager.GetActiveScene().name != "HoleOut") yield return null;
        double until = EditorApplication.timeSinceStartup + 2;
        while (EditorApplication.timeSinceStartup < until) yield return null;
        ScreenCapture.CaptureScreenshot(Folder + "Gameplay-9x19.5.png");
        for (int i = 0; i < 7; i++) yield return null;
        Log("Play raycast and gameplay load checked");
    }
}
