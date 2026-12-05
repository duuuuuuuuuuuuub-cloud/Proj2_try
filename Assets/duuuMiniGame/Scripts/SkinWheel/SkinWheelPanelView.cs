using System;
using System.Collections.Generic;
using PrimeTween;
using UnityEngine;
using UnityEngine.UI;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// 12 皮肤轮盘 UI 面板视图（纯表现层，通过事件与 SkinWheelController 通信，全部动画由 PrimeTween 非线性驱动）
    /// </summary>
    public class SkinWheelPanelView : MonoBehaviour
    {
        [Header("核心容器")]
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform wheelRoot;
        [SerializeField] private RectTransform centerDropsContainer;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button closeButton;

        [Header("12 个时钟槽位（按顺时针顺序：索引 0 为 12 点方向）")]
        [SerializeField] private List<SkinWheelSlotView> slotViews = new List<SkinWheelSlotView>();

        [Header("中心掉落物图标尺寸")]
        public Vector2 dropIconSize = new Vector2(56f, 56f);

        [Header("PrimeTween 开关动画")]
        public float openDuration = 0.32f;
        public float closeDuration = 0.2f;

        public bool IsOpen { get; private set; }

        public event Action<int> OnSlotClicked;
        public event Action OnConfirmClicked;
        public event Action OnCloseClicked;

        private readonly List<Image> _dropIconPool = new List<Image>();
        private Sequence _panelSequence;
        private Sequence _dropsSequence;

        private void Awake()
        {
            if (confirmButton != null)
            {
                confirmButton.onClick.RemoveAllListeners();
                confirmButton.onClick.AddListener(() => OnConfirmClicked?.Invoke());
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(() => OnCloseClicked?.Invoke());
            }

            gameObject.SetActive(false);
        }

        public void InitializeSlots(SkinWheelConfig config)
        {
            if (config == null)
                return;

            for (int i = 0; i < slotViews.Count; i++)
            {
                var view = slotViews[i];
                if (view == null) continue;

                var slotCfg = config.GetSlot(i);
                view.Bind(i, slotCfg != null ? slotCfg.avatarIcon : null);
                view.OnSlotClicked -= HandleSlotClicked;
                view.OnSlotClicked += HandleSlotClicked;
            }
        }

        public void Show(bool animate = true)
        {
            StopPanelSequence();
            IsOpen = true;
            gameObject.SetActive(true);

            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = true;
                canvasGroup.interactable = true;
            }

            if (!animate)
            {
                if (canvasGroup != null) canvasGroup.alpha = 1f;
                if (wheelRoot != null) wheelRoot.localScale = Vector3.one;
                return;
            }

            if (canvasGroup != null) canvasGroup.alpha = 0f;
            if (wheelRoot != null) wheelRoot.localScale = Vector3.one * 0.72f;

            _panelSequence = Sequence.Create();
            if (canvasGroup != null)
                _panelSequence.Group(Tween.Alpha(canvasGroup, 0f, 1f, openDuration * 0.75f, Ease.OutQuad));
            if (wheelRoot != null)
                _panelSequence.Group(Tween.Scale(wheelRoot, Vector3.one * 0.72f, Vector3.one, openDuration, Ease.OutBack));
        }

        public void Hide(Action onHidden = null, bool animate = true)
        {
            StopPanelSequence();
            IsOpen = false;

            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = false;
                canvasGroup.interactable = false;
            }

            if (!animate || !gameObject.activeInHierarchy)
            {
                gameObject.SetActive(false);
                onHidden?.Invoke();
                return;
            }

            _panelSequence = Sequence.Create();
            if (canvasGroup != null && Mathf.Abs(canvasGroup.alpha) > 0.001f)
                _panelSequence.Group(Tween.Alpha(canvasGroup, canvasGroup.alpha, 0f, closeDuration, Ease.InQuad));
            Vector3 closeScale = Vector3.one * 0.78f;
            if (wheelRoot != null && (wheelRoot.localScale - closeScale).sqrMagnitude > 0.00001f)
                _panelSequence.Group(Tween.Scale(wheelRoot, wheelRoot.localScale, closeScale, closeDuration, Ease.InBack));

            _panelSequence.ChainCallback(() =>
            {
                gameObject.SetActive(false);
                onHidden?.Invoke();
            });
        }

        public void RefreshStates(SkinWheelRules rules, SkinWheelConfig config, bool animate = true)
        {
            if (rules == null || config == null)
                return;

            for (int i = 0; i < slotViews.Count; i++)
            {
                var view = slotViews[i];
                if (view == null) continue;

                SlotVisualState state;
                if (i == rules.PendingSlotIndex)
                    state = SlotVisualState.Selected;
                else if (rules.CanSelect(i))
                    state = SlotVisualState.Selectable;
                else
                    state = SlotVisualState.Locked;

                view.SetVisualState(state, animate);
            }

            if (confirmButton != null)
            {
                confirmButton.interactable = rules.HasPendingChange;
            }

            var previewSlot = config.GetSlot(rules.PendingSlotIndex);
            RefreshCenterDropIcons(previewSlot != null ? previewSlot.islandDropIcons : null, animate);
        }

        public void PlayInvalidClickFeedback(int slotIndex)
        {
            if (slotIndex >= 0 && slotIndex < slotViews.Count && slotViews[slotIndex] != null)
            {
                slotViews[slotIndex].PlayInvalidClickShake();
            }
        }

        private void RefreshCenterDropIcons(Sprite[] dropSprites, bool animate)
        {
            if (centerDropsContainer == null)
                return;

            if (_dropsSequence.isAlive)
                _dropsSequence.Stop();

            int count = dropSprites != null ? dropSprites.Length : 0;

            while (_dropIconPool.Count < count)
            {
                GameObject go = new GameObject($"DropIcon_{_dropIconPool.Count}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(centerDropsContainer, false);
                var rt = go.GetComponent<RectTransform>();
                rt.sizeDelta = dropIconSize;
                var img = go.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                _dropIconPool.Add(img);
            }

            _dropsSequence = Sequence.Create();

            for (int i = 0; i < _dropIconPool.Count; i++)
            {
                Image img = _dropIconPool[i];
                bool active = i < count && dropSprites[i] != null;
                img.gameObject.SetActive(active);

                if (!active) continue;

                img.sprite = dropSprites[i];
                if (animate && gameObject.activeInHierarchy)
                {
                    img.transform.localScale = Vector3.zero;
                    float delay = i * 0.05f;
                    _dropsSequence.Group(
                        Sequence.Create()
                            .ChainDelay(delay)
                            .Chain(Tween.Scale(img.transform, Vector3.zero, Vector3.one, 0.25f, Ease.OutBack)));
                }
                else
                {
                    img.transform.localScale = Vector3.one;
                }
            }
        }

        private void HandleSlotClicked(int index)
        {
            OnSlotClicked?.Invoke(index);
        }

        private void StopPanelSequence()
        {
            if (_panelSequence.isAlive) _panelSequence.Stop();
            if (_dropsSequence.isAlive) _dropsSequence.Stop();
        }

        private void OnDestroy()
        {
            StopPanelSequence();
        }
    }
}
