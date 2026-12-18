using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using VM.Start.Models;
using VM.Start.Services;

namespace RegressionTool
{
    /// <summary>
    /// 步骤②的序列化往返验证（不依赖 HALCON 图像/授权）：
    /// 1) 纯 POCO 的 JSON 往返逐字段一致；
    /// 2) FlushRuntime 后 TplModels[0] 与 ModelImage 同引用，且 TplConfigJson 模板1=旧字段；
    /// 3) 模拟旧版本抹掉三个新字段后，EnsureRuntime 仅用旧字段能重建模板1且值一致。
    /// </summary>
    internal static class Verify
    {
        private const BindingFlags BindingAny = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static int _fail;
        private static string _plugDir;
        private static string _exeDir;

        internal static int Run(string[] args)
        {
            if (args.Length < 3) { Console.WriteLine("Usage: verify plugDir exeDir outPath"); return 2; }
            _plugDir = args[0];
            _exeDir = args[1];
            string outPath = args[2];
            AppDomain.CurrentDomain.AssemblyResolve += ResolveAssembly;

            var log = new StringBuilder();
            try
            {
                var asm = Assembly.LoadFrom(Path.Combine(_plugDir, "Plugin.Matching.dll"));
                var tplType = asm.GetType("Plugin.Matching.Model.TplParamSet", true);
                var vmType = asm.GetType("Plugin.Matching.ViewModels.MatchingViewModel", true);
                var editType = asm.GetType("Plugin.Matching.ViewModels.EditViewModel", true);

                log.AppendLine("=== [1] TplParamSet JSON 往返 ===");
                VerifyJsonRoundTrip(tplType, log);

                log.AppendLine();
                log.AppendLine("=== [2] FlushRuntime 同引用 + 字段镜像 ===");
                object vm = CreateUninitialized(vmType);
                WireVm(vm, vmType, editType, log);
                Invoke(vmType, vm, "FlushRuntime");
                VerifyFlush(vm, vmType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [2b] BinaryFormatter 真实往返 + OnSerializing 钩子 ===");
                VerifyBinaryRoundTrip(vm, vmType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [3b] 步骤③：MatchHit 排序字段 + 跨模板去重算法 ===");
                VerifyStep3(vmType, asm, log);

                log.AppendLine();
                log.AppendLine("=== [4] 步骤④：当前模板转发 + 旧字段不被污染 ===");
                VerifyStep4(vm, vmType, editType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [5] 每模板独立干涉区域（不共用）===");
                VerifyStep5(vm, vmType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [6] 新建模板默认值 + 角度范围归一化 ===");
                VerifyDefaults(vm, vmType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [7] 新增模板沿用模板1 三个参数 + 涂抹区按模板隔离 ===");
                VerifyStep7(vm, vmType, editType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [8] 干涉区域行程编码/还原（真跑 HALCON）===");
                VerifyStep8(tplType, log);

                log.AppendLine();
                log.AppendLine("=== [9] 模板2 设干涉区域 → 确认 → 再次取设置（端到端）===");
                VerifyStep9(vm, vmType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [3] 模拟旧版本抹掉新字段+反序列化后 EnsureRuntime 用旧字段重建 ===");
                SetField(vm, vmType, "TplModels", null);
                SetField(vm, vmType, "TplNames", null);
                SetField(vm, vmType, "TplConfigJson", null);
                // 走真实的反序列化钩子：它会把 [NonSerialized] 的 _params 置 null
                var onDeser = vmType.GetMethods(BindingAny).FirstOrDefault(
                    x => x.Name == "OnDeserializedForMultiTemplate" && x.GetParameters().Length == 1);
                if (onDeser != null) onDeser.Invoke(vm, new object[] { default(StreamingContext) });
                Invoke(vmType, vm, "EnsureRuntime");
                VerifyEnsure(vm, vmType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [10] 模板列表只显示已新增的模板（空槽位不显示）===");
                VerifyStep10(vm, vmType, tplType, log);

                log.AppendLine();
                log.AppendLine("=== [11] 跨模板去重参数进配方（面板可调）===");
                VerifyStep11(vm, vmType, log);

                log.AppendLine();
                log.AppendLine("=== [12] 去重半径按模板各自兜底 + 模板2/3/4 实际参与跨模板去重 ===");
                VerifyStep12(vm, vmType, tplType, asm, log);

                log.AppendLine();
                log.AppendLine("=== [13] 保存不因空对象报错 + 不学习不画学习框 + 保存不污染运行态预览 ===");
                VerifyStep13(vmType, tplType, editType, asm, log);

                log.AppendLine();
                log.AppendLine("=== [14] 显示缓存 HXLDCont 不进配方 + 老损坏配方可容错读取 + 反序列化复位当前模板 ===");
                VerifyStep14(vm, vmType, log);

                log.AppendLine();
                log.AppendLine("=== [15] ROI 手柄大小可调参数（默认12 + 缩放比例 + 非法值兜底 + 配置默认值）===");
                VerifyStep15(log);

                File.WriteAllText(outPath, log.ToString(), Encoding.UTF8);
                Console.WriteLine(_fail == 0 ? "VERIFY PASS" : ("VERIFY FAIL count=" + _fail));
                Console.WriteLine("OUT " + outPath);
                return _fail == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                log.AppendLine("FATAL " + ex);
                File.WriteAllText(outPath, log.ToString(), Encoding.UTF8);
                Console.WriteLine("VERIFY FAIL (fatal)");
                return 1;
            }
        }

        private static void VerifyJsonRoundTrip(Type tplType, StringBuilder log)
        {
            object tpl = Activator.CreateInstance(tplType);
            SetField(tpl, tplType, "Id", 1);
            SetField(tpl, tplType, "Name", "模板1");
            SetField(tpl, tplType, "Enabled", true);
            SetField(tpl, tplType, "ModelType", 1);
            SetField(tpl, tplType, "Levels", 3);
            SetField(tpl, tplType, "MinScore", 0.72);
            SetField(tpl, tplType, "MaxOverlap", 0.45);
            SetField(tpl, tplType, "GreedDeg", 0.88);
            SetField(tpl, tplType, "AllowArea", 12);
            SetField(tpl, tplType, "StartPhi", -175.5);
            SetField(tpl, tplType, "EndPhi", 179.25);
            SetField(tpl, tplType, "MinScale", 0.9);
            SetField(tpl, tplType, "MaxScale", 1.15);
            SetField(tpl, tplType, "CompType", 2);
            SetField(tpl, tplType, "Optimization", 3);
            SetField(tpl, tplType, "DrawShape", 1);
            SetField(tpl, tplType, "DrawSize", 14);
            SetField(tpl, tplType, "Threshold", 33);
            SetField(tpl, tplType, "MinThreshold", 7);
            SetField(tpl, tplType, "MinLength", 11);
            SetField(tpl, tplType, "AngleStep", 0.0174);
            SetField(tpl, tplType, "ScaleStep", 0.01);
            SetField(tpl, tplType, "ModelRefRow", 123.5);
            SetField(tpl, tplType, "ModelRefCol", 456.25);
            // 步骤③新增：参考位姿 + 去重半径
            SetField(tpl, tplType, "ModeX", 111.5);
            SetField(tpl, tplType, "ModeY", 222.25);
            SetField(tpl, tplType, "ModePhi", 0.01745);
            SetField(tpl, tplType, "DedupRadius", 33.5);
            // 本次新增：每模板自己的"模板区域"几何
            SetField(tpl, tplType, "HasTplRoi", true);
            SetField(tpl, tplType, "TplRow1", 10.5);
            SetField(tpl, tplType, "TplCol1", 20.25);
            SetField(tpl, tplType, "TplRow2", 210.5);
            SetField(tpl, tplType, "TplCol2", 220.25);
            SetField(tpl, tplType, "PointIds", new[] { 0, 1, 2 });
            SetField(tpl, tplType, "PointXs", new[] { 0.0, 50.5, 100.25 });
            SetField(tpl, tplType, "PointYs", new[] { 0.0, -3.5, 9.75 });
            SetField(tpl, tplType, "TemplateRoiKey", "M_Templet");
            SetField(tpl, tplType, "SearchRoiKey", "M_Search");
            // 每个模板各自的干涉区域（行程编码）+ 阈值
            SetField(tpl, tplType, "HasOutRegion", true);
            SetField(tpl, tplType, "OutRegionRows", new[] { 10, 11, 12 });
            SetField(tpl, tplType, "OutRegionColBegins", new[] { 20, 20, 22 });
            SetField(tpl, tplType, "OutRegionColEnds", new[] { 40, 41, 45 });
            SetField(tpl, tplType, "OutLowerValue", 3);
            SetField(tpl, tplType, "OutUpperValue", 77);
            SetField(tpl, tplType, "OutAllowArea", 21);
            SetField(tpl, tplType, "OutReverseGray", true);
            SetField(tpl, tplType, "OutMathX", 55.5);
            SetField(tpl, tplType, "OutMathY", 66.25);
            SetField(tpl, tplType, "OutMathPhi", 0.0087);
            // 每模板自己的"建模板涂抹/干扰区"（行程编码）
            SetField(tpl, tplType, "HasBuildMask", true);
            SetField(tpl, tplType, "BuildMaskRows", new[] { 100, 101 });
            SetField(tpl, tplType, "BuildMaskColBegins", new[] { 30, 35 });
            SetField(tpl, tplType, "BuildMaskColEnds", new[] { 60, 70 });

            var tplArray = Array.CreateInstance(tplType, 1);
            tplArray.SetValue(tpl, 0);
            string json = (string)tplType.GetMethod("ToJson", BindingFlags.Static | BindingFlags.Public)
                .Invoke(null, new object[] { tplArray });
            string head = json == null ? "" : json.Substring(0, Math.Min(80, json.Length));
            log.AppendLine("jsonLen=" + (json == null ? -1 : json.Length) + "  head=" + head);
            Array restored = (Array)tplType.GetMethod("FromJson", BindingFlags.Static | BindingFlags.Public)
                .Invoke(null, new object[] { json });
            if (restored == null || restored.Length == 0) { Fail(log, "FromJson 返回空"); return; }

            string[] scalars = {
                "Enabled","ModelType","Levels","MinScore","MaxOverlap","GreedDeg","AllowArea",
                "StartPhi","EndPhi","MinScale","MaxScale","CompType","Optimization","DrawShape",
                "DrawSize","Threshold","MinThreshold","MinLength","AngleStep","ScaleStep",
                "ModelRefRow","ModelRefCol","ModeX","ModeY","ModePhi","DedupRadius",
                "HasTplRoi","TplRow1","TplCol1","TplRow2","TplCol2",
                "HasOutRegion","OutLowerValue","OutUpperValue","OutAllowArea","OutReverseGray",
                "OutMathX","OutMathY","OutMathPhi","HasBuildMask"
            };
            foreach (var f in scalars)
            {
                object a = GetField(tpl, tplType, f);
                object b = GetField(restored.GetValue(0), tplType, f);
                if (!Eq(a, b)) Fail(log, f + " 不一致: " + a + " vs " + b);
            }
            foreach (var f in new[] { "Name", "TemplateRoiKey", "SearchRoiKey" })
                if (!Eq(GetField(tpl, tplType, f), GetField(restored.GetValue(0), tplType, f)))
                    Fail(log, f + " 不一致");
            CheckArray(tpl, restored.GetValue(0), tplType, "PointIds", log);
            CheckArray(tpl, restored.GetValue(0), tplType, "PointXs", log);
            CheckArray(tpl, restored.GetValue(0), tplType, "PointYs", log);
            CheckArray(tpl, restored.GetValue(0), tplType, "OutRegionRows", log);
            CheckArray(tpl, restored.GetValue(0), tplType, "OutRegionColBegins", log);
            CheckArray(tpl, restored.GetValue(0), tplType, "OutRegionColEnds", log);
            CheckArray(tpl, restored.GetValue(0), tplType, "BuildMaskRows", log);
            CheckArray(tpl, restored.GetValue(0), tplType, "BuildMaskColBegins", log);
            CheckArray(tpl, restored.GetValue(0), tplType, "BuildMaskColEnds", log);
            if (_fail == 0) log.AppendLine("PASS 全部字段往返一致（含 3 条平行点集数组 + 干涉/涂抹两组行程数组）");
        }

        private static void WireVm(object vm, Type vmType, Type editType, StringBuilder log)
        {
            // ModuleParam.ModuleName（CaptureTemplateOne / SearchRoiKey 需要）
            var mpField = FindField(vmType, "_ModuleParam");
            if (mpField == null) throw new MissingFieldException(vmType.FullName, "_ModuleParam");
            object mp = Activator.CreateInstance(mpField.FieldType);
            var nameProp = mp.GetType().GetProperty("ModuleName");
            if (nameProp == null) throw new MissingMemberException(mp.GetType().FullName, "ModuleName");
            nameProp.SetValue(mp, "VerifyModule");
            mpField.SetValue(vm, mp);

            // EditViewModel（角度/尺度/阈值/点集等）
            object edit = Activator.CreateInstance(editType);
            SetPropIfExists(edit, editType, "StartPhi", -180.0);
            SetPropIfExists(edit, editType, "EndPhi", 180.0);
            SetPropIfExists(edit, editType, "MinScale", 0.85);
            SetPropIfExists(edit, editType, "MaxScale", 1.2);
            SetPropIfExists(edit, editType, "Threshold", 31);
            SetPropIfExists(edit, editType, "MinThreshold", 6);
            SetPropIfExists(edit, editType, "MinLength", 13);
            SetPropIfExists(edit, editType, "AngleStep", 0.02);
            SetPropIfExists(edit, editType, "ScaleStep", 0.015);
            SetField(vm, vmType, "_editViewModel", edit);
            // EditViewModel 的 Cur* 转发、涂抹区隔离都靠它找到当前模板；不接上就永远按"模板1"处理
            SetField(edit, editType, "matchingViewModel", vm);

            // MatchingViewModel 上的旧字段
            SetField(vm, vmType, "_ModelType", 1);
            SetField(vm, vmType, "_Levels", 4);
            SetField(vm, vmType, "_MinScore", 0.66);
            SetField(vm, vmType, "_MaxOverlap", 0.55);
            SetField(vm, vmType, "_GreedDeg", 0.77);
            SetField(vm, vmType, "allowArea", 17);

            // ModelImage 保持 null：不触发 HALCON 初始化，同引用判定仍有效
            SetField(vm, vmType, "ModelImage", null);
            log.AppendLine("vm wired (HALCON handle 保持 null，仅验证引用与参数镜像)");
        }

        private static void VerifyFlush(object vm, Type vmType, Type tplType, StringBuilder log)
        {
            object models = GetField(vm, vmType, "TplModels");
            object image = GetField(vm, vmType, "ModelImage");
            if (models is Array arr && arr.Length > 0)
            {
                if (!ReferenceEquals(arr.GetValue(0), image)) Fail(log, "TplModels[0] 与 ModelImage 非同引用");
                else log.AppendLine("PASS TplModels[0] 与 ModelImage 同引用");
            }
            else Fail(log, "TplModels 未生成或为空");

            object names = GetField(vm, vmType, "TplNames");
            log.AppendLine("TplNames 项数=" + (names is Array na ? na.Length : -1));

            string json = GetField(vm, vmType, "TplConfigJson") as string;
            if (string.IsNullOrEmpty(json)) { Fail(log, "TplConfigJson 未生成"); return; }
            Array tpls = (Array)tplType.GetMethod("FromJson", BindingFlags.Static | BindingFlags.Public)
                .Invoke(null, new object[] { json });
            if (tpls == null || tpls.Length == 0) { Fail(log, "Flush 后 TplConfigJson 无法解析"); return; }
            object t1 = tpls.GetValue(0);
            CompareTplOneToVm(t1, tplType, vm, vmType, log, "Flush");
        }

        private static void VerifyBinaryRoundTrip(object vm, Type vmType, Type tplType, StringBuilder log)
        {
            // 序列化整个 MatchingViewModel 会碰到 HObject/HHandle 的 HALCON 原生调用（位数问题与本验证无关）。
            // 这些字段不参与"新字段是否进流/是否同引用"的验证，先置 null。
            NullHalconFields(vm, vmType);
            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                new BinaryFormatter().Serialize(ms, vm);
                bytes = ms.ToArray();
            }
            log.AppendLine("BinaryFormatter 序列化字节数=" + bytes.Length + "（OnSerializing 已触发 FlushRuntime）");

            object back;
            using (var ms = new MemoryStream(bytes))
                back = new BinaryFormatter().Deserialize(ms);

            string json = GetField(back, vmType, "TplConfigJson") as string;
            if (string.IsNullOrEmpty(json)) { Fail(log, "往返后 TplConfigJson 丢失"); return; }
            log.AppendLine("PASS 往返后 TplConfigJson 保留（len=" + json.Length + "）");

            object models = GetField(back, vmType, "TplModels");
            object image = GetField(back, vmType, "ModelImage");
            if (models is Array arr && arr.Length > 0 && ReferenceEquals(arr.GetValue(0), image))
                log.AppendLine("PASS BinaryFormatter 往返后 TplModels[0] 与 ModelImage 仍同引用（对象引用表生效）");
            else
                Fail(log, "往返后 TplModels[0] 与 ModelImage 非同引用");

            object names = GetField(back, vmType, "TplNames");
            if (names is Array na && na.Length == 4) log.AppendLine("PASS 往返后 TplNames 4 项保留");
            else Fail(log, "往返后 TplNames 丢失或长度不对");

            // 反序列化后 _params 应为 null（[NonSerialized]），确保走 EnsureRuntime 重建
            if (GetField(back, vmType, "_params") == null) log.AppendLine("PASS 往返后 _params 为 null（未误入序列化流）");
            else Fail(log, "_params 不该被序列化");
        }

        private static void NullHalconFields(object vm, Type vmType)
        {
            foreach (var f in AllFields(vmType))
            {
                if (f.FieldType.FullName != null &&
                    (f.FieldType.FullName.StartsWith("HalconDotNet.") ||
                     f.FieldType.FullName.StartsWith("VM.Halcon.")))
                {
                    try { f.SetValue(vm, null); } catch { }
                }
            }
            // EditViewModel 里也有 HXLDCont/HObject/finalRegion，一并清空
            object edit = GetField(vm, vmType, "_editViewModel");
            if (edit != null)
                foreach (var f in AllFields(edit.GetType()))
                {
                    if (f.FieldType.FullName != null &&
                        (f.FieldType.FullName.StartsWith("HalconDotNet.") ||
                         f.FieldType.FullName.StartsWith("VM.Halcon.")))
                    {
                        try { f.SetValue(edit, null); } catch { }
                    }
                }
        }

        private static IEnumerable<FieldInfo> AllFields(Type t)
        {
            for (var cur = t; cur != null; cur = cur.BaseType)
                foreach (var f in cur.GetFields(BindingAny))
                    yield return f;
        }

        /// <summary>
        /// 步骤③验证：
        /// a) MatchHit 的 public 字段覆盖 SortHelper 依赖的 X/Y/Phi/Score/Scale/Status，
        ///    保证 SortByPriorities/SortByRangeHeads 泛型可直接作用于合并后的点集；
        /// b) DedupAcrossTemplates 的判据：跨模板近点保留高分、同模板不判重、半径未知不判重、远距离保留。
        /// </summary>
        private static void VerifyStep3(Type vmType, Assembly asm, StringBuilder log)
        {
            var hitType = vmType.GetNestedType("MatchHit", BindingFlags.NonPublic);
            if (hitType == null) { Fail(log, "找不到私有嵌套类 MatchHit"); return; }

            // (a) 排序字段一致性
            string[] needed = { "X", "Y", "Phi", "Score", "Scale", "Status" };
            foreach (var f in needed)
                if (hitType.GetField(f, BindingFlags.Instance | BindingFlags.Public) == null)
                    Fail(log, "MatchHit 缺少排序字段 " + f);
            if (hitType.GetField("TplId", BindingFlags.Instance | BindingFlags.Public) == null)
                Fail(log, "MatchHit 缺少 TplId");
            if (_fail == 0) log.AppendLine("PASS MatchHit 排序字段与 Coord_Info 对齐（X/Y/Phi/Score/Scale/Status + TplId）");

            // (b) 去重算法：构造 MatchHit 列表（用 Coord_Info 默认值 + 反射改字段）
            var coordType = typeof(Coord_Info);
            var dedup = vmType.GetMethod("DedupAcrossTemplates", BindingFlags.Static | BindingFlags.NonPublic);
            if (dedup == null) { Fail(log, "找不到 DedupAcrossTemplates"); return; }

            var listType = typeof(List<>).MakeGenericType(hitType);
            var add = listType.GetMethod("Add");

            // help: 造一个 MatchHit
            Func<double, double, double, int, double, object> mk = (x, y, score, tplId, radius) =>
            {
                var c = Activator.CreateInstance(coordType);
                SetField(c, coordType, "X", x);
                SetField(c, coordType, "Y", y);
                SetField(c, coordType, "Score", score);
                return Activator.CreateInstance(hitType, c, tplId, "模板" + tplId, radius, 0.0);
            };

            // 用例1：跨模板近点 → 保留分数高的（tpl2 score 0.9 应淘汰 tpl1 score 0.5）
            {
                var list = Activator.CreateInstance(listType);
                add.Invoke(list, new[] { mk(100, 100, 0.5, 1, 50.0) });
                add.Invoke(list, new[] { mk(102, 101, 0.9, 2, 50.0) });
                var outList = (IEnumerable)dedup.Invoke(null, new object[] { list, 0.5 });
                var kept = outList.Cast<object>().ToList();
                if (kept.Count != 1) Fail(log, "去重用例1 期望保留1点，实际=" + kept.Count);
                else
                {
                    int id = Convert.ToInt32(GetField(kept[0], hitType, "TplId"));
                    if (id != 2) Fail(log, "去重用例1 应保留高分(tpl2)，实际 tpl=" + id);
                    else log.AppendLine("PASS 去重：跨模板近点保留分数高的");
                }
            }

            // 用例2：同模板近点 → 不判重（两点都保留）
            {
                var list = Activator.CreateInstance(listType);
                add.Invoke(list, new[] { mk(100, 100, 0.5, 1, 50.0) });
                add.Invoke(list, new[] { mk(100.5, 100, 0.9, 1, 50.0) });
                var outList = (IEnumerable)dedup.Invoke(null, new object[] { list, 0.5 });
                int cnt = outList.Cast<object>().Count();
                if (cnt != 2) Fail(log, "去重用例2 同模板不应判重，期望2点，实际=" + cnt);
                else log.AppendLine("PASS 去重：同模板近点不判重（交给 MaxOverlap）");
            }

            // 用例3：半径未知(<=0) → 不判重
            {
                var list = Activator.CreateInstance(listType);
                add.Invoke(list, new[] { mk(100, 100, 0.5, 1, 0.0) });
                add.Invoke(list, new[] { mk(101, 100, 0.9, 2, 50.0) });
                var outList = (IEnumerable)dedup.Invoke(null, new object[] { list, 0.5 });
                int cnt = outList.Cast<object>().Count();
                if (cnt != 2) Fail(log, "去重用例3 半径未知不应判重，期望2点，实际=" + cnt);
                else log.AppendLine("PASS 去重：半径未知不判重（避免误删）");
            }

            // 用例4：跨模板远距离 → 不判重
            {
                var list = Activator.CreateInstance(listType);
                add.Invoke(list, new[] { mk(100, 100, 0.5, 1, 50.0) });
                add.Invoke(list, new[] { mk(1000, 1000, 0.9, 2, 50.0) });
                var outList = (IEnumerable)dedup.Invoke(null, new object[] { list, 0.5 });
                int cnt = outList.Cast<object>().Count();
                if (cnt != 2) Fail(log, "去重用例4 远距离不应判重，期望2点，实际=" + cnt);
                else log.AppendLine("PASS 去重：跨模板远距离保留两点");
            }
        }

        /// <summary>
        /// 每模板独立干涉区域的验证（不触发 HALCON 原生调用）：
        /// a) 行程数组长度不一致的脏 JSON 会被归一化并判为"无区域"；
        /// b) 只有某个模板自己设了区域，IsCheckOverlap 才为真（不再只认模板1）；
        /// c) GetOutSideSetting：模板2 没设区域时 Has=false（绝不借用模板1 的区域）。
        /// </summary>
        /// <summary>
        /// [8] 真实 HALCON 干涉区域编解码。模板2+ 的区域只以行程数组存进 JSON，
        /// 取用时全靠 DecodeRegion 还原；这一步不真跑一次，就只能靠现场报"设置了不生效"。
        /// </summary>
        private static void VerifyStep8(Type tplType, StringBuilder log)
        {
            var tryEnc = tplType.GetMethod("TryEncodeRegion", BindingFlags.Public | BindingFlags.Static);
            var dec = tplType.GetMethod("DecodeRegion", BindingFlags.Public | BindingFlags.Static);
            if (tryEnc == null || dec == null) { Fail(log, "[8] 找不到 TryEncodeRegion/DecodeRegion"); return; }

            HalconDotNet.HObject box = null;
            try
            {
                HalconDotNet.HOperatorSet.GenRectangle1(out box, 100, 30, 119, 49);
                // 先直接跑一次原生调用，把真实异常打出来（TryEncodeRegion 内部 catch 掉了）
                try
                {
                    HalconDotNet.HOperatorSet.GetRegionRuns(box,
                        out HalconDotNet.HTuple hr, out HalconDotNet.HTuple hb, out HalconDotNet.HTuple he);
                    log.AppendLine("[8] 原生 GetRegionRuns OK: len=" + hr.Length
                        + " types=" + hr.Type + "/" + hb.Type + "/" + he.Type);
                    try
                    {
                        double[] dr = hr.DArr;
                        log.AppendLine("[8] DArr len=" + (dr == null ? -1 : dr.Length));
                    }
                    catch (Exception dex) { log.AppendLine("[8] DArr 抛异常: " + dex.GetType().Name + " " + dex.Message); }
                    try
                    {
                        HalconDotNet.HOperatorSet.GenRegionRuns(out HalconDotNet.HObject rr,
                            hr, hb, he);
                        log.AppendLine("[8] 原生 GenRegionRuns OK: count=" + rr.CountObj());
                    }
                    catch (Exception gex) { log.AppendLine("[8] GenRegionRuns 抛异常: " + gex.GetType().Name + " " + gex.Message); }
                }
                catch (Exception ex)
                {
                    log.AppendLine("[8] 原生 GetRegionRuns 抛异常: " + ex.GetType().Name + " " + ex.Message);
                }
                var encArgs = new object[] { box, null, null, null };
                bool ok = Convert.ToBoolean(tryEnc.Invoke(null, encArgs));
                var rows = encArgs[1] as int[];
                var begins = encArgs[2] as int[];
                var ends = encArgs[3] as int[];
                Check(log, ok && rows != null && rows.Length > 0
                        && begins != null && begins.Length == rows.Length
                        && ends != null && ends.Length == rows.Length,
                    "[8] 区域 → 行程数组编码成功",
                    "ok=" + ok + " len=" + (rows == null ? -1 : rows.Length));

                if (!ok || rows == null || rows.Length == 0) return;

                object backObj = dec.Invoke(null, new object[] { rows, begins, ends });
                var back = backObj as HalconDotNet.HObject;
                int cnt = -1;
                try { cnt = back == null ? -1 : back.CountObj(); } catch { cnt = -1; }
                Check(log, back != null && cnt >= 1, "[8] 行程数组还原成区域", "count=" + cnt);
                if (back == null || cnt < 1) return;

                HalconDotNet.HOperatorSet.AreaCenter(back, out HalconDotNet.HTuple area, out _, out _);
                Check(log, Math.Abs(area.D - 400) < 0.5, "[8] 还原后面积与原始一致（400）", "area=" + area.D);
            }
            catch (Exception ex)
            {
                Fail(log, "[8] 编解码抛异常：" + ex.GetType().Name + " " + ex.Message);
            }
            finally
            {
                try { box?.Dispose(); } catch { }
            }
        }

        /// <summary>
        /// [9] 端到端：按现场的操作顺序走一遍"给模板2 涂干涉区域 → 点确认 → 再打开/执行时取设置"。
        /// 这一步能同时抓住"存不进去"（编码失败）和"存进去取不出来"（解码/缓存）两类问题。
        /// </summary>
        private static void VerifyStep9(object vm, Type vmType, Type tplType, StringBuilder log)
        {
            var arr = (Array)GetField(vm, vmType, "_params");
            if (arr == null || arr.Length < 4) { Fail(log, "[9] _params 未初始化"); return; }
            object p2 = arr.GetValue(1);

            var osVmProp = vmType.GetProperty("EditOutSideViewModel", BindingFlags.Instance | BindingFlags.Public);
            if (osVmProp == null) { Fail(log, "[9] 找不到 EditOutSideViewModel"); return; }
            object osVm = osVmProp.GetValue(vm);
            Type osType = osVm.GetType();
            var editingField = osType.GetField("EditingRegion", BindingFlags.Instance | BindingFlags.Public);
            var commit = vmType.GetMethod("CommitInterference", BindingFlags.Instance | BindingFlags.NonPublic);
            var getSetting = vmType.GetMethod("GetOutSideSetting", BindingFlags.Instance | BindingFlags.NonPublic);
            if (editingField == null || commit == null || getSetting == null)
            { Fail(log, "[9] 关键成员缺失"); return; }

            HalconDotNet.HObject paint = null;
            try
            {
                // 模拟"在弹窗里涂了一块"：区域装进本次编辑的那份
                HalconDotNet.HOperatorSet.GenRectangle1(out paint, 100, 30, 119, 49);
                editingField.SetValue(osVm, paint);

                // 点【确认】后主界面做的事
                commit.Invoke(vm, new object[] { 2, p2 });

                bool has = Convert.ToBoolean(GetField(p2, tplType, "HasOutRegion"));
                var rows = GetField(p2, tplType, "OutRegionRows") as int[];
                Check(log, has && rows != null && rows.Length > 0,
                    "[9] 模板2 确认后写进自己的参数", "Has=" + has + " runs=" + (rows == null ? -1 : rows.Length));

                // "再次点开/执行"：取设置必须认这份区域
                object s = getSetting.Invoke(vm, new object[] { 2, p2 });
                bool has2 = Convert.ToBoolean(s.GetType().GetField("Has").GetValue(s));
                var region = s.GetType().GetField("Region").GetValue(s) as HalconDotNet.HObject;
                int cnt = -1;
                try { cnt = region == null ? -1 : region.CountObj(); } catch { cnt = -1; }
                Check(log, has2 && cnt >= 1,
                    "[9] 再次取设置时区域可用（重开弹窗能显示、执行能判）", "Has=" + has2 + " count=" + cnt);

                // 模板1 不能被这次操作污染（老配方通道必须干净）
                object p1 = arr.GetValue(0);
                bool p1Has = Convert.ToBoolean(GetField(p1, tplType, "HasOutRegion"));
                object finalRegion = osType.GetProperty("FinalRegion").GetValue(osVm);
                Check(log, !p1Has && finalRegion == null,
                    "[9] 模板1 的区域没被模板2 的操作改动",
                    "p1Has=" + p1Has + " finalNull=" + (finalRegion == null));
            }
            catch (Exception ex)
            {
                Fail(log, "[9] 抛异常：" + ex.GetType().Name + " " + (ex.InnerException?.Message ?? ex.Message));
            }
            finally
            {
                try { editingField.SetValue(osVm, null); } catch { }
                try { paint?.Dispose(); } catch { }
                // 还原成"没设过区域"，别影响后面段
                try
                {
                    SetField(p2, tplType, "HasOutRegion", false);
                    SetField(p2, tplType, "OutRegionRows", new int[0]);
                    SetField(p2, tplType, "OutRegionColBegins", new int[0]);
                    SetField(p2, tplType, "OutRegionColEnds", new int[0]);
                    vmType.GetMethod("InvalidateOutRegionCache",
                        BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(vm, new object[] { 2 });
                }
                catch { }
            }
        }

        private static void VerifyStep5(object vm, Type vmType, Type tplType, StringBuilder log)
        {
            // a) 脏数据归一化
            var arrType = Array.CreateInstance(tplType, 1);
            object dirty = Activator.CreateInstance(tplType);
            SetField(dirty, tplType, "HasOutRegion", true);
            SetField(dirty, tplType, "OutRegionRows", new[] { 1, 2 });
            SetField(dirty, tplType, "OutRegionColBegins", new[] { 3 });
            SetField(dirty, tplType, "OutRegionColEnds", new[] { 5, 6 });
            arrType.SetValue(dirty, 0);
            string json = (string)tplType.GetMethod("ToJson", BindingFlags.Static | BindingFlags.Public)
                .Invoke(null, new object[] { arrType });
            Array back = (Array)tplType.GetMethod("FromJson", BindingFlags.Static | BindingFlags.Public)
                .Invoke(null, new object[] { json });
            if (back == null || back.Length == 0) Fail(log, "[5] 脏行程 JSON 解析失败");
            else
            {
                object r = back.GetValue(0);
                bool has = Convert.ToBoolean(GetField(r, tplType, "HasOutRegion"));
                int rows = ((Array)GetField(r, tplType, "OutRegionRows")).Length;
                Check(log, !has && rows == 0, "[5] 行程数组长度不一致 → 归一化为无区域",
                    "HasOutRegion=" + has + " rowsLen=" + rows);
            }

            // b) IsCheckOverlap 认模板2+ 自己的区域
            var arrObj = (Array)GetField(vm, vmType, "_params");
            if (arrObj == null || arrObj.Length < 4) { Fail(log, "[5] _params 未初始化"); return; }
            object p1 = arrObj.GetValue(0);
            object p2 = arrObj.GetValue(1);
            SetField(p1, tplType, "HasOutRegion", false);
            SetField(p2, tplType, "HasOutRegion", false);
            bool overlapNo = Convert.ToBoolean(vmType.GetProperty("IsCheckOverlap").GetValue(vm));
            SetField(p2, tplType, "HasOutRegion", true);
            bool overlapYes = Convert.ToBoolean(vmType.GetProperty("IsCheckOverlap").GetValue(vm));
            Check(log, !overlapNo && overlapYes, "[5] IsCheckOverlap 认模板2 的干涉区域",
                "no=" + overlapNo + " yes=" + overlapYes);

            // c) 未设区域的模板不借用别人的区域
            var getSetting = vmType.GetMethod("GetOutSideSetting", BindingFlags.Instance | BindingFlags.NonPublic);
            if (getSetting == null) { Fail(log, "[5] 找不到 GetOutSideSetting"); return; }
            SetField(p2, tplType, "HasOutRegion", false);
            object s2 = getSetting.Invoke(vm, new object[] { 2, p2 });
            bool has2 = Convert.ToBoolean(s2.GetType().GetField("Has").GetValue(s2));
            Check(log, !has2, "[5] 模板2 未设区域 → Has=false（不共用模板1）", "Has=" + has2);

            SetField(vm, vmType, "_currentTplId", 1);
            log.AppendLine("[5] 完成");
        }

        private static void VerifyStep4(object vm, Type vmType, Type editType, Type tplType, StringBuilder log)
        {
            var arrField = vmType.GetField("_params", BindingAny);
            var arr = (Array)arrField.GetValue(vm);
            if (arr == null || arr.Length < 4) { Fail(log, "[4] _params 未初始化"); return; }

            // 模板1：旧字段为准。设旧 MinScore = 0.31，模板1 JSON 参数 = 0.99，读 Cur 应为 0.31
            SetField(vm, vmType, "_MinScore", 0.31);
            var p1 = arr.GetValue(0);
            SetField(p1, tplType, "MinScore", 0.99);
            double cur1 = Convert.ToDouble(vmType.GetProperty("CurMinScore").GetValue(vm));
            Check(log, Math.Abs(cur1 - 0.31) < 1e-9, "[4] 模板1 CurMinScore 读旧字段", cur1 + " 期望 0.31");

            // 模板2：读自己的 TplParamSet。设模板2 MinScore = 0.77，切到模板2后 Cur 应为 0.77
            var p2 = arr.GetValue(1);
            SetField(p2, tplType, "MinScore", 0.77);
            SetField(p2, tplType, "Enabled", true);
            SetField(vm, vmType, "_currentTplId", 2);
            double cur2 = Convert.ToDouble(vmType.GetProperty("CurMinScore").GetValue(vm));
            Check(log, Math.Abs(cur2 - 0.77) < 1e-9, "[4] 模板2 CurMinScore 读自身 JSON", cur2 + " 期望 0.77");

            // 切换后旧字段不能被污染：_MinScore 仍是 0.31（模板1的值）
            double oldAgain = Convert.ToDouble(vmType.GetField("_MinScore", BindingAny).GetValue(vm));
            Check(log, Math.Abs(oldAgain - 0.31) < 1e-9, "[4] 切到模板2后旧字段未被污染", oldAgain + " 期望 0.31");

            // 角度补偿字段保持初始 0：模板2 ModePhi 未被写入
            double modePhi = Convert.ToDouble(p2.GetType().GetField("ModePhi").GetValue(p2));
            Check(log, Math.Abs(modePhi) < 1e-12, "[4] 模板2 ModePhi 保持初始 0", modePhi.ToString());

            // 模板列表项可创建
            var itemType = asmType(tplType, "Plugin.Matching.Model.TplItemModel");
            if (itemType != null)
            {
                object item = Activator.CreateInstance(itemType);
                SetField(item, itemType, "_Id", 2);
                SetField(item, itemType, "_Name", "模板2");
                Check(log, Convert.ToInt32(itemType.GetProperty("Id").GetValue(item)) == 2,
                    "[4] TplItemModel 可用", "ok");
            }

            SetField(vm, vmType, "_currentTplId", 1);
            log.AppendLine("[4] 完成");
        }

        private static Type asmType(Type known, string fullName)
        {
            return known.Assembly.GetType(fullName, false);
        }

        private static void Check(StringBuilder log, bool ok, string name, string detail)
        {
            if (ok) Pass(log, name);
            else Fail(log, name + " -> " + detail);
        }

        /// <summary>
        /// [6] 新建模板默认值必须是现场惯用的一套（与"新建模板"界面显示一致），
        /// 且角度写成 180/-180 时会让 HALCON 拿到合法的 angle_extent。
        /// </summary>
        private static void VerifyDefaults(object vm, Type vmType, Type tplType, StringBuilder log)
        {
            var create = tplType.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
            if (create == null) { Fail(log, "[6] 找不到 TplParamSet.Create"); return; }
            object tpl = create.Invoke(null, new object[] { 2 });
            if (tpl == null) { Fail(log, "[6] TplParamSet.Create 返回 null"); return; }

            Expect(log, tpl, tplType, "Levels", 3, "[6] 默认 金字塔层级=3");
            Expect(log, tpl, tplType, "MinScore", 0.5, "[6] 默认 匹配分数=0.5");
            Expect(log, tpl, tplType, "GreedDeg", 0.5, "[6] 默认 贪婪度=0.5");
            Expect(log, tpl, tplType, "MaxOverlap", 0.1, "[6] 默认 最大重叠=0.1");
            Expect(log, tpl, tplType, "Threshold", 40, "[6] 默认 梯度高阈值=40");
            Expect(log, tpl, tplType, "MinThreshold", 20, "[6] 默认 梯度低阈值=20");
            Expect(log, tpl, tplType, "MinLength", 0, "[6] 默认 最小对比度=0");
            Expect(log, tpl, tplType, "StartPhi", 180, "[6] 默认 最小角度=180");
            Expect(log, tpl, tplType, "EndPhi", -180, "[6] 默认 最大角度=-180");
            Expect(log, tpl, tplType, "AngleStep", 0, "[6] 默认 角度步长=0");
            Expect(log, tpl, tplType, "MinScale", 1, "[6] 默认 最小比例=1");
            Expect(log, tpl, tplType, "MaxScale", 1, "[6] 默认 最大比例=1");
            Expect(log, tpl, tplType, "ScaleStep", 0, "[6] 默认 缩放步长=0");
            Expect(log, tpl, tplType, "CompType", 2, "[6] 默认 极性=黑白对比局部不一致");
            Expect(log, tpl, tplType, "Optimization", 1, "[6] 默认 精细程度=正常");

            // 运行时新建的模板2 也必须是这套值（证明界面读到的就是它）
            var parr = GetField(vm, vmType, "_params") as Array;
            if (parr == null || parr.Length < 2) Fail(log, "[6] _params 未初始化");
            else
            {
                object p2 = parr.GetValue(1);
                Expect(log, p2, tplType, "Levels", 3, "[6] 运行时模板2 的 Levels=3");
                Expect(log, p2, tplType, "GreedDeg", 0.5, "[6] 运行时模板2 的 GreedDeg=0.5");
            }

            // 角度归一化：180/-180 必须变成 -180/180（HALCON angle_extent >= 0），正常范围不动
            var norm = tplType.GetMethod("NormalizeAngleRange", BindingFlags.Static | BindingFlags.Public);
            if (norm == null) { Fail(log, "[6] 找不到 NormalizeAngleRange"); return; }

            object[] reversed = { 180.0, -180.0 };
            norm.Invoke(null, reversed);
            Check(log, Math.Abs((double)reversed[0] + 180) < 1e-9 && Math.Abs((double)reversed[1] - 180) < 1e-9,
                "[6] 180/-180 归一化为 -180/180", reversed[0] + "/" + reversed[1]);

            object[] normal = { -30.0, 30.0 };
            norm.Invoke(null, normal);
            Check(log, Math.Abs((double)normal[0] + 30) < 1e-9 && Math.Abs((double)normal[1] - 30) < 1e-9,
                "[6] 正常角度范围(-30/30)不被改动", normal[0] + "/" + normal[1]);

            log.AppendLine("[6] 完成");
        }

        private static void Expect(StringBuilder log, object obj, Type type, string field, double expected, string name)
        {
            double v = Convert.ToDouble(GetField(obj, type, field));
            Check(log, Math.Abs(v - expected) < 1e-9, name, v + " 期望 " + expected);
        }

        /// <summary>
        /// [7] a) 新增模板的匹配分数/贪婪度/最大重叠必须沿用模板1（之后各改各的）；
        ///     b) 编辑模板2 时涂抹区只写它自己那份，绝不动模板1 的 finalRegion。
        /// </summary>
        private static void VerifyStep7(object vm, Type vmType, Type editType, Type tplType, StringBuilder log)
        {
            // a) 设一套模板1 的值，再新增模板，检查新模板继承
            SetField(vm, vmType, "_MinScore", 0.61);
            SetField(vm, vmType, "_GreedDeg", 0.43);
            SetField(vm, vmType, "_MaxOverlap", 0.19);
            var arr = GetField(vm, vmType, "_params") as Array;
            if (arr == null || arr.Length < 4) { Fail(log, "[7] _params 未初始化"); return; }
            SetField(arr.GetValue(1), tplType, "Enabled", true);   // 让新增落到 3 号槽
            // 列表按 Activated 判空：模板2 必须是"已新增"才占住 2 号槽，否则新增会落回 2 号
            SetField(arr.GetValue(1), tplType, "Activated", true);
            var add = vmType.GetMethod("AddTemplate", BindingFlags.Instance | BindingFlags.NonPublic);
            if (add == null) { Fail(log, "[7] 找不到 AddTemplate"); return; }
            add.Invoke(vm, null);

            arr = GetField(vm, vmType, "_params") as Array;
            object p3 = arr.GetValue(2);
            Check(log, Math.Abs(Convert.ToDouble(GetField(p3, tplType, "MinScore")) - 0.61) < 1e-9,
                "[7] 新增模板沿用模板1 匹配分数",
                GetField(p3, tplType, "MinScore") + " 期望 0.61");
            Check(log, Math.Abs(Convert.ToDouble(GetField(p3, tplType, "GreedDeg")) - 0.43) < 1e-9,
                "[7] 新增模板沿用模板1 贪婪度",
                GetField(p3, tplType, "GreedDeg") + " 期望 0.43");
            Check(log, Math.Abs(Convert.ToDouble(GetField(p3, tplType, "MaxOverlap")) - 0.19) < 1e-9,
                "[7] 新增模板沿用模板1 最大重叠",
                GetField(p3, tplType, "MaxOverlap") + " 期望 0.19");
            Check(log, !Convert.ToBoolean(GetField(p3, tplType, "Enabled")),
                "[7] 新增模板默认停用（待学习）", GetField(p3, tplType, "Enabled").ToString());

            // b) 涂抹区隔离：模板2 从自己的 JSON 还原，模板1 的 finalRegion 不被覆盖
            var edit = GetField(vm, vmType, "_editViewModel");
            var p2 = arr.GetValue(1);
            SetField(p2, tplType, "HasBuildMask", true);
            SetField(p2, tplType, "BuildMaskRows", new[] { 5 });
            SetField(p2, tplType, "BuildMaskColBegins", new[] { 6 });
            SetField(p2, tplType, "BuildMaskColEnds", new[] { 9 });
            SetField(vm, vmType, "_currentTplId", 2);
            editType.GetMethod("PreparePaintRegion", BindingFlags.Instance | BindingFlags.Public)
                .Invoke(edit, null);

            object paint2 = GetField(edit, editType, "_paintRegion");
            Check(log, RegionHasPixels(paint2), "[7] 编辑模板2 时还原它自己的涂抹区", "空区域");
            object final1 = GetField(edit, editType, "finalRegion");
            Check(log, !RegionHasPixels(final1), "[7] 编辑模板2 不覆盖模板1 的涂抹区", "被改动");

            // 清空后确认 → 模板2 的标记必须清掉（不能把空区域当成有区域存下去）
            SetField(edit, editType, "_paintRegion", null);
            editType.GetMethod("CommitPaintRegion", BindingFlags.Instance | BindingFlags.Public)
                .Invoke(edit, null);
            Check(log, !Convert.ToBoolean(GetField(p2, tplType, "HasBuildMask")),
                "[7] 清除涂抹后模板2 标记被清掉", GetField(p2, tplType, "HasBuildMask").ToString());

            // 模板1 通道不受影响：切回模板1 后 PaintRegion 就是 finalRegion
            SetField(vm, vmType, "_currentTplId", 1);
            log.AppendLine("[7] 完成");
        }

        /// <summary>区域是否真的有像素（未初始化/空对象都算没有，用反射避免引 HALCON 类型）。</summary>
        private static bool RegionHasPixels(object obj)
        {
            if (obj == null) return false;
            try
            {
                var t = obj.GetType();
                var isInit = t.GetMethod("IsInitialized", Type.EmptyTypes);
                if (isInit != null && !Convert.ToBoolean(isInit.Invoke(obj, null))) return false;
                var count = t.GetMethod("CountObj", Type.EmptyTypes);
                if (count != null) return Convert.ToInt32(count.Invoke(obj, null)) > 0;
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// [10] 模板列表只显示"已新增"的模板（没被新增/复制占用过的空槽位不显示）：
        ///   a) Create：模板1 已存在，模板2+ 未新增；
        ///   b) Activated 参与 JSON 往返（否则保存后已新增的模板会被滤掉）；
        ///   c) 4 个空壳只列出模板1，新增后变 2 项；
        ///   d) 老配方（无 Activated 字段）里已启用的模板被提升，照旧显示；
        ///   e) 删除后该模板从列表消失。
        /// </summary>
        private static void VerifyStep10(object vm, Type vmType, Type tplType, StringBuilder log)
        {
            var create = tplType.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
            if (create == null) { Fail(log, "[10] 找不到 TplParamSet.Create"); return; }

            object c1 = create.Invoke(null, new object[] { 1 });
            object c2 = create.Invoke(null, new object[] { 2 });
            Check(log, Convert.ToBoolean(GetField(c1, tplType, "Activated"))
                    && !Convert.ToBoolean(GetField(c2, tplType, "Activated")),
                "[10] Create：模板1 已存在、模板2 未新增",
                "t1=" + GetField(c1, tplType, "Activated") + " t2=" + GetField(c2, tplType, "Activated"));

            var pair = Array.CreateInstance(tplType, 2);
            pair.SetValue(c1, 0);
            pair.SetValue(c2, 1);
            SetField(c2, tplType, "Activated", true);
            var toJson = tplType.GetMethod("ToJson", BindingFlags.Static | BindingFlags.Public);
            var fromJson = tplType.GetMethod("FromJson", BindingFlags.Static | BindingFlags.Public);
            string json = (string)toJson.Invoke(null, new object[] { pair });
            var back = (Array)fromJson.Invoke(null, new object[] { json });
            Check(log, back != null && back.Length == 2
                    && Convert.ToBoolean(GetField(back.GetValue(0), tplType, "Activated"))
                    && Convert.ToBoolean(GetField(back.GetValue(1), tplType, "Activated")),
                "[10] JSON 往返保留 Activated", "json=" + (json == null ? "null" : "ok"));

            var shells = Array.CreateInstance(tplType, 4);
            for (int i = 0; i < 4; i++) shells.SetValue(create.Invoke(null, new object[] { i + 1 }), i);
            SetField(vm, vmType, "_params", shells);
            var refresh = vmType.GetMethod("RefreshTplItems", BindingFlags.Instance | BindingFlags.Public);
            var itemsProp = vmType.GetProperty("TplItems", BindingFlags.Instance | BindingFlags.Public);
            if (refresh == null || itemsProp == null) { Fail(log, "[10] 找不到 RefreshTplItems/TplItems"); return; }
            refresh.Invoke(vm, null);
            int n1 = ItemCount(itemsProp.GetValue(vm));
            Check(log, n1 == 1, "[10] 未新增的模板不显示（只列模板1）", "count=" + n1);

            var add = vmType.GetMethod("AddTemplate", BindingFlags.Instance | BindingFlags.NonPublic);
            if (add == null) { Fail(log, "[10] 找不到 AddTemplate"); return; }
            add.Invoke(vm, null);
            refresh.Invoke(vm, null);
            int n2 = ItemCount(itemsProp.GetValue(vm));
            bool act2 = Convert.ToBoolean(GetField(shells.GetValue(1), tplType, "Activated"));
            Check(log, n2 == 2 && act2, "[10] 新增后模板2 进入列表", "count=" + n2 + " Activated=" + act2);

            // 老配方兜底：无 Activated 字段但有句柄/已启用/有区域的模板必须照旧显示
            var legacy = Array.CreateInstance(tplType, 4);
            for (int i = 0; i < 4; i++) legacy.SetValue(create.Invoke(null, new object[] { i + 1 }), i);
            SetField(legacy.GetValue(3), tplType, "Enabled", true);
            var promote = vmType.GetMethod("PromoteLegacyTemplates", BindingFlags.Instance | BindingFlags.NonPublic);
            if (promote == null) { Fail(log, "[10] 找不到 PromoteLegacyTemplates"); return; }
            promote.Invoke(vm, new object[] { legacy });
            SetField(vm, vmType, "_params", legacy);
            SetField(vm, vmType, "_currentTplId", 1);
            refresh.Invoke(vm, null);
            int n3 = ItemCount(itemsProp.GetValue(vm));
            Check(log, n3 == 2, "[10] 老配方已启用模板提升后照旧显示（模板1+4）", "count=" + n3);

            SetField(vm, vmType, "_currentTplId", 4);
            var del = vmType.GetMethod("DeleteTemplate", BindingFlags.Instance | BindingFlags.NonPublic);
            if (del == null) { Fail(log, "[10] 找不到 DeleteTemplate"); return; }
            del.Invoke(vm, null);
            refresh.Invoke(vm, null);
            int n4 = ItemCount(itemsProp.GetValue(vm));
            Check(log, n4 == 1, "[10] 删除后该模板从列表消失", "count=" + n4);

            SetField(vm, vmType, "_currentTplId", 1);
            log.AppendLine("[10] 完成");
        }

        /// <summary>
        /// [11] 跨模板去重参数进配方（面板可调）：
        ///   a) 面板写入落到持久化字段（开关 Mode 1/2、系数）；
        ///   b) BinaryFormatter 往返保留（真进配方，不再是运行时旋钮）；
        ///   c) 老配方没有这两个字段（读出 0）→ 反序列化钩子兜底为 启用 + 0.5；
        ///   d) 系数被写坏（0）时 setter/getter 兜底 0.5。
        /// </summary>
        private static void VerifyStep11(object vm, Type vmType, StringBuilder log)
        {
            var modeF = FindField(vmType, "CrossTplDedupMode");
            var coeffF = FindField(vmType, "CrossTplDedupRadiusCoeff");
            if (modeF == null || coeffF == null)
            {
                Fail(log, "[11] 找不到持久化字段 CrossTplDedupMode/CrossTplDedupRadiusCoeff");
                return;
            }
            var onProp = vmType.GetProperty("EnableCrossTplDedup");
            var coeffProp = vmType.GetProperty("CrossTplDedupCoeff");
            if (onProp == null || coeffProp == null)
            {
                Fail(log, "[11] 找不到 EnableCrossTplDedup/CrossTplDedupCoeff 属性");
                return;
            }

            onProp.SetValue(vm, false);
            Check(log, Convert.ToInt32(modeF.GetValue(vm)) == 2 && !Convert.ToBoolean(onProp.GetValue(vm)),
                "[11] 关闭去重 → Mode=2", "mode=" + modeF.GetValue(vm));
            onProp.SetValue(vm, true);
            Check(log, Convert.ToInt32(modeF.GetValue(vm)) == 1,
                "[11] 开启去重 → Mode=1", "mode=" + modeF.GetValue(vm));

            coeffProp.SetValue(vm, 0.8);
            Check(log, Math.Abs(Convert.ToDouble(coeffF.GetValue(vm)) - 0.8) < 1e-9,
                "[11] 系数写入持久化字段", coeffF.GetValue(vm).ToString());
            coeffProp.SetValue(vm, 0.0);
            Check(log, Math.Abs(Convert.ToDouble(coeffF.GetValue(vm)) - 0.5) < 1e-9,
                "[11] 系数 0 被兜底成 0.5", coeffF.GetValue(vm).ToString());

            // b) 真进配方：BinaryFormatter 往返后开关/系数不变
            onProp.SetValue(vm, false);
            coeffProp.SetValue(vm, 0.8);
            NullHalconFields(vm, vmType);
            object back;
            using (var ms = new MemoryStream())
            {
                new BinaryFormatter().Serialize(ms, vm);
                ms.Position = 0;
                back = new BinaryFormatter().Deserialize(ms);
            }
            object backMode = FindField(back.GetType(), "CrossTplDedupMode")?.GetValue(back);
            object backCoeff = FindField(back.GetType(), "CrossTplDedupRadiusCoeff")?.GetValue(back);
            Check(log, Convert.ToInt32(backMode) == 2
                    && Math.Abs(Convert.ToDouble(backCoeff) - 0.8) < 1e-9,
                "[11] BinaryFormatter 往返保留去重开关与系数",
                "mode=" + backMode + " coeff=" + backCoeff);

            // c) 老配方：流里没有这两个字段 → 读出 0 → 钩子归一成 启用 + 0.5
            modeF.SetValue(vm, 0);
            coeffF.SetValue(vm, 0.0);
            var onDeser = vmType.GetMethods(BindingAny).FirstOrDefault(
                x => x.Name == "OnDeserializedForMultiTemplate" && x.GetParameters().Length == 1);
            if (onDeser == null) { Fail(log, "[11] 找不到 OnDeserializedForMultiTemplate"); return; }
            onDeser.Invoke(vm, new object[] { default(StreamingContext) });
            Check(log, Convert.ToInt32(modeF.GetValue(vm)) == 1
                    && Math.Abs(Convert.ToDouble(coeffF.GetValue(vm)) - 0.5) < 1e-9,
                "[11] 老配方(0/0)兜底为 启用 + 0.5",
                "mode=" + modeF.GetValue(vm) + " coeff=" + coeffF.GetValue(vm));

            onProp.SetValue(vm, true);
            log.AppendLine("[11] 完成");
        }

        /// <summary>
        /// [12] 现场老配方的 DedupRadius 全是 0（JSON 里写 0），以前只有模板1 会兜底算半径，
        /// 模板2/3/4 恒返回 0 → DedupAcrossTemplates 里"半径<=0 不判重"把所有跨模板点跳过，
        /// 面板开了去重也完全没效果。这里验证：
        ///   a) RadiusFromRoiBox：按学习框对角线一半算；
        ///   b) GetTemplateRadius：模板1/2/3/4 各自按自己的学习框兜底算并写回 DedupRadius（互不借用）；
        ///   c) 拿兜底算出的半径真跑 DedupAcrossTemplates：跨模板近点被合并、远点保留；
        ///   d) 没学习框、没句柄的模板半径返回 0（不误删）。
        /// </summary>
        private static void VerifyStep12(object vm, Type vmType, Type tplType, Assembly asm,
            StringBuilder log)
        {
            var boxFn = tplType.GetMethod("RadiusFromRoiBox", BindingFlags.Public | BindingFlags.Static);
            if (boxFn == null) { Fail(log, "[12] 找不到 TplParamSet.RadiusFromRoiBox"); return; }

            // a) 学习框对角线一半
            double r1 = Convert.ToDouble(boxFn.Invoke(null, new object[] { 0.0, 0.0, 60.0, 80.0 }));
            Check(log, Math.Abs(r1 - 50.0) < 1e-9, "[12] RadiusFromRoiBox(60x80)=50", "r=" + r1);
            double rBad = Convert.ToDouble(boxFn.Invoke(null, new object[] { 10.0, 10.0, 10.0, 10.0 }));
            Check(log, rBad == 0.0, "[12] RadiusFromRoiBox(零面积)=0（不判重）", "r=" + rBad);

            // b) 每个模板各用各的学习框兜底（模拟现场老配方：DedupRadius=0，HasTplRoi=true）
            var getRadius = vmType.GetMethod("GetTemplateRadius", BindingFlags.Instance | BindingFlags.NonPublic);
            if (getRadius == null) { Fail(log, "[12] 找不到 GetTemplateRadius"); return; }
            // 上一段 [11] 调过 OnDeserialized 钩子把 _params 置 null 了，按真实加载路径重建一次
            if (GetField(vm, vmType, "_params") == null) Invoke(vmType, vm, "EnsureRuntime");
            var arr = (Array)GetField(vm, vmType, "_params");
            if (arr == null || arr.Length < 4) { Fail(log, "[12] _params 未初始化"); return; }

            // 模板2 的学习框：208 x 149 → 半径≈127.7；模板3：153 x 136 → 半径≈102.4；模板4：120 x 160 → 100
            double[][] boxes =
            {
                new[] { 100.0, 100.0, 160.0, 180.0 },   // 模板1: 60 x 80 → 50
                new[] { 1601.27, 2613.01, 1809.03, 2762.05 },
                new[] { 1567.73, 3283.83, 1720.55, 3419.80 },
                new[] { 10.0, 20.0, 130.0, 180.0 },
            };
            var radii = new double[4];
            for (int i = 0; i < 4; i++)
            {
                object p = arr.GetValue(i);
                SetField(p, tplType, "DedupRadius", 0.0);
                SetField(p, tplType, "HasTplRoi", true);
                SetField(p, tplType, "TplRow1", boxes[i][0]);
                SetField(p, tplType, "TplCol1", boxes[i][1]);
                SetField(p, tplType, "TplRow2", boxes[i][2]);
                SetField(p, tplType, "TplCol2", boxes[i][3]);
                double expected = Convert.ToDouble(boxFn.Invoke(null,
                    new object[] { boxes[i][0], boxes[i][1], boxes[i][2], boxes[i][3] }));
                object rv = getRadius.Invoke(vm, new object[] { i + 1, p });
                radii[i] = Convert.ToDouble(rv);
                double cached = Convert.ToDouble(GetField(p, tplType, "DedupRadius"));
                Check(log, Math.Abs(radii[i] - expected) < 1e-6 && Math.Abs(cached - expected) < 1e-6,
                    "[12] 模板" + (i + 1) + " 半径按自己的学习框兜底并缓存",
                    "r=" + radii[i].ToString("0.00") + " expected=" + expected.ToString("0.00")
                    + " cached=" + cached.ToString("0.00"));
            }
            Check(log, radii[1] > 0 && radii[2] > 0 && radii[3] > 0
                    && Math.Abs(radii[1] - radii[2]) > 1.0,
                "[12] 模板2/3/4 半径互不相同（各用各的框，不再恒为0）",
                "r2=" + radii[1].ToString("0.00") + " r3=" + radii[2].ToString("0.00")
                + " r4=" + radii[3].ToString("0.00"));

            // d) 没学习框、没句柄的模板 → 0（不误删）
            {
                object p = arr.GetValue(2);
                SetField(p, tplType, "DedupRadius", 0.0);
                SetField(p, tplType, "HasTplRoi", false);
                object savedModels = GetField(vm, vmType, "TplModels");
                SetField(vm, vmType, "TplModels", null); // 句柄数组[2] 取不到 → 不触发 HALCON
                double r0 = Convert.ToDouble(getRadius.Invoke(vm, new object[] { 3, p }));
                SetField(vm, vmType, "TplModels", savedModels);
                Check(log, r0 == 0.0, "[12] 无学习框/无句柄的模板半径=0（该模板不参与判重）", "r=" + r0);
                // 还原模板3 的框，供后面用例使用
                SetField(p, tplType, "HasTplRoi", true);
                SetField(p, tplType, "TplRow1", boxes[2][0]);
                SetField(p, tplType, "TplCol1", boxes[2][1]);
                SetField(p, tplType, "TplRow2", boxes[2][2]);
                SetField(p, tplType, "TplCol2", boxes[2][3]);
                SetField(p, tplType, "DedupRadius", radii[2]);
            }

            // c) 用模板2/3 各自兜底算出的半径真跑一次跨模板去重：
            //    同一目标（相距 6px）→ 合并成 1 点；另一个目标（相距 800px）→ 保留
            var hitType = vmType.GetNestedType("MatchHit", BindingFlags.NonPublic);
            var dedup = vmType.GetMethod("DedupAcrossTemplates",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (hitType == null || dedup == null) { Fail(log, "[12] 找不到 MatchHit/DedupAcrossTemplates"); return; }
            var coordType = typeof(Coord_Info);
            var listType = typeof(List<>).MakeGenericType(hitType);
            var add = listType.GetMethod("Add");
            Func<double, double, double, int, object> mk = (x, y, score, tplId) =>
            {
                var c = Activator.CreateInstance(coordType);
                SetField(c, coordType, "X", x);
                SetField(c, coordType, "Y", y);
                SetField(c, coordType, "Score", score);
                return Activator.CreateInstance(hitType, c, tplId, "模板" + tplId,
                    radii[Math.Max(0, Math.Min(tplId - 1, 3))], 0.0);
            };
            {
                var list = Activator.CreateInstance(listType);
                add.Invoke(list, new[] { mk(500, 500, 0.82, 2) });     // 模板2 命中
                add.Invoke(list, new[] { mk(506, 503, 0.75, 3) });     // 模板3 命中同一目标（低分）
                add.Invoke(list, new[] { mk(1300, 500, 0.90, 3) });    // 模板3 另一个目标
                var outList = (IEnumerable)dedup.Invoke(null, new object[] { list, 0.5 });
                var kept = outList.Cast<object>().ToList();
                bool merged = kept.Count == 2;
                bool keptHigh = merged && Convert.ToInt32(GetField(kept.Cast<object>()
                    .FirstOrDefault(o => Math.Abs(Convert.ToDouble(GetField(o, hitType, "X")) - 500) < 20),
                    hitType, "TplId")) == 2;
                Check(log, merged && keptHigh,
                    "[12] 模板2/3 半径兜底后跨模板近点真被合并（保留高分模板2）+ 远点保留",
                    "kept=" + kept.Count);
            }
        }

        // ===== [13] 保存安全（HALCON #4056）、学习框只在学习中显示、保存不污染运行态预览 =====
        private static void VerifyStep13(Type vmType, Type tplType, Type editType, Assembly asm,
            StringBuilder log)
        {
            // a) EditOutSideViewModel.FinalRegion 残留未初始化 HObject：序列化不应抛异常，
            //    且 OnSerializing 把它清成 null（原来保存会弹 HALCON #4056 object-ID is NULL）
            var osType = asm.GetType("Plugin.Matching.ViewModels.EditOutSideViewModel", true);
            object os = CreateUninitialized(osType);
            var frField = FindField(osType, "<FinalRegion>k__BackingField");
            if (frField == null) { Fail(log, "[13] 找不到 FinalRegion 后备字段"); }
            else
            {
                var bad = new HalconDotNet.HObject(); // 未初始化
                frField.SetValue(os, bad);
                bool threw = false;
                byte[] bytes = null;
                try
                {
                    using (var ms = new MemoryStream())
                    {
                        new BinaryFormatter().Serialize(ms, os);
                        bytes = ms.ToArray();
                    }
                }
                catch (Exception ex) { threw = true; log.AppendLine("[13] 序列化异常: " + ex.Message); }
                Check(log, !threw, "[13] 未初始化 FinalRegion 序列化不抛 #4056（OnSerializing 已清理）",
                    "序列化未初始化 FinalRegion 抛异常");
                object back = null;
                try
                {
                    using (var ms = new MemoryStream(bytes ?? new byte[0]))
                        back = new BinaryFormatter().Deserialize(ms);
                }
                catch { }
                Check(log, back != null && frField.GetValue(back) == null,
                    "[13] 未初始化 FinalRegion 保存后落盘为 null（不写非法句柄）",
                    "反序列化后 FinalRegion 仍非 null 或反序列化失败");
            }

            // b) EditViewModel.finalRegion 从未涂过（初始为 null）也能安全保存；残留未初始化对象同样被清理
            object ev = Activator.CreateInstance(editType);
            var frEdit = FindField(editType, "finalRegion");
            bool editInitOk = frEdit != null && frEdit.GetValue(ev) == null;
            Check(log, editInitOk, "[13] EditViewModel.finalRegion 初始为 null（不再构造未初始化 HObject）",
                "EditViewModel.finalRegion 初始不是 null");
            if (frEdit != null)
            {
                frEdit.SetValue(ev, new HalconDotNet.HObject());
                bool threw = false;
                try
                {
                    using (var ms = new MemoryStream()) new BinaryFormatter().Serialize(ms, ev);
                }
                catch (Exception ex) { threw = true; log.AppendLine("[13] EditVM 序列化异常: " + ex.Message); }
                Check(log, !threw && frEdit.GetValue(ev) == null,
                    "[13] EditViewModel 未初始化涂抹区保存前被清成 null（不报 #4056）",
                    "EditViewModel 序列化失败或未清理未初始化 finalRegion");
            }

            // c) MatchingViewModel 的 OutImage/TemplateFullImage/CutImageDisable 未初始化时保存前清 null
            {
                object vm3 = CreateUninitialized(vmType);
                WireVm(vm3, vmType, editType, log);
                NullHalconFields(vm3, vmType);
                var oi = FindField(vmType, "OutImage");
                var tfi = FindField(vmType, "TemplateFullImage");
                var cid = FindField(vmType, "CutImageDisable");
                oi.SetValue(vm3, new HalconDotNet.HObject());
                tfi.SetValue(vm3, new HalconDotNet.HObject());
                cid.SetValue(vm3, new HalconDotNet.HObject());
                bool threw = false;
                try
                {
                    using (var ms = new MemoryStream()) new BinaryFormatter().Serialize(ms, vm3);
                }
                catch (Exception ex) { threw = true; log.AppendLine("[13] 匹配VM 序列化异常: " + ex.Message); }
                Check(log, !threw && oi.GetValue(vm3) == null && tfi.GetValue(vm3) == null
                        && cid.GetValue(vm3) == null,
                    "[13] 匹配模块未初始化图像字段保存前清 null（保存不再弹 #4056）",
                    "匹配模块序列化失败或未清理未初始化 HObject");
            }

            // d) 不点学习时 ApplyTplRoi 只静默更新 RoiList 几何，不依赖窗口/不画学习框
            {
                object vm4 = CreateUninitialized(vmType);
                WireVm(vm4, vmType, editType, log);
                object p = Activator.CreateInstance(tplType);
                SetField(p, tplType, "HasTplRoi", true);
                SetField(p, tplType, "TplRow1", 11.0);
                SetField(p, tplType, "TplCol1", 22.0);
                SetField(p, tplType, "TplRow2", 111.0);
                SetField(p, tplType, "TplCol2", 122.0);
                var apply = vmType.GetMethod("ApplyTplRoi", BindingFlags.Instance | BindingFlags.NonPublic);
                object roiList = new Dictionary<string, object>();
                // RoiList 字段的真实类型是 Dictionary<string, ROI>，新建实例赋值
                var rlField = FindField(vmType, "RoiList");
                var realDict = Activator.CreateInstance(rlField.FieldType);
                rlField.SetValue(vm4, realDict);
                bool threw = false;
                try
                {
                    if (apply == null) throw new MissingMethodException("ApplyTplRoi");
                    apply.Invoke(vm4, new[] { p });
                }
                catch (Exception ex) { threw = true; log.AppendLine("[13] ApplyTplRoi 异常: " + ex.InnerException?.Message ?? ex.Message); }
                bool synced = false;
                if (!threw)
                {
                    var d = (System.Collections.IDictionary)realDict;
                    foreach (System.Collections.DictionaryEntry de in d)
                    {
                        var roi = de.Value;
                        if (roi != null && roi.GetType().Name == "ROIRectangle1")
                        {
                            double r1 = Convert.ToDouble(GetField(roi, roi.GetType(), "row1"));
                            double c1 = Convert.ToDouble(GetField(roi, roi.GetType(), "col1"));
                            double r2 = Convert.ToDouble(GetField(roi, roi.GetType(), "row2"));
                            double c2 = Convert.ToDouble(GetField(roi, roi.GetType(), "col2"));
                            if (Math.Abs(r1 - 11) < 1e-9 && Math.Abs(c1 - 22) < 1e-9
                                && Math.Abs(r2 - 111) < 1e-9 && Math.Abs(c2 - 122) < 1e-9)
                                synced = true;
                        }
                    }
                }
                Check(log, !threw && synced,
                    "[13] 非学习状态 ApplyTplRoi 静默同步学习框几何到 RoiList（不往图像窗口加交互学习框）",
                    "ApplyTplRoi 抛异常或未同步几何");
            }

            // e) 保存时临时换给老字段的模板1 图像，OnSerialized 后恢复运行态引用（图与轮廓不再串模板）
            {
                object vm5 = CreateUninitialized(vmType);
                WireVm(vm5, vmType, editType, log);
                NullHalconFields(vm5, vmType);
                var imgPreview = new HalconDotNet.HImage("byte", 16, 16);
                var imgFull = new HalconDotNet.HImage("byte", 32, 32);
                var runtimeImg = new HalconDotNet.HImage("byte", 8, 8);
                var runtimeFull = new HalconDotNet.HImage("byte", 8, 8);

                var piField = FindField(vmType, "_tplPreviewImages");
                var fiField = FindField(vmType, "_tplFullImages");
                var piDict = (System.Collections.IDictionary)Activator.CreateInstance(piField.FieldType);
                var fiDict = (System.Collections.IDictionary)Activator.CreateInstance(fiField.FieldType);
                piDict[1] = imgPreview;
                fiDict[1] = imgFull;
                piField.SetValue(vm5, piDict);
                fiField.SetValue(vm5, fiDict);
                SetField(vm5, vmType, "_tplPreviewSeeded", true);
                SetField(vm5, vmType, "_currentTplId", 2);
                var oi = FindField(vmType, "OutImage");
                var tfi = FindField(vmType, "TemplateFullImage");
                oi.SetValue(vm5, runtimeImg);
                tfi.SetValue(vm5, runtimeFull);

                var onSer = vmType.GetMethod("OnSerializingForMultiTemplate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                var onDone = vmType.GetMethod("OnSerializedForMultiTemplate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                bool threw = false;
                bool swapped = false, restored = false;
                try
                {
                    onSer.Invoke(vm5, new object[] { default(StreamingContext) });
                    var during = oi.GetValue(vm5) as HalconDotNet.HObject;
                    swapped = during != null && !ReferenceEquals(during, runtimeImg) && during.IsInitialized();
                    onDone.Invoke(vm5, new object[] { default(StreamingContext) });
                    restored = ReferenceEquals(oi.GetValue(vm5), runtimeImg)
                               && ReferenceEquals(tfi.GetValue(vm5), runtimeFull);
                }
                catch (Exception ex) { threw = true; log.AppendLine("[13] 保存钩子异常: " + ex.InnerException?.Message ?? ex.Message); }
                Check(log, !threw && swapped && restored,
                    "[13] 保存时临时换模板1 图给老字段、OnSerialized 后恢复运行态图（当前模板图+轮廓不串）",
                    "threw=" + threw + " swapped=" + swapped + " restored=" + restored);
            }
        }

        private static void VerifyStep14(object vm, Type vmType, StringBuilder log)
        {
            HalconDotNet.HXLDCont xld = null;
            try
            {
                VM.Start.Common.Gen.GenArrow(out xld,
                    new HalconDotNet.HTuple(new double[] { 10, 10 }),
                    new HalconDotNet.HTuple(new double[] { 10, 10 }),
                    new HalconDotNet.HTuple(new double[] { 30, 30 }),
                    new HalconDotNet.HTuple(new double[] { 30, 30 }),
                    5, 5);
            }
            catch (Exception ex) { log.AppendLine("[14] 生成测试轮廓失败: " + ex.Message); }
            if (xld == null || !xld.IsInitialized())
            {
                Fail(log, "[14] 无法生成初始化 HXLDCont 测试对象");
                return;
            }

            // a) HRoi 保存时把不可反序列化的 HXLDCont 从显示缓存里临时摘下，保存后换回
            var roi = new VM.Halcon.Config.HRoi(
                1, "TestMod", "", VM.Halcon.Config.HRoiType.检测结果, "green", xld, true, false);
            var list = new List<VM.Halcon.Config.HRoi> { roi };
            byte[] bytes = null;
            bool threw = false;
            try
            {
                using (var ms = new MemoryStream())
                {
                    new BinaryFormatter().Serialize(ms, list);
                    bytes = ms.ToArray();
                }
            }
            catch (Exception ex)
            {
                threw = true;
                log.AppendLine("[14] HRoi 序列化异常: " + ex.Message);
            }
            string raw = bytes == null ? "" : Encoding.ASCII.GetString(bytes);
            Check(log, !threw && raw.IndexOf("HXLDCont", StringComparison.Ordinal) < 0,
                "[14] 保存 HRoi 不把 HXLDCont 写进流（不再产生打不开的配方）",
                "threw=" + threw + " containsHXLD=" + (raw.IndexOf("HXLDCont", StringComparison.Ordinal) >= 0));
            Check(log, ReferenceEquals(roi.hobject, xld),
                "[14] 保存完成后 HRoi.hobject 换回原轮廓（界面显示不受影响）",
                "保存后 hobject 丢了");
            object backList = null;
            try
            {
                using (var ms = new MemoryStream(bytes ?? new byte[0]))
                    backList = new BinaryFormatter().Deserialize(ms);
            }
            catch (Exception ex) { log.AppendLine("[14] 反序列化 HRoi 流异常: " + ex.Message); }
            var back = backList as List<VM.Halcon.Config.HRoi>;
            Check(log, back != null && back.Count == 1 && back[0].hobject == null,
                "[14] 不含 HXLDCont 的 HRoi 流可正常反序列化（hobject 为 null）",
                "反序列化失败或 hobject 未清空");

            // b) 老配方流里已经带有 HXLDCont：SerializeHelp.BinDeserialize 用 surrogate 跳过并能读回
            string tmp = Path.Combine(Path.GetTempPath(), "regression_hxld_" + Guid.NewGuid().ToString("N") + ".bin");
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                    new BinaryFormatter().Serialize(fs, new object[] { "tag", xld });
                object[] loaded = null;
                try { loaded = VM.Start.Common.Helper.SerializeHelp.BinDeserialize<object[]>(tmp); }
                catch (Exception ex) { log.AppendLine("[14] BinDeserialize 异常: " + ex.Message); }
                Check(log, loaded != null && loaded.Length == 2 && Equals(loaded[0], "tag"),
                    "[14] 含 HXLDCont 的老配方流可被 BinDeserialize 容错读取（不再判损坏）",
                    "BinDeserialize 返回 null 或内容缺失");
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }

            // c) 反序列化钩子复位 [NonSerialized] 字段：_currentTplId 必须回到 1（否则所有模板1 分支走错）
            {
                object vm2 = CreateUninitialized(vmType);
                SetField(vm2, vmType, "_currentTplId", 3);
                SetField(vm2, vmType, "_isStudying", true);
                var onDeser = vmType.GetMethods(BindingAny).FirstOrDefault(
                    x => x.Name == "OnDeserializedForMultiTemplate" && x.GetParameters().Length == 1);
                bool ok = false;
                if (onDeser != null)
                {
                    onDeser.Invoke(vm2, new object[] { default(StreamingContext) });
                    ok = Convert.ToInt32(GetField(vm2, vmType, "_currentTplId")) == 1
                        && !Convert.ToBoolean(GetField(vm2, vmType, "_isStudying"));
                }
                Check(log, ok, "[14] 反序列化后 _currentTplId 复位为 1、_isStudying 复位为 false",
                    "_currentTplId=" + GetField(vm2, vmType, "_currentTplId"));
            }
        }

        /// <summary>[15] ROI 手柄大小可调参数：默认 12，矩形 1.5 倍、坐标直线 1/4，非法值兜底并夹取。</summary>
        private static void VerifyStep15(StringBuilder log)
        {
            try
            {
                VM.Halcon.Model.ROI.SetHandleHalfSize(VM.Halcon.Model.ROI.DefaultHandleSize);
                bool defOk = VM.Halcon.Model.ROI.HandleHalfSize == 12
                    && VM.Halcon.Model.ROI.HandleHalfSizeRect1 == 18
                    && VM.Halcon.Model.ROI.HandleHalfSizeTiny == 3;
                Check(log, defOk, "[15] ROI 手柄默认半边长 12 / 矩形 18 / 坐标直线 3",
                    "half=" + VM.Halcon.Model.ROI.HandleHalfSize + ",rect=" + VM.Halcon.Model.ROI.HandleHalfSizeRect1
                    + ",tiny=" + VM.Halcon.Model.ROI.HandleHalfSizeTiny);

                VM.Halcon.Model.ROI.SetHandleHalfSize(6);
                bool scaleOk = VM.Halcon.Model.ROI.HandleHalfSize == 6
                    && VM.Halcon.Model.ROI.HandleHalfSizeRect1 == 9
                    && VM.Halcon.Model.ROI.HandleHalfSizeTiny == 1.5;
                Check(log, scaleOk, "[15] 设置为 6 后按比例缩放（6 / 9 / 1.5）",
                    "half=" + VM.Halcon.Model.ROI.HandleHalfSize + ",rect=" + VM.Halcon.Model.ROI.HandleHalfSizeRect1
                    + ",tiny=" + VM.Halcon.Model.ROI.HandleHalfSizeTiny);

                VM.Halcon.Model.ROI.SetHandleHalfSize(0);
                bool zeroOk = VM.Halcon.Model.ROI.HandleHalfSize == 12;
                Check(log, zeroOk, "[15] 非法值 0 回退默认 12", "half=" + VM.Halcon.Model.ROI.HandleHalfSize);

                VM.Halcon.Model.ROI.SetHandleHalfSize(1000);
                bool maxOk = VM.Halcon.Model.ROI.HandleHalfSize == 100
                    && VM.Halcon.Model.ROI.HandleHalfSizeRect1 == 150;
                Check(log, maxOk, "[15] 超上限夹到 100（矩形 150）", "half=" + VM.Halcon.Model.ROI.HandleHalfSize);

                VM.Halcon.Model.ROI.SetHandleHalfSize(2);
                bool tinyMinOk = VM.Halcon.Model.ROI.HandleHalfSizeTiny == 1;
                Check(log, tinyMinOk, "[15] 小手柄时坐标直线最小为 1", "tiny=" + VM.Halcon.Model.ROI.HandleHalfSizeTiny);

                var cfg = VM.Start.PersistentData.SystemConfig.Ins;
                double cfgDefault = cfg.RoiHandleHalfSize;
                cfg.RoiHandleHalfSize = 0;
                double cfgZero = cfg.RoiHandleHalfSize;
                cfg.RoiHandleHalfSize = 8;
                double cfg8 = cfg.RoiHandleHalfSize;
                cfg.RoiHandleHalfSize = cfgDefault;
                Check(log, cfgDefault == 12 && cfgZero == 12 && cfg8 == 8,
                    "[15] 系统配置 RoiHandleHalfSize 默认 12、非法值回退 12、正常值可读写",
                    "default=" + cfgDefault + ",zero=" + cfgZero + ",8=" + cfg8);

                VM.Halcon.Model.ROI.SetHandleHalfSize(VM.Halcon.Model.ROI.DefaultHandleSize);
            }
            catch (Exception ex)
            {
                Fail(log, "[15] ROI 手柄参数测试异常: " + (ex.InnerException?.Message ?? ex.Message));
                try { VM.Halcon.Model.ROI.SetHandleHalfSize(VM.Halcon.Model.ROI.DefaultHandleSize); } catch { }
            }
        }

        private static int ItemCount(object collection)
        {
            return collection is System.Collections.ICollection c ? c.Count : -1;
        }

        private static void VerifyEnsure(object vm, Type vmType, Type tplType, StringBuilder log)
        {
            object models = GetField(vm, vmType, "TplModels");
            if (models is Array arr && arr.Length > 0 && ReferenceEquals(arr.GetValue(0), GetField(vm, vmType, "ModelImage")))
                log.AppendLine("PASS EnsureRuntime 用 ModelImage 重建了 TplModels");
            else Fail(log, "EnsureRuntime 未重建 TplModels");

            object parr = GetField(vm, vmType, "_params");
            if (!(parr is Array pa) || pa.Length != 4) { Fail(log, "_params 长度不为4"); return; }
            log.AppendLine("PASS _params 固定4项");

            object t1 = pa.GetValue(0);
            CompareTplOneToVm(t1, tplType, vm, vmType, log, "Ensure");
            for (int i = 1; i < 4; i++)
            {
                object pi = pa.GetValue(i);
                if (pi == null) { Fail(log, "_params[" + i + "] 为 null"); continue; }
                int id = Convert.ToInt32(GetField(pi, tplType, "Id"));
                if (id != i + 1) Fail(log, "_params[" + i + "].Id=" + id + " 应为 " + (i + 1));
                bool enabled = Convert.ToBoolean(GetField(pi, tplType, "Enabled"));
                if (enabled) Fail(log, "_params[" + i + "] 默认不该启用");
            }
            if (_fail == 0) log.AppendLine("PASS 模板2/3/4 默认停用且 Id 正确");
        }

        private static void CompareTplOneToVm(object t1, Type tplType, object vm, Type vmType,
            StringBuilder log, string tag)
        {
            var map = new Dictionary<string, string>
            {
                {"ModelType","_ModelType"}, {"Levels","_Levels"}, {"MinScore","_MinScore"},
                {"MaxOverlap","_MaxOverlap"}, {"GreedDeg","_GreedDeg"}, {"AllowArea","allowArea"}
            };
            foreach (var kv in map)
            {
                object jsonVal = GetField(t1, tplType, kv.Key);
                object oldVal = GetField(vm, vmType, kv.Value);
                // ModelType 旧字段是枚举 eModelType，JSON 里存 int 编码 —— 统一成 int 再比
                if (kv.Key == "ModelType" && oldVal != null && oldVal.GetType().IsEnum)
                    oldVal = Convert.ToInt32(oldVal);
                if (!Eq(jsonVal, oldVal))
                    Fail(log, tag + ": 模板1." + kv.Key + " 与旧字段不一致 (JSON=" + jsonVal + ",旧=" + oldVal + ")");
            }

            object edit = GetField(vm, vmType, "_editViewModel");
            Type et = edit.GetType();
            var emap = new Dictionary<string, string>
            {
                {"StartPhi","_StartPhi"}, {"EndPhi","_EndPhi"}, {"MinScale","_MinScale"},
                {"MaxScale","_MaxScale"}, {"Threshold","_Threshold"}, {"MinThreshold","minThreshold"},
                {"MinLength","_MinLength"}, {"AngleStep","angleStep"}, {"ScaleStep","scaleStep"}
            };
            foreach (var kv in emap)
                if (!Eq(GetField(t1, tplType, kv.Key), GetField(edit, et, kv.Value)))
                    Fail(log, tag + ": 模板1." + kv.Key + " 与 EditViewModel 旧字段不一致");
            log.AppendLine(tag + ": 模板1 标量字段与旧字段逐项一致");
        }

        private static void CheckArray(object a, object b, Type t, string name, StringBuilder log)
        {
            var xa = GetField(a, t, name) as Array;
            var xb = GetField(b, t, name) as Array;
            if (xa == null || xb == null || xa.Length != xb.Length) { Fail(log, name + " 数组长度不一致"); return; }
            for (int i = 0; i < xa.Length; i++)
                if (!Eq(xa.GetValue(i), xb.GetValue(i))) { Fail(log, name + "[" + i + "] 不一致"); return; }
        }

        private static void Pass(StringBuilder log, string msg) { log.AppendLine("PASS " + msg); }
        private static void Fail(StringBuilder log, string msg) { _fail++; log.AppendLine("FAIL " + msg); }
        private static bool Eq(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a is double da && b is double db) return Math.Abs(da - db) < 1e-9;
            return a.Equals(b);
        }
        private static object CreateUninitialized(Type t) => FormatterServices.GetUninitializedObject(t);
        private static object Invoke(Type t, object obj, string name)
        {
            var m = t.GetMethods(BindingAny).FirstOrDefault(x => x.Name == name && x.GetParameters().Length == 0);
            if (m == null) throw new MissingMethodException(t.FullName, name);
            return m.Invoke(obj, null);
        }
        private static object GetField(object obj, Type t, string name)
        {
            var f = FindField(t, name);
            return f == null ? null : f.GetValue(obj);
        }
        private static void SetField(object obj, Type t, string name, object val)
        {
            var f = FindField(t, name);
            if (f == null) throw new MissingFieldException(t.FullName, name);
            f.SetValue(obj, val);
        }
        private static FieldInfo FindField(Type t, string name)
        {
            for (var cur = t; cur != null; cur = cur.BaseType)
            {
                var f = cur.GetField(name, BindingAny);
                if (f != null) return f;
            }
            return null;
        }
        private static void SetPropIfExists(object obj, Type t, string name, object val)
        {
            var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (p != null && p.CanWrite) p.SetValue(obj, val);
        }

        private static Assembly ResolveAssembly(object sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            string[] dirs = { _plugDir, Path.Combine(_plugDir, "..", "Plugins"),
                Path.Combine(_exeDir ?? "", "Plugins"), _exeDir };
            foreach (var dir in dirs)
            {
                if (string.IsNullOrEmpty(dir)) continue;
                string p = Path.Combine(dir, name);
                if (File.Exists(p)) { try { return Assembly.LoadFrom(p); } catch { } }
            }
            return null;
        }
    }
}
