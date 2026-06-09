#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace HoloLensApp.StableDemo
{
    public sealed class StableEditorDemoInput : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 1.05f;
        [SerializeField] private float fastMoveMultiplier = 2.4f;
        [SerializeField] private float lookSensitivity = 0.085f;
        [SerializeField] private float orbitSensitivity = 0.14f;
        [SerializeField] private float zoomSpeed = 0.9f;
        [SerializeField] private float selectedObjectRotateSpeed = 0.25f;
        [SerializeField] private float minCameraDistance = 0.85f;
        [SerializeField] private float maxFocusDistance = 5.5f;
        [SerializeField] private float focusPadding = 1.55f;
        [SerializeField] private float positionDamping = 12f;
        [SerializeField] private float rotationDamping = 14f;

        private Camera cameraReference;
        private StableDemoSceneController controller;
        private StableDemoObject draggedObject;
        private Plane dragPlane;
        private Vector3 dragOffset;
        private Vector3 defaultCameraLocalPosition;
        private Quaternion defaultCameraLocalRotation;
        private Vector3 targetPosition;
        private Quaternion targetRotation;
        private bool hasNavigationTarget;
        private Vector3 smoothedMoveVelocity;

        public void Initialize(Camera camera, StableDemoSceneController sceneController)
        {
            cameraReference = camera;
            controller = sceneController;
            if (cameraReference == null)
                return;

            defaultCameraLocalPosition = cameraReference.transform.localPosition;
            defaultCameraLocalRotation = cameraReference.transform.localRotation;
            targetPosition = cameraReference.transform.position;
            targetRotation = cameraReference.transform.rotation;
            hasNavigationTarget = true;
        }

        public bool FocusPreferredTargetForValidation(out string source)
        {
            source = string.Empty;
            if (cameraReference == null || controller == null)
                return false;

            EnsureNavigationTarget();
            if (!TryGetFocusBounds(out Bounds bounds, out source))
                return false;

            Focus(bounds);
            cameraReference.transform.SetPositionAndRotation(targetPosition, targetRotation);
            return true;
        }

        private void Update()
        {
            if (cameraReference == null || controller == null || Keyboard.current == null || Mouse.current == null)
                return;

            EnsureNavigationTarget();
            HandleKeyboardMovement();
            HandleSelectedObjectRotation();
            HandleMouseLookOrOrbit();
            HandleMouseDragObject();
            HandleZoom();
            HandleFocusShortcuts();
            ApplyCameraSmoothing();
        }

        private void EnsureNavigationTarget()
        {
            if (hasNavigationTarget)
                return;

            targetPosition = cameraReference.transform.position;
            targetRotation = cameraReference.transform.rotation;
            hasNavigationTarget = true;
        }

        private void HandleKeyboardMovement()
        {
            Keyboard keyboard = Keyboard.current;
            Transform cam = cameraReference.transform;
            Vector3 move = Vector3.zero;

            if (keyboard.wKey.isPressed)
                move += cam.forward;
            if (keyboard.sKey.isPressed)
                move -= cam.forward;
            if (keyboard.dKey.isPressed)
                move += cam.right;
            if (keyboard.aKey.isPressed)
                move -= cam.right;
            if (keyboard.eKey.isPressed)
                move += Vector3.up;
            if (keyboard.qKey.isPressed)
                move -= Vector3.up;

            float speed = keyboard.leftShiftKey.isPressed ? moveSpeed * fastMoveMultiplier : moveSpeed;
            Vector3 desiredVelocity = move.sqrMagnitude > 0.001f ? move.normalized * speed : Vector3.zero;
            smoothedMoveVelocity = Vector3.Lerp(smoothedMoveVelocity, desiredVelocity, 1f - Mathf.Exp(-10f * Time.deltaTime));
            targetPosition += smoothedMoveVelocity * Time.deltaTime;

            if (keyboard.leftArrowKey.isPressed)
                OrbitAroundFocus(-orbitSensitivity * 68f * Time.deltaTime);
            if (keyboard.rightArrowKey.isPressed)
                OrbitAroundFocus(orbitSensitivity * 68f * Time.deltaTime);
        }

        private void HandleMouseLookOrOrbit()
        {
            Mouse mouse = Mouse.current;
            if (!mouse.rightButton.isPressed || IsPointerOverUI())
                return;

            Vector2 delta = mouse.delta.ReadValue();
            if (delta.sqrMagnitude <= 0.001f)
                return;

            if (Keyboard.current.leftAltKey.isPressed || Keyboard.current.rightAltKey.isPressed)
            {
                OrbitAroundFocus(delta.x * orbitSensitivity);
                return;
            }

            Vector3 euler = targetRotation.eulerAngles;
            float pitch = NormalizeAngle(euler.x) - delta.y * lookSensitivity;
            float yaw = euler.y + delta.x * lookSensitivity;
            pitch = Mathf.Clamp(pitch, -82f, 82f);
            targetRotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        private void HandleMouseDragObject()
        {
            if (Keyboard.current.rKey.isPressed)
                return;

            Mouse mouse = Mouse.current;
            if (mouse.leftButton.wasPressedThisFrame && !IsPointerOverUI())
                BeginDrag();

            if (mouse.leftButton.isPressed && draggedObject != null)
                ContinueDrag();

            if (mouse.leftButton.wasReleasedThisFrame)
                EndDrag();
        }

        private void BeginDrag()
        {
            if (!TryRaycastStableObject(out StableDemoObject obj, out Vector3 hitPoint))
            {
                if (!TryGetPreferredManipulationObject(out obj))
                    return;

                Ray fallbackRay = cameraReference.ScreenPointToRay(Mouse.current.position.ReadValue());
                Plane fallbackPlane = new Plane(-cameraReference.transform.forward, obj.transform.position);
                if (!fallbackPlane.Raycast(fallbackRay, out float enter))
                    return;

                hitPoint = fallbackRay.GetPoint(enter);
            }

            draggedObject = obj;
            controller.Selection.Select(obj, explicitSelection: true);
            dragPlane = new Plane(-cameraReference.transform.forward, obj.transform.position);
            dragOffset = obj.transform.position - hitPoint;
            ZeroBody(draggedObject);
            controller.SetEditorStatus($"Selected {obj}. Dragging with mouse.");
        }

        private void ContinueDrag()
        {
            Ray ray = cameraReference.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (!dragPlane.Raycast(ray, out float enter))
                return;

            Vector3 target = ray.GetPoint(enter) + dragOffset;
            draggedObject.transform.position = target;
            ZeroBody(draggedObject);
            Physics.SyncTransforms();
        }

        private void EndDrag()
        {
            if (draggedObject != null)
                ZeroBody(draggedObject);

            draggedObject = null;
        }

        private void HandleSelectedObjectRotation()
        {
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            bool rotateMouse = keyboard.rKey.isPressed && mouse.leftButton.isPressed && !IsPointerOverUI();
            bool rotateKeyboard = keyboard.zKey.isPressed || keyboard.xKey.isPressed;

            if (!rotateMouse && !rotateKeyboard)
                return;

            if (!TryGetPreferredManipulationObject(out StableDemoObject obj))
            {
                controller.SetEditorStatus("Rotate: select a stable object first.");
                return;
            }

            if (rotateMouse)
            {
                Vector2 delta = mouse.delta.ReadValue();
                if (delta.sqrMagnitude <= 0.001f)
                    return;

                Quaternion yaw = Quaternion.AngleAxis(-delta.x * selectedObjectRotateSpeed, Vector3.up);
                Quaternion pitch = Quaternion.AngleAxis(delta.y * selectedObjectRotateSpeed, cameraReference.transform.right);
                obj.transform.rotation = yaw * pitch * obj.transform.rotation;
            }
            else
            {
                float direction = keyboard.zKey.isPressed ? 1f : -1f;
                obj.transform.Rotate(Vector3.up, direction * 72f * Time.deltaTime, Space.World);
            }

            ZeroBody(obj);
            Physics.SyncTransforms();
            controller.SetEditorStatus($"Rotating selected object: {obj}. HoloLens: grab with hand ray/pinch; two hands rotate.");
        }

        private void HandleZoom()
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) < 0.01f)
                return;

            Vector3 focus = TryGetFocusBounds(out Bounds bounds, out _) ? bounds.center : targetPosition + targetRotation * Vector3.forward * 1.8f;
            Vector3 proposed = targetPosition + (targetRotation * Vector3.forward) * scroll * zoomSpeed * Time.deltaTime;
            float distance = Vector3.Distance(proposed, focus);
            if (distance < minCameraDistance)
                proposed = focus + (proposed - focus).normalized * minCameraDistance;

            targetPosition = proposed;
        }

        private void HandleFocusShortcuts()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard.fKey.wasPressedThisFrame)
                FocusPreferredTarget();

            if (keyboard.hKey.wasPressedThisFrame)
                ResetCamera();
        }

        private void FocusPreferredTarget()
        {
            if (!TryGetFocusBounds(out Bounds bounds, out string source))
            {
                controller.SetEditorStatus("Focus: no stable generated object yet.");
                return;
            }

            Focus(bounds);
            controller.SetEditorStatus($"Focus: framed {source} without moving objects.");
        }

        private void Focus(Bounds bounds)
        {
            Vector3 focus = bounds.center;
            float radius = Mathf.Max(bounds.extents.magnitude, 0.18f);
            float distance = Mathf.Clamp(radius * focusPadding + 0.9f, minCameraDistance, maxFocusDistance);

            Vector3 currentDirection = targetPosition - focus;
            if (currentDirection.sqrMagnitude < 0.05f)
                currentDirection = -(targetRotation * Vector3.forward);
            currentDirection.y = Mathf.Clamp(currentDirection.y, -0.35f, 0.65f);
            if (currentDirection.sqrMagnitude < 0.05f)
                currentDirection = new Vector3(0f, 0.18f, -1f);

            Vector3 direction = currentDirection.normalized;
            targetPosition = focus + direction * distance + Vector3.up * 0.08f;
            targetRotation = Quaternion.LookRotation((focus - targetPosition).normalized, Vector3.up);
        }

        private void ResetCamera()
        {
            Transform cam = cameraReference.transform;
            cam.localPosition = defaultCameraLocalPosition;
            cam.localRotation = defaultCameraLocalRotation;
            targetPosition = cam.position;
            targetRotation = cam.rotation;
            smoothedMoveVelocity = Vector3.zero;
            controller.SetEditorStatus("Editor camera reset.");
        }

        private void OrbitAroundFocus(float yawDegrees)
        {
            Vector3 focus;
            if (TryGetFocusBounds(out Bounds bounds, out _))
                focus = bounds.center;
            else
                focus = targetPosition + targetRotation * Vector3.forward * 1.7f;

            Quaternion rotation = Quaternion.AngleAxis(yawDegrees, Vector3.up);
            Vector3 offset = targetPosition - focus;
            float distance = Mathf.Clamp(offset.magnitude, minCameraDistance, maxFocusDistance);
            if (offset.sqrMagnitude < 0.01f)
                offset = -(targetRotation * Vector3.forward) * distance;

            offset = (rotation * offset).normalized * distance;
            targetPosition = focus + offset;
            targetRotation = Quaternion.LookRotation((focus - targetPosition).normalized, Vector3.up);
        }

        private void ApplyCameraSmoothing()
        {
            Transform cam = cameraReference.transform;
            float positionT = 1f - Mathf.Exp(-positionDamping * Time.deltaTime);
            float rotationT = 1f - Mathf.Exp(-rotationDamping * Time.deltaTime);
            cam.position = Vector3.Lerp(cam.position, targetPosition, positionT);
            cam.rotation = Quaternion.Slerp(cam.rotation, targetRotation, rotationT);
        }

        private bool TryGetFocusBounds(out Bounds bounds, out string source)
        {
            bounds = default;
            source = string.Empty;

            StableDemoObject result = controller.LastOperationResult;
            if (IsGenerated(result) && TryBuildBounds(new[] { result }, out bounds))
            {
                source = $"operation result {result}";
                return true;
            }

            IReadOnlyList<StableDemoObject> selected = controller.Selection?.Selected;
            if (TryBuildBounds(selected, out bounds))
            {
                source = $"selected group ({CountValid(selected)} object(s))";
                return true;
            }

            StableOverlapGroup group = controller.CurrentOverlapGroup;
            if (group != null && group.IsValid)
            {
                bounds = group.Bounds;
                source = $"overlap group ({group.Count} object(s))";
                return true;
            }

            IReadOnlyList<StableDemoObject> generated = controller.GeneratedObjects;
            if (TryBuildLastGeneratedBounds(generated, out bounds, out int count))
            {
                source = $"last generated group ({count} object(s))";
                return true;
            }

            return false;
        }

        private bool TryBuildLastGeneratedBounds(IReadOnlyList<StableDemoObject> objects, out Bounds bounds, out int count)
        {
            bounds = default;
            count = 0;
            if (objects == null)
                return false;

            List<StableDemoObject> valid = new List<StableDemoObject>();
            for (int i = objects.Count - 1; i >= 0 && valid.Count < 5; i--)
            {
                StableDemoObject obj = objects[i];
                if (IsGenerated(obj))
                    valid.Add(obj);
            }

            valid.Reverse();
            count = valid.Count;
            return TryBuildBounds(valid, out bounds);
        }

        private bool TryBuildBounds(IReadOnlyList<StableDemoObject> objects, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;
            if (objects == null)
                return false;

            for (int i = 0; i < objects.Count; i++)
            {
                StableDemoObject obj = objects[i];
                if (!IsGenerated(obj))
                    continue;

                Bounds objectBounds = controller.GetWorldBounds(obj);
                if (objectBounds.size.sqrMagnitude < 0.001f)
                    objectBounds = new Bounds(obj.transform.position, Vector3.one * 0.2f);

                if (!hasBounds)
                {
                    bounds = objectBounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(objectBounds);
                }
            }

            return hasBounds;
        }

        private int CountValid(IReadOnlyList<StableDemoObject> objects)
        {
            int count = 0;
            if (objects == null)
                return 0;

            for (int i = 0; i < objects.Count; i++)
            {
                if (IsGenerated(objects[i]))
                    count++;
            }

            return count;
        }

        private bool TryRaycastStableObject(out StableDemoObject obj, out Vector3 hitPoint)
        {
            obj = null;
            hitPoint = Vector3.zero;

            Ray ray = cameraReference.ScreenPointToRay(Mouse.current.position.ReadValue());
            RaycastHit[] hits = Physics.RaycastAll(ray, 30f);
            System.Array.Sort(hits, (left, right) => left.distance.CompareTo(right.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                StableDemoObject candidate = hits[i].collider.GetComponentInParent<StableDemoObject>();
                if (!IsGenerated(candidate))
                    continue;

                obj = candidate;
                hitPoint = hits[i].point;
                return true;
            }

            return false;
        }

        private bool TryGetPreferredManipulationObject(out StableDemoObject obj)
        {
            obj = null;

            IReadOnlyList<StableDemoObject> selected = controller.Selection?.Selected;
            if (selected != null)
            {
                for (int i = selected.Count - 1; i >= 0; i--)
                {
                    if (IsGenerated(selected[i]))
                    {
                        obj = selected[i];
                        return true;
                    }
                }
            }

            StableDemoObject result = controller.LastOperationResult;
            if (IsGenerated(result))
            {
                obj = result;
                return true;
            }

            IReadOnlyList<StableDemoObject> generated = controller.GeneratedObjects;
            if (generated != null)
            {
                for (int i = generated.Count - 1; i >= 0; i--)
                {
                    if (IsGenerated(generated[i]))
                    {
                        obj = generated[i];
                        return true;
                    }
                }
            }

            return false;
        }

        private bool IsGenerated(StableDemoObject obj)
        {
            if (obj == null || !obj.gameObject.activeInHierarchy)
                return false;

            IReadOnlyList<StableDemoObject> objects = controller.GeneratedObjects;
            if (objects == null)
                return false;

            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] == obj)
                    return true;
            }

            return false;
        }

        private static void ZeroBody(StableDemoObject obj)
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

        private static bool IsPointerOverUI()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        private static float NormalizeAngle(float angle)
        {
            while (angle > 180f)
                angle -= 360f;
            while (angle < -180f)
                angle += 360f;
            return angle;
        }
    }
}
#endif
