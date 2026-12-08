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
    /// - 靠近自动或按 F 触发后，用 PrimeTween 非线性抛物线将对应收集物抖落到地面上，供玩家拾取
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

        [Header("触发方式与检测范围")]
        public DropTriggerMode triggerMode = DropTriggerMode.AutoOnTriggerEnter;
        public KeyCode dropKey = KeyCode.F;
        [Tooltip("玩家靠近到该半径内即可触发掉落（米）")]
        [Min(0.5f)] public float detectRadius = 2.8f;
        [Tooltip("该岛对应的收集物一旦已被玩家拾取，同岛其余 collect 景物是否停止再掉落")]
        public bool stopIfItemAlreadyCollected = true;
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
        public float pickupTriggerRadius = 1.15f;

        public bool HasDropped { get; private set; }

        private CollectibleManager _collectibleManager;
        private Player _player;
        private bool _isPlayerInRange;
        private Sequence _dropSequence;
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

            if (stopIfItemAlreadyCollected && _collectibleManager != null && _collectibleManager.IsCollected(itemId))
            {
                HasDropped = true;
                if (hideVisualAfterDrop && visualRoot != null)
                    visualRoot.SetActive(false);
            }
        }

        private void Update()
        {
            if (HasDropped)
                return;

            if (stopIfItemAlreadyCollected && _collectibleManager != null && _collectibleManager.IsCollected(itemId))
            {
                HasDropped = true;
                if (promptObject != null) promptObject.SetActive(false);
                return;
            }

            if (_player == null)
            {
                _player = FindObjectOfType<Player>();
                if (_player == null) return;
            }

            Vector3 diff = _player.transform.position - transform.position;
            float sqrDist = diff.x * diff.x + diff.z * diff.z;
            bool inRangeNow = sqrDist <= detectRadius * detectRadius && Mathf.Abs(diff.y) <= 4.0f;

            if (inRangeNow != _isPlayerInRange)
            {
                _isPlayerInRange = inRangeNow;
                if (promptObject != null)
                    promptObject.SetActive(_isPlayerInRange && triggerMode == DropTriggerMode.PressKeyInRange);

                if (_isPlayerInRange && triggerMode == DropTriggerMode.AutoOnTriggerEnter)
                {
                    TriggerDrop();
                    return;
                }
            }

            if (_isPlayerInRange && triggerMode == DropTriggerMode.PressKeyInRange && Input.GetKeyDown(dropKey))
            {
                TriggerDrop();
            }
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

            Vector3 targetPickupScale = ResolveDropScale();

            // 1. 源景物弹性抖动反馈（摇树/敲矿手感）
            Transform shakeTarget = visualRoot != null ? visualRoot.transform : transform;
            if (_sourcePunchTween.isAlive) _sourcePunchTween.Stop();
            _sourcePunchTween = Tween.PunchScale(shakeTarget, Vector3.one * 0.16f, 0.28f, frequency: 8);

            // 2. 计算落点（朝向玩家前方落，避免掉到树后面或悬崖外，并射线贴合地面）
            Vector3 startPos = transform.position + spawnStartOffset;
            Vector3 dir = _player != null
                ? (_player.transform.position - transform.position)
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

            // 4. PrimeTween 非线性抛物线弹落动画：水平缓出 + 垂直抛高弹跳落地 + 缩放弹性弹出到配置大小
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

            _dropSequence.Group(Tween.Scale(dropGo.transform, Vector3.zero, targetPickupScale, dropDuration * 0.5f, Ease.OutBack));

            _dropSequence.ChainCallback(() =>
            {
                if (pickup != null)
                    pickup.EnablePickup();

                if (hideVisualAfterDrop && visualRoot != null)
                    visualRoot.SetActive(false);
            });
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
            Gizmos.color = HasDropped ? Color.gray : new Color(1f, 0.7f, 0.1f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, detectRadius);
        }

        private void OnDestroy()
        {
            if (_dropSequence.isAlive) _dropSequence.Stop();
            if (_sourcePunchTween.isAlive) _sourcePunchTween.Stop();
        }
    }
}
