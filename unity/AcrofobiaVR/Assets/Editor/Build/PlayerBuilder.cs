using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Acrofobia.Editor.Build
{
    /// <summary>Windows player build into builds/Windows at the repository root.</summary>
    public static class PlayerBuilder
    {
        private static string OutputPath => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../builds/Windows/AcrofobiaVR.exe"));

        [MenuItem("Acrofobia/Build de Windows", priority = 40)]
        public static void BuildWindowsFromMenu() => BuildWindows();

        /// <summary>Entry point for <c>-executeMethod Acrofobia.Editor.Build.PlayerBuilder.BuildWindowsBatch</c>.</summary>
        public static void BuildWindowsBatch()
        {
            try
            {
                if (!BuildWindows()) EditorApplication.Exit(1);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static bool BuildWindows()
        {
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            Debug.Log($"[PlayerBuilder] {summary.result}: {summary.outputPath} ({summary.totalSize / (1024 * 1024)} MB, {summary.totalErrors} errors)");
            return summary.result == BuildResult.Succeeded;
        }
    }
}
