using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Terraforge.Interaction
{
    /// <summary>
    /// Orbit / pan / zoom-to-cursor / perspective↔orthographic rig (PLAN.md T1.6, §6 input map).
    /// Input moves a target pose; the camera follows with critically damped smoothing (SmoothDamp).
    /// Projection switches by blending matched matrices over <see cref="ProjectionBlendSeconds"/>.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRig : MonoBehaviour
    {
        public const string ActionMapName = "Viewport";
        public const float ProjectionBlendSeconds = 0.35f;
        public const float ClickSlopPx = 4f;
        public const float FocusDistance = 8000f;
        public const float MaxScrollPerFrame = 5f;

        public delegate bool SurfacePick(Ray ray, out Vector3 hit);

        [SerializeField] InputActionAsset _actions;
        [SerializeField] Vector3 _homeFocus = new Vector3(0f, 1500f, 0f);
        [SerializeField, Min(0.01f)] float _smoothTime = 0.12f;
        [SerializeField] float _orbitDegPerPx = 0.25f;
        [SerializeField, Range(0.5f, 0.99f)] float _zoomPerNotch = 0.85f;

        /// <summary>Surface hit for zoom-to-cursor. T1.7 installs the heightfield picker; null → plane at focus height.</summary>
        public SurfacePick Picker;
        /// <summary>True when the screen point is over a UI panel (installed by T1.11); blocks drag start and wheel.</summary>
        public Func<Vector2, bool> PointerOverUi;
        /// <summary>LMB click without drag: (screen position, shift held). Consumed by T1.7 select and T1.10 profile A/B.</summary>
        public event Action<Vector2, bool> Clicked;
        /// <summary>World point that F focuses; set by selection (T1.7). Null → F does nothing.</summary>
        public Vector3? FocusTarget;

        Camera _camera;
        InputActionMap _map;
        InputAction _point, _look, _primary, _pan, _zoom, _shift, _toggle, _reset, _focusKey, _top;

        Vector3 _focus, _tFocus, _vFocus;
        float _yaw, _tYaw, _vYaw;
        float _pitch, _tPitch, _vPitch;
        float _dist, _tDist, _vDist;
        float _homeYaw, _homePitch, _homeDist;
        float _blend;
        bool _orthoTarget, _customProjection;
        bool _primaryDown, _primaryDragging, _panning;
        Vector2 _pressPos;

        public Camera Camera => _camera != null ? _camera : _camera = GetComponent<Camera>();
        public InputActionAsset Actions => _actions;
        public Vector3 HomeFocus => _homeFocus;
        public Vector3 Focus => _focus;
        public float Yaw => _yaw;
        public float Pitch => _pitch;
        public float Distance => _dist;
        /// <summary>0 = perspective, 1 = orthographic (linear progress; the matrix blend is eased).</summary>
        public float ProjectionBlend => _blend;
        public bool OrthographicTarget => _orthoTarget;
        /// <summary>Pointer position in screen pixels (bottom-left origin); NaN when input is not bound.</summary>
        public Vector2 PointerPosition => _point != null && _map != null ? _point.ReadValue<Vector2>() : new Vector2(float.NaN, float.NaN);
        public bool IsDragging => _primaryDragging || _panning;
        public InputAction FindAction(string name) => _map?.FindAction(name);
        /// <summary>When false, viewport input does not move the camera; a driver (benchmark, presentation) sets the pose.</summary>
        public bool InputEnabled { get; set; } = true;

        /// <summary>Target pose for scripted drivers; the camera follows with the same critically damped smoothing.</summary>
        public void SetTargetPose(Vector3 focus, float yaw, float pitch, float distance)
        {
            _tFocus = focus;
            _tYaw = Mathf.Repeat(yaw, 360f);
            _tPitch = CameraMath.ClampPitch(pitch);
            _tDist = CameraMath.ClampDistance(distance);
        }

        public float WorldPerPixel =>CameraMath.WorldPerPixel(_dist, Camera.fieldOfView, Screen.height);

        void Awake()
        {
            CameraMath.FromPose(transform.position, _homeFocus, out _homeYaw, out _homePitch, out _homeDist);
            _homePitch = CameraMath.ClampPitch(_homePitch);
            _homeDist = CameraMath.ClampDistance(_homeDist);
            ResetView();
            SnapToTarget();
        }

        void OnEnable()
        {
            if (_actions == null)
            {
                Debug.LogWarning("CameraRig: no InputActionAsset assigned; run TERRAFORGE/Build Scene", this);
                return;
            }
            _map = _actions.FindActionMap(ActionMapName, throwIfNotFound: true);
            _point = _map.FindAction("Point", true);
            _look = _map.FindAction("Look", true);
            _primary = _map.FindAction("Primary", true);
            _pan = _map.FindAction("Pan", true);
            _zoom = _map.FindAction("Zoom", true);
            _shift = _map.FindAction("Shift", true);
            _toggle = _map.FindAction("ToggleProjection", true);
            _reset = _map.FindAction("ResetCamera", true);
            _focusKey = _map.FindAction("FocusSelection", true);
            _top = _map.FindAction("TopView", true);
            _map.Enable();
        }

        void OnDisable()
        {
            _map?.Disable();
            _map = null;
            if (_customProjection) { Camera.ResetProjectionMatrix(); _customProjection = false; }
        }

        void Update()
        {
            if (_map != null && InputEnabled) HandleInput();
            Step(Time.unscaledDeltaTime);
            Apply();
        }

        // ---- commands (also used by UI buttons in T1.11) -------------------------------------------

        public void ToggleProjection() => _orthoTarget = !_orthoTarget;

        public void ResetView()
        {
            _tFocus = _homeFocus;
            _tYaw = _homeYaw;
            _tPitch = _homePitch;
            _tDist = _homeDist;
            _orthoTarget = false;
        }

        public void FocusSelection()
        {
            if (!FocusTarget.HasValue) return;
            _tFocus = FocusTarget.Value;
            _tDist = CameraMath.ClampDistance(Mathf.Min(_tDist, FocusDistance));
        }

        public void TopView()
        {
            _tPitch = CameraMath.MaxPitch;
            _tYaw = 0f;
        }

        public void SnapToTarget()
        {
            _focus = _tFocus; _yaw = _tYaw; _pitch = _tPitch; _dist = _tDist;
            _vFocus = Vector3.zero; _vYaw = _vPitch = _vDist = 0f;
            _blend = _orthoTarget ? 1f : 0f;
        }

        // ---- input ---------------------------------------------------------------------------------

        void HandleInput()
        {
            Vector2 p = _point.ReadValue<Vector2>();
            Vector2 delta = _look.ReadValue<Vector2>();
            bool overUi = PointerOverUi != null && PointerOverUi(p);

            if (_primary.WasPressedThisFrame() && !overUi)
            {
                _primaryDown = true;
                _primaryDragging = false;
                _pressPos = p;
            }
            if (_primaryDown)
            {
                if (!_primaryDragging && (p - _pressPos).sqrMagnitude > ClickSlopPx * ClickSlopPx) _primaryDragging = true;
                if (_primaryDragging) Orbit(delta);
                if (!_primary.IsPressed())
                {
                    if (!_primaryDragging) Clicked?.Invoke(p, _shift.IsPressed());
                    _primaryDown = _primaryDragging = false;
                }
            }

            if (_pan.WasPressedThisFrame() && !overUi) _panning = true;
            if (_panning)
            {
                if (_pan.IsPressed()) Pan(delta);
                else _panning = false;
            }

            float scroll = _zoom.ReadValue<float>();
            if (scroll != 0f && !overUi && !_primaryDragging && !_panning) ZoomAtCursor(p, scroll);

            if (_toggle.WasPressedThisFrame()) ToggleProjection();
            if (_reset.WasPressedThisFrame()) ResetView();
            if (_focusKey.WasPressedThisFrame()) FocusSelection();
            if (_top.WasPressedThisFrame()) TopView();
        }

        void Orbit(Vector2 deltaPx)
        {
            _tYaw = Mathf.Repeat(_tYaw + deltaPx.x * _orbitDegPerPx, 360f);
            _tPitch = CameraMath.ClampPitch(_tPitch - deltaPx.y * _orbitDegPerPx);
        }

        void Pan(Vector2 deltaPx)
        {
            float wpp = CameraMath.WorldPerPixel(_tDist, Camera.fieldOfView, Screen.height);
            CameraMath.GroundAxes(_yaw, out Vector3 right, out Vector3 forward);
            _tFocus -= (right * deltaPx.x + forward * deltaPx.y) * wpp;
        }

        void ZoomAtCursor(Vector2 screen, float scroll)
        {
            float factor = Mathf.Pow(_zoomPerNotch, Mathf.Clamp(scroll, -MaxScrollPerFrame, MaxScrollPerFrame));
            Ray ray = Camera.ScreenPointToRay(screen);
            Vector3 pivot = _tFocus;
            bool hit = Picker != null && Picker(ray, out pivot);
            if (!hit && !IntersectFocusPlane(ray, out pivot)) pivot = _tFocus;
            CameraMath.ZoomAbout(_tFocus, _tDist, pivot, factor, out _tFocus, out _tDist);
        }

        bool IntersectFocusPlane(Ray ray, out Vector3 hit)
        {
            hit = default;
            if (ray.direction.y > -1e-4f) return false;
            float t = (_tFocus.y - ray.origin.y) / ray.direction.y;
            if (t < 0f || t > 2f * CameraMath.MaxDistance) return false;
            hit = ray.origin + ray.direction * t;
            return true;
        }

        // ---- smoothing + projection ----------------------------------------------------------------

        void Step(float dt)
        {
            if (dt <= 0f) return;
            _focus = Vector3.SmoothDamp(_focus, _tFocus, ref _vFocus, _smoothTime, Mathf.Infinity, dt);
            _yaw = Mathf.Repeat(Mathf.SmoothDampAngle(_yaw, _tYaw, ref _vYaw, _smoothTime, Mathf.Infinity, dt), 360f);
            _pitch = CameraMath.ClampPitch(Mathf.SmoothDamp(_pitch, _tPitch, ref _vPitch, _smoothTime, Mathf.Infinity, dt));
            _dist = CameraMath.ClampDistance(Mathf.SmoothDamp(_dist, _tDist, ref _vDist, _smoothTime, Mathf.Infinity, dt));
            _blend = Mathf.MoveTowards(_blend, _orthoTarget ? 1f : 0f, dt / ProjectionBlendSeconds);
        }

        void Apply()
        {
            Camera cam = Camera;
            Quaternion q = CameraMath.Orientation(_yaw, _pitch);
            float standoff = _blend >= 1f ? Mathf.Max(_dist, CameraMath.OrthoStandoff) : _dist;
            transform.SetPositionAndRotation(_focus - q * Vector3.forward * standoff, q);

            float size = CameraMath.MatchedOrthoSize(_dist, cam.fieldOfView);
            if (_blend <= 0f || _blend >= 1f)
            {
                if (_customProjection) { cam.ResetProjectionMatrix(); _customProjection = false; }
                cam.orthographic = _blend >= 1f;
                if (cam.orthographic) cam.orthographicSize = size;
                return;
            }

            cam.orthographic = false;
            float aspect = cam.aspect;
            Matrix4x4 persp = Matrix4x4.Perspective(cam.fieldOfView, aspect, cam.nearClipPlane, cam.farClipPlane);
            Matrix4x4 ortho = Matrix4x4.Ortho(-size * aspect, size * aspect, -size, size, cam.nearClipPlane, cam.farClipPlane);
            cam.projectionMatrix = CameraMath.BlendProjection(persp, ortho, CameraMath.EaseInOutCubic(_blend));
            _customProjection = true;
        }
    }
}
