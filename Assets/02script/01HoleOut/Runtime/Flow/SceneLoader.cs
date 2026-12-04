using UnityEngine;
using UnityEngine.SceneManagement;

namespace HoleOut.Runtime
{
    /// <summary>Chuyển scene có màn mờ dần ngắn bằng màu nền; dùng chung cho Home và màn chơi.</summary>
    public static class SceneLoader
    {
        static bool _busy;

        /// <param name="fadePrefab">Prefab màn mờ (Assets/03prefab/UI/SceneFade), gắn qua Inspector của nơi gọi.</param>
        public static bool Load(string scene, SceneFade fadePrefab, Color color)
        {
            if (_busy || string.IsNullOrEmpty(scene)) return false;
            int buildIndex = SceneUtility.GetBuildIndexByScenePath(scene);
            if (buildIndex < 0 && !Application.CanStreamedLevelBeLoaded(scene)) return false;
            if (!fadePrefab)
            {
                Debug.LogWarning("HoleOut: chưa gán prefab SceneFade, chuyển scene không có màn mờ.");
                if (buildIndex >= 0) SceneManager.LoadScene(buildIndex);
                else SceneManager.LoadScene(scene);
                return true;
            }
            // Giữ màn che qua lúc đổi scene và khóa yêu cầu chuyển tiếp cho tới khi hiệu ứng kết thúc.
            _busy = true;
            var fade = Object.Instantiate(fadePrefab);
            Object.DontDestroyOnLoad(fade.gameObject);
            fade.Play(scene, buildIndex, color, () => _busy = false);
            return true;
        }
    }
}
