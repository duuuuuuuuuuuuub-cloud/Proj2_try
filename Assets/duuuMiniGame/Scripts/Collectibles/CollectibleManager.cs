using System;
using System.Collections.Generic;
using DuuuMiniGame.SkinWheel;
using UnityEngine;

namespace DuuuMiniGame.Collectibles
{
    [Serializable]
    public class CollectibleEntry
    {
        public string itemId;
        public string bridgeObjectName;
        public Sprite icon;
    }

    /// <summary>
    /// 8 种岛屿收集物品的全局进度管理器（单一数据源：自动从 SkinWheelConfig.slots 提取唯一掉落物）
    /// </summary>
    public class CollectibleManager : MonoBehaviour
    {
        [Header("数据源")]
        public SkinWheelConfig wheelConfig;

        [Header("运行时调试（只读）")]
        [SerializeField] private List<string> collectedIdsDebug = new List<string>();

        private readonly List<CollectibleEntry> _entries = new List<CollectibleEntry>();
        private readonly Dictionary<string, CollectibleEntry> _entryMap =
            new Dictionary<string, CollectibleEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _collectedIds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private bool _initialized;

        public IReadOnlyList<CollectibleEntry> Entries
        {
            get
            {
                EnsureInitialized();
                return _entries;
            }
        }

        public int TotalCount
        {
            get
            {
                EnsureInitialized();
                return _entries.Count;
            }
        }

        public int CollectedCount => _collectedIds.Count;
        public bool IsAllCollected => TotalCount > 0 && CollectedCount >= TotalCount;

        public event Action<CollectibleEntry> OnItemCollected;
        public event Action OnAllItemsCollected;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            _entries.Clear();
            _entryMap.Clear();

            if (wheelConfig == null || wheelConfig.slots == null)
                return;

            // 从 SkinWheelConfig 按顺序提取 8 种唯一岛屿掉落物（以 bridgeObjectName 或 Sprite 去重）
            var seenSprites = new HashSet<Sprite>();
            for (int i = 0; i < wheelConfig.slots.Length; i++)
            {
                var slot = wheelConfig.slots[i];
                if (slot == null || slot.islandDropIcons == null || slot.islandDropIcons.Length == 0)
                    continue;

                Sprite icon = slot.islandDropIcons[0];
                if (icon == null)
                    continue;

                string id = !string.IsNullOrEmpty(slot.bridgeObjectName)
                    ? slot.bridgeObjectName
                    : icon.name;

                if (_entryMap.ContainsKey(id) || seenSprites.Contains(icon))
                    continue;

                seenSprites.Add(icon);
                var entry = new CollectibleEntry
                {
                    itemId = id,
                    bridgeObjectName = slot.bridgeObjectName,
                    icon = icon
                };

                _entries.Add(entry);
                _entryMap.Add(id, entry);
            }
        }

        public CollectibleEntry GetEntry(string itemId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(itemId))
                return null;

            return _entryMap.TryGetValue(itemId, out var entry) ? entry : null;
        }

        public bool IsCollected(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
                return false;

            return _collectedIds.Contains(itemId);
        }

        public bool MarkCollected(string itemId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(itemId) || !_entryMap.TryGetValue(itemId, out var entry))
            {
                Debug.LogWarning($"[CollectibleManager] 未知的收集物 ID：\"{itemId}\"");
                return false;
            }

            if (!_collectedIds.Add(itemId))
                return false;

            collectedIdsDebug.Add(itemId);
            OnItemCollected?.Invoke(entry);

            Debug.Log($"[CollectibleManager] 已收集物品：{itemId}（进度 {CollectedCount}/{TotalCount}）");

            if (IsAllCollected)
            {
                Debug.Log("[CollectibleManager] 全部 8 种物品已集齐！请返回中心岛 SkinWheelAltar 进行修复。");
                OnAllItemsCollected?.Invoke();
            }

            return true;
        }

        [ContextMenu("调试：一键收集全部物品")]
        public void DebugCollectAll()
        {
            EnsureInitialized();
            foreach (var entry in _entries)
            {
                MarkCollected(entry.itemId);
            }
        }
    }
}
