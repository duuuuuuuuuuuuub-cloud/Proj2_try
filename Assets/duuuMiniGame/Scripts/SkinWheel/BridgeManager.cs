using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// 场景桥管理器：集中索引 8 座桥并响应解锁显示请求（与 UI、Player 完全解耦）
    /// </summary>
    public class BridgeManager : MonoBehaviour
    {
        [Tooltip("中心 Island 物体的 Transform（用于自动判断桥从 Island 向外岛铺开的方向）")]
        public Transform islandCenter;

        [Tooltip("切换新皮肤时是否反向收回之前已展开的其他桥")]
        public bool hideOtherBridgesOnSwitch = true;

        [SerializeField]
        private List<BridgeRevealAnimator> bridges = new List<BridgeRevealAnimator>();

        private readonly Dictionary<string, BridgeRevealAnimator> _bridgeMap =
            new Dictionary<string, BridgeRevealAnimator>(StringComparer.OrdinalIgnoreCase);

        private void Awake()
        {
            if (islandCenter == null)
            {
                var islandObj = GameObject.Find("Island");
                if (islandObj != null)
                    islandCenter = islandObj.transform;
            }

            RebuildRegistry();
        }

        public void RebuildRegistry()
        {
            _bridgeMap.Clear();

            if (bridges == null || bridges.Count == 0)
            {
                bridges = new List<BridgeRevealAnimator>(FindObjectsOfType<BridgeRevealAnimator>(includeInactive: true));
            }

            foreach (var bridge in bridges)
            {
                if (bridge == null) continue;
                bridge.InitializeIfNeeded(islandCenter);
                if (!_bridgeMap.ContainsKey(bridge.gameObject.name))
                {
                    _bridgeMap.Add(bridge.gameObject.name, bridge);
                }
            }
        }

        public void RegisterBridges(IEnumerable<BridgeRevealAnimator> list)
        {
            bridges = new List<BridgeRevealAnimator>(list);
        }

        public bool RevealBridge(string bridgeObjectName)
        {
            if (string.IsNullOrEmpty(bridgeObjectName))
                return false;

            if (_bridgeMap.Count == 0)
                RebuildRegistry();

            if (!_bridgeMap.TryGetValue(bridgeObjectName, out BridgeRevealAnimator target) || target == null)
            {
                Debug.LogWarning($"[BridgeManager] 未找到名为 \"{bridgeObjectName}\" 的桥（请确认已挂载 BridgeRevealAnimator）。");
                return false;
            }

            if (hideOtherBridgesOnSwitch)
            {
                HideAllRevealedBridgesAnimated(exceptBridgeName: bridgeObjectName);
            }

            target.Reveal(islandCenter);
            return true;
        }

        /// <summary>
        /// 用 PrimeTween 非线性动画反向收回所有当前已展开的桥（可排除指定桥名）
        /// </summary>
        public void HideAllRevealedBridgesAnimated(string exceptBridgeName = null)
        {
            if (_bridgeMap.Count == 0)
                RebuildRegistry();

            foreach (var kv in _bridgeMap)
            {
                if (kv.Value == null)
                    continue;

                if (!string.IsNullOrEmpty(exceptBridgeName) &&
                    string.Equals(kv.Key, exceptBridgeName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (kv.Value.IsRevealed || kv.Value.gameObject.activeSelf)
                {
                    kv.Value.HideAnimated(islandCenter);
                }
            }
        }
    }
}
