using Cinemachine;
using UnityEngine;

namespace DuuuMiniGame.CameraSystem
{
    /// <summary>
    /// 《饥荒》风格视角控制器：
    /// - 按 Q / E 每次绕目标平滑旋转固定角度（默认 45°）
    /// - 兼容挂载在 CinemachineVirtualCamera（如 PlayerFollowCamera）或普通 MainCamera 上
    /// </summary>
    public class DontStarveCameraController : MonoBehaviour
    {
        [Header("跟随目标")]
        public Transform target;
        public Vector3 targetOffset = new Vector3(0f, 1.2f, 0f);

        [Header("视角距离与俯仰")]
        [Min(2f)] public float distance = 14f;
        [Range(-60f, 75f)] public float pitchAngle = 25f;
        [Min(0.01f)] public float followSmoothTime = 0.12f;

        [Header("防跌落追踪保护")]
        [Tooltip("开启后，当玩家离地且 Y 坐标低于 minFollowY（掉出岛屿）时，镜头停止继续向下追踪")]
        public bool stopFollowBelowMinY = true;
        public float minFollowY = -7f;

        [Header("Q / E 饥荒式旋转")]
        public KeyCode rotateLeftKey = KeyCode.Q;
        public KeyCode rotateRightKey = KeyCode.E;
        [Tooltip("每次按键旋转的角度（经典饥荒为 45°，也可设为 90°）")]
        public float stepAngle = 45f;
        [Tooltip("单次旋转平滑耗时（秒）")]
        [Min(0.02f)] public float rotateSmoothTime = 0.12f;

        [Header("滚轮缩放（可选）")]
        public bool enableScrollZoom = true;
        public float zoomSpeed = 4f;
        public float minDistance = 6f;
        public float maxDistance = 28f;

        public float CurrentYaw => _currentYaw;
        public float TargetYaw => _targetYaw;
        public bool InputEnabled { get; set; } = true;
        public bool FollowPaused { get; private set; }

        private float _currentYaw;
        private float _targetYaw;
        private float _yawVelocity;
        private Vector3 _focusPosition;
        private Vector3 _focusVelocity;
        private bool _lookAtTargetOverride;
        private float _lookAtSmoothSpeed = 4f;
        private Player _targetPlayer;

        private void Start()
        {
            // 确保 Built-in Forward 管线下主相机开启深度纹理，避免 WebGL 调整阴影档位后 StylizedWater 深度/泡沫失效
            var mainCam = Camera.main;
            if (mainCam != null)
                mainCam.depthTextureMode |= DepthTextureMode.Depth;

            if (target == null)
            {
                var player = FindObjectOfType<Player>();
                if (player != null)
                    target = player.transform;
            }

            _targetPlayer = target != null ? target.GetComponent<Player>() : null;

            // 若挂在 CinemachineVirtualCamera 上，解除 Follow/LookAt 防止与 3rdPersonFollow 抢写位置
            var vcam = GetComponent<CinemachineVirtualCamera>();
            if (vcam != null)
            {
                vcam.Follow = null;
                vcam.LookAt = null;
            }

            // 继承初始水平朝向
            _currentYaw = transform.eulerAngles.y;
            _targetYaw = _currentYaw;

            if (target != null)
            {
                _focusPosition = target.position + targetOffset;
                ApplyTransformImmediate();
            }
        }

        private void Update()
        {
            if (!InputEnabled)
                return;

            if (Input.GetKeyDown(rotateLeftKey))
            {
                _targetYaw += stepAngle;
            }
            else if (Input.GetKeyDown(rotateRightKey))
            {
                _targetYaw -= stepAngle;
            }

            if (enableScrollZoom)
            {
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(scroll) > 0.001f)
                {
                    distance = Mathf.Clamp(distance - scroll * zoomSpeed, minDistance, maxDistance);
                }
            }
        }

        private void LateUpdate()
        {
            if (target == null)
                return;

            // 仅在玩家未站在地面且跌破 minFollowY，或外部显式暂停追踪时，镜头才停留在原安全焦点
            bool isTargetGrounded = _targetPlayer != null && _targetPlayer.IsGrounded;
            bool belowSafeHeight = stopFollowBelowMinY && !isTargetGrounded && target.position.y < minFollowY;
            if (!FollowPaused && !belowSafeHeight)
            {
                Vector3 desiredFocus = target.position + targetOffset;
                _focusPosition = Vector3.SmoothDamp(_focusPosition, desiredFocus, ref _focusVelocity, followSmoothTime);
            }

            _currentYaw = Mathf.SmoothDampAngle(_currentYaw, _targetYaw, ref _yawVelocity, rotateSmoothTime);

            ApplyTransformImmediate();
        }

        /// <summary>
        /// 切换镜头追踪目标（如结局时切换跟踪起飞的 UFO）
        /// </summary>
        public void FocusOnTarget(
            Transform newTarget,
            Vector3 newOffset,
            float newFollowSmoothTime = 0.35f,
            float? newPitchAngle = null,
            float? newDistance = null,
            bool lookAtTarget = false)
        {
            target = newTarget;
            _targetPlayer = newTarget != null ? newTarget.GetComponent<Player>() : null;
            targetOffset = newOffset;
            followSmoothTime = Mathf.Max(0.02f, newFollowSmoothTime);
            stopFollowBelowMinY = false;
            FollowPaused = false;
            InputEnabled = false;
            _lookAtTargetOverride = lookAtTarget;

            if (newPitchAngle.HasValue)
                pitchAngle = newPitchAngle.Value;
            if (newDistance.HasValue)
                distance = Mathf.Max(2f, newDistance.Value);
        }

        /// <summary>
        /// 暂停或恢复镜头对目标的追踪（用于玩家跌落/重生过程）
        /// </summary>
        public void SetFollowPaused(bool paused, bool snapToTargetWhenResumed = false)
        {
            FollowPaused = paused;
            if (paused)
            {
                _focusVelocity = Vector3.zero;
            }
            else if (snapToTargetWhenResumed && target != null)
            {
                _focusPosition = target.position + targetOffset;
                _focusVelocity = Vector3.zero;
                ApplyTransformImmediate();
            }
        }

        private void ApplyTransformImmediate()
        {
            Quaternion orbitRotation = Quaternion.Euler(pitchAngle, _currentYaw, 0f);
            Vector3 offset = orbitRotation * new Vector3(0f, 0f, -distance);

            transform.position = _focusPosition + offset;

            if (_lookAtTargetOverride && target != null)
            {
                Vector3 aimPoint = target.position + targetOffset;
                Vector3 dir = aimPoint - transform.position;
                if (dir.sqrMagnitude > 0.001f)
                {
                    Quaternion desiredRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, Time.deltaTime * _lookAtSmoothSpeed);
                    return;
                }
            }

            transform.rotation = orbitRotation;
        }
    }
}
