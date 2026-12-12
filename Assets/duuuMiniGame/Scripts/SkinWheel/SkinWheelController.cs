using DuuuMiniGame.CameraSystem;
using DuuuMiniGame.Collectibles;
using DuuuMiniGame.Ending;
using UnityEngine;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// 皮肤轮盘系统协调器：
    /// - 普通阶段：串联 交互触发 -> 锁定控制 -> 顺时针选皮肤 -> 确认后换肤与桥展开 -> 恢复控制
    /// - 集齐 8 件收集物后：确认按钮变为 Repair -> 点击播放左侧物品飞向中心融合动画 -> 关闭面板 -> 启动 UFO 飞走与黑屏结局
    /// </summary>
    public class SkinWheelController : MonoBehaviour
    {
        [Header("数据与核心引用")]
        public SkinWheelConfig wheelConfig;
        public SkinWheelPanelView panelView;
        public SkinWheelInteractable interactable;
        public BridgeManager bridgeManager;
        public CollectibleManager collectibleManager;
        public EndingSequenceController endingSequenceController;
        public Player player;
        public DontStarveCameraController cameraController;
        public GameObject SkinWheel;
        public GameObject StartPanel;

        [Header("通用设置")]
        public KeyCode closeKey = KeyCode.Escape;
        public bool unlockCursorWhenOpen = true;

        private SkinWheelRules _rules;
        private bool _repairTriggered;

        private bool IsRepairReady =>
            !_repairTriggered && collectibleManager != null && collectibleManager.IsAllCollected;

        private void Start()
        {
            SkinWheel.SetActive(true);
            StartPanel.SetActive(true);

            if (player == null) player = FindObjectOfType<Player>();
            if (cameraController == null) cameraController = FindObjectOfType<DontStarveCameraController>();
            if (bridgeManager == null) bridgeManager = FindObjectOfType<BridgeManager>();
            if (collectibleManager == null) collectibleManager = FindObjectOfType<CollectibleManager>();
            if (endingSequenceController == null) endingSequenceController = FindObjectOfType<EndingSequenceController>();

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
                panelView.InitializeSlots(wheelConfig, collectibleManager);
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
            if (panelView != null && panelView.IsOpen && !panelView.IsPlayingRepairFusion &&
                (Input.GetKeyDown(closeKey) || Input.GetKeyDown(KeyCode.Tab)))
            {
                HandleCloseClicked();
            }
        }

        public void OpenWheel()
        {
            if (panelView == null || _rules == null || panelView.IsOpen || _repairTriggered)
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
            panelView.RefreshStates(_rules, wheelConfig, isRepairMode: IsRepairReady, animate: false);
        }

        private void HandleSlotClicked(int slotIndex)
        {
            if (_rules == null || panelView == null || panelView.IsPlayingRepairFusion)
                return;

            if (IsRepairReady)
            {
                panelView.PlayInvalidClickFeedback(slotIndex);
                return;
            }

            if (_rules.TrySelectPending(slotIndex))
            {
                panelView.RefreshStates(_rules, wheelConfig, isRepairMode: false, animate: true);
            }
            else
            {
                panelView.PlayInvalidClickFeedback(slotIndex);
            }
        }

        private void HandleConfirmClicked()
        {
            if (_rules == null || wheelConfig == null || panelView == null || panelView.IsPlayingRepairFusion)
                return;

            // 集齐 8 件收集物 -> 点击 Repair 触发融合修复 + UFO 飞走黑屏结局
            if (IsRepairReady)
            {
                _repairTriggered = true;
                panelView.PlayRepairFusion(() =>
                {
                    // 关闭轮盘但不恢复玩家控制，直接衔接 UFO 起飞结局过场
                    panelView.Hide(() =>
                    {
                        if (endingSequenceController != null)
                        {
                            endingSequenceController.PlayEndingSequence();
                        }
                        else
                        {
                            Debug.LogWarning("[SkinWheelController] 未找到 EndingSequenceController，无法播放 UFO 结局动画。");
                        }
                    }, animate: true);
                });
                return;
            }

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
            if (panelView != null && panelView.IsPlayingRepairFusion)
                return;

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
