using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

// Builds Addressables content first, then the player for the chosen platform.
public static class WebBuild
{
    [MenuItem("Tools/Build Web")]
    public static void BuildWeb()
    {
        PlayerSettings.WebGL.decompressionFallback = true;
        Build(BuildTargetGroup.WebGL, BuildTarget.WebGL, "Builds/WebGL");
    }

    [MenuItem("Tools/Build Android APK")]
    public static void BuildAndroid()
    {
        EditorUserBuildSettings.buildAppBundle = false;
        Build(BuildTargetGroup.Android, BuildTarget.Android, $"Builds/apk/{ApkName()}.apk");
    }

    // <GameName>_<yyyyMMddHHmm>_<version>, e.g. HoleOutPixelCrowd_202611291430_1.0
    static string ApkName()
    {
        var game = PlayerSettings.productName.Replace(" ", "");
        foreach (var c in Path.GetInvalidFileNameChars()) game = game.Replace(c.ToString(), "");
        return $"{game}_{System.DateTime.Now:yyyyMMddHHmm}_{PlayerSettings.bundleVersion}";
    }

    static void Build(BuildTargetGroup group, BuildTarget target, string outputPath)
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null)
        {
            Debug.LogError("[WebBuild] Addressables settings not found.");
            return;
        }

        if (EditorUserBuildSettings.activeBuildTarget != target)
            EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);

        AddressableAssetSettings.CleanPlayerContent();
        AddressableAssetSettings.BuildPlayerContent(out var addressablesResult);
        if (!string.IsNullOrEmpty(addressablesResult.Error))
        {
            Debug.LogError("[WebBuild] Addressables build failed: " + addressablesResult.Error);
            return;
        }

        var scenes = new System.Collections.Generic.List<string>();
        foreach (var scene in EditorBuildSettings.scenes)
            if (scene.enabled) scenes.Add(scene.path);

        var fullPath = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath));

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = fullPath,
            target = target,
            targetGroup = group,
        });

        Debug.Log($"[WebBuild] {target} {report.summary.result}, {report.summary.totalSize / (1024f * 1024f):F1} MB, errors {report.summary.totalErrors}");
    }
}
