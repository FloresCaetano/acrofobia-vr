using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Acrofobia.Editor.Build
{
    /// <summary>Player, quality and URP settings the project depends on.</summary>
    public static class ProjectSettingsConfigurator
    {
        public static void Apply()
        {
            PlayerSettings.companyName = "ESPE";
            PlayerSettings.productName = "Acrofobia VR";
            PlayerSettings.bundleVersion = "0.4.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            // The network client must keep working while the therapist focuses another window.
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.visibleInBackground = true;

            ConfigurePipelineAsset(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>($"{BuildPaths.Settings}/PC_RPAsset.asset"));
            ConfigureAmbientOcclusion(AssetDatabase.LoadAssetAtPath<UniversalRendererData>($"{BuildPaths.Settings}/PC_Renderer.asset"));
            QualitySettings.lodBias = 2f;
        }

        private static void ConfigurePipelineAsset(UniversalRenderPipelineAsset asset)
        {
            if (asset == null) throw new System.InvalidOperationException("PC_RPAsset not found in Assets/Settings.");

            asset.shadowDistance = 260f;
            asset.shadowCascadeCount = 4;
            asset.cascade4Split = new Vector3(0.04f, 0.13f, 0.35f);
            asset.msaaSampleCount = 4;
            asset.supportsHDR = true;
            asset.mainLightShadowmapResolution = 4096;

            // The water refracts the opaque texture: at half resolution the shoreline would look blurred.
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_OpaqueDownsampling").intValue = (int)Downsampling.None;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        /// <summary>Contact shadows under trees, rocks and planks. The settings are private, so they are set by name.</summary>
        private static void ConfigureAmbientOcclusion(UniversalRendererData renderer)
        {
            if (renderer == null) throw new System.InvalidOperationException("PC_Renderer not found in Assets/Settings.");
            var feature = renderer.rendererFeatures.Find(f => f != null && f.name == "ScreenSpaceAmbientOcclusion");
            if (feature == null) throw new System.InvalidOperationException("PC_Renderer has no ScreenSpaceAmbientOcclusion feature.");

            var serialized = new SerializedObject(feature);
            serialized.FindProperty("m_Settings.Intensity").floatValue = 0.9f;
            serialized.FindProperty("m_Settings.Radius").floatValue = 0.6f;
            serialized.FindProperty("m_Settings.DirectLightingStrength").floatValue = 0.3f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(feature);
        }
    }
}
