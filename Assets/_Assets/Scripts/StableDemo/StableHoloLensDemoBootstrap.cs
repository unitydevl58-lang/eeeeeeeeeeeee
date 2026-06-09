using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using HoloLensApp.Interaction.CSG;

namespace HoloLensApp.StableDemo
{
    [DefaultExecutionOrder(-200)]
    public sealed class StableHoloLensDemoBootstrap : MonoBehaviour
    {
        [SerializeField] private string geometryRootName = "Stable_Geometry_Root";

        private Camera mainCamera;
        private Transform geometryRoot;
        private StableDemoSceneController controller;
        private StableDemoUI ui;
        private StableContextualOperationUI contextualOperationUI;

        public StableDemoSceneController Controller => controller;

        private void Awake()
        {
            Bootstrap();
        }

        private void Update()
        {
#if UNITY_EDITOR
            if (Keyboard.current == null)
                return;

            if (Keyboard.current.mKey.wasPressedThisFrame)
                ui?.Toggle();

            if (Keyboard.current.gKey.wasPressedThisFrame)
                controller?.SelectPreferredForEditorShortcut();
#endif
        }

        private void LateUpdate()
        {
            ui?.PositionCanvases();
            controller?.TickStableRuntime(ui != null && ui.IsMainMenuVisible);
        }

        public void Bootstrap()
        {
            mainCamera = EnsureXROriginAndCamera();
            EnsureXRInteractionManager();
            EnsureEventSystem();
            EnsureHoloLensCompatibilityLayer();
            ICSGProvider provider = EnsureCSGProvider();
            geometryRoot = EnsureGeometryRoot();
            StableDemoEnvironment.Ensure(mainCamera, transform);

            controller = GetComponent<StableDemoSceneController>();
            if (controller == null)
                controller = gameObject.AddComponent<StableDemoSceneController>();

            ui = new StableDemoUI(controller, mainCamera);
            controller.Initialize(mainCamera, geometryRoot, provider, message => ui?.SetStatus(message));
            ui.Build(transform);

            contextualOperationUI = new StableContextualOperationUI(controller, mainCamera);
            contextualOperationUI.Build(transform);
            controller.SetContextualOperationUI(contextualOperationUI);

#if UNITY_EDITOR
            EnsureEditorOnlyDeviceSimulator();
            EnsureEditorDemoInput(mainCamera, controller);
#endif
        }

        private Camera EnsureXROriginAndCamera()
        {
            XROrigin origin = FindAnyObjectByType<XROrigin>();
            Camera camera = ResolveBootstrapCamera();

            if (origin == null)
            {
                GameObject originObject = new GameObject("Stable XR Origin");
                origin = originObject.AddComponent<XROrigin>();
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Unbounded;

                GameObject offsetObject = new GameObject("Camera Offset");
                offsetObject.transform.SetParent(originObject.transform, false);
                origin.CameraFloorOffsetObject = offsetObject;
                origin.Origin = originObject;

                if (camera == null)
                {
                    GameObject cameraObject = new GameObject("Main Camera");
                    cameraObject.tag = "MainCamera";
                    cameraObject.transform.SetParent(offsetObject.transform, false);
                    cameraObject.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                    cameraObject.transform.localRotation = Quaternion.identity;
                    camera = cameraObject.AddComponent<Camera>();
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(0.78f, 0.82f, 0.86f, 1f);
                    camera.nearClipPlane = 0.05f;
                    camera.farClipPlane = 50f;
                    cameraObject.AddComponent<AudioListener>();
                }
                else
                {
                    camera.transform.SetParent(offsetObject.transform, worldPositionStays: true);
                }

                origin.Camera = camera;
            }
            else
            {
                if (camera == null)
                    camera = origin.Camera ?? origin.GetComponentInChildren<Camera>(includeInactive: true);

                if (origin.Camera == null && camera != null)
                    origin.Camera = camera;
            }

            if (camera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                cameraObject.transform.position = new Vector3(0f, 1.6f, 0f);
                camera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
            }

            ConfigureCameraForHoloLens(camera);
            return camera;
        }

        private static Camera ResolveBootstrapCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.name != "FALLBACK_VISIBLE_CAMERA")
                return main;

            Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera camera = cameras[i];
                if (camera != null && camera.name != "FALLBACK_VISIBLE_CAMERA")
                    return camera;
            }

            return null;
        }

        private static void ConfigureCameraForHoloLens(Camera camera)
        {
            if (camera == null)
                return;

            camera.gameObject.SetActive(true);
            camera.enabled = true;
            camera.gameObject.tag = "MainCamera";
            camera.cullingMask = ~0;
            camera.nearClipPlane = camera.nearClipPlane <= 0f || camera.nearClipPlane > 0.1f ? 0.05f : camera.nearClipPlane;
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, 1000f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.01f, 0.012f, 0.016f, 1f);
            camera.stereoTargetEye = StereoTargetEyeMask.Both;

            TrackedPoseDriver trackedPoseDriver = camera.GetComponent<TrackedPoseDriver>();
            if (trackedPoseDriver == null)
            {
                trackedPoseDriver = camera.gameObject.AddComponent<TrackedPoseDriver>();
                ConfigureTrackedPoseDriver(trackedPoseDriver);
                Debug.Log("[StableDemo] Added Input System TrackedPoseDriver to Main Camera.");
            }
            else if (trackedPoseDriver.positionInput.action == null || trackedPoseDriver.rotationInput.action == null)
            {
                ConfigureTrackedPoseDriver(trackedPoseDriver);
                Debug.Log("[StableDemo] Configured existing Input System TrackedPoseDriver on Main Camera.");
            }

            trackedPoseDriver.enabled = true;
        }

        private static void ConfigureTrackedPoseDriver(TrackedPoseDriver trackedPoseDriver)
        {
            if (trackedPoseDriver == null)
                return;

            trackedPoseDriver.enabled = false;
            trackedPoseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            trackedPoseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;

            InputAction positionAction = new InputAction("Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            positionAction.AddBinding("<HandheldARInputDevice>/devicePosition");
            InputAction rotationAction = new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            rotationAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
            InputAction trackingStateAction = new InputAction("Tracking State", binding: "<XRHMD>/trackingState", expectedControlType: "Integer");

            trackedPoseDriver.positionInput = new InputActionProperty(positionAction);
            trackedPoseDriver.rotationInput = new InputActionProperty(rotationAction);
            trackedPoseDriver.trackingStateInput = new InputActionProperty(trackingStateAction);
            trackedPoseDriver.ignoreTrackingState = false;
            trackedPoseDriver.enabled = true;
        }

        private static void EnsureXRInteractionManager()
        {
            if (FindAnyObjectByType<XRInteractionManager>() != null)
                return;

            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
        }

        private static void EnsureEventSystem()
        {
            EventSystem eventSystem = EventSystem.current ?? FindAnyObjectByType<EventSystem>();
            if (eventSystem == null)
                eventSystem = new GameObject("EventSystem").AddComponent<EventSystem>();

            XRUIInputModule xrModule = eventSystem.GetComponent<XRUIInputModule>();
            if (xrModule == null)
                xrModule = eventSystem.gameObject.AddComponent<XRUIInputModule>();

            xrModule.enableXRInput = true;
            xrModule.enableMouseInput = true;
            xrModule.enableTouchInput = true;

            StandaloneInputModule standalone = eventSystem.GetComponent<StandaloneInputModule>();
            if (standalone != null)
                Destroy(standalone);
        }

        private static void EnsureHoloLensCompatibilityLayer()
        {
            if (FindAnyObjectByType<HoloLensInputCompatibility>() != null)
                return;

            new GameObject("HoloLens Input Compatibility").AddComponent<HoloLensInputCompatibility>();
        }

        private static ICSGProvider EnsureCSGProvider()
        {
            CSGFormManager manager = FindAnyObjectByType<CSGFormManager>();
            if (manager != null)
            {
                ICSGProvider provider = manager.GetComponent<ICSGProvider>();
                if (provider == null)
                    provider = manager.gameObject.AddComponent<PbCSGProvider>();
                manager.SetProvider(provider);
                return provider;
            }

            GameObject go = new GameObject("Stable CSG Provider");
            PbCSGProvider pbProvider = go.AddComponent<PbCSGProvider>();
            CSGFormManager csgManager = go.AddComponent<CSGFormManager>();
            csgManager.SetProvider(pbProvider);
            return pbProvider;
        }

        private Transform EnsureGeometryRoot()
        {
            GameObject existing = GameObject.Find(geometryRootName);
            if (existing != null)
                return existing.transform;

            GameObject root = new GameObject(geometryRootName);
            root.transform.position = Vector3.zero;
            return root.transform;
        }

#if UNITY_EDITOR
        private static void EnsureEditorOnlyDeviceSimulator()
        {
            System.Type simulatorType = System.Type.GetType(
                "UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets.XRDeviceSimulator, Unity.XR.Interaction.Toolkit.Samples.StarterAssets");
            if (simulatorType == null || FindAnyObjectByType(simulatorType) != null)
                return;

            GameObject simulatorObject = new GameObject("XR Device Simulator (Editor Only)");
            simulatorObject.AddComponent(simulatorType);
        }

        private static void EnsureEditorDemoInput(Camera camera, StableDemoSceneController controller)
        {
            if (camera == null || controller == null)
                return;

            StableEditorDemoInput input = controller.GetComponent<StableEditorDemoInput>();
            if (input == null)
                input = controller.gameObject.AddComponent<StableEditorDemoInput>();

            input.Initialize(camera, controller);
        }
#endif
    }
}
