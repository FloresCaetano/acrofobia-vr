using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Acrofobia.Editor.Build
{
    /// <summary>Description of an environment's light, sky, fog and color grading.</summary>
    public sealed class LightingRecipe
    {
        public Material Skybox;
        public Cubemap Reflection;
        public Vector3 SunEuler;
        public Color SunColor;
        public float SunIntensity;
        public Color AmbientSky, AmbientEquator, AmbientGround;
        public Color FogColor;
        public float FogDensity;
        public float PostExposure, Contrast, Saturation, Temperature, BloomIntensity, Vignette;
    }

    /// <summary>Applies a <see cref="LightingRecipe"/> to the open scene: sun, sky, ambient, reflections, fog and a global volume.</summary>
    public static class EnvironmentLighting
    {
        public static void Apply(LightingRecipe recipe, string volumeProfilePath, Transform parent)
        {
            var sunObject = new GameObject("Sun");
            sunObject.transform.SetParent(parent, false);
            sunObject.transform.rotation = Quaternion.Euler(recipe.SunEuler);
            var sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = recipe.SunColor;
            sun.intensity = recipe.SunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;
            sun.shadowBias = 0.05f;
            sun.shadowNormalBias = 0.4f;
            var sunData = sunObject.AddComponent<UniversalAdditionalLightData>();
            sunData.softShadowQuality = SoftShadowQuality.High;

            RenderSettings.sun = sun;
            RenderSettings.skybox = recipe.Skybox;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = recipe.AmbientSky;
            RenderSettings.ambientEquatorColor = recipe.AmbientEquator;
            RenderSettings.ambientGroundColor = recipe.AmbientGround;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = recipe.Reflection;
            RenderSettings.reflectionIntensity = 0.85f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = recipe.FogColor;
            RenderSettings.fogDensity = recipe.FogDensity;

            // Nothing is baked: lighting is fully realtime, so no lighting data asset is needed.
            Lightmapping.lightingSettings = LightingSettingsAsset();

            var volumeObject = new GameObject("Global Volume");
            volumeObject.transform.SetParent(parent, false);
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = BuildProfile(volumeProfilePath, recipe);
        }

        private static LightingSettings LightingSettingsAsset()
        {
            const string path = BuildPaths.Rendering + "/RealtimeLighting.lighting";
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (settings == null)
            {
                AssetUtility.EnsureFolder(BuildPaths.Rendering);
                settings = new LightingSettings { name = "RealtimeLighting" };
                AssetDatabase.CreateAsset(settings, path);
            }
            settings.bakedGI = false;
            settings.realtimeGI = false;
            EditorUtility.SetDirty(settings);
            return settings;
        }

        private static VolumeProfile BuildProfile(string path, LightingRecipe recipe)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                AssetUtility.EnsureFolder(System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/'));
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            var tonemapping = Add<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            var bloom = Add<Bloom>(profile);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(recipe.BloomIntensity);
            bloom.scatter.Override(0.65f);
            bloom.highQualityFiltering.Override(true);

            var color = Add<ColorAdjustments>(profile);
            color.postExposure.Override(recipe.PostExposure);
            color.contrast.Override(recipe.Contrast);
            color.saturation.Override(recipe.Saturation);

            var whiteBalance = Add<WhiteBalance>(profile);
            whiteBalance.temperature.Override(recipe.Temperature);

            var vignette = Add<Vignette>(profile);
            vignette.intensity.Override(recipe.Vignette);
            vignette.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>Reuses the existing override when there is one, so rebuilding does not rewrite the asset.</summary>
        private static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T existing)) return existing;

            var component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }
    }
}
