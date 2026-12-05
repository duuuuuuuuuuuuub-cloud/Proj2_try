using System;
using UnityEngine;

namespace DuuuMiniGame.SkinWheel
{
    public enum InteractTriggerMode
    {
        PressKeyInRange,   // 靠近触发区后按交互键打开
        AutoOnTriggerEnter // 玩家碰到触发器立即打开
    }

    /// <summary>
    /// 岛上的皮肤轮盘交互点（仅负责触发事件，与 UI / 换肤 / 桥完全解耦）
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class SkinWheelInteractable : MonoBehaviour
    {
        [Header("触发设置")]
        public InteractTriggerMode triggerMode = InteractTriggerMode.PressKeyInRange;
        [Tooltip("靠近后按此键打开轮盘（默认 F 避免与 Q/E 旋转视角冲突，可自由修改）")]
        public KeyCode interactKey = KeyCode.F;

        [Header("可选：靠近时显示的提示物体（如头顶 [F] 提示 UI）")]
        public GameObject interactPromptObject;

        public bool IsPlayerInRange { get; private set; }
        public bool InteractionEnabled { get; set; } = true;

        public event Action OnInteractRequested;

        private void Start()
        {
            if (interactPromptObject != null)
                interactPromptObject.SetActive(false);
        }

        private void Update()
        {
            if (!InteractionEnabled || !IsPlayerInRange)
                return;

            if (triggerMode == InteractTriggerMode.PressKeyInRange && Input.GetKeyDown(interactKey))
            {
                RequestInteract();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsPlayer(other))
                return;

            IsPlayerInRange = true;
            UpdatePromptVisibility();

            if (InteractionEnabled && triggerMode == InteractTriggerMode.AutoOnTriggerEnter)
            {
                RequestInteract();
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (!IsPlayer(other))
                return;

            IsPlayerInRange = false;
            UpdatePromptVisibility();
        }

        public void SetPromptVisible(bool visible)
        {
            if (interactPromptObject != null)
                interactPromptObject.SetActive(visible);
        }

        private void UpdatePromptVisibility()
        {
            if (interactPromptObject != null)
            {
                bool show = IsPlayerInRange && InteractionEnabled && triggerMode == InteractTriggerMode.PressKeyInRange;
                interactPromptObject.SetActive(show);
            }
        }

        private void RequestInteract()
        {
            OnInteractRequested?.Invoke();
        }

        private static bool IsPlayer(Collider col)
        {
            return col.CompareTag("Player") || col.GetComponentInParent<Player>() != null;
        }
    }
}
