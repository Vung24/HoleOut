using UnityEngine;
using UnityEngine.Rendering;

namespace HoleOut.Runtime
{
    sealed class HomeGardenExpression
    {
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        readonly SpriteRenderer _face;
        readonly Transform _left, _right;
        readonly Renderer[] _arms = new Renderer[4];
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();

        public HomeGardenExpression(Transform parent, Mesh roundMesh, Sprite sprite, Material body)
        {
            var face = new GameObject("Alarm Face", typeof(SpriteRenderer));
            face.transform.SetParent(parent, false);
            face.transform.localPosition = new Vector3(0, 0.62f, 0.457f);
            face.transform.localScale = Vector3.one * 0.66f;
            _face = face.GetComponent<SpriteRenderer>();
            _face.sprite = sprite;
            _face.sortingOrder = 2;
            _left = CreateArm(parent, roundMesh, body, -1, 0);
            _right = CreateArm(parent, roundMesh, body, 1, 2);
            Show(0, 0);
        }

        Transform CreateArm(Transform parent, Mesh mesh, Material material, float side, int index)
        {
            var pivot = new GameObject("Arm").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = new Vector3(side * 0.346f, 0.45f, 0.085f);
            _arms[index] = AddPart(pivot, mesh, material, new Vector3(side * 0.15f, 0, 0),
                new Vector3(0.39f, 0.128f, 0.125f));
            _arms[index + 1] = AddPart(pivot, mesh, material, new Vector3(side * 0.324f, 0, 0.006f),
                new Vector3(0.17f, 0.17f, 0.142f));
            return pivot;
        }

        static Renderer AddPart(Transform parent, Mesh mesh, Material material, Vector3 position, Vector3 scale)
        {
            var part = new GameObject("Rounded Arm Part", typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }

        public void Show(float weight, float opacity)
        {
            float visible = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.08f, 0.66f, weight)) * opacity;
            bool show = visible > 0.001f;
            if (_left.gameObject.activeSelf != show)
            {
                _left.gameObject.SetActive(show);
                _right.gameObject.SetActive(show);
                _face.enabled = show;
            }
            if (!_face.enabled) return;
            _face.color = new Color(1, 1, 1, visible);
            _left.localRotation = Quaternion.Euler(-9, -8, -Mathf.Lerp(-46, 64, weight));
            _right.localRotation = Quaternion.Euler(-12, 12, Mathf.Lerp(-46, 71, weight));
            _properties.SetFloat(OpacityId, visible);
            foreach (var arm in _arms) arm.SetPropertyBlock(_properties);
        }
    }
}
