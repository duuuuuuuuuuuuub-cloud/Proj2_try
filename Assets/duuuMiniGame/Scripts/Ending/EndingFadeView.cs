using System;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DuuuMiniGame.Ending
{
    /// <summary>
    /// 结局全屏黑屏遮罩（PrimeTween 非线性淡入结束画面）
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

            gameObject.SetActive(true);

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
                _fadeSequence.Chain(Tween.Alpha(fadeCanvasGroup, 0f, 1f, fadeToBlackDuration, Ease.InOutQuad));
            }

            if (endTitleGroup != null && !string.IsNullOrEmpty(endingMessage))
            {
                _fadeSequence.Chain(Tween.Alpha(endTitleGroup, 0f, 1f, titleFadeDuration, Ease.OutQuad));
            }

            _fadeSequence.ChainCallback(() => onCompleted?.Invoke());
        }

        private void OnDestroy()
        {
            if (_fadeSequence.isAlive)
                _fadeSequence.Stop();
        }
    }
}
