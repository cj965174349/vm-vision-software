using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace Plugin.Matching.Model
{
    public static class SortHelper
    {
        public static IEnumerable<T> SortByPrioritiesV1<T>(IEnumerable<T> items, IEnumerable<SortModel> priorities)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (priorities == null) throw new ArgumentNullException(nameof(priorities));

            IOrderedEnumerable<T> orderedItems = null;

            foreach (var priority in priorities)
            {
                // 动态获取序列中当前排序属性的最小值
                double baseValue = items
                    .Select(item =>
                    {
                        var propInfo = typeof(T).GetField(priority.Property);
                        if (propInfo == null)
                            throw new ArgumentException(
                                $"Property {priority.Property} does not exist on type {typeof(T)}.");

                        var value = propInfo.GetValue(item);
                        return value is double dValue ? dValue : 0.0;
                    })
                    .Min();

                Func<T, object> keySelector = item =>
                {
                    var propInfo = typeof(T).GetField(priority.Property);
                    if (propInfo == null)
                        throw new ArgumentException(
                            $"Property {priority.Property} does not exist on type {typeof(T)}.");

                    var value = propInfo.GetValue(item);

                    // 使用容差计算（若有）
                    if (priority.Tolerance > 0 && value is double dValue)
                    {
                        // 以序列最小值作为基础值
                        return Math.Floor((dValue - baseValue) / priority.Tolerance);
                    }

                    return value;
                };

                if (priority.SortMode.Equals("ASC", StringComparison.OrdinalIgnoreCase))
                {
                    orderedItems = orderedItems == null
                        ? items.OrderBy(keySelector)
                        : orderedItems.ThenBy(keySelector);
                }
                else if (priority.SortMode.Equals("DESC", StringComparison.OrdinalIgnoreCase))
                {
                    orderedItems = orderedItems == null
                        ? items.OrderByDescending(keySelector)
                        : orderedItems.ThenByDescending(keySelector);
                }
            }

            return orderedItems ?? items;
        }
        
        public static IEnumerable<T> SortByPriorities<T>(IEnumerable<T> items, IEnumerable<SortModel> priorities)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (priorities == null) throw new ArgumentNullException(nameof(priorities));

            var priorityList = priorities.ToList();
            return GroupAndSort(items, priorityList, 0);
        }

        /// <summary>
        /// 按坐标范围指定前几个输出位的排序结果。
        /// </summary>
        public class RangeHeadResult<T>
        {
            /// <summary>排好序的全部匹配点（不包含空位占位）</summary>
            public List<T> Items { get; set; } = new List<T>();

            /// <summary>
            /// 与 <see cref="Items"/> 一一对应：该点被第几个输出位认领（0 起）。
            /// -1 表示它不是组头，只是按优先级排在后面的点。
            /// </summary>
            public List<int> SlotOfItem { get; set; } = new List<int>();

            /// <summary>
            /// 参与输出的位数 = 已配置范围的组数。每个已配置组固定占一个输出位，
            /// 框里没点时该位留空 —— 由调用方输出 0，不能让后面的组顶上来。
            /// </summary>
            public int SlotCount { get; set; }

            /// <summary>每个输出位是否认领到了点（长度 = SlotCount，供界面画框时提示）</summary>
            public List<bool> SlotHit { get; set; } = new List<bool>();
        }

        /// <summary>
        /// 输出顺序中的一行：先按输出位（P1/P2/P3）逐位展开，再接其余匹配点。
        /// 界面表格用它来保证「第几行」与「输出数组第几个」完全对应。
        /// </summary>
        public class OutputOrderRow
        {
            /// <summary>输出位下标（0 起）。-1 表示这一行是排在 P 点之后的其余匹配点</summary>
            public int Slot { get; set; } = -1;

            /// <summary>匹配点集合（_matchCoords）中的下标。-1 表示该输出位没有命中，输出 0</summary>
            public int ItemIndex { get; set; } = -1;

            /// <summary>这一行是不是空位（该范围内没有结果）</summary>
            public bool IsEmpty => ItemIndex < 0;
        }

        /// <summary>
        /// 按输出顺序展开匹配点：先 P1、P2……逐位输出（框里没点也保留一行空位），
        /// 再按原优先级顺序接上其余点。展开后的顺序与 AddOutputParams 输出的
        /// X/Y/Deg/Score 数组下标严格一致 —— 表格行号就是输出数组下标，便于现场核对。
        /// </summary>
        /// <param name="slotMap">每个输出位命中的匹配点下标（-1 = 空位），来自 <see cref="RangeHeadResult{T}"/></param>
        /// <param name="itemCount">匹配点总数</param>
        public static List<OutputOrderRow> BuildOutputOrder(IList<int> slotMap, int itemCount)
        {
            var rows = new List<OutputOrderRow>();
            if (itemCount < 0) itemCount = 0;

            var used = new bool[itemCount];
            if (slotMap != null)
            {
                for (int slot = 0; slot < slotMap.Count; slot++)
                {
                    int index = slotMap[slot];
                    bool valid = index >= 0 && index < itemCount;
                    if (valid) used[index] = true;
                    rows.Add(new OutputOrderRow { Slot = slot, ItemIndex = valid ? index : -1 });
                }
            }

            // 其余点：保持传入顺序（调用方已按优先级排好），跳过被 P 点占用的
            for (int i = 0; i < itemCount; i++)
            {
                if (used[i]) continue;
                rows.Add(new OutputOrderRow { Slot = -1, ItemIndex = i });
            }

            return rows;
        }

        /// <summary>
        /// 按坐标范围指定前几个输出位：P1 范围内原序最靠前的点放到输出第 1 位，
        /// P2 放到第 2 位，P3 放到第 3 位；其余点（各组框内剩下的、以及三个框都不在的）
        /// 保持传入顺序接在后面 —— 传入前先按 SortModels 排好，所以"剩余"仍是旧规则的结果。
        /// 未配置范围的组跳过（不占位）；配置了范围但框里没点的组仍然占位，由调用方输出 0。
        /// </summary>
        /// <param name="items">已按优先级排好序的匹配点</param>
        /// <param name="ranges">分组范围（P1/P2/P3），未配置的组自动跳过</param>
        public static RangeHeadResult<T> SortByRangeHeads<T>(IEnumerable<T> items, IList<OutputRangeModel> ranges)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));

            var list = items.ToList();
            var result = new RangeHeadResult<T>
            {
                Items = list,
                SlotOfItem = Enumerable.Repeat(-1, list.Count).ToList(),
            };

            if (list.Count == 0 || ranges == null || ranges.Count == 0)
                return result;

            // 全部组都没配置范围时，保持原有排序不动
            if (!ranges.Any(r => r != null && r.IsEnabled))
                return result;

            var xField = typeof(T).GetField("X");
            var yField = typeof(T).GetField("Y");
            if (xField == null || yField == null)
                return result;

            var used = new bool[list.Count];
            var headIndexes = new List<int>();   // 组头在原列表中的下标，按位序
            var slotOfItem = Enumerable.Repeat(-1, list.Count).ToList();

            // 每个已配置的组只认领一个点：在该组框内、且尚未被前面的组占用的点里取原序最靠前的
            foreach (var range in ranges)
            {
                if (range == null || !range.IsEnabled) continue;

                int slot = result.SlotCount;
                result.SlotCount++;
                bool hit = false;

                for (int i = 0; i < list.Count; i++)
                {
                    if (used[i]) continue;

                    double x = Convert.ToDouble(xField.GetValue(list[i]));
                    double y = Convert.ToDouble(yField.GetValue(list[i]));
                    if (!range.Contains(x, y)) continue;

                    used[i] = true;
                    hit = true;
                    headIndexes.Add(i);
                    slotOfItem[i] = slot;
                    break;
                }

                // 框里没点也要占住这一位，保证 P2 的点不会被顶到第 1 位
                result.SlotHit.Add(hit);
            }

            // 组头按位序排在前，其余点保持原优先级顺序接在后面
            var ordered = new List<T>(list.Count);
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

        private static IEnumerable<T> GroupAndSort<T>(IEnumerable<T> items, List<SortModel> priorities, int priorityIndex)
        {
            if (priorityIndex >= priorities.Count)
                return items;

            var priority = priorities[priorityIndex];
            FieldInfo propertyCache = typeof(T).GetField(priority.Property);
            if (propertyCache == null)
            {
                throw new ArgumentException($"Property '{priority.Property}' does not exist on type '{typeof(T).Name}'.");
            }

            // 按当前优先级的容差进行分水岭分组
            var sortedByProperty = items.OrderBy(item => (double)propertyCache.GetValue(item)).ToList();
            var toleranceGroups = new List<List<T>>();
            var currentGroup = new List<T> { sortedByProperty.First() };

            for (int i = 1; i < sortedByProperty.Count; i++)
            {
                var previousValue = (double)propertyCache.GetValue(sortedByProperty[i - 1]);
                var currentValue = (double)propertyCache.GetValue(sortedByProperty[i]);

                if (currentValue - previousValue <= priority.Tolerance)
                {
                    currentGroup.Add(sortedByProperty[i]);
                }
                else
                {
                    toleranceGroups.Add(currentGroup);
                    currentGroup = new List<T> { sortedByProperty[i] };
                }
            }

            // 添加最后一个组
            toleranceGroups.Add(currentGroup);
            
            

            // 递归处理下一个优先级
            var groupedAndSorted = toleranceGroups.Select(group =>
                GroupAndSort(group, priorities, priorityIndex + 1));
            

            // 展开所有分组并按当前优先级排序
            return priority.SortMode.Equals("ASC", StringComparison.OrdinalIgnoreCase)
                ? groupedAndSorted.OrderBy(g=>propertyCache.GetValue(g.First())).SelectMany(g => g)
                : groupedAndSorted.OrderByDescending(g=>propertyCache.GetValue(g.First())).SelectMany(g => g);
        }
    }


}

