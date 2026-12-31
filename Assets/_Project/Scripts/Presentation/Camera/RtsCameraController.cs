using UnityEngine;
using UnityEngine.InputSystem;

namespace TheWarOfLogistic.Presentation.Camera
{
    /// <summary>
    /// Smooth modern RTS camera using Unity's New Input System.
    /// Controls:
    /// - WASD / Arrow Keys: Pan (hold Shift to move faster)
    /// - Q / E or Right-Mouse Drag: Rotate camera yaw
    /// - Middle-Mouse Drag: Drag-pan ground
    /// - Mouse Scroll (or R / F): Zoom in/out with automatic pitch curve
    /// </summary>
    public sealed class RtsCameraController : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float panSpeed = 24f;
        [SerializeField] private float fastPanMultiplier = 2.2f;
        [SerializeField] private float panSmoothing = 12f;
        [SerializeField] private float dragPanSensitivity = 0.06f;

        [Header("Rotation")]
        [SerializeField] private float keyRotateSpeed = 90f;
        [SerializeField] private float mouseRotateSensitivity = 0.25f;
        [SerializeField] private float rotationSmoothing = 14f;

        [Header("Zoom & Pitch")]
        [SerializeField] private float minZoomDistance = 12f;
        [SerializeField] private float maxZoomDistance = 68f;
        [SerializeField] private float zoomScrollSensitivity = 0.05f;
        [SerializeField] private float zoomSmoothing = 10f;
        [SerializeField] private float minPitchAngle = 32f;
        [SerializeField] private float maxPitchAngle = 62f;

        [Header("Map Bounds")]
        [SerializeField] private Vector2 minBounds = new Vector2(0f, 0f);
        [SerializeField] private Vector2 maxBounds = new Vector2(128f, 128f);

        private Vector3 _targetFocusPosition;
        private Vector3 _currentFocusPosition;
        private float _targetYaw = 35f;
        private float _currentYaw = 35f;
        private float _targetZoom = 32f;
        private float _currentZoom = 32f;

        private bool _isInitialized;

        public void ConfigureBounds(Vector2 min, Vector2 max, Vector3 initialFocus)
        {
            minBounds = min;
            maxBounds = max;
            _targetFocusPosition = ClampToBounds(initialFocus);
            _currentFocusPosition = _targetFocusPosition;
            _currentYaw = _targetYaw;
            _currentZoom = _targetZoom;
            _isInitialized = true;
            ApplyCameraTransform();
        }

        private void Start()
        {
            if (!_isInitialized)
            {
                Vector3 center = new Vector3((minBounds.x + maxBounds.x) * 0.5f, 1.5f, (minBounds.y + maxBounds.y) * 0.5f);
                ConfigureBounds(minBounds, maxBounds, center);
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            HandleKeyboardInput(dt);
            HandleMouseInput();

            _targetFocusPosition = ClampToBounds(_targetFocusPosition);
            _targetZoom = Mathf.Clamp(_targetZoom, minZoomDistance, maxZoomDistance);

            float panLerp = 1f - Mathf.Exp(-panSmoothing * dt);
            float rotLerp = 1f - Mathf.Exp(-rotationSmoothing * dt);
            float zoomLerp = 1f - Mathf.Exp(-zoomSmoothing * dt);

            _currentFocusPosition = Vector3.Lerp(_currentFocusPosition, _targetFocusPosition, panLerp);
            _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw, rotLerp);
            _currentZoom = Mathf.Lerp(_currentZoom, _targetZoom, zoomLerp);

            ApplyCameraTransform();
        }

        private void HandleKeyboardInput(float dt)
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            Vector2 move = Vector2.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;

            if (move.sqrMagnitude > 0.001f)
            {
                move.Normalize();
                float zoomScale = Mathf.Lerp(0.65f, 2.0f, Mathf.InverseLerp(minZoomDistance, maxZoomDistance, _currentZoom));
                float speed = panSpeed * zoomScale;
                if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
                {
                    speed *= fastPanMultiplier;
                }

                Quaternion yawRot = Quaternion.Euler(0f, _currentYaw, 0f);
                Vector3 forward = yawRot * Vector3.forward;
                Vector3 right = yawRot * Vector3.right;
                _targetFocusPosition += (forward * move.y + right * move.x) * (speed * dt);
            }

            if (kb.qKey.isPressed) _targetYaw -= keyRotateSpeed * dt;
            if (kb.eKey.isPressed) _targetYaw += keyRotateSpeed * dt;

            if (kb.rKey.isPressed) _targetZoom -= 28f * dt;
            if (kb.fKey.isPressed) _targetZoom += 28f * dt;
        }

        private void HandleMouseInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                _targetZoom -= scrollY * zoomScrollSensitivity;
            }

            Vector2 mouseDelta = mouse.delta.ReadValue();

            // Right mouse drag orbits camera yaw.
            if (mouse.rightButton.isPressed)
            {
                _targetYaw += mouseDelta.x * mouseRotateSensitivity;
            }

            // Middle mouse drag pans the ground.
            if (mouse.middleButton.isPressed)
            {
                float zoomScale = Mathf.Lerp(0.6f, 2.2f, Mathf.InverseLerp(minZoomDistance, maxZoomDistance, _currentZoom));
                Quaternion yawRot = Quaternion.Euler(0f, _currentYaw, 0f);
                Vector3 forward = yawRot * Vector3.forward;
                Vector3 right = yawRot * Vector3.right;
                _targetFocusPosition -= (right * mouseDelta.x + forward * mouseDelta.y) * (dragPanSensitivity * zoomScale);
            }
        }

        private void ApplyCameraTransform()
        {
            float zoomT = Mathf.InverseLerp(minZoomDistance, maxZoomDistance, _currentZoom);
            float pitch = Mathf.Lerp(minPitchAngle, maxPitchAngle, zoomT);

            Quaternion rotation = Quaternion.Euler(pitch, _currentYaw, 0f);
            Vector3 offset = rotation * new Vector3(0f, 0f, -_currentZoom);

            transform.position = _currentFocusPosition + offset;
            transform.rotation = rotation;
        }

        private Vector3 ClampToBounds(Vector3 pos)
        {
            pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
            pos.z = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);
            return pos;
        }
    }
}
