using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Plugin.ScanEdge.Model;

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

        private static IEnumerable<T> GroupAndSort<T>(IEnumerable<T> items, List<SortModel> priorities, int priorityIndex)
        {
            if (items == null || !items.Any())
                return items;
            if (priorityIndex >= priorities.Count)
                return items;

            var priority = priorities[priorityIndex];
            var propertyCache = typeof(T).GetProperty(priority.Property);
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

