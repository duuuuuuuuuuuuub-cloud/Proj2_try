using System;
using UnityEngine;

namespace DuuuMiniGame.Respawn
{
    /// <summary>
    /// 岛屿重生点（CheckPoint）：
    /// 玩家进入触发器区域后自动激活为当前重生点；Scene 视图中自带清晰的 Gizmos 标记。
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class CheckPoint : MonoBehaviour
    {
        [Header("重生点信息")]
        public string checkpointId;
        public bool isDefaultSpawn;

        [Tooltip("重生时相对本物体位置的微调偏移（稍微抬高可避免贴地卡住）")]
        public Vector3 spawnOffset = new Vector3(0f, 0.25f, 0f);

        public bool IsCurrentActive { get; private set; }
        public Vector3 SpawnPosition => transform.position + spawnOffset;

        public event Action<CheckPoint> OnPlayerReached;

        private void Reset()
        {
            var col = GetComponent<Collider>();
            if (col != null)
                col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.CompareTag("Player") || other.GetComponentInParent<Player>() != null)
            {
                OnPlayerReached?.Invoke(this);
            }
        }

        public void SetActiveVisualState(bool isActive)
        {
            IsCurrentActive = isActive;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = IsCurrentActive ? Color.green : (isDefaultSpawn ? Color.cyan : new Color(1f, 0.85f, 0.2f, 0.9f));
            Vector3 spawnPos = SpawnPosition;
            Gizmos.DrawWireSphere(spawnPos, 0.45f);
            Gizmos.DrawLine(spawnPos, spawnPos + Vector3.up * 2.2f);
        }

        private void OnDrawGizmosSelected()
        {
            var box = GetComponent<BoxCollider>();
            if (box != null)
            {
                Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.35f);
                Gizmos.matrix = transform.localToWorldMatrix;
                Gizmos.DrawCube(box.center, box.size);
                Gizmos.DrawWireCube(box.center, box.size);
            }
        }
    }
}
