using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HoleOut.Core;
using HoleOut.Runtime;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace HoleOut.EditorTools
{
    /// <summary>Dựng màn giới thiệu nắp màu từ bộ tranh người dùng chọn.</summary>
    [InitializeOnLoad]
    public static class Level41Builder
    {
        public const string LevelPath = "Assets/07data/HoleOutLevels/holeout-l41-color-cover.asset";
        public const string SourcePath = @"C:\Users\Laptop\Downloads\Level\Level\Colony_Level\Level_41.json";
        static Task<LevelDesign.Result> _task;
        public static string Status { get; private set; } = "Chưa dựng";

        [MenuItem("Tools/HoleOut/Build Level 41 Color Cover")]
        public static void Build()
        {
            if (_task != null) throw new InvalidOperationException("Đang dựng level 41.");
            PictureCoverBuilder.Build();
            var source = JObject.Parse(File.ReadAllText(SourcePath));
            var grid = ((JArray)source["picture"]["cells"]).Select(row => new string(row.Select(id =>
            {
                if (!PaletteSO.TryGetSwatch((int)id, out var color)) throw new InvalidOperationException("Màu nguồn không hợp lệ.");
                return color.code[0];
            }).ToArray())).ToArray();
            grid = Artwork4017Builder.TrimToSize(grid, DefaultBoardLayout.FrameRows, DefaultBoardLayout.FrameColumns);
            Status = "Đang chia sức chứa và xếp bàn từ tranh Level_41.json";
            _task = Task.Run(() => LevelDesign.Run("holeout-l41-color-cover", grid, "Thường", DifficultyTier.Defaults(),
                41, CancellationToken.None, 4, 1, 25));
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (_task == null || !_task.IsCompleted) return;
            EditorApplication.update -= Poll;
            var task = _task;
            _task = null;
            try
            {
                if (task.IsFaulted) throw task.Exception.GetBaseException();
                var r = task.Result;
                if (r == null || r.Data == null || r.Solution == null) throw new InvalidOperationException(r?.Message ?? "Không dựng được bàn.");
                if (r.Data.waves.SelectMany(w => w.blocks).Any(b => b.capacity > 150))
                    throw new InvalidOperationException("Cần chia số mỗi khối xuống tối đa 150.");

                // Chọn nắp ở nửa trên để mép thoát còn thông thoáng khi học luật mới.
                bool accepted = false;
                foreach (string color in new[] { "Y", "R", "A" })
                {
                    foreach (int required in new[] { 24, 16, 12 })
                    {
                        r.Data.pictureCovers.Clear();
                        r.Data.pictureCovers.Add(new PictureCoverData { x = r.Data.Columns / 2 - 4, y = 2,
                            width = 7, height = 7, color = color, required = required });
                        if (LevelValidator.Validate(r.Data).Count != 0) continue;
                        bool ok = true;
                        foreach (var check in new[] { (seed: 1, dt: 1 / 30.0), (seed: 2, dt: 1 / 60.0), (seed: 9, dt: 1 / 20.0) })
                            if (!SolutionReplayer.Run(r.Data, r.Solution, check.dt, check.seed).Success) { ok = false; break; }
                        if (!ok) continue;
                        accepted = true;
                        break;
                    }
                    if (accepted) break;
                }
                if (!accepted) throw new InvalidOperationException("Chưa tìm được vị trí nắp có lời giải ổn định.");
                var level = AssetDatabase.LoadAssetAtPath<LevelSO>(LevelPath);
                bool created = !level;
                if (created) level = ScriptableObject.CreateInstance<LevelSO>();
                level.displayName = "Mê cung nắp màu";
                level.source = "Colony_Level/Level_41.json";
                level.data = r.Data;
                level.solution = r.Solution;
                level.solution.dataVersion = LevelImporter.DataVersion(r.Data);
                level.timeLimit = 240;
                level.targetTier = "Thường";
                level.lastReport = DifficultyAnalyzer.Analyze(r.Data, r.Solution, new DifficultyOptions());
                level.lastReportVersion = level.solution.dataVersion;
                var cap = r.Data.pictureCovers[0];
                level.lastReplay = $"3 replay đạt, nắp {cap.color} cần {cap.required} người, vùng {cap.width}×{cap.height}.";
                if (created) AssetDatabase.CreateAsset(level, LevelPath); else EditorUtility.SetDirty(level);
                var campaign = CampaignAsset.LoadOrCreate();
                int old = campaign.levels.IndexOf(level);
                if (old >= 0 && old != 40) campaign.levels.RemoveAt(old);
                if (campaign.levels.Count == 40) campaign.levels.Add(level);
                else if (campaign.levels.Count > 40 && campaign.levels[40] != level)
                    throw new InvalidOperationException("Vị trí 41 đã có màn khác; không ghi đè.");
                EditorUtility.SetDirty(campaign);
                AssetDatabase.SaveAssets();
                SessionState.SetString(GameController.EditorTestLevelKey, AssetDatabase.AssetPathToGUID(LevelPath));
                Status = $"Đã tạo level 41: {r.Data.Columns}×{r.Data.Rows}, {r.Data.waves.Sum(w => w.blocks.Count)} block. " + level.lastReplay;
                Debug.Log("[HoleOut] " + Status);
            }
            catch (Exception e) { Status = "Lỗi: " + e.Message; Debug.LogException(e); }
        }
    }
}
