using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Keeps world-space Unity UI usable with HoloLens hand rays, pinch/select, and poke.
/// This configures canvases and raycasters only; it does not attach UI to controllers.
/// </summary>
[DefaultExecutionOrder(-220)]
public sealed class HoloLensUIRuntimeSetup : MonoBehaviour
{
    public static HoloLensUIRuntimeSetup Instance { get; private set; }

    [SerializeField, Min(0.5f)] private float menuDistanceMeters = 1.35f;
    [SerializeField] private Vector3 menuLocalOffset = new Vector3(0f, -0.05f, 0f);
    [SerializeField] private bool addStatusText = true;
    [SerializeField] private bool repositionKnownWorldCanvases = true;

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
        ConfigureSceneCanvases();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ConfigureSceneCanvases();
    }

    public void ConfigureSceneCanvases()
    {
        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null || !IsDemoCanvas(canvas))
                continue;

            ConfigureCanvas(canvas);
        }
    }

    private void ConfigureCanvas(Canvas canvas)
    {
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = FindMainCamera();

        if (canvas.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
            canvas.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();

        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null)
            scaler = canvas.gameObject.AddComponent<CanvasScaler>();

        scaler.dynamicPixelsPerUnit = Mathf.Max(scaler.dynamicPixelsPerUnit, 100f);

        if (addStatusText)
            EnsureStatusText(canvas);

        if (repositionKnownWorldCanvases && ShouldReposition(canvas))
            PositionInFrontOfUser(canvas);
    }

    private static bool IsDemoCanvas(Canvas canvas)
    {
        string name = canvas.name.ToLowerInvariant();
        return name.Contains("hud") ||
               name.Contains("mainmenu") ||
               name == "canvas" ||
               name.Contains("menu");
    }

    private static bool ShouldReposition(Canvas canvas)
    {
        string name = canvas.name.ToLowerInvariant();
        return name.Contains("mainmenu") || name.Contains("globalhud") || name.Contains("hud");
    }

    private void PositionInFrontOfUser(Canvas canvas)
    {
        Camera camera = FindMainCamera();
        if (camera == null)
            return;

        Transform cam = camera.transform;
        Vector3 targetPosition = cam.position + cam.forward * menuDistanceMeters + cam.TransformVector(menuLocalOffset);
        canvas.transform.position = targetPosition;

        Vector3 lookDirection = targetPosition - cam.position;
        if (lookDirection.sqrMagnitude > 0.0001f)
            canvas.transform.rotation = Quaternion.LookRotation(lookDirection, Vector3.up);
    }

    private static Camera FindMainCamera()
    {
        if (Camera.main != null)
            return Camera.main;

        return FindAnyObjectByType<Camera>();
    }

    private static void EnsureStatusText(Canvas canvas)
    {
        Transform existing = canvas.transform.Find("HoloLensStatusText");
        if (existing != null)
            return;

        RectTransform canvasRect = canvas.GetComponent<RectTransform>();
        if (canvasRect == null)
            return;

        GameObject statusObject = new GameObject("HoloLensStatusText");
        statusObject.transform.SetParent(canvas.transform, false);
        statusObject.layer = canvas.gameObject.layer;

        RectTransform rect = statusObject.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        float canvasWidth = canvasRect.rect.width > 1f ? canvasRect.rect.width : Mathf.Max(canvasRect.sizeDelta.x, 760f);
        rect.sizeDelta = new Vector2(Mathf.Min(760f, canvasWidth), 42f);
        rect.anchoredPosition = new Vector2(0f, 28f);

        TextMeshProUGUI text = statusObject.AddComponent<TextMeshProUGUI>();
        text.text = HoloLensBuildGuard.GetDemoStatusMessage();
        text.fontSize = 18f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.18f, 0.23f, 0.28f, 0.95f);
        text.enableWordWrapping = true;
        text.raycastTarget = false;
    }
}
