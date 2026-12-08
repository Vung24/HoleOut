using UnityEngine;
using UnityEngine.Rendering;

namespace HoleOut.Runtime
{
    [ExecuteAlways, DefaultExecutionOrder(100)]
    public sealed class GameplayBackdrop : MonoBehaviour
    {
        [SerializeField] Camera viewCamera;
        [SerializeField] MeshRenderer surface;
        [SerializeField] VisualsSO visuals;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int CenterColorId = Shader.PropertyToID("_CenterColor");
        static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        static readonly int GradientId = Shader.PropertyToID("_Gradient");
        static readonly int GlowTexId = Shader.PropertyToID("_GlowTex");
        static readonly int GlowParamsId = Shader.PropertyToID("_GlowParams");
        static readonly int EdgeFadeTexId = Shader.PropertyToID("_EdgeFadeTex");
        static readonly int EdgeFadeParamsId = Shader.PropertyToID("_EdgeFadeParams");
        const float Overscan = 1.02f;
        MaterialPropertyBlock _properties;
        VisualsSO _activeVisuals;

        public void Apply(VisualsSO value)
        {
            _activeVisuals = value;
            Refresh(viewCamera);
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            Refresh(viewCamera);
        }

        void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;

        void LateUpdate() => Refresh(viewCamera);

        void OnBeginCameraRendering(ScriptableRenderContext _, Camera cam)
        {
            if (cam == viewCamera) Refresh(cam);
        }

        void Refresh(Camera cam)
        {
            var settings = _activeVisuals ? _activeVisuals : visuals;
            if (!cam || !surface || !settings) return;

            // Quad riêng nằm gần mặt phẳng xa; không thay đổi camera hay bố cục gameplay.
            float distance = Mathf.Lerp(cam.nearClipPlane, cam.farClipPlane, 0.95f);
            float height = cam.orthographic ? 2f * cam.orthographicSize
                : 2f * distance * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f);
            float aspect = cam.pixelHeight > 0 ? (float)cam.pixelWidth / cam.pixelHeight : cam.aspect;
            var quad = surface.transform;
            quad.SetPositionAndRotation(cam.transform.position + cam.transform.forward * distance,
                cam.transform.rotation);
            quad.localScale = new Vector3(height * aspect, height, 1f) * Overscan;

            if (_properties == null) _properties = new MaterialPropertyBlock();
            _properties.Clear();
            _properties.SetColor(BaseColorId, settings.backgroundColor);
            _properties.SetColor(CenterColorId, settings.backgroundCenterColor);
            _properties.SetColor(EdgeColorId, settings.backgroundEdgeColor);
            _properties.SetVector(GradientId, new Vector4(settings.backgroundCenter.x, settings.backgroundCenter.y,
                Mathf.Max(0.01f, settings.backgroundRadius), Mathf.Max(0.1f, settings.backgroundFalloff)));

            bool hasGlow = settings.backgroundGlowTexture != null;
            if (hasGlow) _properties.SetTexture(GlowTexId, settings.backgroundGlowTexture);
            _properties.SetVector(GlowParamsId, new Vector4(
                Mathf.Max(0.01f, settings.backgroundGlowScale.x),
                Mathf.Max(0.01f, settings.backgroundGlowScale.y),
                Mathf.Max(0f, settings.backgroundGlowStrength),
                hasGlow ? 1f : 0f));

            bool hasEdgeFade = settings.backgroundEdgeFadeTexture != null;
            if (hasEdgeFade) _properties.SetTexture(EdgeFadeTexId, settings.backgroundEdgeFadeTexture);
            _properties.SetVector(EdgeFadeParamsId, new Vector4(
                Mathf.Clamp01(settings.backgroundTopFadeHeight),
                Mathf.Clamp01(settings.backgroundBottomFadeHeight),
                Mathf.Max(0f, settings.backgroundEdgeFadeStrength),
                hasEdgeFade ? 1f : 0f));

            surface.SetPropertyBlock(_properties);
        }
    }
}
