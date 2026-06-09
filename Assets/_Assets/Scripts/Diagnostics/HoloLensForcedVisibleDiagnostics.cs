using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;

[DefaultExecutionOrder(500)]
public sealed class HoloLensForcedVisibleDiagnostics : MonoBehaviour
{
    private const string LogPrefix = "[HoloLens Diagnostics]";
    private Transform forcedCube;

    private IEnumerator Start()
    {
        Debug.Log(LogPrefix + " Started");
        yield return new WaitForSeconds(1f);
        RunDiagnostics();
    }

    private void Update()
    {
        if (forcedCube != null)
            forcedCube.Rotate(Vector3.up, 35f * Time.deltaTime, Space.Self);
    }

    private void RunDiagnostics()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        Debug.Log($"{LogPrefix} Active scene: {activeScene.name}");

        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Debug.Log($"{LogPrefix} Camera count: {cameras.Length}");

        Camera main = Camera.main;
        Debug.Log($"{LogPrefix} Main Camera present: {main != null}");
        LogCameras(cameras);

        int rendererCount = CountActiveRenderers();
        Debug.Log($"{LogPrefix} Renderer count: {rendererCount}");
        Debug.Log($"{LogPrefix} XR display subsystem running: {IsXRDisplayRunning()}");

        Camera usedCamera = ResolveCamera(main, cameras);
        if (usedCamera == null)
        {
            Debug.LogError(LogPrefix + " No enabled camera was found. Forced visible diagnostics cannot create camera-relative objects.");
            return;
        }

        PrepareCamera(usedCamera);
        Debug.Log($"{LogPrefix} Used camera: {usedCamera.name}");
        Debug.Log($"{LogPrefix} Camera culling mask: {usedCamera.cullingMask}");
        Debug.Log($"{LogPrefix} Camera near/far: {usedCamera.nearClipPlane:0.###}/{usedCamera.farClipPlane:0.###}");

        RepairInvalidSceneMaterials();
        CreateForcedCube(usedCamera);
        CreateForcedText(usedCamera);
        EnsureMenuVisible(usedCamera);
    }

    private static Camera ResolveCamera(Camera main, Camera[] cameras)
    {
        if (main != null && main.enabled && main.gameObject.activeInHierarchy)
            return main;

        for (int i = 0; i < cameras.Length; i++)
        {
            Camera candidate = cameras[i];
            if (candidate != null && candidate.enabled && candidate.gameObject.activeInHierarchy)
                return candidate;
        }

        return null;
    }

    private static void PrepareCamera(Camera camera)
    {
        camera.gameObject.SetActive(true);
        camera.enabled = true;

        if (Camera.main == null || !camera.CompareTag("MainCamera"))
            camera.gameObject.tag = "MainCamera";

        camera.cullingMask = ~0;
        camera.nearClipPlane = camera.nearClipPlane <= 0f || camera.nearClipPlane > 0.1f ? 0.05f : camera.nearClipPlane;
        camera.farClipPlane = Mathf.Max(camera.farClipPlane, 1000f);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
    }

    private static void LogCameras(Camera[] cameras)
    {
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera camera = cameras[i];
            if (camera == null)
                continue;

            Debug.Log($"{LogPrefix} Camera[{i}] name={camera.name}, enabled={camera.enabled}, active={camera.gameObject.activeInHierarchy}, tag={camera.tag}, cullingMask={camera.cullingMask}, near/far={camera.nearClipPlane:0.###}/{camera.farClipPlane:0.###}, stereoTargetEye={camera.stereoTargetEye}");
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

    private static bool IsXRDisplayRunning()
    {
        List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetInstances(displays);
        for (int i = 0; i < displays.Count; i++)
        {
            if (displays[i] != null && displays[i].running)
                return true;
        }

        return false;
    }

    private void CreateForcedCube(Camera camera)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "FORCED_VISIBLE_CUBE";
        cube.layer = 0;
        cube.transform.SetParent(camera.transform, false);
        cube.transform.localPosition = new Vector3(0f, 0f, 1.2f);
        cube.transform.localRotation = Quaternion.identity;
        cube.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f);

        Renderer renderer = cube.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.enabled = true;
            Material material = HoloLensSafeMaterialUtility.CreateMaterial(new Color(0f, 1f, 0.85f, 1f), "FORCED_VISIBLE_CUBE", false, true);
            if (material != null)
                renderer.sharedMaterial = material;
        }

        forcedCube = cube.transform;
        Debug.Log(LogPrefix + " Forced cube created");
    }

    private static void CreateForcedText(Camera camera)
    {
        GameObject canvasObject = CreateWorldCanvas("FORCED_VISIBLE_TEXT", camera, new Vector3(0f, -0.28f, 1.0f), new Vector2(760f, 120f), 0.00125f);

        GameObject labelObject = new GameObject("Label");
        labelObject.transform.SetParent(canvasObject.transform, false);
        RectTransform rect = labelObject.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Text label = labelObject.AddComponent<Text>();
        label.text = "DEMO STABLE XR VISIBLE";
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

        Debug.Log(LogPrefix + " Forced text created");
    }

    private static void EnsureMenuVisible(Camera camera)
    {
        GameObject existingMenu = FindExistingMenuObject();
        if (existingMenu != null)
        {
            NormalizeMenuTransform(existingMenu, camera);
            Debug.Log($"{LogPrefix} existing menu found: {existingMenu.name}");
            return;
        }

        EnsureEventSystemExists();
        GameObject canvasObject = CreateWorldCanvas("FORCED_MENU_BUTTON", camera, new Vector3(-0.25f, -0.10f, 1.1f), new Vector2(240f, 96f), 0.0015f);

        Image panel = canvasObject.AddComponent<Image>();
        panel.color = new Color(0f, 0.95f, 1f, 0.92f);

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

        Debug.Log(LogPrefix + " Forced menu button created");
    }

    private static GameObject CreateWorldCanvas(string name, Camera camera, Vector3 localPosition, Vector2 size, float scale)
    {
        GameObject canvasObject = new GameObject(name);
        canvasObject.layer = 0;
        canvasObject.transform.SetParent(camera.transform, false);
        canvasObject.transform.localPosition = localPosition;
        canvasObject.transform.localRotation = Quaternion.identity;
        canvasObject.transform.localScale = Vector3.one * scale;

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 160f;

        canvasObject.AddComponent<GraphicRaycaster>();

        RectTransform rect = canvasObject.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        return canvasObject;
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
        bool menuName = lowerName.Contains("menu") || lowerName.Contains("button");
        bool hasVisibleUi = current.activeInHierarchy &&
                            (current.GetComponent<Canvas>() != null ||
                             current.GetComponent<Button>() != null ||
                             current.GetComponentInChildren<Button>(false) != null ||
                             current.GetComponentInChildren<Text>(false) != null);

        if (menuName && hasVisibleUi)
            return current;

        Transform transform = current.transform;
        for (int i = 0; i < transform.childCount; i++)
        {
            GameObject found = FindExistingMenuObjectRecursive(transform.GetChild(i).gameObject);
            if (found != null)
                return found;
        }

        return null;
    }

    private static void NormalizeMenuTransform(GameObject menuObject, Camera camera)
    {
        Canvas canvas = menuObject.GetComponent<Canvas>() ?? menuObject.GetComponentInChildren<Canvas>(false);
        GameObject target = canvas != null ? canvas.gameObject : menuObject;
        target.transform.SetParent(camera.transform, false);
        target.transform.localPosition = new Vector3(-0.25f, -0.10f, 1.1f);
        target.transform.localRotation = Quaternion.identity;

        if (target.transform.localScale.sqrMagnitude > 0.0004f)
            target.transform.localScale = Vector3.one * 0.0015f;

        if (canvas != null)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            if (canvas.GetComponent<GraphicRaycaster>() == null)
                canvas.gameObject.AddComponent<GraphicRaycaster>();
        }
    }

    private static void EnsureEventSystemExists()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
            return;

        new GameObject("EventSystem").AddComponent<EventSystem>();
        Debug.Log(LogPrefix + " EventSystem created for forced menu visibility");
    }

    private static Font GetBuiltinFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");

        return font;
    }

    private static void RepairInvalidSceneMaterials()
    {
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int repaired = 0;
        Material fallback = null;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null)
                continue;

            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int m = 0; m < materials.Length; m++)
            {
                if (!HoloLensSafeMaterialUtility.IsMaterialRenderable(materials[m]))
                {
                    if (fallback == null)
                        fallback = HoloLensSafeMaterialUtility.CreateMaterial(new Color(0.92f, 0.92f, 0.88f, 1f), "Scene material repair", false, false);

                    materials[m] = fallback;
                    changed = fallback != null;
                }
            }

            if (changed)
            {
                renderer.sharedMaterials = materials;
                repaired++;
            }
        }

        if (repaired > 0)
            Debug.LogWarning($"{LogPrefix} Repaired {repaired} renderer(s) with missing or invalid materials.");
    }
}

public static class HoloLensSafeMaterialUtility
{
    private static readonly string[] ShaderFallbacks =
    {
        "Universal Render Pipeline/Unlit",
        "Unlit/Color",
        "Sprites/Default",
        "Standard"
    };

    private static readonly HashSet<string> LoggedShaderContexts = new HashSet<string>();

    public static Material CreateMaterial(Color color, string context, bool transparent = false, bool emission = false)
    {
        Shader shader = FindSafeShader(context);
        if (shader == null)
            return null;

        Material material = new Material(shader);
        ApplyColor(material, color);

        if (transparent)
            ConfigureTransparent(material);

        if (emission)
            ConfigureEmission(material, color);

        return material;
    }

    public static Material CloneOrCreate(Material source, Color fallbackColor, string context)
    {
        if (source != null && source.shader != null)
            return new Material(source);

        Debug.LogWarning($"[HL2 BOOT] {context}: source material or shader was missing. Creating safe fallback material.");
        return CreateMaterial(fallbackColor, context, false, false);
    }

    public static Shader FindSafeShader(string context)
    {
        for (int i = 0; i < ShaderFallbacks.Length; i++)
        {
            Shader shader = Shader.Find(ShaderFallbacks[i]);
            if (shader == null)
                continue;

            LogShaderChoice(context, shader.name);
            return shader;
        }

        Debug.LogError($"[HL2 BOOT] {context}: no safe shader fallback was found. Material creation skipped.");
        return null;
    }

    public static bool IsMaterialRenderable(Material material)
    {
        if (material == null || material.shader == null)
            return false;

        string shaderName = material.shader.name;
        return !string.IsNullOrEmpty(shaderName) &&
               shaderName != "Hidden/InternalErrorShader" &&
               !shaderName.ToLowerInvariant().Contains("error");
    }

    public static void ApplyColor(Material material, Color color)
    {
        if (material == null)
            return;

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);

        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
    }

    public static void ConfigureEmission(Material material, Color color)
    {
        if (material == null)
            return;

        material.EnableKeyword("_EMISSION");
        if (material.HasProperty("_EmissionColor"))
            material.SetColor("_EmissionColor", color * 1.5f);

        if (material.HasProperty("_Emission"))
            material.SetFloat("_Emission", 1f);
    }

    public static void ConfigureTransparent(Material material)
    {
        if (material == null)
            return;

        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend"))
            material.SetFloat("_Blend", 0f);

        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
    }

    private static void LogShaderChoice(string context, string shaderName)
    {
        string key = $"{context}|{shaderName}";
        if (LoggedShaderContexts.Contains(key))
            return;

        LoggedShaderContexts.Add(key);
        Debug.Log($"[HL2 BOOT] Shader fallback for {context}: {shaderName}");
    }
}
