using Acrofobia.Controls;
using Acrofobia.Core;
using Acrofobia.Network;
using Acrofobia.Player;
using Acrofobia.Stimuli;
using Acrofobia.Suds;
using Acrofobia.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static Acrofobia.Editor.Build.SceneBuilderUtility;

namespace Acrofobia.Editor.Build
{
    /// <summary>Assembles the persistent Boot scene: managers, player rig, camera and UI.</summary>
    public static class BootSceneBuilder
    {
        public static void Build(DataAssets data, UiTheme theme)
        {
            var app = Create("App");
            app.AddComponent<AppRoot>();

            var rig = BuildPlayer(app.transform);
            var operatorInput = rig.gameObject.AddComponent<OperatorInput>();

            var managers = Create("Managers", app.transform);
            var stimuli = Create<StimulusController>("Stimulus Controller", managers.transform);
            AssetUtility.SetField(stimuli, "state", data.StimulusState);
            var fade = Create<FadeController>("Fade", app.transform);

            var session = Create<SessionManager>("Session Manager", managers.transform);
            AssetUtility.SetField(session, "playerRig", rig);
            AssetUtility.SetField(session, "fade", fade);
            AssetUtility.SetField(session, "stimuli", stimuli);
            AssetUtility.SetField(session, "levels", data.Levels);

            var canvas = BuildCanvas(app.transform);
            var focus = canvas.gameObject.AddComponent<ModalFocus>();
            AssetUtility.SetField(focus, "playerRig", rig);

            var hud = View<HudView>("HUD", canvas.transform, theme);
            AssetUtility.SetField(hud, "session", session);

            var input = rig.GetComponent<KeyboardMouseInputSource>();
            var calmShortcut = Create<CalmShortcut>("Calm Shortcut", managers.transform);
            AssetUtility.SetField(calmShortcut, "session", session);
            AssetUtility.SetField(calmShortcut, "inputSource", input);

            // Views are created back to front: later siblings draw on top.
            var intro = View<IntroView>("Intro", canvas.transform, theme);
            var calm = View<CalmView>("Calm", canvas.transform, theme);
            var operatorPanel = View<OperatorPanel>("Operator Panel", canvas.transform, theme);
            var pause = View<PauseMenu>("Pause Menu", canvas.transform, theme);
            var sudsPanel = View<SudsPanel>("SUDS Panel", canvas.transform, theme);

            var suds = Create<SudsManager>("SUDS Manager", managers.transform);
            AssetUtility.SetField(suds, "settings", data.Suds);
            AssetUtility.SetField(suds, "session", session);
            AssetUtility.SetField(suds, "stimuli", stimuli);
            AssetUtility.SetField(suds, "focus", focus);
            AssetUtility.SetField(suds, "panel", sudsPanel);

            AssetUtility.SetField(sudsPanel, "focus", focus);
            AssetUtility.SetField(sudsPanel, "settings", data.Suds);
            AssetUtility.SetField(sudsPanel, "inputSource", input);

            AssetUtility.SetField(intro, "session", session);
            AssetUtility.SetField(intro, "suds", suds);
            AssetUtility.SetField(intro, "sudsPanel", sudsPanel);
            AssetUtility.SetField(intro, "focus", focus);
            AssetUtility.SetField(intro, "inputSource", input);

            AssetUtility.SetField(calm, "session", session);
            AssetUtility.SetField(calm, "inputSource", input);

            AssetUtility.SetField(operatorPanel, "session", session);
            AssetUtility.SetField(operatorPanel, "stimuli", stimuli);
            AssetUtility.SetField(operatorPanel, "operatorInput", operatorInput);
            AssetUtility.SetField(operatorPanel, "focus", focus);
            AssetUtility.SetField(operatorPanel, "playerRig", rig);
            AssetUtility.SetField(operatorPanel, "suds", suds);

            var network = Create<NetworkClient>("Network Client", managers.transform);
            AssetUtility.SetField(network, "settings", data.Network);
            var consoleLink = Create<ConsoleLink>("Console Link", managers.transform);
            AssetUtility.SetField(consoleLink, "network", network);
            AssetUtility.SetField(consoleLink, "settings", data.Network);
            AssetUtility.SetField(consoleLink, "session", session);
            AssetUtility.SetField(consoleLink, "stimuli", stimuli);
            AssetUtility.SetField(consoleLink, "suds", suds);
            AssetUtility.SetField(hud, "consoleLink", consoleLink);
            AssetUtility.SetField(operatorPanel, "consoleLink", consoleLink);

            AssetUtility.SetField(pause, "focus", focus);
            AssetUtility.SetField(pause, "sudsPanel", sudsPanel);
            AssetUtility.SetField(pause, "playerRig", rig);
            AssetUtility.SetField(pause, "mouse", input);

            var eventSystem = Create("Event System", app.transform);
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<InputSystemUIInputModule>();
        }

        private static PlayerRig BuildPlayer(Transform parent)
        {
            var player = Create("Player", parent);
            player.AddComponent<KeyboardMouseInputSource>();
            var rig = player.AddComponent<PlayerRig>();

            var pivot = Create("Camera Pivot", player.transform);
            var cameraObject = Create("Main Camera", pivot.transform);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 70f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 2500f;
            cameraObject.AddComponent<AudioListener>();

            var cameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraData.antialiasingQuality = AntialiasingQuality.High;

            AssetUtility.SetField(rig, "cameraPivot", pivot.transform);
            return rig;
        }

        private static Canvas BuildCanvas(Transform parent)
        {
            var go = Create("UI", parent);
            go.layer = LayerMask.NameToLayer("UI");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private static T View<T>(string name, Transform canvas, UiTheme theme) where T : UiView
        {
            var rect = UiFactory.Rect(name, canvas);
            UiFactory.Stretch(rect);
            var view = rect.gameObject.AddComponent<T>();
            AssetUtility.SetField(view, "theme", theme);
            return view;
        }
    }
}
