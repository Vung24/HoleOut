using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Gốc một ô ngồi trong tranh, giữ sẵn renderer con để bản sao từ pool dùng ngay.</summary>
    public sealed class SeatedCell : MonoBehaviour
    {
        public MeshRenderer body;
    }
}
