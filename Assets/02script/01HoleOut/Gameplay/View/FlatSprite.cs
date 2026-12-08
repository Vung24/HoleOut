using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Sprite nằm phẳng trên mặt XZ làm lớp nền (board dưới tranh, hố khay chờ).
    /// Vẽ trước vật thể đặc và không ghi depth, nên nhân vật, hố 3D... luôn đè lên trên dù nằm thấp hơn mặt sprite.
    /// </summary>
    public static class FlatSprite
    {
        // Ngay trước hàng đợi Geometry (2000), sau nền màn chơi (Background).
        const int UnderlayQueue = 1990;
        static Material _underlay;

        public static SpriteRenderer Create(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            // Mặt sprite (XY) xoay nằm xuống XZ: trục Y của sprite chạy theo +Z.
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var renderer = go.AddComponent<SpriteRenderer>();
            // Dùng lại vật liệu sprite mặc định của pipeline, chỉ dời hàng đợi vẽ; một bản dùng chung cho mọi lớp nền.
            if (!_underlay && renderer.sharedMaterial)
                _underlay = new Material(renderer.sharedMaterial) { name = "FlatSpriteUnderlay", renderQueue = UnderlayQueue };
            if (_underlay) renderer.sharedMaterial = _underlay;
            return renderer;
        }
    }
}
