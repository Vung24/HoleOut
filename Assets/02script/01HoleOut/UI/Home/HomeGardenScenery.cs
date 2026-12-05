using System;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HoleOut.Runtime
{
    sealed class HomeGardenScenery : IDisposable
    {
        [Serializable]
        public sealed class Settings
        {
            public RawImage backdrop;
            public Texture2D artwork;
            public Shader artworkShader, depthShader;
            public Mesh sphere;
            public Vector4 mouthUv = new Vector4(0.4964f, 0.4932f, 0.1322f, 0.0473f);
        }

        static readonly int MouthId = Shader.PropertyToID("_Mouth");
        static readonly int MouthScaleId = Shader.PropertyToID("_MouthScale");
        static readonly int OpeningId = Shader.PropertyToID("_Opening");
        static readonly int UvRectId = Shader.PropertyToID("_ArtworkUv");
        const float BackdropDistance = 30;

        readonly Settings _settings;
        readonly Material _art, _depth;
        readonly Mesh _ground, _backdropMesh;
        readonly Transform _backdrop;
        readonly float _baseRadius;

        public HomeGardenScenery(Settings settings, Transform stage, Camera camera, float baseRadius)
        {
            _settings = settings;
            _baseRadius = baseRadius;
            _art = new Material(settings.artworkShader);
            _art.mainTexture = settings.artwork;
            _art.SetVector(MouthId, settings.mouthUv);
            settings.backdrop.texture = settings.artwork;
            _backdropMesh = new Mesh
            {
                name = "Garden Artwork",
                vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f),
                    new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.right, Vector2.one },
                triangles = new[] { 0, 1, 2, 2, 1, 3 }
            };
            _backdrop = CreateMesh("Garden Artwork", camera.transform, _backdropMesh, _art);
            _backdrop.localPosition = Vector3.forward * BackdropDistance;
            _depth = new Material(settings.depthShader);
            _ground = new Mesh
            {
                name = "Garden Ground",
                vertices = new[] { new Vector3(-5, 0, -5), new Vector3(-5, 0, 5),
                    new Vector3(5, 0, -5), new Vector3(5, 0, 5) },
                triangles = new[] { 0, 1, 2, 2, 1, 3 }
            };
            CreateMesh("Garden Ground", stage, _ground, _depth);
        }

        static Transform CreateMesh(string name, Transform parent, Mesh mesh, Material material)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part.transform;
        }

        public void Layout(Camera camera, float aspect, float mouthHeight)
        {
            float artAspect = (float)_settings.artwork.width / _settings.artwork.height;
            float imageHeight = artAspect / aspect;
            float bottom = _settings.mouthUv.y - mouthHeight * imageHeight;
            _art.SetVector(UvRectId, new Vector4(0, bottom, 1, imageHeight));
            _settings.backdrop.uvRect = new Rect(0, bottom, 1, imageHeight);
            float height = 2 * BackdropDistance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2);
            _backdrop.localScale = new Vector3(height * aspect, height, 1) * 1.002f;
        }

        public float ViewWidth => _baseRadius / _settings.mouthUv.z;
        public float MouthCenterX => _settings.mouthUv.x;

        public void SetOpening(float radius)
        {
            _art.SetFloat(MouthScaleId, radius / _baseRadius);
            _depth.SetFloat(OpeningId, radius);
        }

        public void Dispose()
        {
            Object.Destroy(_art);
            Object.Destroy(_depth);
            Object.Destroy(_ground);
            Object.Destroy(_backdropMesh);
        }
    }
}
