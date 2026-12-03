using System;
using System.Linq;
using Acrofobia.Core;
using Acrofobia.Editor.Build.Canyon;
using Acrofobia.Editor.Build.Meadow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Acrofobia.Editor.Build
{
    /// <summary>
    /// Single entry point that regenerates every scene, asset and setting of the project.
    /// Running it twice produces the same result.
    /// </summary>
    public static class ProjectBuilder
    {
        public const string ScenesFolder = "Assets/Scenes";

        [MenuItem("Acrofobia/Construir escenas", priority = 0)]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
            EditorSceneManager.OpenScene(ScenePath(SceneNames.Boot));
        }

        /// <summary>Entry point for <c>-executeMethod Acrofobia.Editor.Build.ProjectBuilder.BuildBatch</c>.</summary>
        public static void BuildBatch()
        {
            try
            {
                BuildAll();
                Debug.Log("[ProjectBuilder] Build completed successfully.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildAll()
        {
            AssetUtility.EnsureFolder(ScenesFolder);
            ProjectSettingsConfigurator.Apply();

            // Asset libraries are resolved inside each scene build: opening a scene unloads unused
            // assets, which would leave references obtained earlier pointing to destroyed objects.
            BuildScene(SceneNames.Boot, () => BootSceneBuilder.Build(DataAssets.Build(), UiAssets.Build()));
            BuildScene(SceneNames.Neutral, () => NeutralSceneBuilder.Build(ArtLibrary.Build()));
            BuildScene(SceneNames.Acrophobia, () => AcrophobiaSceneBuilder.Build(ArtLibrary.Build(), DataAssets.Build()));

            RegisterBuildScenes();
            AssetDatabase.SaveAssets();
        }

        public static string ScenePath(string sceneName) => $"{ScenesFolder}/{sceneName}.unity";

        private static void BuildScene(string sceneName, Action populate)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            populate();
            EditorSceneManager.SaveScene(scene, ScenePath(sceneName));
        }

        private static void RegisterBuildScenes()
        {
            EditorBuildSettings.scenes = SceneNames.All
                .Select(name => new EditorBuildSettingsScene(ScenePath(name), true))
                .ToArray();
        }
    }
}
