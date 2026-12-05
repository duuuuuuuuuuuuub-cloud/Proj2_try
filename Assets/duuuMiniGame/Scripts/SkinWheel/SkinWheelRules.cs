using UnityEngine;

namespace DuuuMiniGame.SkinWheel
{
    /// <summary>
    /// 纯 C# 轮盘选择规则模块（无 MonoBehaviour 依赖，方便单元测试与复用）：
    /// - 强制只能顺时针角度增加选择下一个头像（禁止逆时针选择）
    /// - 区分「已确认槽位」与「预选预览槽位」，确认后才正式推进当前进度
    /// </summary>
    public class SkinWheelRules
    {
        public int SlotCount { get; }
        public int MaxClockwiseStep { get; set; }
        public int ConfirmedSlotIndex { get; private set; }
        public int PendingSlotIndex { get; private set; }

        public bool HasPendingChange => PendingSlotIndex >= 0 && PendingSlotIndex != ConfirmedSlotIndex;

        public SkinWheelRules(int slotCount, int initialConfirmedIndex, int maxClockwiseStep)
        {
            SlotCount = Mathf.Max(1, slotCount);
            MaxClockwiseStep = Mathf.Clamp(maxClockwiseStep, 1, Mathf.Max(1, SlotCount - 1));
            ConfirmedSlotIndex = initialConfirmedIndex < 0 ? -1 : NormalizeIndex(initialConfirmedIndex);
            PendingSlotIndex = ConfirmedSlotIndex;
        }

        /// <summary>
        /// 计算从当前已确认槽位顺时针到达目标槽位的步数（若尚未确认任何槽位，则以 -1 之前的起点计：索引 0 为第 1 步）
        /// </summary>
        public int GetClockwiseStepsFromConfirmed(int targetIndex)
        {
            int normalized = NormalizeIndex(targetIndex);
            if (ConfirmedSlotIndex < 0)
                return normalized + 1;

            return (normalized - ConfirmedSlotIndex + SlotCount) % SlotCount;
        }

        /// <summary>
        /// 判定目标槽位是否允许被点击选择（只能顺时针增加 1..MaxClockwiseStep 步）
        /// </summary>
        public bool CanSelect(int targetIndex)
        {
            int steps = GetClockwiseStepsFromConfirmed(targetIndex);
            return steps >= 1 && steps <= MaxClockwiseStep;
        }

        /// <summary>
        /// 尝试预选目标槽位（未确认前可在合法的顺时针候选槽位间自由预览）
        /// </summary>
        public bool TrySelectPending(int targetIndex)
        {
            int normalized = NormalizeIndex(targetIndex);
            if (!CanSelect(normalized))
                return false;

            PendingSlotIndex = normalized;
            return true;
        }

        /// <summary>
        /// 取消预选（关闭 UI 未点确认时调用）
        /// </summary>
        public void CancelPending()
        {
            PendingSlotIndex = ConfirmedSlotIndex;
        }

        /// <summary>
        /// 确认当前预选槽位，返回是否发生了有效切换
        /// </summary>
        public bool TryConfirm(out int confirmedIndex)
        {
            if (!HasPendingChange)
            {
                confirmedIndex = ConfirmedSlotIndex;
                return false;
            }

            ConfirmedSlotIndex = PendingSlotIndex;
            confirmedIndex = ConfirmedSlotIndex;
            return true;
        }

        private int NormalizeIndex(int index)
        {
            return ((index % SlotCount) + SlotCount) % SlotCount;
        }
    }
}
