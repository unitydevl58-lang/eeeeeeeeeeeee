using UnityEngine;

namespace HoloLensApp.StableDemo
{
    public static class StableDemoEnvironment
    {
        private static readonly Color BackgroundColor = new Color(0.01f, 0.012f, 0.016f, 1f);
        private static readonly Color GroundColor = new Color(0.88f, 0.9f, 0.91f, 0.62f);
        private static readonly Color GridColor = new Color(0.54f, 0.6f, 0.66f, 0.52f);
        private static readonly Color VisibilityCubeColor = new Color(0.02f, 0.95f, 0.82f, 1f);

        public static void Ensure(Camera camera, Transform parent)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.72f, 0.74f, 0.78f, 1f);

            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = BackgroundColor;
                camera.nearClipPlane = 0.04f;
                camera.farClipPlane = 60f;
            }

            EnsureLight("Stable Demo Key Light", parent, new Vector3(46f, -32f, 12f), 1.35f, new Color(1f, 0.96f, 0.9f));
            EnsureLight("Stable Demo Fill Light", parent, new Vector3(18f, 148f, 0f), 0.38f, new Color(0.72f, 0.84f, 1f));
            EnsureGround(parent);
            EnsureVisibilityTestCube(parent);
        }

        private static void EnsureLight(string name, Transform parent, Vector3 euler, float intensity, Color color)
        {
            GameObject existing = GameObject.Find(name);
            GameObject go = existing != null ? existing : new GameObject(name);
            if (existing == null && parent != null)
                go.transform.SetParent(parent, worldPositionStays: false);

            Light light = go.GetComponent<Light>();
            if (light == null)
                light = go.AddComponent<Light>();

            light.type = LightType.Directional;
            light.intensity = intensity;
            light.color = color;
            light.shadows = LightShadows.Soft;
            go.transform.rotation = Quaternion.Euler(euler);
        }

        private static void EnsureGround(Transform parent)
        {
            if (GameObject.Find("Stable Demo Ground") != null)
                return;

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Stable Demo Ground";
            if (parent != null)
                ground.transform.SetParent(parent, worldPositionStays: false);
            ground.transform.position = new Vector3(0f, 0f, 2.2f);
            ground.transform.localScale = new Vector3(0.42f, 1f, 0.42f);

            Collider collider = ground.GetComponent<Collider>();
            if (collider != null)
                Object.Destroy(collider);

            Renderer renderer = ground.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = CreateTransparentMaterial(GroundColor);

            CreateGrid(parent);
        }

        private static void CreateGrid(Transform parent)
        {
            GameObject gridRoot = new GameObject("Stable Demo Reference Grid");
            if (parent != null)
                gridRoot.transform.SetParent(parent, worldPositionStays: false);
            gridRoot.transform.position = new Vector3(0f, 0.011f, 2.2f);

            const int halfLines = 5;
            const float step = 0.4f;
            const float extent = halfLines * step;
            for (int i = -halfLines; i <= halfLines; i++)
            {
                float p = i * step;
                CreateLine(gridRoot.transform, new Vector3(-extent, 0f, p), new Vector3(extent, 0f, p), i == 0);
                CreateLine(gridRoot.transform, new Vector3(p, 0f, -extent), new Vector3(p, 0f, extent), i == 0);
            }
        }

        private static void CreateLine(Transform parent, Vector3 start, Vector3 end, bool axis)
        {
            GameObject go = new GameObject(axis ? "AxisLine" : "GridLine");
            go.transform.SetParent(parent, worldPositionStays: false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
            line.startWidth = axis ? 0.012f : 0.006f;
            line.endWidth = line.startWidth;
            line.sharedMaterial = CreateLineMaterial(axis ? new Color(0.42f, 0.5f, 0.58f, 0.78f) : GridColor);
        }

        private static Material CreateTransparentMaterial(Color color)
        {
            Material material = HoloLensSafeMaterialUtility.CreateMaterial(color, "StableDemoEnvironment transparent", true, false);
            if (material == null)
                return null;

            return material;
        }

        private static Material CreateLineMaterial(Color color)
        {
            return HoloLensSafeMaterialUtility.CreateMaterial(color, "StableDemoEnvironment line", false, false);
        }

        private static void EnsureVisibilityTestCube(Transform parent)
        {
            GameObject existing = GameObject.Find("Stable Visibility Test Cube");
            GameObject cube = existing != null ? existing : GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Stable Visibility Test Cube";

            if (existing == null && parent != null)
                cube.transform.SetParent(parent, worldPositionStays: false);

            cube.transform.position = new Vector3(0f, 0f, 2f);
            cube.transform.rotation = Quaternion.identity;
            cube.transform.localScale = new Vector3(0.25f, 0.25f, 0.25f);

            Renderer renderer = cube.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = CreateVisibilityCubeMaterial();
        }

        private static Material CreateVisibilityCubeMaterial()
        {
            return HoloLensSafeMaterialUtility.CreateMaterial(VisibilityCubeColor, "StableDemoEnvironment visibility cube", false, true);
        }
    }
}
