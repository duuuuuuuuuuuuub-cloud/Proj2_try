using System;
using PrimeTween;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DuuuMiniGame.SkinWheel
{
    public enum SlotVisualState
    {
        Locked,     // 不可选（逆时针或超出步数）
        Selectable, // 顺时针合法候选
        Selected    // 当前选中（已确认或预选中）
    }

    /// <summary>
    /// 轮盘单个皮肤头像槽位视图（仅负责单个槽位显示与 PrimeTween 交互反馈）
    /// </summary>
    public class SkinWheelSlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private Image avatarImage;
        [SerializeField] private Image selectionRingImage;

        [Header("视觉配色")]
        public Color selectedColor = Color.white;
        public Color selectableColor = new Color(0.92f, 0.92f, 0.92f, 1f);
        public Color lockedColor = new Color(0.45f, 0.45f, 0.45f, 0.45f);

        [Header("PrimeTween 动效参数")]
        public float selectedScale = 1.22f;
        public float hoverScale = 1.12f;
        public float normalScale = 1.0f;
        public float lockedScale = 0.92f;

        public int SlotIndex { get; private set; }
        public SlotVisualState CurrentState { get; private set; }

        public event Action<int> OnSlotClicked;

        private Tween _scaleTween;
        private Tween _shakeTween;
        private Vector3 _baseLocalPos;

        public void Bind(int slotIndex, Sprite avatarSprite)
        {
            SlotIndex = slotIndex;
            _baseLocalPos = transform.localPosition;

            if (avatarImage != null)
            {
                avatarImage.sprite = avatarSprite;
                avatarImage.preserveAspect = true;
            }

            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(HandleClick);
            }
        }

        public void SetVisualState(SlotVisualState state, bool animate = true)
        {
            CurrentState = state;

            if (selectionRingImage != null)
                selectionRingImage.gameObject.SetActive(state == SlotVisualState.Selected);

            if (avatarImage != null)
            {
                avatarImage.color = state switch
                {
                    SlotVisualState.Selected => selectedColor,
                    SlotVisualState.Selectable => selectableColor,
                    _ => lockedColor
                };
            }

            float targetScale = state switch
            {
                SlotVisualState.Selected => selectedScale,
                SlotVisualState.Selectable => normalScale,
                _ => lockedScale
            };

            AnimateScale(targetScale, animate);
        }

        public void PlayInvalidClickShake()
        {
            if (_shakeTween.isAlive)
                _shakeTween.Stop();

            transform.localPosition = _baseLocalPos;
            _shakeTween = Tween.ShakeLocalPosition(
                transform,
                strength: new Vector3(8f, 0f, 0f),
                duration: 0.22f,
                frequency: 18);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (CurrentState == SlotVisualState.Selectable)
            {
                AnimateScale(hoverScale, true);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (CurrentState == SlotVisualState.Selectable)
            {
                AnimateScale(normalScale, true);
            }
        }

        private void HandleClick()
        {
            OnSlotClicked?.Invoke(SlotIndex);
        }

        private void AnimateScale(float target, bool animate)
        {
            if (_scaleTween.isAlive)
                _scaleTween.Stop();

            Vector3 targetVec = Vector3.one * target;
            if (!animate || !gameObject.activeInHierarchy || (transform.localScale - targetVec).sqrMagnitude < 0.00001f)
            {
                transform.localScale = targetVec;
                return;
            }

            _scaleTween = Tween.Scale(transform, targetVec, 0.22f, Ease.OutBack);
        }

        private void OnDestroy()
        {
            if (_scaleTween.isAlive) _scaleTween.Stop();
            if (_shakeTween.isAlive) _shakeTween.Stop();
        }
    }
}
