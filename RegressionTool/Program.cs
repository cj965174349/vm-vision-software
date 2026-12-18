using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using VM.Halcon.Config;
using VM.Start.Core;
using VM.Start.Models;
using VM.Start.Services;

namespace RegressionTool
{
    // RImage 在当前 VM.Halcon.dll 里 [Serializable] 被注释掉，只实现 ISerializable，
    // BinaryFormatter 因此拒绝读取老配方里序列化的 RImage 记录。图像本来就会被
    // new RImage(imgPath) 覆盖，这里用一个 surrogate 把它替换成空白实例。
    internal sealed class RImageSkipSurrogate : ISerializationSurrogate
    {
        public void GetObjectData(object obj, SerializationInfo info, StreamingContext context) { }
        public object SetObjectData(object obj, SerializationInfo info, StreamingContext context,
            ISurrogateSelector selector)
        {
            return obj; // 保留反序列化出的对象，不做任何字段回填
        }
    }

    internal sealed class RImageSkipSelector : SurrogateSelector
    {
        private static readonly ISerializationSurrogate _surrogate = new RImageSkipSurrogate();
        public override ISerializationSurrogate GetSurrogate(Type type, StreamingContext context,
            out ISurrogateSelector selector)
        {
            if (type == null)
                return base.GetSurrogate(type, context, out selector);
            // 老配方里 Halcon 对象（HImage/HXLDCont 等）是运行时中间结果，
            // 测试时由 DispImage / 重新匹配生成；这里跳过其反序列化负载。
            if (type.FullName == "VM.Halcon.Config.RImage"
                || type.FullName == "HalconDotNet.HImage"
                || type.FullName == "HalconDotNet.HXLDCont"
                || type.FullName == "Plugin.CameraHikVision.CameraHikVision")
            {
                selector = this;
                return _surrogate;
            }
            return base.GetSurrogate(type, context, out selector);
        }
    }

    internal class Program
    {
        private static string _plugDir;
        private static string _exeDir;

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && string.Equals(args[0], "verify", StringComparison.OrdinalIgnoreCase))
                return Verify.Run(new[] { args[1], args[2], args[3] });

            // 模块 ExeModule 会通过 CommonMethods.UIAsync / Logger 走 Application.Current.Dispatcher，
            // 控制台工具先建一个 WPF Application，避免测试运行因无 UI 线程空引用。
            try
            {
                if (System.Windows.Application.Current == null)
                    new System.Windows.Application();
            }
            catch { }

            if (args.Length >= 3 && string.Equals(args[0], "dump", StringComparison.OrdinalIgnoreCase))
                return Dump.Run(args[1], args[2]);

            if (args.Length >= 3 && string.Equals(args[0], "repair", StringComparison.OrdinalIgnoreCase))
                return Repair.Run(args[1], args[2]);

            // plugDir solPath imgPath outPath exeDir
            if (args.Length < 5)
            {
                Console.WriteLine("Usage: plugDir solPath imgPath outPath exeDir");
                return 2;
            }
            _plugDir = args[0];
            string solPath = args[1];
            string imgPath = args[2];
            string outPath = args[3];
            _exeDir = args[4];

            AppDomain.CurrentDomain.AssemblyResolve += ResolveAssembly;

            try
            {
                Solution sol;
                var fmt = new BinaryFormatter();
                fmt.SurrogateSelector = new RImageSkipSelector();
                using (var fs = new FileStream(solPath, FileMode.Open, FileAccess.Read))
                    sol = (Solution)fmt.Deserialize(fs);
                Solution.Ins = sol;

                ModuleBase match = null;
                Project prj = null;
                foreach (var p in sol.ProjectList)
                {
                    foreach (var m in p.ModuleList)
                    {
                        if (m.GetType().FullName == "Plugin.Matching.ViewModels.MatchingViewModel")
                        {
                            match = m;
                            prj = p;
                            break;
                        }
                    }
                    if (match != null) break;
                }
                if (match == null) { Console.WriteLine("NO_MATCH_MODULE"); return 3; }

                match.DispImage = new RImage(imgPath);

                bool ok = match.ExeModule();

                var sb = new StringBuilder();
                sb.AppendLine("ExeResult=" + ok);
                sb.AppendLine("Module=" + match.ModuleParam.ModuleName);
                if (prj.OutputMap == null)
                    prj.OutputMap = new Dictionary<string, Dictionary<string, VarModel>>();
                Dictionary<string, VarModel> d;
                if (prj.OutputMap.TryGetValue(match.ModuleParam.ModuleName, out d))
                {
                    var keys = new List<string>(d.Keys);
                    keys.Sort(StringComparer.Ordinal);
                    foreach (var k in keys)
                        sb.AppendLine(k + "=" + Format(d[k].Value));
                }
                File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
                Console.WriteLine("OK " + outPath);
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + ex);
                return 1;
            }
        }

        private static string SafeGet(FieldInfo f)
        {
            try { return Convert.ToString(f.GetValue(null)); }
            catch (Exception ex) { return "<" + ex.GetType().Name + ">"; }
        }

        private static string Format(object v)
        {
            if (v == null) return "<null>";
            var arr = v as IEnumerable;
            if (arr != null && !(v is string))
            {
                var sb = new StringBuilder();
                foreach (var x in arr)
                {
                    if (sb.Length > 0) sb.Append(',');
                    sb.Append(Convert.ToString(x, CultureInfo.InvariantCulture));
                }
                return "[" + sb + "]";
            }
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static Assembly ResolveAssembly(object sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            string[] dirs =
            {
                _plugDir,
                Path.Combine(_plugDir, "..", "Plugins"),
                Path.Combine(_exeDir ?? "", "Plugins"),
                _exeDir
            };
            foreach (var dir in dirs)
            {
                if (string.IsNullOrEmpty(dir)) continue;
                string p = Path.Combine(dir, name);
                if (File.Exists(p))
                {
                    try { return Assembly.LoadFrom(p); }
                    catch { }
                }
            }
            return null;
        }
    }
}
