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
    /// 放置在每个外岛上的收集物掉落源：
    /// 玩家靠近按 F（或自动）触发后，用 PrimeTween 非线性抛物线将对应收集物弹落到地面上，供玩家走近拾取。
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class IslandDropSource : MonoBehaviour
    {
        [Header("掉落物品配置")]
        [Tooltip("对应 CollectibleManager 中的 itemId（默认同桥名，如 Bridge_01）")]
        public string itemId;
        [Tooltip("留空则自动从 CollectibleManager 按 itemId 读取图标")]
        public Sprite dropSprite;
        [Tooltip("可选：掉落物 Sprite 使用的 Cutout 材质（防半透明排序穿帮）")]
        public Material pickupSpriteMaterial;

        [Header("触发方式")]
        public DropTriggerMode triggerMode = DropTriggerMode.PressKeyInRange;
        public KeyCode dropKey = KeyCode.F;
        [Tooltip("可选：靠近时显示的提示物体（如 [F] 提示）")]
        public GameObject promptObject;
        [Tooltip("可选：掉落后隐藏自身的视觉子节点")]
        public GameObject visualRoot;

        [Header("PrimeTween 掉落抛物线动画")]
        public Vector3 spawnStartOffset = new Vector3(0f, 1.0f, 0f);
        public float dropHorizontalDistance = 1.6f;
        public float dropArcHeight = 2.0f;
        [Min(0.1f)] public float dropDuration = 0.65f;
        public Vector3 pickupScale = Vector3.one * 0.45f;
        public float pickupTriggerRadius = 1.15f;

        public bool HasDropped { get; private set; }

        private CollectibleManager _collectibleManager;
        private bool _isPlayerInRange;
        private Transform _lastPlayerTransform;
        private Sequence _dropSequence;
        private Tween _sourcePunchTween;

        private void Start()
        {
            _collectibleManager = FindObjectOfType<CollectibleManager>();

            if (dropSprite == null && _collectibleManager != null)
            {
                var entry = _collectibleManager.GetEntry(itemId);
                if (entry != null)
                    dropSprite = entry.icon;
            }

            if (promptObject != null)
                promptObject.SetActive(false);

            // 若初始就已收集，隐藏状态
            if (_collectibleManager != null && _collectibleManager.IsCollected(itemId))
            {
                HasDropped = true;
                if (visualRoot != null) visualRoot.SetActive(false);
            }
        }

        private void Update()
        {
            if (HasDropped || !_isPlayerInRange)
                return;

            if (triggerMode == DropTriggerMode.PressKeyInRange && Input.GetKeyDown(dropKey))
            {
                TriggerDrop();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            Player player = other.GetComponentInParent<Player>();
            if (player == null && !other.CompareTag("Player"))
                return;

            _isPlayerInRange = true;
            _lastPlayerTransform = player != null ? player.transform : other.transform;

            if (!HasDropped)
            {
                if (triggerMode == DropTriggerMode.AutoOnTriggerEnter)
                {
                    TriggerDrop();
                }
                else if (promptObject != null)
                {
                    promptObject.SetActive(true);
                }
            }
        }

        private void OnTriggerExit(Collider other)
        {
            Player player = other.GetComponentInParent<Player>();
            if (player == null && !other.CompareTag("Player"))
                return;

            _isPlayerInRange = false;
            if (promptObject != null)
                promptObject.SetActive(false);
        }

        public void TriggerDrop()
        {
            if (HasDropped)
                return;

            HasDropped = true;
            if (promptObject != null)
                promptObject.SetActive(false);

            if (dropSprite == null && _collectibleManager != null)
            {
                var entry = _collectibleManager.GetEntry(itemId);
                if (entry != null)
                    dropSprite = entry.icon;
            }

            // 1. 源物体弹性抖动反馈
            Transform shakeTarget = visualRoot != null ? visualRoot.transform : transform;
            if (_sourcePunchTween.isAlive) _sourcePunchTween.Stop();
            _sourcePunchTween = Tween.PunchScale(shakeTarget, Vector3.one * 0.25f, 0.3f, frequency: 8);

            // 2. 计算落点（朝玩家方向或随机偏移一点，并向下射线贴合地面）
            Vector3 startPos = transform.position + spawnStartOffset;
            Vector3 dir = _lastPlayerTransform != null
                ? (_lastPlayerTransform.position - transform.position)
                : transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
                dir = Vector3.forward;
            dir.Normalize();

            Vector3 candidateLanding = transform.position + dir * dropHorizontalDistance;
            Vector3 landingPos = candidateLanding + Vector3.up * 0.35f;
            if (Physics.Raycast(candidateLanding + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                landingPos = hit.point + Vector3.up * 0.35f;
            }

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

            // 4. PrimeTween 非线性抛物线弹落动画：水平缓出 + 垂直先抛高再落地弹跳 + 缩放弹性弹出
            float upTime = dropDuration * 0.42f;
            float downTime = dropDuration * 0.58f;
            float peakY = Mathf.Max(startPos.y, landingPos.y) + dropArcHeight;

            _dropSequence = Sequence.Create();
            _dropSequence.Group(Tween.Custom(
                0f,
                1f,
                dropDuration,
                onValueChange: t =>
                {
                    if (dropGo == null) return;
                    Vector3 cur = dropGo.transform.position;
                    cur.x = Mathf.Lerp(startPos.x, landingPos.x, t);
                    cur.z = Mathf.Lerp(startPos.z, landingPos.z, t);
                    dropGo.transform.position = cur;
                },
                ease: Ease.OutCubic));

            _dropSequence.Group(
                Sequence.Create()
                    .Chain(Tween.PositionY(dropGo.transform, startPos.y, peakY, upTime, Ease.OutQuad))
                    .Chain(Tween.PositionY(dropGo.transform, peakY, landingPos.y, downTime, Ease.OutBounce)));

            _dropSequence.Group(Tween.Scale(dropGo.transform, Vector3.zero, pickupScale, dropDuration * 0.5f, Ease.OutBack));

            _dropSequence.ChainCallback(() =>
            {
                if (pickup != null)
                    pickup.EnablePickup();

                if (visualRoot != null)
                    visualRoot.SetActive(false);
            });
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = HasDropped ? Color.gray : new Color(1f, 0.55f, 0.1f, 0.95f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.6f, 0.5f);
        }

        private void OnDestroy()
        {
            if (_dropSequence.isAlive) _dropSequence.Stop();
            if (_sourcePunchTween.isAlive) _sourcePunchTween.Stop();
        }
    }
}
