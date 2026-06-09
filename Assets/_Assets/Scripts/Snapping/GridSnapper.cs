using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace HoloLensApp.Interaction.Snapping
{
    /// <summary>
    /// Attaches to any XR-grabbable form and snaps it to the nearest
    /// SpatialAlignmentManager grid cell on release.
    ///
    /// Physics contract:
    ///   - Rigidbody stays isKinematic=true at all times (position driven by XRI).
    ///   - SnapToGrid() moves the transform directly; no velocity involved.
    ///   - All event listeners are added/removed in OnEnable/OnDisable
    ///     to survive scene reloads and object pool recycling.
    ///
    /// HoloLens 2 optimisation notes:
    ///   - Update() is never used — event-driven only.
    ///   - Coroutine allocation happens only once per snap (not per frame).
    ///   - GetComponent cached in Awake; never called in hot paths.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(XRGrabInteractable))]
    public sealed class GridSnapper : MonoBehaviour, IGridSnappable
    {
        // ── Inspector ────────────────────────────────────────────────────────

        [Header("Grid Footprint")]
        [Tooltip("Number of grid cells this object occupies per axis.")]
        [SerializeField] private Vector3Int cellFootprint = Vector3Int.one;

        [Header("Snap Behaviour")]
        [Tooltip("Instant: teleport to cell. Off: smooth lerp.")]
        [SerializeField] private bool instantSnap = false;

        [SerializeField, Range(2f, 40f)]
        [Tooltip("Lerp speed used when InstantSnap is off.")]
        private float snapLerpSpeed = 18f;

        // ── IGridSnappable ───────────────────────────────────────────────────

        public GameObject OwnerGameObject       => gameObject;
        public Vector3Int CurrentGridCoordinate { get; set; }
        public Vector3Int CellFootprint
        {
            get => cellFootprint;
            set => cellFootprint = value;
        }

        // ── Private ──────────────────────────────────────────────────────────

        private XRGrabInteractable _xri;
        private Coroutine          _snapRoutine;

        // ── Lifecycle ────────────────────────────────────────────────────────

        private void Awake()
        {
            _xri = GetComponent<XRGrabInteractable>();

            if (_xri == null)
                Debug.LogError($"[GridSnapper] {name}: XRGrabInteractable not found. Snapping will not work.");
        }

        private void OnEnable()
        {
            if (_xri == null) return;
            _xri.selectEntered.AddListener(OnGrabbed);
            _xri.selectExited.AddListener(OnReleased);
        }

        private void OnDisable()
        {
            if (_xri != null)
            {
                _xri.selectEntered.RemoveListener(OnGrabbed);
                _xri.selectExited.RemoveListener(OnReleased);
            }

            // Release occupied cells so they are available for other objects
            SpatialAlignmentManager.Instance?.ReleaseCell(this);

            if (_snapRoutine != null)
            {
                StopCoroutine(_snapRoutine);
                _snapRoutine = null;
            }
        }

        // ── XR events ────────────────────────────────────────────────────────

        private void OnGrabbed(SelectEnterEventArgs _)
        {
            // Stop any in-progress snap lerp
            if (_snapRoutine != null)
            {
                StopCoroutine(_snapRoutine);
                _snapRoutine = null;
            }

            // Free current grid cells so other objects may claim them while this is in hand
            SpatialAlignmentManager.Instance?.ReleaseCell(this);
        }

        private void OnReleased(SelectExitEventArgs _)
        {
            if (SpatialAlignmentManager.Instance == null)
            {
                Debug.LogWarning("[GridSnapper] SpatialAlignmentManager not in scene — cannot snap.");
                return;
            }

            SpatialAlignmentManager.Instance.RequestSnap(this, transform.position);
        }

        // ── IGridSnappable.SnapToGrid ────────────────────────────────────────

        public void SnapToGrid(Vector3 targetWorldPosition)
        {
            if (_snapRoutine != null)
            {
                StopCoroutine(_snapRoutine);
                _snapRoutine = null;
            }

            if (instantSnap)
            {
                transform.position = targetWorldPosition;
                return;
            }

            _snapRoutine = StartCoroutine(LerpSnapRoutine(targetWorldPosition));
        }

        // ── Coroutine ────────────────────────────────────────────────────────

        private IEnumerator LerpSnapRoutine(Vector3 target)
        {
            // Threshold: 0.1 mm squared — imperceptibly close
            const float kDoneSqr = 0.0001f * 0.0001f;

            while (true)
            {
                Vector3 current = transform.position;
                float   distSqr = (current - target).sqrMagnitude;

                if (distSqr <= kDoneSqr)
                    break;

                transform.position = Vector3.Lerp(current, target, Time.deltaTime * snapLerpSpeed);
                yield return null;
            }

            transform.position = target;
            _snapRoutine = null;
        }
    }
}