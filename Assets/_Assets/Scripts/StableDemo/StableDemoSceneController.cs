using System;
using System.Collections.Generic;
using UnityEngine;
using HoloLensApp.Interaction.CSG;

namespace HoloLensApp.StableDemo
{
    public sealed class StableDemoSceneController : MonoBehaviour
    {
        private StableGeometryFactory factory;
        private StableSelectionManager selection;
        private StableOperationManager operations;
        private StableOverlapDetector overlapDetector;
        private StableContextualOperationUI contextualOperationUI;
        private Action<string> statusSink;
        private Camera cameraReference;

        public string LastStatus { get; private set; } = string.Empty;
        public string LastExecutionPath { get; private set; } = string.Empty;
        public IReadOnlyList<StableDemoObject> GeneratedObjects => factory?.GeneratedObjects;
        public StableSelectionManager Selection => selection;
        public StableOverlapDetector OverlapDetector => overlapDetector;
        public StableOverlapGroup CurrentOverlapGroup => overlapDetector?.CurrentGroup ?? StableOverlapGroup.Empty;
        public StableDemoObject LastOperationResult => operations?.LastResult;

        public void Initialize(Camera camera, Transform geometryRoot, ICSGProvider csgProvider, Action<string> statusSink)
        {
            this.statusSink = statusSink;
            cameraReference = camera;
            selection = new StableSelectionManager();
            factory = new StableGeometryFactory(geometryRoot, camera);
            overlapDetector = new StableOverlapDetector(selection);
            operations = new StableOperationManager(factory, selection, csgProvider, SetStatus);
            operations.SetOverlapGroupProvider(() => overlapDetector.CurrentGroup);
            SetStatus("Stable HoloLens demo ready. HoloLens: hand ray + pinch. Editor: left-drag objects, RMB look, Alt+RMB/or arrows orbit, WASD/QE move, wheel zoom, F focus.");
        }

        public void SetContextualOperationUI(StableContextualOperationUI ui)
        {
            contextualOperationUI = ui;
        }

        public void TickStableRuntime(bool suppressContextualUI = false)
        {
            if (overlapDetector == null)
                return;

            overlapDetector.Evaluate(out StableOverlapGroup group, out bool changed);

            if (suppressContextualUI)
            {
                contextualOperationUI?.Hide();
                return;
            }

            contextualOperationUI?.SetGroup(group);
            contextualOperationUI?.Position();

            if (!changed)
                return;

            if (group.IsValid)
                SetStatus($"Overlap group detected: {group.Describe()}. Floating operation UI active.");
            else
                contextualOperationUI?.Hide();
        }

        public bool ExecutePrompt(string prompt, out StableGeometryCommand command)
        {
            if (!StableCommandParser.TryParse(prompt, out command, out string error))
            {
                SetStatus(error);
                return false;
            }

            LastExecutionPath = "prompt->parser->executor";
            return ExecuteCommand(command);
        }

        public bool ExecuteCommand(StableGeometryCommand command)
        {
            if (command == null)
            {
                SetStatus("Command is null.");
                return false;
            }

            switch (command.Action)
            {
                case StableDemoAction.Create:
                    return ExecuteCreate(command);
                case StableDemoAction.Reset:
                    ResetScene();
                    return true;
                case StableDemoAction.Union:
                case StableDemoAction.Intersection:
                case StableDemoAction.Subtraction:
                    operations.Execute(command.Action, StableOperationTargetSource.Auto);
                    return true;
                default:
                    SetStatus($"Unsupported command action: {command.Action}");
                    return false;
            }
        }

        public bool ExecuteButtonCreate(StableDemoShape shape)
        {
            return ExecuteButtonCreate(shape, 1);
        }

        public bool ExecuteButtonCreate(StableDemoShape shape, int count)
        {
            LastExecutionPath = "button->executor";
            return ExecuteCommand(StableGeometryCommand.Create(shape, count));
        }

        public bool ExecuteButtonOperation(StableDemoAction action)
        {
            LastExecutionPath = "button->executor";
            return ExecuteCommand(StableGeometryCommand.Operation(action));
        }

        public bool ExecuteContextualOperation(StableDemoAction action)
        {
            LastExecutionPath = "contextual-ui->executor";
            operations.Execute(action, StableOperationTargetSource.OverlapGroup);
            contextualOperationUI?.Hide();
            return true;
        }

        public bool ExecuteButtonReset()
        {
            LastExecutionPath = "button->executor";
            return ExecuteCommand(StableGeometryCommand.Reset());
        }

        public void SelectLastTwoForDemo()
        {
            if (selection == null)
            {
                SetStatus("Selection manager is not ready.");
                return;
            }

            if (!selection.TryGetLastGeneratedOperationGroup(out IReadOnlyList<StableDemoObject> group, out string reason))
            {
                SetStatus(reason);
                return;
            }

            selection.ClearSelection();
            for (int i = 0; i < group.Count; i++)
                selection.Select(group[i], explicitSelection: true);

            SetStatus($"Selected last two stable objects: {StableSelectionManager.DescribeObjects(group)}");
        }

        public void SelectPreferredForEditorShortcut()
        {
            if (selection == null || !selection.TryGetPreferredObject(out StableDemoObject obj))
            {
                SetStatus("G shortcut: no stable generated object to select.");
                return;
            }

            selection.Select(obj, explicitSelection: true);
            SetStatus($"G shortcut selected {obj}. HoloLens uses hand ray/pinch instead.");
        }

        public void SetEditorStatus(string message)
        {
            SetStatus(message);
        }

        public void MovePreferredObject(Vector3 cameraRelativeDirection, float distance)
        {
            if (!TryGetPreferredManipulationTarget(out StableDemoObject obj))
            {
                SetStatus("Move: select or create a stable object first.");
                return;
            }

            Vector3 worldDirection = ToCameraRelativeWorldDirection(cameraRelativeDirection);
            obj.transform.position += worldDirection * distance;
            StabilizeBody(obj);
            Physics.SyncTransforms();
            SetStatus($"Moved {obj}. HoloLens: hand ray/pinch grab also remains enabled.");
        }

        public void RotatePreferredObject(float yawDegrees)
        {
            if (!TryGetPreferredManipulationTarget(out StableDemoObject obj))
            {
                SetStatus("Rotate: select or create a stable object first.");
                return;
            }

            obj.transform.Rotate(Vector3.up, yawDegrees, Space.World);
            StabilizeBody(obj);
            Physics.SyncTransforms();
            SetStatus($"Rotated {obj} by {yawDegrees:0} degrees. HoloLens: two-hand grab rotation remains enabled.");
        }

        public void ResetScene()
        {
            selection?.ClearAll();
            factory?.ClearGenerated();
            overlapDetector?.Clear();
            contextualOperationUI?.Hide();
            SetStatus("Stable demo reset.");
        }

        public Bounds GetWorldBounds(StableDemoObject obj)
        {
            return factory != null ? factory.GetWorldBounds(obj) : new Bounds(Vector3.zero, Vector3.zero);
        }

        private bool TryGetPreferredManipulationTarget(out StableDemoObject obj)
        {
            if (selection != null && selection.TryGetPreferredObject(out obj) && IsValidStableObject(obj))
                return true;

            obj = LastOperationResult;
            if (IsValidStableObject(obj))
                return true;

            IReadOnlyList<StableDemoObject> objects = GeneratedObjects;
            if (objects != null)
            {
                for (int i = objects.Count - 1; i >= 0; i--)
                {
                    if (IsValidStableObject(objects[i]))
                    {
                        obj = objects[i];
                        return true;
                    }
                }
            }

            obj = null;
            return false;
        }

        private Vector3 ToCameraRelativeWorldDirection(Vector3 cameraRelativeDirection)
        {
            Transform cam = cameraReference != null ? cameraReference.transform : null;
            Vector3 right = cam != null ? cam.right : Vector3.right;
            Vector3 forward = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : Vector3.forward;
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;

            Vector3 world = right * cameraRelativeDirection.x + Vector3.up * cameraRelativeDirection.y + forward * cameraRelativeDirection.z;
            return world.sqrMagnitude > 0.001f ? world.normalized : Vector3.zero;
        }

        private static void StabilizeBody(StableDemoObject obj)
        {
            if (obj == null || obj.Body == null)
                return;

            bool wasKinematic = obj.Body.isKinematic;
            if (wasKinematic)
                obj.Body.isKinematic = false;

            obj.Body.velocity = Vector3.zero;
            obj.Body.angularVelocity = Vector3.zero;
            obj.Body.useGravity = false;
            obj.Body.isKinematic = wasKinematic;
        }

        private static bool IsValidStableObject(StableDemoObject obj)
        {
            return obj != null && obj.gameObject != null && obj.gameObject.activeInHierarchy;
        }

        private bool ExecuteCreate(StableGeometryCommand command)
        {
            if (command.Count < 1 || command.Count > StableCommandParser.MaxSupportedCount)
            {
                SetStatus($"Invalid count {command.Count}. Supported range is 1-{StableCommandParser.MaxSupportedCount}.");
                return false;
            }

            List<StableDemoObject> created = factory.Create(command);
            for (int i = 0; i < created.Count; i++)
                selection.Register(created[i]);

            SetStatus($"Created {created.Count} {command.Shape} object(s). Selection: {selection.DescribeSelection()}");
            return created.Count == command.Count;
        }

        private void SetStatus(string message)
        {
            LastStatus = message ?? string.Empty;
            Debug.Log($"[StableDemo] {LastStatus}");
            statusSink?.Invoke(LastStatus);
        }
    }
}
