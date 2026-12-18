using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using HalconDotNet;
using VM.Halcon.Config;
using VM.Start.Core;
using VM.Start.Services;

namespace RegressionTool
{
    /// <summary>
    /// 反序列化时照常把流里的字段原样反射回对象，但不触发 OnDeserialized
    /// （海康相机 OnDeserialized 会去找设备/弹窗，离线修复工具里不能让它跑）。
    /// </summary>
    internal sealed class CopyFieldsSurrogate : ISerializationSurrogate
    {
        public void GetObjectData(object obj, SerializationInfo info, StreamingContext context) { }

        public object SetObjectData(object obj, SerializationInfo info, StreamingContext context,
            ISurrogateSelector selector)
        {
            var t = obj.GetType();
            var fields = new Dictionary<string, FieldInfo>();
            for (var x = t; x != null && x != typeof(object); x = x.BaseType)
            {
                foreach (var f in x.GetFields(BindingFlags.Instance | BindingFlags.Public |
                                              BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (!fields.ContainsKey(f.Name)) fields[f.Name] = f;
                }
            }
            foreach (SerializationEntry e in info)
            {
                FieldInfo f;
                if (fields.TryGetValue(e.Name, out f))
                {
                    try { f.SetValue(obj, e.Value); } catch { }
                }
            }
            return obj;
        }
    }

    internal sealed class RecipeRepairSelector : SurrogateSelector
    {
        private static readonly ISerializationSurrogate _skip = new RImageSkipSurrogate();
        private static readonly ISerializationSurrogate _copy = new CopyFieldsSurrogate();

        public static bool IsBrokenDisplayType(Type type)
        {
            if (type == null) return false;
            string n = type.FullName;
            // HImage 本身有可用的反序列化实现（配方里可能有真实图像字段，不能跳过），
            // 只有 HXLDCont 这类找不到反序列化构造函数的类型才需要从显示缓存里去掉
            return n == "HalconDotNet.HXLDCont" || n == "HalconDotNet.HXLDPoly"
                || n == "HalconDotNet.HXLD";
        }

        public override ISerializationSurrogate GetSurrogate(Type type, StreamingContext context,
            out ISurrogateSelector selector)
        {
            if (type != null)
            {
                if (IsBrokenDisplayType(type))
                {
                    selector = this;
                    return _skip;
                }
                if (type.FullName == "Plugin.CameraHikVision.CameraHikVision")
                {
                    selector = this;
                    return _copy;
                }
            }
            return base.GetSurrogate(type, context, out selector);
        }
    }

    internal sealed class RecipeCheckSelector : SurrogateSelector
    {
        private static readonly ISerializationSurrogate _copy = new CopyFieldsSurrogate();

        public override ISerializationSurrogate GetSurrogate(Type type, StreamingContext context,
            out ISurrogateSelector selector)
        {
            if (type != null && type.FullName == "Plugin.CameraHikVision.CameraHikVision")
            {
                selector = this;
                return _copy;
            }
            return base.GetSurrogate(type, context, out selector);
        }
    }

    internal static class Repair
    {
        internal static int Run(string inPath, string outPath)
        {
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
                var sb = new StringBuilder();
                var fmt = new BinaryFormatter();
                fmt.SurrogateSelector = new RecipeRepairSelector();
                Solution sol;
                using (var fs = new FileStream(inPath, FileMode.Open, FileAccess.Read))
                    sol = (Solution)fmt.Deserialize(fs);

                int modules = 0, matches = 0, removed = 0;
                if (sol.ProjectList != null)
                {
                    foreach (var p in sol.ProjectList)
                    {
                        if (p == null || p.ModuleList == null) continue;
                        foreach (var m in p.ModuleList)
                        {
                            if (m == null) continue;
                            modules++;
                            string tn = m.GetType().FullName;
                            if (tn == "Plugin.Matching.ViewModels.MatchingViewModel") matches++;
                            var rois = m.mHRoi;
                            if (rois == null) continue;
                            for (int i = rois.Count - 1; i >= 0; i--)
                            {
                                var roi = rois[i];
                                if (roi == null) continue;
                                var h = roi.hobject;
                                if (h != null && RecipeRepairSelector.IsBrokenDisplayType(h.GetType()))
                                {
                                    rois.RemoveAt(i);
                                    removed++;
                                }
                            }
                        }
                    }
                }
                sb.AppendLine("deserialized modules=" + modules + " matching=" + matches
                    + " removedBrokenRois=" + removed);

                // 重新序列化成干净配方：此时流里已没有任何 HXLDCont/HImage 显示对象
                using (var os = new FileStream(outPath, FileMode.Create, FileAccess.Write))
                {
                    var plain = new BinaryFormatter();
                    plain.Serialize(os, sol);
                }
                sb.AppendLine("reserialized bytes=" + new FileInfo(outPath).Length);

                // 用不跳过 HXLDCont 的选择器再读一遍，确认修好后普通反序列化不再报错
                using (var fs2 = new FileStream(outPath, FileMode.Open, FileAccess.Read))
                {
                    var check = new BinaryFormatter();
                    check.SurrogateSelector = new RecipeCheckSelector();
                    var sol2 = (Solution)check.Deserialize(fs2);
                    int mods2 = 0;
                    if (sol2 != null && sol2.ProjectList != null)
                        foreach (var p in sol2.ProjectList)
                            if (p != null && p.ModuleList != null)
                                foreach (var m in p.ModuleList)
                                    if (m != null) mods2++;
                    sb.AppendLine("verify plain-deserialize OK modules=" + mods2);
                }
                File.WriteAllText(outPath + ".report.txt", sb.ToString(), Encoding.UTF8);
                Console.WriteLine(sb.ToString());
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("REPAIR FAIL " + ex);
                return 1;
            }
        }
    }
}
