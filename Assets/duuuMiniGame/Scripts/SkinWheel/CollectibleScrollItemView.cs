using PrimeTween;
using UnityEngine;
using UnityEngine.UI;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// 左侧收集物 Scroll View 中的单个物品槽位视图
    /// </summary>
    public class CollectibleScrollItemView : MonoBehaviour
    {
        [SerializeField] private Image backgroundImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private GameObject collectedBadge;

        [Header("状态配色")]
        public Color collectedIconColor = Color.white;
        public Color uncollectedIconColor = new Color(0.25f, 0.25f, 0.28f, 0.45f);
        public Color collectedBgColor = new Color(0.22f, 0.42f, 0.28f, 0.85f);
        public Color uncollectedBgColor = new Color(0.14f, 0.14f, 0.16f, 0.72f);

        public string ItemId { get; private set; }
        public bool IsCollected { get; private set; }
        public RectTransform IconRect => iconImage != null ? iconImage.rectTransform : (RectTransform)transform;
        public Sprite IconSprite => iconImage != null ? iconImage.sprite : null;

        private Tween _pulseTween;

        public void Bind(string itemId, Sprite icon, bool isCollected)
        {
            ItemId = itemId;
            if (iconImage != null)
            {
                iconImage.sprite = icon;
                iconImage.preserveAspect = true;
                iconImage.enabled = icon != null;
            }

            SetCollectedState(isCollected, animate: false);
        }

        public void SetCollectedState(bool collected, bool animate = false)
        {
            bool newlyCollected = !IsCollected && collected;
            IsCollected = collected;

            if (iconImage != null)
                iconImage.color = collected ? collectedIconColor : uncollectedIconColor;

            if (backgroundImage != null)
                backgroundImage.color = collected ? collectedBgColor : uncollectedBgColor;

            if (collectedBadge != null)
                collectedBadge.SetActive(collected);

            if (animate && newlyCollected && gameObject.activeInHierarchy && iconImage != null)
            {
                if (_pulseTween.isAlive) _pulseTween.Stop();
                iconImage.transform.localScale = Vector3.one * 0.6f;
                _pulseTween = Tween.Scale(iconImage.transform, Vector3.one * 0.6f, Vector3.one, 0.3f, Ease.OutBack);
            }
        }

        public void SetIconVisible(bool visible)
        {
            if (iconImage != null)
                iconImage.enabled = visible && iconImage.sprite != null;
        }

        private void OnDestroy()
        {
            if (_pulseTween.isAlive)
                _pulseTween.Stop();
        }
    }
}
