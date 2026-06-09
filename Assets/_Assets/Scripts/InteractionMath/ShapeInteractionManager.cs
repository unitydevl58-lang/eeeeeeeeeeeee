using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using HoloLensApp.Interaction.CSG;
using HoloLensApp.Interaction.Snapping;

namespace HoloLensApp.Interaction.Math
{
    /// <summary>
    /// ShapeInteractionManager — AABB tabanlı Wong Form Etkileşim Durum Makinesi.
    ///
    /// Tasarım Kararları (Doğrusal Düşünce):
    ///
    ///  - autoCreateIntersectionOnPenetration = FALSE (varsayılan).
    ///    Otomatik birleştirme KULLANICININ kararı olmadan gerçekleşmemeli.
    ///    Kullanıcı yalnızca "Birleştir" butonuna tıklayarak birleştirme yapar.
    ///
    ///  - Birleştir butonu yalnızca BİR ADET gösterilir. Cluster ID (hash)
    ///    değişmediği sürece yeni buton spawn edilmez — yığılma yok.
    ///
    ///  - Cluster tespiti sadece "grab bırakma" anında tetiklenir,
    ///    periyodik Update döngüsünde değil.
    ///
    ///  - Cluster: aynı anda birbirine dokunan (Touching) veya nüfuz eden
    ///    (Penetration) objelerin BFS kümesi.
    /// </summary>
    public class ShapeInteractionManager : MonoBehaviour
    {
        public static ShapeInteractionManager Instance { get; private set; }

        public event Action<GameObject, GameObject, WongInteractionState> InteractionStateChanged;

        // ── Inspector ────────────────────────────────────────────────────────

        [Header("Detection")]
        [Tooltip("Wong state çifti taraması kaç saniyede bir yapılsın? (CPU tasarrufu)")]
        [SerializeField] private float evaluationIntervalSeconds = 0.5f;

        [Tooltip("KESİNLİKLE KAPALI bırakın. Açılırsa nesneler otomatik birleşir!")]
        [SerializeField] private bool autoCreateIntersectionOnPenetration = false;

        [Tooltip("Otomatik AABB kesişim hacminin minimum eşiği (autoCreate açıksa).")]
        [SerializeField] private float minAutoIntersectionVolume = 0.002f;

        [Tooltip("Aynı çift için otomatik intersect ne sıklıkta tekrar çalışabilir (saniye).")]
        [SerializeField] private float autoIntersectionCooldownSeconds = 3f;

        [Header("Union Button")]
        [Tooltip("Birleştir butonu cluster ayrıştıktan kaç saniye sonra yok olsun?")]
        [SerializeField] private float unionButtonLifetime = 8f;

        [Tooltip("Cluster için yalnızca gerçek nüfuz (Penetration) şart. " +
                 "TRUE = Touching de yeterli (daha hassas, yanlış tetiklenebilir).")]
        [SerializeField] private bool includeTouchingInCluster = false;

        [Header("References")]
        [SerializeField] private CSGFormManager csgFormManager;

        // ── Internal state ────────────────────────────────────────────────────

        private readonly List<FormInteractable> _trackedForms   = new List<FormInteractable>(32);
        private readonly Dictionary<ulong, WongInteractionState> _pairStates =
            new Dictionary<ulong, WongInteractionState>(64);
        private readonly Dictionary<ulong, float> _lastAutoIntersectionTimes =
            new Dictionary<ulong, float>(16);
        private readonly Dictionary<FormInteractable, UnityAction<SelectEnterEventArgs>> _selectEnteredHandlers =
            new Dictionary<FormInteractable, UnityAction<SelectEnterEventArgs>>(32);
        private readonly Dictionary<FormInteractable, UnityAction<SelectExitEventArgs>> _selectExitedHandlers =
            new Dictionary<FormInteractable, UnityAction<SelectExitEventArgs>>(32);

        // Bir buton tutulur. Aynı cluster ID tekrar gelirse yeni buton spawn edilmez.
        private GameObject _activeUnionButton;
        private int        _activeClusterHash;   // 0 = no button shown
        private Coroutine  _buttonLifetimeRoutine;

        private float _nextEvaluationTime;

        // ── Lifecycle ─────────────────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            if (csgFormManager == null)
                csgFormManager = CSGFormManager.Instance ?? FindAnyObjectByType<CSGFormManager>();
        }

        private void OnDestroy()
        {
            DetachAllGrabListeners();
            HideUnionButton();

            if (Instance == this) Instance = null;
        }

        private void OnEnable()
        {
            RefreshTrackedForms();
        }

        /// <summary>
        /// Periyodik durum makinesi — sadece Wong state değişikliklerini takip eder,
        /// otomatik eylem YAPMAZ (autoCreate kapalıysa).
        /// </summary>
        private void Update()
        {
            if (Time.unscaledTime < _nextEvaluationTime) return;
            _nextEvaluationTime = Time.unscaledTime + evaluationIntervalSeconds;
            EvaluateAllTrackedPairs();
        }

        // ── Public API ─────────────────────────────────────────────────────────

        public void RegisterForm(FormInteractable form)
        {
            if (form == null) return;

            if (!_trackedForms.Contains(form))
                _trackedForms.Add(form);

            AttachGrabListeners(form);
        }

        public void UnregisterForm(FormInteractable form)
        {
            if (form == null) return;

            DetachGrabListeners(form);
            _trackedForms.Remove(form);
        }

        public void RefreshTrackedForms()
        {
            DetachAllGrabListeners();
            _trackedForms.Clear();

            FormInteractable[] found = FindObjectsByType<FormInteractable>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < found.Length; i++)
                RegisterForm(found[i]);
        }

        private void AttachGrabListeners(FormInteractable form)
        {
            if (form == null || form.GrabInteractable == null)
                return;

            if (!_selectEnteredHandlers.ContainsKey(form))
            {
                UnityAction<SelectEnterEventArgs> onEntered = _ => OnFormGrabbed(form);
                _selectEnteredHandlers.Add(form, onEntered);
                form.GrabInteractable.selectEntered.AddListener(onEntered);
            }

            if (!_selectExitedHandlers.ContainsKey(form))
            {
                UnityAction<SelectExitEventArgs> onExited = _ => OnFormReleased(form);
                _selectExitedHandlers.Add(form, onExited);
                form.GrabInteractable.selectExited.AddListener(onExited);
            }
        }

        private void DetachGrabListeners(FormInteractable form)
        {
            if (form == null)
                return;

            if (_selectEnteredHandlers.TryGetValue(form, out UnityAction<SelectEnterEventArgs> onEntered))
            {
                if (form.GrabInteractable != null)
                    form.GrabInteractable.selectEntered.RemoveListener(onEntered);

                _selectEnteredHandlers.Remove(form);
            }

            if (_selectExitedHandlers.TryGetValue(form, out UnityAction<SelectExitEventArgs> onExited))
            {
                if (form.GrabInteractable != null)
                    form.GrabInteractable.selectExited.RemoveListener(onExited);

                _selectExitedHandlers.Remove(form);
            }
        }

        private void DetachAllGrabListeners()
        {
            for (int i = _trackedForms.Count - 1; i >= 0; i--)
                DetachGrabListeners(_trackedForms[i]);

            _selectEnteredHandlers.Clear();
            _selectExitedHandlers.Clear();
        }

        public void EvaluateAllTrackedPairs()
        {
            int count = _trackedForms.Count;
            for (int i = 0; i < count; i++)
            {
                FormInteractable a = _trackedForms[i];
                if (a == null) continue;

                for (int j = i + 1; j < count; j++)
                {
                    FormInteractable b = _trackedForms[j];
                    if (b == null) continue;

                    WongInteractionState state = EvaluatePair(a.gameObject, b.gameObject);
                    ulong key = PairKey(RuntimeHelpers.GetHashCode(a), RuntimeHelpers.GetHashCode(b));

                    if (!_pairStates.TryGetValue(key, out WongInteractionState previous) || previous != state)
                    {
                        _pairStates[key] = state;
                        ApplyVisualState(a, b, state);
                        InteractionStateChanged?.Invoke(a.gameObject, b.gameObject, state);

                        if (autoCreateIntersectionOnPenetration && state == WongInteractionState.Penetration)
                            TryCreateRuntimeIntersection(a.gameObject, b.gameObject, key);
                    }
                }
            }
        }

        // ── Form grab/release callbacks ────────────────────────────────────────

        private void OnFormGrabbed(FormInteractable form)
        {
            // Kullanıcı bir nesne tutmaya başladığında butonu gizle
            HideUnionButton();
        }

        private void OnFormReleased(FormInteractable form)
        {
            // Snap tamamlansın diye bir frame bekle, sonra cluster tespiti yap
            StartCoroutine(EvaluateClusterNextFrame(form));
        }

        private IEnumerator EvaluateClusterNextFrame(FormInteractable form)
        {
            yield return null; // 1 frame: GridSnapper'ın SnapToGrid coroutine'i başlasın
            yield return null; // 1 frame daha: pozisyon settle etsin

            List<FormInteractable> cluster = DetectCluster(form);

            if (cluster.Count < 2)
            {
                HideUnionButton();
                yield break;
            }

            // Aynı cluster zaten gösteriliyorsa buton yeniden spawn etme
            int clusterHash = ComputeClusterHash(cluster);
            if (clusterHash == _activeClusterHash && _activeUnionButton != null)
            {
                RestartButtonLifetime();
                yield break;
            }

            ShowUnionButton(cluster, clusterHash);
        }

        // ── Cluster detection (BFS) ────────────────────────────────────────────

        /// <summary>
        /// BFS ile birbirine temas eden / nüfuz eden tüm FormInteractable'ları bulur.
        /// includeTouchingInCluster = true ise Touching da cluster'a dahil edilir.
        /// </summary>
        private List<FormInteractable> DetectCluster(FormInteractable startForm)
        {
            var visited = new HashSet<FormInteractable>();
            var queue   = new Queue<FormInteractable>();

            queue.Enqueue(startForm);
            visited.Add(startForm);

            while (queue.Count > 0)
            {
                FormInteractable current = queue.Dequeue();

                foreach (FormInteractable other in _trackedForms)
                {
                    if (other == null || visited.Contains(other)) continue;

                    WongInteractionState state = EvaluatePairStatic(current.gameObject, other.gameObject);
                    bool shouldJoin = state == WongInteractionState.Penetration
                                  || (includeTouchingInCluster && state == WongInteractionState.Touching);

                    if (shouldJoin)
                    {
                        visited.Add(other);
                        queue.Enqueue(other);
                    }
                }
            }

            return new List<FormInteractable>(visited);
        }

        /// <summary>
        /// Cluster kimliği: üye obje instance ID'lerinin XOR hash'i.
        /// Üyeler değişmezse hash değişmez → gereksiz respawn yok.
        /// </summary>
        private static int ComputeClusterHash(List<FormInteractable> cluster)
        {
            int hash = 0;
            for (int i = 0; i < cluster.Count; i++)
            {
                if (cluster[i] != null)
                    hash ^= cluster[i].gameObject.GetInstanceID();
            }
            return hash;
        }

        // ── Union Button UI ────────────────────────────────────────────────────

        private void HideUnionButton()
        {
            if (_buttonLifetimeRoutine != null)
            {
                StopCoroutine(_buttonLifetimeRoutine);
                _buttonLifetimeRoutine = null;
            }

            if (_activeUnionButton != null)
            {
                Destroy(_activeUnionButton);
                _activeUnionButton = null;
            }

            _activeClusterHash = 0;
        }

        private void RestartButtonLifetime()
        {
            if (_buttonLifetimeRoutine != null)
                StopCoroutine(_buttonLifetimeRoutine);

            _buttonLifetimeRoutine = StartCoroutine(ButtonLifetimeRoutine());
        }

        private IEnumerator ButtonLifetimeRoutine()
        {
            yield return new WaitForSeconds(unionButtonLifetime);
            HideUnionButton();
        }

        private void ShowUnionButton(List<FormInteractable> cluster, int clusterHash)
        {
            HideUnionButton();

            _activeClusterHash = clusterHash;

            // ── Cluster merkezi ve üst noktası ────────────────────────────────
            float   maxY      = float.MinValue;
            Vector3 centerPos = Vector3.zero;

            for (int i = 0; i < cluster.Count; i++)
            {
                Bounds b = GetWorldBounds(cluster[i].gameObject);
                if (b.max.y > maxY) maxY = b.max.y;
                centerPos += b.center;
            }
            centerPos /= cluster.Count;

            Vector3 spawnPos = new Vector3(centerPos.x, maxY + 0.20f, centerPos.z);

            // ── World-Space Canvas (TEK ADET) ─────────────────────────────────
            GameObject canvasGO = new GameObject("_UnionPrompt");
            canvasGO.transform.position = spawnPos;

            Canvas canvas         = canvasGO.AddComponent<Canvas>();
            canvas.renderMode     = RenderMode.WorldSpace;
            canvas.worldCamera    = Camera.main;  // eventler için şart

            // XR ray ile etkileşim için TrackedDeviceGraphicRaycaster
            canvasGO.AddComponent<TrackedDeviceGraphicRaycaster>();
            canvasGO.AddComponent<Billboard>();    // Kameraya baksın

            RectTransform canvasRect = canvasGO.GetComponent<RectTransform>();
            canvasRect.sizeDelta  = new Vector2(280, 90);
            canvasRect.localScale = Vector3.one * 0.0018f;

            // ── Panel ─────────────────────────────────────────────────────────
            GameObject panelGO = new GameObject("Panel");
            panelGO.transform.SetParent(canvasGO.transform, false);

            Image panelImg = panelGO.AddComponent<Image>();
            panelImg.color = new Color(0.06f, 0.08f, 0.20f, 0.95f);

            RectTransform panelRect = panelGO.GetComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;

            // Köşe yumuşatma (sprite yoksa atla)
            Sprite rounded = Resources.Load<Sprite>("UI/Skin/UISprite");
            if (rounded != null)
            {
                panelImg.sprite = rounded;
                panelImg.type   = Image.Type.Sliced;
            }

            // ── Buton ─────────────────────────────────────────────────────────
            GameObject btnGO = new GameObject("UnionBtn");
            btnGO.transform.SetParent(canvasGO.transform, false);

            Image btnImg  = btnGO.AddComponent<Image>();
            btnImg.color  = new Color(0.15f, 0.70f, 1.0f, 1f); // canlı mavi

            Button btn         = btnGO.AddComponent<Button>();
            ColorBlock cb      = btn.colors;
            cb.normalColor     = new Color(0.15f, 0.70f, 1.0f, 1f);
            cb.highlightedColor= new Color(0.30f, 0.88f, 1.0f, 1f);
            cb.pressedColor    = new Color(0.05f, 0.45f, 0.75f, 1f);
            cb.fadeDuration    = 0.1f;
            btn.colors         = cb;

            RectTransform btnRect = btnGO.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.04f, 0.08f);
            btnRect.anchorMax = new Vector2(0.96f, 0.92f);
            btnRect.offsetMin = Vector2.zero;
            btnRect.offsetMax = Vector2.zero;

            // ── İkon + etiket ─────────────────────────────────────────────────
            Font arial = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // İkon
            AddLabel(btnGO.transform, "Icon", "\u25C6", arial, 28, FontStyle.Normal,
                     new Vector2(0f, 0f), new Vector2(0.22f, 1f), Color.white, TextAnchor.MiddleCenter);

            // Metin: "Birleştir"
            AddLabel(btnGO.transform, "Label", "Birleştir", arial, 26, FontStyle.Bold,
                     new Vector2(0.22f, 0f), Vector2.one, Color.white, TextAnchor.MiddleLeft);

            // ── Sayaç badge ───────────────────────────────────────────────────
            GameObject badgeGO = new GameObject("CountBadge");
            badgeGO.transform.SetParent(canvasGO.transform, false);

            Image badgeBg   = badgeGO.AddComponent<Image>();
            badgeBg.color   = new Color(1f, 0.55f, 0.05f, 1f); // turuncu

            RectTransform badgeRect = badgeGO.GetComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0.5f, 1f);
            badgeRect.anchorMax = new Vector2(0.5f, 1f);
            badgeRect.pivot     = new Vector2(0.5f, 0f);
            badgeRect.sizeDelta = new Vector2(120f, 26f);
            badgeRect.anchoredPosition = new Vector2(0f, 3f);

            AddLabel(badgeGO.transform, "BadgeTxt",
                     $"{cluster.Count} obje seçili", arial, 16, FontStyle.Bold,
                     Vector2.zero, Vector2.one, Color.white, TextAnchor.MiddleCenter);

            // ── Click listener ────────────────────────────────────────────────
            // cluster listesini closure'a al — GC kabul edilebilir, yalnızca tıklamada tetiklenir
            List<FormInteractable> capturedCluster = new List<FormInteractable>(cluster);
            btn.onClick.AddListener(() => OnUnionClicked(capturedCluster));

            _activeUnionButton = canvasGO;
            RestartButtonLifetime();

            Debug.Log($"[ShapeInteractionManager] Union button shown for {cluster.Count} objects (hash={clusterHash}).");
        }

        private static void AddLabel(
            Transform parent, string name, string text, Font font,
            int fontSize, FontStyle style,
            Vector2 anchorMin, Vector2 anchorMax,
            Color color, TextAnchor alignment)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);

            Text t         = go.AddComponent<Text>();
            t.text         = text;
            t.font         = font;
            t.fontSize     = fontSize;
            t.fontStyle    = style;
            t.color        = color;
            t.alignment    = alignment;

            RectTransform r = go.GetComponent<RectTransform>();
            r.anchorMin    = anchorMin;
            r.anchorMax    = anchorMax;
            r.offsetMin    = new Vector2(4f, 0f);
            r.offsetMax    = new Vector2(-4f, 0f);
        }

        private void OnUnionClicked(List<FormInteractable> cluster)
        {
            HideUnionButton();

            if (csgFormManager == null)
            {
                Debug.LogError("[ShapeInteractionManager] CSGFormManager null — union iptal.");
                return;
            }

            var gameObjects = new List<GameObject>(cluster.Count);
            for (int i = 0; i < cluster.Count; i++)
                if (cluster[i] != null) gameObjects.Add(cluster[i].gameObject);

            if (gameObjects.Count == 2)
            {
                Debug.Log($"[ShapeInteractionManager] Union button target pair: '{gameObjects[0].name}' + '{gameObjects[1].name}'.");
                RequestCSG(gameObjects[0], gameObjects[1], CSGOperationType.Union);
                return;
            }

            Debug.Log($"[ShapeInteractionManager] Union button multi-target count: {gameObjects.Count}.");
            csgFormManager.ProcessMultiUnionAsync(gameObjects);
        }

        // ── Wong state evaluation ──────────────────────────────────────────────

        public WongInteractionState EvaluatePair(GameObject objA, GameObject objB)
            => EvaluatePairStatic(objA, objB);

        public static WongInteractionState EvaluatePairStatic(GameObject objA, GameObject objB)
        {
            if (objA == null || objB == null) return WongInteractionState.Unknown;
            return ClassifyWongState(GetWorldBounds(objA), GetWorldBounds(objB));
        }

        public static WongInteractionState ClassifyWongState(Bounds a, Bounds b)
        {
            FormalInteractionState f = WongMathUtility.DetectInteractionState(a, b);
            switch (f)
            {
                case FormalInteractionState.Coinciding:
                    return WongInteractionState.Coinciding;
                case FormalInteractionState.Encapsulation:
                case FormalInteractionState.Penetration:
                    return WongInteractionState.Penetration;
                case FormalInteractionState.Touching:
                    return WongInteractionState.Touching;
                default:
                    return WongInteractionState.Detachment;
            }
        }

        // ── Volume utilities (public — WongMathUtility delegasyonu) ───────────

        public static bool  BoundsAreTouching(Bounds a, Bounds b)
            => WongMathUtility.DetectInteractionState(a, b, MathUtilities.Epsilon) == FormalInteractionState.Touching;

        public static float CalculateUnionVolume(Bounds a, Bounds b)
            => WongMathUtility.CalculateUnionVolume(a, b);

        public static float CalculateIntersectionVolume(Bounds a, Bounds b)
            => WongMathUtility.CalculateIntersectionVolume(a, b);

        public static float CalculateSubtractionVolume(Bounds main, Bounds subtractor)
            => WongMathUtility.CalculateSubtractionVolume(main, subtractor);

        // ── CSG dispatch ──────────────────────────────────────────────────────

        public void RequestCSG(GameObject objA, GameObject objB, CSGOperationType operation)
        {
            if (csgFormManager == null)
            {
                Debug.LogError("[ShapeInteractionManager] CSGFormManager null.");
                return;
            }
            csgFormManager.ProcessCSGOperation(objA, objB, operation, destroyOperands: true);
        }

        public void RequestCSGForWongState(GameObject objA, GameObject objB, WongInteractionState state)
        {
            switch (state)
            {
                case WongInteractionState.Union:
                    RequestCSG(objA, objB, CSGOperationType.Union);       break;
                case WongInteractionState.Intersection:
                    RequestCSG(objA, objB, CSGOperationType.Intersection); break;
                case WongInteractionState.Subtraction:
                    RequestCSG(objA, objB, CSGOperationType.Subtraction);  break;
                default:
                    Debug.LogWarning($"[ShapeInteractionManager] '{state}' CSG'ye maplanamaz."); break;
            }
        }

        // ── Visual state ──────────────────────────────────────────────────────

        private void ApplyVisualState(FormInteractable a, FormInteractable b, WongInteractionState state)
        {
            a?.ApplyWongHighlight(state);
            b?.ApplyWongHighlight(state);
        }

        // ── Auto-intersection (opsiyonel, varsayılan KAPALI) ──────────────────

        private void TryCreateRuntimeIntersection(GameObject objA, GameObject objB, ulong pairKey)
        {
            if (objA == null || objB == null) return;
            if (IsIntersectionResult(objA) || IsIntersectionResult(objB)) return;

            if (_lastAutoIntersectionTimes.TryGetValue(pairKey, out float last) &&
                Time.unscaledTime - last < autoIntersectionCooldownSeconds)
                return;

            Bounds bA = GetWorldBounds(objA);
            Bounds bB = GetWorldBounds(objB);
            if (WongMathUtility.CalculateIntersectionVolume(bA, bB) < minAutoIntersectionVolume)
                return;

            GeometryManager gm = FindAnyObjectByType<GeometryManager>();
            if (gm != null && gm.CreateIntersectionResultFromOverlap(objA, objB))
                _lastAutoIntersectionTimes[pairKey] = Time.unscaledTime;
        }

        // ── Bounds helper ─────────────────────────────────────────────────────

        public static Bounds GetWorldBounds(GameObject obj)
        {
            Bounds b     = new Bounds(obj.transform.position, Vector3.zero);
            bool   found = false;

            Renderer[] rends = obj.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                if (!found) { b = rends[i].bounds; found = true; }
                else          b.Encapsulate(rends[i].bounds);
            }

            Collider[] cols = obj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null) continue;
                if (!found) { b = cols[i].bounds; found = true; }
                else          b.Encapsulate(cols[i].bounds);
            }

            return found ? b : new Bounds(obj.transform.position, Vector3.one * 0.1f);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static bool IsIntersectionResult(GameObject obj)
            => obj != null && obj.name.StartsWith("CSG_Intersection", StringComparison.Ordinal);

        private static ulong PairKey(int a, int b)
        {
            int lo = a < b ? a : b;
            int hi = a < b ? b : a;
            return ((ulong)(uint)lo << 32) | (uint)hi;
        }
    }
}
