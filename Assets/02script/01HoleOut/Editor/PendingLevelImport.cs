using System.IO;
using HoleOut.Core;
using HoleOut.Runtime;
using UnityEditor;
using UnityEngine;

namespace HoleOut.EditorTools
{
    /// <summary>
    /// Nhận một màn dựng ngoài Unity (công cụ dựng chạy bằng .NET, không bị gián đoạn khi Unity tải lại code).
    /// Kết quả ghi ở <see cref="PendingFile"/> dạng JSON; lần tải code kế tiếp sẽ ghi vào LevelSO và,
    /// nếu có dòng "campaignIndex", chèn màn vào campaign ở vị trí đó. Xong thì xóa file.
    /// </summary>
    [InitializeOnLoad]
    static class PendingLevelImport
    {
        const string PendingFile = "Library/HoleOutPendingLevel.json";
        const string CampaignPath = "Assets/07data/HoleOutCampaign.asset";

        [System.Serializable]
        sealed class Pending
        {
            public string assetPath;
            public string displayName;
            public string targetTier;
            public int campaignIndex = -1;
            public LevelData data;
            public LevelSolution solution;
            public DifficultyReport report;
            public string message;
        }

        static double _nextCheck;

        // Kiểm tra định kỳ (mỗi 2 giây) để file mới ghi vẫn được nhập mà không cần Unity tải lại code.
        static PendingLevelImport() => EditorApplication.update += Poll;

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextCheck) return;
            _nextCheck = EditorApplication.timeSinceStartup + 2;
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && File.Exists(PendingFile)) Apply();
        }

        static void Apply()
        {
            if (!File.Exists(PendingFile)) return;
            var p = JsonUtility.FromJson<Pending>(File.ReadAllText(PendingFile));
            if (p?.data == null || p.solution == null || string.IsNullOrEmpty(p.assetPath))
            {
                Debug.LogWarning("[HoleOut] File màn chờ nhập không hợp lệ: " + PendingFile);
                return;
            }
            var so = AssetDatabase.LoadAssetAtPath<LevelSO>(p.assetPath);
            bool created = so == null;
            if (created) so = ScriptableObject.CreateInstance<LevelSO>();
            so.displayName = p.displayName;
            so.data = p.data;
            so.solution = p.solution;
            so.solution.dataVersion = LevelImporter.DataVersion(p.data);
            so.lastReplay = p.message;
            if (p.report != null) { so.lastReport = p.report; so.lastReportVersion = so.solution.dataVersion; }
            if (!string.IsNullOrEmpty(p.targetTier)) so.targetTier = p.targetTier;
            if (created) AssetDatabase.CreateAsset(so, p.assetPath);
            else EditorUtility.SetDirty(so);

            if (p.campaignIndex >= 0)
            {
                var campaign = AssetDatabase.LoadAssetAtPath<CampaignSO>(CampaignPath);
                if (campaign != null && !campaign.levels.Contains(so))
                {
                    campaign.levels.Insert(Mathf.Min(p.campaignIndex, campaign.levels.Count), so);
                    EditorUtility.SetDirty(campaign);
                }
            }
            AssetDatabase.SaveAssets();
            File.Delete(PendingFile);
            Debug.Log($"[HoleOut] Đã nhập màn {p.assetPath}: {p.message}");
        }
    }
}
