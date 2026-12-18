using System;
using System.Collections.Generic;
using System.Linq;
using YoloOnnx;

namespace Plugin.YoloCls.Models
{
    /// <summary>
    /// 按坐标范围指定前几个输出位。逻辑与模板匹配模块的 SortHelper.SortByRangeHeads 完全一致，
    /// 差别只是这里的元素是检测框（用框中心参与判定），那边是匹配点。
    /// </summary>
    public static class RangeSlotSorter
    {
        /// <summary>分组结果</summary>
        public class RangeSlotResult
        {
            /// <summary>排好序的全部检测框（组头在前，其余按基础排序接在后面）</summary>
            public List<Boxes> Items { get; set; } = new List<Boxes>();

            /// <summary>
            /// 与 <see cref="Items"/> 一一对应：该框被第几个输出位认领（0 起）。
            /// -1 表示它不是组头，只是按基础排序排在后面的框。
            /// </summary>
            public List<int> SlotOfItem { get; set; } = new List<int>();

            /// <summary>
            /// 参与输出的位数 = 已配置范围的组数。每个已配置组固定占一个输出位，
            /// 框里没目标时该位留空 —— 由调用方输出 0，不能让后面的组顶上来。
            /// </summary>
            public int SlotCount { get; set; }

            /// <summary>每个输出位是否认领到了目标（长度 = SlotCount，供界面画框时提示）</summary>
            public List<bool> SlotHit { get; set; } = new List<bool>();
        }

        /// <summary>
        /// P1 范围内基础排序最靠前的框放到输出第 1 位，P2 放到第 2 位，P3 放到第 3 位；
        /// 其余框（各组框内剩下的、以及三个框都不在的）保持传入顺序接在后面 ——
        /// 传入前先按 SortMode 排好，所以"剩余"仍是旧规则的结果。
        /// 未配置范围的组跳过（不占位）；配置了范围但框里没目标的组仍然占位，由调用方输出 0。
        /// </summary>
        /// <param name="boxes">已按「输出排序」排好的检测框</param>
        /// <param name="ranges">分组范围（P1/P2/P3），未配置的组自动跳过</param>
        public static RangeSlotResult SortByRangeHeads(IEnumerable<Boxes> boxes, IList<OutputRangeModel> ranges)
        {
            if (boxes == null) throw new ArgumentNullException(nameof(boxes));

            var list = boxes.Where(b => b != null).ToList();
            var result = new RangeSlotResult
            {
                Items = list,
                SlotOfItem = Enumerable.Repeat(-1, list.Count).ToList(),
            };

            if (list.Count == 0 || ranges == null || ranges.Count == 0)
                return result;

            // 全部组都没配置范围时，保持原有排序不动
            if (!ranges.Any(r => r != null && r.IsEnabled))
                return result;

            var used = new bool[list.Count];
            var headIndexes = new List<int>();   // 组头在原列表中的下标，按位序
            var slotOfItem = Enumerable.Repeat(-1, list.Count).ToList();

            // 每个已配置的组只认领一个框：在该组框内、且尚未被前面的组占用的框里取原序最靠前的
            foreach (var range in ranges)
            {
                if (range == null || !range.IsEnabled) continue;

                int slot = result.SlotCount;
                result.SlotCount++;
                bool hit = false;

                for (int i = 0; i < list.Count; i++)
                {
                    if (used[i]) continue;

                    // 用框中心判定：与界面上"圆圈套住哪个框"是同一个点
                    double x = BoxSorter.CenterX(list[i]);
                    double y = BoxSorter.CenterY(list[i]);
                    if (!range.Contains(x, y)) continue;

                    used[i] = true;
                    hit = true;
                    headIndexes.Add(i);
                    slotOfItem[i] = slot;
                    break;
                }

                // 框里没目标也要占住这一位，保证 P2 的框不会被顶到第 1 位
                result.SlotHit.Add(hit);
            }

            // 组头按位序排在前，其余框保持原排序接在后面
            var ordered = new List<Boxes>(list.Count);
            var orderedSlot = new List<int>(list.Count);
            foreach (int index in headIndexes)
            {
                ordered.Add(list[index]);
                orderedSlot.Add(slotOfItem[index]);
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (used[i]) continue;
                ordered.Add(list[i]);
                orderedSlot.Add(-1);
            }

            result.Items = ordered;
            result.SlotOfItem = orderedSlot;
            return result;
        }

        /// <summary>
        /// 输出位序列：先逐位（P1..PN，空位记 -1），再按原顺序接上其余项。
        /// 返回值里的元素是排好序列表的下标，-1 表示该位本帧没有目标（调用方输出 0）。
        /// </summary>
        /// <param name="slotMap">每个输出位命中的下标（-1 = 空位），来自 <see cref="RangeSlotResult"/></param>
        /// <param name="itemCount">元素总数</param>
        /// <param name="itemOutputIndex">
        /// 与排好序列表等长：每个元素在输出数组里的位置，供界面画 #序号 用。
        /// 必须和输出的数组下标一致，否则图上序号会和 PLC 拿到的数据错位。
        /// </param>
        public static List<int> BuildOutputIndexes(IList<int> slotMap, int itemCount, out int[] itemOutputIndex)
        {
            if (itemCount < 0) itemCount = 0;

            var indexes = new List<int>();
            var used = new bool[itemCount];

            if (slotMap != null)
            {
                foreach (int index in slotMap)
                {
                    bool valid = index >= 0 && index < itemCount;
                    if (valid) used[index] = true;
                    indexes.Add(valid ? index : -1);
                }
            }

            // 其余元素：保持传入顺序（调用方已按基础规则排好），跳过被 P 点占用的
            for (int i = 0; i < itemCount; i++)
            {
                if (used[i]) continue;
                indexes.Add(i);
            }

            itemOutputIndex = new int[itemCount];
            for (int p = 0; p < indexes.Count; p++)
            {
                if (indexes[p] >= 0) itemOutputIndex[indexes[p]] = p;
            }
            return indexes;
        }

        /// <summary>把输出位序列映射成元素列表（空位为 null / default），数组输出都基于它。</summary>
        public static List<T> MapOutput<T>(IList<T> items, IList<int> outputIndexes) where T : class
        {
            var list = new List<T>(outputIndexes.Count);
            foreach (int index in outputIndexes)
            {
                list.Add(index >= 0 && items != null && index < items.Count ? items[index] : null);
            }
            return list;
        }
    }
}
