using UnityEngine;

namespace HoleOut.Runtime
{
    [ExecuteAlways, DefaultExecutionOrder(100)]
    public sealed class GameplayBackdrop : MonoBehaviour
    {
        [SerializeField] Camera viewCamera;
        [SerializeField] MeshRenderer surface;
        [SerializeField] VisualsSO visuals;

        static readonly int CenterColorId = Shader.PropertyToID("_CenterColor");
        static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        static readonly int GradientId = Shader.PropertyToID("_Gradient");
        MaterialPropertyBlock _properties;
        VisualsSO _activeVisuals;

        public void Apply(VisualsSO value)
        {
            _activeVisuals = value;
            Refresh();
        }

        void OnEnable() => Refresh();
        void LateUpdate() => Refresh();

        void Refresh()
        {
            var settings = _activeVisuals ? _activeVisuals : visuals;
            if (!viewCamera || !surface || !settings) return;

            // Quad riêng nằm gần mặt phẳng xa; không thay đổi camera hay bố cục gameplay.
            float distance = Mathf.Lerp(viewCamera.nearClipPlane, viewCamera.farClipPlane, 0.95f);
            float height = viewCamera.orthographic ? 2f * viewCamera.orthographicSize
                : 2f * distance * Mathf.Tan(viewCamera.fieldOfView * Mathf.Deg2Rad * 0.5f);
            var quad = surface.transform;
            quad.SetPositionAndRotation(viewCamera.transform.position + viewCamera.transform.forward * distance,
                viewCamera.transform.rotation);
            quad.localScale = new Vector3(height * viewCamera.aspect, height, 1f);

            if (_properties == null) _properties = new MaterialPropertyBlock();
            _properties.SetColor(CenterColorId, settings.backgroundCenterColor);
            _properties.SetColor(EdgeColorId, settings.backgroundEdgeColor);
            _properties.SetVector(GradientId, new Vector4(settings.backgroundCenter.x, settings.backgroundCenter.y,
                Mathf.Max(0.01f, settings.backgroundRadius), Mathf.Max(0.1f, settings.backgroundFalloff)));
            surface.SetPropertyBlock(_properties);
        }
    }
}
