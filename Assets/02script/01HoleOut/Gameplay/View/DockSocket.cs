using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Gốc prefab một chỗ trên khay chờ; giữ renderer hốc để tô màu và đo kích thước.</summary>
    public sealed class DockSocket : MonoBehaviour
    {
        [Tooltip("Mesh hốc của chỗ chờ (đổi màu theo trạng thái); bóng tròn bên dưới không thuộc đây.")]
        [SerializeField] MeshRenderer socket;
        [Tooltip("Bóng tròn dưới hốc; tắt khi hốc đứng trên ô riêng (ô đã làm nền).")]
        [SerializeField] MeshRenderer shadow;

        public MeshRenderer Socket => socket;
        public MeshRenderer Shadow => shadow;

#if UNITY_EDITOR
        /// <summary>Gán renderer hốc khi dựng prefab trong editor.</summary>
        public void EditorSetSocket(MeshRenderer renderer) => socket = renderer;
#endif
    }
}
