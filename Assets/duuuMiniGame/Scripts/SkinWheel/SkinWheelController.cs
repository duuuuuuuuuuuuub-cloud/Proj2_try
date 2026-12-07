using DuuuMiniGame.CameraSystem;
using UnityEngine;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// 皮肤轮盘系统协调器：
    /// 仅负责串联 交互触发 -> 锁定玩家/摄像机 -> 顺时针规则校验 -> UI 预览 -> 确认后换肤与桥展开 -> 恢复控制
    /// </summary>
    public class SkinWheelController : MonoBehaviour
    {
        [Header("数据与核心引用")]
        public GameObject SkinWheelPanel;
        public SkinWheelConfig wheelConfig;
        public SkinWheelPanelView panelView;
        public SkinWheelInteractable interactable;
        public BridgeManager bridgeManager;
        public Player player;
        public DontStarveCameraController cameraController;

        [Header("通用设置")]
        public KeyCode closeKey = KeyCode.Escape;
        public bool unlockCursorWhenOpen = true;

        private SkinWheelRules _rules;

        private void Start()
        {
            SkinWheelPanel.SetActive(true);
            if (player == null) player = FindObjectOfType<Player>();
            if (cameraController == null) cameraController = FindObjectOfType<DontStarveCameraController>();
            if (bridgeManager == null) bridgeManager = FindObjectOfType<BridgeManager>();

            if (wheelConfig == null)
            {
                Debug.LogWarning("[SkinWheelController] 未配置 SkinWheelConfig。", this);
                return;
            }

            _rules = new SkinWheelRules(
                wheelConfig.SlotCount,
                wheelConfig.initialConfirmedSlotIndex,
                wheelConfig.maxClockwiseStep);

            if (panelView != null)
            {
                panelView.InitializeSlots(wheelConfig);
                panelView.OnSlotClicked += HandleSlotClicked;
                panelView.OnConfirmClicked += HandleConfirmClicked;
                panelView.OnCloseClicked += HandleCloseClicked;
            }

            if (interactable != null)
            {
                interactable.OnInteractRequested += OpenWheel;
            }

            // 应用开局默认皮肤（未选中任何轮盘槽位时用 defaultSkinId，否则用对应槽位皮肤）
            if (player != null)
            {
                if (_rules.ConfirmedSlotIndex < 0)
                {
                    if (!string.IsNullOrEmpty(wheelConfig.defaultSkinId))
                        player.SetSkin(wheelConfig.defaultSkinId);
                }
                else
                {
                    var initialSlot = wheelConfig.GetSlot(_rules.ConfirmedSlotIndex);
                    if (initialSlot != null && !string.IsNullOrEmpty(initialSlot.skinId))
                        player.SetSkin(initialSlot.skinId);
                }
            }
        }

        private void Update()
        {
            if (panelView != null && panelView.IsOpen && Input.GetKeyDown(closeKey))
            {
                HandleCloseClicked();
            }
        }

        public void OpenWheel()
        {
            if (panelView == null || _rules == null || panelView.IsOpen)
                return;

            SetGameplayControlsEnabled(false);

            if (interactable != null)
            {
                interactable.InteractionEnabled = false;
                interactable.SetPromptVisible(false);
            }

            if (unlockCursorWhenOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            _rules.CancelPending();
            panelView.Show(animate: true);
            panelView.RefreshStates(_rules, wheelConfig, animate: false);
        }

        private void HandleSlotClicked(int slotIndex)
        {
            if (_rules == null || panelView == null)
                return;

            if (_rules.TrySelectPending(slotIndex))
            {
                panelView.RefreshStates(_rules, wheelConfig, animate: true);
            }
            else
            {
                panelView.PlayInvalidClickFeedback(slotIndex);
            }
        }

        private void HandleConfirmClicked()
        {
            if (_rules == null || wheelConfig == null)
                return;

            if (!_rules.TryConfirm(out int confirmedIndex))
            {
                CloseWheel();
                return;
            }

            SkinWheelSlotConfig slot = wheelConfig.GetSlot(confirmedIndex);
            CloseWheel(() =>
            {
                if (slot == null)
                    return;

                // 1. 确认后才切换 Player 皮肤
                if (player != null && !string.IsNullOrEmpty(slot.skinId))
                {
                    player.SetSkin(slot.skinId);
                }

                // 2. 反向收回之前已展开的旧桥，并铺开新选皮肤对应的桥
                if (bridgeManager != null)
                {
                    if (!string.IsNullOrEmpty(slot.bridgeObjectName))
                        bridgeManager.RevealBridge(slot.bridgeObjectName);
                    else
                        bridgeManager.HideAllRevealedBridgesAnimated();
                }
            });
        }

        private void HandleCloseClicked()
        {
            _rules?.CancelPending();
            CloseWheel();
        }

        private void CloseWheel(System.Action onClosed = null)
        {
            if (panelView == null)
                return;

            panelView.Hide(() =>
            {
                SetGameplayControlsEnabled(true);
                if (interactable != null)
                {
                    interactable.InteractionEnabled = true;
                    interactable.SetPromptVisible(interactable.IsPlayerInRange);
                }
                onClosed?.Invoke();
            }, animate: true);
        }

        private void SetGameplayControlsEnabled(bool enabled)
        {
            if (player != null)
                player.SetInputEnabled(enabled);

            if (cameraController != null)
                cameraController.InputEnabled = enabled;
        }

        private void OnDestroy()
        {
            if (panelView != null)
            {
                panelView.OnSlotClicked -= HandleSlotClicked;
                panelView.OnConfirmClicked -= HandleConfirmClicked;
                panelView.OnCloseClicked -= HandleCloseClicked;
            }

            if (interactable != null)
            {
                interactable.OnInteractRequested -= OpenWheel;
            }
        }
    }
}
