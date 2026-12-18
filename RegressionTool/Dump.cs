using System;
using System.Collections;
using System.Collections.Generic;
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
    internal static class Dump
    {
        internal static int Run(string solPath, string outPath)
        {
            var sb = new StringBuilder();
            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
                {
                    string name = new AssemblyName(e.Name).Name + ".dll";
                    foreach (var dir in new[] { Path.Combine(exeDir, "Plugins"), exeDir })
                    {
                        string p = Path.Combine(dir, name);
                        if (File.Exists(p)) { try { return Assembly.LoadFrom(p); } catch { } }
                    }
                    return null;
                };
                var fmt = new BinaryFormatter();
                fmt.SurrogateSelector = new RImageSkipSelector();
                Solution sol;
                using (var fs = new FileStream(solPath, FileMode.Open, FileAccess.Read))
                    sol = (Solution)fmt.Deserialize(fs);

                foreach (var p in sol.ProjectList)
                {
                    foreach (var m in p.ModuleList)
                    {
                        if (m.GetType().FullName != "Plugin.Matching.ViewModels.MatchingViewModel") continue;
                        sb.AppendLine("=== MODULE " + m.ModuleParam.ModuleName + " ===");
                        var t = m.GetType();
                        sb.AppendLine("InputImageLinkText=" + Safe(() => GetMember(m, "InputImageLinkText")));
                        sb.AppendLine("SearchRegionSource=" + Safe(() => GetMember(m, "SearchRegionSource")));
                        sb.AppendLine("SearchRegionLink=" + Safe(() => GetMember(GetMember(m, "SearchRegionLink"), "Text")));
                        sb.AppendLine("RoiKeys=" + Safe(() => { var rl = GetMember(m, "RoiList") as System.Collections.IDictionary; if (rl == null) return "null"; var ks = new List<string>(); foreach (var k in rl.Keys) ks.Add(Convert.ToString(k)); return string.Join(",", ks); }));
                        sb.AppendLine("ModelImage=" + Safe(() => { var h = GetMember(m, "ModelImage") as HalconDotNet.HObject; return h == null ? "null" : ("init=" + h.IsInitialized()); }));
                        sb.AppendLine("RoiList=" + Safe(() => { var rl = GetMember(m, "RoiList") as System.Collections.IDictionary; if (rl == null) return "null"; var sb2 = new List<string>(); foreach (var k in rl.Keys) { var roi = rl[k]; sb2.Add(k + ":" + (roi == null ? "null" : roi.GetType().Name + "(r1=" + GetMember(roi, "row1") + ",c1=" + GetMember(roi, "col1") + ",r2=" + GetMember(roi, "row2") + ",c2=" + GetMember(roi, "col2") + ")")); } return string.Join(" | ", sb2); }));
                        sb.AppendLine("MathNum=" + Safe(() => { var mn = GetMember(m, "MathNum"); return GetMember(mn, "Text") + " / " + GetMember(mn, "Value"); }));
                        sb.AppendLine("TimeOut=" + Safe(() => GetMember(m, "TimeOut")));
                        sb.AppendLine("EnableRangeGroup=" + Safe(() => GetMember(m, "EnableRangeGroup")));
                        sb.AppendLine("MathTemplateModels.Count=" + Safe(() => { var c = GetMember(m, "MathTemplateModels") as ICollection; return c == null ? -1 : c.Count; }));
                        sb.AppendLine("CrossTplDedupMode=" + Safe(() => t.GetField("CrossTplDedupMode").GetValue(m)));
                        sb.AppendLine("CrossTplDedupRadiusCoeff=" + Safe(() => t.GetField("CrossTplDedupRadiusCoeff").GetValue(m)));
                        sb.AppendLine("TplModels.Length=" + Safe(() => ((Array)t.GetField("TplModels").GetValue(m)).Length));
                        var tm = t.GetField("TplModels").GetValue(m) as Array;
                        if (tm != null)
                        {
                            for (int i = 0; i < tm.Length; i++)
                            {
                                var h = tm.GetValue(i) as HalconDotNet.HObject;
                                sb.AppendLine("TplModels[" + i + "]=" + (h == null ? "null" : ("init=" + h.IsInitialized())));
                            }
                        }
                        sb.AppendLine("--- TplConfigJson ---");
                        sb.AppendLine(Convert.ToString(t.GetField("TplConfigJson").GetValue(m)));

                        var osProp = t.GetProperty("EditOutSideViewModel");
                        var os = osProp != null ? osProp.GetValue(m) : null;
                        if (os != null)
                        {
                            var ost = os.GetType();
                            sb.AppendLine("--- EditOutSideViewModel ---");
                            sb.AppendLine("FinalRegion=" + RegionInfo(ost.GetProperty("FinalRegion").GetValue(os)));
                            sb.AppendLine("EditingRegion=" + RegionInfo(ost.GetField("EditingRegion").GetValue(os)));
                            sb.AppendLine("Lower=" + ost.GetProperty("LowerValue").GetValue(os)
                                + " Upper=" + ost.GetProperty("UpperValue").GetValue(os)
                                + " Allow=" + ost.GetProperty("AllowArea").GetValue(os)
                                + " Reverse=" + ost.GetProperty("ReverseGray").GetValue(os));
                            var mc = ost.GetField("MathCoord").GetValue(os);
                            if (mc != null)
                            {
                                var mct = mc.GetType();
                                sb.AppendLine("MathCoord X=" + mct.GetField("X")?.GetValue(mc)
                                    + " Y=" + mct.GetField("Y")?.GetValue(mc)
                                    + " Phi=" + mct.GetField("Phi")?.GetValue(mc)
                                    + " Score=" + mct.GetField("Score")?.GetValue(mc));
                            }
                        }
                        sb.AppendLine("--- _prev output ---");
                        sb.AppendLine("MathCoord=" + Safe(() => GetMember(m, "MathCoord")));
                    }
                }
                File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
                Console.WriteLine("OK " + outPath);
                return 0;
            }
            catch (Exception ex)
            {
                sb.AppendLine("DUMP FAIL " + ex);
                File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
                Console.WriteLine("DUMP FAIL " + ex.GetType().Name + " " + ex.Message);
                return 1;
            }
        }

        private static object GetMember(object o, string name)
        {
            if (o == null) return null;
            var t = o.GetType();
            for (; t != null; t = t.BaseType)
            {
                var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (p != null) return p.GetValue(o);
                var f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(o);
            }
            return null;
        }

        private static string Safe(Func<object> f)
        {
            try { return Convert.ToString(f()); } catch (Exception e) { return "<" + e.GetType().Name + ">"; }
        }

        private static string RegionInfo(object o)
        {
            var h = o as HalconDotNet.HObject;
            if (h == null) return "null";
            try
            {
                if (!h.IsInitialized()) return "uninit";
                int n = h.CountObj();
                if (n < 1) return "init-empty";
                HalconDotNet.HOperatorSet.SmallestRectangle1(h, out HalconDotNet.HTuple r1,
                    out HalconDotNet.HTuple c1, out HalconDotNet.HTuple r2, out HalconDotNet.HTuple c2);
                return "init count=" + n + " rect=(" + r1 + "," + c1 + "," + r2 + "," + c2 + ")";
            }
            catch (Exception e) { return "err:" + e.Message; }
        }
    }
}
