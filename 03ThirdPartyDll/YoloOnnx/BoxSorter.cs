using System;
using System.Collections.Generic;
using System.Linq;

namespace YoloOnnx
{
    /// <summary>
    /// 检测框排序。
    ///
    /// 为什么需要：检测结果天然按置信度排，而置信度和空间位置无关，
    /// 同一个料盘每帧的框顺序都可能不同。机械手/下游按 X[0] 取料就会「随机跳」。
    /// 按行/列重排后，第 1 个框永远是左上角那颗，取料顺序可复现。
    ///
    /// 放在库层而不是插件层，是为了能脱离 WPF/Halcon 单独测试——
    /// 排序错了产线上会取错料，这类逻辑必须可回归。
    /// </summary>
    public static class BoxSorter
    {
        /// <summary>置信度降序（保持推理库原始顺序）。</summary>
        public const string ByConfidence = "置信度降序";

        /// <summary>行优先：从上到下成行，行内从左到右。</summary>
        public const string ByRowAsc = "行优先(左→右)";

        /// <summary>行优先：从上到下成行，行内从右到左。</summary>
        public const string ByRowDesc = "行优先(右→左)";

        /// <summary>
        /// 行优先：先按 Y **从大到小**分行（画面从下往上），行内按 X 从小到大。
        ///
        /// 对应现场说法「优先 Y 降序，其次 X 升序」。
        /// 图像坐标里 Y 向下增大，所以 Y 降序 = 从画面底部往顶部扫。
        /// </summary>
        public const string ByRowBottomUp = "行优先(下→上)";

        /// <summary>行优先蛇形：相邻行方向相反（弓字形），适合机械手减少空行程。</summary>
        public const string ByRowSerpentine = "行优先(蛇形)";

        /// <summary>列优先：从左到右成列，列内从上到下。</summary>
        public const string ByColAsc = "列优先(上→下)";

        /// <summary>列优先：从右到左成列，列内从上到下。</summary>
        public const string ByColRightLeft = "列优先(右→左)";

        /// <summary>仅按左边界 X 升序。</summary>
        public const string ByXAsc = "X升序";

        /// <summary>仅按上边界 Y 升序。</summary>
        public const string ByYAsc = "Y升序";

        /// <summary>全部模式，顺序即界面下拉框顺序。</summary>
        public static List<string> AllModes => new List<string>
        {
            ByConfidence,
            ByRowAsc,
            ByRowDesc,
            ByRowBottomUp,
            ByRowSerpentine,
            ByColAsc,
            ByColRightLeft,
            ByXAsc,
            ByYAsc,
        };

        /// <summary>
        /// 按指定模式重排，返回新列表（不改入参顺序）。
        /// 未知模式一律退回原顺序，绝不抛异常——排序配置写错不该让检测判失败。
        /// </summary>
        /// <param name="tolerance">
        /// 行/列分组容差（像素）。**≤0 表示自动**：按框高中位数 × <see cref="AutoToleranceRatio"/> 推算。
        /// 自动的意义在于同一个工程换相机（分辨率从 640 变到 5000）时不用重算像素值。
        /// </param>
        public static List<Boxes> Sort(IEnumerable<Boxes> boxes, string mode, double tolerance)
        {
            var list = boxes == null ? new List<Boxes>() : boxes.Where(b => b != null).ToList();
            if (list.Count <= 1) return list;

            double tol = tolerance > 0 ? tolerance : AutoTolerance(list, mode);

            switch (mode)
            {
                case ByXAsc:
                    return list.OrderBy(Left).ToList();

                case ByYAsc:
                    return list.OrderBy(Top).ToList();

                case ByRowAsc:
                    return SortByRows(list, tol, false, false, false);

                case ByRowDesc:
                    return SortByRows(list, tol, true, false, false);

                case ByRowBottomUp:
                    // Y 降序分行，行内 X 升序
                    return SortByRows(list, tol, false, false, true);

                case ByRowSerpentine:
                    return SortByRows(list, tol, false, true, false);

                case ByColAsc:
                    return SortByColumns(list, tol, false);

                case ByColRightLeft:
                    return SortByColumns(list, tol, true);

                default:
                    return list;
            }
        }

        /// <summary>
        /// 自动容差：框高中位数 × 0.6。
        ///
        /// 选 0.6 的理由：容差本质是「同一行允许的高低差」。零件本身高度 H，
        /// 同一行里因检测框抖动产生的 Y 偏差通常远小于 H/2；相邻两行的间距
        /// 一般也大于 H（否则水平框会互相重叠）。0.6H 落在两者之间，
        /// 既能吸住抖动，又不会把相邻两行并成一行。
        /// </summary>
        public const double AutoToleranceRatio = 0.6;

        private static double AutoTolerance(List<Boxes> boxes, string mode)
        {
            var sizes = boxes.Select(b => mode == ByColAsc ? b.Width : b.Height)
                             .Where(v => v > 0)
                             .OrderBy(v => v)
                             .ToList();

            double median = sizes.Count > 0 ? sizes[sizes.Count / 2] : 32;
            double tol = median * AutoToleranceRatio;
            return tol < 1 ? 1 : tol;
        }

        /// <summary>
        /// 行优先：先按 Y 聚成行，行内按 X 排。
        ///
        /// 关键在「什么算同一行」：精确按 Y 排序会让一行里轻微高低差的零件
        /// 交错成 A1 B1 A2 B2。所以按容差分行——与行首 Y 差在容差内即归入该行。
        /// 容差建议取一个零件高度的一半左右。
        /// </summary>
        /// <param name="xDescending">行内是否从右往左</param>
        /// <param name="serpentine">相邻行方向是否交替（蛇形）</param>
        /// <param name="yDescending">
        /// true = 先按 Y 从大到小分行（画面由下往上扫）。
        /// 图像坐标 Y 向下增大，所以「Y 降序」= 底部那一行先出。
        /// </param>
        private static List<Boxes> SortByRows(List<Boxes> boxes, double tol,
                                              bool xDescending, bool serpentine, bool yDescending)
        {
            var byY = yDescending
                ? boxes.OrderByDescending(CenterY).ToList()
                : boxes.OrderBy(CenterY).ToList();

            var result = new List<Boxes>(byY.Count);
            var row = new List<Boxes>();

            double rowAnchor = 0;
            int rowIndex = 0;

            foreach (var b in byY)
            {
                if (row.Count == 0)
                {
                    rowAnchor = CenterY(b);
                    row.Add(b);
                    continue;
                }

                // 方向统一成「离行首有多远」，这样降序时容差判断不会反号
                double dy = yDescending ? rowAnchor - CenterY(b) : CenterY(b) - rowAnchor;
                if (dy <= tol)
                {
                    row.Add(b);
                    continue;
                }

                FlushRow(result, row, xDescending, serpentine, rowIndex++);
                row.Clear();
                rowAnchor = CenterY(b);
                row.Add(b);
            }
            FlushRow(result, row, xDescending, serpentine, rowIndex);

            return result;
        }

        private static void FlushRow(List<Boxes> result, List<Boxes> row,
                                     bool xDescending, bool serpentine, int rowIndex)
        {
            if (row.Count == 0) return;

            // 蛇形：奇数行反向
            bool desc = serpentine ? (rowIndex % 2 == 1) : xDescending;

            result.AddRange(desc
                ? row.OrderByDescending(Left)
                : row.OrderBy(Left));
        }

        /// <summary>列优先：先把 X 聚成列，列内按 Y 排。适合竖向摆料 / 流水线沿 Y 方向。</summary>
        /// <param name="xDescending">true = 列从右到左（X 降序）</param>
        private static List<Boxes> SortByColumns(List<Boxes> boxes, double tol, bool xDescending)
        {
            var byX = xDescending
                ? boxes.OrderByDescending(CenterX).ToList()
                : boxes.OrderBy(CenterX).ToList();
            var result = new List<Boxes>(byX.Count);
            var col = new List<Boxes>();

            double colAnchor = 0;

            foreach (var b in byX)
            {
                if (col.Count == 0)
                {
                    colAnchor = CenterX(b);
                    col.Add(b);
                    continue;
                }

                double dx = xDescending ? colAnchor - CenterX(b) : CenterX(b) - colAnchor;
                if (dx <= tol)
                {
                    col.Add(b);
                    continue;
                }

                result.AddRange(col.OrderBy(Top));
                col.Clear();
                colAnchor = CenterX(b);
                col.Add(b);
            }
            result.AddRange(col.OrderBy(Top));

            return result;
        }

        /// <summary>
        /// 外接框左边界。
        /// OBB 的 b.X 是旋转框中心，直接减 Width/2 得到的是「未旋转时的左边」，
        /// 不是屏幕上的最左点。有角点时取角点最小 x，下游做 ROI 才对。
        /// </summary>
        public static double Left(Boxes b)
        {
            if (b.Corners != null && b.Corners.Length >= 8)
            {
                double min = double.MaxValue;
                for (int i = 0; i < 8; i += 2) min = Math.Min(min, b.Corners[i]);
                return min;
            }
            return b.X - b.Width / 2.0;
        }

        /// <summary>外接框上边界（OBB 同上，取角点最小 y）。</summary>
        public static double Top(Boxes b)
        {
            if (b.Corners != null && b.Corners.Length >= 8)
            {
                double min = double.MaxValue;
                for (int i = 1; i < 8; i += 2) min = Math.Min(min, b.Corners[i]);
                return min;
            }
            return b.Y - b.Height / 2.0;
        }

        /// <summary>框中心 X（有角点时用四点均值，旋转后仍准确）。</summary>
        public static double CenterX(Boxes b)
        {
            if (b.Corners != null && b.Corners.Length >= 8)
            {
                return (b.Corners[0] + b.Corners[2] + b.Corners[4] + b.Corners[6]) / 4.0;
            }
            return b.X;
        }

        /// <summary>框中心 Y。</summary>
        public static double CenterY(Boxes b)
        {
            if (b.Corners != null && b.Corners.Length >= 8)
            {
                return (b.Corners[1] + b.Corners[3] + b.Corners[5] + b.Corners[7]) / 4.0;
            }
            return b.Y;
        }
    }
}
