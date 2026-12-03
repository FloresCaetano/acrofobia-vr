using System.IO;
using Acrofobia.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Acrofobia.Editor.Build
{
    /// <summary>TextMeshPro resources, the project's font assets and the UI theme.</summary>
    public static class UiAssets
    {
        private const string EssentialsPackage = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";
        private const string EssentialsMarker = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        private const string FontsFolder = BuildPaths.Generated + "/Fonts";

        // Prefilled so Spanish text never waits for the dynamic atlas on first display.
        private const string Characters =
            " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
            "¡¿áéíóúüñÁÉÍÓÚÜÑ·–—…«»°ºª•";

        public static UiTheme Build()
        {
            EnsureTextMeshProEssentials();
            var theme = AssetUtility.LoadOrCreate<UiTheme>($"{BuildPaths.Data}/UiTheme.asset");
            theme.regularFont = FontAsset("AtkinsonHyperlegible-Regular");
            theme.boldFont = FontAsset("AtkinsonHyperlegible-Bold");
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
            return theme;
        }

        /// <summary>Imports TMP's settings and shaders once; the font assets need its SDF shader.</summary>
        public static void EnsureTextMeshProEssentials()
        {
            if (File.Exists(EssentialsMarker)) return;
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.ugui/package.json");
            string packageFile = Path.Combine(package.resolvedPath, EssentialsPackage["Packages/com.unity.ugui/".Length..]);
            UnityPackageExtractor.Extract(packageFile, Directory.GetCurrentDirectory());
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (!File.Exists(EssentialsMarker))
            {
                throw new System.InvalidOperationException("TMP Essential Resources could not be imported.");
            }
        }

        private static TMP_FontAsset FontAsset(string fontName)
        {
            string path = $"{FontsFolder}/{fontName} SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null) return existing;

            var font = AssetDatabase.LoadAssetAtPath<Font>($"{BuildPaths.Art}/External/Fonts/{fontName}.ttf");
            var asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
            asset.name = $"{fontName} SDF";

            AssetUtility.EnsureFolder(FontsFolder);
            AssetDatabase.CreateAsset(asset, path);
            asset.atlasTexture.name = $"{fontName} Atlas";
            asset.material.name = $"{fontName} Material";
            AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
            AssetDatabase.AddObjectToAsset(asset.material, asset);

            asset.TryAddCharacters(Characters, out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.Log($"[UiAssets] {fontName} lacks glyphs: {missing}");
            EditorUtility.SetDirty(asset);
            return asset;
        }
    }
}
