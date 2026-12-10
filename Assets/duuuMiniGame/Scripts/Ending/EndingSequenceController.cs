using DuuuMiniGame.CameraSystem;
using PrimeTween;
using UnityEngine;

namespace DuuuMiniGame.Ending
{
    /// <summary>
    /// 结局流程总控：
    /// 锁定玩家输入 -> 摄像机平滑切换跟随 UFO -> 播放 UFO 点火/悬浮/加速缩小飞离/星星闪光 -> 闪光完成后黑屏结束
    /// </summary>
    public class EndingSequenceController : MonoBehaviour
    {
        [Header("核心引用")]
        public UfoTakeoffAnimator ufoAnimator;
        public DontStarveCameraController cameraController;
        public EndingFadeView endingFadeView;
        public Player player;

        [Header("UFO 镜头跟随参数")]
        public Vector3 ufoCameraOffset = new Vector3(0f, 2.5f, 0f);
        public float cameraFocusSmoothTime = 0.45f;
        public float cameraDistanceForUfo = 16f;
        public float cameraPitchForUfo = 16f;
        [Tooltip("镜头先切向 UFO 稳定片刻后再开始点火起飞（秒）")]
        [Min(0f)] public float delayBeforeTakeoff = 0.7f;

        [Header("黑屏淡入时机")]
        [Tooltip("星星闪光结束后延迟多少秒开始黑屏淡入（默认 0.15s 衔接最自然）")]
        [Min(0f)] public float fadeDelayAfterStarFlash = 0.15f;

        private Sequence _endingSequence;
        private Sequence _fadeDelaySequence;
        private bool _hasStarted;

        public void PlayEndingSequence()
        {
            if (_hasStarted)
                return;

            _hasStarted = true;

            if (player == null) player = FindObjectOfType<Player>();
            if (cameraController == null) cameraController = FindObjectOfType<DontStarveCameraController>();
            if (ufoAnimator == null) ufoAnimator = FindObjectOfType<UfoTakeoffAnimator>();
            if (endingFadeView == null) endingFadeView = FindObjectOfType<EndingFadeView>(includeInactive: true);

            if (player != null)
                player.SetInputEnabled(false);

            // 1. 将摄像机平滑切换到跟踪 UFO（开启 LookAt 仰望追踪）
            if (cameraController != null && ufoAnimator != null)
            {
                cameraController.FocusOnTarget(
                    ufoAnimator.transform,
                    ufoCameraOffset,
                    cameraFocusSmoothTime,
                    newPitchAngle: cameraPitchForUfo,
                    newDistance: cameraDistanceForUfo,
                    lookAtTarget: true);
            }

            _endingSequence = Sequence.Create();
            if (delayBeforeTakeoff > 0.01f)
                _endingSequence.ChainDelay(delayBeforeTakeoff);

            // 2. 启动 UFO 点火 -> 悬浮 -> 缩小飞走 -> 天空星星闪光 -> 黑屏结束
            _endingSequence.ChainCallback(() =>
            {
                if (ufoAnimator != null)
                {
                    ufoAnimator.PlayTakeoff(
                        onStarFlashStarted: null,
                        onCompleted: TriggerFadeToBlack);
                }
                else
                {
                    TriggerFadeToBlack();
                }
            });
        }

        private void TriggerFadeToBlack()
        {
            if (endingFadeView == null)
                return;

            if (_fadeDelaySequence.isAlive)
                _fadeDelaySequence.Stop();

            if (fadeDelayAfterStarFlash > 0.01f)
            {
                _fadeDelaySequence = Sequence.Create()
                    .ChainDelay(fadeDelayAfterStarFlash)
                    .ChainCallback(() =>
                    {
                        if (endingFadeView != null)
                            endingFadeView.FadeToBlack();
                    });
            }
            else
            {
                endingFadeView.FadeToBlack();
            }
        }

        private void OnDestroy()
        {
            if (_endingSequence.isAlive)
                _endingSequence.Stop();
            if (_fadeDelaySequence.isAlive)
                _fadeDelaySequence.Stop();
        }

        public void QuitGame()
        {
            Application.Quit();
        }
    }
}
