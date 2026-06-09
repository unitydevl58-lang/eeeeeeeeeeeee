using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace HoloLensApp.StableDemo
{
    public sealed class StableSelectionManager
    {
        private readonly List<StableDemoObject> registered = new List<StableDemoObject>();
        private readonly List<StableDemoObject> selected = new List<StableDemoObject>();

        public IReadOnlyList<StableDemoObject> Registered => registered;
        public IReadOnlyList<StableDemoObject> Selected => selected;

        public void Register(StableDemoObject obj)
        {
            if (obj == null || registered.Contains(obj))
                return;

            registered.Add(obj);
            if (obj.GrabInteractable != null)
            {
                obj.GrabInteractable.selectEntered.AddListener(args => Select(obj, explicitSelection: true));
                obj.GrabInteractable.selectExited.AddListener(args => Deselect(obj));
            }
        }

        public void Unregister(StableDemoObject obj)
        {
            if (obj == null)
                return;

            registered.Remove(obj);
            selected.Remove(obj);
            obj.SetSelectedVisual(false);
        }

        public void ClearAll()
        {
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] != null)
                    selected[i].SetSelectedVisual(false);
            }

            selected.Clear();
            registered.Clear();
        }

        public void ClearSelection()
        {
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] != null)
                    selected[i].SetSelectedVisual(false);
            }

            selected.Clear();
        }

        public void Select(StableDemoObject obj, bool explicitSelection)
        {
            if (obj == null || !obj.gameObject.activeInHierarchy)
                return;

            if (!registered.Contains(obj))
                registered.Add(obj);

            selected.Remove(obj);
            selected.Add(obj);
            obj.SetSelectedVisual(true);
        }

        public void Deselect(StableDemoObject obj)
        {
            if (obj == null)
                return;

            selected.Remove(obj);
            obj.SetSelectedVisual(false);
        }

        public bool TryGetPreferredObject(out StableDemoObject obj)
        {
            obj = null;
            for (int i = selected.Count - 1; i >= 0; i--)
            {
                if (IsValid(selected[i]))
                {
                    obj = selected[i];
                    return true;
                }
            }

            for (int i = registered.Count - 1; i >= 0; i--)
            {
                if (IsValid(registered[i]))
                {
                    obj = registered[i];
                    return true;
                }
            }

            return false;
        }

        public bool TryGetOperationPair(out StableDemoObject a, out StableDemoObject b, out string reason)
        {
            a = null;
            b = null;
            reason = string.Empty;

            if (TryGetManualOperationGroup(out IReadOnlyList<StableDemoObject> selectedGroup, out reason))
            {
                a = selectedGroup[0];
                b = selectedGroup[1];
                return true;
            }

            if (TryGetLastGeneratedOperationGroup(out IReadOnlyList<StableDemoObject> lastGeneratedGroup, out reason))
            {
                a = lastGeneratedGroup[0];
                b = lastGeneratedGroup[1];
                return true;
            }

            reason = "Need at least two stable generated objects.";
            return false;
        }

        public bool TryGetManualOperationGroup(out IReadOnlyList<StableDemoObject> group, out string reason)
        {
            List<StableDemoObject> valid = new List<StableDemoObject>();
            for (int i = 0; i < selected.Count; i++)
            {
                StableDemoObject candidate = selected[i];
                if (IsValid(candidate) && !valid.Contains(candidate))
                    valid.Add(candidate);
            }

            if (valid.Count >= 2)
            {
                valid.Sort((left, right) => left.StableId.CompareTo(right.StableId));
                group = valid;
                reason = $"manual selection, count={valid.Count}: {DescribeObjects(valid)}";
                return true;
            }

            group = null;
            reason = "No manual selection group.";
            return false;
        }

        public bool TryGetLastGeneratedOperationGroup(out IReadOnlyList<StableDemoObject> group, out string reason)
        {
            List<StableDemoObject> valid = new List<StableDemoObject>();
            for (int i = registered.Count - 1; i >= 0 && valid.Count < 2; i--)
            {
                StableDemoObject candidate = registered[i];
                if (IsValid(candidate) && !valid.Contains(candidate))
                    valid.Add(candidate);
            }

            if (valid.Count >= 2)
            {
                valid.Sort((left, right) => left.StableId.CompareTo(right.StableId));
                group = valid;
                reason = $"last two generated, count=2: {DescribeObjects(valid)}";
                return true;
            }

            group = null;
            reason = "Need at least two stable generated objects.";
            return false;
        }

        public string DescribeSelection()
        {
            List<string> names = new List<string>();
            for (int i = 0; i < selected.Count; i++)
            {
                if (IsValid(selected[i]))
                    names.Add(selected[i].ToString());
            }

            return names.Count > 0 ? string.Join(", ", names) : "none";
        }

        public static string DescribeObjects(IReadOnlyList<StableDemoObject> objects)
        {
            if (objects == null || objects.Count == 0)
                return "none";

            List<string> names = new List<string>();
            for (int i = 0; i < objects.Count; i++)
            {
                if (IsValid(objects[i]))
                    names.Add(objects[i].ToString());
            }

            return names.Count > 0 ? string.Join(", ", names) : "none";
        }

        private static bool IsValid(StableDemoObject obj)
        {
            return obj != null && obj.gameObject != null && obj.gameObject.activeInHierarchy;
        }
    }
}
