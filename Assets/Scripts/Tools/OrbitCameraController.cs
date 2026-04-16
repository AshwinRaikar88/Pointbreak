using UnityEngine;
using UnityEngine.InputSystem;

namespace Pointbreak.Tools
{
    public class OrbitCameraController : MonoBehaviour
    {
        [Header("Target")]
        public Transform Target;
        public Vector3 PivotPoint = Vector3.zero;

        [Header("Rotation")]
        public float MouseOrbitSpeed = 0.2f;
        public float KeyRotateSpeed = 90f;

        [Header("Pan")]
        public float PanSpeed = 0.002f;

        [Header("Zoom")]
        public float ZoomSpeed = 2f;
        public float MinDistance = 0.1f;
        public float MaxDistance = 1000f;

        [Header("Keyboard Move")]
        public float MoveSpeed = 5f;
        public float BoostMultiplier = 3f;

        [Header("Smoothing")]
        public float Damping = 10f;

        // ---- state ----
        private Vector3 _pivot;
        private Vector3 _pivotTarget;

        private float _yaw;
        private float _pitch;
        private float _rollAngle;

        private float _distance;
        private float _distanceTarget;

        private Vector2 _lastMousePos;
        private bool _enabled = true;

        public bool Enabled { get => _enabled; set => _enabled = value; }

        private void Start()
        {
            _pivot = Target != null ? Target.position : PivotPoint;
            _pivotTarget = _pivot;

            Vector3 offset = transform.position - _pivot;
            _distance = offset.magnitude;
            _distanceTarget = _distance;

            Vector3 dir = offset.normalized;
            _yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            _pitch = Mathf.Asin(dir.y) * Mathf.Rad2Deg;
            _rollAngle = 0f;
        }

        private void Update()
        {
            if (!_enabled) return;

            HandleMouseInput();
            HandleKeyboardInput();
            SmoothApply();
        }

        // ------------------------
        private void HandleMouseInput()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 pos = mouse.position.ReadValue();

            // ORBIT (left drag)
            if (mouse.leftButton.wasPressedThisFrame) _lastMousePos = pos;

            if (mouse.leftButton.isPressed)
            {
                Vector2 delta = pos - _lastMousePos;
                _yaw += delta.x * MouseOrbitSpeed;
                _pitch -= delta.y * MouseOrbitSpeed;
                _pitch = Mathf.Clamp(_pitch, -89f, 89f); // prevent flipping
                _lastMousePos = pos;
            }

            // PAN (right / middle)
            if (mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)
                _lastMousePos = pos;

            if (mouse.rightButton.isPressed || mouse.middleButton.isPressed)
            {
                Vector2 delta = pos - _lastMousePos;
                float scale = _distanceTarget * PanSpeed;
                Vector3 right = transform.right;
                Vector3 up = transform.up;
                _pivotTarget -= right * delta.x * scale;
                _pivotTarget -= up    * delta.y * scale;
                _lastMousePos = pos;
            }

            // ZOOM
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                _distanceTarget -= scroll * ZoomSpeed;
                _distanceTarget = Mathf.Clamp(_distanceTarget, MinDistance, MaxDistance);
            }
        }

        // ------------------------
        private void HandleKeyboardInput()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            // Movement
            float moveSpeed = MoveSpeed * Time.deltaTime;
            if (kb.leftShiftKey.isPressed) moveSpeed *= BoostMultiplier;

            Vector3 move = Vector3.zero;
            if (kb.wKey.isPressed) move += transform.forward;
            if (kb.sKey.isPressed) move -= transform.forward;
            if (kb.aKey.isPressed) move -= transform.right;
            if (kb.dKey.isPressed) move += transform.right;
            if (kb.qKey.isPressed) move -= transform.up;
            if (kb.eKey.isPressed) move += transform.up;

            _pivotTarget += move * moveSpeed;

            // Keyboard rotation
            float rotSpeed = KeyRotateSpeed * Time.deltaTime;
            if (kb.leftArrowKey.isPressed) _yaw -= rotSpeed;
            if (kb.rightArrowKey.isPressed) _yaw += rotSpeed;
            if (kb.upArrowKey.isPressed) _pitch -= rotSpeed;
            if (kb.downArrowKey.isPressed) _pitch += rotSpeed;
            _pitch = Mathf.Clamp(_pitch, -89f, 89f);

            // Roll
            if (kb.uKey.isPressed) _rollAngle += rotSpeed;
            if (kb.iKey.isPressed) _rollAngle -= rotSpeed;
        }

        // ------------------------
        private void SmoothApply()
        {
            float t = Damping > 0 ? Time.deltaTime * Damping : 1f;
            _pivot = Vector3.Lerp(_pivot, _pivotTarget, t);
            _distance = Mathf.Lerp(_distance, _distanceTarget, t);

            // Compute rotation from yaw/pitch
            Quaternion orbit = Quaternion.Euler(_pitch, _yaw, 0f);

            // Apply roll around forward
            Quaternion roll = Quaternion.AngleAxis(_rollAngle, Vector3.forward);

            transform.rotation = orbit * roll;

            // Position
            Vector3 offset = transform.rotation * Vector3.back * _distance;
            transform.position = _pivot + offset;
        }

        // ------------------------
        public void FrameBounds(Bounds b)
        {
            _pivotTarget = b.center;
            float size = b.extents.magnitude;
            float fov = GetComponent<Camera>() != null ? GetComponent<Camera>().fieldOfView : Camera.main.fieldOfView;
            _distanceTarget = size / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.2f;
        }
    }
}