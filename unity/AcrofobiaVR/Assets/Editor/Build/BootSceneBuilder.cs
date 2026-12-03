using Acrofobia.Controls;
using Acrofobia.Core;
using Acrofobia.Network;
using Acrofobia.Player;
using Acrofobia.Stimuli;
using Acrofobia.Suds;
using Acrofobia.UI;
using Acrofobia.UI.Spatial;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static Acrofobia.Editor.Build.SceneBuilderUtility;

namespace Acrofobia.Editor.Build
{
    /// <summary>
    /// Assembles the persistent Boot scene: managers, player rig, cameras and the floating windows.
    /// The windows live in world space and are drawn by an overlay camera that only sees the UI layer,
    /// so the canyon walls or the bridge ropes can never cut through them.
    /// </summary>
    public static class BootSceneBuilder
    {
        public static void Build(DataAssets data, UiTheme theme)
        {
            var app = Create("App");
            app.AddComponent<AppRoot>();

            var veilMaterial = VeilMaterial();
            var rig = BuildPlayer(app.transform, veilMaterial, out Camera uiCamera, out CameraVeil fadeVeil, out CameraVeil dimVeil);
            var operatorInput = rig.gameObject.AddComponent<OperatorInput>();

            var managers = Create("Managers", app.transform);
            var stimuli = Create<StimulusController>("Stimulus Controller", managers.transform);
            AssetUtility.SetField(stimuli, "state", data.StimulusState);
            var fade = Create<FadeController>("Fade", app.transform);
            AssetUtility.SetField(fade, "veil", fadeVeil);

            var session = Create<SessionManager>("Session Manager", managers.transform);
            AssetUtility.SetField(session, "playerRig", rig);
            AssetUtility.SetField(session, "fade", fade);
            AssetUtility.SetField(session, "stimuli", stimuli);
            AssetUtility.SetField(session, "levels", data.Levels);

            var windows = Create("Windows", app.transform);
            var focus = windows.AddComponent<ModalFocus>();
            AssetUtility.SetField(focus, "playerRig", rig);
            AssetUtility.SetField(focus, "dimVeil", dimVeil);

            T View<T>(string name) where T : UiView => Window<T>(name, windows.transform, theme, uiCamera);

            var hud = View<HudView>("HUD");
            AssetUtility.SetField(hud, "session", session);

            var input = rig.GetComponent<KeyboardMouseInputSource>();
            var calmShortcut = Create<CalmShortcut>("Calm Shortcut", managers.transform);
            AssetUtility.SetField(calmShortcut, "session", session);
            AssetUtility.SetField(calmShortcut, "inputSource", input);

            // Each window sets its own sorting order, so overlapping windows draw in a fixed order.
            var intro = View<IntroView>("Intro");
            var calm = View<CalmView>("Calm");
            var operatorPanel = View<OperatorPanel>("Operator Panel");
            var pause = View<PauseMenu>("Pause Menu");
            var sudsPanel = View<SudsPanel>("SUDS Panel");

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

        private static PlayerRig BuildPlayer(Transform parent, Material veilMaterial, out Camera uiCameraOut, out CameraVeil fadeVeil,
            out CameraVeil dimVeil)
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

            int uiLayer = LayerMask.NameToLayer("UI");
            camera.cullingMask = ~(1 << uiLayer);

            var cameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraData.antialiasingQuality = AntialiasingQuality.High;

            // Overlay camera for the windows: same eye, only the UI layer, depth cleared first.
            var uiCameraObject = Create("UI Camera", cameraObject.transform);
            var uiCamera = uiCameraObject.AddComponent<Camera>();
            uiCamera.fieldOfView = camera.fieldOfView;
            uiCamera.nearClipPlane = camera.nearClipPlane;
            uiCamera.farClipPlane = 20f;
            uiCamera.cullingMask = 1 << uiLayer;
            var uiCameraData = uiCameraObject.AddComponent<UniversalAdditionalCameraData>();
            uiCameraData.renderType = CameraRenderType.Overlay;
            // Overlay cameras clear depth by default (m_ClearDepth), so the world never occludes a window.
            uiCameraData.renderPostProcessing = false;
            uiCameraData.renderShadows = false;
            cameraData.cameraStack.Add(uiCamera);

            // The dim is drawn by the world camera (under the windows); the fade by the UI camera, over everything.
            dimVeil = Veil("Dim Veil", cameraObject.transform, 0, veilMaterial, new Color(0f, 0f, 0f, 1f), 0);
            fadeVeil = Veil("Fade Veil", cameraObject.transform, uiLayer, veilMaterial, new Color(0.02f, 0.03f, 0.05f, 1f), 1000);

            AssetUtility.SetField(rig, "cameraPivot", pivot.transform);
            uiCameraOut = uiCamera;
            return rig;
        }

        private static CameraVeil Veil(string name, Transform camera, int layer, Material material, Color color, int sortingOrder)
        {
            var veil = Create<CameraVeil>(name, camera);
            veil.gameObject.layer = layer;
            veil.Configure(material, color, sortingOrder);
            return veil;
        }

        private static Material VeilMaterial()
        {
            var material = AssetUtility.LoadOrCreateMaterial($"{BuildPaths.Materials}/Veil.mat", MaterialUtility.Find("Acrofobia/Veil"));
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay;
            return material;
        }

        /// <summary>
        /// A floating window: its own world-space canvas. The UI camera shares the eye of the world camera,
        /// so it serves both as the window's head reference and as the camera that turns the mouse into a ray.
        /// </summary>
        private static T Window<T>(string name, Transform parent, UiTheme theme, Camera eventCamera) where T : UiView
        {
            var rect = UiFactory.Rect(name, parent);
            var canvas = rect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = eventCamera;
            // A controller ray in the headset will add XR's TrackedDeviceGraphicRaycaster next to this one.
            rect.gameObject.AddComponent<GraphicRaycaster>();

            var window = rect.gameObject.AddComponent<FloatingWindow>();
            AssetUtility.SetField(window, "head", eventCamera.transform);

            var view = rect.gameObject.AddComponent<T>();
            AssetUtility.SetField(view, "theme", theme);
            return view;
        }
    }
}
