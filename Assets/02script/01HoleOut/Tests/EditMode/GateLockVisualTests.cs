using HoleOut.Core;
using HoleOut.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace HoleOut.Tests
{
    /// <summary>
    /// Kiểm tra cấu trúc prefab cổng băng GateLock, vật liệu URP, bố trí theo độ dài/cạnh cổng và diễn hoạt nứt/vỡ băng.
    /// </summary>
    public class GateLockVisualTests
    {
        const string VisualsPath = "Assets/07data/HoleOutVisuals.asset";
        const string PrefabPath = "Assets/03prefab/Gameplay/Mechanics/GateLock.prefab";
        const string UnlockFxPath = "Assets/03prefab/Gameplay/Mechanics/GateLockUnlockFx.prefab";

        [Test]
        public void PrefabAndVisuals_HaveAllRequiredPartsWired()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            Assert.IsNotNull(visuals, "Thiếu HoleOutVisuals");
            Assert.IsNotNull(visuals.gateLock, "Thiếu cấu hình gateLock");
            Assert.IsNotNull(visuals.gateLock.prefab, "Chưa gắn prefab GateLock vào HoleOutVisuals");
            Assert.AreEqual(PrefabPath, AssetDatabase.GetAssetPath(visuals.gateLock.prefab));

            Assert.IsNotNull(visuals.gateLock.unlockEffect, "Chưa gắn unlockEffect vào HoleOutVisuals");
            Assert.AreEqual(UnlockFxPath, AssetDatabase.GetAssetPath(visuals.gateLock.unlockEffect));

            var fxSystems = visuals.gateLock.unlockEffect.GetComponentsInChildren<ParticleSystem>(true);
            Assert.GreaterOrEqual(fxSystems.Length, 3, "Hiệu ứng vỡ băng cần có mảnh băng, bụi tuyết và sương lạnh");
            foreach (var ps in fxSystems)
            {
                var r = ps.GetComponent<ParticleSystemRenderer>();
                Assert.IsNotNull(r.sharedMaterial, "Particle " + ps.name + " thiếu material");
                Assert.AreEqual("Universal Render Pipeline/Particles/Unlit", r.sharedMaterial.shader.name);
            }

            var root = visuals.gateLock.prefab.gameObject;
            var doorMr = root.transform.Find("Door")?.GetComponent<MeshRenderer>();
            Assert.IsNotNull(doorMr, "Thiếu Door MeshRenderer");
            Assert.IsNotNull(doorMr.sharedMaterial, "Door thiếu material");
            Assert.AreEqual("HoleOut/Gate Lock Door", doorMr.sharedMaterial.shader.name);

            var countMr = root.transform.Find("Label/Count")?.GetComponent<MeshRenderer>();
            Assert.IsNotNull(countMr, "Thiếu Count MeshRenderer");
            Assert.IsNotNull(countMr.sharedMaterial, "Count thiếu material font");
            Assert.AreEqual("4", visuals.gateLock.prefab.CountText);

            var ambient = root.transform.Find("AmbientFrost")?.GetComponent<ParticleSystem>();
            var tick = root.transform.Find("TickFrost")?.GetComponent<ParticleSystem>();
            Assert.IsNotNull(ambient, "Thiếu AmbientFrost");
            Assert.IsNotNull(tick, "Thiếu TickFrost");
        }

        [Test]
        public void Show_ScalesIceDoorAndFrostZonesAcrossLengthsAndSides()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            var settings = visuals.gateLock;
            var instance = Object.Instantiate(settings.prefab);
            try
            {
                var doorFilter = instance.transform.Find("Door").GetComponent<MeshFilter>();
                var ambient = instance.transform.Find("AmbientFrost").GetComponent<ParticleSystem>();

                instance.Show(3, 1, GateSide.Top, Vector3.zero, Color.cyan, settings);
                float len1 = doorFilter.sharedMesh.bounds.size.x;
                float frost1 = ambient.shape.scale.x;
                Assert.AreEqual(0f, instance.transform.localEulerAngles.y, 0.1f);
                Assert.AreEqual("3", instance.CountText);

                instance.Show(12, 3, GateSide.Left, Vector3.zero, Color.red, settings);
                float len3 = doorFilter.sharedMesh.bounds.size.x;
                float frost3 = ambient.shape.scale.x;
                Assert.AreEqual(90f, instance.transform.localEulerAngles.y, 0.1f);
                Assert.Greater(len3, len1 + 2f * BoardSpace.BoardCell - 0.1f, "Khối băng dài 3 ô phải rộng hơn 1 ô đúng ~2 ô");
                Assert.Greater(frost3, frost1 + 2f * BoardSpace.BoardCell - 0.1f, "Vùng hạt tuyết phải dài theo khối băng");
                Assert.AreEqual("12", instance.CountText);
            }
            finally
            {
                Object.DestroyImmediate(instance.gameObject);
            }
        }

        [Test]
        public void TickAndOpen_ProgressesCrackAndShattersDoor()
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            var settings = visuals.gateLock;
            var instance = Object.Instantiate(settings.prefab);
            try
            {
                instance.Show(3, 2, GateSide.Bottom, Vector3.zero, Color.green, settings);
                var doorMr = instance.transform.Find("Door").GetComponent<MeshRenderer>();
                var door = instance.transform.Find("Door");
                var props = new MaterialPropertyBlock();

                instance.TickAt(2, 5f);
                instance.EvaluateAt(5f + settings.tickDuration * 0.25f, Quaternion.identity, destroyOnFinish: false);
                doorMr.GetPropertyBlock(props);
                Assert.AreEqual("2", instance.CountText);
                Assert.Greater(props.GetFloat("_Crack"), 0.05f, "Giảm nấc phải làm hiện vết nứt trên băng");
                Assert.Greater(door.localScale.y, 1.0f, "Khối băng phải nảy phồng nhẹ khi bị nứt");

                instance.OpenAt(10f);
                instance.EvaluateAt(10f + settings.unlockDuration * 0.72f, Quaternion.identity, destroyOnFinish: false);
                doorMr.GetPropertyBlock(props);
                Assert.GreaterOrEqual(props.GetFloat("_Crack"), 0.95f, "Lúc vỡ băng mức nứt phải đạt tối đa");
                Assert.Less(door.localScale.y, 0.85f, "Khối băng phải thu tan nhanh sau khi chớp vỡ");
            }
            finally
            {
                Object.DestroyImmediate(instance.gameObject);
            }
        }
    }
}
