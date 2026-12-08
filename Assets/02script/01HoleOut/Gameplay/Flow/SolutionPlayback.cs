using System;
using System.Collections;
using HoleOut.Core;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Chơi lời giải của màn trên mô phỏng đang chạy để xem tận mắt (công cụ kiểm thử).
    /// Thao tác giống <see cref="SolutionReplayer"/>: kéo từng ô, kéo qua cổng để thoát, chờ bàn lắng rồi mới làm bước kế.
    /// </summary>
    public static class SolutionPlayback
    {
        public static IEnumerator Play(GameSimulation sim, LevelSolution solution, Func<bool> inputOpen, float cellSeconds)
        {
            for (int i = 0; i < solution.steps.Count; i++)
            {
                var step = solution.steps[i];
                while (sim.Status == GameStatus.Playing && (!inputOpen() || sim.DraggingBlockId >= 0 || SolutionReplayer.IsActive(sim)))
                    yield return null;
                if (sim.Status != GameStatus.Playing) yield break;
                // Nghỉ giữa các bước để mắt kịp theo dõi khối nào được kéo tiếp.
                if (i > 0) yield return new WaitForSeconds(cellSeconds * 2);

                var b = sim.Board.Find(step.block);
                if (b == null) { Fail(i, $"không thấy khối {step.block}"); yield break; }

                bool exited = false;
                foreach (var p in step.path)
                {
                    if (!sim.BeginDrag(b.id)) { Fail(i, $"không nhấc được khối {b.id}"); yield break; }
                    yield return Slide(sim, b.gx, b.gy, p.x, p.y, cellSeconds);
                    if (sim.DraggingBlockId != b.id) { exited = true; break; }
                    sim.EndDrag();
                    if (sim.LastRelease.Exit != null) { exited = true; break; }
                    if (b.gx != p.x || b.gy != p.y) { Fail(i, $"khối {b.id} không tới được {p}"); yield break; }
                }
                if (step.kind == SolutionStepKind.Move || exited) continue;

                if (!sim.BeginDrag(b.id)) { Fail(i, $"không nhấc được khối {b.id}"); yield break; }
                double x = b.gx, y = b.gy;
                switch (step.door)
                {
                    case GateSide.Top: y = -1; break;
                    case GateSide.Bottom: y = sim.Board.Height - b.h + 1; break;
                    case GateSide.Left: x = -1; break;
                    default: x = sim.Board.Width - b.w + 1; break;
                }
                yield return Slide(sim, b.gx, b.gy, x, y, cellSeconds);
                // Đẩy vào cổng rồi thả tay thì khối mới thoát.
                if (sim.DraggingBlockId == b.id) sim.EndDrag();
                if (sim.LastRelease.Exit == null) { Fail(i, $"khối {b.id} không thoát qua cổng {step.door}"); yield break; }
            }
        }

        /// <summary>Kéo khối đang cầm từ (fx,fy) tới (tx,ty) mượt theo thời gian; dừng sớm khi khối đã ra cổng.</summary>
        static IEnumerator Slide(GameSimulation sim, double fx, double fy, double tx, double ty, float cellSeconds)
        {
            int id = sim.DraggingBlockId;
            float duration = Mathf.Max(0.01f, cellSeconds * (float)Math.Max(Math.Abs(tx - fx), Math.Abs(ty - fy)));
            for (float t = 0; t < duration; t += Time.deltaTime)
            {
                if (sim.DraggingBlockId != id) yield break;
                double k = t / duration;
                sim.DragTo(fx + (tx - fx) * k, fy + (ty - fy) * k);
                yield return null;
            }
            // Như bản chạy kiểm tra: lặp vài lần để khối đuổi kịp đích khi bị va chạm giữ lại.
            for (int n = 0; n < 20 && sim.DraggingBlockId == id; n++)
            {
                var r = sim.DragTo(tx, ty);
                if (Math.Abs(r.X - tx) < 1e-3 && Math.Abs(r.Y - ty) < 1e-3) break;
            }
        }

        static void Fail(int step, string message) => Debug.LogWarning($"[Solve] Dừng ở bước {step + 1}: {message}");
    }
}
