using System;
using PrimeTween;
using UnityEngine;

namespace DuuuMiniGame.Ending
{
    /// <summary>
    /// UFO 修复后的启动并飞走动画（全部基于 PrimeTween 非线性缓动）：
    /// 阶段 1：引擎启动高频震动蓄力 + 微微压扁蓄能
    /// 阶段 2：弹性离地悬浮 + 悬停稳态
    /// 阶段 3：指数级非线性加速冲向高空并逐渐远去缩小
    /// </summary>
    public class UfoTakeoffAnimator : MonoBehaviour
    {
        [Header("阶段 1：引擎点火蓄力")]
        [Min(0.2f)] public float ignitionDuration = 1.0f;
        public Vector3 ignitionShakeStrength = new Vector3(0.22f, 0.1f, 0.22f);

        [Header("阶段 2：离地悬浮")]
        [Min(0.2f)] public float hoverLiftHeight = 4.0f;
        [Min(0.2f)] public float hoverLiftDuration = 1.2f;
        [Min(0.1f)] public float hoverPauseDuration = 0.45f;

        [Header("阶段 3：高速飞离")]
        public Vector3 flyAwayOffset = new Vector3(14f, 65f, 18f);
        [Min(0.5f)] public float flyAwayDuration = 2.8f;
        [Range(0.05f, 1f)] public float flyAwayEndScaleMultiplier = 0.25f;

        private Sequence _takeoffSequence;

        public void PlayTakeoff(Action onFlyAwayStarted = null, Action onCompleted = null)
        {
            StopSequence();

            Vector3 origPos = transform.position;
            Vector3 origScale = transform.localScale;
            Vector3 squashScale = new Vector3(origScale.x * 1.08f, origScale.y * 0.9f, origScale.z * 1.08f);
            Vector3 hoverPos = origPos + Vector3.up * hoverLiftHeight;
            Vector3 finalPos = hoverPos + flyAwayOffset;
            Vector3 finalScale = origScale * flyAwayEndScaleMultiplier;

            _takeoffSequence = Sequence.Create();

            // 阶段 1：引擎预热震动 + 弹性蓄力压扁
            _takeoffSequence.Group(Tween.ShakeLocalPosition(
                transform,
                strength: ignitionShakeStrength,
                duration: ignitionDuration,
                frequency: 26));
            _takeoffSequence.Group(Tween.Scale(
                transform,
                origScale,
                squashScale,
                ignitionDuration,
                Ease.InOutQuad));

            // 阶段 2：离地悬浮起升 + 恢复舒展体型
            Sequence liftSeq = Sequence.Create();
            liftSeq.Group(Tween.Position(transform, origPos, hoverPos, hoverLiftDuration, Ease.OutBack));
            liftSeq.Group(Tween.Scale(transform, squashScale, origScale * 1.04f, hoverLiftDuration * 0.65f, Ease.OutBack));
            _takeoffSequence.Chain(liftSeq);

            // 短暂空中蓄势悬停（带微幅抖动准备跃迁）
            if (hoverPauseDuration > 0.05f)
            {
                _takeoffSequence.Chain(Tween.ShakeLocalPosition(
                    transform,
                    strength: ignitionShakeStrength * 0.65f,
                    duration: hoverPauseDuration,
                    frequency: 20));
            }

            // 阶段 3：通知外层准备黑屏淡出，并执行指数级非线性加速升空
            _takeoffSequence.ChainCallback(() => onFlyAwayStarted?.Invoke());

            Sequence flySeq = Sequence.Create();
            flySeq.Group(Tween.Position(transform, hoverPos, finalPos, flyAwayDuration, Ease.InExpo));
            flySeq.Group(Tween.Scale(transform, transform.localScale, finalScale, flyAwayDuration, Ease.InCubic));
            _takeoffSequence.Chain(flySeq);

            _takeoffSequence.ChainCallback(() => onCompleted?.Invoke());
        }

        private void StopSequence()
        {
            if (_takeoffSequence.isAlive)
                _takeoffSequence.Stop();
        }

        private void OnDestroy()
        {
            StopSequence();
        }
    }
}
