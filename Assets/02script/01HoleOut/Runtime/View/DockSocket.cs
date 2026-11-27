using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Gốc prefab một chỗ trên khay chờ; giữ renderer hốc để tô màu và đo kích thước.</summary>
    public sealed class DockSocket : MonoBehaviour
    {
        [Tooltip("Mesh hốc của chỗ chờ (đổi màu theo trạng thái); bóng tròn bên dưới không thuộc đây.")]
        [SerializeField] MeshRenderer socket;

        public MeshRenderer Socket => socket;

#if UNITY_EDITOR
        /// <summary>Gán renderer hốc khi dựng prefab trong editor.</summary>
        public void EditorSetSocket(MeshRenderer renderer) => socket = renderer;
#endif
    }
}
