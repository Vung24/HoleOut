using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    public class GateSuctionFxTests
    {
        const string VisualsPath = "Assets/07data/HoleOutVisuals.asset";

        [Test]
        public void GateSuctionPrefab_WiredInVisualsWithValidUrpAdditiveMaterialsAndTextures()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            Assert.IsNotNull(visuals, "Thiếu HoleOutVisuals.asset.");
            Assert.IsNotNull(visuals.gateSuction, "HoleOutVisuals thiếu cấu hình gateSuction.");
            Assert.IsNotNull(visuals.gateSuction.prefab, "HoleOutVisuals chưa gắn GateSuctionFx prefab.");

            var fx = visuals.gateSuction.prefab;
            ParticleSystem[] systems =
            {
                fx.MouthGlow, fx.SlitSpikes, fx.SuctionStreaks,
                fx.SuctionGlowLines, fx.SuctionSparks, fx.ExitSpill
            };
            foreach (var ps in systems)
            {
                Assert.IsNotNull(ps, "Thiếu hệ hạt con trong GateSuctionFx prefab.");
                Assert.IsFalse(ps.main.playOnAwake, ps.name + " không được bật playOnAwake.");
                Assert.AreEqual(ParticleSystemSimulationSpace.Local, ps.main.simulationSpace, ps.name + " phải mô phỏng theo hệ cục bộ cổng.");

                var r = ps.GetComponent<ParticleSystemRenderer>();
                Assert.IsNotNull(r);
                Assert.IsNotNull(r.sharedMaterial, ps.name + " thiếu material.");
                Assert.AreEqual("Universal Render Pipeline/Particles/Unlit", r.sharedMaterial.shader.name, ps.name + " phải dùng URP Particles/Unlit.");
                Assert.IsNotNull(r.sharedMaterial.GetTexture("_BaseMap"), ps.name + " thiếu texture _BaseMap.");
                Assert.AreEqual(1f, r.sharedMaterial.GetFloat("_Surface"), 0.01f, ps.name + " phải là Transparent.");
                Assert.AreEqual(2f, r.sharedMaterial.GetFloat("_Blend"), 0.01f, ps.name + " phải dùng Additive blend.");
                Assert.AreEqual(0f, r.sharedMaterial.GetFloat("_ZWrite"), 0.01f, ps.name + " phải tắt ZWrite.");
            }

            foreach (var meshPs in new[] { fx.MouthGlow, fx.SlitSpikes })
            {
                var r = meshPs.GetComponent<ParticleSystemRenderer>();
                Assert.AreEqual(ParticleSystemRenderMode.Mesh, r.renderMode, meshPs.name + " phải dùng Mesh quad phẳng.");
                Assert.IsNotNull(r.mesh, meshPs.name + " thiếu quad mesh.");
                Assert.AreEqual(4, r.mesh.vertexCount);
                Assert.AreEqual(6, r.mesh.triangles.Length);
            }
        }

        [TestCase(GateSide.Top, 1)]
        [TestCase(GateSide.Bottom, 2)]
        [TestCase(GateSide.Left, 3)]
        [TestCase(GateSide.Right, 2)]
        public void BeginAndEndSuction_AlignsToTiltedGateAndScalesWithWidth(GateSide side, int widthCells)
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            var root = new GameObject("GateSuctionTestRoot");
            var fx = Object.Instantiate(visuals.gateSuction.prefab, root.transform);
            try
            {
                var lean = Quaternion.Euler(-22f, 0f, 0f);
                Vector3 outward = lean * (side switch
                {
                    GateSide.Top => Vector3.forward,
                    GateSide.Bottom => Vector3.back,
                    GateSide.Left => Vector3.left,
                    _ => Vector3.right
                });
                Vector3 up = lean * Vector3.up;
                Vector3 gatePos = new Vector3(1.2f, 0.4f, -3.5f);

                fx.Begin(gatePos, outward, up, widthCells, 1.24f, 0.37f, Color.red, Color.yellow, visuals.gateSuction);
                Assert.IsTrue(fx.gameObject.activeSelf);
                Assert.IsTrue(fx.IsBusy);
                Assert.Less(Vector3.Angle(fx.transform.forward, outward), 0.1f, "Trục +Z phải trùng hướng thoát.");
                Assert.Less(Vector3.Angle(fx.transform.up, up), 0.1f, "Trục +Y phải trùng pháp tuyến mặt bàn.");
                Assert.Greater(fx.MouthGlow.main.startSizeX.constant, widthCells * 1.24f * 0.9f);
                Assert.Greater(fx.SuctionStreaks.shape.scale.x, widthCells * 1.24f * 0.7f);

                // Tỷ lệ bề rộng phải tăng rõ khi cổng rộng hơn.
                float prevWidth = fx.MouthGlow.main.startSizeX.constant;
                fx.Begin(gatePos, outward, up, widthCells + 1, 1.24f, 0.37f, Color.red, Color.yellow, visuals.gateSuction);
                Assert.Greater(fx.MouthGlow.main.startSizeX.constant, prevWidth);

                fx.EndSuction();
                Assert.IsFalse(fx.SuctionStreaks.isEmitting, "EndSuction phải dừng phát hạt hút mới.");

                fx.StopImmediate();
                Assert.IsFalse(fx.gameObject.activeSelf);
                Assert.IsFalse(fx.IsBusy);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void HoleEffects_BeginGateSuction_PoolsAndKeepsDarkColorsVisible()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            var poolRoot = new GameObject("SuctionPoolRoot");
            try
            {
                var palette = new ColorPalette(visuals);
                var dockVisuals = new DockVisuals(visuals, palette);
                var effects = new HoleEffects(dockVisuals, poolRoot.transform);
                effects.Prewarm(0);
                int prewarmed = poolRoot.transform.childCount;
                Assert.GreaterOrEqual(prewarmed, 2, "Prewarm phải tạo sẵn ít nhất 2 GateSuctionFx.");

                var first = effects.BeginGateSuction("D", Vector3.zero, Vector3.back, Vector3.up, 2f, 1.24f, 0.37f);
                Assert.IsNotNull(first);
                Color.RGBToHSV(first.SuctionStreaks.main.startColor.color, out _, out _, out float v);
                Assert.GreaterOrEqual(v, 0.55f, "Màu tối như đen ('D') vẫn phải đủ sáng khi dùng Additive.");

                first.StopImmediate();
                var reused = effects.BeginGateSuction("R", Vector3.zero, Vector3.forward, Vector3.up, 1f, 1.24f, 0.37f);
                Assert.AreSame(first, reused, "Pool phải tái sử dụng instance đã rảnh thay vì Instantiate mới.");
                Assert.AreEqual(prewarmed, poolRoot.transform.childCount);

                effects.Clear();
                Assert.IsFalse(reused.gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(poolRoot);
            }
        }
    }
}
