using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace HoloLensApp.StableDemo
{
    public static class StableDemoRuntimeValidator
    {
        public static bool RunAll(out string report)
        {
            StringBuilder builder = new StringBuilder();
            bool ok = true;

            ok &= ValidatePromptCount("2 küp oluştur", StableDemoShape.Cube, 2, builder);
            ok &= ValidatePromptCount("3 küp oluştur", StableDemoShape.Cube, 3, builder);
            ok &= ValidatePromptCount("5 küp oluştur", StableDemoShape.Cube, 5, builder);
            ok &= ValidatePromptCount("10 küp oluştur", StableDemoShape.Cube, 10, builder);
            ok &= ValidatePromptCount("iki küp oluştur", StableDemoShape.Cube, 2, builder);
            ok &= ValidatePromptCount("üç küp oluştur", StableDemoShape.Cube, 3, builder);
            ok &= ValidatePromptCount("beş küp oluştur", StableDemoShape.Cube, 5, builder);
            ok &= ValidatePromptCount("on küp oluştur", StableDemoShape.Cube, 10, builder);
            ok &= ValidatePromptCount("create 2 cubes", StableDemoShape.Cube, 2, builder);
            ok &= ValidatePromptCount("create three cubes", StableDemoShape.Cube, 3, builder);
            ok &= ValidatePromptCount("create 10 cylinders", StableDemoShape.Cylinder, 10, builder);
            ok &= ValidateButtonAndPromptCube(builder);
            ok &= ValidateInvalidCount(builder);
            ok &= ValidateOperationPaths(builder);
            ok &= ValidateSelectedPairPriority(builder);
            ok &= ValidateMoveRotateManipulation(builder);
            ok &= ValidateOverlapDetectionCounts(builder);
            ok &= ValidateOverlapOperationPriority(builder);
            ok &= ValidateMultiObjectUnion(builder);
            ok &= ValidateMixedShapeOverlapUnion(builder);
            ok &= ValidateMultiObjectPairOperationFailsSafely(builder);

            report = builder.ToString();
            return ok;
        }

        private static bool ValidatePromptCount(string prompt, StableDemoShape expectedShape, int expectedCount, StringBuilder report)
        {
            using (ValidationScene scene = new ValidationScene())
            {
                bool parsed = StableCommandParser.TryParse(prompt, out StableGeometryCommand command, out string error);
                if (!parsed)
                    return Fail(report, $"{prompt}: parser failed: {error}");

                if (command.Count != expectedCount || command.Shape != expectedShape || command.Action != StableDemoAction.Create)
                    return Fail(report, $"{prompt}: parsed {command.Action}/{command.Shape}/{command.Count}, expected create/{expectedShape}/{expectedCount}");

                bool executed = scene.Controller.ExecutePrompt(prompt, out _);
                IReadOnlyList<StableDemoObject> objects = scene.Controller.GeneratedObjects;
                if (!executed || objects == null || objects.Count != expectedCount)
                    return Fail(report, $"{prompt}: created {objects?.Count ?? 0}, expected {expectedCount}");

                for (int i = 0; i < objects.Count; i++)
                {
                    if (!ValidateObject(objects[i], expectedShape, out string objectError))
                        return Fail(report, $"{prompt}: object {i} invalid: {objectError}");
                }

                report.AppendLine($"PASS {prompt} -> {expectedCount} {expectedShape}");
                return true;
            }
        }

        private static bool ValidateButtonAndPromptCube(StringBuilder report)
        {
            using (ValidationScene promptScene = new ValidationScene())
            using (ValidationScene buttonScene = new ValidationScene())
            {
                bool promptOk = promptScene.Controller.ExecutePrompt("create cube", out _);
                bool buttonOk = buttonScene.Controller.ExecuteButtonCreate(StableDemoShape.Cube);

                if (!promptOk || !buttonOk)
                    return Fail(report, "cube prompt/button execution failed");

                StableDemoObject promptObject = promptScene.Controller.GeneratedObjects[0];
                StableDemoObject buttonObject = buttonScene.Controller.GeneratedObjects[0];
                if (!ValidateObject(promptObject, StableDemoShape.Cube, out string promptError))
                    return Fail(report, $"prompt cube invalid: {promptError}");
                if (!ValidateObject(buttonObject, StableDemoShape.Cube, out string buttonError))
                    return Fail(report, $"button cube invalid: {buttonError}");

                report.AppendLine("PASS cube button and prompt cube share stable executor/factory component signature");
                return true;
            }
        }

        private static bool ValidateInvalidCount(StringBuilder report)
        {
            bool parsed = StableCommandParser.TryParse("11 küp oluştur", out _, out string error);
            if (parsed)
                return Fail(report, "invalid count 11 was accepted");

            if (string.IsNullOrWhiteSpace(error) || !error.Contains("1-10"))
                return Fail(report, $"invalid count error was unclear: {error}");

            report.AppendLine("PASS invalid count 11 rejected with clear 1-10 status");
            return true;
        }

        private static bool ValidateOperationPaths(StringBuilder report)
        {
            if (!ValidateOperationPrompt("birleştir", StableDemoAction.Union, report))
                return false;
            if (!ValidateOperationPrompt("kesiştir", StableDemoAction.Intersection, report))
                return false;
            if (!ValidateOperationPrompt("çıkar", StableDemoAction.Subtraction, report))
                return false;
            if (!ValidateButtonOperation(StableDemoAction.Union, report))
                return false;

            report.AppendLine("PASS operation prompts/buttons use stable executor and deterministic last-two targets");
            return true;
        }

        private static bool ValidateOperationPrompt(string prompt, StableDemoAction action, StringBuilder report)
        {
            using (ValidationScene scene = new ValidationScene())
            {
                if (!scene.Controller.ExecutePrompt("2 küp oluştur", out _))
                    return Fail(report, $"{prompt}: setup create failed");

                OverlapFirstTwo(scene);

                if (!scene.Controller.ExecutePrompt(prompt, out StableGeometryCommand parsed))
                    return Fail(report, $"{prompt}: operation prompt failed: {scene.Controller.LastStatus}");

                if (parsed == null || parsed.Action != action)
                    return Fail(report, $"{prompt}: parsed {parsed?.Action.ToString() ?? "null"}, expected {action}");

                if (scene.Controller.LastExecutionPath != "prompt->parser->executor")
                    return Fail(report, $"{prompt}: path {scene.Controller.LastExecutionPath}");

                IReadOnlyList<StableDemoObject> objects = scene.Controller.GeneratedObjects;
                if (objects == null || objects.Count != 1)
                    return Fail(report, $"{prompt}: generated count {objects?.Count ?? 0}, expected 1 result");

                if (!ValidateObject(objects[0], objects[0].Shape, out string objectError))
                    return Fail(report, $"{prompt}: result invalid: {objectError}");

                return true;
            }
        }

        private static bool ValidateButtonOperation(StableDemoAction action, StringBuilder report)
        {
            using (ValidationScene scene = new ValidationScene())
            {
                if (!scene.Controller.ExecutePrompt("2 küp oluştur", out _))
                    return Fail(report, $"{action}: setup create failed");

                OverlapFirstTwo(scene);

                if (!scene.Controller.ExecuteButtonOperation(action))
                    return Fail(report, $"{action}: button operation failed");

                if (scene.Controller.LastExecutionPath != "button->executor")
                    return Fail(report, $"{action}: button path {scene.Controller.LastExecutionPath}");

                IReadOnlyList<StableDemoObject> objects = scene.Controller.GeneratedObjects;
                if (objects == null || objects.Count != 1)
                    return Fail(report, $"{action}: generated count {objects?.Count ?? 0}, expected 1 result");

                if (!ValidateObject(objects[0], objects[0].Shape, out string objectError))
                    return Fail(report, $"{action}: result invalid: {objectError}");

                return true;
            }
        }

        private static bool ValidateSelectedPairPriority(StringBuilder report)
        {
            using (ValidationScene scene = new ValidationScene())
            {
                if (!scene.Controller.ExecutePrompt("3 küp oluştur", out _))
                    return Fail(report, "selected-pair setup create failed");

                IReadOnlyList<StableDemoObject> objects = scene.Controller.GeneratedObjects;
                StableDemoObject first = objects[0];
                StableDemoObject second = objects[1];
                StableDemoObject third = objects[2];
                first.transform.position = new Vector3(-0.1f, 1.5f, 2f);
                second.transform.position = new Vector3(0.1f, 1.5f, 2f);
                third.transform.position = new Vector3(1.5f, 1.5f, 2f);

                scene.Controller.Selection.Select(first, explicitSelection: true);
                scene.Controller.Selection.Select(second, explicitSelection: true);
                if (!scene.Controller.ExecuteButtonOperation(StableDemoAction.Union))
                    return Fail(report, "selected-pair union failed");

                if (!third.gameObject.activeInHierarchy)
                    return Fail(report, "selected-pair union affected unrelated third object");

                IReadOnlyList<StableDemoObject> remaining = scene.Controller.GeneratedObjects;
                if (remaining == null || remaining.Count != 2)
                    return Fail(report, $"selected-pair union remaining count {remaining?.Count ?? 0}, expected 2");

                report.AppendLine("PASS selected pair priority preserves unrelated generated objects");
                return true;
            }
        }

        private static bool ValidateMoveRotateManipulation(StringBuilder report)
        {
            using (ValidationScene scene = new ValidationScene())
            {
                if (!scene.Controller.ExecutePrompt("1 kup olustur", out _))
                    return Fail(report, "move/rotate setup create failed");

                StableDemoObject obj = scene.Controller.GeneratedObjects[0];
                Vector3 beforePosition = obj.transform.position;
                Quaternion beforeRotation = obj.transform.rotation;
                scene.Controller.Selection.Select(obj, explicitSelection: true);
                scene.Controller.MovePreferredObject(Vector3.right, 0.12f);
                scene.Controller.RotatePreferredObject(15f);

                if (Vector3.Distance(beforePosition, obj.transform.position) < 0.05f)
                    return Fail(report, "move preferred object did not change position");

                if (Quaternion.Angle(beforeRotation, obj.transform.rotation) < 5f)
                    return Fail(report, "rotate preferred object did not change rotation");

                report.AppendLine("PASS selected stable object can move and rotate through shared manipulation controls");
                return true;
            }
        }


        private static bool ValidateOverlapDetectionCounts(StringBuilder report)
        {
            if (!ValidateOverlapGroupCount(2, 2, report))
                return false;
            if (!ValidateOverlapGroupCount(3, 3, report))
                return false;
            if (!ValidateOverlapGroupCount(5, 5, report))
                return false;

            using (ValidationScene scene = new ValidationScene())
            {
                if (!scene.Controller.ExecutePrompt("5 küp oluştur", out _))
                    return Fail(report, "overlap exclusion setup failed");

                ClusterFirstObjects(scene, 4);
                scene.Controller.GeneratedObjects[4].transform.position = new Vector3(4f, 1.5f, 2f);
                SyncAndTick(scene);

                StableOverlapGroup group = scene.Controller.CurrentOverlapGroup;
                if (group == null || !group.IsValid || group.Count != 4)
                    return Fail(report, $"separated object exclusion group count {group?.Count ?? 0}, expected 4");

                report.AppendLine("PASS separated stable object is excluded from overlap group");
            }

            return true;
        }

        private static bool ValidateOverlapGroupCount(int createCount, int expectedGroupCount, StringBuilder report)
        {
            using (ValidationScene scene = new ValidationScene())
            {
                if (!scene.Controller.ExecutePrompt($"{createCount} küp oluştur", out _))
                    return Fail(report, $"overlap group {createCount}: setup create failed");

                ClusterFirstObjects(scene, createCount);
                SyncAndTick(scene);

                StableOverlapGroup group = scene.Controller.CurrentOverlapGroup;
                if (group == null || !group.IsValid || group.Count != expectedGroupCount)
                    return Fail(report, $"overlap group {createCount}: detected {group?.Count ?? 0}, expected {expectedGroupCount}");

                report.AppendLine($"PASS {createCount} cube overlap group detected -> {expectedGroupCount}");
                return true;
            }
        }

        private static bool ValidateOverlapOperationPriority(StringBuilder report)
        {
            using (ValidationScene promptScene = new ValidationScene())
            {
                if (!CreateOverlappedCubes(promptScene, 2))
                    return Fail(report, "prompt overlap priority setup failed");

                if (!promptScene.Controller.ExecutePrompt("birleştir", out _))
                    return Fail(report, $"prompt overlap union failed: {promptScene.Controller.LastStatus}");

                SyncAndTick(promptScene);
                if (promptScene.Controller.OverlapDetector == null ||
                    promptScene.Controller.GeneratedObjects.Count != 1 ||
                    promptScene.Controller.CurrentOverlapGroup.IsValid)
                {
                    return Fail(report, "prompt overlap union did not produce one stable result");
                }

                report.AppendLine("PASS prompt birleştir uses active overlap group");
            }

            using (ValidationScene buttonScene = new ValidationScene())
            {
                if (!CreateOverlappedCubes(buttonScene, 2))
                    return Fail(report, "main button overlap priority setup failed");

                if (!buttonScene.Controller.ExecuteButtonOperation(StableDemoAction.Union))
                    return Fail(report, $"main button overlap union failed: {buttonScene.Controller.LastStatus}");

                SyncAndTick(buttonScene);
                if (buttonScene.Controller.GeneratedObjects.Count != 1)
                    return Fail(report, $"main button overlap union result count {buttonScene.Controller.GeneratedObjects.Count}, expected 1");

                report.AppendLine("PASS main Union button uses active overlap group");
            }

            using (ValidationScene contextualScene = new ValidationScene())
            {
                if (!CreateOverlappedCubes(contextualScene, 2))
                    return Fail(report, "contextual overlap priority setup failed");

                if (!contextualScene.Controller.ExecuteContextualOperation(StableDemoAction.Union))
                    return Fail(report, $"contextual overlap union failed: {contextualScene.Controller.LastStatus}");

                SyncAndTick(contextualScene);
                if (contextualScene.Controller.GeneratedObjects.Count != 1 ||
                    contextualScene.Controller.LastExecutionPath != "contextual-ui->executor")
                {
                    return Fail(report, "contextual overlap union did not use contextual executor path");
                }

                report.AppendLine("PASS floating Union button path uses same operation manager");
            }

            return true;
        }

        private static bool ValidateMultiObjectUnion(StringBuilder report)
        {
            if (!ValidateUnionResultCount(2, report))
                return false;
            if (!ValidateUnionResultCount(3, report))
                return false;
            if (!ValidateUnionResultCount(5, report))
                return false;

            return true;
        }

        private static bool ValidateUnionResultCount(int count, StringBuilder report)
        {
            using (ValidationScene scene = new ValidationScene())
            {
                if (!CreateOverlappedCubes(scene, count))
                    return Fail(report, $"{count}-object union setup failed");

                if (!scene.Controller.ExecuteButtonOperation(StableDemoAction.Union))
                    return Fail(report, $"{count}-object union command failed");

                SyncAndTick(scene);
                IReadOnlyList<StableDemoObject> objects = scene.Controller.GeneratedObjects;
                if (objects == null || objects.Count != 1)
                    return Fail(report, $"{count}-object union result count {objects?.Count ?? 0}, expected 1");

                if (!ValidateObject(objects[0], objects[0].Shape, out string error))
                    return Fail(report, $"{count}-object union result invalid: {error}");

                report.AppendLine($"PASS {count}-object overlap union creates one stable interactable result");
                return true;
            }
        }

        private static bool ValidateMixedShapeOverlapUnion(StringBuilder report)
        {
            using (ValidationScene scene = new ValidationScene())
            {
                StableDemoShape[] shapes =
                {
                    StableDemoShape.Cube,
                    StableDemoShape.Cylinder,
                    StableDemoShape.Sphere,
                    StableDemoShape.TriangularPrism
                };

                for (int i = 0; i < shapes.Length; i++)
                    scene.Controller.ExecuteCommand(StableGeometryCommand.Create(shapes[i], 1));

                ClusterFirstObjects(scene, shapes.Length);
                SyncAndTick(scene);

                StableOverlapGroup group = scene.Controller.CurrentOverlapGroup;
                if (group == null || !group.IsValid || group.Count != shapes.Length)
                    return Fail(report, $"mixed shape overlap group count {group?.Count ?? 0}, expected {shapes.Length}");

                scene.Controller.ExecuteButtonOperation(StableDemoAction.Union);
                SyncAndTick(scene);
                IReadOnlyList<StableDemoObject> objects = scene.Controller.GeneratedObjects;
                if (objects == null || objects.Count != 1)
                    return Fail(report, $"mixed shape union result count {objects?.Count ?? 0}, expected 1");

                if (!ValidateObject(objects[0], objects[0].Shape, out string error))
                    return Fail(report, $"mixed shape union result invalid: {error}");

                report.AppendLine("PASS mixed cube/cylinder/sphere/triangular-prism overlap union creates stable result");
                return true;
            }
        }

        private static bool ValidateMultiObjectPairOperationFailsSafely(StringBuilder report)
        {
            using (ValidationScene intersectionScene = new ValidationScene())
            {
                if (!CreateOverlappedCubes(intersectionScene, 3))
                    return Fail(report, "multi intersection setup failed");

                intersectionScene.Controller.ExecuteButtonOperation(StableDemoAction.Intersection);
                if (intersectionScene.Controller.GeneratedObjects.Count != 3)
                    return Fail(report, "multi intersection changed object count");

                if (!intersectionScene.Controller.LastStatus.Contains("requires exactly two"))
                    return Fail(report, $"multi intersection status unclear: {intersectionScene.Controller.LastStatus}");
            }

            using (ValidationScene subtractionScene = new ValidationScene())
            {
                if (!CreateOverlappedCubes(subtractionScene, 3))
                    return Fail(report, "multi subtraction setup failed");

                subtractionScene.Controller.ExecuteButtonOperation(StableDemoAction.Subtraction);
                if (subtractionScene.Controller.GeneratedObjects.Count != 3)
                    return Fail(report, "multi subtraction changed object count");

                if (!subtractionScene.Controller.LastStatus.Contains("requires exactly two"))
                    return Fail(report, $"multi subtraction status unclear: {subtractionScene.Controller.LastStatus}");
            }

            report.AppendLine("PASS multi-object intersection/subtraction fail safely with clear status");
            return true;
        }

        private static void OverlapFirstTwo(ValidationScene scene)
        {
            IReadOnlyList<StableDemoObject> objects = scene.Controller.GeneratedObjects;
            if (objects == null || objects.Count < 2)
                return;

            objects[0].transform.position = new Vector3(-0.1f, 1.5f, 2f);
            objects[1].transform.position = new Vector3(0.1f, 1.5f, 2f);
        }

        private static bool CreateOverlappedCubes(ValidationScene scene, int count)
        {
            if (!scene.Controller.ExecutePrompt($"{count} küp oluştur", out _))
                return false;

            ClusterFirstObjects(scene, count);
            SyncAndTick(scene);
            return scene.Controller.CurrentOverlapGroup.IsValid && scene.Controller.CurrentOverlapGroup.Count == count;
        }

        private static void ClusterFirstObjects(ValidationScene scene, int count)
        {
            IReadOnlyList<StableDemoObject> objects = scene.Controller.GeneratedObjects;
            for (int i = 0; i < count && i < objects.Count; i++)
                objects[i].transform.position = new Vector3(i * 0.08f, 1.5f, 2f);
        }

        private static void SyncAndTick(ValidationScene scene)
        {
            Physics.SyncTransforms();
            scene.Controller.TickStableRuntime();
        }

        private static bool ValidateObject(StableDemoObject obj, StableDemoShape expectedShape, out string error)
        {
            error = string.Empty;
            if (obj == null)
            {
                error = "StableDemoObject missing";
                return false;
            }

            if (obj.Shape != expectedShape)
            {
                error = $"shape {obj.Shape} != {expectedShape}";
                return false;
            }

            if (obj.GetComponent<Collider>() == null)
            {
                error = "Collider missing";
                return false;
            }

            if (obj.GetComponent<Rigidbody>() == null)
            {
                error = "Rigidbody missing";
                return false;
            }

            if (obj.GetComponent<XRGrabInteractable>() == null)
            {
                error = "XRGrabInteractable missing";
                return false;
            }

            XRGrabInteractable grab = obj.GetComponent<XRGrabInteractable>();
            if (!grab.trackPosition || !grab.trackRotation || grab.selectMode != InteractableSelectMode.Multiple)
            {
                error = "XRGrabInteractable move/rotate settings incomplete";
                return false;
            }

            if (obj.GetComponent<XRGeneralGrabTransformer>() == null)
            {
                error = "XRGeneralGrabTransformer missing";
                return false;
            }

            if (obj.GetComponent<MeshFilter>() == null || obj.GetComponent<MeshRenderer>() == null)
            {
                error = "MeshFilter/MeshRenderer missing";
                return false;
            }

            return true;
        }

        private static bool Fail(StringBuilder report, string message)
        {
            report.AppendLine("FAIL " + message);
            return false;
        }

        private sealed class ValidationScene : System.IDisposable
        {
            private readonly GameObject root;
            private readonly GameObject cameraObject;

            public StableDemoSceneController Controller { get; }

            public ValidationScene()
            {
                root = new GameObject("StableDemoValidationRoot");
                GameObject geometryRoot = new GameObject("Stable_Geometry_Root_Validation");
                geometryRoot.transform.SetParent(root.transform, false);

                cameraObject = new GameObject("Validation Camera");
                Camera camera = cameraObject.AddComponent<Camera>();
                cameraObject.transform.position = new Vector3(0f, 1.6f, 0f);
                cameraObject.transform.rotation = Quaternion.identity;

                Controller = root.AddComponent<StableDemoSceneController>();
                Controller.Initialize(camera, geometryRoot.transform, null, _ => { });
            }

            public void Dispose()
            {
                if (root != null)
                    Object.DestroyImmediate(root);
                if (cameraObject != null)
                    Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
