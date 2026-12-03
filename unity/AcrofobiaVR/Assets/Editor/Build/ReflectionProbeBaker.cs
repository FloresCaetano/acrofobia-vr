using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Acrofobia.Editor.Build
{
    /// <summary>
    /// Bakes a reflection probe into a cubemap asset and assigns it as the probe's custom texture.
    /// Water reflects what its own ray march cannot find on screen (canyon walls behind the camera,
    /// trees outside the view) from these cubemaps instead of from the bare sky.
    /// </summary>
    public static class ReflectionProbeBaker
    {
        public static ReflectionProbe Bake(string name, Transform parent, Vector3 localPosition, Vector3 size,
            string cubemapPath, params Renderer[] hiddenWhileBaking)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;

            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Baked;
            probe.size = size;
            probe.center = Vector3.zero;
            probe.boxProjection = false;
            probe.resolution = 256;
            probe.hdr = true;
            probe.importance = 1;
            probe.blendDistance = 4f;
            probe.nearClipPlane = 0.3f;
            probe.farClipPlane = 2500f;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;

            // The water shader reads the camera's opaque texture, which a probe capture does not have.
            foreach (var renderer in hiddenWhileBaking) renderer.enabled = false;
            try
            {
                AssetUtility.EnsureFolder(System.IO.Path.GetDirectoryName(cubemapPath)?.Replace('\\', '/'));
                if (!Lightmapping.BakeReflectionProbe(probe, cubemapPath))
                {
                    throw new System.InvalidOperationException($"Could not bake reflection probe '{name}'.");
                }
            }
            finally
            {
                foreach (var renderer in hiddenWhileBaking) renderer.enabled = true;
            }

            AssetDatabase.ImportAsset(cubemapPath, ImportAssetOptions.ForceSynchronousImport);
            var cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(cubemapPath);
            if (cubemap == null) throw new System.InvalidOperationException($"Baked cubemap not found at {cubemapPath}.");

            // A custom texture is stored in the scene itself, so no lighting data asset is needed.
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = cubemap;
            return probe;
        }
    }
}
