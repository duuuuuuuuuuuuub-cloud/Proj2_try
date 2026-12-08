using System.Collections.Generic;
using DuuuMiniGame.Collectibles;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// SkinWheelCanvas 左侧的收集物品 Scroll View 面板视图
    /// </summary>
    public class CollectibleScrollView : MonoBehaviour
    {
        [Header("UI 引用")]
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private CollectibleScrollItemView itemTemplate;
        [SerializeField] private Text progressLegacyText;
        [SerializeField] private TMP_Text progressTmpText;

        private readonly List<CollectibleScrollItemView> _items = new List<CollectibleScrollItemView>();
        private CollectibleManager _manager;
        private bool _built;

        public IReadOnlyList<CollectibleScrollItemView> ItemViews => _items;

        private void Awake()
        {
            if (itemTemplate != null)
                itemTemplate.gameObject.SetActive(false);
        }

        public void Initialize(CollectibleManager manager)
        {
            if (_manager != null)
                _manager.OnItemCollected -= HandleItemCollected;

            _manager = manager;
            if (_manager == null)
                return;

            _manager.OnItemCollected += HandleItemCollected;
            BuildItemsIfNeeded();
            RefreshAll(animate: false);
        }

        public void RefreshAll(bool animate = false)
        {
            if (_manager == null)
            {
                _manager = FindObjectOfType<CollectibleManager>();
                if (_manager != null)
                    _manager.OnItemCollected += HandleItemCollected;
            }

            if (_manager == null)
                return;

            BuildItemsIfNeeded();

            var entries = _manager.Entries;
            for (int i = 0; i < _items.Count && i < entries.Count; i++)
            {
                bool collected = _manager.IsCollected(entries[i].itemId);
                _items[i].SetIconVisible(true);
                _items[i].SetCollectedState(collected, animate);
            }

            UpdateProgressLabel(_manager.CollectedCount, _manager.TotalCount);
        }

        private void BuildItemsIfNeeded()
        {
            if (_built || _manager == null || contentRoot == null)
                return;

            _built = true;

            // 若已在编辑器里预置了子项，先复用；不够则从 template 克隆
            _items.Clear();
            foreach (Transform child in contentRoot)
            {
                if (itemTemplate != null && child == itemTemplate.transform)
                    continue;

                if (child.TryGetComponent(out CollectibleScrollItemView existing))
                    _items.Add(existing);
            }

            var entries = _manager.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                CollectibleScrollItemView view;
                if (i < _items.Count)
                {
                    view = _items[i];
                }
                else if (itemTemplate != null)
                {
                    view = Instantiate(itemTemplate, contentRoot);
                    view.name = $"CollectibleItem_{i:00}_{entries[i].itemId}";
                    _items.Add(view);
                }
                else
                {
                    continue;
                }

                view.gameObject.SetActive(true);
                view.Bind(entries[i].itemId, entries[i].icon, _manager.IsCollected(entries[i].itemId));
            }
        }

        private void HandleItemCollected(CollectibleEntry entry)
        {
            RefreshAll(animate: true);
        }

        private void UpdateProgressLabel(int collected, int total)
        {
            string label = $"{collected} / {total}";
            if (progressLegacyText != null)
                progressLegacyText.text = label;
            if (progressTmpText != null)
                progressTmpText.text = label;
        }

        private void OnDestroy()
        {
            if (_manager != null)
                _manager.OnItemCollected -= HandleItemCollected;
        }
    }
}
