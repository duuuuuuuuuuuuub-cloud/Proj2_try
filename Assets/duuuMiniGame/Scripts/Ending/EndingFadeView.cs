using System;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DuuuMiniGame.Ending
{
    /// <summary>
    /// 结局全屏黑屏遮罩（PrimeTween 非线性淡入结束画面，零未激活目标警告）
    /// </summary>
    public class EndingFadeView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup fadeCanvasGroup;
        [SerializeField] private CanvasGroup endTitleGroup;
        [SerializeField] private Text endLegacyText;
        [SerializeField] private TMP_Text endTmpText;

        [Header("淡入参数")]
        public string endingMessage = "THE END";
        [Min(0.2f)] public float fadeToBlackDuration = 1.6f;
        [Min(0.1f)] public float titleFadeDuration = 1.0f;

        private Sequence _fadeSequence;

        private void Awake()
        {
            if (fadeCanvasGroup != null)
            {
                fadeCanvasGroup.alpha = 0f;
                fadeCanvasGroup.blocksRaycasts = false;
                fadeCanvasGroup.interactable = false;
            }

            if (endTitleGroup != null)
                endTitleGroup.alpha = 0f;

            gameObject.SetActive(false);
        }

        public void FadeToBlack(Action onCompleted = null)
        {
            if (_fadeSequence.isAlive)
                _fadeSequence.Stop();

            // 确保位于激活的 Canvas 顶层，避免父节点未激活导致遮罩不显示或 PrimeTween 警告
            EnsureActiveUnderCanvas();

            gameObject.SetActive(true);
            if (fadeCanvasGroup != null)
                fadeCanvasGroup.gameObject.SetActive(true);
            if (endTitleGroup != null)
                endTitleGroup.gameObject.SetActive(true);

            if (!string.IsNullOrEmpty(endingMessage))
            {
                if (endLegacyText != null) endLegacyText.text = endingMessage;
                if (endTmpText != null) endTmpText.text = endingMessage;
            }

            if (fadeCanvasGroup != null)
            {
                fadeCanvasGroup.alpha = 0f;
                fadeCanvasGroup.blocksRaycasts = true;
            }

            if (endTitleGroup != null)
                endTitleGroup.alpha = 0f;

            _fadeSequence = Sequence.Create();
            if (fadeCanvasGroup != null)
            {
                _fadeSequence.Chain(Tween.Custom(
                    0f,
                    1f,
                    Mathf.Max(0.1f, fadeToBlackDuration),
                    onValueChange: a =>
                    {
                        if (fadeCanvasGroup != null)
                            fadeCanvasGroup.alpha = a;
                    },
                    ease: Ease.InOutQuad));
            }

            if (endTitleGroup != null && !string.IsNullOrEmpty(endingMessage))
            {
                _fadeSequence.Chain(Tween.Custom(
                    0f,
                    1f,
                    Mathf.Max(0.1f, titleFadeDuration),
                    onValueChange: a =>
                    {
                        if (endTitleGroup != null)
                            endTitleGroup.alpha = a;
                    },
                    ease: Ease.OutQuad));
            }

            _fadeSequence.ChainCallback(() => onCompleted?.Invoke());
        }

        private void EnsureActiveUnderCanvas()
        {
            if (transform.parent != null && !transform.parent.gameObject.activeInHierarchy)
            {
                Canvas rootCanvas = GetComponentInParent<Canvas>(true);
                if (rootCanvas != null && rootCanvas.gameObject.activeInHierarchy)
                {
                    transform.SetParent(rootCanvas.transform, false);
                }
            }

            transform.SetAsLastSibling();
        }

        private void OnDestroy()
        {
            if (_fadeSequence.isAlive)
                _fadeSequence.Stop();
        }
    }
}
