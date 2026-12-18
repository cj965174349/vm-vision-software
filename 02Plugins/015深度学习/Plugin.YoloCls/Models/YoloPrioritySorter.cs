using System;
using System.Collections.Generic;
using System.Linq;
using YoloOnnx;

namespace Plugin.YoloCls.Models
{
    /// <summary>
    /// 按优先级列表给检测框排序。算法与模板匹配模块的 <c>SortHelper.SortByPriorities</c> 完全同构：
    ///
    /// 1. 取当前优先级的属性值，**按值排序后相邻差 ≤ 容差**的归为同一档（分水岭分组）；
    /// 2. 每一档内部交给下一级优先级再排（递归）；
    /// 3. 各档之间按当前优先级的方向（ASC/DESC）排列，展开即结果。
    ///
    /// 这与「先按 Y 收集成行，行内再按 X」是同一个意思，但用「相邻差」而不是「离行首多远」判断，
    /// 好处是行与行之间的间距不必均匀 —— 料盘阵列常见的"某一行偏了几十像素"不会把后面的行整片错位。
    ///
    /// 为什么要独立成静态类：排序错了现场会取错料，这类逻辑必须能脱离 WPF/Halcon 单测。
    /// 注意 <see cref="Boxes.Corners"/> 为 OBB 角点，X/Y 一律取中心点（与输出口径一致）。
    /// </summary>
    public static class YoloPrioritySorter
    {
        /// <summary>
        /// 按优先级列表排序，返回新列表（不改入参顺序）。
        /// 列表为空或只有 1 个框时原样返回 —— 排序配置写错绝不能让检测判失败。
        /// </summary>
        /// <param name="boxes">待排序的框</param>
        /// <param name="priorities">优先级列表，按界面从上到下的顺序</param>
        /// <param name="serpentine">
        /// 蛇形（弓字形）：第一级分出来的各档（通常就是各行）内部，
        /// 相邻两档的次级方向相反，减少下游空行程。
        /// </param>
        public static List<Boxes> Sort(IEnumerable<Boxes> boxes, IList<YoloSortItem> priorities,
                                       bool serpentine = false)
        {
            var list = boxes == null ? new List<Boxes>() : boxes.Where(b => b != null).ToList();
            if (list.Count <= 1) return list;

            var items = (priorities ?? new List<YoloSortItem>())
                .Where(p => p != null && !string.IsNullOrEmpty(p.Property))
                .ToList();
            if (items.Count == 0) return list;

            try
            {
                return SortCore(list, items, 0, false, serpentine);
            }
            catch
            {
                // 任何意外都退回原顺序：宁可顺序跟老版本一样，也不要让整帧检测报错
                return list;
            }
        }

        /// <summary>
        /// 递归排序。
        /// </summary>
        /// <param name="level">当前处理第几级优先级</param>
        /// <param name="reverse">本档的整体方向是否翻转（蛇形时由上一级传入）</param>
        private static List<Boxes> SortCore(List<Boxes> items, List<YoloSortItem> ps,
                                            int level, bool reverse, bool serpentine)
        {
            if (items.Count <= 1 || level >= ps.Count) return items;

            var priority = ps[level];
            string prop = priority.Property;

            bool asc = !string.Equals(priority.SortMode, YoloSortProps.Desc, StringComparison.OrdinalIgnoreCase);
            if (reverse) asc = !asc;

            double tol = ResolveTolerance(items, prop, priority.Tolerance, priority.AutoTolerance);

            // 先按值排序，再按「相邻差 ≤ 容差」切成若干档。
            // 值一并缓存，避免 OBB 的 CenterX/CenterY 在比较里被反复计算成千上万次。
            var pairs = items
                .Select(b => new KeyValuePair<Boxes, double>(b, ValueOf(b, prop)))
                .OrderBy(kv => kv.Value)
                .ToList();

            var groups = new List<List<Boxes>>();
            var current = new List<Boxes> { pairs[0].Key };
            double previous = pairs[0].Value;

            for (int i = 1; i < pairs.Count; i++)
            {
                double value = pairs[i].Value;
                if (value - previous <= tol)
                {
                    current.Add(pairs[i].Key);
                }
                else
                {
                    groups.Add(current);
                    current = new List<Boxes> { pairs[i].Key };
                }
                previous = value;
            }
            groups.Add(current);

            // 每档内部交给下一级优先级。蛇形只对第一级分出来的档生效：
            // 第 2、4、6…档（0 起为奇数）的次级方向翻转。
            var sortedGroups = new List<List<Boxes>>(groups.Count);
            for (int i = 0; i < groups.Count; i++)
            {
                bool flipNext = serpentine && level == 0 && (i % 2 == 1);
                sortedGroups.Add(SortCore(groups[i], ps, level + 1, flipNext, serpentine));
            }

            // 档与档之间按当前级的方向排，组内顺序已经是递归结果（稳定，不再打乱）
            IEnumerable<List<Boxes>> ordered = asc
                ? sortedGroups.OrderBy(g => ValueOf(g[0], prop))
                : sortedGroups.OrderByDescending(g => ValueOf(g[0], prop));

            return ordered.SelectMany(g => g).ToList();
        }

        /// <summary>
        /// 容差的实际取值，口径与模板匹配的 <c>SortModel.Tolerance</c> 完全一致：
        /// **填了正数就用它；填 0（或留空）按 1px 处理，即"精确比较"**。
        ///
        /// 之前这里是"填 0 就按框宽/高中位数 × 0.6 自动推算"，两个模块同一份排序规则、
        /// 同样的数字却得到完全不同的结果，现场只能记两套口径 —— 现在统一成模板匹配的写法。
        ///
        /// <paramref name="autoTolerance"/> 只服务于老配方迁移：升级前容差 0 的含义是"自动"，
        /// 迁移时打上这个标记，老配方升级后顺序不变。现场新建/手改的优先级不会有这个标记。
        /// </summary>
        public static double ResolveTolerance(IList<Boxes> items, string property, double configured,
                                              bool autoTolerance = false)
        {
            if (configured > 0) return configured;

            // 老配方的"自动"：只有位置类属性才按框尺寸推算。
            // 宽/高本身就是尺寸，用它自己 ×0.6 当容差几乎不会分档（等于没排序），一律按 1px。
            if (autoTolerance && IsPixelDistance(property) && !IsSelfSize(property))
            {
                bool byWidth = IsHorizontal(property);
                var sizes = (items ?? new List<Boxes>())
                    .Select(b => byWidth ? b.Width : b.Height)
                    .Where(v => v > 0)
                    .OrderBy(v => v)
                    .ToList();

                double median = sizes.Count > 0 ? sizes[sizes.Count / 2] : 32;
                double tol = median * BoxSorter.AutoToleranceRatio;
                return tol < 1 ? 1 : tol;
            }

            return 1;
        }

        /// <summary>属性本身就是框的尺寸（宽/高）——不能用它自己推算容差。</summary>
        private static bool IsSelfSize(string property)
        {
            return property == YoloSortProps.Width || property == YoloSortProps.Height;
        }

        /// <summary>该属性是不是"横向"的（决定自动容差取宽度还是高度）。</summary>
        private static bool IsHorizontal(string property)
        {
            return property == YoloSortProps.CenterX
                || property == YoloSortProps.Left
                || property == YoloSortProps.Width;
        }

        /// <summary>该属性是不是像素距离量（只有这些才适合"按框尺寸自动推算容差"）。</summary>
        private static bool IsPixelDistance(string property)
        {
            return property == YoloSortProps.CenterX
                || property == YoloSortProps.CenterY
                || property == YoloSortProps.Left
                || property == YoloSortProps.Top
                || property == YoloSortProps.Width
                || property == YoloSortProps.Height;
        }

        /// <summary>
        /// 取框的属性值。未知属性返回 0（全体相同 → 保持原顺序），
        /// 绝不用反射：属性名来自界面下拉框，写错时应该"不排序"而不是抛异常。
        /// </summary>
        public static double ValueOf(Boxes b, string property)
        {
            if (b == null) return 0;

            switch (property)
            {
                case YoloSortProps.CenterX: return BoxSorter.CenterX(b);
                case YoloSortProps.CenterY: return BoxSorter.CenterY(b);
                case YoloSortProps.Left: return BoxSorter.Left(b);
                case YoloSortProps.Top: return BoxSorter.Top(b);
                case YoloSortProps.Width: return b.Width;
                case YoloSortProps.Height: return b.Height;
                case YoloSortProps.Confidence: return b.Confidence;
                case YoloSortProps.Angle: return b.Angle * 180.0 / Math.PI;
                case YoloSortProps.LabelId: return b.LabelId;
                default: return 0;
            }
        }

        /// <summary>
        /// 老配方（只有「输出排序」下拉 + 行列容差）迁移成等价优先级列表。
        ///
        /// 界面从下拉框换成优先级列表后，现场已保存的配方反序列化出来只有 <c>SortMode</c> 字符串，
        /// 新列表为空。这里把老模式的语义翻成两级优先级，打开就是原来那个顺序，不需要重新配。
        /// 蛇形单独用 <paramref name="serpentine"/> 表示（优先级列表本身表达不了交替方向）。
        /// </summary>
        /// <param name="legacyMode">老下拉框的字符串</param>
        /// <param name="legacyTolerance">老的行列容差（0 = 自动）</param>
        public static List<YoloSortItem> FromLegacyMode(string legacyMode, double legacyTolerance,
                                                        out bool serpentine)
        {
            serpentine = false;
            double tol = legacyTolerance > 0 ? legacyTolerance : 0;

            switch (legacyMode)
            {
                case BoxSorter.ByConfidence:
                    return MakeItems(YoloSortProps.Confidence, YoloSortProps.Desc, tol);

                case BoxSorter.ByRowDesc:
                    return MakeItems(YoloSortProps.CenterY, YoloSortProps.Asc, tol,
                                     YoloSortProps.CenterX, YoloSortProps.Desc, tol);

                case BoxSorter.ByRowBottomUp:
                    return MakeItems(YoloSortProps.CenterY, YoloSortProps.Desc, tol,
                                     YoloSortProps.CenterX, YoloSortProps.Asc, tol);

                case BoxSorter.ByRowSerpentine:
                    // 行序从上到下，行内方向交替 —— 交替靠 serpentine 开关表达
                    serpentine = true;
                    return MakeItems(YoloSortProps.CenterY, YoloSortProps.Asc, tol,
                                     YoloSortProps.CenterX, YoloSortProps.Asc, tol);

                case BoxSorter.ByColAsc:
                    return MakeItems(YoloSortProps.CenterX, YoloSortProps.Asc, tol,
                                     YoloSortProps.CenterY, YoloSortProps.Asc, tol);

                case BoxSorter.ByColRightLeft:
                    return MakeItems(YoloSortProps.CenterX, YoloSortProps.Desc, tol,
                                     YoloSortProps.CenterY, YoloSortProps.Asc, tol);

                case BoxSorter.ByXAsc:
                    // 老模式是按左边界排的，不是中心点
                    return MakeItems(YoloSortProps.Left, YoloSortProps.Asc, tol);

                case BoxSorter.ByYAsc:
                    return MakeItems(YoloSortProps.Top, YoloSortProps.Asc, tol);

                default:
                    // 行优先(左→右) 及任何未知值
                    return MakeItems(YoloSortProps.CenterY, YoloSortProps.Asc, tol,
                                     YoloSortProps.CenterX, YoloSortProps.Asc, tol);
            }
        }

        private static List<YoloSortItem> MakeItems(string property, string mode, double tolerance)
        {
            return new List<YoloSortItem> { NewLegacyItem(property, mode, tolerance) };
        }

        private static List<YoloSortItem> MakeItems(string property1, string mode1, double tolerance1,
                                                    string property2, string mode2, double tolerance2)
        {
            return new List<YoloSortItem>
            {
                NewLegacyItem(property1, mode1, tolerance1),
                NewLegacyItem(property2, mode2, tolerance2)
            };
        }

        /// <summary>
        /// 造一条由老配方迁移来的优先级。
        /// 老配方容差 0 的含义是"自动"，这里打上 <see cref="YoloSortItem.AutoTolerance"/>，
        /// 让升级后的顺序与升级前完全一致；老配方填了正数的直接沿用那个数值。
        /// </summary>
        private static YoloSortItem NewLegacyItem(string property, string mode, double tolerance)
        {
            var item = new YoloSortItem
            {
                Property = property,
                SortMode = mode,
                Tolerance = tolerance,
            };
            item.AutoTolerance = tolerance <= 0;
            return item;
        }
    }
}
