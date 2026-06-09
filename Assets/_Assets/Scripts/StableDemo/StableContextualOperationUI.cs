using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace HoloLensApp.StableDemo
{
    public sealed class StableContextualOperationUI
    {
        private static readonly Color Panel = new Color(0.984f, 0.973f, 0.992f, 0.94f);
        private static readonly Color TextPrimary = new Color(0.29f, 0.282f, 0.298f, 1f);
        private static readonly Color TextSecondary = new Color(0.56f, 0.54f, 0.58f, 1f);
        private static readonly Color AccentMint = new Color(0.635f, 0.835f, 0.776f, 1f);
        private static readonly Color AccentBlue = new Color(0.45f, 0.66f, 0.92f, 1f);
        private static readonly Color AccentDanger = new Color(1f, 0.478f, 0.486f, 1f);

        private readonly StableDemoSceneController controller;
        private readonly Camera camera;
        private Canvas canvas;
        private TextMeshProUGUI statusLabel;
        private StableOverlapGroup currentGroup = StableOverlapGroup.Empty;
        private int currentSignature;
        private Vector3 smoothedPosition;
        private bool hasPosition;

        public StableContextualOperationUI(StableDemoSceneController controller, Camera camera)
        {
            this.controller = controller;
            this.camera = camera;
        }

        public void Build(Transform parent)
        {
            GameObject go = new GameObject("Stable_Contextual_Operation_UI");
            go.transform.SetParent(parent, worldPositionStays: false);
            SetLayer(go);

            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;

            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 120f;

            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(560f, 188f);
            rect.localScale = Vector3.one * 0.00105f;

            MakePanel(go.transform, "ContextPanel", Panel, new Vector2(560f, 188f), Vector2.zero);
            statusLabel = CreateLabel(go.transform, "Overlap group", new Vector2(0f, 48f), new Vector2(500f, 42f), 18, FontStyles.Bold, TextPrimary);
            CreateLabel(go.transform, "Context operations use selected/overlap targets", new Vector2(0f, 18f), new Vector2(500f, 28f), 13, FontStyles.Normal, TextSecondary);
            CreateButton(go.transform, "Birle\u015ftir", new Vector2(-170f, -42f), new Vector2(150f, 58f), AccentMint, () => Execute(StableDemoAction.Union));
            CreateButton(go.transform, "Kesi\u015fim", new Vector2(0f, -42f), new Vector2(150f, 58f), AccentBlue, () => Execute(StableDemoAction.Intersection));
            CreateButton(go.transform, "\u00c7\u0131kar", new Vector2(170f, -42f), new Vector2(150f, 58f), AccentDanger, () => Execute(StableDemoAction.Subtraction));

            Hide();
        }

        public void SetGroup(StableOverlapGroup group)
        {
            StableOverlapGroup next = group != null && group.IsValid ? group : StableOverlapGroup.Empty;
            int nextSignature = GetSignature(next);
            bool shouldShow = next.IsValid;

            if (canvas == null)
                return;

            if (!shouldShow)
            {
                Hide();
                return;
            }

            if (currentSignature != nextSignature)
            {
                currentGroup = next;
                currentSignature = nextSignature;
                hasPosition = false;
                if (statusLabel != null)
                {
                    string relation = next.HasPenetration ? "overlap" : "touch";
                    statusLabel.text = $"{next.Count} object {relation} group";
                }
            }
            else
            {
                currentGroup = next;
            }

            if (!canvas.gameObject.activeSelf)
                canvas.gameObject.SetActive(true);

            Position();
        }

        public void Hide()
        {
            currentGroup = StableOverlapGroup.Empty;
            currentSignature = 0;
            hasPosition = false;
            if (canvas != null && canvas.gameObject.activeSelf)
                canvas.gameObject.SetActive(false);
        }

        public void Position()
        {
            if (canvas == null || camera == null || currentGroup == null || !currentGroup.IsValid)
                return;

            Vector3 target = currentGroup.Center + Vector3.up * (currentGroup.Bounds.extents.y + 0.34f);
            if (!hasPosition)
            {
                smoothedPosition = target;
                hasPosition = true;
            }
            else
            {
                smoothedPosition = Vector3.Lerp(smoothedPosition, target, 1f - Mathf.Exp(-10f * Time.deltaTime));
            }

            canvas.transform.position = smoothedPosition;
            Vector3 lookDirection = smoothedPosition - camera.transform.position;
            if (lookDirection.sqrMagnitude > 0.001f)
                canvas.transform.rotation = Quaternion.LookRotation(lookDirection, Vector3.up);
        }

        private void Execute(StableDemoAction action)
        {
            controller.ExecuteContextualOperation(action);
            Hide();
        }

        private static int GetSignature(StableOverlapGroup group)
        {
            if (group == null || !group.IsValid)
                return 0;

            int hash = 17;
            for (int i = 0; i < group.Objects.Count; i++)
                hash = hash * 31 + (group.Objects[i] != null ? group.Objects[i].StableId : 0);
            return hash;
        }

        private static GameObject MakePanel(Transform parent, string name, Color color, Vector2 size, Vector2 anchoredPosition)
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

            Shadow shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.14f);
            shadow.effectDistance = new Vector2(0f, -5f);
            shadow.useGraphicAlpha = true;
            return go;
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string text, Vector2 anchoredPosition, Vector2 size, int fontSize, FontStyles style, Color color)
        {
            GameObject go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            SetLayer(go);
            TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            RectTransform rect = label.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = anchoredPosition;
            return label;
        }

        private static Button CreateButton(Transform parent, string label, Vector2 anchoredPosition, Vector2 size, Color color, UnityEngine.Events.UnityAction action)
        {
            GameObject go = MakePanel(parent, label + "_Button", color, size, anchoredPosition);
            Button button = go.AddComponent<Button>();
            Image image = go.GetComponent<Image>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);

            ColorBlock colors = button.colors;
            colors.normalColor = color;
            colors.highlightedColor = new Color(Mathf.Min(color.r + 0.1f, 1f), Mathf.Min(color.g + 0.1f, 1f), Mathf.Min(color.b + 0.1f, 1f), color.a);
            colors.pressedColor = new Color(color.r * 0.82f, color.g * 0.82f, color.b * 0.82f, color.a);
            colors.selectedColor = colors.highlightedColor;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            TextMeshProUGUI text = CreateLabel(go.transform, label, Vector2.zero, size, 17, FontStyles.Bold, Color.white);
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return button;
        }

        private static void SetLayer(GameObject go)
        {
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0)
                go.layer = uiLayer;
        }
    }
}
