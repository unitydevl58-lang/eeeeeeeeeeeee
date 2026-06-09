using System;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.UI;

#pragma warning disable 0618

/// <summary>
/// Thin runtime compatibility layer for HoloLens 2 hand input.
/// Keeps the existing XRI interactors and generated-object pipeline intact while removing
/// simulator/controller visual dependencies from the device demo path.
/// </summary>
[DefaultExecutionOrder(-250)]
public sealed class HoloLensInputCompatibility : MonoBehaviour
{
    public static HoloLensInputCompatibility Instance { get; private set; }

    [Header("Runtime Setup")]
    [SerializeField] private bool ensureXRInteractionManager = true;
    [SerializeField] private bool ensureXREventSystem = true;
    [SerializeField] private bool disableDeviceSimulatorOutsideEditor = true;
    [SerializeField] private bool hideControllerVisuals = true;
    [SerializeField] private bool logReadinessSummary = true;

    private bool _hasLoggedInitialSummary;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        ApplyCompatibility("startup");
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyCompatibility(scene.name);
    }

    public void ApplyCompatibility(string reason)
    {
        if (ensureXRInteractionManager)
            EnsureXRInteractionManager();

        if (ensureXREventSystem)
            EnsureXREventSystem();

        if (disableDeviceSimulatorOutsideEditor)
            DisableDeviceSimulatorOnDevice();

        if (hideControllerVisuals)
            HideControllerModelRenderers();

        HoloLensBuildGuard.ApplyRuntimeGuards();

        if (logReadinessSummary && !_hasLoggedInitialSummary)
        {
            _hasLoggedInitialSummary = true;
            Debug.Log(BuildReadinessSummary(reason));
        }
    }

    private static void EnsureXRInteractionManager()
    {
        if (FindAnyObjectByType<XRInteractionManager>() != null)
            return;

        GameObject manager = new GameObject("XR Interaction Manager");
        manager.AddComponent<XRInteractionManager>();
        Debug.Log("[HoloLensInputCompatibility] Added missing XR Interaction Manager.");
    }

    private static void EnsureXREventSystem()
    {
        EventSystem eventSystem = EventSystem.current ?? FindAnyObjectByType<EventSystem>();
        if (eventSystem == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem");
            eventSystem = eventSystemObject.AddComponent<EventSystem>();
            Debug.Log("[HoloLensInputCompatibility] Added missing EventSystem.");
        }

        XRUIInputModule xrModule = eventSystem.GetComponent<XRUIInputModule>();
        if (xrModule == null)
        {
            xrModule = eventSystem.gameObject.AddComponent<XRUIInputModule>();
            Debug.Log("[HoloLensInputCompatibility] Added XRUIInputModule for tracked-device UI.");
        }

        xrModule.enableXRInput = true;
        xrModule.enableBuiltinActionsAsFallback = true;
#if UNITY_EDITOR
        xrModule.enableMouseInput = true;
#else
        xrModule.enableMouseInput = false;
#endif
        xrModule.enableTouchInput = false;
        xrModule.enableGamepadInput = false;
        xrModule.enableJoystickInput = false;

        StandaloneInputModule standaloneModule = eventSystem.GetComponent<StandaloneInputModule>();
        if (standaloneModule != null)
            standaloneModule.enabled = false;
    }

    private static void DisableDeviceSimulatorOnDevice()
    {
#if !UNITY_EDITOR
        XRDeviceSimulator[] simulators = FindObjectsByType<XRDeviceSimulator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < simulators.Length; i++)
        {
            XRDeviceSimulator simulator = simulators[i];
            if (simulator == null)
                continue;

            simulator.gameObject.SetActive(false);
            Debug.Log("[HoloLensInputCompatibility] Disabled XR Device Simulator for device build.");
        }
#endif
    }

    private static void HideControllerModelRenderers()
    {
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int hiddenCount = 0;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled)
                continue;

            if (!LooksLikeControllerVisual(renderer.transform))
                continue;

            renderer.enabled = false;
            hiddenCount++;
        }

        if (hiddenCount > 0)
            Debug.Log($"[HoloLensInputCompatibility] Hid {hiddenCount} controller visual renderer(s); interactor GameObjects remain active.");
    }

    private static bool LooksLikeControllerVisual(Transform transform)
    {
        if (transform == null)
            return false;

        if (transform.GetComponent<XRRayInteractor>() != null ||
            transform.GetComponent<XRDirectInteractor>() != null ||
            transform.GetComponent<XRPokeInteractor>() != null ||
            transform.GetComponent<ActionBasedController>() != null)
        {
            return false;
        }

        bool sawControllerName = false;
        Transform current = transform;
        while (current != null)
        {
            string name = current.name.ToLowerInvariant();
            if (name.Contains("universalcontroller") ||
                name.Contains("leftcontroller") ||
                name.Contains("rightcontroller") ||
                name.Contains("controller model") ||
                name.Contains("controller visual") ||
                name.Contains("vr controller"))
            {
                sawControllerName = true;
            }

            current = current.parent;
        }

        return sawControllerName;
    }

    private static string BuildReadinessSummary(string reason)
    {
        StringBuilder builder = new StringBuilder(512);
        builder.Append("[HoloLensInputCompatibility] Ready (");
        builder.Append(reason);
        builder.Append("). ");
        builder.Append("Hand ray/pinch/poke use the existing XRI interactors; generated objects keep XRGrabInteractable/GridSnapper/FormInteractable. ");
        builder.Append("XR Device Simulator remains editor-only; visible controller model renderers are hidden when found.");
        return builder.ToString();
    }
}
