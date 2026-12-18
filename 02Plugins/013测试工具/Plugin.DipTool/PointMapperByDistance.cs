using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Plugin.DipTool
{
    /// <summary>
    /// 引脚 / 孔位 配对（重排）算法。
    ///
    /// 说明：
    /// 1) 原实现对 n 个点使用「30 个随机起点 × 最多 100 轮 × 每轮 O(n²) 最近邻」的 ICP，
    ///    没有任何时间上限。引脚数量较多时（几百个以上）单次配对可达到十几秒甚至更久，
    ///    而插件的「执行」按钮是在界面线程同步调用 ExeModule 的，
    ///    于是整个软件长时间不响应（界面显示"未响应"）。
    /// 2) 现改为有界复杂度的实现：
    ///    · 刚体变换改用 2D Kabsch 闭式解（不再走 MathNet 的矩阵分解与内存分配），单次计算快一个数量级；
    ///    · 点数 &lt;= 7 仍走精确全排列枚举，结果与原来完全一致；
    ///    · 点数 &gt; 7 先用「绕质心极角排序 + 循环移位枚举」给出确定性的全局初始对应，
    ///      再做有限轮「刚体拟合 + 最近邻」精修；
    ///    · 整个过程受硬性时间预算约束，超预算立即返回当前最优解，绝不无限期占用界面线程。
    /// </summary>
    public class PointMapperByDistance
    {
        /// <summary>点数小于等于该值时使用精确全排列枚举（结果最优，且点数少时耗时可接受）</summary>
        public const int BruteForceThreshold = 7;

        /// <summary>点数上限，超过该数量直接放弃重排，避免超大点集把界面拖死</summary>
        public const int MaxPointCount = 2000;

        /// <summary>默认时间预算（毫秒）</summary>
        public const int DefaultTimeBudgetMs = 1200;

        #region 匹配结果

        /// <summary>配对结果与诊断信息</summary>
        public class MatchResult
        {
            /// <summary>Assignment[i] = 与 source[i] 配对的 target 索引</summary>
            public int[] Assignment = new int[0];

            /// <summary>拟合刚体变换后的平均残差（越小越好，接近 0 表示两片点形状一致）</summary>
            public double AverageResidual;

            /// <summary>拟合刚体变换后的残差总和</summary>
            public double TotalResidual;

            /// <summary>实际采用的算法</summary>
            public string Method = "";

            /// <summary>是否因为超出时间预算而提前结束</summary>
            public bool TimedOut;

            /// <summary>耗时（毫秒）</summary>
            public long ElapsedMs;

            /// <summary>提示信息</summary>
            public string Message = "";

            /// <summary>点集数量不一致 / 超限等异常说明</summary>
            public bool Valid => Assignment != null && Assignment.Length > 0;
        }

        #endregion

        #region 对外接口

        /// <summary>
        /// 获取映射关系（保持旧接口，内部改为有界实现）
        /// </summary>
        public static Dictionary<int, int> FindPointMapping(
            List<(double x, double y)> source,
            List<(double x, double y)> target)
        {
            var result = Match(source, target);
            var mapping = new Dictionary<int, int>();
            for (int i = 0; i < result.Assignment.Length; i++)
            {
                mapping[i] = result.Assignment[i];
            }
            return mapping;
        }

        /// <summary>
        /// 获取匹配点对（保持旧接口）
        /// </summary>
        public static List<((double x, double y) source, (double x, double y) target)> GetMatchedPointPairs(
            List<(double x, double y)> sourcePoints,
            List<(double x, double y)> targetPoints)
        {
            var result = Match(sourcePoints, targetPoints);
            var pairs = new List<((double x, double y), (double x, double y))>();
            for (int i = 0; i < result.Assignment.Length; i++)
            {
                int si = i;
                int ti = result.Assignment[i];
                if (si < 0 || si >= sourcePoints.Count || ti < 0 || ti >= targetPoints.Count) continue;
                pairs.Add((sourcePoints[si], targetPoints[ti]));
            }
            return pairs;
        }

        /// <summary>
        /// 执行配对（带时间预算）。不会抛出异常，任何异常都会被吞掉并通过返回值说明。
        /// </summary>
        /// <param name="source">源点集</param>
        /// <param name="target">目标点集</param>
        /// <param name="timeBudgetMs">时间预算（毫秒），超出立即返回当前最优解</param>
        public static MatchResult Match(
            List<(double x, double y)> source,
            List<(double x, double y)> target,
            int timeBudgetMs = DefaultTimeBudgetMs)
        {
            var sw = Stopwatch.StartNew();
            var result = new MatchResult();

            try
            {
                if (source == null || target == null)
                {
                    result.Message = "点集为空，无法配对";
                    return result;
                }

                int srcCount = source.Count;
                int tgtCount = target.Count;
                int n = Math.Min(srcCount, tgtCount);

                if (srcCount != tgtCount)
                {
                    result.Message = $"孔位数({tgtCount})与引脚数({srcCount})不一致，只对前 {n} 个点做配对";
                }

                if (n <= 0)
                {
                    result.Message = string.IsNullOrEmpty(result.Message) ? "没有可配对的点" : result.Message;
                    return result;
                }

                if (n > MaxPointCount)
                {
                    result.Message = $"配对点数 {n} 超过上限 {MaxPointCount}，为避免界面卡死已跳过重排";
                    result.ElapsedMs = sw.ElapsedMilliseconds;
                    return result;
                }

                // 展开成数组，后续全部用数组运算，避免元组装箱
                var sxs = new double[n];
                var sys = new double[n];
                var txs = new double[n];
                var tys = new double[n];
                for (int i = 0; i < n; i++)
                {
                    sxs[i] = source[i].x;
                    sys[i] = source[i].y;
                    txs[i] = target[i].x;
                    tys[i] = target[i].y;
                }

                int[] best = null;
                double bestErr = double.MaxValue;
                string bestMethod = "";

                // 统一的候选评估入口：残差更小才替换当前最优
                Action<int[], string> consider = (perm, tag) =>
                {
                    if (perm == null) return;
                    double err = TotalResidual(sxs, sys, txs, tys, perm);
                    if (err < bestErr)
                    {
                        bestErr = err;
                        best = (int[])perm.Clone();
                        bestMethod = tag;
                    }
                };

                if (n <= BruteForceThreshold)
                {
                    // 点数很少：直接精确枚举全排列，结果与原实现一致
                    best = BruteForce(sxs, sys, txs, tys, n);
                    bestErr = TotalResidual(sxs, sys, txs, tys, best);
                    bestMethod = "精确全排列";
                }
                else
                {
                    bool timeout = false;

                    // 1) 原始顺序（对应原实现多起点策略里的第一个起点）
                    var identity = new int[n];
                    for (int i = 0; i < n; i++) identity[i] = i;
                    consider(identity, "原始顺序");

                    // 2) 极角排序 + 循环移位枚举：确定性的全局初始对应
                    if (!timeout)
                    {
                        var angular = AngularInit(sxs, sys, txs, tys, n);
                        consider(angular, "极角排序");
                    }

                    // 3) 从当前最优解出发做有限轮精修
                    if (!timeout && best != null)
                    {
                        bool t;
                        var refined = Refine(sxs, sys, txs, tys, best, sw, timeBudgetMs, out t);
                        timeout |= t;
                        consider(refined, timeout ? "迭代精修(超时)" : "迭代精修");
                    }

                    // 4) 少量随机起点兜底（数量随点数自适应，受时间预算约束）
                    int randomStarts = n <= 200 ? 6 : (n <= 600 ? 3 : 1);
                    var rng = new Random(42);
                    for (int s = 0; s < randomStarts; s++)
                    {
                        if (sw.ElapsedMilliseconds > timeBudgetMs) { timeout = true; break; }
                        var perm = new int[n];
                        for (int i = 0; i < n; i++) perm[i] = i;
                        for (int i = n - 1; i > 0; i--)
                        {
                            int j = rng.Next(i + 1);
                            int tmp = perm[i]; perm[i] = perm[j]; perm[j] = tmp;
                        }
                        bool t;
                        var refined = Refine(sxs, sys, txs, tys, perm, sw, timeBudgetMs, out t);
                        timeout |= t;
                        consider(refined, "迭代精修");
                        if (timeout) break;
                    }

                    result.TimedOut = timeout;
                }

                if (best == null)
                {
                    // 理论上不会发生，兜底成原始顺序
                    best = new int[n];
                    for (int i = 0; i < n; i++) best[i] = i;
                    bestMethod = "原始顺序(兜底)";
                }

                result.Assignment = best;
                result.TotalResidual = bestErr;
                result.AverageResidual = n > 0 ? bestErr / n : 0;
                result.Method = bestMethod;
                result.ElapsedMs = sw.ElapsedMilliseconds;
                if (result.TimedOut && string.IsNullOrEmpty(result.Message))
                {
                    result.Message = $"配对超过 {timeBudgetMs}ms 时间预算，已采用当前最优结果";
                }
            }
            catch (Exception ex)
            {
                result.Assignment = new int[0];
                result.Message = "配对异常:" + ex.Message;
            }

            return result;
        }

        #endregion

        #region 精确全排列（点数 <= 7）

        static int[] BruteForce(double[] sxs, double[] sys, double[] txs, double[] tys, int n)
        {
            double minError = double.MaxValue;
            int[] best = null;
            var perm = new int[n];

            foreach (var candidate in GetPermutationsLazy(Enumerable.Range(0, n).ToList()))
            {
                for (int i = 0; i < n; i++) perm[i] = candidate[i];
                double err = TotalResidual(sxs, sys, txs, tys, perm);
                if (err < minError)
                {
                    minError = err;
                    best = (int[])perm.Clone();
                    if (minError < 1e-12) break;
                }
            }

            if (best == null)
            {
                best = new int[n];
                for (int i = 0; i < n; i++) best[i] = i;
            }
            return best;
        }

        /// <summary>
        /// 惰性生成全排列，避免一次性生成所有排列导致内存占用过大
        /// </summary>
        static IEnumerable<int[]> GetPermutationsLazy(List<int> items)
        {
            if (items.Count == 1)
            {
                yield return new int[] { items[0] };
                yield break;
            }

            if (items.Count == 0)
            {
                yield break;
            }

            for (int i = 0; i < items.Count; i++)
            {
                int current = items[i];
                var rest = new List<int>(items.Count - 1);
                for (int j = 0; j < items.Count; j++)
                {
                    if (j != i) rest.Add(items[j]);
                }

                foreach (var perm in GetPermutationsLazy(rest))
                {
                    var shifted = new int[perm.Length + 1];
                    shifted[0] = current;
                    Array.Copy(perm, 0, shifted, 1, perm.Length);
                    yield return shifted;
                }
            }
        }

        #endregion

        #region 极角排序初始化

        /// <summary>
        /// 绕各自质心做极角排序，两边排序结果互为循环移位（刚体/相似变换不改变绕质心的角序），
        /// 枚举所有循环移位取残差最小者作为初始对应。复杂度 O(n²)，但常数极小。
        /// </summary>
        static int[] AngularInit(double[] sxs, double[] sys, double[] txs, double[] tys, int n)
        {
            double scx = 0, scy = 0, tcx = 0, tcy = 0;
            for (int i = 0; i < n; i++)
            {
                scx += sxs[i]; scy += sys[i];
                tcx += txs[i]; tcy += tys[i];
            }
            scx /= n; scy /= n; tcx /= n; tcy /= n;

            var sAng = new double[n]; var sRad = new double[n]; var sIdx = new int[n];
            var tAng = new double[n]; var tRad = new double[n]; var tIdx = new int[n];
            for (int i = 0; i < n; i++)
            {
                double ax = sxs[i] - scx, ay = sys[i] - scy;
                double bx = txs[i] - tcx, by = tys[i] - tcy;
                sAng[i] = Math.Atan2(ay, ax);
                sRad[i] = Math.Sqrt(ax * ax + ay * ay);
                sIdx[i] = i;
                tAng[i] = Math.Atan2(by, bx);
                tRad[i] = Math.Sqrt(bx * bx + by * by);
                tIdx[i] = i;
            }

            Array.Sort(sIdx, (a, b) => CompareByAngle(sAng, sRad, a, b));
            Array.Sort(tIdx, (a, b) => CompareByAngle(tAng, tRad, a, b));

            int[] best = null;
            double bestErr = double.MaxValue;
            var perm = new int[n];

            for (int shift = 0; shift < n; shift++)
            {
                for (int i = 0; i < n; i++)
                {
                    perm[sIdx[i]] = tIdx[(i + shift) % n];
                }
                double err = TotalResidual(sxs, sys, txs, tys, perm);
                if (err < bestErr)
                {
                    bestErr = err;
                    best = (int[])perm.Clone();
                }
            }

            return best;
        }

        static int CompareByAngle(double[] ang, double[] rad, int a, int b)
        {
            if (ang[a] != ang[b]) return ang[a].CompareTo(ang[b]);
            if (rad[a] != rad[b]) return rad[a].CompareTo(rad[b]);
            return a.CompareTo(b);
        }

        #endregion

        #region 迭代精修（ICP）

        /// <summary>
        /// 刚体拟合 + 最近邻重排的迭代精修，最多 maxIter 轮，受时间预算约束。
        /// </summary>
        static int[] Refine(double[] sxs, double[] sys, double[] txs, double[] tys, int[] perm,
            Stopwatch sw, long budgetMs, out bool timedOut)
        {
            timedOut = false;
            int n = perm.Length;
            if (n < 3) return perm;

            var cur = (int[])perm.Clone();
            double curErr = TotalResidual(sxs, sys, txs, tys, cur);

            int maxIter = n <= 200 ? 30 : (n <= 600 ? 15 : 8);
            var newPerm = new int[n];
            var used = new bool[n];

            for (int iter = 0; iter < maxIter; iter++)
            {
                if (sw.ElapsedMilliseconds > budgetMs) { timedOut = true; break; }

                // 1. 用当前对应拟合刚体变换（2D Kabsch 闭式解）
                double cx = 0, cy = 0, dx = 0, dy = 0;
                for (int i = 0; i < n; i++)
                {
                    cx += sxs[i]; cy += sys[i];
                    dx += txs[cur[i]]; dy += tys[cur[i]];
                }
                cx /= n; cy /= n; dx /= n; dy /= n;

                double sxx = 0, sxy = 0, syx = 0, syy = 0;
                for (int i = 0; i < n; i++)
                {
                    double ax = sxs[i] - cx, ay = sys[i] - cy;
                    double bx = txs[cur[i]] - dx, by = tys[cur[i]] - dy;
                    sxx += ax * bx; sxy += ax * by; syx += ay * bx; syy += ay * by;
                }

                double theta = Math.Atan2(sxy - syx, sxx + syy);
                double c = Math.Cos(theta), sn = Math.Sin(theta);
                double ox = dx - (c * cx - sn * cy);
                double oy = dy - (sn * cx + c * cy);

                // 2. 变换源点后做一对一最近邻分配
                Array.Clear(used, 0, n);
                for (int i = 0; i < n; i++)
                {
                    double px = c * sxs[i] - sn * sys[i] + ox;
                    double py = sn * sxs[i] + c * sys[i] + oy;
                    double bestDist = double.MaxValue;
                    int bestJ = 0;
                    for (int j = 0; j < n; j++)
                    {
                        if (used[j]) continue;
                        double ddx = px - txs[j], ddy = py - tys[j];
                        double d = ddx * ddx + ddy * ddy;
                        if (d < bestDist) { bestDist = d; bestJ = j; }
                    }
                    newPerm[i] = bestJ;
                    used[bestJ] = true;
                }

                // 3. 只有残差确实变小才接受本轮结果
                double newErr = TotalResidual(sxs, sys, txs, tys, newPerm);
                if (newErr >= curErr - 1e-12) break;
                Array.Copy(newPerm, cur, n);
                curErr = newErr;
            }

            return cur;
        }

        #endregion

        #region 刚体变换与残差

        /// <summary>
        /// 计算指定对应关系下，拟合刚体变换后的残差总和（越小越好）
        /// </summary>
        static double TotalResidual(double[] sxs, double[] sys, double[] txs, double[] tys, int[] perm)
        {
            int n = perm.Length;
            if (n == 0) return 0;

            double cx = 0, cy = 0, dx = 0, dy = 0;
            for (int i = 0; i < n; i++)
            {
                cx += sxs[i]; cy += sys[i];
                dx += txs[perm[i]]; dy += tys[perm[i]];
            }
            cx /= n; cy /= n; dx /= n; dy /= n;

            double sxx = 0, sxy = 0, syx = 0, syy = 0;
            for (int i = 0; i < n; i++)
            {
                double ax = sxs[i] - cx, ay = sys[i] - cy;
                double bx = txs[perm[i]] - dx, by = tys[perm[i]] - dy;
                sxx += ax * bx; sxy += ax * by; syx += ay * bx; syy += ay * by;
            }

            double theta = Math.Atan2(sxy - syx, sxx + syy);
            double c = Math.Cos(theta), sn = Math.Sin(theta);
            double ox = dx - (c * cx - sn * cy);
            double oy = dy - (sn * cx + c * cy);

            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                double px = c * sxs[i] - sn * sys[i] + ox;
                double py = sn * sxs[i] + c * sys[i] + oy;
                double ddx = px - txs[perm[i]];
                double ddy = py - tys[perm[i]];
                sum += Math.Sqrt(ddx * ddx + ddy * ddy);
            }
            return sum;
        }

        #endregion
    }
}
