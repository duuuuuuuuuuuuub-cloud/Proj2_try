using System;
using System.Collections.Generic;
using PrimeTween;
using UnityEngine;
using UnityEngine.UI;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// 集齐 8 种物品后点击 Repair 时播放的 UI 融合修复过场动画（全部基于 PrimeTween 非线性缓动）：
    /// 1. 左侧 Scroll View 的 8 个物品图标依次沿弧线加速飞入轮盘中心
    /// 2. 中心能量光环随吸收逐次脉冲蓄力，最后轮盘震动并绽放修复光爆
    /// 3. 完成后回调上层关闭面板并触发 UFO 起飞结局
    /// </summary>
    public class RepairFusionAnimator : MonoBehaviour
    {
        [Header("飞入中心动画参数")]
        [Min(0.15f)] public float flyDuration = 0.65f;
        [Min(0.02f)] public float itemStagger = 0.09f;
        public float arcCurveHeight = 95f;
        public Ease flyEase = Ease.InOutCubic;

        [Header("融合蓄力与光爆参数")]
        public Color fusionGlowColor = new Color(1f, 0.92f, 0.52f, 0.95f);
        [Min(0.15f)] public float chargeDuration = 0.35f;
        [Min(0.2f)] public float burstDuration = 0.55f;
        public float burstMaxScale = 5.2f;

        private Sequence _fusionSequence;
        private readonly List<GameObject> _tempObjects = new List<GameObject>();

        public bool IsPlaying => _fusionSequence.isAlive;

        public void PlayFusion(
            CollectibleScrollView scrollView,
            RectTransform effectOverlayRoot,
            RectTransform wheelRoot,
            RectTransform wheelCenter,
            Action onCompleted)
        {
            StopAndCleanup();

            if (effectOverlayRoot == null || wheelCenter == null)
            {
                onCompleted?.Invoke();
                return;
            }

            Vector3 centerWorldPos = wheelCenter.position;

            // 1. 创建中心融合能量光球（位于轮盘正中）
            Image glowImg = CreateRuntimeGlow(effectOverlayRoot, centerWorldPos);
            glowImg.transform.localScale = Vector3.zero;

            // 2. 收集左侧已收集物品的视图作为飞行起点
            var sources = new List<CollectibleScrollItemView>();
            if (scrollView != null && scrollView.ItemViews != null)
            {
                foreach (var item in scrollView.ItemViews)
                {
                    if (item != null && item.IconSprite != null)
                        sources.Add(item);
                }
            }

            _fusionSequence = Sequence.Create();

            // 阶段 1：8 个物品依次从左侧飞向中心并带弯曲弧线 + 旋转吸入
            if (sources.Count > 0)
            {
                Sequence flyGroup = Sequence.Create();

                for (int i = 0; i < sources.Count; i++)
                {
                    var itemView = sources[i];
                    Vector3 startWorldPos = itemView.IconRect.position;
                    Vector2 iconSize = itemView.IconRect.rect.size;
                    if (iconSize.x < 10f || iconSize.y < 10f)
                        iconSize = new Vector2(72f, 72f);

                    Image flyingIcon = CreateFlyingIcon(effectOverlayRoot, itemView.IconSprite, startWorldPos, iconSize);
                    flyingIcon.gameObject.SetActive(false);

                    // 计算弧线控制点（上下交替弯曲，视觉更有汇聚魔法感）
                    Vector3 mid = (startWorldPos + centerWorldPos) * 0.5f;
                    float arcSign = (i % 2 == 0) ? 1f : -1f;
                    Vector3 controlPoint = mid + Vector3.up * (arcCurveHeight * arcSign * (0.7f + 0.08f * i));

                    float delay = i * itemStagger;
                    int capturedIndex = i;

                    Sequence oneItemSeq = Sequence.Create();
                    if (delay > 0f)
                        oneItemSeq.ChainDelay(delay);

                    oneItemSeq.ChainCallback(() =>
                    {
                        itemView.SetIconVisible(false);
                        if (flyingIcon != null)
                        {
                            flyingIcon.gameObject.SetActive(true);
                            flyingIcon.transform.position = startWorldPos;
                            flyingIcon.transform.localScale = Vector3.one;
                        }
                    });

                    // 沿二次贝塞尔弧线非线性飞入中心 + 轻微旋转 + 先微胀后吸入缩小
                    oneItemSeq.Chain(Tween.Custom(
                        0f,
                        1f,
                        flyDuration,
                        onValueChange: t =>
                        {
                            if (flyingIcon == null) return;
                            float omt = 1f - t;
                            Vector3 bezierPos = (omt * omt) * startWorldPos
                                              + (2f * omt * t) * controlPoint
                                              + (t * t) * centerWorldPos;
                            flyingIcon.transform.position = bezierPos;
                            flyingIcon.transform.localEulerAngles = new Vector3(0f, 0f, -360f * t * t);

                            // 前 65% 轻微放大，后 35% 急速吸入中心
                            float scale = t < 0.65f
                                ? Mathf.Lerp(1f, 1.25f, t / 0.65f)
                                : Mathf.Lerp(1.25f, 0.1f, (t - 0.65f) / 0.35f);
                            flyingIcon.transform.localScale = Vector3.one * scale;
                        },
                        ease: flyEase));

                    oneItemSeq.ChainCallback(() =>
                    {
                        if (flyingIcon != null)
                            flyingIcon.gameObject.SetActive(false);

                        // 每吸收一个物品，中心光球脉冲放大一级
                        if (glowImg != null)
                        {
                            float stepScale = Mathf.Lerp(0.55f, 1.65f, (capturedIndex + 1f) / sources.Count);
                            Tween.Scale(glowImg.transform, Vector3.one * stepScale, 0.18f, Ease.OutBack);
                        }
                    });

                    flyGroup.Group(oneItemSeq);
                }

                _fusionSequence.Chain(flyGroup);
            }

            // 阶段 2：8 个物品全部汇聚完毕 -> 中心收缩蓄力 + 轮盘高频震动
            Sequence chargeSeq = Sequence.Create();
            if (wheelRoot != null)
            {
                chargeSeq.Group(Tween.ShakeLocalPosition(
                    wheelRoot,
                    strength: new Vector3(14f, 14f, 0f),
                    duration: chargeDuration + 0.15f,
                    frequency: 24));
            }
            chargeSeq.Group(Tween.Scale(glowImg.transform, Vector3.one * 0.45f, chargeDuration, Ease.InBack));
            _fusionSequence.Chain(chargeSeq);

            // 阶段 3：白金能量爆发扩散 + 淡出完成融合修复
            Sequence burstSeq = Sequence.Create();
            burstSeq.Group(Tween.Scale(glowImg.transform, Vector3.one * burstMaxScale, burstDuration, Ease.OutExpo));
            burstSeq.Group(Tween.Alpha(glowImg, fusionGlowColor.a, 0f, burstDuration, Ease.OutQuad));
            _fusionSequence.Chain(burstSeq);

            _fusionSequence.ChainCallback(() =>
            {
                CleanupTempObjects();
                onCompleted?.Invoke();
            });
        }

        private Image CreateFlyingIcon(RectTransform parent, Sprite sprite, Vector3 worldPos, Vector2 size)
        {
            GameObject go = new GameObject("FlyingCollectibleIcon", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.position = worldPos;

            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;

            _tempObjects.Add(go);
            return img;
        }

        private Image CreateRuntimeGlow(RectTransform parent, Vector3 worldPos)
        {
            GameObject go = new GameObject("FusionCenterGlow", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(140f, 140f);
            rt.position = worldPos;

            var img = go.GetComponent<Image>();
            img.sprite = CreateRadialGlowSprite();
            img.color = fusionGlowColor;
            img.raycastTarget = false;

            _tempObjects.Add(go);
            return img;
        }

        private static Sprite CreateRadialGlowSprite()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - dist);
                    a = a * a; // 柔和高斯式边缘光晕
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        public void StopAndCleanup()
        {
            if (_fusionSequence.isAlive)
                _fusionSequence.Stop();
            CleanupTempObjects();
        }

        private void CleanupTempObjects()
        {
            for (int i = 0; i < _tempObjects.Count; i++)
            {
                if (_tempObjects[i] != null)
                    Destroy(_tempObjects[i]);
            }
            _tempObjects.Clear();
        }

        private void OnDestroy()
        {
            StopAndCleanup();
        }
    }
}
