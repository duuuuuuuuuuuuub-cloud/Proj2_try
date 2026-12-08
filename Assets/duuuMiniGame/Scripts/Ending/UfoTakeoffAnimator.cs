using System;
using DuuuMiniGame.CameraSystem;
using PrimeTween;
using UnityEngine;

namespace DuuuMiniGame.Ending
{
    /// <summary>
    /// UFO 修复后的启动并飞走动画（全部基于 PrimeTween 非线性缓动）：
    /// 阶段 1：引擎点火原地蓄力震动 + 压扁蓄能
    /// 阶段 2：弹性离地悬浮 + 悬停微浮蓄势
    /// 阶段 3：指数级非线性加速冲向高空并持续缩小至消失
    /// 阶段 4：在天空消失点绽放璀璨四角星星闪光（叮！），完成后回调黑屏结束
    /// </summary>
    public class UfoTakeoffAnimator : MonoBehaviour
    {
        [Header("阶段 1：引擎点火蓄力")]
        [Min(0.2f)] public float ignitionDuration = 0.95f;
        public float ignitionShakeAmplitude = 0.22f;

        [Header("阶段 2：离地悬浮")]
        [Min(0.2f)] public float hoverLiftHeight = 4.0f;
        [Min(0.2f)] public float hoverLiftDuration = 1.0f;
        [Min(0.05f)] public float hoverPauseDuration = 0.35f;

        [Header("阶段 3：高速飞离并缩小至消失")]
        public Vector3 flyAwayOffset = new Vector3(14f, 55f, 18f);
        [Min(0.5f)] public float flyAwayDuration = 2.4f;
        [Range(0.005f, 0.15f)] public float flyAwayEndScaleMultiplier = 0.02f;

        [Header("阶段 4：消失点星星闪光特效")]
        public bool playStarFlash = true;
        public Color starFlashColor = new Color(1f, 0.98f, 0.82f, 1f);
        [Min(0.5f)] public float starPeakScale = 6.5f;
        [Min(0.1f)] public float starExpandDuration = 0.24f;
        [Min(0.1f)] public float starShrinkDuration = 0.42f;

        private Sequence _takeoffSequence;
        private Sequence _starFlashSequence;
        private GameObject _starFlashObj;
        private bool _isPlaying;

        public void PlayTakeoff(Action onStarFlashStarted = null, Action onCompleted = null)
        {
            if (_isPlaying)
                return;

            StopSequence();
            _isPlaying = true;

            Vector3 origPos = transform.position;
            Vector3 origScale = transform.localScale;
            Vector3 squashScale = new Vector3(origScale.x * 1.08f, origScale.y * 0.9f, origScale.z * 1.08f);
            Vector3 liftedScale = origScale * 1.04f;
            Vector3 hoverPos = origPos + Vector3.up * hoverLiftHeight;
            Vector3 finalPos = hoverPos + flyAwayOffset;
            Vector3 finalScale = origScale * flyAwayEndScaleMultiplier;

            _takeoffSequence = Sequence.Create();

            // 阶段 1：引擎点火原地渐强抖动 + 弹性压扁蓄力（使用 Custom 实时基于 origPos 偏移，绝不触发重播/瞬移）
            Sequence ignitionSeq = Sequence.Create();
            ignitionSeq.Group(Tween.Custom(
                0f,
                1f,
                ignitionDuration,
                onValueChange: t =>
                {
                    if (transform == null) return;
                    // 振幅随 t 逐渐增强再收束，模拟引擎启动轰鸣
                    float env = Mathf.Sin(t * Mathf.PI);
                    float amp = ignitionShakeAmplitude * (0.35f + 0.65f * env);
                    float ox = Mathf.Sin(t * 75f) * amp;
                    float oy = Mathf.Cos(t * 62f) * (amp * 0.4f);
                    float oz = Mathf.Sin(t * 83f + 1.3f) * amp;
                    transform.position = origPos + new Vector3(ox, oy, oz);
                },
                ease: Ease.Linear));

            ignitionSeq.Group(Tween.Scale(
                transform,
                origScale,
                squashScale,
                ignitionDuration,
                Ease.InOutQuad));

            _takeoffSequence.Chain(ignitionSeq);

            // 阶段 2：弹性离地悬浮 + 恢复舒展体型
            Sequence liftSeq = Sequence.Create();
            liftSeq.Group(Tween.Position(transform, origPos, hoverPos, hoverLiftDuration, Ease.OutBack));
            liftSeq.Group(Tween.Scale(transform, squashScale, liftedScale, hoverLiftDuration * 0.65f, Ease.OutBack));
            _takeoffSequence.Chain(liftSeq);

            // 阶段 2.5：空中悬停微浮蓄势（严格基于 hoverPos 上下微浮，不会拉回地面）
            if (hoverPauseDuration > 0.05f)
            {
                _takeoffSequence.Chain(Tween.Custom(
                    0f,
                    1f,
                    hoverPauseDuration,
                    onValueChange: t =>
                    {
                        if (transform == null) return;
                        float floatY = Mathf.Sin(t * Mathf.PI) * 0.35f;
                        transform.position = hoverPos + Vector3.up * floatY;
                    },
                    ease: Ease.InOutSine));
            }

            // 阶段 3：指数级非线性加速飞离并逐渐缩小到几乎消失
            Sequence flySeq = Sequence.Create();
            flySeq.Group(Tween.Position(transform, hoverPos, finalPos, flyAwayDuration, Ease.InExpo));
            flySeq.Group(Tween.Scale(transform, liftedScale, finalScale, flyAwayDuration, Ease.InCubic));
            _takeoffSequence.Chain(flySeq);

            // 阶段 4：隐藏 UFO 并在天空消失终点绽放「叮！」星星闪光特效
            if (playStarFlash)
            {
                _takeoffSequence.ChainCallback(() =>
                {
                    HideUfoVisuals();
                    onStarFlashStarted?.Invoke();
                    SpawnStarFlashAt(finalPos, onCompleted);
                });
            }
            else
            {
                _takeoffSequence.ChainCallback(() =>
                {
                    HideUfoVisuals();
                    onStarFlashStarted?.Invoke();
                    onCompleted?.Invoke();
                });
            }
        }

        private void HideUfoVisuals()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                r.enabled = false;
        }

        private void SpawnStarFlashAt(Vector3 worldPos, Action onCompleted)
        {
            CleanupStarFlash();

            _starFlashObj = new GameObject("UfoEndingStarFlash");
            _starFlashObj.transform.position = worldPos;
            _starFlashObj.transform.localScale = Vector3.zero;

            // 外层始终朝向摄像机，内层做平面旋转，避免 Billboard 覆盖 Z 轴旋转
            var bb = _starFlashObj.AddComponent<SpriteBillboard>();
            bb.lockYAxis = false;

            GameObject starVisual = new GameObject("StarSprite");
            starVisual.transform.SetParent(_starFlashObj.transform, false);

            var sr = starVisual.AddComponent<SpriteRenderer>();
            sr.sprite = CreateFourPointStarSprite();
            sr.color = starFlashColor;
            sr.sortingOrder = 500;

            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
                sr.material = new Material(spriteShader);

            Transform starRoot = _starFlashObj.transform;
            Transform spinTf = starVisual.transform;

            if (_starFlashSequence.isAlive)
                _starFlashSequence.Stop();

            _starFlashSequence = Sequence.Create();

            // 1) 极速绽放放大 + 旋转 45°
            Sequence expandSeq = Sequence.Create();
            expandSeq.Group(Tween.Custom(
                0f,
                1f,
                starExpandDuration,
                onValueChange: t =>
                {
                    if (starRoot != null)
                        starRoot.localScale = Vector3.one * (starPeakScale * t);
                    if (spinTf != null)
                        spinTf.localEulerAngles = new Vector3(0f, 0f, 45f * t);
                },
                ease: Ease.OutBack));
            _starFlashSequence.Chain(expandSeq);

            // 2) 短暂璀璨停顿
            _starFlashSequence.ChainDelay(0.08f);

            // 3) 急速收缩闪灭 + 旋转并淡出
            _starFlashSequence.Chain(Tween.Custom(
                0f,
                1f,
                starShrinkDuration,
                onValueChange: t =>
                {
                    if (starRoot != null)
                        starRoot.localScale = Vector3.one * Mathf.Lerp(starPeakScale, 0f, t);
                    if (spinTf != null)
                        spinTf.localEulerAngles = new Vector3(0f, 0f, 45f + 60f * t);
                    if (sr != null)
                    {
                        Color c = starFlashColor;
                        c.a = Mathf.Clamp01(1f - t * t);
                        sr.color = c;
                    }
                },
                ease: Ease.InBack));

            _starFlashSequence.ChainCallback(() =>
            {
                CleanupStarFlash();
                onCompleted?.Invoke();
            });
        }

        private static Sprite CreateFourPointStarSprite()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float ax = Mathf.Abs(nx);
                    float ay = Mathf.Abs(ny);
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);

                    // 锐利十字四角星芒 + 柔和中心核光晕
                    float horizontalSpike = Mathf.Clamp01(1f - ax) * Mathf.Exp(-ay * 10.5f);
                    float verticalSpike = Mathf.Clamp01(1f - ay) * Mathf.Exp(-ax * 10.5f);
                    float coreGlow = Mathf.Exp(-dist * 4.5f) * 0.95f;

                    float alpha = Mathf.Clamp01(Mathf.Max(Mathf.Max(horizontalSpike, verticalSpike), coreGlow));
                    // 边界平滑收零防止矩形框硬边
                    alpha *= Mathf.Clamp01((1f - dist) * 4f);

                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 64f);
        }

        private void StopSequence()
        {
            if (_takeoffSequence.isAlive)
                _takeoffSequence.Stop();
            if (_starFlashSequence.isAlive)
                _starFlashSequence.Stop();
            CleanupStarFlash();
        }

        private void CleanupStarFlash()
        {
            if (_starFlashObj != null)
            {
                Destroy(_starFlashObj);
                _starFlashObj = null;
            }
        }

        private void OnDestroy()
        {
            StopSequence();
        }
    }
}
