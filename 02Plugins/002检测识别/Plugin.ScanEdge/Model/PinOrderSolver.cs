using System;
using System.Collections.Generic;
using System.Linq;
using Plugin.Matching.Model;

namespace Plugin.ScanEdge.Model
{
    /// <summary>
    /// 绘制排序用的引脚点（图像坐标）
    /// </summary>
    public class PinOrderPoint
    {
        /// <summary>中心X（图像列坐标）</summary>
        public double X { get; set; }

        /// <summary>中心Y（图像行坐标）</summary>
        public double Y { get; set; }

        public PinOrderPoint() { }

        public PinOrderPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// 绘制排序的计算结果
    /// </summary>
    public class PinOrderSolution
    {
        /// <summary>是否计算成功</summary>
        public bool Valid { get; set; }

        /// <summary>失败原因（Valid=false 时有效）</summary>
        public string Message { get; set; }

        /// <summary>优先级 1</summary>
        public SortModel Primary { get; set; }

        /// <summary>优先级 2</summary>
        public SortModel Secondary { get; set; }

        /// <summary>估算的引脚像素间距（相邻两引脚的最小距离）</summary>
        public double PinPitch { get; set; }

        /// <summary>参与计算的绘制点数</summary>
        public int PointCount { get; set; }
    }

    /// <summary>
    /// 由「手动绘制的引脚顺序」反算排序参数：
    ///   - XY 优先级（哪个轴先分层、每层内按哪个轴走，以及升/降序）
    ///   - 每个优先级的分层容差（取「二分之一的引脚像素间距」）
    ///
    /// 判定思路：枚举 8 种候选规则，用生产用的排序算法（SortHelper）对绘制点排序，
    /// 谁的排序结果与用户绘制顺序最一致，就采用谁。这样算出来的参数与运行时的
    /// 实际排序行为_完全一致_，不会出现「算一套、跑一套」。
    /// </summary>
    public static class PinOrderSolver
    {
        /// <summary>绘制点上限（两两求距离是 O(n²)，手动绘制远小于该值）</summary>
        private const int MaxPointCount = 1500;

        /// <summary>
        /// 由绘制顺序求解排序参数。
        /// </summary>
        /// <param name="drawnPoints">用户按实际顺序点击得到的引脚点（图像坐标）</param>
        public static PinOrderSolution Solve(IList<PinOrderPoint> drawnPoints)
        {
            var result = new PinOrderSolution();
            if (drawnPoints == null || drawnPoints.Count < 2)
            {
                result.Message = "至少需要在图像上绘制 2 个引脚点";
                return result;
            }

            var points = drawnPoints.Take(MaxPointCount).ToList();
            result.PointCount = points.Count;

            // 1. 引脚像素间距：每个点到最近邻点距离的中位数（抗个别点画偏）
            double pitch = EstimatePitch(points);
            if (!(pitch > 1e-6))
            {
                result.Message = "绘制点过于集中，无法估算引脚间距，请放大图像后重新绘制";
                return result;
            }
            result.PinPitch = pitch;

            // 2. 每个轴的容差 = 二分之一该轴相邻层间距
            double toleranceX = AxisTolerance(points.Select(p => p.X).ToList(), pitch);
            double toleranceY = AxisTolerance(points.Select(p => p.Y).ToList(), pitch);

            int levelsX = CountLevels(points.Select(p => p.X).ToList(), pitch * 0.5);
            int levelsY = CountLevels(points.Select(p => p.Y).ToList(), pitch * 0.5);

            // 3. 枚举候选规则，用生产排序算法打分
            var primaryAxes = new[] { "Y", "X" };   // 平手时优先按行（Y）分层，引脚阵列最常见
            var modes = new[] { "ASC", "DESC" };

            PinOrderSolution best = null;
            int bestScore = -1;
            int bestLevels = int.MaxValue;

            foreach (var primaryAxis in primaryAxes)
            {
                string secondaryAxis = primaryAxis == "Y" ? "X" : "Y";
                int primaryLevels = primaryAxis == "Y" ? levelsY : levelsX;
                double primaryTolerance = primaryAxis == "Y" ? toleranceY : toleranceX;
                double secondaryTolerance = primaryAxis == "Y" ? toleranceX : toleranceY;

                foreach (var primaryMode in modes)
                {
                    foreach (var secondaryMode in modes)
                    {
                        var rule = new List<SortModel>
                        {
                            new SortModel
                            {
                                Property = primaryAxis,
                                SortMode = primaryMode,
                                Tolerance = primaryTolerance
                            },
                            new SortModel
                            {
                                Property = secondaryAxis,
                                SortMode = secondaryMode,
                                Tolerance = secondaryTolerance
                            }
                        };

                        int score = Score(points, rule);

                        // 分数高者优先；同分时选「主层数更少」的那个轴作为优先级 1
                        // （层数少 = 真正用来分行的轴），再同分则保留先枚举到的（Y、ASC）
                        bool better = score > bestScore
                                      || (score == bestScore && primaryLevels < bestLevels);
                        if (!better) continue;

                        bestScore = score;
                        bestLevels = primaryLevels;
                        best = new PinOrderSolution
                        {
                            Valid = true,
                            PointCount = points.Count,
                            PinPitch = pitch,
                            Primary = rule[0],
                            Secondary = rule[1]
                        };
                    }
                }
            }

            if (best == null)
            {
                result.Message = "无法从绘制顺序推算出排序规则，请检查绘制顺序";
                return result;
            }

            // 备注：完全一致的顺序 / 部分一致时给出提示，便于现场判断是否画全
            int totalPairs = points.Count * (points.Count - 1) / 2;
            best.Message = bestScore >= totalPairs
                ? $"绘制顺序与推算规则完全一致（{points.Count} 点）"
                : $"绘制顺序与推算规则基本一致（{points.Count} 点，吻合度 {bestScore}/{totalPairs}）";
            return best;
        }

        /// <summary>
        /// 按给定规则排序后，与绘制顺序的一致度（有序点对数）。满分 = n*(n-1)/2
        /// </summary>
        private static int Score(IList<PinOrderPoint> points, List<SortModel> rule)
        {
            try
            {
                var sorted = SortHelper.SortByPriorities(points, rule).ToList();
                var position = new int[sorted.Count];
                for (int i = 0; i < sorted.Count; i++)
                {
                    position[i] = IndexOfReference(points, sorted[i]);
                }

                int score = 0;
                for (int i = 0; i < position.Length; i++)
                {
                    for (int j = i + 1; j < position.Length; j++)
                    {
                        if (position[i] < position[j]) score++;
                    }
                }
                return score;
            }
            catch
            {
                return -1;
            }
        }

        private static int IndexOfReference(IList<PinOrderPoint> points, PinOrderPoint target)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (ReferenceEquals(points[i], target)) return i;
            }
            // 排序算法内部会生成新序列但不会 new 对象，正常走不到这里
            for (int i = 0; i < points.Count; i++)
            {
                if (Math.Abs(points[i].X - target.X) < 1e-9 && Math.Abs(points[i].Y - target.Y) < 1e-9)
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// 估算引脚像素间距：每个点到最近邻点距离，取中位数。
        /// </summary>
        private static double EstimatePitch(IList<PinOrderPoint> points)
        {
            int n = points.Count;
            if (n < 2) return 0;

            var nearest = new List<double>(n);
            for (int i = 0; i < n; i++)
            {
                double best = double.MaxValue;
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    double dx = points[i].X - points[j].X;
                    double dy = points[i].Y - points[j].Y;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < best) best = d;
                }
                if (best > 1e-6 && best < double.MaxValue) nearest.Add(best);
            }

            if (nearest.Count == 0) return 0;
            nearest.Sort();
            return nearest[nearest.Count / 2];
        }

        /// <summary>
        /// 单轴容差 = 二分之一相邻层间距。
        /// 只有一层（该轴上所有点重合）时退化为二分之一的引脚间距。
        /// </summary>
        private static double AxisTolerance(List<double> values, double pitch)
        {
            if (values == null || values.Count < 2) return pitch * 0.5;

            var centers = ClusterCenters(values, pitch * 0.5);
            if (centers.Count < 2) return pitch * 0.5;

            double minGap = double.MaxValue;
            for (int i = 1; i < centers.Count; i++)
            {
                double gap = centers[i] - centers[i - 1];
                if (gap > 1e-6 && gap < minGap) minGap = gap;
            }
            if (!(minGap < double.MaxValue)) return pitch * 0.5;

            double tolerance = minGap * 0.5;
            // 只做兜底夹紧，不做「按最小间距等比压缩」：
            // 非方形阵列（如列距 60、行距 200）时，行方向的间距本来就远大于最小间距，
            // 若按最小间距压回去，算出来的就不是「二分之一的引脚像素间距」了。
            // 只要容差 < 相邻层间距，相邻层就不会被并成一层，不会影响排序结果。
            double lower = pitch * 0.2;
            double upper = pitch * 4.0;
            if (tolerance < lower) tolerance = lower;
            if (tolerance > upper) tolerance = upper;

            // 取整数，现场看着更像「像素间距」而不是一长串小数
            tolerance = Math.Round(tolerance);
            return tolerance < 1 ? 1 : tolerance;
        }

        private static int CountLevels(List<double> values, double eps)
        {
            if (values == null || values.Count == 0) return 0;
            return ClusterCenters(values, eps).Count;
        }

        /// <summary>
        /// 把一维坐标按 eps 聚成层，返回每层中心（升序）。
        /// 相邻值差 ≤ eps 视为同一层，用均值做层中心。
        /// </summary>
        private static List<double> ClusterCenters(List<double> values, double eps)
        {
            var centers = new List<double>();
            var sorted = values.OrderBy(v => v).ToList();
            if (sorted.Count == 0) return centers;
            if (eps <= 1e-9) eps = 1e-9;

            double sum = sorted[0];
            int count = 1;
            double last = sorted[0];

            for (int i = 1; i < sorted.Count; i++)
            {
                if (sorted[i] - last <= eps)
                {
                    sum += sorted[i];
                    count++;
                }
                else
                {
                    centers.Add(sum / count);
                    sum = sorted[i];
                    count = 1;
                }
                last = sorted[i];
            }
            centers.Add(sum / count);
            return centers;
        }
    }
}
