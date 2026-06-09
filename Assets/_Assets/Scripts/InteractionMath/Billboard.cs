using UnityEngine;

namespace HoloLensApp.Interaction.Math
{
    /// <summary>
    /// Makes the attached object face the main camera.
    /// Useful for World Space floating UIs in XR.
    /// </summary>
    public class Billboard : MonoBehaviour
    {
        private Camera _mainCamera;

        private void Start()
        {
            _mainCamera = Camera.main;
        }

        private void LateUpdate()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null) return;
            }

            // Make the UI look at the camera. Since the forward vector of UI Canvas is usually Z,
            // we invert the forward direction so the text doesn't appear mirrored.
            transform.forward = transform.position - _mainCamera.transform.position;
        }
    }
}
