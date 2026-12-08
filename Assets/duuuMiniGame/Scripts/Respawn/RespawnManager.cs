using System;
using System.Collections;
using System.Collections.Generic;
using DuuuMiniGame.CameraSystem;
using PrimeTween;
using UnityEngine;

namespace DuuuMiniGame.Respawn
{
    /// <summary>
    /// 玩家跌落检测与 CheckPoint 重生管理器：
    /// - 监测 Player 掉出岛屿（Y < fallRespawnY）
    /// - 联动 DontStarveCameraController：玩家跌落低于 cameraStopFollowY 时停止镜头追踪，重生后恢复
    /// - 重生时将玩家瞬移回当前激活的 CheckPoint，清零速度并播放 PrimeTween 弹性登场动效
    /// </summary>
    public class RespawnManager : MonoBehaviour
    {
        [Header("核心引用")]
        public Player player;
        public DontStarveCameraController cameraController;
        public CheckPoint defaultCheckPoint;

        [Header("跌落与镜头高度阈值")]
        [Tooltip("玩家离地且 Y 坐标低于此值时，镜头停止继续向下追踪")]
        public float cameraStopFollowY = -7f;

        [Tooltip("玩家 Y 坐标低于此值时，触发 CheckPoint 重生")]
        public float fallRespawnY = -14f;

        [Header("重生表现")]
        [Min(0f)] public float respawnDelay = 0.25f;
        [Tooltip("重生时镜头是否瞬间切回重生点（false 则平滑飞回）")]
        public bool snapCameraOnRespawn = false;
        public bool playRespawnScaleTween = true;

        public CheckPoint CurrentCheckPoint { get; private set; }
        public bool IsRespawning { get; private set; }

        public event Action<CheckPoint> OnCheckPointChanged;
        public event Action<CheckPoint> OnPlayerRespawned;

        private readonly List<CheckPoint> _allCheckPoints = new List<CheckPoint>();
        private Vector3 _fallbackSpawnPosition;
        private Vector3 _playerOriginalScale = Vector3.one;
        private Tween _respawnScaleTween;

        private void Start()
        {
            if (player == null)
                player = FindObjectOfType<Player>();
            if (cameraController == null)
                cameraController = FindObjectOfType<DontStarveCameraController>();

            if (player != null)
            {
                _fallbackSpawnPosition = player.transform.position;
                _playerOriginalScale = player.transform.localScale;
            }

            if (cameraController != null)
            {
                cameraController.stopFollowBelowMinY = true;
                cameraController.minFollowY = cameraStopFollowY;
            }

            RegisterSceneCheckPoints();
        }

        private void Update()
        {
            if (player == null || IsRespawning)
                return;

            float playerY = player.transform.position.y;

            // 同步镜头防跌落追踪状态：仅在玩家已离地且跌破阈值时暂停镜头，站在低海拔岛屿地面上永不误停
            if (cameraController != null)
            {
                bool shouldPauseCamera = !player.IsGrounded && playerY < cameraStopFollowY;
                if (shouldPauseCamera && !cameraController.FollowPaused)
                {
                    cameraController.SetFollowPaused(true);
                }
                else if (!shouldPauseCamera && cameraController.FollowPaused)
                {
                    cameraController.SetFollowPaused(false);
                }
            }

            if (playerY < fallRespawnY)
            {
                StartCoroutine(RespawnRoutine());
            }
        }

        public void SetCurrentCheckPoint(CheckPoint cp)
        {
            if (cp == null || cp == CurrentCheckPoint)
                return;

            if (CurrentCheckPoint != null)
                CurrentCheckPoint.SetActiveVisualState(false);

            CurrentCheckPoint = cp;
            CurrentCheckPoint.SetActiveVisualState(true);
            OnCheckPointChanged?.Invoke(cp);
        }

        private IEnumerator RespawnRoutine()
        {
            IsRespawning = true;
            player.SetInputEnabled(false);

            if (cameraController != null)
                cameraController.SetFollowPaused(true);

            if (respawnDelay > 0f)
                yield return new WaitForSeconds(respawnDelay);

            Vector3 targetSpawnPos = CurrentCheckPoint != null
                ? CurrentCheckPoint.SpawnPosition
                : _fallbackSpawnPosition;

            player.TeleportTo(targetSpawnPos);

            if (cameraController != null)
                cameraController.SetFollowPaused(false, snapToTargetWhenResumed: snapCameraOnRespawn);

            if (playRespawnScaleTween)
            {
                if (_respawnScaleTween.isAlive)
                    _respawnScaleTween.Stop();

                Vector3 startScale = _playerOriginalScale * 0.25f;
                player.transform.localScale = startScale;
                _respawnScaleTween = Tween.Scale(player.transform, startScale, _playerOriginalScale, 0.28f, Ease.OutBack);
            }

            player.SetInputEnabled(true);
            IsRespawning = false;
            OnPlayerRespawned?.Invoke(CurrentCheckPoint);
        }

        private void RegisterSceneCheckPoints()
        {
            _allCheckPoints.Clear();
            var found = FindObjectsOfType<CheckPoint>(includeInactive: true);

            foreach (var cp in found)
            {
                if (cp == null) continue;
                _allCheckPoints.Add(cp);
                cp.OnPlayerReached -= HandleCheckPointReached;
                cp.OnPlayerReached += HandleCheckPointReached;
                cp.SetActiveVisualState(false);

                if (defaultCheckPoint == null && cp.isDefaultSpawn)
                    defaultCheckPoint = cp;
            }

            if (defaultCheckPoint != null)
                SetCurrentCheckPoint(defaultCheckPoint);
        }

        private void HandleCheckPointReached(CheckPoint cp)
        {
            SetCurrentCheckPoint(cp);
        }

        private void OnDestroy()
        {
            if (_respawnScaleTween.isAlive)
                _respawnScaleTween.Stop();

            foreach (var cp in _allCheckPoints)
            {
                if (cp != null)
                    cp.OnPlayerReached -= HandleCheckPointReached;
            }
        }
    }
}
