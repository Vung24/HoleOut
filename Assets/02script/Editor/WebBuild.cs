using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

// Builds Addressables content first, then the Web player into Builds/WebGL.
public static class WebBuild
{
    const string OutputPath = "Builds/WebGL";

    [MenuItem("Tools/Build Web")]
    public static void Build()
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null)
        {
            Debug.LogError("[WebBuild] Addressables settings not found.");
            return;
        }

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);

        PlayerSettings.WebGL.decompressionFallback = true;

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

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = Path.GetFullPath(OutputPath),
            target = BuildTarget.WebGL,
            targetGroup = BuildTargetGroup.WebGL,
        });

        Debug.Log($"[WebBuild] {report.summary.result}, {report.summary.totalSize / (1024f * 1024f):F1} MB, errors {report.summary.totalErrors}");
    }
}
