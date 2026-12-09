using HoleOut.Core;
using TMPro;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>Prefab nắp màu: chỉ trình diễn trạng thái, không tự tính luật mở.</summary>
    public sealed class PictureCoverRig : MonoBehaviour
    {
        [SerializeField] SpriteRenderer lid;
        [SerializeField] Transform badge;
        [SerializeField] TMP_Text count;
        [Tooltip("Bề rộng viền 9-slice của mặt nắp so với cạnh ngắn của nắp.")]
        [SerializeField, Range(0.05f, 0.5f)] float cornerShare = 0.22f;
        [Tooltip("Nới mép xa (trên màn hình) theo số hàng, che khoảng nền lộ ra giữa nắp và hàng nhân vật phía trên.")]
        [SerializeField, Range(0f, 1f)] float topExtendRows = 0.4f;
        [SerializeField] float openDuration = 0.45f;
        Vector3 _origin;
        float _open = -1;
        int _last = -1;
        public int DisplayedRemaining => _last;

        public void EditorInit(SpriteRenderer face, Transform label, TMP_Text number)
        { lid = face; badge = label; count = number; }

        public void Init(PictureCoverData data, GameSimulation sim, float cell, Color color)
        {
            float w = sim.Picture.Rows - 1 - (data.y + (data.height - 1) * 0.5f);
            var a = BoardSpace.ToWorld(sim.Layout.CellToWorld(data.x, sim.Picture.VisibleRows - 1 - w));
            var b = BoardSpace.ToWorld(sim.Layout.CellToWorld(data.x + 1, sim.Picture.VisibleRows - 1 - w));
            var d = BoardSpace.ToWorld(sim.Layout.CellToWorld(data.x, sim.Picture.VisibleRows - 2 - w));
            float dx = Mathf.Abs(b.x - a.x), dz = Mathf.Abs(d.z - a.z);
            // Nắp nằm phẳng dưới camera nghiêng: giãn trục Z theo FlatViewStretch (như khung tranh, khay) để góc bo, ổ khóa và số đúng dáng trên màn hình.
            float stretch = BoardSpace.FlatViewStretch;
            // Nắp nâng cao hơn đám đông nên trên màn hình bị dời lên; lùi về phía camera một đoạn lift·cot(góc nhìn) để phủ đúng các ô.
            float lift = cell * 0.7f, cot = Mathf.Sqrt(Mathf.Max(0, stretch * stretch - 1));
            float pad = topExtendRows * dz;
            _origin = a + Vector3.right * ((data.width - 1) * 0.5f * dx) + Vector3.up * lift
                + Vector3.back * (lift * cot) + Vector3.forward * (pad * 0.5f);
            transform.localPosition = _origin;
            float lidW = data.width * dx - dx * 0.08f, lidH = data.height * dz - dz * 0.08f + pad;
            float border = lid.sprite.border.x / lid.sprite.pixelsPerUnit;
            float scale = Mathf.Min(lidW, lidH / stretch) * cornerShare / Mathf.Max(0.0001f, border);
            lid.transform.localScale = new Vector3(scale, scale * stretch, 1);
            lid.size = new Vector2(lidW / scale, lidH / (scale * stretch));
            lid.color = color;
            badge.localPosition = Vector3.up * cell * 0.2f;
            badge.localRotation = Quaternion.Euler(90, 0, 0);
            float size = Mathf.Min(data.width * dx * 0.24f, data.height * dx * 0.3f);
            badge.localScale = new Vector3(size, size * stretch, size);
            count.color = color.grayscale > 0.55f ? new Color(0.15f, 0.12f, 0.2f) : Color.white;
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
    }
}
