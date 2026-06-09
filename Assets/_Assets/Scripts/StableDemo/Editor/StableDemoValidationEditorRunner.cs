using HoloLensApp.StableDemo;
using UnityEditor;
using UnityEngine;

public static class StableDemoValidationEditorRunner
{
    public static void RunAll()
    {
        bool ok = StableDemoRuntimeValidator.RunAll(out string report);
        Debug.Log("[StableDemoValidation]\n" + report);
        if (!ok)
            throw new System.Exception("Stable demo validation failed.\n" + report);

        RunEditorCameraFocusValidation();

        if (Application.isBatchMode)
            EditorApplication.Exit(0);
    }

    private static void RunEditorCameraFocusValidation()
    {
        GameObject root = new GameObject("StableEditorFocusValidationRoot");
        GameObject geometryRoot = new GameObject("StableEditorFocusGeometryRoot");
        GameObject cameraObject = new GameObject("StableEditorFocusCamera");
        try
        {
            geometryRoot.transform.SetParent(root.transform, false);
            Camera camera = cameraObject.AddComponent<Camera>();
            cameraObject.transform.position = new Vector3(0f, 1.6f, 0f);
            cameraObject.transform.rotation = Quaternion.identity;

            StableDemoSceneController controller = root.AddComponent<StableDemoSceneController>();
            controller.Initialize(camera, geometryRoot.transform, null, _ => { });
            if (!controller.ExecutePrompt("2 kup olustur", out _))
                throw new System.Exception("Editor focus validation setup failed.");

            Vector3 firstBefore = controller.GeneratedObjects[0].transform.position;
            Vector3 secondBefore = controller.GeneratedObjects[1].transform.position;
            Bounds bounds = controller.GetWorldBounds(controller.GeneratedObjects[0]);
            bounds.Encapsulate(controller.GetWorldBounds(controller.GeneratedObjects[1]));

            StableEditorDemoInput input = root.AddComponent<StableEditorDemoInput>();
            input.Initialize(camera, controller);
            if (!input.FocusPreferredTargetForValidation(out string source))
                throw new System.Exception("Editor focus validation could not frame target.");

            float firstDelta = Vector3.Distance(firstBefore, controller.GeneratedObjects[0].transform.position);
            float secondDelta = Vector3.Distance(secondBefore, controller.GeneratedObjects[1].transform.position);
            float cameraDistance = Vector3.Distance(camera.transform.position, bounds.center);
            if (firstDelta > 0.0001f || secondDelta > 0.0001f)
                throw new System.Exception("Editor focus moved generated objects.");
            if (cameraDistance < 0.75f)
                throw new System.Exception($"Editor focus camera distance too close: {cameraDistance:0.00}");

            Debug.Log($"[StableDemoValidation] PASS editor F focus frames {source}, moves camera only, distance={cameraDistance:0.00}m");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(cameraObject);
        }
    }
}
