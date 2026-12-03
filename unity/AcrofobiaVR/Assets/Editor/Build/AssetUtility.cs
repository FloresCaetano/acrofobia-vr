using System.IO;
using UnityEditor;
using UnityEngine;

namespace Acrofobia.Editor.Build
{
    /// <summary>
    /// Helpers that make asset generation idempotent: assets are loaded and updated in place
    /// when they already exist, so GUIDs (and every reference to them) survive a rebuild.
    /// </summary>
    public static class AssetUtility
    {
        public static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;

            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(assetPath));
        }

        public static T LoadOrCreate<T>(string assetPath) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset != null) return asset;

            EnsureFolder(Path.GetDirectoryName(assetPath)?.Replace('\\', '/'));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, assetPath);
            return asset;
        }

        /// <summary>Creates the asset, or copies the new content over the existing one keeping its GUID.</summary>
        public static T CreateOrReplace<T>(T freshAsset, string assetPath) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing == null)
            {
                EnsureFolder(Path.GetDirectoryName(assetPath)?.Replace('\\', '/'));
                AssetDatabase.CreateAsset(freshAsset, assetPath);
                return freshAsset;
            }

            EditorUtility.CopySerialized(freshAsset, existing);
            existing.name = Path.GetFileNameWithoutExtension(assetPath);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(freshAsset);
            return existing;
        }

        public static Material LoadOrCreateMaterial(string assetPath, Shader shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (material == null)
            {
                EnsureFolder(Path.GetDirectoryName(assetPath)?.Replace('\\', '/'));
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, assetPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Assigns a private [SerializeField] on a component, the same way the Inspector would.</summary>
        public static void SetField(Object target, string fieldName, Object value)
        {
            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                throw new System.ArgumentException($"Field '{fieldName}' not found on {target.GetType().Name}");
            }

            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Assigns a private serialized array of object references.</summary>
        public static void SetArray(Object target, string fieldName, params Object[] values)
        {
            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(fieldName);
            if (property == null || !property.isArray)
            {
                throw new System.ArgumentException($"Array field '{fieldName}' not found on {target.GetType().Name}");
            }

            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
