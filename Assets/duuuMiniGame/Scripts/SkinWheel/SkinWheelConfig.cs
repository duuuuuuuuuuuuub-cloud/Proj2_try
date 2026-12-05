using System;
using UnityEngine;

namespace DuuuMiniGame.SkinWheel
{
    [Serializable]
    public class SkinWheelSlotConfig
    {
        [Tooltip("时钟方向（12 点、1 点 ... 11 点），仅用于可读标识")]
        public int clockHour = 12;

        [Tooltip("对应 CharacterSkinDatabase 中的 skinId")]
        public string skinId;

        [Tooltip("轮盘上显示的皮肤头像")]
        public Sprite avatarIcon;

        [Tooltip("选中该皮肤时，轮盘中心展示的可前往岛屿掉落物图片列表")]
        public Sprite[] islandDropIcons;

        [Tooltip("确认该皮肤后要显示的桥物体名称（如 Bridge_01、Bridge_01 (4)），留空则不控制桥")]
        public string bridgeObjectName;
    }

    [CreateAssetMenu(fileName = "SkinWheelConfig", menuName = "duuuMiniGame/Skin Wheel Config", order = 2)]
    public class SkinWheelConfig : ScriptableObject
    {
        [Header("默认皮肤（第 13 套，不在轮盘中）")]
        [Tooltip("玩家开局默认穿戴的皮肤 ID（留空则沿用 PlayerSpriteAnimator 的默认皮肤）")]
        public string defaultSkinId;

        [Header("12 个时钟槽位（按顺时针顺序排列：索引 0 为 12 点方向）")]
        public SkinWheelSlotConfig[] slots = new SkinWheelSlotConfig[12];

        [Header("顺时针选择规则")]
        [Tooltip("每次最多允许顺时针前进几格（例如 2 表示首次可选索引 0、1；选 0 后下次可选 1、2）")]
        [Range(1, 11)]
        public int maxClockwiseStep = 2;

        [Tooltip("初始已确认的轮盘槽位索引（-1 表示开局穿默认皮肤、未选中任何轮盘槽位，此时索引 0 可点击）")]
        [Range(-1, 11)]
        public int initialConfirmedSlotIndex = -1;

        public int SlotCount => slots != null ? slots.Length : 0;

        public SkinWheelSlotConfig GetSlot(int index)
        {
            if (slots == null || index < 0 || index >= slots.Length)
                return null;
            return slots[index];
        }
    }
}
