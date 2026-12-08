using DuuuMiniGame.CameraSystem;
using PrimeTween;
using UnityEngine;

namespace DuuuMiniGame.Collectibles
{
    public enum DropTriggerMode
    {
        PressKeyInRange,   // 靠近按 F 键掉落
        AutoOnTriggerEnter // 靠近自动掉落
    }

    /// <summary>
    /// 挂载在岛屿上 Tag = collect 的景物（如 tree_01、gold_01、crystal_01、boneknife_01、触手等）上：
    /// - 基于水平距离检测玩家靠近（兼容物体本身已有的实心 Collider，无需额外 Trigger）
    /// - 同岛多个 collect 景物互不锁定，且支持离开后/冷却后重复触发掉落与重复拾取
    /// - 支持单物体或通过 CollectibleManager 全局配置掉落物品的缩放大小
    /// </summary>
    public class IslandDropSource : MonoBehaviour
    {
        [Header("掉落物品配置")]
        [Tooltip("对应 CollectibleManager 中的 itemId（默认同桥名，如 Bridge_01）")]
        public string itemId;
        [Tooltip("留空则自动从 CollectibleManager 按 itemId 读取图标")]
        public Sprite dropSprite;
        [Tooltip("可选：掉落物 Sprite 使用的 Cutout 材质（防半透明水面排序穿帮）")]
        public Material pickupSpriteMaterial;

        [Header("掉落物品大小配置")]
        [Tooltip("勾选后使用下方自定义大小；不勾选则使用 CollectibleManager 的全局/按物品大小配置")]
        public bool overrideDropScale = false;
        public Vector3 customDropScale = Vector3.one * 0.45f;

        [Header("触发方式与重复掉落设置")]
        public DropTriggerMode triggerMode = DropTriggerMode.AutoOnTriggerEnter;
        public KeyCode dropKey = KeyCode.F;
        [Tooltip("玩家靠近到该半径内即可触发掉落（米）")]
        [Min(0.5f)] public float detectRadius = 2.8f;
        [Tooltip("默认 false：同岛多个 collect 物体各自独立，互不锁定")]
        public bool onlyAllowOnePerIsland = false;
        [Tooltip("默认 true：同一景物支持重复触发掉落")]
        public bool allowRepeatDrop = true;
        [Tooltip("同一景物重复触发的冷却时间（秒）")]
        [Min(0.5f)] public float repeatCooldown = 2.0f;
        [Tooltip("自动掉落模式下，需离开检测范围再重新靠近才能再次掉落")]
        public bool requireLeaveRangeToRepeat = true;
        [Tooltip("可选：靠近时显示的提示物体（如 [F] 提示）")]
        public GameObject promptObject;
        [Tooltip("掉落后是否隐藏本景物（默认 false，保留树/矿石/触手本身）")]
        public bool hideVisualAfterDrop = false;
        public GameObject visualRoot;

        [Header("PrimeTween 掉落抛物线动画")]
        public Vector3 spawnStartOffset = new Vector3(0f, 1.0f, 0f);
        public float dropHorizontalDistance = 1.6f;
        public float dropArcHeight = 2.0f;
        [Min(0.1f)] public float dropDuration = 0.65f;
        [Tooltip("掉落物图片最底端距离地面的额外悬浮间隙（米）")]
        [Min(0f)] public float groundClearance = 0.2f;
        public float pickupTriggerRadius = 1.15f;

        public bool HasDropped { get; private set; }

        private CollectibleManager _collectibleManager;
        private Player _player;
        private bool _isPlayerInRange;
        private bool _waitingForLeave;
        private float _nextAllowedDropTime;
        private Tween _sourcePunchTween;

        private void Start()
        {
            _collectibleManager = FindObjectOfType<CollectibleManager>();
            _player = FindObjectOfType<Player>();

            if (dropSprite == null && _collectibleManager != null)
            {
                var entry = _collectibleManager.GetEntry(itemId);
                if (entry != null)
                    dropSprite = entry.icon;
            }

            if (promptObject != null)
                promptObject.SetActive(false);

            if (onlyAllowOnePerIsland && _collectibleManager != null && _collectibleManager.IsCollected(itemId))
            {
                HasDropped = true;
                if (hideVisualAfterDrop && visualRoot != null)
                    visualRoot.SetActive(false);
            }
        }

        private void Update()
        {
            if (onlyAllowOnePerIsland && _collectibleManager != null && _collectibleManager.IsCollected(itemId))
            {
                HasDropped = true;
                if (promptObject != null) promptObject.SetActive(false);
                return;
            }

            if (!allowRepeatDrop && HasDropped)
                return;

            if (_player == null)
            {
                _player = FindObjectOfType<Player>();
                if (_player == null) return;
            }

            Vector3 diff = _player.transform.position - transform.position;
            float sqrDist = diff.x * diff.x + diff.z * diff.z;
            bool inRangeNow = sqrDist <= detectRadius * detectRadius && Mathf.Abs(diff.y) <= 4.0f;

            if (!inRangeNow)
            {
                if (_isPlayerInRange)
                {
                    _isPlayerInRange = false;
                    if (promptObject != null)
                        promptObject.SetActive(false);
                }
                _waitingForLeave = false;
                return;
            }

            _isPlayerInRange = true;
            bool cooldownReady = Time.time >= _nextAllowedDropTime;

            if (triggerMode == DropTriggerMode.PressKeyInRange)
            {
                if (promptObject != null)
                    promptObject.SetActive(cooldownReady);

                if (cooldownReady && Input.GetKeyDown(dropKey))
                {
                    TriggerDrop();
                }
            }
            else if (triggerMode == DropTriggerMode.AutoOnTriggerEnter)
            {
                if (cooldownReady && !_waitingForLeave)
                {
                    TriggerDrop();
                    _waitingForLeave = requireLeaveRangeToRepeat;
                }
            }
        }

        public void TriggerDrop()
        {
            if (!allowRepeatDrop && HasDropped)
                return;

            if (allowRepeatDrop && Time.time < _nextAllowedDropTime)
                return;

            HasDropped = true;
            _nextAllowedDropTime = Time.time + repeatCooldown;

            if (promptObject != null)
                promptObject.SetActive(false);

            if (dropSprite == null && _collectibleManager != null)
            {
                var entry = _collectibleManager.GetEntry(itemId);
                if (entry != null)
                    dropSprite = entry.icon;
            }

            Vector3 targetPickupScale = ResolveDropScale();

            // 1. 源景物弹性抖动反馈（摇树/敲矿手感）
            Transform shakeTarget = visualRoot != null ? visualRoot.transform : transform;
            if (_sourcePunchTween.isAlive) _sourcePunchTween.Stop();
            _sourcePunchTween = Tween.PunchScale(shakeTarget, Vector3.one * 0.16f, 0.28f, frequency: 8);

            // 2. 计算精准贴地落点（按 Sprite 底部包围盒和缩放抬升，避免下半部分插进地面或台阶）
            float referenceGroundY = _player != null ? _player.transform.position.y : transform.position.y;

            Vector3 dir = _player != null
                ? (_player.transform.position - transform.position)
                : transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
                dir = Vector3.forward;
            dir.Normalize();

            Vector3 candidateLanding = transform.position + dir * dropHorizontalDistance;
            Vector3 landingPos = ComputeSafeLandingPosition(candidateLanding, referenceGroundY, dropSprite, targetPickupScale);

            float startY = Mathf.Max(Mathf.Min(transform.position.y + spawnStartOffset.y, referenceGroundY + 1.5f), landingPos.y);
            Vector3 startPos = new Vector3(transform.position.x + spawnStartOffset.x, startY, transform.position.z + spawnStartOffset.z);

            // 3. 动态创建掉落拾取物体
            GameObject dropGo = new GameObject($"DropPickup_{itemId}");
            dropGo.transform.position = startPos;
            dropGo.transform.localScale = Vector3.zero;

            var sr = dropGo.AddComponent<SpriteRenderer>();
            sr.sprite = dropSprite;
            if (pickupSpriteMaterial != null)
                sr.sharedMaterial = pickupSpriteMaterial;

            var bb = dropGo.AddComponent<SpriteBillboard>();
            bb.lockYAxis = true;

            var sphereCol = dropGo.AddComponent<SphereCollider>();
            sphereCol.isTrigger = true;
            sphereCol.radius = pickupTriggerRadius;

            var pickup = dropGo.AddComponent<CollectiblePickup>();
            pickup.Initialize(itemId, _collectibleManager);

            // 4. PrimeTween 单通道抛物线弹落动画：交由该 pickup 自身生命周期管理，互不干扰
            float peakY = Mathf.Max(startPos.y, landingPos.y) + dropArcHeight;
            const float upRatio = 0.42f;

            Sequence dropSeq = Sequence.Create();
            dropSeq.Group(Tween.Custom(
                0f,
                1f,
                Mathf.Max(0.05f, dropDuration),
                onValueChange: t =>
                {
                    if (dropGo == null) return;
                    float omt = 1f - t;
                    float horizT = 1f - omt * omt * omt;
                    float x = Mathf.Lerp(startPos.x, landingPos.x, horizT);
                    float z = Mathf.Lerp(startPos.z, landingPos.z, horizT);

                    float y;
                    if (t < upRatio)
                    {
                        float u = t / upRatio;
                        float quadOut = 1f - (1f - u) * (1f - u);
                        y = Mathf.Lerp(startPos.y, peakY, quadOut);
                    }
                    else
                    {
                        float v = (t - upRatio) / (1f - upRatio);
                        y = Mathf.Lerp(peakY, landingPos.y, EvaluateOutBounce(v));
                    }

                    dropGo.transform.position = new Vector3(x, y, z);
                },
                ease: Ease.Linear));

            dropSeq.Group(Tween.Scale(dropGo.transform, Vector3.zero, targetPickupScale, Mathf.Max(0.05f, dropDuration * 0.5f), Ease.OutBack));

            dropSeq.ChainCallback(() =>
            {
                if (dropGo != null)
                    dropGo.transform.position = landingPos;

                if (pickup != null)
                    pickup.EnablePickup(pickupTriggerRadius);

                if (hideVisualAfterDrop && visualRoot != null)
                    visualRoot.SetActive(false);
            });

            pickup.BindDropSequence(dropSeq);
        }

        private Vector3 ComputeSafeLandingPosition(Vector3 candidateXZ, float referenceGroundY, Sprite sprite, Vector3 targetScale)
        {
            // 按 Sprite 局部底部偏移与缩放精准算出 Pivot 需高于地面的距离（居中 Pivot 也能完整浮在地面上方）
            float bottomBelowPivot = sprite != null
                ? Mathf.Max(0f, -sprite.bounds.min.y * targetScale.y)
                : 0.35f;
            float pivotOffsetY = bottomBelowPivot + groundClearance;

            // 使用半径 0.35m 的球形扫描向下找地面，在 Low-Poly 起伏台阶处自动取最高表面避免宽图下半截被土块削切
            Vector3 rayOrigin = new Vector3(candidateXZ.x, referenceGroundY + 2.2f, candidateXZ.z);
            RaycastHit[] hits = Physics.SphereCastAll(rayOrigin, 0.35f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);

            bool found = false;
            float highestGroundY = float.MinValue;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null)
                    continue;

                Transform hitTf = hit.collider.transform;
                if (_player != null && hitTf.IsChildOf(_player.transform))
                    continue;
                if (hitTf.IsChildOf(transform))
                    continue;
                if (hitTf.GetComponentInParent<IslandDropSource>() != null ||
                    hitTf.GetComponentInParent<CollectiblePickup>() != null ||
                    hitTf.GetComponentInParent<SpriteRenderer>() != null)
                    continue;

                float hitY = hit.point.y;
                if (hitY < referenceGroundY - 2.0f || hitY > referenceGroundY + 1.2f)
                    continue;

                if (hitY > highestGroundY)
                {
                    highestGroundY = hitY;
                    found = true;
                }
            }

            float finalGroundY = found ? highestGroundY : referenceGroundY;
            return new Vector3(candidateXZ.x, finalGroundY + pivotOffsetY, candidateXZ.z);
        }

        private static float EvaluateOutBounce(float x)
        {
            const float n1 = 7.5625f;
            const float d1 = 2.75f;

            if (x < 1f / d1)
            {
                return n1 * x * x;
            }
            else if (x < 2f / d1)
            {
                x -= 1.5f / d1;
                return n1 * x * x + 0.75f;
            }
            else if (x < 2.5f / d1)
            {
                x -= 2.25f / d1;
                return n1 * x * x + 0.9375f;
            }
            else
            {
                x -= 2.625f / d1;
                return n1 * x * x + 0.984375f;
            }
        }

        private Vector3 ResolveDropScale()
        {
            if (overrideDropScale)
                return customDropScale;

            if (_collectibleManager != null)
                return _collectibleManager.GetDropScale(itemId);

            return customDropScale;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.7f, 0.1f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, detectRadius);
        }

        private void OnDestroy()
        {
            if (_sourcePunchTween.isAlive) _sourcePunchTween.Stop();
        }
    }
}
