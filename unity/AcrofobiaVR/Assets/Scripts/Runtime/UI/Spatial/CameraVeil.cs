using UnityEngine;
using UnityEngine.Rendering;

namespace Acrofobia.UI.Spatial
{
    /// <summary>
    /// A translucent quad just in front of the camera that tints the whole view: the fade to black and
    /// the dimming behind modal windows. It replaces full-screen overlay images, which do not exist in a
    /// headset. Its shader ignores depth, so it covers everything drawn before it by the same camera.
    /// </summary>
    public sealed class CameraVeil : MonoBehaviour
    {
        /// <summary>Distance from the eye. The quad is 2 m wide, so it covers about 166° of view.</summary>
        private const float QuadDistance = 0.12f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private Material material;
        [SerializeField] private Color color = new(0.02f, 0.03f, 0.05f, 1f);
        [Tooltip("Draw order among transparent objects of the same camera (UI canvases use 0–100).")]
        [SerializeField] private int sortingOrder;

        private MeshRenderer meshRenderer;
        private Material instance;
        private float alpha;

        public float Alpha
        {
            get => alpha;
            set
            {
                EnsureCreated();
                alpha = Mathf.Clamp01(value);
                instance.SetColor(ColorId, new Color(color.r, color.g, color.b, color.a * alpha));
                meshRenderer.enabled = alpha > 0.001f;
            }
        }

        /// <summary>Setup used by the scene builder, before the scene is saved.</summary>
        public void Configure(Material veilMaterial, Color veilColor, int order)
        {
            material = veilMaterial;
            color = veilColor;
            sortingOrder = order;
        }

        private void Awake() => EnsureCreated();

        private void OnDestroy()
        {
            if (instance != null) Destroy(instance);
        }

        private void EnsureCreated()
        {
            if (meshRenderer != null) return;

            transform.localPosition = new Vector3(0f, 0f, QuadDistance);
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            var mesh = new Mesh { name = "Veil" };
            mesh.SetVertices(new[] { new Vector3(-1f, -1f, 0f), new Vector3(1f, -1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(-1f, 1f, 0f) });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(2f, 2f, 0.1f));
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;

            meshRenderer = gameObject.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            meshRenderer.sortingOrder = sortingOrder;
            instance = new Material(material) { name = $"{material.name} ({name})" };
            meshRenderer.sharedMaterial = instance;
            Alpha = alpha;
        }
    }
}
