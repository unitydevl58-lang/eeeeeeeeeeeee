using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Non-destructive diagnostics for HoloLens demo readiness.
/// Reports missing or risky setup without replacing the existing interaction/CSG systems.
/// </summary>
public sealed class DemoReadinessValidator : MonoBehaviour
{
    [SerializeField] private bool validateOnStart = true;
    [SerializeField] private bool validateOnSceneLoaded = true;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        if (validateOnStart)
            ValidateCurrentScene("startup");
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (validateOnSceneLoaded)
            ValidateCurrentScene(scene.name);
    }

    [ContextMenu("Validate HoloLens Demo Readiness")]
    public void ValidateNow()
    {
        ValidateCurrentScene(SceneManager.GetActiveScene().name);
    }

    public static void ValidateCurrentScene(string context)
    {
        StringBuilder report = new StringBuilder(1024);
        report.AppendLine($"[DemoReadinessValidator] Scene readiness report ({context})");

        AppendPresence(report, "XR Origin", FindAnyObjectByType<XROrigin>() != null);
        AppendPresence(report, "XR Interaction Manager", FindAnyObjectByType<XRInteractionManager>() != null);
        AppendPresence(report, "EventSystem", FindAnyObjectByType<EventSystem>() != null);
        AppendPresence(report, "XR UI Input Module", FindAnyObjectByType<XRUIInputModule>() != null);
        AppendPresence(report, "Input Action Manager", FindAnyObjectByType<InputActionManager>() != null);
        AppendPresence(report, "Ray Interactor", FindAnyObjectByType<XRRayInteractor>() != null);
        AppendPresence(report, "Poke Interactor", FindAnyObjectByType<XRPokeInteractor>() != null);
        AppendPresence(report, "Direct Interactor", FindAnyObjectByType<XRDirectInteractor>() != null);
        AppendPresence(report, "GeometryManager", FindAnyObjectByType<GeometryManager>() != null);
        AppendPresence(report, "ShapeInteractionManager", FindAnyObjectByType<HoloLensApp.Interaction.Math.ShapeInteractionManager>() != null);
        AppendPresence(report, "CSGFormManager", FindAnyObjectByType<HoloLensApp.Interaction.CSG.CSGFormManager>() != null);
        AppendPresence(report, "SpatialFormPipeline", FindAnyObjectByType<SpatialFormPipeline>() != null);

        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int worldCanvases = 0;
        int trackedRaycasters = 0;
        for (int i = 0; i < canvases.Length; i++)
        {
            if (canvases[i] == null)
                continue;

            if (canvases[i].renderMode == RenderMode.WorldSpace)
                worldCanvases++;

            if (canvases[i].GetComponent<TrackedDeviceGraphicRaycaster>() != null)
                trackedRaycasters++;
        }

        report.AppendLine($"  {(worldCanvases > 0 ? "OK" : "WARN")} World-space Canvas count: {worldCanvases}");
        report.AppendLine($"  {(trackedRaycasters > 0 ? "OK" : "WARN")} TrackedDeviceGraphicRaycaster count: {trackedRaycasters}");

#if UNITY_EDITOR
        ValidateBuildSettings(report);
#else
        int simulatorCount = FindObjectsByType<XRDeviceSimulator>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
        report.AppendLine($"  {(simulatorCount == 0 ? "OK" : "WARN")} Active XR Device Simulator in player: {simulatorCount}");
#endif

        Debug.Log(report.ToString());
    }

    private static void AppendPresence(StringBuilder report, string label, bool present)
    {
        report.AppendLine($"  {(present ? "OK" : "WARN")} {label}: {(present ? "present" : "missing")}");
    }

#if UNITY_EDITOR
    private static void ValidateBuildSettings(StringBuilder report)
    {
        EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
        int validEnabledScenes = 0;
        int missingEnabledScenes = 0;

        for (int i = 0; i < scenes.Length; i++)
        {
            EditorBuildSettingsScene scene = scenes[i];
            if (scene == null || !scene.enabled)
                continue;

            if (File.Exists(scene.path))
                validEnabledScenes++;
            else
                missingEnabledScenes++;
        }

        report.AppendLine($"  {(missingEnabledScenes == 0 ? "OK" : "WARN")} Build Settings enabled scenes: {validEnabledScenes} valid, {missingEnabledScenes} missing");
    }
#endif
}
