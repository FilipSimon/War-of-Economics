using UnityEngine;
using UnityEngine.InputSystem;

namespace TheWarOfLogistic.Presentation.Camera
{
    /// <summary>
    /// True ORTHOGRAPHIC 2.5D Isometric Camera (exact isometric angle: pitch 35.264 deg, yaw 45 deg).
    /// Eliminates perspective distortion completely so painted isometric buildings, trees, rocks,
    /// and ground grid align with 100% geometric accuracy across the entire screen!
    /// Controls:
    /// - WASD / Arrow Keys: Pan (hold Shift for fast pan)
    /// - Middle-Mouse Drag: Drag-pan ground
    /// - Mouse Scroll (or R / F): Smooth orthographic zoom
    /// </summary>
    public sealed class RtsCameraController : MonoBehaviour
    {
        [Header("Exact Isometric Projection")]
        [SerializeField] private float fixedYaw = 45f;
        [SerializeField] private float fixedPitch = 35.264f;
        [SerializeField] private float cameraOrbitDistance = 90f;

        [Header("Movement")]
        [SerializeField] private float panSpeed = 26f;
        [SerializeField] private float fastPanMultiplier = 2.0f;
        [SerializeField] private float panSmoothing = 14f;
        [SerializeField] private float dragPanSensitivity = 0.055f;

        [Header("Orthographic Zoom")]
        [SerializeField] private float minOrthoSize = 7.5f;
        [SerializeField] private float maxOrthoSize = 30f;
        [SerializeField] private float zoomScrollSensitivity = 0.032f;
        [SerializeField] private float zoomSmoothing = 12f;

        [Header("Map Bounds")]
        [SerializeField] private Vector2 minBounds = new Vector2(20f, 20f);
        [SerializeField] private Vector2 maxBounds = new Vector2(172f, 172f);

        private UnityEngine.Camera _cam;
        private Vector3 _targetFocusPosition;
        private Vector3 _currentFocusPosition;
        private float _targetOrthoSize = 15.5f;
        private float _currentOrthoSize = 15.5f;
        private bool _isInitialized;

        public void ConfigureBounds(Vector2 min, Vector2 max, Vector3 initialFocus)
        {
            _cam = GetComponent<UnityEngine.Camera>();
            if (_cam != null)
            {
                _cam.orthographic = true;
                _cam.nearClipPlane = -80f;
                _cam.farClipPlane = 400f;
            }

            minBounds = min;
            maxBounds = max;
            _targetFocusPosition = ClampToBounds(initialFocus);
            _currentFocusPosition = _targetFocusPosition;
            _currentOrthoSize = _targetOrthoSize;
            _isInitialized = true;
            ApplyCameraTransform();
        }

        private void Start()
        {
            if (!_isInitialized)
            {
                Vector3 center = new Vector3((minBounds.x + maxBounds.x) * 0.5f, 1.4f, (minBounds.y + maxBounds.y) * 0.5f);
                ConfigureBounds(minBounds, maxBounds, center);
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            HandleKeyboardInput(dt);
            HandleMouseInput();

            _targetFocusPosition = ClampToBounds(_targetFocusPosition);
            _targetOrthoSize = Mathf.Clamp(_targetOrthoSize, minOrthoSize, maxOrthoSize);

            float panLerp = 1f - Mathf.Exp(-panSmoothing * dt);
            float zoomLerp = 1f - Mathf.Exp(-zoomSmoothing * dt);

            _currentFocusPosition = Vector3.Lerp(_currentFocusPosition, _targetFocusPosition, panLerp);
            _currentOrthoSize = Mathf.Lerp(_currentOrthoSize, _targetOrthoSize, zoomLerp);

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
                float zoomScale = Mathf.Lerp(0.6f, 2.0f, Mathf.InverseLerp(minOrthoSize, maxOrthoSize, _currentOrthoSize));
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

            if (kb.rKey.isPressed) _targetOrthoSize -= 14f * dt;
            if (kb.fKey.isPressed) _targetOrthoSize += 14f * dt;
        }

        private void HandleMouseInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                _targetOrthoSize -= scrollY * zoomScrollSensitivity;
            }

            Vector2 mouseDelta = mouse.delta.ReadValue();
            if (mouse.middleButton.isPressed)
            {
                float zoomScale = _currentOrthoSize / 15f;
                Quaternion yawRot = Quaternion.Euler(0f, fixedYaw, 0f);
                Vector3 forward = yawRot * Vector3.forward;
                Vector3 right = yawRot * Vector3.right;
                _targetFocusPosition -= (right * mouseDelta.x + forward * mouseDelta.y) * (dragPanSensitivity * zoomScale);
            }
        }

        private void ApplyCameraTransform()
        {
            Quaternion rotation = Quaternion.Euler(fixedPitch, fixedYaw, 0f);
            Vector3 offset = rotation * new Vector3(0f, 0f, -cameraOrbitDistance);

            transform.position = _currentFocusPosition + offset;
            transform.rotation = rotation;

            if (_cam != null)
            {
                _cam.orthographic = true;
                _cam.orthographicSize = _currentOrthoSize;
            }
        }

        private Vector3 ClampToBounds(Vector3 pos)
        {
            pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
            pos.z = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);
            return pos;
        }
    }
}
