using UnityEngine;
using UnityEngine.InputSystem;

namespace TheWarOfLogistic.Presentation.Camera
{
    /// <summary>
    /// Crisp fixed-angle 2.5D Isometric strategy camera (like Age of Empires II DE / Stronghold / Settlers 2).
    /// Locked at 45-degree isometric yaw and 36-degree pitch so all painted 2D sprites align perfectly
    /// with the square grid without perspective distortion.
    /// Controls:
    /// - WASD / Arrow Keys: Pan (hold Shift for fast pan)
    /// - Middle-Mouse Drag (or Alt + Left Drag): Drag-pan ground
    /// - Mouse Scroll (or R / F): Smooth zoom in/out
    /// </summary>
    public sealed class RtsCameraController : MonoBehaviour
    {
        [Header("Fixed 2.5D Isometric Angle")]
        [SerializeField] private float fixedYaw = 45f;
        [SerializeField] private float fixedPitch = 36f;

        [Header("Movement")]
        [SerializeField] private float panSpeed = 24f;
        [SerializeField] private float fastPanMultiplier = 2.1f;
        [SerializeField] private float panSmoothing = 13f;
        [SerializeField] private float dragPanSensitivity = 0.06f;

        [Header("Zoom")]
        [SerializeField] private float minZoomDistance = 14f;
        [SerializeField] private float maxZoomDistance = 58f;
        [SerializeField] private float zoomScrollSensitivity = 0.05f;
        [SerializeField] private float zoomSmoothing = 11f;

        [Header("Map Bounds")]
        [SerializeField] private Vector2 minBounds = new Vector2(0f, 0f);
        [SerializeField] private Vector2 maxBounds = new Vector2(128f, 128f);

        private Vector3 _targetFocusPosition;
        private Vector3 _currentFocusPosition;
        private float _targetZoom = 28f;
        private float _currentZoom = 28f;
        private bool _isInitialized;

        public void ConfigureBounds(Vector2 min, Vector2 max, Vector3 initialFocus)
        {
            minBounds = min;
            maxBounds = max;
            _targetFocusPosition = ClampToBounds(initialFocus);
            _currentFocusPosition = _targetFocusPosition;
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
            float zoomLerp = 1f - Mathf.Exp(-zoomSmoothing * dt);

            _currentFocusPosition = Vector3.Lerp(_currentFocusPosition, _targetFocusPosition, panLerp);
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
                float zoomScale = Mathf.Lerp(0.65f, 1.9f, Mathf.InverseLerp(minZoomDistance, maxZoomDistance, _currentZoom));
                float speed = panSpeed * zoomScale;
                if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
                {
                    speed *= fastPanMultiplier;
                }

                Quaternion yawRot = Quaternion.Euler(0f, fixedYaw, 0f);
                Vector3 forward = yawRot * Vector3.forward;
                Vector3 right = yawRot * Vector3.right;
                _targetFocusPosition += (forward * move.y + right * move.x) * (speed * dt);
            }

            if (kb.rKey.isPressed) _targetZoom -= 26f * dt;
            if (kb.fKey.isPressed) _targetZoom += 26f * dt;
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
            if (mouse.middleButton.isPressed)
            {
                float zoomScale = Mathf.Lerp(0.6f, 2.0f, Mathf.InverseLerp(minZoomDistance, maxZoomDistance, _currentZoom));
                Quaternion yawRot = Quaternion.Euler(0f, fixedYaw, 0f);
                Vector3 forward = yawRot * Vector3.forward;
                Vector3 right = yawRot * Vector3.right;
                _targetFocusPosition -= (right * mouseDelta.x + forward * mouseDelta.y) * (dragPanSensitivity * zoomScale);
            }
        }

        private void ApplyCameraTransform()
        {
            Quaternion rotation = Quaternion.Euler(fixedPitch, fixedYaw, 0f);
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
