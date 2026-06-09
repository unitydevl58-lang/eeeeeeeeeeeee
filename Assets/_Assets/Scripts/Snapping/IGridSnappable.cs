using UnityEngine;

namespace HoloLensApp.Interaction.Snapping
{
    /// <summary>
    /// Contract for any object that participates in the 3-D spatial grid system.
    ///
    /// Implementing types must be MonoBehaviour-derived so the manager can
    /// call SnapToGrid() as a Unity coroutine and read OwnerGameObject safely.
    /// </summary>
    public interface IGridSnappable
    {
        // ── Identity ─────────────────────────────────────────────────────────

        /// <summary>The Unity GameObject this snappable maps to.</summary>
        GameObject OwnerGameObject { get; }

        // ── Grid state ───────────────────────────────────────────────────────

        /// <summary>
        /// The grid-space coordinate of the object's origin cell.
        /// Written by SpatialAlignmentManager.RequestSnap(); read-only elsewhere.
        /// </summary>
        Vector3Int CurrentGridCoordinate { get; set; }

        /// <summary>
        /// How many grid cells this object occupies along each axis.
        /// (1,1,1) = single cell; (2,1,1) = two cells wide along X, etc.
        /// </summary>
        Vector3Int CellFootprint { get; }

        // ── Snap callback ────────────────────────────────────────────────────

        /// <summary>
        /// Move the object to <paramref name="targetWorldPosition"/>.
        /// Implementations may do this instantly or via a smooth Lerp coroutine.
        /// </summary>
        /// <param name="targetWorldPosition">Exact world-space cell-centre to snap to.</param>
        void SnapToGrid(Vector3 targetWorldPosition);
    }
}
