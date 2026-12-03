using UnityEngine;
using UnityEngine.Rendering;

namespace Acrofobia.Editor.Build
{
    /// <summary>Small helpers to assemble GameObject hierarchies from code.</summary>
    public static class SceneBuilderUtility
    {
        public static GameObject Create(string name, Transform parent = null, Vector3? localPosition = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            if (localPosition.HasValue) go.transform.localPosition = localPosition.Value;
            return go;
        }

        public static T Create<T>(string name, Transform parent = null) where T : Component
        {
            return Create(name, parent).AddComponent<T>();
        }

        public static MeshRenderer CreateMesh(string name, Transform parent, Mesh mesh, Material material,
            ShadowCastingMode shadows = ShadowCastingMode.On)
        {
            var go = Create(name, parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            return renderer;
        }
    }
}
