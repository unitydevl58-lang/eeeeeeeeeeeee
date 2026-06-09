using System.Collections.Generic;
using UnityEngine;

namespace HoloLensApp.Interaction.Snapping
{
    /// <summary>
    /// 3-D Grid Matrix Manager — Singleton.
    ///
    /// Responsibilities:
    ///   1. Convert world positions to discrete grid coordinates (O(1)).
    ///   2. Maintain a Dictionary-based occupancy map — O(1) lookup/insert/delete.
    ///   3. Find the nearest AVAILABLE cell via BFS when the ideal cell is taken.
    ///   4. Notify the IGridSnappable to move to the resolved cell centre.
    ///
    /// Inspector-configurable:
    ///   - GridCellSize  : physical size of one cell in metres.
    ///   - GridOrigin    : world-space anchor for coordinate (0,0,0).
    ///   - MaxBfsSteps   : safety cap on BFS search (avoids infinite loop).
    ///
    /// HoloLens 2 notes:
    ///   - No Update() usage.
    ///   - BFS uses a Queue pre-allocated in Awake.
    ///   - Epsilon guard prevents Divide-by-Zero on zero GridCellSize.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class SpatialAlignmentManager : MonoBehaviour
    {
        // ── Singleton ─────────────────────────────────────────────────────────

        public static SpatialAlignmentManager Instance { get; private set; }

        // ── Inspector ─────────────────────────────────────────────────────────

        [Header("Grid Matrix")]
        [Tooltip("World-space size of one grid cell in metres.")]
        [SerializeField, Min(0.01f)] private float gridCellSize = 0.15f;

        [Tooltip("World-space origin of cell (0,0,0).")]
        [SerializeField] private Vector3 gridOrigin = Vector3.zero;

        [Header("BFS Fallback")]
        [Tooltip("Maximum BFS iterations before giving up and placing on top.")]
        [SerializeField, Min(1)] private int maxBfsSteps = 256;

        // ── Public read-only accessors ────────────────────────────────────────

        public float  GridCellSize => gridCellSize;
        public Vector3 GridOrigin  => gridOrigin;

        // ── Private ───────────────────────────────────────────────────────────

        // Occupancy map: grid coord → snappable that owns it.
        // Dictionary gives O(1) average on lookup, insert, remove.
        private readonly Dictionary<Vector3Int, IGridSnappable> _cells =
            new Dictionary<Vector3Int, IGridSnappable>(256);

        // Pre-allocated BFS structures — never reallocated after Awake.
        private Queue<Vector3Int>   _bfsQueue;
        private HashSet<Vector3Int> _bfsVisited;

        // The 6 orthogonal neighbours — static readonly = zero GC.
        private static readonly Vector3Int[] s_Neighbours =
        {
            new Vector3Int( 1,  0,  0), new Vector3Int(-1,  0,  0),
            new Vector3Int( 0,  1,  0), new Vector3Int( 0, -1,  0),
            new Vector3Int( 0,  0,  1), new Vector3Int( 0,  0, -1),
        };

        // ── Lifecycle ─────────────────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Pre-allocate BFS collections to avoid runtime heap allocation.
            _bfsQueue   = new Queue<Vector3Int>(maxBfsSteps);
            _bfsVisited = new HashSet<Vector3Int>();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Called by GridSnapper.OnReleased().
        /// Finds the nearest free cell to <paramref name="dropWorldPos"/>,
        /// registers occupancy, and tells the snappable to move there.
        /// </summary>
        public void RequestSnap(IGridSnappable snappable, Vector3 dropWorldPos)
        {
            if (snappable == null)
            {
                Debug.LogError("[SpatialAlignmentManager] RequestSnap called with null snappable.");
                return;
            }

            Vector3Int footprint   = snappable.CellFootprint;
            Vector3Int idealCoord  = WorldToGrid(dropWorldPos, footprint);
            Vector3Int targetCoord = ResolveAvailableCell(idealCoord, footprint, snappable);

            Occupy(snappable, targetCoord, footprint);
            snappable.SnapToGrid(GridToWorld(targetCoord, footprint));
        }

        /// <summary>
        /// Frees all cells owned by <paramref name="snappable"/>.
        /// Safe to call multiple times; idempotent.
        /// </summary>
        public void ReleaseCell(IGridSnappable snappable)
        {
            if (snappable == null) return;

            Vector3Int origin    = snappable.CurrentGridCoordinate;
            Vector3Int footprint = snappable.CellFootprint;

            for (int x = 0; x < footprint.x; x++)
            for (int y = 0; y < footprint.y; y++)
            for (int z = 0; z < footprint.z; z++)
            {
                Vector3Int cell = new Vector3Int(origin.x + x, origin.y + y, origin.z + z);
                if (_cells.TryGetValue(cell, out IGridSnappable occupier) && occupier == snappable)
                    _cells.Remove(cell);
            }
        }

        /// <summary>
        /// Returns true if <paramref name="cell"/> is occupied by someone
        /// other than <paramref name="requester"/>.
        /// </summary>
        public bool IsCellOccupied(Vector3Int cell, IGridSnappable requester)
        {
            return _cells.TryGetValue(cell, out IGridSnappable owner) && owner != requester;
        }

        // ── Coordinate conversion ─────────────────────────────────────────────

        /// <summary>
        /// Converts <paramref name="worldPos"/> to the grid coordinate of the
        /// nearest cell whose <em>centre</em> is closest to that world position.
        /// Multi-cell footprints are anchored so their geometric centre aligns.
        /// </summary>
        public Vector3Int WorldToGrid(Vector3 worldPos, Vector3Int footprint)
        {
            // Guard: never divide by zero
            float safeCellSize = Mathf.Max(gridCellSize, float.Epsilon);
            Vector3 local      = worldPos - gridOrigin;

            int cx = Mathf.RoundToInt(local.x / safeCellSize);
            int cy = Mathf.RoundToInt(local.y / safeCellSize);
            int cz = Mathf.RoundToInt(local.z / safeCellSize);

            // Shift origin so the object's geometric centre lands on the snap point.
            cx -= (footprint.x - 1) / 2;
            cy -= (footprint.y - 1) / 2;
            cz -= (footprint.z - 1) / 2;

            return new Vector3Int(cx, cy, cz);
        }

        /// <summary>
        /// Converts a grid origin coordinate back to world-space cell centre.
        /// Multi-cell objects are centred across their footprint.
        /// </summary>
        public Vector3 GridToWorld(Vector3Int gridCoord, Vector3Int footprint)
        {
            float safeCellSize = Mathf.Max(gridCellSize, float.Epsilon);

            float wx = (gridCoord.x + (footprint.x - 1) * 0.5f) * safeCellSize;
            float wy = (gridCoord.y + (footprint.y - 1) * 0.5f) * safeCellSize;
            float wz = (gridCoord.z + (footprint.z - 1) * 0.5f) * safeCellSize;

            return gridOrigin + new Vector3(wx, wy, wz);
        }

        // ── Private helpers ───────────────────────────────────────────────────

        private Vector3Int ResolveAvailableCell(
            Vector3Int       idealCoord,
            Vector3Int       footprint,
            IGridSnappable   requester)
        {
            // Fast path: ideal cell is free
            if (CanOccupy(idealCoord, footprint, requester))
                return idealCoord;

            // BFS outward from the ideal coordinate
            _bfsQueue.Clear();
            _bfsVisited.Clear();

            _bfsQueue.Enqueue(idealCoord);
            _bfsVisited.Add(idealCoord);

            int steps = 0;
            while (_bfsQueue.Count > 0 && steps < maxBfsSteps)
            {
                Vector3Int current = _bfsQueue.Dequeue();
                steps++;

                // Check 6 orthogonal neighbours
                for (int n = 0; n < s_Neighbours.Length; n++)
                {
                    Vector3Int candidate = current + s_Neighbours[n];

                    // visited.Add returns false if already present — O(1) check
                    if (!_bfsVisited.Add(candidate)) continue;

                    if (CanOccupy(candidate, footprint, requester))
                        return candidate;

                    _bfsQueue.Enqueue(candidate);
                }
            }

            // Absolute fallback: stack one cell above ideal
            Debug.LogWarning("[SpatialAlignmentManager] BFS exhausted — stacking above ideal cell.");
            return idealCoord + Vector3Int.up;
        }

        private bool CanOccupy(Vector3Int origin, Vector3Int footprint, IGridSnappable requester)
        {
            for (int x = 0; x < footprint.x; x++)
            for (int y = 0; y < footprint.y; y++)
            for (int z = 0; z < footprint.z; z++)
            {
                if (IsCellOccupied(new Vector3Int(origin.x + x, origin.y + y, origin.z + z), requester))
                    return false;
            }
            return true;
        }

        private void Occupy(IGridSnappable snappable, Vector3Int origin, Vector3Int footprint)
        {
            // Remove any stale registration first (idempotent release)
            ReleaseCell(snappable);

            snappable.CurrentGridCoordinate = origin;

            for (int x = 0; x < footprint.x; x++)
            for (int y = 0; y < footprint.y; y++)
            for (int z = 0; z < footprint.z; z++)
            {
                _cells[new Vector3Int(origin.x + x, origin.y + y, origin.z + z)] = snappable;
            }
        }
    }
}
