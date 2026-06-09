using System.Collections.Generic;
using UnityEngine;

namespace HoloLensApp.StableDemo
{
    public sealed class StableOverlapGroup
    {
        private readonly List<StableDemoObject> objects;

        public StableOverlapGroup(IReadOnlyList<StableDemoObject> sourceObjects, Bounds bounds, bool hasPenetration)
        {
            objects = new List<StableDemoObject>();
            if (sourceObjects != null)
            {
                for (int i = 0; i < sourceObjects.Count; i++)
                {
                    StableDemoObject obj = sourceObjects[i];
                    if (obj != null && obj.gameObject.activeInHierarchy && !objects.Contains(obj))
                        objects.Add(obj);
                }
            }

            Bounds = bounds;
            HasPenetration = hasPenetration;
        }

        public static StableOverlapGroup Empty { get; } = new StableOverlapGroup(null, default, false);

        public IReadOnlyList<StableDemoObject> Objects => objects;
        public Bounds Bounds { get; }
        public Vector3 Center => Bounds.center;
        public bool HasPenetration { get; }
        public bool IsValid => objects.Count >= 2;
        public int Count => objects.Count;

        public string Describe()
        {
            if (!IsValid)
                return "none";

            List<string> names = new List<string>();
            for (int i = 0; i < objects.Count; i++)
                names.Add(objects[i].ToString());

            string relation = HasPenetration ? "overlap/penetration" : "touching";
            return $"{relation} group ({objects.Count}): {string.Join(", ", names)}";
        }
    }
}
