using System;
using System.Collections.Generic;
using UnityEngine;
using HoloLensApp.Interaction.CSG;

namespace HoloLensApp.StableDemo
{
    public sealed class StableOperationManager
    {
        private readonly StableGeometryFactory factory;
        private readonly StableSelectionManager selection;
        private readonly ICSGProvider csgProvider;
        private readonly Action<string> status;
        private Func<StableOverlapGroup> overlapGroupProvider;

        public StableOperationManager(
            StableGeometryFactory factory,
            StableSelectionManager selection,
            ICSGProvider csgProvider,
            Action<string> status)
        {
            this.factory = factory;
            this.selection = selection;
            this.csgProvider = csgProvider;
            this.status = status;
        }

        public StableOperationTargetSource LastTargetSource { get; private set; } = StableOperationTargetSource.LastGenerated;
        public string LastTargetDescription { get; private set; } = string.Empty;
        public StableDemoObject LastResult { get; private set; }

        public void SetOverlapGroupProvider(Func<StableOverlapGroup> provider)
        {
            overlapGroupProvider = provider;
        }

        public async void Execute(StableDemoAction action)
        {
            await ExecuteInternal(action, StableOperationTargetSource.Auto);
        }

        public async void Execute(StableDemoAction action, StableOperationTargetSource preferredSource)
        {
            await ExecuteInternal(action, preferredSource);
        }

        private async System.Threading.Tasks.Task ExecuteInternal(StableDemoAction action, StableOperationTargetSource preferredSource)
        {
            if (action != StableDemoAction.Union &&
                action != StableDemoAction.Intersection &&
                action != StableDemoAction.Subtraction)
            {
                status?.Invoke($"Unsupported operation: {action}");
                return;
            }

            if (!TryResolveTargets(preferredSource, out OperationTarget target))
            {
                status?.Invoke(target.Reason);
                return;
            }

            LastTargetSource = target.Source;
            LastTargetDescription = target.Reason;

            if (action != StableDemoAction.Union && target.Objects.Count != 2)
            {
                status?.Invoke($"{action} requires exactly two targets. Target source: {target.Reason}");
                return;
            }

            if (action == StableDemoAction.Union && (target.Objects.Count < 2 || target.Objects.Count > 5))
            {
                status?.Invoke($"Union supports 2-5 stable targets. Target source: {target.Reason}");
                return;
            }

            status?.Invoke($"{action} target source: {target.Reason}");
            List<RigidbodySnapshot> snapshots = FreezeRigidbodies(target.Objects);

            Mesh resultMesh = null;
            if (csgProvider != null)
            {
                try
                {
                    resultMesh = await TryRunRealCSGAsync(action, target.Objects);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[StableOperationManager] Real CSG failed: {exception.Message}");
                }
            }

            StableDemoObject result = null;
            Vector3 center = GetGroupBounds(target.Objects).center;
            if (resultMesh != null && resultMesh.vertexCount > 0)
            {
                result = factory.CreateMeshResult($"Stable_{action}_Result", resultMesh, center,
                    StableGeometryFactory.CreateMaterial(ResultColor(action)), StableDemoShape.Cube);
            }
            else
            {
                result = CreateFallback(action, target.Objects, center);
            }

            if (result == null)
            {
                RestoreRigidbodies(snapshots);
                status?.Invoke($"{action} failed safely. Objects were left stable.");
                return;
            }

            LastResult = result;
            for (int i = 0; i < target.Objects.Count; i++)
                DeactivateOperand(target.Objects[i]);

            selection.Register(result);
            status?.Invoke($"{action} result created: {result}. Target source: {target.Source}, count={target.Objects.Count}.");
        }

        private bool TryResolveTargets(StableOperationTargetSource preferredSource, out OperationTarget target)
        {
            target = OperationTarget.Empty("Need at least two stable generated objects.");

            if (preferredSource == StableOperationTargetSource.ManualSelection)
                return TryManual(out target);

            if (preferredSource == StableOperationTargetSource.OverlapGroup)
                return TryOverlap(out target);

            if (preferredSource == StableOperationTargetSource.LastGenerated)
                return TryLastGenerated(out target);

            if (TryManual(out target))
                return true;
            if (TryOverlap(out target))
                return true;
            return TryLastGenerated(out target);
        }

        private bool TryManual(out OperationTarget target)
        {
            if (selection.TryGetManualOperationGroup(out IReadOnlyList<StableDemoObject> group, out string reason))
            {
                target = new OperationTarget(group, StableOperationTargetSource.ManualSelection, reason);
                return true;
            }

            target = OperationTarget.Empty(reason);
            return false;
        }

        private bool TryOverlap(out OperationTarget target)
        {
            StableOverlapGroup group = overlapGroupProvider?.Invoke();
            if (group != null && group.IsValid)
            {
                target = new OperationTarget(group.Objects, StableOperationTargetSource.OverlapGroup,
                    $"overlap group, count={group.Count}: {StableSelectionManager.DescribeObjects(group.Objects)}");
                return true;
            }

            target = OperationTarget.Empty("No active overlap/contact group.");
            return false;
        }

        private bool TryLastGenerated(out OperationTarget target)
        {
            if (selection.TryGetLastGeneratedOperationGroup(out IReadOnlyList<StableDemoObject> group, out string reason))
            {
                target = new OperationTarget(group, StableOperationTargetSource.LastGenerated, reason);
                return true;
            }

            target = OperationTarget.Empty(reason);
            return false;
        }

        private async System.Threading.Tasks.Task<Mesh> TryRunRealCSGAsync(StableDemoAction action, IReadOnlyList<StableDemoObject> objects)
        {
            if (csgProvider == null || objects == null || objects.Count < 2)
                return null;

            if (action != StableDemoAction.Union || objects.Count == 2)
                return await csgProvider.PerformCSGAsync(objects[0].gameObject, objects[1].gameObject, ToCSGOperation(action));

            Mesh current = await csgProvider.PerformCSGAsync(objects[0].gameObject, objects[1].gameObject, CSGOperationType.Union);
            if (current == null || current.vertexCount == 0)
                return null;

            GameObject temp = CreateTemporaryCSGObject(current);
            try
            {
                for (int i = 2; i < objects.Count; i++)
                {
                    current = await csgProvider.PerformCSGAsync(temp, objects[i].gameObject, CSGOperationType.Union);
                    if (current == null || current.vertexCount == 0)
                        return null;

                    MeshFilter filter = temp.GetComponent<MeshFilter>();
                    MeshCollider collider = temp.GetComponent<MeshCollider>();
                    filter.sharedMesh = current;
                    collider.sharedMesh = current;
                }

                return current;
            }
            finally
            {
                DestroyObject(temp);
            }
        }

        private static GameObject CreateTemporaryCSGObject(Mesh mesh)
        {
            GameObject temp = new GameObject("Stable_Temporary_CSG_Union");
            MeshFilter filter = temp.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            temp.AddComponent<MeshRenderer>();
            MeshCollider collider = temp.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;
            return temp;
        }

        private StableDemoObject CreateFallback(StableDemoAction action, IReadOnlyList<StableDemoObject> objects, Vector3 center)
        {
            switch (action)
            {
                case StableDemoAction.Union:
                {
                    Mesh unionMesh = factory.BuildCombinedWorldMesh(objects, center);
                    return unionMesh != null
                        ? factory.CreateMeshResult("Stable_Union_Result", unionMesh, center,
                            StableGeometryFactory.CreateMaterial(ResultColor(action)), StableDemoShape.Cube)
                        : null;
                }
                case StableDemoAction.Intersection:
                {
                    Bounds aBounds = factory.GetWorldBounds(objects[0]);
                    Bounds bBounds = factory.GetWorldBounds(objects[1]);
                    if (!TryGetIntersection(aBounds, bBounds, out Bounds overlap))
                        return null;

                    return factory.CreateBoxResult("Stable_Intersection_Fallback", overlap, ResultColor(action));
                }
                case StableDemoAction.Subtraction:
                {
                    StableDemoObject source = objects[0];
                    Mesh subtractionMesh = factory.BuildCombinedWorldMesh(source, null, source.transform.position);
                    return subtractionMesh != null
                        ? factory.CreateMeshResult("Stable_Subtraction_Fallback", subtractionMesh, source.transform.position,
                            StableGeometryFactory.CreateMaterial(ResultColor(action)), source.Shape)
                        : null;
                }
                default:
                    return null;
            }
        }

        private void DeactivateOperand(StableDemoObject obj)
        {
            if (obj == null)
                return;

            selection.Unregister(obj);
            factory.RemoveFromRegistry(obj);
            obj.gameObject.SetActive(false);
        }

        private static CSGOperationType ToCSGOperation(StableDemoAction action)
        {
            switch (action)
            {
                case StableDemoAction.Union:
                    return CSGOperationType.Union;
                case StableDemoAction.Intersection:
                    return CSGOperationType.Intersection;
                default:
                    return CSGOperationType.Subtraction;
            }
        }

        private Bounds GetGroupBounds(IReadOnlyList<StableDemoObject> objects)
        {
            Bounds bounds = factory.GetWorldBounds(objects[0]);
            for (int i = 1; i < objects.Count; i++)
                bounds.Encapsulate(factory.GetWorldBounds(objects[i]));

            return bounds;
        }

        private static Color ResultColor(StableDemoAction action)
        {
            switch (action)
            {
                case StableDemoAction.Union:
                    return new Color(0.25f, 0.85f, 0.55f);
                case StableDemoAction.Intersection:
                    return new Color(0.25f, 0.75f, 1f);
                default:
                    return new Color(1f, 0.5f, 0.22f);
            }
        }

        private static bool TryGetIntersection(Bounds a, Bounds b, out Bounds overlap)
        {
            Vector3 min = Vector3.Max(a.min, b.min);
            Vector3 max = Vector3.Min(a.max, b.max);
            Vector3 size = max - min;
            if (size.x <= 0f || size.y <= 0f || size.z <= 0f)
            {
                overlap = default;
                return false;
            }

            overlap = new Bounds((min + max) * 0.5f, size);
            return true;
        }

        private struct RigidbodySnapshot
        {
            public Rigidbody Body;
            public bool WasKinematic;
            public bool UsedGravity;
        }

        private static List<RigidbodySnapshot> FreezeRigidbodies(IReadOnlyList<StableDemoObject> objects)
        {
            List<RigidbodySnapshot> snapshots = new List<RigidbodySnapshot>();
            for (int i = 0; i < objects.Count; i++)
            {
                StableDemoObject obj = objects[i];
                if (obj == null || obj.Body == null)
                    continue;

                Rigidbody body = obj.Body;
                bool wasKinematic = body.isKinematic;
                snapshots.Add(new RigidbodySnapshot
                {
                    Body = body,
                    WasKinematic = wasKinematic,
                    UsedGravity = body.useGravity
                });

                if (body.isKinematic)
                    body.isKinematic = false;

                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.useGravity = false;
                body.isKinematic = true;
            }

            return snapshots;
        }

        private static void RestoreRigidbodies(List<RigidbodySnapshot> snapshots)
        {
            for (int i = 0; i < snapshots.Count; i++)
            {
                RigidbodySnapshot snapshot = snapshots[i];
                if (snapshot.Body == null)
                    continue;

                if (snapshot.Body.isKinematic)
                    snapshot.Body.isKinematic = false;

                snapshot.Body.useGravity = snapshot.UsedGravity;
                snapshot.Body.velocity = Vector3.zero;
                snapshot.Body.angularVelocity = Vector3.zero;
                snapshot.Body.isKinematic = snapshot.WasKinematic;
            }
        }

        private static void DestroyObject(GameObject obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                UnityEngine.Object.Destroy(obj);
            else
                UnityEngine.Object.DestroyImmediate(obj);
        }

        private sealed class OperationTarget
        {
            public OperationTarget(IReadOnlyList<StableDemoObject> objects, StableOperationTargetSource source, string reason)
            {
                Objects = new List<StableDemoObject>(objects);
                Objects.Sort((left, right) => left.StableId.CompareTo(right.StableId));
                Source = source;
                Reason = reason;
            }

            public List<StableDemoObject> Objects { get; }
            public StableOperationTargetSource Source { get; }
            public string Reason { get; }

            public static OperationTarget Empty(string reason)
            {
                return new OperationTarget(new List<StableDemoObject>(), StableOperationTargetSource.LastGenerated, reason);
            }
        }
    }
}
