using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using HalconDotNet;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;

namespace Plugin.Matching.Model
{
    /// <summary>
    /// 单个模板的参数快照。
    /// 该类只在 TplConfigJson 这个 JSON 字符串里出现，永远不进 BinaryFormatter 序列化流，
    /// 因此可以放心用强类型（这正是"序列化流里不出现新类型"红线允许的用法）。
    /// 所有字段都是基础类型或基础类型数组：枚举一律存 int 编码，点集存三条平行数组，
    /// HObject / HHandle / 任何自定义类都不进 JSON。
    /// </summary>
    [Serializable]
    public class TplParamSet
    {
        public int Id;
        public string Name = string.Empty;
        public bool Enabled = true;

        /// <summary>
        /// 该槽位是否"已新增"的模板。模板列表只显示已新增的模板，
        /// 没被【新增】/【复制】占用过的空槽位不显示（新增出来未学习也算已新增）。
        /// 老配方没有这个字段，反序列化后为 false，由 MatchingViewModel 按
        /// "有句柄 / 已启用 / 有学习框 / 有防干涉区"兜底提升，保证升级后原有模板照旧显示。
        /// </summary>
        public bool Activated;

        // ---- 模板类型与查找参数（对应 MatchingViewModel 上的旧字段）----
        public int ModelType;       // eModelType 的 int 编码
        public int Levels;
        public double MinScore;
        public double MaxOverlap;
        public double GreedDeg;
        public int AllowArea;

        // ---- 角度 / 尺度 / 建模板参数（对应 EditViewModel 上的旧字段）----
        public double StartPhi;
        public double EndPhi;
        public double MinScale = 1;
        public double MaxScale = 1;
        public int CompType;        // eCompType 的 int 编码
        public int Optimization;    // eOptimization 的 int 编码
        public int DrawShape;       // eDrawShape 的 int 编码
        public int DrawSize;
        public int Threshold;
        public int MinThreshold;
        public int MinLength;
        public double AngleStep;
        public double ScaleStep;

        /// <summary>建模板区域的中心（图像坐标），模板 1 沿用旧字段 _modelRefRow/_modelRefCol</summary>
        public double ModelRefRow;
        public double ModelRefCol;

        // ---- 建模板时 Find.FindModel 得到的模板参考位姿（步骤③识别时用于角度补偿）----
        // 模板 1 运行时仍用全局 ModeCoord，保证老配方逐元素一致；模板 2+ 用各自存下的值。
        public double ModeX;
        public double ModeY;
        public double ModePhi;

        /// <summary>
        /// 模板区域外接框对角线的一半（去重的半径基准）。建模板时算出存 JSON；
        /// <=0 时识别端按搜索区域对角线的一半兜底。
        /// </summary>
        public double DedupRadius;

        // ---- 该模板自己的"模板区域"（学习框）几何 ----
        // 多模板共用同一个 ROI key，只有一份激活的框；切换模板时把这里的值还原进 RoiList，
        // 否则学模板 2 时拖动的学习框会把模板 1 的区域顶掉（预览/建模板都会用错区域）。
        // 老配方没有这组值（HasTplRoi=false），一律保持现状，行为与改造前一致。
        public bool HasTplRoi;
        public double TplRow1;
        public double TplCol1;
        public double TplRow2;
        public double TplCol2;

        // ---- 该模板自己的"防干涉区域"（每个模板单独设置，不共用）----
        // 区域本体用 get_region_runs 的行程编码存三条平行 int 数组 —— JSON 里绝不出现 HObject，
        // 旧版本软件读到只会当成未知字段跳过。模板1 仍以 EditOutSideViewModel.FinalRegion 为准
        // （老配方兼容），这里的镜像只是为了让算法端走同一条路径。
        public bool HasOutRegion;
        public int[] OutRegionRows = new int[0];
        public int[] OutRegionColBegins = new int[0];
        public int[] OutRegionColEnds = new int[0];
        public int OutLowerValue;
        public int OutUpperValue;
        public int OutAllowArea;
        public bool OutReverseGray;
        /// <summary>编辑/建模板时在该模板裁剪图里找到的参考位姿（干涉区域做仿射时用）</summary>
        public double OutMathX;
        public double OutMathY;
        public double OutMathPhi;

        // ---- 该模板自己的"建模板涂抹/干扰区"（建模板时从域中排除，各模板不共用）----
        // 同样用行程编码存三条平行 int 数组，JSON 里不出现 HObject。
        // 模板1 仍以 EditViewModel.finalRegion 为准（老配方通道），这里只是模板2+ 的存储。
        public bool HasBuildMask;
        public int[] BuildMaskRows = new int[0];
        public int[] BuildMaskColBegins = new int[0];
        public int[] BuildMaskColEnds = new int[0];

        // ---- 参考点：三条平行数组，避免混合类型 ----
        public int[] PointIds = new int[0];
        public double[] PointXs = new double[0];
        public double[] PointYs = new double[0];

        // ---- ROI 只存 key，实际区域在 ModuleParam.RoiList，不进 JSON ----
        public string TemplateRoiKey = string.Empty;
        public string SearchRoiKey = string.Empty;

        /// <summary>默认模板数上限</summary>
        public const int MaxTemplateCount = 4;

        /// <summary>
        /// 构造一个可直接用的模板参数项。
        /// 默认值取现场惯用的一套（新建模板时界面显示的就是这些值，不用每次手调）：
        /// 金字塔 3 层 / 精细程度"正常" / 梯度阈值 40-20 / 最小对比度 0 / 角度 180→-180 /
        /// 比例 1:1 / 极性"黑白对比局部不一致" / 匹配分数 0.5 / 贪婪度 0.5 / 最大重叠 0.1。
        /// </summary>
        public static TplParamSet Create(int id)
        {
            return new TplParamSet
            {
                Id = id,
                Name = "模板" + id,
                Enabled = id == 1,
                // 模板1 恒存在；模板2+ 只有被【新增】/【复制】占用后才显示在列表里
                Activated = id == 1,
                ModelType = (int)eModelType.形状模板,
                Levels = DefaultLevels,
                MinScore = DefaultMinScore,
                MaxOverlap = DefaultMaxOverlap,
                GreedDeg = DefaultGreedDeg,
                // 现场习惯把角度范围写成 180 → -180（跨 360°，与 -180 → 180 完全等价）；
                // 送 HALCON 前统一由 NormalizeAngleRange 归一化，避免 angle_extent 传负值报错。
                StartPhi = DefaultStartPhi,
                EndPhi = DefaultEndPhi,
                MinScale = DefaultMinScale,
                MaxScale = DefaultMaxScale,
                CompType = (int)eCompType.黑白对比局部不一致,
                Optimization = (int)eOptimization.正常,
                DrawShape = 0, // eDrawShape.圆形（枚举在 ViewModels 命名空间，这里按 int 存）
                DrawSize = 10,
                Threshold = DefaultThreshold,
                MinThreshold = DefaultMinThreshold,
                MinLength = DefaultMinLength,
                AngleStep = 0,
                ScaleStep = 0,
                PointIds = new int[0],
                PointXs = new double[0],
                PointYs = new double[0]
            };
        }

        // ---- 新建模板的默认参数：MatchingViewModel / EditViewModel 的旧字段默认值也引用这里，
        // 保证"模块级旧字段"和"多模板 JSON"两套默认值永远一致（现场只按一套理解）。
        public const int DefaultLevels = 3;
        public const double DefaultMinScore = 0.5;
        public const double DefaultMaxOverlap = 0.1;
        public const double DefaultGreedDeg = 0.5;
        public const double DefaultStartPhi = 180;
        public const double DefaultEndPhi = -180;
        public const double DefaultMinScale = 1;
        public const double DefaultMaxScale = 1;
        public const int DefaultThreshold = 40;
        public const int DefaultMinThreshold = 20;
        public const int DefaultMinLength = 0;
        public const int DefaultMathNum = 3;

        /// <summary>
        /// 角度范围归一化成 [小, 大]。界面允许填 180 / -180（跨 360°，与 -180 / 180 等价），
        /// 但 HALCON 要求 angle_extent &gt;= 0，直接传负值会抛异常；只有写反时才交换，
        /// 正常范围一个数都不动，老配方行为不变。
        /// </summary>
        public static void NormalizeAngleRange(ref double start, ref double end)
        {
            if (end < start)
            {
                double t = start;
                start = end;
                end = t;
            }
        }

        /// <summary>
        /// 把单元素 HTuple 取成 int：优先 L（int64，get_region_runs 的实际元素类型），
        /// 退回 I / D。绝不用 DArr/LArr/IArr —— 元素类型不匹配时那几个数组属性会抛。
        /// </summary>
        private static int TupleToInt(HTuple t)
        {
            if (t == null) return 0;
            try { return (int)t.L; }
            catch
            {
                try { return (int)t.I; }
                catch
                {
                    try { return (int)Math.Round(t.D); }
                    catch { return 0; }
                }
            }
        }

        /// <summary>
        /// 由学习框（模板区域）外接框算去重半径 = 对角线的一半。
        /// 跨模板去重以它为尺度基准：模板2+ 与模板1 各用自己的学习框算，互不借用。
        /// </summary>
        public static double RadiusFromRoiBox(double row1, double col1, double row2, double col2)
        {
            double dr = Math.Abs(row2 - row1);
            double dc = Math.Abs(col2 - col1);
            double r = Math.Sqrt(dr * dr + dc * dc) / 2.0;
            return r > 0 && !double.IsNaN(r) && !double.IsInfinity(r) ? r : 0;
        }

        /// <summary>
        /// 把干涉区域压成行程编码（行 + 列起 + 列止 三条平行数组）。
        /// 失败/空区域返回 false，调用方按"该模板没有干涉区域"处理。
        /// </summary>
        public static bool TryEncodeRegion(HObject region,
            out int[] rows, out int[] colBegins, out int[] colEnds)
        {
            rows = new int[0];
            colBegins = new int[0];
            colEnds = new int[0];
            if (region == null)
                return false;
            try
            {
                if (!region.IsInitialized() || region.CountObj() < 1)
                    return false;
                HOperatorSet.GetRegionRuns(region, out HTuple hRows, out HTuple hBegins, out HTuple hEnds);
                // 【坑】HALCON 20.11 的 get_region_runs 返回的是 LONG（HTupleInt64）元组，
                // hRows.DArr 在这种元素类型上直接抛 "Illegal operation on Tuple when accessing
                // HalconDotNet.HTupleInt64"，整个编码失败 → 模板2/3/4 的干涉区域永远存不进去
                // （现场表现：设置好不生效，再打开区域没了）。这里逐个按整数取，不能用 DArr。
                int n = Math.Min(hRows.Length, Math.Min(hBegins.Length, hEnds.Length));
                if (n < 1)
                    return false;
                var r = new int[n];
                var b = new int[n];
                var e = new int[n];
                for (int i = 0; i < n; i++)
                {
                    r[i] = TupleToInt(hRows[i]);
                    b[i] = TupleToInt(hBegins[i]);
                    e[i] = TupleToInt(hEnds[i]);
                }
                rows = r;
                colBegins = b;
                colEnds = e;
                return true;
            }
            catch (Exception ex)
            {
                Logger.AddLog("模板匹配：干涉区域行程编码失败，按无干涉区域处理。" + ex.Message,
                    eMsgType.Warn);
                return false;
            }
        }

        /// <summary>把行程编码还原成区域（弹窗里显示/执行时判干涉用）。失败返回 null。</summary>
        public static HObject DecodeRegion(int[] rows, int[] colBegins, int[] colEnds)
        {
            try
            {
                if (rows == null || colBegins == null || colEnds == null)
                    return null;
                int n = Math.Min(rows.Length, Math.Min(colBegins.Length, colEnds.Length));
                if (n < 1)
                    return null;
                HTuple hRows = new HTuple();
                HTuple hBegins = new HTuple();
                HTuple hEnds = new HTuple();
                for (int i = 0; i < n; i++)
                {
                    // 按 int64 填：与 get_region_runs 的原生元素类型一致（HTupleInt64）
                    hRows[i] = (long)rows[i];
                    hBegins[i] = (long)colBegins[i];
                    hEnds[i] = (long)colEnds[i];
                }
                HOperatorSet.GenRegionRuns(out HObject region, hRows, hBegins, hEnds);
                return region;
            }
            catch (Exception ex)
            {
                Logger.AddLog("模板匹配：还原干涉区域失败。" + ex.Message, eMsgType.Warn);
                return null;
            }
        }

        /// <summary>从 JSON 还原；任何异常都降级为 null，由调用方用旧字段重建（旧版本软件只会忽略新字段）。</summary>
        public static TplParamSet[] FromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var list = js.Deserialize<List<TplParamSet>>(json);
                if (list == null || list.Count == 0) return null;
                // 反序列化后的防御性归一化：null 数组一律换成空数组，避免后续下标访问抛异常。
                foreach (var p in list)
                {
                    if (p == null) continue;
                    if (p.PointIds == null) p.PointIds = new int[0];
                    if (p.PointXs == null) p.PointXs = new double[0];
                    if (p.PointYs == null) p.PointYs = new double[0];
                    if (p.OutRegionRows == null) p.OutRegionRows = new int[0];
                    if (p.OutRegionColBegins == null) p.OutRegionColBegins = new int[0];
                    if (p.OutRegionColEnds == null) p.OutRegionColEnds = new int[0];
                    // 行程数组长度不一致（手改过配方/旧值残缺）时判为无效，避免越界或画出畸形区域
                    if (p.OutRegionRows.Length != p.OutRegionColBegins.Length
                        || p.OutRegionRows.Length != p.OutRegionColEnds.Length)
                    {
                        p.OutRegionRows = new int[0];
                        p.OutRegionColBegins = new int[0];
                        p.OutRegionColEnds = new int[0];
                        p.HasOutRegion = false;
                    }
                    if (p.Name == null) p.Name = string.Empty;
                    // 去重半径老配方/脏数据可能是 0 或负数：<=0 一律按"未存"处理，由执行端按学习框兜底计算
                    if (p.DedupRadius < 0 || double.IsNaN(p.DedupRadius)) p.DedupRadius = 0;
                    if (p.BuildMaskRows == null) p.BuildMaskRows = new int[0];
                    if (p.BuildMaskColBegins == null) p.BuildMaskColBegins = new int[0];
                    if (p.BuildMaskColEnds == null) p.BuildMaskColEnds = new int[0];
                    if (p.BuildMaskRows.Length != p.BuildMaskColBegins.Length
                        || p.BuildMaskRows.Length != p.BuildMaskColEnds.Length)
                    {
                        p.BuildMaskRows = new int[0];
                        p.BuildMaskColBegins = new int[0];
                        p.BuildMaskColEnds = new int[0];
                        p.HasBuildMask = false;
                    }
                    if (p.TemplateRoiKey == null) p.TemplateRoiKey = string.Empty;
                    if (p.SearchRoiKey == null) p.SearchRoiKey = string.Empty;
                }
                return list.ToArray();
            }
            catch (Exception ex)
            {
                Logger.AddLog("模板匹配：解析 TplConfigJson 失败，将按旧字段重建模板1。"
                    + ex.ToString(), eMsgType.Warn);
                return null;
            }
        }

        public static string ToJson(IEnumerable<TplParamSet> sets)
        {
            if (sets == null) return null;
            try
            {
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                return js.Serialize(sets.ToList());
            }
            catch (Exception ex)
            {
                Logger.AddLog("模板匹配：生成 TplConfigJson 失败。"
                    + ex.ToString(), eMsgType.Warn);
                return null;
            }
        }

        /// <summary>
        /// 校验 JSON 里的模板1参数是否与旧字段一致。
        /// 步骤②以旧字段为准（旧版本软件只能读旧字段，双写不一致说明可能被旧版本保存过），
        /// 差异只记 Warn 日志，便于现场追查。
        /// </summary>
        public static void CheckTemplateOne(TplParamSet tpl, TplParamSet expected, string moduleName)
        {
            if (tpl == null || expected == null) return;
            var diffs = new List<string>();
            Compare(diffs, "ModelType", tpl.ModelType, expected.ModelType);
            Compare(diffs, "Levels", tpl.Levels, expected.Levels);
            Compare(diffs, "MinScore", tpl.MinScore, expected.MinScore);
            Compare(diffs, "MaxOverlap", tpl.MaxOverlap, expected.MaxOverlap);
            Compare(diffs, "GreedDeg", tpl.GreedDeg, expected.GreedDeg);
            Compare(diffs, "AllowArea", tpl.AllowArea, expected.AllowArea);
            Compare(diffs, "StartPhi", tpl.StartPhi, expected.StartPhi);
            Compare(diffs, "EndPhi", tpl.EndPhi, expected.EndPhi);
            Compare(diffs, "MinScale", tpl.MinScale, expected.MinScale);
            Compare(diffs, "MaxScale", tpl.MaxScale, expected.MaxScale);
            Compare(diffs, "CompType", tpl.CompType, expected.CompType);
            Compare(diffs, "Optimization", tpl.Optimization, expected.Optimization);
            Compare(diffs, "DrawShape", tpl.DrawShape, expected.DrawShape);
            Compare(diffs, "DrawSize", tpl.DrawSize, expected.DrawSize);
            Compare(diffs, "Threshold", tpl.Threshold, expected.Threshold);
            Compare(diffs, "MinThreshold", tpl.MinThreshold, expected.MinThreshold);
            Compare(diffs, "MinLength", tpl.MinLength, expected.MinLength);
            Compare(diffs, "AngleStep", tpl.AngleStep, expected.AngleStep);
            Compare(diffs, "ScaleStep", tpl.ScaleStep, expected.ScaleStep);
            if (diffs.Count > 0)
            {
                Logger.AddLog("模板匹配[" + moduleName + "]检测到 TplConfigJson 模板1与旧字段不一致，"
                    + "已按旧字段为准。差异字段：" + string.Join(", ", diffs), eMsgType.Warn);
            }
        }

        private static void Compare(List<string> diffs, string name, int a, int b)
        {
            if (a != b) diffs.Add(name + "(JSON=" + a + ",旧=" + b + ")");
        }

        private static void Compare(List<string> diffs, string name, double a, double b)
        {
            if (Math.Abs(a - b) > 1e-9) diffs.Add(name + "(JSON=" + a + ",旧=" + b + ")");
        }
    }
}
