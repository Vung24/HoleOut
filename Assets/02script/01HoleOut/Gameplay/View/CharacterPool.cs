using System.Collections.Generic;
using UnityEngine;

namespace HoleOut.Runtime
{
    /// <summary>
    /// Pool nhân vật dùng chung cho tranh và đường chạy:
    /// - nhân vật có xương (đứng, chạy, nhảy) lấy từ <see cref="PictureVisuals.AgentPrefab"/>;
    /// - ô ngồi là MeshRenderer nhẹ dựng từ mesh ngồi của prefab (shader toon tương thích SRP Batcher).
    /// </summary>
    public sealed class CharacterPool
    {
        readonly PictureVisuals _visuals;
        readonly Transform _poolRoot;
        readonly SeatedCell _seatedTemplate;
        readonly Stack<AgentRig> _agents = new Stack<AgentRig>();
        readonly Stack<MeshRenderer> _seated = new Stack<MeshRenderer>();
        readonly MaterialPropertyBlock _seatedBlock = new MaterialPropertyBlock();
        static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");

        /// <summary>Bề ngang và chiều cao mesh ngồi ở tỉ lệ 1, dùng để quy đổi theo cỡ ô.</summary>
        public float SeatedFootprint { get; }
        public float SeatedHeight { get; }
        /// <summary>Mesh dùng chung của mọi ô ngồi (để vẽ gộp ô đứng yên bằng instancing).</summary>
        public Mesh SeatedMesh { get; }
        /// <summary>Biến đổi của mesh ngồi so với gốc ô (chân nhân vật), để tính ma trận instancing mà không cần đặt transform.</summary>
        public Matrix4x4 SeatedLocal { get; }
        public Transform PoolRoot => _poolRoot;

        public CharacterPool(Transform root, PictureVisuals visuals)
        {
            _visuals = visuals;
            _poolRoot = new GameObject("AgentPool").transform;
            _poolRoot.SetParent(root, false);

            // Mẫu khối ngồi: gốc tại chân nhân vật, con giữ biến đổi cục bộ như trong prefab.
            var src = visuals.AgentPrefab.seated;
            var mesh = visuals.CellMesh ? visuals.CellMesh : src.GetComponent<MeshFilter>().sharedMesh;
            _seatedTemplate = new GameObject("SeatedTemplate").AddComponent<SeatedCell>();
            _seatedTemplate.gameObject.SetActive(false);
            _seatedTemplate.transform.SetParent(root, false);
            var child = new GameObject("Seated", typeof(MeshFilter), typeof(MeshRenderer));
            child.transform.SetParent(_seatedTemplate.transform, false);
            child.transform.localPosition = src.transform.localPosition;
            child.transform.localRotation = src.transform.localRotation;
            child.transform.localScale = src.transform.localScale;
            child.GetComponent<MeshFilter>().sharedMesh = mesh;
            _seatedTemplate.body = child.GetComponent<MeshRenderer>();
            _seatedTemplate.body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SeatedMesh = mesh;
            SeatedLocal = Matrix4x4.TRS(child.transform.localPosition, child.transform.localRotation, child.transform.localScale);
            SeatedFootprint = mesh.bounds.size.x * src.transform.localScale.x;
            SeatedHeight = mesh.bounds.size.z * src.transform.localScale.z;
        }

        /// <summary>
        /// Tạo sẵn nhân vật và ô ngồi lúc nạp màn để lúc chơi chỉ lấy từ pool,
        /// tránh Instantiate nhân vật có xương giữa trận gây khựng khung hình.
        /// </summary>
        public void Prewarm(int agents, int seated)
        {
            for (int i = _agents.Count; i < agents; i++)
            {
                var rig = Object.Instantiate(_visuals.AgentPrefab, _poolRoot);
                rig.Despawn();
                _agents.Push(rig);
            }
            for (int i = _seated.Count; i < seated; i++)
            {
                var cell = Object.Instantiate(_seatedTemplate, _poolRoot);
                cell.gameObject.SetActive(false);
                _seated.Push(cell.body);
            }
        }

        public AgentRig AcquireAgent(string color, Transform parent, float scale)
        {
            var rig = _agents.Count > 0 ? _agents.Pop() : Object.Instantiate(_visuals.AgentPrefab, _poolRoot);
            rig.transform.SetParent(parent, false);
            rig.transform.localScale = Vector3.one * scale;
            rig.Spawn(_visuals.Palette.CharacterMaterial(color));
            return rig;
        }

        public void ReleaseAgent(AgentRig rig)
        {
            if (rig == null) return;
            rig.Despawn();
            rig.transform.SetParent(_poolRoot, false);
            _agents.Push(rig);
        }

        /// <summary>Ô ngồi; gốc biến đổi là <c>transform.parent</c> của renderer trả về.</summary>
        public MeshRenderer AcquireSeated(string color, Transform parent, Vector3 scale)
        {
            var r = _seated.Count > 0 ? _seated.Pop() : Object.Instantiate(_seatedTemplate, _poolRoot).body;
            var root = r.transform.parent;
            root.SetParent(parent, false);
            root.localScale = scale;
            root.localRotation = BoardSpace.FaceCamera;
            // Ô tranh và nhân vật dùng cùng material để giữ màu khi đổi tư thế.
            var mat = _visuals.Palette.CharacterMaterial(color);
            if (r.sharedMaterial != mat) r.sharedMaterial = mat;
            // Material ô tranh riêng không có các thông số toon dưới đây: bỏ property block để
            // hàng trăm ô còn gộp được bằng SRP Batcher (renderer có property block sẽ bị tách lượt vẽ).
            if (!mat || !mat.HasProperty(OutlineWidthId))
            {
                if (r.HasPropertyBlock()) r.SetPropertyBlock(null);
                root.gameObject.SetActive(true);
                return r;
            }
            // Chỉ ghi đè trên renderer này (material dùng chung không đổi):
            // tắt viền (tạo đường đậm nhạt giữa các ô sát nhau), vùng tối cùng màu,
            // bỏ ánh sáng gián tiếp và fresnel để mặt phẳng tranh không bị nhạt màu.
            r.GetPropertyBlock(_seatedBlock);
            _seatedBlock.SetFloat(OutlineWidthId, 0);
            if (mat.HasProperty("_BaseColor")) _seatedBlock.SetColor("_SColor", mat.GetColor("_BaseColor"));
            _seatedBlock.SetFloat("_IndirectIntensity", 0);
            _seatedBlock.SetFloat("_FresnelMin", 0);
            _seatedBlock.SetFloat("_FresnelMax", 0);
            r.SetPropertyBlock(_seatedBlock);
            root.gameObject.SetActive(true);
            return r;
        }

        public void ReleaseSeated(MeshRenderer r)
        {
            if (r == null) return;
            r.transform.parent.gameObject.SetActive(false);
            r.transform.parent.SetParent(_poolRoot, false);
            _seated.Push(r);
        }
    }
}
