using UnityEngine;

namespace DuuuMiniGame.Environment
{
    /// <summary>
    /// 池塘鱼游动控制器（用于 pool_scene 的 Animal_Fish_01 等鱼类）：
    /// - 自动约束在绑定的 LowPolyWaterv2 水域包围盒内（带边缘内缩防穿岸）
    /// - 具备自然随机巡航、平滑转向、游速律动、机身摆尾与轻微上下浮潜效果
    /// </summary>
    public class FishSwimController : MonoBehaviour
    {
        [Header("水域边界")]
        [Tooltip("绑定的水面 Renderer（如 pool_scene 下的 LowPolyWaterv2）；留空则自动在同岛层级中查找")]
        public Renderer waterBoundsRenderer;

        [Tooltip("距水面边界的内缩安全距离（米），避免鱼穿进岸边岩石")]
        [Min(0.1f)] public float edgePadding = 0.85f;

        [Tooltip("当无法找到水面 Renderer 时的默认巡航半径（绕初始点游动）")]
        [Min(0.5f)] public float fallbackSwimRadius = 2.5f;

        [Tooltip("相对初始高度（或水面）的游动深度偏移，保持鱼在水面下方游动")]
        public float swimYOffset = 0f;

        [Header("游动速度与转向")]
        [Min(0.1f)] public float swimSpeed = 1.6f;
        [Range(0f, 0.5f)] public float speedPulseRatio = 0.2f;
        [Min(0.5f)] public float turnSpeed = 3.2f;
        [Min(0.1f)] public float arriveDistance = 0.45f;
        public Vector2 retargetIntervalRange = new Vector2(2.2f, 4.8f);

        [Header("生动姿态（摆尾 & 轻度浮潜）")]
        [Tooltip("若鱼模型正面不是 +Z（如朝 +X 或 -Z），在此填入局部修正欧拉角（如 Y=90 或 Y=180）")]
        public Vector3 modelForwardOffsetEuler = Vector3.zero;
        public float tailWiggleAngle = 10f;
        public float tailWiggleSpeed = 7.5f;
        public float verticalWaveAmplitude = 0.08f;
        public float verticalWaveSpeed = 1.8f;

        private Vector3 _initialPosition;
        private Vector3 _targetPosition;
        private float _retargetTimer;
        private float _phaseOffset;
        private float _baseSwimY;
        private Quaternion _smoothHeading;

        private void Start()
        {
            _initialPosition = transform.position;
            _phaseOffset = Random.Range(0f, Mathf.PI * 2f);
            _smoothHeading = transform.rotation;

            if (waterBoundsRenderer == null)
                waterBoundsRenderer = FindWaterInSameIsland();

            _baseSwimY = _initialPosition.y + swimYOffset;
            PickNextTarget(preferFar: false);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _retargetTimer -= dt;

            Vector3 currentPos = transform.position;
            Vector3 toTarget = _targetPosition - currentPos;
            toTarget.y = 0f;

            if (toTarget.sqrMagnitude <= arriveDistance * arriveDistance || _retargetTimer <= 0f)
            {
                PickNextTarget(preferFar: true);
                toTarget = _targetPosition - currentPos;
                toTarget.y = 0f;
            }

            // 1. 平滑转向目标点
            if (toTarget.sqrMagnitude > 0.0004f)
            {
                Quaternion desiredHeading = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                _smoothHeading = Quaternion.Slerp(_smoothHeading, desiredHeading, 1f - Mathf.Exp(-turnSpeed * dt));
            }

            // 2. 沿当前航向推进（叠加摆尾加速律动）
            float time = Time.time + _phaseOffset;
            float pulse = 1f + Mathf.Sin(time * tailWiggleSpeed) * speedPulseRatio;
            Vector3 forwardDir = _smoothHeading * Vector3.forward;
            forwardDir.y = 0f;
            if (forwardDir.sqrMagnitude > 0.0001f)
                forwardDir.Normalize();

            Vector3 nextPos = currentPos + forwardDir * (swimSpeed * pulse * dt);

            // 3. 限制在水域安全边界内，防穿岸
            ClampToWaterXZ(ref nextPos);

            // 4. 柔和上下浮潜波动
            nextPos.y = _baseSwimY + Mathf.Sin(time * verticalWaveSpeed) * verticalWaveAmplitude;
            transform.position = nextPos;

            // 5. 叠加模型朝向修正与左右摆尾摇晃
            float wiggleY = Mathf.Sin(time * tailWiggleSpeed) * tailWiggleAngle;
            Quaternion wiggleRot = Quaternion.Euler(0f, wiggleY, 0f);
            Quaternion modelOffset = modelForwardOffsetEuler.sqrMagnitude > 0.0001f
                ? Quaternion.Euler(modelForwardOffsetEuler)
                : Quaternion.identity;

            transform.rotation = _smoothHeading * wiggleRot * modelOffset;
        }

        private void PickNextTarget(bool preferFar)
        {
            _retargetTimer = Random.Range(retargetIntervalRange.x, retargetIntervalRange.y);

            if (TryGetSwimBounds(out Vector3 minXZ, out Vector3 maxXZ))
            {
                Vector3 bestCandidate = _initialPosition;
                float bestDistSqr = -1f;
                int attempts = preferFar ? 5 : 1;

                for (int i = 0; i < attempts; i++)
                {
                    float rx = Random.Range(minXZ.x, maxXZ.x);
                    float rz = Random.Range(minXZ.z, maxXZ.z);
                    Vector3 candidate = new Vector3(rx, _baseSwimY, rz);
                    float dSqr = (candidate - transform.position).sqrMagnitude;
                    if (dSqr > bestDistSqr)
                    {
                        bestDistSqr = dSqr;
                        bestCandidate = candidate;
                    }
                }

                _targetPosition = bestCandidate;
            }
            else
            {
                Vector2 randCircle = Random.insideUnitCircle * fallbackSwimRadius;
                _targetPosition = new Vector3(_initialPosition.x + randCircle.x, _baseSwimY, _initialPosition.z + randCircle.y);
            }
        }

        private void ClampToWaterXZ(ref Vector3 pos)
        {
            if (TryGetSwimBounds(out Vector3 minXZ, out Vector3 maxXZ))
            {
                bool hitEdge = false;
                if (pos.x < minXZ.x) { pos.x = minXZ.x; hitEdge = true; }
                else if (pos.x > maxXZ.x) { pos.x = maxXZ.x; hitEdge = true; }

                if (pos.z < minXZ.z) { pos.z = minXZ.z; hitEdge = true; }
                else if (pos.z > maxXZ.z) { pos.z = maxXZ.z; hitEdge = true; }

                if (hitEdge)
                    PickNextTarget(preferFar: true);
            }
        }

        private bool TryGetSwimBounds(out Vector3 minXZ, out Vector3 maxXZ)
        {
            if (waterBoundsRenderer != null)
            {
                Bounds b = waterBoundsRenderer.bounds;
                float padX = Mathf.Min(edgePadding, b.extents.x * 0.7f);
                float padZ = Mathf.Min(edgePadding, b.extents.z * 0.7f);
                minXZ = new Vector3(b.min.x + padX, _baseSwimY, b.min.z + padZ);
                maxXZ = new Vector3(b.max.x - padX, _baseSwimY, b.max.z - padZ);
                return true;
            }

            minXZ = Vector3.zero;
            maxXZ = Vector3.zero;
            return false;
        }

        private Renderer FindWaterInSameIsland()
        {
            Transform searchRoot = transform.parent;
            while (searchRoot != null)
            {
                foreach (var r in searchRoot.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.gameObject.name.IndexOf("LowPolyWater", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return r;
                }
                if (searchRoot.name.IndexOf("pool", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    break;
                searchRoot = searchRoot.parent;
            }
            return null;
        }

        private void OnDrawGizmosSelected()
        {
            if (waterBoundsRenderer != null)
            {
                Bounds b = waterBoundsRenderer.bounds;
                float padX = Mathf.Min(edgePadding, b.extents.x * 0.7f);
                float padZ = Mathf.Min(edgePadding, b.extents.z * 0.7f);
                Vector3 size = new Vector3(Mathf.Max(0.1f, b.size.x - padX * 2f), 0.2f, Mathf.Max(0.1f, b.size.z - padZ * 2f));
                Gizmos.color = new Color(0.1f, 0.75f, 1f, 0.85f);
                Gizmos.DrawWireCube(new Vector3(b.center.x, transform.position.y, b.center.z), size);
            }
            else
            {
                Gizmos.color = new Color(0.1f, 0.75f, 1f, 0.85f);
                Gizmos.DrawWireSphere(transform.position, fallbackSwimRadius);
            }
        }
    }
}
