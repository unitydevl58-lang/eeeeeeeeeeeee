using UnityEngine;

namespace HoloLensApp.Interaction.Snapping
{
    /// <summary>
    /// Legacy compatibility wrapper — delegates all snapping to GridSnapper.
    /// Add this component to objects that were built with the old snapping API.
    /// New objects should use GridSnapper directly.
    /// </summary>
    [RequireComponent(typeof(GridSnapper))]
    [AddComponentMenu("HoloLens/Snapping/Grid Snappable Object (Legacy)")]
    public sealed class GridSnappableObject : MonoBehaviour, IGridSnappable
    {
        // ── Interface ─────────────────────────────────────────────────────────

        public GameObject OwnerGameObject => gameObject;

        public Vector3Int CurrentGridCoordinate
        {
            get => _snapper != null ? _snapper.CurrentGridCoordinate : Vector3Int.zero;
            set { if (_snapper != null) _snapper.CurrentGridCoordinate = value; }
        }

        public Vector3Int CellFootprint => _snapper != null ? _snapper.CellFootprint : Vector3Int.one;

        // ── Private ──────────────────────────────────────────────────────────

        private GridSnapper _snapper;

        // ── Lifecycle ─────────────────────────────────────────────────────────

        private void Awake()
        {
            _snapper = GetComponent<GridSnapper>();
            if (_snapper == null)
                _snapper = gameObject.AddComponent<GridSnapper>();
        }

        // ── IGridSnappable ───────────────────────────────────────────────────

        public void SnapToGrid(Vector3 targetWorldPosition)
        {
            _snapper?.SnapToGrid(targetWorldPosition);
        }
    }
}
