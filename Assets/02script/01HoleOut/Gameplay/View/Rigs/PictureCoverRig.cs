using HoleOut.Core;
using TMPro;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Prefab nắp màu: chỉ trình diễn trạng thái, không tự tính luật mở.</summary>
    public sealed class PictureCoverRig : MonoBehaviour
    {
        [SerializeField] MeshFilter panel;
        [SerializeField] MeshRenderer panelRenderer;
        [SerializeField] Transform badge;
        [SerializeField] TMP_Text count;
        [SerializeField] TMP_Text hint;
        [SerializeField] LineRenderer lockIcon;
        [SerializeField] float openDuration = 0.45f;
        Mesh _mesh;
        Vector3 _origin;
        float _open = -1;
        int _last = -1;
        MaterialPropertyBlock _properties;
        public int DisplayedRemaining => _last;

        public void EditorInit(MeshFilter body, MeshRenderer renderer, Transform label, TMP_Text number, TMP_Text instruction, LineRenderer icon)
        { panel = body; panelRenderer = renderer; badge = label; count = number; hint = instruction; lockIcon = icon; }

        public void Init(PictureCoverData data, GameSimulation sim, float cell, Color color)
        {
            _properties = new MaterialPropertyBlock();
            float w = sim.Picture.Rows - 1 - (data.y + (data.height - 1) * 0.5f);
            var a = BoardSpace.ToWorld(sim.Layout.CellToWorld(data.x, sim.Picture.VisibleRows - 1 - w));
            var b = BoardSpace.ToWorld(sim.Layout.CellToWorld(data.x + 1, sim.Picture.VisibleRows - 1 - w));
            var d = BoardSpace.ToWorld(sim.Layout.CellToWorld(data.x, sim.Picture.VisibleRows - 2 - w));
            float dx = Mathf.Abs(b.x - a.x), dz = Mathf.Abs(d.z - a.z);
            _origin = a + Vector3.right * ((data.width - 1) * 0.5f * dx) + Vector3.up * cell * 0.7f;
            transform.localPosition = _origin;
            _mesh = TrayRig.Panel(data.width * dx - dx * 0.08f, data.height * dz - dz * 0.08f,
                Mathf.Min(dx, dz) * 0.45f, 0, cell * 0.12f, cell * 0.06f, 0);
            panel.sharedMesh = _mesh;
            _properties.SetColor("_BaseColor", color);
            _properties.SetColor("_Color", color);
            panelRenderer.SetPropertyBlock(_properties);
            badge.localPosition = Vector3.up * cell * 0.2f;
            badge.localRotation = Quaternion.Euler(90, 0, 0);
            float size = Mathf.Min(data.width * dx * 0.22f, data.height * dz * 0.25f);
            badge.localScale = Vector3.one * size;
            Color ink = color.grayscale > 0.55f ? new Color(0.15f, 0.12f, 0.2f) : Color.white;
            count.color = hint.color = ink;
            _properties.SetColor("_BaseColor", ink);
            _properties.SetColor("_Color", ink);
            lockIcon.SetPropertyBlock(_properties);
            hint.text = "HÚT CÙNG MÀU";
            Render(data.required, 0);
        }

        public void Render(int remaining, float dt)
        {
            if (_last != remaining)
            {
                count.SetText("{0}", remaining);
                if (remaining == 0 && _open < 0) _open = 0;
                _last = remaining;
            }
            if (_open < 0) return;
            _open += dt;
            float t = Mathf.Clamp01(_open / Mathf.Max(0.05f, openDuration));
            transform.localPosition = _origin + Vector3.up * (t * t * 1.8f);
            transform.localScale = Vector3.one * (1 - t * t);
            if (t >= 1) gameObject.SetActive(false);
        }

        void OnDestroy() { if (_mesh) Destroy(_mesh); }
    }
}
