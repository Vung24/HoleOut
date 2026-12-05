using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Màn mờ chuyển scene (prefab Assets/03prefab/UI/SceneFade): mờ dần vào, nạp scene, hiện chữ chờ rồi mờ dần ra.
    /// Canvas, nền và chữ dựng sẵn trong prefab; <see cref="SceneLoader"/> tạo một bản mỗi lần chuyển.
    /// </summary>
    public sealed class SceneFade : MonoBehaviour
    {
        const float FadeTime = 0.3f;
        const float MinimumLoadingTime = 0.3f;

        [SerializeField] CanvasGroup group;
        [SerializeField] Image fill;
        [SerializeField] TMP_Text label;
        [SerializeField] string loadingText = "Loading…";

        /// <summary>Phủ màu <paramref name="color"/>, nạp scene và tự hủy khi xong; <paramref name="onDone"/> gọi trước khi hủy.</summary>
        public void Play(string scene, int buildIndex, Color color, System.Action onDone)
        {
            color.a = 1;
            fill.color = color;
            group.alpha = 0;
            group.blocksRaycasts = true;
            label.gameObject.SetActive(false);
            StartCoroutine(Run(scene, buildIndex, onDone));
        }

        IEnumerator Run(string scene, int buildIndex, System.Action onDone)
        {
            // Che kín scene hiện tại trước khi nạp, giữ chữ chờ đủ lâu rồi mới mở scene mới.
            yield return Fade(0, 1);
            label.text = loadingText;
            label.gameObject.SetActive(true);
            float start = Time.unscaledTime;
            var op = buildIndex >= 0 ? SceneManager.LoadSceneAsync(buildIndex) : SceneManager.LoadSceneAsync(scene);
            while ((op != null && !op.isDone) || Time.unscaledTime - start < MinimumLoadingTime)
                yield return null;
            yield return null;
            yield return Fade(1, 0);
            onDone?.Invoke();
            Destroy(gameObject);
        }

        // Dùng thời gian độc lập với timeScale để chuyển scene vẫn hoàn tất khi gameplay đang tạm dừng.
        IEnumerator Fade(float from, float to)
        {
            for (float t = 0; t < FadeTime; t += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(from, to, t / FadeTime);
                yield return null;
            }
            group.alpha = to;
        }
    }
}
