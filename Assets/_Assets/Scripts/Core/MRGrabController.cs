using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// MRGrabController — Keyboard (G) and XR proximity grab controller.
///
/// Design rules:
///   - G key ONLY grabs the nearest XRGrabInteractable. It NEVER spawns objects.
///   - On grab  : isKinematic=true, colliders→trigger, layer→IgnoreRaycast.
///   - On release: restore all original state, zero velocities.
///   - One object held at a time per keyboard; independent from XR hand grabs.
///   - All grab state is stored in a flat struct — zero GC per frame.
/// </summary>
[DefaultExecutionOrder(-100)]
public sealed class MRGrabController : MonoBehaviour
{
    // ─────────────────────────────────────────────────────────────────────────
    #region Singleton

    public static MRGrabController Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    #endregion

    // ─────────────────────────────────────────────────────────────────────────
    #region Inspector

    [Header("Keyboard Grab — Search")]
    [Tooltip("Sphere radius around the camera to search for grabbable objects.")]
    [SerializeField, Min(0.1f)] private float searchRadius = 5f;
    [SerializeField, Min(0.1f)] private float fallbackNearestRadius = 1.75f;

    [Tooltip("Minimum dot product with camera forward. 0.5 = ±60° cone in front.")]
    [SerializeField, Range(0f, 1f)] private float forwardDotMin = 0.4f;

    [Header("Keyboard Grab — Hold")]
    [Tooltip("Default hold distance from camera when grabbed.")]
    [SerializeField, Min(0.1f)] private float holdDistance = 0.9f;

    [Tooltip("Lerp speed for smoothly following the virtual hold point.")]
    [SerializeField, Range(1f, 40f)] private float lerpSpeed = 16f;

    [Tooltip("Mouse scroll step in meters for push/pull while holding.")]
    [SerializeField, Min(0.01f)] private float scrollStep = 0.18f;

    [SerializeField] private float minHoldDistance = 0.3f;
    [SerializeField] private float maxHoldDistance = 12f;

    #endregion

    // ─────────────────────────────────────────────────────────────────────────
    #region Internal state (zero-allocation struct)

    private struct GrabState
    {
        public XRGrabInteractable Interactable;
        public Rigidbody          Rb;
        public bool               WasKinematic;
        public bool               UsedGravity;
        public int                OriginalLayer;
        public bool               OriginalThrowOnDetach;
        public bool               WasXRIEnabled;        // XRI devre dışı bırakılmadan önceki durum
        // per-collider trigger flags — max 16 children covers all cases
        public int                ColliderCount;
        public Collider[]         Colliders;
        public bool[]             WasTrigger;

        public bool IsActive => Interactable != null;

        public void Reset()
        {
            Interactable  = null;
            Rb            = null;
            ColliderCount = 0;
            WasXRIEnabled = false;
        }
    }

    private GrabState      _kb;                         // keyboard grab state
    private Transform      _virtualAnchor;              // parented to camera
    private float          _currentHoldDist;
    private Coroutine      _lerpRoutine;

    // Pre-allocated arrays — never reallocate per frame
    private readonly Collider[]             _overlapBuffer  = new Collider[64];
    private readonly Collider[]             _colliderBuffer = new Collider[16];
    private readonly bool[]                 _triggerBuffer  = new bool[16];

    // XRI-driven grabs tracked for IsGrabbed() queries
    private readonly HashSet<XRGrabInteractable> _xriActiveGrabs = new HashSet<XRGrabInteractable>();

    #endregion

    // ─────────────────────────────────────────────────────────────────────────
    #region Public API

    /// <summary>Returns true if <paramref name="obj"/> is currently held by any grab method.</summary>
    public static bool IsGrabbed(GameObject obj)
    {
        if (Instance == null || obj == null) return false;
        if (Instance._kb.IsActive && Instance._kb.Interactable.gameObject == obj) return true;
        var xri = obj.GetComponent<XRGrabInteractable>();
        return xri != null && (xri.isSelected || Instance._xriActiveGrabs.Contains(xri));
    }

    /// <summary>Toggle grab from external UI buttons.</summary>
    public static void TriggerGrab()
    {
        if (Instance == null) return;
        if (Instance._kb.IsActive)
            Instance.ReleaseKeyboard();
        else
            Instance.GrabNearest();
    }

    #endregion

    // ─────────────────────────────────────────────────────────────────────────
    #region Unity lifecycle

    private void Start()
    {
        // Create the virtual anchor once — it is parented to the camera and
        // drives where the held object should move toward.
        Camera cam = Camera.main;
        if (cam == null)
        {
            Debug.LogError("[MRGrabController] Main camera not found. Keyboard grab disabled.");
            enabled = false;
            return;
        }

        _virtualAnchor = new GameObject("_KB_GrabAnchor").transform;
        _virtualAnchor.SetParent(cam.transform, worldPositionStays: false);
        _virtualAnchor.localRotation = Quaternion.identity;
        _currentHoldDist = holdDistance;
        _virtualAnchor.localPosition = new Vector3(0f, 0f, _currentHoldDist);
    }

    private void OnDestroy()
    {
        if (_virtualAnchor != null)
            Destroy(_virtualAnchor.gameObject);

        if (_kb.IsActive) ForceRelease();
    }

    private void Update()
    {
        if (Keyboard.current == null) return;

        // ── G key: grab nearest / release ────────────────────────────────────
        if (Keyboard.current.gKey.wasPressedThisFrame)
        {
            if (_kb.IsActive)
                ReleaseKeyboard();
            else
                GrabNearest();
            return; // don't process scroll on same frame as grab/release
        }

        // ── Mouse scroll: push / pull held object ────────────────────────────
        if (_kb.IsActive && Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                _currentHoldDist += Mathf.Sign(scroll) * scrollStep;
                _currentHoldDist  = Mathf.Clamp(_currentHoldDist, minHoldDistance, maxHoldDistance);
                _virtualAnchor.localPosition = new Vector3(0f, 0f, _currentHoldDist);
            }
        }
    }

    #endregion

    // ─────────────────────────────────────────────────────────────────────────
    #region Grab logic

    private void GrabNearest()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        if (TryGetPreferredGeneratedTarget(out XRGrabInteractable preferred))
        {
            Debug.Log($"[MRGrabController] G target: preferred generated object '{preferred.name}'.");
            StartKeyboardGrab(preferred);
            return;
        }

        // Non-alloc overlap sphere — results go into pre-allocated buffer
        int hitCount = Physics.OverlapSphereNonAlloc(cam.transform.position, searchRadius, _overlapBuffer);

        XRGrabInteractable best   = null;
        float              bestSq = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = _overlapBuffer[i];
            if (col == null) continue;

            // Skip UI colliders
            if (col.GetComponentInParent<Canvas>() != null) continue;

            XRGrabInteractable xri = col.GetComponentInParent<XRGrabInteractable>()
                                  ?? col.GetComponent<XRGrabInteractable>();
            if (xri == null) continue;
            if (IsGrabbed(xri.gameObject)) continue;

            // Must be roughly in front of the camera
            Vector3 dir = xri.transform.position - cam.transform.position;
            if (dir.sqrMagnitude < 0.0001f) continue;
            if (Vector3.Dot(cam.transform.forward, dir.normalized) < forwardDotMin) continue;

            float sq = dir.sqrMagnitude;
            if (sq > fallbackNearestRadius * fallbackNearestRadius) continue;
            if (sq < bestSq)
            {
                bestSq = sq;
                best   = xri;
            }
        }

        if (best == null)
        {
            Debug.Log("[MRGrabController] No grabbable object in front of camera.");
            return;
        }

        Debug.Log($"[MRGrabController] G target: nearest fallback '{best.name}' at {Mathf.Sqrt(bestSq):F2}m.");
        StartKeyboardGrab(best);
    }

    private bool TryGetPreferredGeneratedTarget(out XRGrabInteractable target)
    {
        target = null;
        GeometryManager manager = GeometryManager.Instance ?? FindAnyObjectByType<GeometryManager>();
        if (manager == null)
            return false;

        if (manager.TryGetSelectedGeneratedObject(out GameObject selected) &&
            TryGetAvailableGrabInteractable(selected, out target))
        {
            return true;
        }

        if (manager.TryGetLastGeneratedObject(out GameObject lastGenerated) &&
            TryGetAvailableGrabInteractable(lastGenerated, out target))
        {
            return true;
        }

        return false;
    }

    private bool TryGetAvailableGrabInteractable(GameObject obj, out XRGrabInteractable interactable)
    {
        interactable = null;
        if (obj == null)
            return false;

        interactable = obj.GetComponent<XRGrabInteractable>();
        if (interactable == null || IsGrabbed(interactable.gameObject))
        {
            interactable = null;
            return false;
        }

        return true;
    }

    private void StartKeyboardGrab(XRGrabInteractable xri)
    {
        Rigidbody rb = xri.GetComponent<Rigidbody>();
        if (rb == null)
        {
            Debug.LogWarning($"[MRGrabController] {xri.name} has no Rigidbody — cannot grab.");
            return;
        }

        // ── Build state snapshot ─────────────────────────────────────────────
        _kb = new GrabState
        {
            Interactable          = xri,
            Rb                    = rb,
            WasKinematic          = rb.isKinematic,
            UsedGravity           = rb.useGravity,
            OriginalLayer         = xri.gameObject.layer,
            OriginalThrowOnDetach = xri.throwOnDetach,
            WasXRIEnabled         = xri.enabled,
            Colliders             = _colliderBuffer,
            WasTrigger            = _triggerBuffer,
        };

        // ── XRGrabInteractable devre dışı bırak ─────────────────────────
        // XRInteractionManager klavye grab sırasında da objeyi taşımaya çalışır
        // bu da rigidbody.position = {NaN,NaN,NaN} hatasına yol açar.
        // XRI component'i devre dışı bırakarak çakışmayı tamamen engelliyoruz.
        xri.enabled = false;

        // ── Physics freeze ───────────────────────────────────────────────────
        if (!rb.isKinematic)
        {
            rb.velocity  = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        rb.isKinematic = true;
        rb.useGravity  = false;
        xri.throwOnDetach = false;

        // ── Move to Ignore Raycast layer (layer 2) ───────────────────────────
        SetLayerRecursive(xri.gameObject, 2, _kb.OriginalLayer);

        // ── Colliders → triggers so object passes through others ─────────────
        // GetComponentsInChildren overload that writes into an existing List<T> exists,
        // but there's no non-alloc array overload in Unity. We accept one small alloc
        // here (on grab, not per-frame) and copy into our fixed buffer.
        Collider[] allCols = xri.GetComponentsInChildren<Collider>(includeInactive: true);
        int count = Mathf.Min(allCols.Length, _colliderBuffer.Length);
        for (int ci = 0; ci < count; ci++) _colliderBuffer[ci] = allCols[ci];
        _kb.ColliderCount = count;
        for (int i = 0; i < _kb.ColliderCount; i++)
        {
            if (_colliderBuffer[i] != null)
            {
                _triggerBuffer[i] = _colliderBuffer[i].isTrigger;
                _colliderBuffer[i].isTrigger = true;
            }
        }

        // ── Align virtual anchor to current object distance ──────────────────
        Camera cam = Camera.main;
        if (cam != null && _virtualAnchor != null)
        {
            float dist = Vector3.Distance(cam.transform.position, xri.transform.position);
            _currentHoldDist = Mathf.Clamp(dist, minHoldDistance, maxHoldDistance);
            _virtualAnchor.localPosition = new Vector3(0f, 0f, _currentHoldDist);
        }
        else if (_virtualAnchor == null)
        {
            // Anchor was destroyed (scene reload) — recreate it on the camera
            Camera c = Camera.main;
            if (c != null)
            {
                _virtualAnchor = new GameObject("_KB_GrabAnchor").transform;
                _virtualAnchor.SetParent(c.transform, worldPositionStays: false);
                _virtualAnchor.localRotation = Quaternion.identity;
                _virtualAnchor.localPosition = new Vector3(0f, 0f, _currentHoldDist);
            }
            else
            {
                Debug.LogError("[MRGrabController] Cannot grab: Camera.main is null and anchor is missing.");
                _kb.Reset();
                return;
            }
        }

        // ── Start smooth follow coroutine ────────────────────────────────────
        if (_lerpRoutine != null) StopCoroutine(_lerpRoutine);
        _lerpRoutine = StartCoroutine(FollowAnchorRoutine());

        Debug.Log($"[MRGrabController] Grabbed: {xri.name}");
    }

    private void ReleaseKeyboard()
    {
        if (!_kb.IsActive) return;

        if (_lerpRoutine != null)
        {
            StopCoroutine(_lerpRoutine);
            _lerpRoutine = null;
        }

        RestoreState(ref _kb);
        StartCoroutine(ZeroVelocityNextFixed(_kb.Rb));
        Debug.Log($"[MRGrabController] Released: {_kb.Interactable?.name}");
        _kb.Reset();
    }

    private void ForceRelease()
    {
        if (_lerpRoutine != null) { StopCoroutine(_lerpRoutine); _lerpRoutine = null; }
        if (_kb.IsActive) RestoreState(ref _kb);
        _kb.Reset();
    }

    private void RestoreState(ref GrabState state)
    {
        if (state.Rb != null)
        {
            state.Rb.isKinematic = state.WasKinematic;
            state.Rb.useGravity  = state.UsedGravity;
        }

        if (state.Interactable != null)
        {
            state.Interactable.throwOnDetach = state.OriginalThrowOnDetach;
            SetLayerRecursive(state.Interactable.gameObject, state.OriginalLayer, 2);

            // XRGrabInteractable'ı grab öncesi durumuna geri aç
            state.Interactable.enabled = state.WasXRIEnabled;
        }

        // Restore collider trigger flags
        for (int i = 0; i < state.ColliderCount; i++)
        {
            if (_colliderBuffer[i] != null)
                _colliderBuffer[i].isTrigger = _triggerBuffer[i];
        }
    }

    #endregion

    // ─────────────────────────────────────────────────────────────────────────
    #region Coroutines

    private IEnumerator FollowAnchorRoutine()
    {
        while (_kb.IsActive && _kb.Interactable != null && _virtualAnchor != null)
        {
            Transform t = _kb.Interactable.transform;
            float     dt = Time.deltaTime;

            t.position = Vector3.Lerp(t.position, _virtualAnchor.position, dt * lerpSpeed);
            t.rotation = Quaternion.Slerp(t.rotation, _virtualAnchor.rotation, dt * lerpSpeed);

            yield return null;
        }
        _lerpRoutine = null;
    }

    private static IEnumerator ZeroVelocityNextFixed(Rigidbody rb)
    {
        yield return new WaitForFixedUpdate();
        if (rb != null && !rb.isKinematic)
        {
            rb.velocity  = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    #endregion

    // ─────────────────────────────────────────────────────────────────────────
    #region Helpers

    private static void SetLayerRecursive(GameObject root, int newLayer, int expectedCurrentLayer)
    {
        if (root == null) return;
        if (root.layer == expectedCurrentLayer || root.layer == newLayer)
            root.layer = newLayer;

        Transform t = root.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            GameObject child = t.GetChild(i).gameObject;
            if (child.layer == expectedCurrentLayer || child.layer == newLayer)
                child.layer = newLayer;
        }
    }

    #endregion
}