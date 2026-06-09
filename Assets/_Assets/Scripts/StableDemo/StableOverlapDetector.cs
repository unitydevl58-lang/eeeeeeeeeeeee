using System.Collections.Generic;
using UnityEngine;

namespace HoloLensApp.StableDemo
{
    public sealed class StableOverlapDetector
    {
        private const int MaxGroupSize = 5;
        private readonly StableSelectionManager selection;
        private readonly float touchThreshold;
        private string lastSignature = "none";

        public StableOverlapDetector(StableSelectionManager selection, float touchThreshold = 0.06f)
        {
            this.selection = selection;
            this.touchThreshold = Mathf.Max(0.005f, touchThreshold);
            CurrentGroup = StableOverlapGroup.Empty;
        }

        public StableOverlapGroup CurrentGroup { get; private set; }

        public bool Evaluate(out StableOverlapGroup group, out bool changed)
        {
            group = BuildBestGroup();
            CurrentGroup = group;
            string signature = BuildSignature(group);
            changed = signature != lastSignature;
            lastSignature = signature;
            return group.IsValid;
        }

        public void Clear()
        {
            CurrentGroup = StableOverlapGroup.Empty;
            lastSignature = string.Empty;
        }

        private StableOverlapGroup BuildBestGroup()
        {
            IReadOnlyList<StableDemoObject> registered = selection?.Registered;
            if (registered == null || registered.Count < 2)
                return StableOverlapGroup.Empty;

            List<StableDemoObject> candidates = new List<StableDemoObject>();
            for (int i = 0; i < registered.Count; i++)
            {
                StableDemoObject obj = registered[i];
                if (IsValid(obj))
                    candidates.Add(obj);
            }

            if (candidates.Count < 2)
                return StableOverlapGroup.Empty;

            bool[,] connected = new bool[candidates.Count, candidates.Count];
            bool[,] penetrating = new bool[candidates.Count, candidates.Count];
            for (int i = 0; i < candidates.Count; i++)
            {
                for (int j = i + 1; j < candidates.Count; j++)
                {
                    if (TryClassifyContact(candidates[i], candidates[j], out bool hasPenetration))
                    {
                        connected[i, j] = true;
                        connected[j, i] = true;
                        penetrating[i, j] = hasPenetration;
                        penetrating[j, i] = hasPenetration;
                    }
                }
            }

            List<StableOverlapGroup> groups = new List<StableOverlapGroup>();
            bool[] visited = new bool[candidates.Count];
            for (int i = 0; i < candidates.Count; i++)
            {
                if (visited[i])
                    continue;

                List<int> component = new List<int>();
                Queue<int> queue = new Queue<int>();
                visited[i] = true;
                queue.Enqueue(i);

                while (queue.Count > 0)
                {
                    int index = queue.Dequeue();
                    component.Add(index);
                    for (int j = 0; j < candidates.Count; j++)
                    {
                        if (!visited[j] && connected[index, j])
                        {
                            visited[j] = true;
                            queue.Enqueue(j);
                        }
                    }
                }

                if (component.Count >= 2)
                    groups.Add(CreateGroup(candidates, component, penetrating));
            }

            if (groups.Count == 0)
                return StableOverlapGroup.Empty;

            groups.Sort(CompareGroups);
            return groups[0];
        }

        private StableOverlapGroup CreateGroup(List<StableDemoObject> candidates, List<int> component, bool[,] penetrating)
        {
            component.Sort((left, right) => candidates[right].StableId.CompareTo(candidates[left].StableId));
            if (component.Count > MaxGroupSize)
                component.RemoveRange(MaxGroupSize, component.Count - MaxGroupSize);

            component.Sort((left, right) => candidates[left].StableId.CompareTo(candidates[right].StableId));

            List<StableDemoObject> objects = new List<StableDemoObject>();
            Bounds groupBounds = default;
            bool hasBounds = false;
            bool hasPenetration = false;
            for (int i = 0; i < component.Count; i++)
            {
                int componentIndex = component[i];
                StableDemoObject obj = candidates[componentIndex];
                objects.Add(obj);

                Bounds bounds = GetWorldBounds(obj);
                if (!hasBounds)
                {
                    groupBounds = bounds;
                    hasBounds = true;
                }
                else
                {
                    groupBounds.Encapsulate(bounds);
                }

                for (int j = i + 1; j < component.Count; j++)
                    hasPenetration |= penetrating[componentIndex, component[j]];
            }

            return new StableOverlapGroup(objects, groupBounds, hasPenetration);
        }

        private bool TryClassifyContact(StableDemoObject a, StableDemoObject b, out bool hasPenetration)
        {
            hasPenetration = false;
            Bounds aBounds = GetWorldBounds(a);
            Bounds bBounds = GetWorldBounds(b);
            if (aBounds.size.sqrMagnitude <= 0f || bBounds.size.sqrMagnitude <= 0f)
                return false;

            hasPenetration = BoundsOverlapVolume(aBounds, bBounds) > 0.0001f;
            if (hasPenetration)
                return true;

            aBounds.Expand(touchThreshold * 2f);
            bBounds.Expand(touchThreshold * 2f);
            return aBounds.Intersects(bBounds);
        }

        private static float BoundsOverlapVolume(Bounds a, Bounds b)
        {
            Vector3 min = Vector3.Max(a.min, b.min);
            Vector3 max = Vector3.Min(a.max, b.max);
            Vector3 size = max - min;
            if (size.x <= 0f || size.y <= 0f || size.z <= 0f)
                return 0f;

            return size.x * size.y * size.z;
        }

        private static Bounds GetWorldBounds(StableDemoObject obj)
        {
            Collider[] colliders = obj.GetComponentsInChildren<Collider>(includeInactive: false);
            bool hasBounds = false;
            Bounds bounds = new Bounds(obj.transform.position, Vector3.zero);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] == null)
                    continue;

                if (!hasBounds)
                {
                    bounds = colliders[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(colliders[i].bounds);
                }
            }

            if (hasBounds)
                return bounds;

            Renderer[] renderers = obj.GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null)
                    continue;

                if (!hasBounds)
                {
                    bounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }

            return bounds;
        }

        private static int CompareGroups(StableOverlapGroup left, StableOverlapGroup right)
        {
            int countCompare = right.Count.CompareTo(left.Count);
            if (countCompare != 0)
                return countCompare;

            int newestCompare = GetNewestId(right).CompareTo(GetNewestId(left));
            if (newestCompare != 0)
                return newestCompare;

            return GetIdSum(right).CompareTo(GetIdSum(left));
        }

        private static int GetNewestId(StableOverlapGroup group)
        {
            int newest = 0;
            IReadOnlyList<StableDemoObject> objects = group.Objects;
            for (int i = 0; i < objects.Count; i++)
                newest = Mathf.Max(newest, objects[i].StableId);

            return newest;
        }

        private static int GetIdSum(StableOverlapGroup group)
        {
            int sum = 0;
            IReadOnlyList<StableDemoObject> objects = group.Objects;
            for (int i = 0; i < objects.Count; i++)
                sum += objects[i].StableId;

            return sum;
        }

        private static string BuildSignature(StableOverlapGroup group)
        {
            if (group == null || !group.IsValid)
                return "none";

            List<string> ids = new List<string>();
            IReadOnlyList<StableDemoObject> objects = group.Objects;
            for (int i = 0; i < objects.Count; i++)
                ids.Add(objects[i].StableId.ToString());

            return string.Join(",", ids);
        }

        private static bool IsValid(StableDemoObject obj)
        {
            return obj != null && obj.gameObject != null && obj.gameObject.activeInHierarchy;
        }
    }
}
