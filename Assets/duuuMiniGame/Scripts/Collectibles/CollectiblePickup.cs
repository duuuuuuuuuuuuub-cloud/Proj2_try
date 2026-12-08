using System;
using PrimeTween;
using UnityEngine;

namespace DuuuMiniGame.Collectibles
{
    /// <summary>
    /// 掉落在地面上的可拾取收集物：
    /// - 落地后使用 PrimeTween 非线性上下浮动呼吸
    /// - Player 靠近触发器后，非线性吸附飞向玩家并缩小消失，同时通知 CollectibleManager 记录收集进度
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public class CollectiblePickup : MonoBehaviour
    {
        [Header("拾取设置")]
        public string itemId;
        public float bobAmplitude = 0.14f;
        public float bobDuration = 0.9f;
        public float absorbDuration = 0.32f;

        private bool _canPickup;
        private bool _isPickedUp;
        private CollectibleManager _manager;
        private Tween _bobTween;
        private Sequence _absorbSequence;

        public void Initialize(string id, CollectibleManager manager)
        {
            itemId = id;
            _manager = manager;
            _canPickup = false;
            _isPickedUp = false;

            var col = GetComponent<SphereCollider>();
            col.isTrigger = true;
            col.enabled = false;
        }

        /// <summary>
        /// 掉落抛物线落地后由 IslandDropSource 调用：开启拾取碰撞并启动上下浮动动画
        /// </summary>
        public void EnablePickup()
        {
            if (_isPickedUp)
                return;

            _canPickup = true;
            var col = GetComponent<SphereCollider>();
            if (col != null)
                col.enabled = true;

            StartBobbing();
        }

        private void StartBobbing()
        {
            StopBobbing();
            float baseY = transform.position.y;
            _bobTween = Tween.PositionY(
                transform,
                startValue: baseY,
                endValue: baseY + bobAmplitude,
                duration: bobDuration,
                ease: Ease.InOutSine,
                cycles: -1,
                cycleMode: CycleMode.Yoyo);
        }

        private void OnTriggerEnter(Collider other)
        {
            TryPickupFromCollider(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryPickupFromCollider(other);
        }

        private void TryPickupFromCollider(Collider other)
        {
            if (!_canPickup || _isPickedUp)
                return;

            Player player = other.GetComponentInParent<Player>();
            if (player == null && !other.CompareTag("Player"))
                return;

            Transform targetTransform = player != null ? player.transform : other.transform;
            BeginAbsorbToPlayer(targetTransform);
        }

        private void BeginAbsorbToPlayer(Transform playerTransform)
        {
            _isPickedUp = true;
            _canPickup = false;
            StopBobbing();

            var col = GetComponent<SphereCollider>();
            if (col != null)
                col.enabled = false;

            Vector3 startPos = transform.position;
            Vector3 startScale = transform.localScale;

            _absorbSequence = Sequence.Create();
            _absorbSequence.Group(Tween.Custom(
                0f,
                1f,
                Mathf.Max(0.05f, absorbDuration),
                onValueChange: t =>
                {
                    if (transform == null) return;
                    Vector3 targetPos = playerTransform != null
                        ? playerTransform.position + Vector3.up * 0.9f
                        : startPos + Vector3.up * 1.2f;
                    // 非线性抛物线弧度吸入玩家胸口
                    Vector3 pos = Vector3.LerpUnclamped(startPos, targetPos, t);
                    pos.y += Mathf.Sin(t * Mathf.PI) * 0.45f;
                    transform.position = pos;
                },
                ease: Ease.InBack));

            _absorbSequence.Group(Tween.Scale(
                transform,
                startScale,
                Vector3.zero,
                Mathf.Max(0.05f, absorbDuration),
                Ease.InBack));

            _absorbSequence.ChainCallback(() =>
            {
                if (_manager == null)
                    _manager = FindObjectOfType<CollectibleManager>();

                if (_manager != null)
                    _manager.MarkCollected(itemId);

                Destroy(gameObject);
            });
        }

        private void StopBobbing()
        {
            if (_bobTween.isAlive)
                _bobTween.Stop();
        }

        private void OnDestroy()
        {
            StopBobbing();
            if (_absorbSequence.isAlive)
                _absorbSequence.Stop();
        }
    }
}
