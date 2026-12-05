using System;
using UnityEngine;

namespace DuuuMiniGame.SkinWheel
{
    [Serializable]
    public class SkinWheelSlotConfig
    {
        [Tooltip("时钟方向（如 6 点、7 点 ... 5 点），仅用于可读标识")]
        public int clockHour = 6;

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
        [Header("12 个时钟槽位（按顺时针顺序排列：索引 0 为 6 点方向）")]
        public SkinWheelSlotConfig[] slots = new SkinWheelSlotConfig[12];

        [Header("顺时针选择规则")]
        [Tooltip("每次最多允许顺时针前进几格（例如 2 表示 6 点时只能点 7 点或 8 点；设为 11 表示顺时针任意格均可但不可逆时针回退）")]
        [Range(1, 11)]
        public int maxClockwiseStep = 2;

        [Tooltip("初始默认已确认的槽位索引（0 = 6 点方向）")]
        [Range(0, 11)]
        public int initialConfirmedSlotIndex = 0;

        public int SlotCount => slots != null ? slots.Length : 0;

        public SkinWheelSlotConfig GetSlot(int index)
        {
            if (slots == null || index < 0 || index >= slots.Length)
                return null;
            return slots[index];
        }
    }
}
