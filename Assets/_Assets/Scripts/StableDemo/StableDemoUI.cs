using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace HoloLensApp.StableDemo
{
    public sealed class StableDemoUI
    {
        private static readonly Vector3 MainMenuLocalPosition = new Vector3(0f, -0.04f, 1.35f);
        private static readonly Vector3 LauncherLocalPosition = new Vector3(-0.25f, -0.10f, 1.2f);
        private const float MainMenuLocalScale = 0.0008f;
        private const float LauncherLocalScale = 0.0015f;

        private static readonly Color Panel = new Color(0.984f, 0.973f, 0.992f, 0.94f);
        private static readonly Color Header = new Color(0.961f, 0.953f, 0.973f, 0.82f);
        private static readonly Color SubPanel = new Color(0.941f, 0.918f, 0.965f, 0.72f);
        private static readonly Color Input = new Color(1f, 1f, 1f, 0.82f);
        private static readonly Color TextPrimary = new Color(0.29f, 0.282f, 0.298f, 1f);
        private static readonly Color TextSecondary = new Color(0.56f, 0.54f, 0.58f, 1f);
        private static readonly Color AccentCoral = new Color(0.957f, 0.643f, 0.573f, 1f);
        private static readonly Color AccentMint = new Color(0.635f, 0.835f, 0.776f, 1f);
        private static readonly Color AccentBlue = new Color(0.45f, 0.66f, 0.92f, 1f);
        private static readonly Color AccentGold = new Color(0.86f, 0.67f, 0.36f, 1f);
        private static readonly Color AccentDanger = new Color(1f, 0.478f, 0.486f, 1f);

        private readonly StableDemoSceneController controller;
        private readonly Camera camera;
        private Canvas mainCanvas;
        private Canvas launcherCanvas;
        private TMP_InputField promptInput;
        private TMP_InputField countInput;
        private TextMeshProUGUI statusText;

        public StableDemoUI(StableDemoSceneController controller, Camera camera)
        {
            this.controller = controller;
            this.camera = camera;
        }

        public void Build(Transform parent)
        {
            mainCanvas = CreateCanvas("Stable_Demo_Canvas", parent, new Vector2(1180f, 820f), MainMenuLocalScale);
            BuildMainPanel(mainCanvas.transform);
            mainCanvas.gameObject.SetActive(false);

            launcherCanvas = CreateCanvas("Stable_Demo_MenuLauncher", parent, new Vector2(292f, 104f), LauncherLocalScale);
            GameObject launcherPanel = MakePanel(launcherCanvas.transform, "LauncherPanel", Panel, new Vector2(292f, 104f), Vector2.zero);
            CreateButton(launcherPanel.transform, "Menu", new Vector2(0f, 0f), new Vector2(250f, 72f), AccentCoral, Show, 20);

            PositionCanvases();
        }

        public void Toggle()
        {
            if (mainCanvas == null)
                return;

            bool show = !mainCanvas.gameObject.activeSelf;
            mainCanvas.gameObject.SetActive(show);
            if (launcherCanvas != null)
                launcherCanvas.gameObject.SetActive(!show);

            PositionCanvases();
        }

        public void Show()
        {
            if (mainCanvas != null)
                mainCanvas.gameObject.SetActive(true);
            if (launcherCanvas != null)
                launcherCanvas.gameObject.SetActive(false);

            PositionCanvases();
        }

        public void Hide()
        {
            if (mainCanvas != null)
                mainCanvas.gameObject.SetActive(false);
            if (launcherCanvas != null)
                launcherCanvas.gameObject.SetActive(true);

            PositionCanvases();
        }

        public void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message ?? string.Empty;
        }

        public bool IsMainMenuVisible => mainCanvas != null && mainCanvas.gameObject.activeSelf;

        public void PositionCanvases()
        {
            if (camera == null)
                return;

            AttachCanvasToCamera(mainCanvas, MainMenuLocalPosition, MainMenuLocalScale);
            AttachCanvasToCamera(launcherCanvas, LauncherLocalPosition, LauncherLocalScale);
        }

        private void BuildMainPanel(Transform parent)
        {
            GameObject panel = MakePanel(parent, "StableDemoMainPanel", Panel, new Vector2(1180f, 820f), Vector2.zero);
            MakePanel(panel.transform, "HeaderPanel", Header, new Vector2(1108f, 88f), new Vector2(0f, 342f));
            CreateLabel(panel.transform, "DESIGN STUDIO MR DEMO", new Vector2(-360f, 356f), new Vector2(390f, 42f), 28, FontStyles.Bold, TextAlignmentOptions.Left, TextPrimary);
            CreateLabel(panel.transform, "Stable HoloLens 2 flow | hand ray + pinch | deterministic geometry commands", new Vector2(72f, 334f), new Vector2(760f, 28f), 16, FontStyles.Normal, TextAlignmentOptions.Left, TextSecondary);
            CreateButton(panel.transform, "Kapat", new Vector2(506f, 354f), new Vector2(140f, 46f), AccentCoral, Hide, 16);

            MakePanel(panel.transform, "PromptPanel", SubPanel, new Vector2(1108f, 104f), new Vector2(0f, 242f));
            CreateLabel(panel.transform, "PROMPT", new Vector2(-500f, 270f), new Vector2(120f, 28f), 15, FontStyles.Bold, TextAlignmentOptions.Left, AccentCoral);
            promptInput = CreateInput(panel.transform, "PromptInput", "2 kup olustur / create 2 cubes", new Vector2(-112f, 229f), new Vector2(760f, 54f), 20);
            CreateButton(panel.transform, "Gonder", new Vector2(390f, 229f), new Vector2(178f, 54f), AccentMint, SubmitPrompt, 17);

            MakePanel(panel.transform, "CreatePanel", SubPanel, new Vector2(1108f, 156f), new Vector2(0f, 74f));
            CreateLabel(panel.transform, "CREATE", new Vector2(-500f, 136f), new Vector2(160f, 28f), 15, FontStyles.Bold, TextAlignmentOptions.Left, AccentMint);
            CreateLabel(panel.transform, "Count", new Vector2(-510f, 82f), new Vector2(80f, 34f), 16, FontStyles.Bold, TextAlignmentOptions.Left, TextPrimary);
            countInput = CreateInput(panel.transform, "CountInput", "1", new Vector2(-418f, 82f), new Vector2(96f, 46f), 19);
            countInput.text = "1";
            CreateButton(panel.transform, "-", new Vector2(-348f, 82f), new Vector2(44f, 46f), Header, DecrementCount, 20);
            CreateButton(panel.transform, "+", new Vector2(-296f, 82f), new Vector2(44f, 46f), Header, IncrementCount, 20);
            CreateButton(panel.transform, "1", new Vector2(-232f, 82f), new Vector2(44f, 46f), Header, () => SetCount(1), 16);
            CreateButton(panel.transform, "2", new Vector2(-180f, 82f), new Vector2(44f, 46f), Header, () => SetCount(2), 16);
            CreateButton(panel.transform, "3", new Vector2(-128f, 82f), new Vector2(44f, 46f), Header, () => SetCount(3), 16);
            CreateButton(panel.transform, "5", new Vector2(-76f, 82f), new Vector2(44f, 46f), Header, () => SetCount(5), 16);
            CreateButton(panel.transform, "10", new Vector2(-16f, 82f), new Vector2(56f, 46f), Header, () => SetCount(10), 16);

            CreateButton(panel.transform, "Cube", new Vector2(102f, 82f), new Vector2(118f, 50f), AccentBlue, () => CreateShape(StableDemoShape.Cube), 16);
            CreateButton(panel.transform, "Cylinder", new Vector2(236f, 82f), new Vector2(132f, 50f), new Color(0.42f, 0.74f, 0.82f, 1f), () => CreateShape(StableDemoShape.Cylinder), 16);
            CreateButton(panel.transform, "Sphere", new Vector2(370f, 82f), new Vector2(118f, 50f), AccentMint, () => CreateShape(StableDemoShape.Sphere), 16);
            CreateButton(panel.transform, "Tri Prism", new Vector2(508f, 82f), new Vector2(132f, 50f), AccentGold, () => CreateShape(StableDemoShape.TriangularPrism), 15);

            MakePanel(panel.transform, "OperationsPanel", SubPanel, new Vector2(536f, 178f), new Vector2(-286f, -124f));
            CreateLabel(panel.transform, "OPERATIONS", new Vector2(-510f, -44f), new Vector2(180f, 28f), 15, FontStyles.Bold, TextAlignmentOptions.Left, AccentBlue);
            CreateButton(panel.transform, "Birlestir", new Vector2(-410f, -104f), new Vector2(150f, 50f), AccentMint, () => controller.ExecuteButtonOperation(StableDemoAction.Union), 16);
            CreateButton(panel.transform, "Kesisim", new Vector2(-244f, -104f), new Vector2(150f, 50f), AccentBlue, () => controller.ExecuteButtonOperation(StableDemoAction.Intersection), 16);
            CreateButton(panel.transform, "Cikar", new Vector2(-78f, -104f), new Vector2(150f, 50f), AccentDanger, () => controller.ExecuteButtonOperation(StableDemoAction.Subtraction), 16);

            MakePanel(panel.transform, "SelectionPanel", SubPanel, new Vector2(536f, 178f), new Vector2(286f, -124f));
            CreateLabel(panel.transform, "SELECTION / MOVE", new Vector2(82f, -44f), new Vector2(230f, 28f), 15, FontStyles.Bold, TextAlignmentOptions.Left, AccentGold);
            CreateButton(panel.transform, "Select Last Two", new Vector2(186f, -94f), new Vector2(196f, 46f), AccentGold, controller.SelectLastTwoForDemo, 15);
            CreateButton(panel.transform, "Reset", new Vector2(410f, -94f), new Vector2(138f, 46f), AccentDanger, () => controller.ExecuteButtonReset(), 15);
            CreateButton(panel.transform, "Left", new Vector2(96f, -148f), new Vector2(72f, 40f), Header, () => controller.MovePreferredObject(Vector3.left, 0.12f), 13);
            CreateButton(panel.transform, "Right", new Vector2(174f, -148f), new Vector2(72f, 40f), Header, () => controller.MovePreferredObject(Vector3.right, 0.12f), 13);
            CreateButton(panel.transform, "Back", new Vector2(252f, -148f), new Vector2(72f, 40f), Header, () => controller.MovePreferredObject(Vector3.back, 0.12f), 13);
            CreateButton(panel.transform, "Fwd", new Vector2(330f, -148f), new Vector2(72f, 40f), Header, () => controller.MovePreferredObject(Vector3.forward, 0.12f), 13);
            CreateButton(panel.transform, "Rot L", new Vector2(408f, -148f), new Vector2(72f, 40f), AccentBlue, () => controller.RotatePreferredObject(-15f), 13);
            CreateButton(panel.transform, "Rot R", new Vector2(486f, -148f), new Vector2(72f, 40f), AccentBlue, () => controller.RotatePreferredObject(15f), 13);

            MakePanel(panel.transform, "StatusPanel", new Color(1f, 1f, 1f, 0.72f), new Vector2(1108f, 104f), new Vector2(0f, -316f));
            CreateLabel(panel.transform, "STATUS", new Vector2(-500f, -276f), new Vector2(150f, 24f), 14, FontStyles.Bold, TextAlignmentOptions.Left, AccentCoral);
            statusText = CreateLabel(panel.transform, "Stable demo initializing...", new Vector2(0f, -326f), new Vector2(1020f, 64f), 14, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextPrimary);
        }

        private void SubmitPrompt()
        {
            controller.ExecutePrompt(promptInput != null ? promptInput.text : string.Empty, out _);
        }

        private void CreateShape(StableDemoShape shape)
        {
            if (!TryReadCount(out int count))
                return;

            controller.ExecuteButtonCreate(shape, count);
        }

        private void SetCount(int count)
        {
            if (countInput != null)
                countInput.text = Mathf.Clamp(count, 1, StableCommandParser.MaxSupportedCount).ToString();
        }

        private void IncrementCount()
        {
            if (!TryReadCount(out int count))
                count = 1;
            SetCount(count + 1);
        }

        private void DecrementCount()
        {
            if (!TryReadCount(out int count))
                count = 1;
            SetCount(count - 1);
        }

        private bool TryReadCount(out int count)
        {
            count = 1;
            if (countInput == null || string.IsNullOrWhiteSpace(countInput.text))
                return true;

            if (int.TryParse(countInput.text, out int parsedCount) && parsedCount >= 1 && parsedCount <= StableCommandParser.MaxSupportedCount)
            {
                count = parsedCount;
                return true;
            }

            SetStatus($"Invalid button count. Use 1-{StableCommandParser.MaxSupportedCount}.");
            return false;
        }

        private Canvas CreateCanvas(string name, Transform parent, Vector2 size, float scale)
        {
            GameObject go = new GameObject(name);
            Transform canvasParent = camera != null ? camera.transform : parent;
            if (canvasParent != null)
                go.transform.SetParent(canvasParent, worldPositionStays: false);
            SetLayer(go);

            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;

            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 120f;

            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.localScale = Vector3.one * scale;
            return canvas;
        }

        private void AttachCanvasToCamera(Canvas canvas, Vector3 localPosition, float localScale)
        {
            if (canvas == null || camera == null)
                return;

            Transform canvasTransform = canvas.transform;
            if (canvasTransform.parent != camera.transform)
                canvasTransform.SetParent(camera.transform, worldPositionStays: false);

            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            canvasTransform.localPosition = localPosition;
            canvasTransform.localRotation = Quaternion.identity;
            canvasTransform.localScale = Vector3.one * localScale;
        }

        private GameObject MakePanel(Transform parent, string name, Color color, Vector2 size, Vector2 anchoredPosition)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            SetLayer(go);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = anchoredPosition;

            Image image = go.AddComponent<Image>();
            image.color = color;
            Sprite sprite = Resources.Load<Sprite>("UI/Skin/UISprite");
            if (sprite != null)
            {
                image.sprite = sprite;
                image.type = Image.Type.Sliced;
            }

            if (color.a > 0.01f)
                AddSoftShadow(go, name.Contains("Main") ? 0.16f : 0.07f, name.Contains("Main") ? -8f : -3f);

            return go;
        }

        private TMP_InputField CreateInput(Transform parent, string name, string placeholder, Vector2 anchoredPosition, Vector2 size, int fontSize)
        {
            GameObject go = MakePanel(parent, name, Input, size, anchoredPosition);
            TMP_InputField input = go.AddComponent<TMP_InputField>();

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(go.transform, false);
            SetLayer(viewport);
            RectTransform viewportRect = viewport.AddComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = new Vector2(14f, 5f);
            viewportRect.offsetMax = new Vector2(-14f, -5f);
            viewport.AddComponent<RectMask2D>();

            TextMeshProUGUI text = CreateInputText(viewport.transform, "Text", string.Empty, fontSize, TextPrimary);
            TextMeshProUGUI hint = CreateInputText(viewport.transform, "Placeholder", placeholder, fontSize, new Color(0.56f, 0.54f, 0.58f, 0.78f));
            hint.fontStyle = FontStyles.Italic;

            input.textViewport = viewportRect;
            input.textComponent = text;
            input.placeholder = hint;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.shouldHideMobileInput = false;
            return input;
        }

        private TextMeshProUGUI CreateInputText(Transform parent, string name, string text, int fontSize, Color color)
        {
            TextMeshProUGUI label = CreateLabel(parent, text, Vector2.zero, Vector2.zero, fontSize, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, color);
            label.name = name;
            RectTransform rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return label;
        }

        private Button CreateButton(Transform parent, string label, Vector2 anchoredPosition, Vector2 size, Color color, UnityEngine.Events.UnityAction action, int fontSize)
        {
            GameObject go = MakePanel(parent, label + "_Button", color, size, anchoredPosition);
            Button button = go.AddComponent<Button>();
            Image image = go.GetComponent<Image>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);

            ColorBlock colors = button.colors;
            colors.normalColor = color;
            colors.highlightedColor = Lighten(color, 0.11f);
            colors.pressedColor = Darken(color, 0.18f);
            colors.selectedColor = colors.highlightedColor;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            TextMeshProUGUI text = CreateLabel(go.transform, label, Vector2.zero, size, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, GetReadableButtonTextColor(color));
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return button;
        }

        private TextMeshProUGUI CreateLabel(Transform parent, string text, Vector2 anchoredPosition, Vector2 size, int fontSize, FontStyles style, TextAlignmentOptions alignment, Color color)
        {
            GameObject go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            SetLayer(go);
            TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.color = color;
            label.alignment = alignment;
            label.enableWordWrapping = true;
            RectTransform rect = label.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = anchoredPosition;
            return label;
        }

        private static void SetLayer(GameObject go)
        {
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0)
                go.layer = uiLayer;
        }

        private static void AddSoftShadow(GameObject target, float alpha, float yOffset)
        {
            Shadow shadow = target.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, alpha);
            shadow.effectDistance = new Vector2(0f, yOffset);
            shadow.useGraphicAlpha = true;
        }

        private static Color GetReadableButtonTextColor(Color background)
        {
            float luminance = background.r * 0.2126f + background.g * 0.7152f + background.b * 0.0722f;
            return luminance > 0.73f ? TextPrimary : Color.white;
        }

        private static Color Lighten(Color color, float amount)
        {
            return new Color(Mathf.Min(color.r + amount, 1f), Mathf.Min(color.g + amount, 1f), Mathf.Min(color.b + amount, 1f), color.a);
        }

        private static Color Darken(Color color, float amount)
        {
            return new Color(Mathf.Max(color.r - amount, 0f), Mathf.Max(color.g - amount, 0f), Mathf.Max(color.b - amount, 0f), color.a);
        }
    }
}
