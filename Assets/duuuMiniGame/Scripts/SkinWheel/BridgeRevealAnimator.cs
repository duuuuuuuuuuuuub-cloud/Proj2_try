using System;
using System.Collections.Generic;
using System.Linq;
using PrimeTween;
using UnityEngine;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// 单座桥的非线性展开动画控制器（基于 PrimeTween）：
    /// 1. 自动识别主桥 + 内部嵌套的子 Bridge（按离中心 Island 从近到远排序）
    /// 2. 每节桥从靠近 Island 的一端向目标岛方向非线性伸展铺开（Ease.OutCubic）
    /// 3. 所有桥段铺完后，内部 Cube 踏板按从近到远顺序非线性弹性放大到正常尺寸（Ease.OutBack）
    /// </summary>
    public class BridgeRevealAnimator : MonoBehaviour
    {
        [Header("初始状态")]
        [Tooltip("游戏开始时是否自动隐藏该桥，等待轮盘选择后铺开")]
        public bool hideOnStart = true;

        [Header("桥段铺开动画（PrimeTween 非线性）")]
        [Min(0.05f)] public float segmentDuration = 0.65f;
        public Ease segmentEase = Ease.OutCubic;

        [Header("内部 Cube 踏板动画（最后依次弹出）")]
        [Min(0.05f)] public float cubeDuration = 0.35f;
        [Min(0f)] public float cubeStagger = 0.06f;
        public Ease cubeEase = Ease.OutBack;

        [Header("反向收回动画（PrimeTween 非线性）")]
        [Min(0.05f)] public float hideSegmentDuration = 0.45f;
        public Ease hideSegmentEase = Ease.InCubic;
        [Min(0.05f)] public float hideCubeDuration = 0.22f;
        [Min(0f)] public float hideCubeStagger = 0.04f;
        public Ease hideCubeEase = Ease.InBack;

        public bool IsRevealed { get; private set; }

        private readonly List<SegmentSnapshot> _segments = new List<SegmentSnapshot>();
        private readonly List<CubeSnapshot> _cubes = new List<CubeSnapshot>();
        private Sequence _activeSequence;
        private bool _initialized;

        private class SegmentSnapshot
        {
            public Transform transform;
            public Vector3 origLocalPos;
            public Vector3 origLocalScale;
            public Vector3 origWorldPos;
            public Vector3 anchorWorldPos;
            public int stretchAxis; // 0=X, 1=Y, 2=Z
            public float distanceToIsland;
        }

        private class CubeSnapshot
        {
            public Transform transform;
            public Vector3 origLocalScale;
            public float distanceToIsland;
        }

        private void Awake()
        {
            InitializeIfNeeded(null);
            if (hideOnStart)
            {
                HideImmediate();
            }
            else
            {
                IsRevealed = true;
            }
        }

        public void InitializeIfNeeded(Transform islandCenter)
        {
            if (_initialized)
                return;

            _initialized = true;
            Vector3 centerPos = islandCenter != null ? islandCenter.position : Vector3.zero;

            _segments.Clear();
            _cubes.Clear();

            // 收集自身及所有子物体，区分为「桥段」与「内部 Cube 踏板」
            foreach (Transform t in GetComponentsInChildren<Transform>(includeInactive: true))
            {
                if (t == transform)
                {
                    if (t.GetComponent<MeshRenderer>() != null)
                        _segments.Add(BuildSegmentSnapshot(t, centerPos));
                    continue;
                }

                string lower = t.name.ToLowerInvariant();
                if (lower.StartsWith("cube"))
                {
                    _cubes.Add(new CubeSnapshot
                    {
                        transform = t,
                        origLocalScale = t.localScale,
                        distanceToIsland = Vector3.Distance(t.position, centerPos)
                    });
                }
                else if (lower.Contains("bridge") && t.GetComponent<MeshRenderer>() != null)
                {
                    _segments.Add(BuildSegmentSnapshot(t, centerPos));
                }
            }

            // 兜底：若主桥自身没有 MeshRenderer 但子物体有桥网格
            if (_segments.Count == 0)
            {
                _segments.Add(BuildSegmentSnapshot(transform, centerPos));
            }

            // 按离中心 Island 的距离从近到远排序，保证嵌套桥与 Cube 永远从 Island 向外岛依次铺开
            _segments.Sort((a, b) => a.distanceToIsland.CompareTo(b.distanceToIsland));
            _cubes.Sort((a, b) => a.distanceToIsland.CompareTo(b.distanceToIsland));
        }

        public void HideImmediate()
        {
            StopActiveSequence();
            IsRevealed = false;

            foreach (var c in _cubes)
            {
                if (c.transform != null)
                    c.transform.gameObject.SetActive(false);
            }

            // 倒序隐藏，保证子桥段和根桥体全部关闭
            for (int i = _segments.Count - 1; i >= 0; i--)
            {
                var seg = _segments[i];
                if (seg.transform != null)
                {
                    seg.transform.localPosition = seg.origLocalPos;
                    seg.transform.localScale = seg.origLocalScale;
                    seg.transform.gameObject.SetActive(false);
                }
            }

            gameObject.SetActive(false);
        }

        public void Reveal(Transform islandCenter = null)
        {
            InitializeIfNeeded(islandCenter);
            StopActiveSequence();

            // 如果之前已经完全显示，不再重复播放
            if (IsRevealed && gameObject.activeSelf)
                return;

            IsRevealed = true;
            gameObject.SetActive(true);

            // 先隐藏所有嵌套子桥段和 Cube，避免父桥缩放时连带变形
            for (int i = 0; i < _segments.Count; i++)
            {
                var seg = _segments[i];
                seg.transform.localPosition = seg.origLocalPos;
                seg.transform.localScale = seg.origLocalScale;
                if (seg.transform != transform)
                    seg.transform.gameObject.SetActive(false);
            }

            foreach (var c in _cubes)
            {
                c.transform.localScale = Vector3.zero;
                c.transform.gameObject.SetActive(false);
            }

            _activeSequence = Sequence.Create();

            // 阶段 1：按从 Island 到外岛的顺序，依次铺开每一节桥段
            for (int i = 0; i < _segments.Count; i++)
            {
                SegmentSnapshot seg = _segments[i];
                _activeSequence.ChainCallback(() =>
                {
                    if (seg.transform == null) return;
                    seg.transform.gameObject.SetActive(true);
                    ApplySegmentProgress(seg, 0.001f);
                });

                _activeSequence.Chain(Tween.Custom(
                    0.001f,
                    1f,
                    segmentDuration,
                    onValueChange: t =>
                    {
                        if (seg.transform != null)
                            ApplySegmentProgress(seg, t);
                    },
                    ease: segmentEase));

                _activeSequence.ChainCallback(() =>
                {
                    if (seg.transform == null) return;
                    seg.transform.localPosition = seg.origLocalPos;
                    seg.transform.localScale = seg.origLocalScale;
                });
            }

            // 阶段 2：桥体全部铺完后，内部 Cube 踏板依次非线性放大到正常尺寸
            if (_cubes.Count > 0)
            {
                Sequence cubesSeq = Sequence.Create();
                for (int i = 0; i < _cubes.Count; i++)
                {
                    CubeSnapshot cube = _cubes[i];
                    float delay = i * cubeStagger;

                    Sequence itemSeq = Sequence.Create();
                    if (delay > 0f)
                        itemSeq.ChainDelay(delay);

                    itemSeq
                        .ChainCallback(() =>
                        {
                            if (cube.transform == null) return;
                            cube.transform.localScale = Vector3.zero;
                            cube.transform.gameObject.SetActive(true);
                        })
                        .Chain(Tween.Custom(
                            0f,
                            1f,
                            Mathf.Max(0.02f, cubeDuration),
                            onValueChange: t =>
                            {
                                if (cube.transform != null)
                                    cube.transform.localScale = cube.origLocalScale * t;
                            },
                            ease: cubeEase));

                    cubesSeq.Group(itemSeq);
                }

                _activeSequence.Chain(cubesSeq);
            }
        }

        /// <summary>
        /// 反向收回并消失（PrimeTween 非线性缓动）：
        /// 先将内部 Cube 从远到近弹性缩回，再将嵌套桥段从外岛向 Island 方向依次缩回并隐藏。
        /// </summary>
        public void HideAnimated(Transform islandCenter = null, Action onCompleted = null)
        {
            InitializeIfNeeded(islandCenter);

            if (!gameObject.activeSelf && !IsRevealed)
            {
                onCompleted?.Invoke();
                return;
            }

            StopActiveSequence();
            IsRevealed = false;

            _activeSequence = Sequence.Create();

            // 阶段 1：内部 Cube 按离 Island 从远到近依次缩回消失
            var activeCubes = _cubes.Where(c => c.transform != null && c.transform.gameObject.activeSelf).ToList();
            if (activeCubes.Count > 0)
            {
                Sequence hideCubesSeq = Sequence.Create();
                for (int i = activeCubes.Count - 1; i >= 0; i--)
                {
                    CubeSnapshot cube = activeCubes[i];
                    Vector3 startScale = cube.transform.localScale;
                    int order = (activeCubes.Count - 1) - i;
                    float delay = order * hideCubeStagger;

                    Sequence itemSeq = Sequence.Create();
                    if (delay > 0f)
                        itemSeq.ChainDelay(delay);

                    itemSeq
                        .Chain(Tween.Custom(
                            1f,
                            0f,
                            Mathf.Max(0.02f, hideCubeDuration),
                            onValueChange: t =>
                            {
                                if (cube.transform != null)
                                    cube.transform.localScale = startScale * t;
                            },
                            ease: hideCubeEase))
                        .ChainCallback(() =>
                        {
                            if (cube.transform == null) return;
                            cube.transform.gameObject.SetActive(false);
                            cube.transform.localScale = cube.origLocalScale;
                        });

                    hideCubesSeq.Group(itemSeq);
                }

                _activeSequence.Chain(hideCubesSeq);
            }

            // 阶段 2：桥段按离 Island 从远到近（先嵌套子桥，最后主桥）反向缩回桥头并隐藏
            for (int i = _segments.Count - 1; i >= 0; i--)
            {
                SegmentSnapshot seg = _segments[i];
                if (seg.transform == null || !seg.transform.gameObject.activeSelf)
                    continue;

                float startT = EstimateSegmentProgress(seg);
                float duration = Mathf.Max(0.02f, hideSegmentDuration * Mathf.Clamp01(startT));

                _activeSequence.Chain(Tween.Custom(
                    startT,
                    0.001f,
                    duration,
                    onValueChange: t =>
                    {
                        if (seg.transform != null)
                            ApplySegmentProgress(seg, t);
                    },
                    ease: hideSegmentEase));

                _activeSequence.ChainCallback(() =>
                {
                    if (seg.transform == null) return;
                    seg.transform.gameObject.SetActive(false);
                    seg.transform.localPosition = seg.origLocalPos;
                    seg.transform.localScale = seg.origLocalScale;
                });
            }

            _activeSequence.ChainCallback(() =>
            {
                gameObject.SetActive(false);
                onCompleted?.Invoke();
            });
        }

        private static float EstimateSegmentProgress(SegmentSnapshot seg)
        {
            float origAxis = seg.stretchAxis == 0 ? seg.origLocalScale.x
                           : seg.stretchAxis == 1 ? seg.origLocalScale.y
                           : seg.origLocalScale.z;
            float currAxis = seg.stretchAxis == 0 ? seg.transform.localScale.x
                           : seg.stretchAxis == 1 ? seg.transform.localScale.y
                           : seg.transform.localScale.z;

            if (Mathf.Abs(origAxis) < 0.0001f)
                return 1f;

            return Mathf.Clamp(currAxis / origAxis, 0.01f, 1f);
        }

        private void ApplySegmentProgress(SegmentSnapshot seg, float t)
        {
            Vector3 scale = seg.origLocalScale;
            float crossScale = Mathf.Lerp(0.85f, 1f, Mathf.Clamp01(t));

            scale.x = seg.stretchAxis == 0 ? seg.origLocalScale.x * t : seg.origLocalScale.x * crossScale;
            scale.y = seg.stretchAxis == 1 ? seg.origLocalScale.y * t : seg.origLocalScale.y * crossScale;
            scale.z = seg.stretchAxis == 2 ? seg.origLocalScale.z * t : seg.origLocalScale.z * crossScale;

            seg.transform.localScale = scale;
            // 将靠近 Island 的端点钉死在 anchorWorldPos，另一端随 t 向前伸展
            seg.transform.position = Vector3.LerpUnclamped(seg.anchorWorldPos, seg.origWorldPos, t);
        }

        private static SegmentSnapshot BuildSegmentSnapshot(Transform t, Vector3 islandCenter)
        {
            Vector3 origWorldPos = t.position;
            Vector3 radialDir = origWorldPos - islandCenter;
            radialDir.y = 0f;
            if (radialDir.sqrMagnitude < 0.0001f)
                radialDir = t.forward;
            radialDir.Normalize();

            // 找出该桥段在局部坐标系中与「从 Island 指向外岛方向」最平行的轴作为伸展轴
            float dotX = Mathf.Abs(Vector3.Dot(t.right.normalized, radialDir));
            float dotY = Mathf.Abs(Vector3.Dot(t.up.normalized, radialDir));
            float dotZ = Mathf.Abs(Vector3.Dot(t.forward.normalized, radialDir));

            int stretchAxis = 2;
            if (dotX >= dotY && dotX >= dotZ) stretchAxis = 0;
            else if (dotY >= dotX && dotY >= dotZ) stretchAxis = 1;

            // 计算靠近 Island 的那一端锚点（用 MeshRenderer.bounds 精确贴合桥头）
            Vector3 anchorWorld = origWorldPos;
            var renderer = t.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Bounds b = renderer.bounds;
                Vector3 axisWorld = stretchAxis == 0 ? t.right.normalized
                                  : stretchAxis == 1 ? t.up.normalized
                                  : t.forward.normalized;

                // 确保 axisWorld 指向远离 Island 的方向
                if (Vector3.Dot(axisWorld, radialDir) < 0f)
                    axisWorld = -axisWorld;

                // 计算包围盒在该轴向上的半长度投影
                Vector3 ext = b.extents;
                float halfLen = Mathf.Abs(axisWorld.x) * ext.x
                              + Mathf.Abs(axisWorld.y) * ext.y
                              + Mathf.Abs(axisWorld.z) * ext.z;

                anchorWorld = b.center - axisWorld * halfLen;
            }

            return new SegmentSnapshot
            {
                transform = t,
                origLocalPos = t.localPosition,
                origLocalScale = t.localScale,
                origWorldPos = origWorldPos,
                anchorWorldPos = anchorWorld,
                stretchAxis = stretchAxis,
                distanceToIsland = Vector3.Distance(origWorldPos, islandCenter)
            };
        }

        private void StopActiveSequence()
        {
            if (_activeSequence.isAlive)
                _activeSequence.Stop();
        }

        private void OnDestroy()
        {
            StopActiveSequence();
        }
    }
}
