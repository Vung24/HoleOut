using HoleOut.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Thao tác kéo khối trên bàn: chạm chọn khối, vượt ngưỡng thì bắt đầu kéo, thả thì khớp ô.
    /// Luật di chuyển và thoát cổng nằm ở <see cref="GameSimulation"/>; lớp này chỉ đổi con trỏ sang tọa độ ô.
    /// </summary>
    public sealed class BoardInput
    {
        /// <summary>Ngưỡng bắt đầu kéo, tính theo ô.</summary>
        const float DragStartThreshold = 0.085f;
        /// <summary>Độ cao mặt phẳng chạm của bàn (mặt trên khối).</summary>
        const float BoardSurfaceY = 0.35f;
        /// <summary>Khối cách điểm kéo quá chừng này (ô, theo mỗi trục) thì coi là bị vật cản giữ lại.</summary>
        const float CatchUpGap = 0.05f;

        readonly Camera _camera;
        int _pressBlock = -1;
        bool _dragStarted;
        Vector2 _pressCell;
        Vector2 _blockOrigin;
        Vector2 _chase;
        bool _hasChase;
        bool _catchingUp;

        readonly float _followSpeed;
        readonly float _pickRadius;

        public BoardInput(Camera camera, float followSpeed, float pickRadius)
        {
            _camera = camera;
            _followSpeed = Mathf.Max(1f, followSpeed);
            _pickRadius = Mathf.Max(0f, pickRadius);
        }

        public bool IsPressing => _pressBlock >= 0;

        public void Reset()
        {
            _pressBlock = -1;
            _dragStarted = false;
            _hasChase = false;
            _catchingUp = false;
        }

        /// <summary>Hủy lượt kéo đang dở (khối về chỗ cũ).</summary>
        public void Cancel(GameSimulation sim)
        {
            if (_pressBlock >= 0) sim?.CancelDrag();
            Reset();
        }

        /// <summary>Xử lý một frame kéo. Trả về true nếu lượt kéo vừa kết thúc (thả tay hoặc khối thoát qua cổng).</summary>
        public bool Tick(GameSimulation sim, GameView view, Pointer pointer, Vector2 screen, bool overUi)
        {
            if (pointer.press.wasPressedThisFrame && !overUi)
            {
                if (!ScreenToBoard(screen, out var cell)) return false;
                var b = BlockAt(sim, cell) ?? NearestBlock(sim, cell, _pickRadius);
                if (b != null && sim.BeginDrag(b.id))
                {
                    _pressBlock = b.id;
                    _pressCell = cell;
                    _blockOrigin = new Vector2(b.gx, b.gy);
                    _dragStarted = false;
                }
            }

            if (_pressBlock >= 0 && pointer.press.isPressed && ScreenToBoard(screen, out var now))
            {
                var d = now - _pressCell;
                if (!_dragStarted && Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) > DragStartThreshold) _dragStarted = true;
                if (_dragStarted)
                {
                    // Khối đuổi theo tay với tốc độ giới hạn: kéo thường vẫn bám tay,
                    // còn khi vừa hết vướng thì trượt tới điểm tay thay vì nhảy ngay.
                    var block = sim.Board.Find(_pressBlock);
                    var current = new Vector2((float)sim.DragX, (float)sim.DragY);
                    // Khối bị kẹp ở mép bàn: giữ phần điểm kéo đã vượt ra ngoài để đủ lực đẩy qua cổng.
                    // Chỉ giữ khi tay vẫn còn đẩy ra ngoài; tay quay lại thì khối đi theo ngay, không khựng.
                    var finger = _blockOrigin + d;
                    if (block != null && _hasChase)
                    {
                        float maxX = sim.Board.Width - block.w, maxY = sim.Board.Height - block.h;
                        if ((current.x <= 0f && _chase.x < 0f && finger.x < 0f) || (current.x >= maxX && _chase.x > maxX && finger.x > maxX)) current.x = _chase.x;
                        if ((current.y <= 0f && _chase.y < 0f && finger.y < 0f) || (current.y >= maxY && _chase.y > maxY && finger.y > maxY)) current.y = _chase.y;
                    }
                    // Bình thường khối bám thẳng điểm tay; chỉ đuổi với tốc độ giới hạn sau khi vừa bị vật cản giữ lại,
                    // để khi hết vướng khối trượt tới tay thay vì nhảy. Đuổi kịp thì trở lại bám thẳng.
                    var target = _catchingUp ? Vector2.MoveTowards(current, finger, _followSpeed * Time.deltaTime) : finger;
                    _chase = target; _hasChase = true;
                    var r = sim.DragTo(target.x, target.y);
                    // Khối một trục không theo tay trên trục bị khóa: không tính là bị giữ lại.
                    bool heldBack = (block == null || block.axis != BlockAxis.Vertical) && Mathf.Abs((float)r.X - target.x) > CatchUpGap
                        || (block == null || block.axis != BlockAxis.Horizontal) && Mathf.Abs((float)r.Y - target.y) > CatchUpGap;
                    _catchingUp = heldBack || (_catchingUp && target != finger);
                    if (sim.DraggingBlockId != _pressBlock)
                    {
                        // Khối đã thoát qua cổng.
                        if (block != null) view.NoteLaunch(block, r);
                        Reset();
                        return true;
                    }
                }
            }

            if (_pressBlock >= 0 && pointer.press.wasReleasedThisFrame)
            {
                if (_dragStarted)
                {
                    var block = sim.Board.Find(_pressBlock);
                    sim.EndDrag();
                    // Thả khớp vào cổng cùng màu: khối bị hút ra.
                    if (block != null && sim.LastRelease.Exit != null) view.NoteLaunch(block, sim.LastRelease);
                }
                else
                {
                    // Chạm rồi thả: khối đang sát cổng cùng màu thì được hút ra.
                    var block = sim.Board.Find(_pressBlock);
                    if (sim.ReleaseTap() && block != null) view.NoteLaunch(block, sim.LastRelease);
                }
                Reset();
                return true;
            }
            return false;
        }

        /// <summary>Khối chứa ô <paramref name="cell"/> (tọa độ ô thực), null nếu chạm vào chỗ trống.</summary>
        public static BlockData BlockAt(GameSimulation sim, Vector2 cell)
        {
            foreach (var b in sim.Board.Blocks)
                if (b.ContainsCell(cell.x - b.gx, cell.y - b.gy)) return b;
            return null;
        }

        /// <summary>
        /// Khối có ô gần điểm chạm nhất, trong phạm vi <paramref name="radius"/> ô; null nếu không có khối nào đủ gần.
        /// Dùng khi chạm trượt ra khe giữa các khối hoặc mép bàn để vẫn nhặt được khối gần tay nhất.
        /// </summary>
        public static BlockData NearestBlock(GameSimulation sim, Vector2 cell, float radius)
        {
            if (radius <= 0f) return null;
            BlockData best = null;
            float bestSq = radius * radius;
            foreach (var b in sim.Board.Blocks)
            {
                for (int ly = 0; ly < b.h; ly++)
                for (int lx = 0; lx < b.w; lx++)
                {
                    if (!b.ContainsCell(lx + 0.5, ly + 0.5)) continue;
                    float x0 = b.gx + lx, y0 = b.gy + ly;
                    float dx = Mathf.Max(x0 - cell.x, 0f, cell.x - (x0 + 1f));
                    float dy = Mathf.Max(y0 - cell.y, 0f, cell.y - (y0 + 1f));
                    float sq = dx * dx + dy * dy;
                    if (sq < bestSq) { bestSq = sq; best = b; }
                }
            }
            return best;
        }

        public bool ScreenToBoard(Vector2 screen, out Vector2 cell)
        {
            cell = default;
            var ray = _camera.ScreenPointToRay(screen);
            var plane = BoardSpace.BoardPlane(BoardSurfaceY);
            if (!plane.Raycast(ray, out float enter)) return false;
            cell = BoardSpace.WorldToBoard(ray.GetPoint(enter));
            return true;
        }
    }
}
