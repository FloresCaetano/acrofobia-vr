using UnityEngine;
using UnityEngine.Rendering;

namespace Acrofobia.Editor.Build
{
    /// <summary>Creates URP materials with the keywords and render states the shader GUI would normally set.</summary>
    public static class MaterialUtility
    {
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int BumpMap = Shader.PropertyToID("_BumpMap");
        private static readonly int BumpScale = Shader.PropertyToID("_BumpScale");
        private static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        private static readonly int Metallic = Shader.PropertyToID("_Metallic");

        public static Shader LitShader => Find("Universal Render Pipeline/Lit");

        public static Material Lit(string path, Color color, float smoothness, Texture2D albedo = null, Texture2D normal = null,
            float normalScale = 1f, Vector2? tiling = null)
        {
            var material = AssetUtility.LoadOrCreateMaterial(path, LitShader);
            material.SetColor(BaseColor, color);
            material.SetFloat(Smoothness, smoothness);
            material.SetFloat(Metallic, 0f);
            material.SetTexture(BaseMap, albedo);
            material.SetTextureScale(BaseMap, tiling ?? Vector2.one);
            material.SetTexture(BumpMap, normal);
            material.SetFloat(BumpScale, normalScale);
            SetKeyword(material, "_NORMALMAP", normal != null);
            material.enableInstancing = true;
            return material;
        }

        /// <summary>Double-sided, alpha-tested Lit material for leaf and needle cards.</summary>
        public static Material Foliage(string path, Color color, Texture2D albedo, float smoothness)
        {
            var material = Lit(path, color, smoothness, albedo);
            material.SetFloat("_Surface", 0f);
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.EnableKeyword("_ALPHATEST_ON");
            // With MSAA on, alpha to coverage smooths the cut edges of the leaves.
            material.SetFloat("_AlphaToMask", 1f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = (int)RenderQueue.AlphaTest;
            return material;
        }

        /// <summary>Material for the custom water shader (Assets/Shaders/Water.shader).</summary>
        public static Material Water(string path, WaterLook look, Texture2D normal, Texture2D foam)
        {
            var material = AssetUtility.LoadOrCreateMaterial(path, Find("Acrofobia/Water"));
            material.SetTexture("_NormalMap", normal);
            material.SetFloat("_NormalStrength", look.NormalStrength);
            material.SetFloat("_NormalTiling", look.NormalTiling);
            material.SetVector("_FlowVelocity", new Vector4(look.Flow.x, look.Flow.y, 0f, 0f));
            material.SetFloat("_DistanceFlatten", look.DistanceFlatten);
            material.SetColor("_ScatterColor", look.Scatter);
            material.SetVector("_Absorption", look.Absorption);
            material.SetFloat("_Turbidity", look.Turbidity);
            material.SetFloat("_RefractionStrength", look.Refraction);
            material.SetFloat("_Smoothness", look.Smoothness);
            material.SetFloat("_ReflectionStrength", 1f);
            material.SetFloat("_SSRMaxDistance", look.ReflectionDistance);
            material.SetFloat("_SunSpecular", look.SunSpecular);
            material.SetTexture("_FoamMap", foam);
            material.SetFloat("_FoamTiling", look.FoamTiling);
            material.SetColor("_FoamColor", new Color(0.9f, 0.93f, 0.92f));
            material.SetFloat("_ShoreFoamDepth", look.ShoreFoamDepth);
            material.SetFloat("_FlowFoam", look.FlowFoam);
            material.SetFloat("_CausticsStrength", look.Caustics);
            material.SetFloat("_CausticsScale", look.CausticsScale);
            material.SetFloat("_EdgeFade", look.EdgeFade);
            return material;
        }

        public static Material TransparentParticle(string path, Texture2D texture, Color color)
        {
            var material = AssetUtility.LoadOrCreateMaterial(path, Find("Universal Render Pipeline/Particles/Unlit"));
            material.SetTexture(BaseMap, texture);
            material.SetColor(BaseColor, color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        public static Material Skybox(string path, Cubemap cubemap, float exposure, float rotation, Color tint)
        {
            var material = AssetUtility.LoadOrCreateMaterial(path, Find("Skybox/Cubemap"));
            material.SetTexture("_Tex", cubemap);
            material.SetFloat("_Exposure", exposure);
            material.SetFloat("_Rotation", rotation);
            material.SetColor("_Tint", tint);
            return material;
        }

        public static Material Terrain(string path)
        {
            var material = AssetUtility.LoadOrCreateMaterial(path, Find("Universal Render Pipeline/Terrain/Lit"));
            material.EnableKeyword("_NORMALMAP");
            return material;
        }

        /// <summary>Terrain material that projects its layers in world space (Assets/Shaders/TerrainTriplanar.shader).</summary>
        public static Material TriplanarTerrain(string path, float terrainSize)
        {
            var material = AssetUtility.LoadOrCreateMaterial(path, Find("Acrofobia/TerrainTriplanar"));
            material.EnableKeyword("_NORMALMAP");
            // Normals are read per pixel from the terrain's normal texture, which keeps the cliff edges sharp.
            material.SetFloat("_EnableInstancedPerPixelNormal", 1f);
            material.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            material.SetFloat("_TriplanarTerrainSize", terrainSize);
            material.SetFloat("_TriplanarSharpness", 6f);
            material.SetFloat("_MacroVariation", 0.4f);
            return material;
        }

        public static Shader Find(string name)
        {
            var shader = Shader.Find(name);
            if (shader == null) throw new System.InvalidOperationException($"Shader not found: {name}");
            return shader;
        }

        private static void SetKeyword(Material material, string keyword, bool enabled)
        {
            if (enabled) material.EnableKeyword(keyword);
            else material.DisableKeyword(keyword);
        }
    }

    /// <summary>Tunable look of a body of water. Lengths are in meters, velocities in meters per second.</summary>
    public sealed class WaterLook
    {
        public float NormalStrength = 1f;
        public float NormalTiling = 0.2f;
        public Vector2 Flow = Vector2.zero;
        public float DistanceFlatten = 250f;
        public Color Scatter = new(0.03f, 0.12f, 0.11f);
        public Vector4 Absorption = new(0.45f, 0.1f, 0.08f, 0f);
        public float Turbidity = 0.35f;
        public float Refraction = 0.04f;
        public float Smoothness = 0.96f;
        public float ReflectionDistance = 120f;
        public float SunSpecular = 6f;
        public float FoamTiling = 0.12f;
        public float ShoreFoamDepth = 0.3f;
        public float FlowFoam;
        public float Caustics = 1f;
        public float CausticsScale = 0.9f;
        public float EdgeFade = 0.12f;
    }
}
