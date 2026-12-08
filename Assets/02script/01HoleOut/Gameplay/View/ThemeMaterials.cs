using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Đổi vật liệu bàn/khay giữa theme tối (vật liệu gốc) và theme sáng (bản sao tô lại theo <see cref="ThemePalette"/>).
    /// Bản sao tạo lúc chạy nên asset gốc không bị sửa; chỉ đổi sharedMaterials của renderer được giao.
    /// </summary>
    public sealed class ThemeMaterials
    {
        readonly Dictionary<Material, Material> _toLight = new Dictionary<Material, Material>();
        readonly Dictionary<Material, Material> _toDark = new Dictionary<Material, Material>();
        readonly List<Renderer> _renderers = new List<Renderer>();
        readonly List<Material> _materials = new List<Material>();

        public ThemeMaterials(ThemePalette light)
        {
            if (light == null) return;
            foreach (var tint in light.materials)
            {
                if (tint == null || !tint.material || string.IsNullOrEmpty(tint.property)) continue;
                if (!_toLight.TryGetValue(tint.material, out var copy))
                {
                    copy = new Material(tint.material) { name = tint.material.name + " (Light)" };
                    _toLight[tint.material] = copy;
                    _toDark[copy] = tint.material;
                }
                if (copy.HasProperty(tint.property)) copy.SetColor(tint.property, tint.color);
            }
        }

        /// <summary>Áp theme cho mọi renderer dưới <paramref name="root"/> (kể cả đang ẩn).</summary>
        public void Apply(Transform root, bool light)
        {
            if (!root || _toLight.Count == 0) return;
            var map = light ? _toLight : _toDark;
            root.GetComponentsInChildren(true, _renderers);
            foreach (var r in _renderers)
            {
                r.GetSharedMaterials(_materials);
                bool changed = false;
                for (int i = 0; i < _materials.Count; i++)
                {
                    var m = _materials[i];
                    if (m && map.TryGetValue(m, out var swap)) { _materials[i] = swap; changed = true; }
                }
                if (changed) r.SetSharedMaterials(_materials);
            }
            _renderers.Clear();
        }

        public void Dispose()
        {
            foreach (var copy in _toDark.Keys)
                if (copy) { if (Application.isPlaying) Object.Destroy(copy); else Object.DestroyImmediate(copy); }
            _toLight.Clear();
            _toDark.Clear();
        }
    }
}
