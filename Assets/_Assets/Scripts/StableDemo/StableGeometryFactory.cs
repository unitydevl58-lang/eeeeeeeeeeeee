using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace HoloLensApp.StableDemo
{
    public sealed class StableGeometryFactory
    {
        private readonly Transform root;
        private readonly Camera camera;
        private readonly List<StableDemoObject> generatedObjects = new List<StableDemoObject>();
        private int nextId = 1;

        public IReadOnlyList<StableDemoObject> GeneratedObjects => generatedObjects;

        public StableGeometryFactory(Transform root, Camera camera)
        {
            this.root = root;
            this.camera = camera;
        }

        public List<StableDemoObject> Create(StableGeometryCommand command)
        {
            List<StableDemoObject> created = new List<StableDemoObject>();
            if (command == null || command.Action != StableDemoAction.Create)
                return created;

            int count = Mathf.Clamp(command.Count, 1, StableCommandParser.MaxSupportedCount);
            Vector3[] positions = CalculateSpawnPositions(count, command.Scale);

            for (int i = 0; i < count; i++)
            {
                StableDemoObject obj = CreateSingle(command, positions[i]);
                created.Add(obj);
                generatedObjects.Add(obj);
            }

            return created;
        }

        public StableDemoObject CreateMeshResult(string name, Mesh mesh, Vector3 position, Material material, StableDemoShape shape)
        {
            StableGeometryCommand command = StableGeometryCommand.Create(shape, 1);
            GameObject go = new GameObject(string.IsNullOrWhiteSpace(name) ? $"Stable_Result_{nextId:000}" : name);
            go.transform.SetParent(root, worldPositionStays: true);
            go.transform.position = position;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material != null ? material : CreateMaterial(command.Color);

            MeshCollider collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;

            StableDemoObject stable = ConfigureStableComponents(go, command);
            generatedObjects.Add(stable);
            return stable;
        }

        public StableDemoObject CreateBoxResult(string name, Bounds bounds, Color color)
        {
            StableGeometryCommand command = StableGeometryCommand.Create(StableDemoShape.Cube, 1);
            command.Scale = bounds.size;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = string.IsNullOrWhiteSpace(name) ? $"Stable_BoxResult_{nextId:000}" : name;
            go.transform.SetParent(root, worldPositionStays: true);
            go.transform.position = bounds.center;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = bounds.size;

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = CreateMaterial(color);

            StableDemoObject stable = ConfigureStableComponents(go, command);
            generatedObjects.Add(stable);
            return stable;
        }

        public void ClearGenerated()
        {
            for (int i = generatedObjects.Count - 1; i >= 0; i--)
            {
                StableDemoObject obj = generatedObjects[i];
                if (obj != null)
                    Object.Destroy(obj.gameObject);
            }

            generatedObjects.Clear();
        }

        public void RemoveFromRegistry(StableDemoObject obj)
        {
            generatedObjects.Remove(obj);
        }

        public Bounds GetWorldBounds(StableDemoObject obj)
        {
            if (obj == null)
                return new Bounds(Vector3.zero, Vector3.zero);

            Renderer[] renderers = obj.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool hasBounds = false;
            Bounds bounds = new Bounds(obj.transform.position, Vector3.zero);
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

        public Mesh BuildCombinedWorldMesh(StableDemoObject a, StableDemoObject b, Vector3 resultCenter)
        {
            List<StableDemoObject> objects = new List<StableDemoObject>();
            if (a != null)
                objects.Add(a);
            if (b != null)
                objects.Add(b);

            return BuildCombinedWorldMesh(objects, resultCenter);
        }

        public Mesh BuildCombinedWorldMesh(IEnumerable<StableDemoObject> objects, Vector3 resultCenter)
        {
            List<CombineInstance> combines = new List<CombineInstance>();
            if (objects != null)
            {
                foreach (StableDemoObject obj in objects)
                    AddCombines(obj, resultCenter, combines);
            }

            if (combines.Count == 0)
                return null;

            Mesh mesh = new Mesh { name = "Stable_Combined_Result_Mesh" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.CombineMeshes(combines.ToArray(), mergeSubMeshes: true, useMatrices: true);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddCombines(StableDemoObject source, Vector3 resultCenter, List<CombineInstance> combines)
        {
            if (source == null)
                return;

            Matrix4x4 worldToResult = Matrix4x4.Translate(-resultCenter);
            MeshFilter[] filters = source.GetComponentsInChildren<MeshFilter>(includeInactive: false);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                if (filter == null || filter.sharedMesh == null)
                    continue;

                combines.Add(new CombineInstance
                {
                    mesh = filter.sharedMesh,
                    transform = worldToResult * filter.transform.localToWorldMatrix
                });
            }
        }

        private StableDemoObject CreateSingle(StableGeometryCommand command, Vector3 worldPosition)
        {
            GameObject go;
            switch (command.Shape)
            {
                case StableDemoShape.Cylinder:
                    go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    break;
                case StableDemoShape.Sphere:
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    break;
                case StableDemoShape.TriangularPrism:
                    go = CreateTriangularPrismObject();
                    break;
                default:
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    break;
            }

            go.name = $"Stable_{command.Shape}_{nextId:000}";
            go.transform.SetParent(root, worldPositionStays: true);
            go.transform.position = worldPosition;
            go.transform.rotation = Quaternion.Euler(command.Rotation);
            go.transform.localScale = SanitizeScale(command.Scale);

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = CreateMaterial(command.Color);

            return ConfigureStableComponents(go, command);
        }

        private StableDemoObject ConfigureStableComponents(GameObject go, StableGeometryCommand command)
        {
            Rigidbody body = go.GetComponent<Rigidbody>();
            if (body == null)
                body = go.AddComponent<Rigidbody>();

            body.useGravity = false;
            body.mass = 2f;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            body.drag = 8f;
            body.angularDrag = 8f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            XRGrabInteractable grab = go.GetComponent<XRGrabInteractable>();
            if (grab == null)
                grab = go.AddComponent<XRGrabInteractable>();

            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.selectMode = InteractableSelectMode.Multiple;
            grab.trackPosition = true;
            grab.trackRotation = true;
            grab.smoothPosition = true;
            grab.smoothRotation = true;
            grab.smoothPositionAmount = 10f;
            grab.smoothRotationAmount = 10f;
            grab.useDynamicAttach = true;
            grab.matchAttachPosition = true;
            grab.matchAttachRotation = true;
            grab.snapToColliderVolume = true;
            grab.reinitializeDynamicAttachEverySingleGrab = true;
            grab.throwOnDetach = false;
            grab.retainTransformParent = true;

            XRGeneralGrabTransformer transformer = go.GetComponent<XRGeneralGrabTransformer>();
            if (transformer == null)
                transformer = go.AddComponent<XRGeneralGrabTransformer>();

            transformer.permittedDisplacementAxes = XRGeneralGrabTransformer.ManipulationAxes.All;
            transformer.constrainedAxisDisplacementMode = XRGeneralGrabTransformer.ConstrainedAxisDisplacementMode.WorldAxisRelative;
            transformer.allowTwoHandedRotation = XRGeneralGrabTransformer.TwoHandedRotationMode.TwoHandedAverage;
            transformer.allowOneHandedScaling = false;
            transformer.allowTwoHandedScaling = false;

            if (grab.singleGrabTransformersCount == 0)
                grab.AddSingleGrabTransformer(transformer);
            if (grab.multipleGrabTransformersCount == 0)
                grab.AddMultipleGrabTransformer(transformer);

            StableDemoObject stable = go.GetComponent<StableDemoObject>();
            if (stable == null)
                stable = go.AddComponent<StableDemoObject>();

            stable.Initialize(nextId, command);
            nextId++;
            return stable;
        }

        private Vector3[] CalculateSpawnPositions(int count, Vector3 requestedScale)
        {
            Vector3 anchor = GetSpawnAnchor();
            Transform cam = camera != null ? camera.transform : null;
            Vector3 right = cam != null ? cam.right : Vector3.right;
            Vector3 up = Vector3.up;
            float spacing = Mathf.Max(0.45f, Mathf.Max(requestedScale.x, requestedScale.y, requestedScale.z) + 0.25f);
            Vector3[] positions = new Vector3[count];

            if (count <= 5)
            {
                float start = -((count - 1) * spacing) * 0.5f;
                for (int i = 0; i < count; i++)
                    positions[i] = anchor + right * (start + i * spacing);

                return positions;
            }

            int columns = Mathf.CeilToInt(Mathf.Sqrt(count));
            int rows = Mathf.CeilToInt(count / (float)columns);
            int index = 0;
            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < columns && index < count; col++)
                {
                    float x = (col - (columns - 1) * 0.5f) * spacing;
                    float y = ((rows - 1) * 0.5f - row) * spacing;
                    positions[index] = anchor + right * x + up * y;
                    index++;
                }
            }

            return positions;
        }

        private Vector3 GetSpawnAnchor()
        {
            if (camera == null)
                return new Vector3(0f, 1.35f, 1.6f);

            return camera.transform.position + camera.transform.forward * 1.45f + Vector3.down * 0.12f;
        }

        private static Vector3 SanitizeScale(Vector3 scale)
        {
            if (scale.sqrMagnitude < 0.001f)
                return Vector3.one;

            return new Vector3(
                Mathf.Max(0.05f, Mathf.Abs(scale.x)),
                Mathf.Max(0.05f, Mathf.Abs(scale.y)),
                Mathf.Max(0.05f, Mathf.Abs(scale.z)));
        }

        private static GameObject CreateTriangularPrismObject()
        {
            GameObject go = new GameObject("TriangularPrism");
            Mesh mesh = CreateTriangularPrismMesh();

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CreateMaterial("white");

            MeshCollider collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;
            return go;
        }

        public static Mesh CreateTriangularPrismMesh()
        {
            Mesh mesh = new Mesh { name = "Stable_TriangularPrism_Mesh" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f,  0.5f),
                new Vector3( 0.5f, -0.5f,  0.5f),
                new Vector3( 0.0f,  0.5f,  0.5f),
                new Vector3(-0.5f, -0.5f, -0.5f),
                new Vector3( 0.5f, -0.5f, -0.5f),
                new Vector3( 0.0f,  0.5f, -0.5f)
            };
            mesh.triangles = new[]
            {
                0, 2, 1,
                3, 4, 5,
                0, 1, 4, 0, 4, 3,
                1, 2, 5, 1, 5, 4,
                2, 0, 3, 2, 3, 5
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Material CreateMaterial(string colorName)
        {
            return CreateMaterial(ParseColor(colorName));
        }

        public static Material CreateMaterial(Color color)
        {
            return HoloLensSafeMaterialUtility.CreateMaterial(color, "StableGeometryFactory", false, false);
        }

        private static Color ParseColor(string colorName)
        {
            string key = StableCommandParser.Normalize(colorName).Replace(" ", string.Empty);
            switch (key)
            {
                case "red":
                case "kirmizi":
                    return new Color(0.9f, 0.18f, 0.16f);
                case "blue":
                case "mavi":
                    return new Color(0.18f, 0.42f, 0.95f);
                case "green":
                case "yesil":
                    return new Color(0.2f, 0.7f, 0.38f);
                case "yellow":
                case "sari":
                    return new Color(0.95f, 0.78f, 0.18f);
                case "orange":
                    return new Color(1f, 0.48f, 0.18f);
                case "cyan":
                    return Color.cyan;
                default:
                    return new Color(0.92f, 0.92f, 0.88f);
            }
        }
    }
}
