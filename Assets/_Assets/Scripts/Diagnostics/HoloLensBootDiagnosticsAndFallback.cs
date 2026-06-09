using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Management;

[DefaultExecutionOrder(450)]
public sealed class HoloLensBootDiagnosticsAndFallback : MonoBehaviour
{
    private const string LogPrefix = "[HL2 BOOT]";
    private const string FallbackCameraName = "FALLBACK_VISIBLE_CAMERA";
    private const float ProbeIntervalSeconds = 0.5f;
    private const int ProbeCount = 8;

    private readonly List<Transform> rotatingCubes = new List<Transform>();
    private readonly HashSet<int> initializedCameras = new HashSet<int>();
    private bool createdFallbackWorldObjects;
    private Camera fallbackCamera;

    private void Awake()
    {
        Debug.Log(LogPrefix + " Awake reached");
        Debug.Log($"{LogPrefix} Active scene: {SceneManager.GetActiveScene().name}");
        Debug.Log(LogPrefix + " XR enabled profile");
        XRManagerSettings manager = TryGetXRManagerSettings();
        string activeLoaderName = manager != null && manager.activeLoader != null ? manager.activeLoader.name : "none";
        Debug.Log($"{LogPrefix} activeLoader: {activeLoaderName}");
        ParkFallbackCameraForXRStartup();
    }

    private IEnumerator Start()
    {
        Debug.Log(LogPrefix + " Start reached");

        for (int i = 0; i < ProbeCount; i++)
        {
            yield return new WaitForSeconds(ProbeIntervalSeconds);
            ProbeAndEnsureVisible(i);
        }
    }

    private void Update()
    {
        for (int i = rotatingCubes.Count - 1; i >= 0; i--)
        {
            Transform cube = rotatingCubes[i];
            if (cube == null)
            {
                rotatingCubes.RemoveAt(i);
                continue;
            }

            cube.Rotate(Vector3.up, 35f * Time.deltaTime, Space.Self);
        }
    }

    private void ProbeAndEnsureVisible(int probeIndex)
    {
        Scene activeScene = SceneManager.GetActiveScene();
        Debug.Log($"{LogPrefix} Active scene: {activeScene.name}");
        Debug.Log($"{LogPrefix} Runtime platform: {Application.platform}, Unity: {Application.unityVersion}, Probe: {probeIndex + 1}/{ProbeCount}");

        XRManagerSettings manager = TryGetXRManagerSettings();
        string activeLoaderName = manager != null && manager.activeLoader != null ? manager.activeLoader.name : "none";
        Debug.Log(LogPrefix + " XR enabled profile");
        Debug.Log($"{LogPrefix} activeLoader: {activeLoaderName}");
        Debug.Log($"{LogPrefix} XR loader activeLoader: {activeLoaderName}");

        bool xrDisplayRunning = IsXRDisplayRunning();
        Debug.Log($"{LogPrefix} XR display subsystem running: {xrDisplayRunning}");
        if (manager == null || manager.activeLoader == null || !xrDisplayRunning)
            Debug.Log(LogPrefix + " XR disabled/fallback mode");

        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Debug.Log($"{LogPrefix} Camera count: {cameras.Length}");
        Debug.Log($"{LogPrefix} Renderer count: {CountActiveRenderers()}");

        Camera xrCamera = ResolveXRCamera(cameras);
        if (xrCamera != null)
        {
            PrepareCamera(xrCamera, false);
            ReleaseMainCameraTagFromOtherCameras(xrCamera);
            xrCamera.gameObject.tag = "MainCamera";
            Debug.Log($"{LogPrefix} Used XR camera: {xrCamera.name}");
            EnsureCameraRelativeObjects(xrCamera);
        }
        else
        {
            Debug.LogWarning(LogPrefix + " Used XR camera: none");
        }

        if (!xrDisplayRunning || xrCamera == null)
        {
            fallbackCamera = EnsureFallbackCamera();
            Debug.LogWarning(LogPrefix + " OpenXR failed or not running; fallback camera enabled");
            Debug.Log($"{LogPrefix} Used fallback camera: {fallbackCamera.name}");
            EnsureCameraRelativeObjects(fallbackCamera);
            EnsureFallbackWorldObjects();
        }
        else
        {
            ParkFallbackCameraForXRStartup();
            Debug.Log(LogPrefix + " Used fallback camera: none");
        }
    }

    private void EnsureCameraRelativeObjects(Camera camera)
    {
        if (camera == null)
            return;

        int id = camera.GetInstanceID();
        if (initializedCameras.Contains(id))
            return;

        initializedCameras.Add(id);

        bool isFallbackCamera = camera.name == FallbackCameraName;

        CreateForcedCube(camera.transform, "FORCED_VISIBLE_CUBE", new Vector3(0f, 0f, 1.2f), new Vector3(0.2f, 0.2f, 0.2f));
        if (!isFallbackCamera)
            Debug.Log(LogPrefix + " Created XR forced cube");

        CreateForcedText(camera.transform, "FORCED_VISIBLE_TEXT", new Vector3(0f, -0.28f, 1.0f), new Vector2(760f, 120f), 0.00125f, "DEMO STABLE XR VISIBLE");
        if (!isFallbackCamera)
            Debug.Log(LogPrefix + " Created XR forced text");

        if (FindExistingMenuObject() != null)
            Debug.Log(LogPrefix + " Existing menu found");

        CreateForcedMenuButton(camera.transform, "FORCED_MENU_BUTTON", new Vector3(-0.25f, -0.10f, 1.1f), 0.0015f);
        if (!isFallbackCamera)
            Debug.Log(LogPrefix + " Created XR forced menu");
    }

    private void EnsureFallbackWorldObjects()
    {
        if (createdFallbackWorldObjects)
            return;

        createdFallbackWorldObjects = true;
        Transform worldRoot = null;
        CreateForcedCube(worldRoot, "FORCED_VISIBLE_CUBE_WORLD_COPY", new Vector3(0f, 0f, 2f), new Vector3(0.2f, 0.2f, 0.2f));
        CreateForcedText(worldRoot, "FORCED_VISIBLE_TEXT_WORLD_COPY", new Vector3(0f, -0.4f, 1.5f), new Vector2(760f, 120f), 0.00125f, "DEMO STABLE XR VISIBLE");
        CreateForcedMenuButton(worldRoot, "FORCED_MENU_BUTTON_WORLD_COPY", new Vector3(-0.25f, -0.1f, 1.1f), 0.0015f);
    }

    private Camera EnsureFallbackCamera()
    {
        if (fallbackCamera != null)
            return fallbackCamera;

        GameObject existing = GameObject.Find(FallbackCameraName);
        if (existing != null)
            fallbackCamera = existing.GetComponent<Camera>();

        if (fallbackCamera == null)
        {
            GameObject cameraObject = new GameObject(FallbackCameraName);
            fallbackCamera = cameraObject.AddComponent<Camera>();
            if (FindAnyObjectByType<AudioListener>() == null)
                cameraObject.AddComponent<AudioListener>();
        }

        fallbackCamera.gameObject.SetActive(true);
        ReleaseMainCameraTagFromOtherCameras(fallbackCamera);
        fallbackCamera.gameObject.tag = "MainCamera";
        fallbackCamera.transform.position = Vector3.zero;
        fallbackCamera.transform.rotation = Quaternion.identity;
        PrepareCamera(fallbackCamera, true);
        Debug.Log(LogPrefix + " Created fallback camera");
        return fallbackCamera;
    }

    private void ParkFallbackCameraForXRStartup()
    {
        if (fallbackCamera == null)
        {
            GameObject existing = GameObject.Find(FallbackCameraName);
            if (existing != null)
                fallbackCamera = existing.GetComponent<Camera>();
        }

        if (fallbackCamera == null)
            return;

        fallbackCamera.enabled = false;
        if (fallbackCamera.CompareTag("MainCamera"))
            fallbackCamera.gameObject.tag = "Untagged";

        Debug.Log(LogPrefix + " Fallback camera parked for XR startup");
    }

    private static void PrepareCamera(Camera camera, bool fallback)
    {
        camera.enabled = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = fallback ? new Color(0.08f, 0.08f, 0.09f, 1f) : Color.black;
        camera.cullingMask = ~0;
        camera.nearClipPlane = fallback ? 0.01f : Mathf.Min(Mathf.Max(camera.nearClipPlane, 0.01f), 0.1f);
        camera.farClipPlane = Mathf.Max(camera.farClipPlane, 1000f);
        camera.depth = fallback ? 100f : camera.depth;
        camera.stereoTargetEye = fallback ? StereoTargetEyeMask.None : StereoTargetEyeMask.Both;
    }

    private GameObject CreateForcedCube(Transform parent, string name, Vector3 position, Vector3 scale)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.layer = 0;
        if (parent != null)
        {
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
        }
        else
        {
            cube.transform.position = position;
        }

        cube.transform.localRotation = Quaternion.identity;
        cube.transform.localScale = scale;

        Renderer renderer = cube.GetComponent<Renderer>();
        if (renderer != null)
        {
            Material material = HoloLensSafeMaterialUtility.CreateMaterial(new Color(0f, 1f, 0.85f, 1f), name, false, true);
            if (material != null)
            {
                renderer.enabled = true;
                renderer.sharedMaterial = material;
                Debug.Log($"{LogPrefix} Used shader name: {material.shader.name}");
            }
        }

        rotatingCubes.Add(cube.transform);
        Debug.Log(LogPrefix + " Created forced cube");
        Debug.Log($"{LogPrefix} Created FORCED_VISIBLE_CUBE ({name})");
        return cube;
    }

    private static GameObject CreateForcedText(Transform parent, string name, Vector3 position, Vector2 size, float scale, string text)
    {
        GameObject canvasObject = CreateWorldCanvas(parent, name, position, size, scale);

        GameObject labelObject = new GameObject("Label");
        labelObject.transform.SetParent(canvasObject.transform, false);
        RectTransform rect = labelObject.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Text label = labelObject.AddComponent<Text>();
        label.text = text;
        label.alignment = TextAnchor.MiddleCenter;
        label.fontSize = 54;
        label.fontStyle = FontStyle.Bold;
        label.color = Color.white;
        label.raycastTarget = false;
        Font font = GetBuiltinFont();
        if (font != null)
            label.font = font;

        Outline outline = labelObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0.95f, 1f, 1f);
        outline.effectDistance = new Vector2(2f, -2f);

        Debug.Log(LogPrefix + " Created forced text");
        Debug.Log($"{LogPrefix} Created FORCED_VISIBLE_TEXT ({name})");
        return canvasObject;
    }

    private static GameObject CreateForcedMenuButton(Transform parent, string name, Vector3 position, float scale)
    {
        EnsureEventSystemExists();
        GameObject canvasObject = CreateWorldCanvas(parent, name, position, new Vector2(240f, 96f), scale);

        Image panel = canvasObject.AddComponent<Image>();
        panel.color = new Color(0f, 0.95f, 1f, 0.94f);

        Button button = canvasObject.AddComponent<Button>();
        button.targetGraphic = panel;

        GameObject textObject = new GameObject("Text");
        textObject.transform.SetParent(canvasObject.transform, false);
        RectTransform textRect = textObject.AddComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        Text text = textObject.AddComponent<Text>();
        text.text = "Menu";
        text.alignment = TextAnchor.MiddleCenter;
        text.fontSize = 42;
        text.fontStyle = FontStyle.Bold;
        text.color = Color.black;
        Font font = GetBuiltinFont();
        if (font != null)
            text.font = font;

        Debug.Log(LogPrefix + " Created forced menu button");
        Debug.Log($"{LogPrefix} Created FORCED_MENU_BUTTON ({name})");
        return canvasObject;
    }

    private static GameObject CreateWorldCanvas(Transform parent, string name, Vector3 position, Vector2 size, float scale)
    {
        GameObject canvasObject = new GameObject(name);
        canvasObject.layer = 0;
        if (parent != null)
        {
            canvasObject.transform.SetParent(parent, false);
            canvasObject.transform.localPosition = position;
        }
        else
        {
            canvasObject.transform.position = position;
        }

        canvasObject.transform.localRotation = Quaternion.identity;
        canvasObject.transform.localScale = Vector3.one * scale;

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = parent != null ? parent.GetComponent<Camera>() : Camera.main;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 160f;

        canvasObject.AddComponent<GraphicRaycaster>();

        RectTransform rect = canvasObject.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        return canvasObject;
    }

    private static Camera ResolveXRCamera(Camera[] cameras)
    {
        Camera main = Camera.main;
        if (main != null && main.enabled && main.gameObject.activeInHierarchy && main.name != FallbackCameraName)
            return main;

        for (int i = 0; i < cameras.Length; i++)
        {
            Camera camera = cameras[i];
            if (camera == null || camera.name == FallbackCameraName)
                continue;

            if (camera.enabled && camera.gameObject.activeInHierarchy)
                return camera;
        }

        return null;
    }

    private static void ReleaseMainCameraTagFromOtherCameras(Camera cameraToKeep)
    {
        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera camera = cameras[i];
            if (camera == null || camera == cameraToKeep || !camera.CompareTag("MainCamera"))
                continue;

            camera.gameObject.tag = "Untagged";
        }
    }

    private static bool IsXRDisplayRunning()
    {
        try
        {
            List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetInstances(displays);
            for (int i = 0; i < displays.Count; i++)
            {
                if (displays[i] != null && displays[i].running)
                    return true;
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"{LogPrefix} XR display subsystem query failed: {ex.Message}");
        }

        return false;
    }

    private static XRManagerSettings TryGetXRManagerSettings()
    {
        try
        {
            XRGeneralSettings settings = XRGeneralSettings.Instance;
            return settings != null ? settings.Manager : null;
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"{LogPrefix} XR manager query failed: {ex.Message}");
            return null;
        }
    }

    private static int CountActiveRenderers()
    {
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].enabled)
                count++;
        }

        return count;
    }

    private static GameObject FindExistingMenuObject()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return null;

        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject found = FindExistingMenuObjectRecursive(roots[i]);
            if (found != null)
                return found;
        }

        return null;
    }

    private static GameObject FindExistingMenuObjectRecursive(GameObject current)
    {
        if (current == null)
            return null;

        string lowerName = current.name.ToLowerInvariant();
        if ((lowerName.Contains("menu") || lowerName.Contains("button")) &&
            current.activeInHierarchy &&
            (current.GetComponent<Canvas>() != null || current.GetComponent<Button>() != null || current.GetComponentInChildren<Button>(false) != null))
        {
            return current;
        }

        Transform transform = current.transform;
        for (int i = 0; i < transform.childCount; i++)
        {
            GameObject found = FindExistingMenuObjectRecursive(transform.GetChild(i).gameObject);
            if (found != null)
                return found;
        }

        return null;
    }

    private static void EnsureEventSystemExists()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
            return;

        new GameObject("EventSystem").AddComponent<EventSystem>();
        Debug.Log(LogPrefix + " EventSystem created");
    }

    private static Font GetBuiltinFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");

        return font;
    }
}
