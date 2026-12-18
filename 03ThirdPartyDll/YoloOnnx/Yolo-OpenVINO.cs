using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OpenVinoSharp;
using Newtonsoft.Json;
using Onnx;
using static System.Collections.Specialized.BitVector32;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.Collections.Concurrent;

namespace YoloOnnx
{
    
    public class Yolo_OpenVINO : IDisposable
    {
        public ModelType modelType;
        Core core;
        CompiledModel compiled_model;
        InferRequest infer_request;
        OpenVinoSharp.Tensor inputTensor;
        ModelProto modelProto;
        ModelInfo modelInfo;

        /// <summary>模型是否已加载（可安全调用 Inference）。</summary>
        public bool IsModelLoaded
        {
            get { return infer_request != null; }
        }

        /// <summary>当前模型的任务类型。</summary>
        public ModelType TaskType
        {
            get { return modelType; }
        }

        /// <summary>已确定的模型输入尺寸（宽）。动态模型会用 metadata 的 imgsz 定形。</summary>
        public int InputWidth
        {
            get { return _inputWidth; }
        }

        /// <summary>已确定的模型输入尺寸（高）。</summary>
        public int InputHeight
        {
            get { return _inputHeight; }
        }

        /// <summary>
        /// 动态尺寸模型的运行边长（0 = 跟随模型元数据 imgsz）。
        ///
        /// **为什么需要它**：`export --dynamic` 导出的 ONNX 输入是 symbol 维度（[batch,3,h,w]），
        /// 元数据里的 imgsz 是导出命令的默认值，**和训练时的 imgsz 无关**——
        /// 训练用 1280、导出没写 imgsz，元数据就还是 `[640, 640]`。原来的实现照元数据定形，
        /// 于是 1280 训练的模型被强制按 640 跑，小目标直接丢在半路上，而界面上看不出任何异常。
        ///
        /// 必须在 <see cref="LoadOnnxModel(string)"/> 之前设置，只对动态模型生效
        /// （静态图导出时输入已经写死，改这里的值不会改变实际输入，会在日志里提示）。
        /// </summary>
        public int PreferredInputSize { get; set; }

        /// <summary>当前模型是不是动态输入（torch export 带 --dynamic / dynamic=True）。</summary>
        public bool IsDynamicInput { get; private set; }

        /// <summary>
        /// 是否启用快速预处理（默认 true）。
        ///
        /// true  = 灰度图用定点面积平均缩放（box filter）直接缩到模型输入尺寸并一次写进 CHW，
        ///         实测 5472×3648 → 1280×1280 由 ~280 ms 降到 ~20 ms。
        /// false = 退回原来的 GDI+ HighQualityBilinear + 四维数组归一化，像素取值与老版本完全一致。
        ///
        /// 两者几何完全一致（同样的 letterbox 比例/填充），差别只在**重采样方式**：
        /// 4 倍以上下采样时双线性只取 2 个点、混叠严重，面积平均是正确做法，
        /// 但结果与老版本不会逐像素相同 —— 现场如有需要可关掉此项做 A/B 对照。
        /// </summary>
        public bool UseFastPreprocess { get; set; } = true;

        /// <summary>类别名解析缓存。原来的实现**每帧**都做一次 JSON 反序列化（在 OBB/detect 后处理里）。</summary>
        private Dictionary<int, string> _labelNameCache;
        private ModelInfo _labelNameCacheSource;

        private int _inputWidth;
        private int _inputHeight;

        /// <summary>模型输入张量形状（NCHW）。未加载时返回空数组。</summary>
        public long[] InputShape
        {
            get
            {
                if (_inputWidth > 0 && _inputHeight > 0)
                    return new long[] { 1, 3, _inputHeight, _inputWidth };
                if (inputTensor == null) return new long[0];
                try { return inputTensor.get_shape().ToArray(); }
                catch { return new long[0]; }
            }
        }

        /// <summary>最近一次推理的输出张量形状，便于确认导出格式是否符合预期。</summary>
        public long[] LastOutputShape { get; private set; }

        /// <summary>最近一次推理中出现的最高类别分数（未经阈值过滤），用于判断是否只是阈值太高。</summary>
        public float LastMaxScore { get; private set; }

        /// <summary>
        /// 最近一次失败的描述（成功时为空）。
        /// 原来的实现把异常 catch 掉直接 return null，调用方只能看到「检测失败」，
        /// 现场完全无法定位是模型格式、OpenVINO、还是预处理的问题。
        /// </summary>
        public string LastError { get; private set; }

        /// <summary>最近一次失败的原始异常，供需要堆栈时使用。</summary>
        public Exception LastException { get; private set; }

        private void SetError(string stage, Exception ex)
        {
            LastError = $"{stage}失败：{ex.GetType().Name}: {ex.Message}";
            LastException = ex;
        }

        private void ClearError()
        {
            LastError = null;
            LastException = null;
        }

        public void Dispose()
        {
            core?.Dispose();
            compiled_model?.Dispose();
            infer_request?.Dispose();
            inputTensor?.Dispose();
        }

        #region 加载onnx模型

        #region 运行环境自检 + 诊断日志

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool IsProcessorFeaturePresent(uint feature);

        private const uint PF_AVX2_INSTRUCTIONS_AVAILABLE = 40;

        /// <summary>
        /// 本机 CPU 是否支持 AVX2。
        ///
        /// 为什么要查：OpenVINO 2024 起 CPU 插件**强制要求 AVX2**（随包的 openvino.dll 是 2025.0）。
        /// 在不支持 AVX2 的老机器上，compile_model 会执行非法指令，
        /// 进程被系统直接杀掉——没有异常、没有提示、没有日志，现场只能看到「闪退」。
        /// 所以必须在进入原生层之前拦下来。
        /// </summary>
        public static bool CpuSupportsAvx2
        {
            get
            {
                try { return IsProcessorFeaturePresent(PF_AVX2_INSTRUCTIONS_AVAILABLE); }
                catch { return true; }   // 探测失败就不要误判成「不支持」，否则会挡住能跑的机器
            }
        }

        /// <summary>CPU 型号（写进诊断日志，换机器时一眼看出差异）。</summary>
        public static string CpuName
        {
            get
            {
                try
                {
                    object v = Microsoft.Win32.Registry.GetValue(
                        @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                        "ProcessorNameString", null);
                    return v == null ? "(未知)" : v.ToString().Trim();
                }
                catch { return "(读取失败)"; }
            }
        }

        /// <summary>诊断日志路径（%TEMP%\YoloOnnx_trace.log）。出问题让现场直接发这个文件。</summary>
        public static string TraceLogPath
        {
            get { return System.IO.Path.Combine(System.IO.Path.GetTempPath(), "YoloOnnx_trace.log"); }
        }

        /// <summary>
        /// 逐条落盘。每条都 Flush——因为要防的就是「下一行把进程干掉了」，
        /// 缓冲着不写等于白记。
        /// </summary>
        internal static void Trace(string message)
        {
            try
            {
                System.IO.File.AppendAllText(
                    TraceLogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine);
            }
            catch { }   // 日志写不了也绝不能影响主流程
        }

        /// <summary>主机环境摘要，用于诊断日志与报错信息。</summary>
        public static string DescribeHost()
        {
            return string.Format("OS={0}; 64位进程={1}; CPU={2}; AVX2={3}",
                Environment.OSVersion, Environment.Is64BitProcess, CpuName, CpuSupportsAvx2);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr LoadLibraryW(string fileName);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr module);

        /// <summary>
        /// 检查 OpenVINO 原生库能不能加载，并指出**具体缺哪个依赖**。
        ///
        /// 为什么需要它：缺 VC++ 运行库时，托管层只会抛
        /// `DllNotFoundException: Unable to load DLL 'openvino_c': 找不到指定的模块 (0x8007007E)`。
        /// 这行字只说明「找不到模块」，完全不说是哪个模块 —— 现场只能干瞪眼。
        /// 这里先试着加载 openvino_c 本身，失败时再逐个探测 VC 运行库，把真正缺的名字报出来。
        /// </summary>
        /// <param name="detail">问题描述；没有问题（或探测不了）时为 null</param>
        public static bool CheckNativeRuntime(out string detail)
        {
            detail = null;

            // 能加载就说明依赖齐全（这也顺带验证了位数是否匹配）
            IntPtr h = IntPtr.Zero;
            try { h = LoadLibraryW("openvino_c.dll"); }
            catch { }
            if (h != IntPtr.Zero)
            {
                FreeLibrary(h);
                return true;
            }

            int err = 0;
            try { err = System.Runtime.InteropServices.Marshal.GetLastWin32Error(); } catch { }

            var missing = new List<string>();
            var wrongBitness = new List<string>();

            // api-ms-win-crt-*.dll 是系统 UCRT，Win10 自带，不用查。
            foreach (var name in new[] { "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" })
            {
                IntPtr hh = IntPtr.Zero;
                try { hh = LoadLibraryW(name); }
                catch { }
                if (hh != IntPtr.Zero) { FreeLibrary(hh); continue; }

                int e = 0;
                try { e = System.Runtime.InteropServices.Marshal.GetLastWin32Error(); } catch { }
                if (e == 193) wrongBitness.Add(name); else missing.Add(name);
            }

            var sb = new StringBuilder();
            sb.AppendLine("OpenVINO 的原生库加载失败（系统错误码 " + err + "，126/0x7E 表示缺依赖）。");

            if (missing.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("缺少下面这些系统 DLL：");
                foreach (var m in missing) sb.AppendLine("    · " + m);
                sb.AppendLine("原因：这台电脑没装，或装的是旧版「Microsoft Visual C++ 2015-2022 可再发行组件 (x64)」。");
                sb.AppendLine("注意 vcruntime140_1.dll 是 VS2019 16.5 之后才有的，只装过旧版 2015 的机器上一定没有。");
                sb.AppendLine();
                sb.AppendLine("处理办法（二选一）：");
                sb.AppendLine("  1. 装 VC_redist.x64.exe（微软官网「Visual C++ 2015-2022 可再发行组件」，选 x64），装完重启软件；");
                sb.AppendLine("  2. 把软件目录里「VC运行库x64」文件夹中的 DLL 拷到主程序 exe 同目录（00Exe）。");
            }
            else if (wrongBitness.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("这些 DLL 存在但位数不匹配（主程序与原生库一个 32 位一个 64 位）：");
                foreach (var m in wrongBitness) sb.AppendLine("    · " + m);
                sb.AppendLine("用 64 位主程序运行，或换 32 位版本的原生库。");
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("VC 运行库都在，那多半是 OpenVINO 的原生 dll 没拷全或被杀毒拦截。");
                sb.AppendLine("确认 00Exe 目录（与主程序 exe 同级）里有：");
                sb.AppendLine("    openvino.dll / openvino_c.dll / openvino_intel_cpu_plugin.dll /");
                sb.AppendLine("    openvino_onnx_frontend.dll / tbb12.dll / tbbmalloc.dll");
                sb.AppendLine("注意只拷 Plugins 子目录是不够的。");
            }

            detail = sb.ToString().TrimEnd();
            return false;
        }

        /// <summary>
        /// 推理设备。
        ///
        /// 默认 **CPU** 而不是 "AUTO"：AUTO 会枚举 GPU/NPU 插件，
        /// 换到一台显卡驱动不匹配的主机上，光枚举就可能把进程带崩。
        /// 产线上要的是确定性，不需要它自动挑加速卡。
        /// </summary>
        public static string PreferredDevice = "CPU";

        #endregion

        public ModelInfo LoadOnnxModel(string path)
        {
            ClearError();

            Trace("========== 开始加载模型 ==========");
            Trace("模型路径：" + path);
            Trace("主机环境：" + DescribeHost());
            Trace("推理设备：" + PreferredDevice);

            if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
            {
                LastError = "加载模型失败：文件不存在 " + path;
                Trace(LastError);
                throw new System.IO.FileNotFoundException(LastError, path);
            }

            // 原生依赖先查：缺 VC++ 运行库时 new Core() 会抛 0x8007007E，
            // 那行报错只说「找不到模块」，不说找不到哪个，现场无法下手。
            string nativeProblem;
            if (!CheckNativeRuntime(out nativeProblem))
            {
                LastError = "加载模型失败：\r\n\r\n" + nativeProblem;
                Trace("原生依赖缺失：" + nativeProblem.Replace("\r\n", " | "));
                throw new System.DllNotFoundException(LastError);
            }

            // 这一关必须在 new Core() 之前：AVX2 缺失时原生层会直接杀掉进程，
            // 那不是 try/catch 能兜住的，只能提前拒绝。
            if (!CpuSupportsAvx2)
            {
                LastError = "加载模型失败：这台电脑的 CPU 不支持 AVX2 指令集。\r\n\r\n"
                            + "随软件打包的 OpenVINO 是 2025.0，它的 CPU 插件强制要求 AVX2，"
                            + "缺少时会直接闪退（连错误提示都没有，就是你现在看到的现象）。\r\n\r\n"
                            + "CPU 型号：" + CpuName + "\r\n"
                            + "处理办法：换一台 2014 年之后的主机（Intel 4 代酷睿 / AMD 挖掘机及以后），"
                            + "或改用 ONNX Runtime 版本部署。";
                Trace("CPU 不支持 AVX2，已阻止进入原生层");
                throw new PlatformNotSupportedException(LastError);
            }

            Trace("1/5 创建 Core ...");
            core = new Core();

            Trace("2/5 read_model ...");
            Model model = core.read_model(path);
            Trace("     read_model 成功");

            Trace("3/5 compile_model(" + PreferredDevice + ") ...");
            compiled_model = core.compile_model(model, PreferredDevice);
            Trace("     compile_model 成功");

            Trace("4/5 create_infer_request ...");
            infer_request = compiled_model.create_infer_request();
            inputTensor = infer_request.get_input_tensor();
            Trace("     输入张量已获取");

            Trace("5/5 解析 ultralytics 元数据 ...");
            //获取模型详细信息
            modelProto = ModelProto.Parser.ParseFromFile(path);
            var infos = modelProto.MetadataProps.ToList();

            // 元数据缺失时给出明确原因，而不是抛 NullReferenceException。
            // 直接用 Find(...).Value 在缺字段时会 NRE，现场只看到「加载模型失败」。
            string task = MetaValue(infos, "task");
            if (string.IsNullOrEmpty(task))
            {
                LastError = "加载模型失败：模型缺少 ultralytics 元数据（task 字段）。\n"
                            + "请用 ultralytics 的 model.export(format='onnx') 重新导出，"
                            + "不要使用第三方转换工具生成的裸 ONNX。";
                throw new InvalidOperationException(LastError);
            }

            modelInfo = new ModelInfo()
            {
                TaskName = task,
                Batch = MetaValue(infos, "batch") ?? "1",
                Imgsz = MetaValue(infos, "imgsz") ?? "[]",
                LabelNames = MetaValue(infos, "names") ?? "{}"
            };

            ModelType parsed;
            if (!Enum.TryParse(task, true, out parsed))
            {
                LastError = $"加载模型失败：未知任务类型 {task}（应为 detect / obb / segment / classify）";
                throw new InvalidOperationException(LastError);
            }
            modelType = parsed;

            // 动态输入兜底：--dynamic 导出的模型，OpenVINO 读到的输入维度是 0，
            // 后面取 targetWidth/Height 就成了 0x0，报「模型输入尺寸非法 0x0」。
            // 元数据里带了 imgsz，可以用它把输入张量显式定形，用户不必重新导出。
            EnsureStaticInputShape();

            Trace(string.Format("     加载完成：task={0}, 元数据imgsz={1}, 实际运行={2}x{3}, 动态输入={4}",
                task, modelInfo.Imgsz, _inputWidth, _inputHeight, IsDynamicInput ? "是" : "否"));
            Trace("========== 加载成功 ==========");

            return modelInfo;
        }

        /// <summary>
        /// 把动态输入张量定形：有用户指定的 <see cref="PreferredInputSize"/> 就按它，
        /// 否则按 metadata 里的 imgsz。
        ///
        /// 背景：export 时加 --dynamic，ONNX 输入就是 [batch,3,h,w] 这种 symbol 维度，
        /// OpenVINO 拿不到具体 H/W（get_shape() 返回 0）。
        /// 元数据里的 imgsz 是**导出命令的默认值**，训练用 1280 但导出没写 imgsz 时
        /// 它照样是 [640, 640]——照它定形就等于把 1280 的模型按 640 跑。
        /// </summary>
        private void EnsureStaticInputShape()
        {
            try
            {
                var sh = inputTensor.get_shape();
                bool degenerate = sh == null || sh.Count < 4 || sh[2] <= 0 || sh[3] <= 0;
                IsDynamicInput = degenerate;

                if (!degenerate)
                {
                    _inputHeight = (int)sh[2];
                    _inputWidth = (int)sh[3];
                    if (PreferredInputSize > 0 && PreferredInputSize != _inputWidth)
                    {
                        // 静态图导出时输入已经写死，这里改不了；说清楚而不是让人以为设置生效了
                        Trace(string.Format("     注意：模型是静态输入 {0}×{0}，运行尺寸设置 {1} 未生效（需重新导出）",
                            _inputWidth, PreferredInputSize));
                        LastError = string.Format("模型是静态输入 {0}×{1}，无法改成 {2}；"
                            + "要按新尺寸运行必须重新导出（不要加 --dynamic）。",
                            _inputWidth, _inputHeight, PreferredInputSize);
                    }
                    return;
                }

                int w, h;
                string rawShape = sh == null ? "(空)" : "[" + string.Join(", ", sh.ToArray()) + "]";
                bool hasMeta = TryParseImgsz(modelInfo == null ? null : modelInfo.Imgsz, out w, out h);

                if (PreferredInputSize > 0)
                {
                    // 用户显式指定优先。元数据那个 640 是导出默认值，不是训练尺寸，
                    // 对它做"自动判断"只会再次把 1280 的模型压到 640。
                    w = h = PreferredInputSize;
                    Trace(string.Format("     动态输入 {0}：按用户设置 {1}×{1} 定形（元数据 imgsz={2}）",
                        rawShape, PreferredInputSize, hasMeta ? modelInfo.Imgsz : "(无)"));
                }
                else if (!hasMeta)
                {
                    LastError = "模型是动态输入，读到的输入形状为 " + rawShape + "，且元数据里没有可用的 imgsz。\n"
                                + "请在【参数设置】里把「运行尺寸」填成训练时用的尺寸（如 1280），"
                                + "或用固定尺寸重新导出：export --weights best.pt --imgsz 1280（不要加 --dynamic）";
                    throw new InvalidOperationException(LastError);
                }

                // 有些版本 get_shape 会返回 [0]（长度都不够），先把长度补齐再设值
                inputTensor.set_shape(new Shape(new long[] { 1, 3, h, w }));

                var after = inputTensor.get_shape();
                if (after == null || after.Count < 4 || after[2] <= 0 || after[3] <= 0)
                {
                    LastError = $"模型是动态输入，按 {w}×{h} 定形后仍无效。\n"
                                + "请用固定尺寸重新导出：export --weights best.pt --imgsz " + h + "（不要加 --dynamic）";
                    throw new InvalidOperationException(LastError);
                }

                _inputHeight = (int)after[2];
                _inputWidth = (int)after[3];
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                LastError = "模型输入尺寸无法确定（动态输入）：" + ex.Message + "\n"
                            + "请用固定尺寸重新导出：export --weights best.pt --imgsz 640（不要加 --dynamic）";
                throw new InvalidOperationException(LastError, ex);
            }
        }

        /// <summary>解析 "[640, 640]" / "[640,480]" 这类 metadata 字符串。</summary>
        public static bool TryParseImgsz(string imgsz, out int w, out int h)
        {
            w = h = 0;
            if (string.IsNullOrWhiteSpace(imgsz)) return false;

            var nums = new List<int>();
            var sb = new StringBuilder();
            foreach (char c in imgsz)
            {
                if (char.IsDigit(c))
                {
                    sb.Append(c);
                }
                else if (sb.Length > 0)
                {
                    int v;
                    if (int.TryParse(sb.ToString(), out v)) nums.Add(v);
                    sb.Clear();
                }
            }
            if (sb.Length > 0)
            {
                int v;
                if (int.TryParse(sb.ToString(), out v)) nums.Add(v);
            }

            nums = nums.Where(n => n > 0).ToList();
            if (nums.Count == 0) return false;
            if (nums.Count == 1)
            {
                w = h = nums[0];
                return true;
            }
            h = nums[0];    // imgsz 写作 [H, W]
            w = nums[1];
            return true;
        }

        private static string MetaValue(IEnumerable<StringStringEntryProto> infos, string key)
        {
            if (infos == null) return null;
            var hit = infos.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
            // StringStringEntryProto 是类，未命中时 FirstOrDefault 返回 null
            return hit == null ? null : hit.Value;
        }

        public ModelInfo LoadOnnxModel(string path, ModelType modelType)
        {
            core = new Core();
            Model model = core.read_model(path);
            compiled_model = core.compile_model(model, "AUTO");
            infer_request = compiled_model.create_infer_request();
            inputTensor = infer_request.get_input_tensor();

            this.modelType = modelType;
            this.modelInfo = null;

            return modelInfo;
        }
        #endregion

        #region Onnx推理

        /// <summary>首次推理单独记一条日志：加载成功但一推理就崩的情况也要能定位。</summary>
        private bool _tracedFirstInference;

        public InferenceResult Inference(Bitmap image, float confidence = 0.5f, float iou = 0.5f)
        {
            ClearError();
            if (image == null)
            {
                LastError = "推理失败：输入图像为 null（检查输入图像链接是否已连接）";
                return null;
            }
            if (infer_request == null)
            {
                LastError = "推理失败：模型尚未加载（先调用 LoadOnnxModel）";
                return null;
            }

            if (!_tracedFirstInference)
            {
                _tracedFirstInference = true;
                Trace(string.Format("首次推理：image={0}x{1}, conf={2}, iou={3}, type={4}",
                    image.Width, image.Height, confidence, iou, modelType));
            }

            switch (modelType)
            {
                case ModelType.obb:
                    return InferenceObb(image, confidence, iou);
                case ModelType.detect:
                    return InferenceDetect(image, confidence, iou);
                case ModelType.classify:
                    return InferenceClassify(image, confidence);
                case ModelType.segment:
                    return InferenceSegment(image, confidence, iou);

            }
            LastError = $"推理失败：不支持的模型任务类型 {modelType}";
            return null;
        }
        #endregion

        #region Obb检测
        /*
         张量 output: float32[1, 20, 21504] 的解释
            1: 代表批次大小 batch size，通常在推理过程中为 1。
            20: 代表每个预测框的特征维度，包括定向边界框相关的信息和类别信息。这个 20 维度可能包含如下信息：
                4: 水平边界框的四个坐标值（x, y, w, h，表示中心坐标和宽高）。
                1: 旋转角度（theta），用于表示定向边界框的旋转角度。
                1: 置信度分数（表示这个框是否包含物体的置信度）。
                n: 类别分数，假设有 n 个类别。
                对于 20 维来说，假设模型检测了 15 个类别，那么这个维度可以分解为：

                4: 边界框（x, y, w, h）。
                1: 旋转角度（theta）。
                1: 置信度。
                15: 类别分数。
            21504: 这是网络在特征图上生成的总候选框数量。这个数值通常取决于 YOLOv8 网络的输出特征图尺寸和网格大小，例如，84x256 = 21504，可能来自特征图的宽度和高度。

            OBB 检测输出张量的内容
                对于每个预测框的 20 维特征，通常包含以下几部分：

                1.水平边界框信息:
                    x, y: 边界框中心点的 x 和 y 坐标。
                    w, h: 边界框的宽度和高度。

                2.旋转角度:
                    theta: 定向边界框的旋转角度（通常以弧度表示，范围在 [-π, π]），表示边界框相对于水平轴的倾斜程度。

                3.置信度:
                    表示检测到物体的置信度分数。

                4.类别分数:
                    表示该边界框属于某个类别的概率值。对于 15 个类别，可能会有 15 个分类分数，表示该目标属于每个类别的置信度。

            定向边界框 (OBB) 的输出流程
                1.网格点生成预测框:
                    模型基于特征图的每个网格点生成多个预测框。这些预测框不仅预测了水平边界框，还预测了边界框的旋转角度（theta）。

                2.预测定向边界框 (OBB):
                    每个候选框的预测信息不仅包括物体的中心坐标和宽高，还包括其旋转角度，以便生成更精确的定向边界框。

                3.置信度和类别预测:
                    模型同时为每个候选框预测物体的存在置信度和类别置信度，用于后续的 NMS（非极大值抑制）等处理。

                4.后处理 (NMS):
                    后处理阶段会对所有预测框进行 NMS，去除重叠的框，同时生成最终的 OBB。
        */
        private InferenceResult InferenceObb(Bitmap image, float confidence = 0.5f, float iou = 0.5f)
        {
            try
            {
                long preprocessTime = 0;
                long inferenceTime = 0;
                long postprocessTime = 0;
                Stopwatch time = new Stopwatch();

                time.Restart();
                // 调整图像尺寸以符合ONNX模型的输入要求。
                // 优先用加载时缓存的宽高：动态输入模型 get_shape() 会返回 0，
                // 直接取会把 ratio 算成 0/inf，后面 LetterboxResize 抛异常。
                // 注意 NCHW 是 [N,C,H,W]，所以 H=索引2、W=索引3。
                var obbShape = inputTensor.get_shape();
                int targetWidth = _inputWidth > 0 ? _inputWidth : (int)obbShape[3];
                int targetHeight = _inputHeight > 0 ? _inputHeight : (int)obbShape[2];
                int ortImgWidth = image.Width;
                int ortImgHeight = image.Height;

                // Letterbox + 归一化一次完成：灰度图不再经过 32bpp 中间图和四维数组。
                // ratio / padX / padY 的口径与老实现逐位一致，框坐标不会漂。
                float ratio;
                float padX, padY;
                var tensor = BuildInputTensor(image, targetWidth, targetHeight,
                    out ratio, out padX, out padY);

                //输入预处理数据
                inputTensor.set_data<float>(tensor);
                time.Stop();
                preprocessTime = time.ElapsedMilliseconds;

                time.Restart();
                // 推理
                infer_request.infer();
                time.Stop();
                inferenceTime = time.ElapsedMilliseconds;

                time.Restart();
                // 获取输出张量
                var output_tensor = infer_request.get_output_tensor();
                var shape = output_tensor.get_shape();
                var output_length = (int)output_tensor.get_size();
                float[] output_data = output_tensor.get_data<float>(output_length);
                LastOutputShape = shape == null ? new long[0] : shape.ToArray();
                LastMaxScore = 0f;

                Dictionary<int, string> labelNames = GetCachedLabelNames();

                // OBB 输出布局：[1, 4 + nc + 1, N]，最后那个通道是旋转角 theta（弧度）。
                // 类别通道数必须减掉 5（4 个 xywh + 1 个 theta），否则会把角度当类别。
                int nc = (int)shape[1] - 5;
                if (nc <= 0)
                {
                    LastError = $"检测失败：OBB 输出形状异常 [{shape[0]},{shape[1]},{shape[2]}]，"
                                + "期望 [1, 4+nc+1, N]";
                    return null;
                }
                int thetaChannel = (int)shape[1] - 1;
                int anchorCount = (int)shape[2];

                // 原来先 ReshapeTo3D 成一维浮点数组再逐元素访问，白白多拷 20 万个数；
                // [1,C,N] 是连续内存，(0,c,i) 的下标就是 c*N+i，直接读原数组即可。
                List<Boxes> raw = new List<Boxes>(64);

                for (int i = 0; i < anchorCount; i++)
                {
                    // 一个 anchor 只取分数最高的那个类别。
                    // 原实现按「类别 × anchor」双层循环、各自建框，
                    // 同一个位置会冒出好几种类别的重复框，NMS 也救不回来。
                    int bestCls = -1;
                    float bestScore = 0f;
                    for (int c = 0; c < nc; c++)
                    {
                        float s = output_data[(4 + c) * anchorCount + i];
                        if (s > bestScore)
                        {
                            bestScore = s;
                            bestCls = c;
                        }
                    }
                    if (bestScore > LastMaxScore) LastMaxScore = bestScore;
                    if (bestCls < 0 || bestScore <= confidence) continue;

                    float cx = (output_data[i] - padX) / ratio;
                    float cy = (output_data[anchorCount + i] - padY) / ratio;
                    float bw = output_data[2 * anchorCount + i] / ratio;
                    float bh = output_data[3 * anchorCount + i] / ratio;
                    float theta = output_data[thetaChannel * anchorCount + i];

                    if (bw <= 0 || bh <= 0 || float.IsNaN(theta) || float.IsInfinity(theta))
                        continue;

                    var box = new Boxes
                    {
                        Confidence = bestScore,
                        LabelId = bestCls,
                        LabelName = LookupLabel(labelNames, bestCls),
                        Angle = theta,
                        X = cx,
                        Y = cy,
                        Width = bw,
                        Height = bh
                    };
                    ClampRotatedBox(box, ortImgWidth, ortImgHeight);
                    box.Corners = Xywhr2Corners(box.X, box.Y, box.Width, box.Height, box.Angle);
                    raw.Add(box);
                }

                // 旋转框 NMS：用多边形 IoU，不能用轴对齐 IoU。
                // 轴对齐会把「斜着放、但外接矩形相交」的两个框误判为重叠，
                // 密集场景下会把真目标压掉。
                List<Boxes> obb_Boxes = NonMaxSuppressionObb(raw, iou);
                time.Stop();
                postprocessTime = time.ElapsedMilliseconds;

                return new InferenceResult()
                {
                    Boxes = obb_Boxes,
                    ModelType = modelType,
                    ModelInfo = modelInfo,
                    OriginalImage = image,
                    PreprocessTime = preprocessTime,
                    InferenceTime = inferenceTime,
                    PostprocessTime = postprocessTime
                };
            }
            catch (Exception ex)
            {
                SetError("OBB 检测", ex);
                return null;
            }

        }
        #endregion

        #region ObjectDetect检测
        /*
         张量 output: float32[1, 84, 8400] 的结构说明

            1: 批次大小 batch size，通常在推理过程中为 1。

            84: 每个候选框的预测特征维度，总共有 84 个数值。它的组成如下：
                4: 边界框的坐标信息（x, y, w, h），表示中心点的 x 和 y 以及边界框的宽度 w 和高度 h。
                1: 置信度分数，表示该候选框包含物体的概率。
                80: 类别概率分布（假设检测的类别有 80 个），每个类别都有一个概率值。
                因此，84 维特征可以分解为：4 (边界框坐标) + 1 (置信度) + 80 (类别分数)。

            8400: 表示网络输出的总候选框数量。这个值通常由网络输出特征图的尺寸决定，表示 YOLOv8 在特征图上的每个位置生成了 8400 个候选框。这可以通过输出特征图的尺寸相乘得出，如 80x105 = 8400。

            解释各个部分的意义
            边界框坐标 (x, y, w, h):

            x: 边界框的中心点在图像中的 x 坐标。
            y: 边界框的中心点在图像中的 y 坐标。
            w: 边界框的宽度。
            h: 边界框的高度。
            YOLO 模型的边界框是通过网格的坐标来计算的，这意味着预测的是相对坐标，需要通过后处理（如乘以输入图像的宽高）才能得到实际像素值。

            置信度:
                置信度表示该边界框内是否包含物体的概率，值在 0 到 1 之间。如果置信度较高（例如 > 0.5），则认为该候选框中可能存在物体。

            类别分数:
                80 个类别分数对应于每个类别的概率值。模型会根据类别分数选择概率最高的类别作为该边界框内物体的类别。

            目标检测流程
                候选框生成:
                    YOLOv8 在输出特征图的每个网格点上生成多个候选框。通过 8400 个候选框的预测，每个候选框都有 84 维特征信息。

                边界框解析:
                    模型输出的 x, y, w, h 是归一化的相对坐标，需要通过乘以图像的宽度和高度，得到实际的边界框尺寸。

                置信度筛选:
                    根据置信度值，选择置信度高于某个阈值的候选框。如果置信度低于阈值，则认为该候选框不包含有效物体。

                类别分数解析:
                    对于每个候选框，选择类别分数最高的类别作为该候选框的最终类别预测。
                非极大值抑制（NMS）:
                    YOLO 输出的边界框可能有重叠，使用 NMS 去除重叠度高的候选框，保留置信度最高的框。
         */
        private InferenceResult InferenceDetect(Bitmap image, float confidence = 0.5f, float iou = 0.5f)
        {
            try
            {
                long preprocessTime = 0;
                long inferenceTime = 0;
                long postprocessTime = 0;
                Stopwatch time = new Stopwatch();

                time.Restart();
                // 调整图像尺寸以符合ONNX模型的输入要求
                // 优先用加载时定好的尺寸：动态输入模型在 EnsureStaticInputShape 里
                // 已经按 metadata 的 imgsz 定形，这里再读 get_shape() 不可靠
                int targetWidth = _inputWidth;
                int targetHeight = _inputHeight;

                if (targetWidth <= 0 || targetHeight <= 0)
                {
                    var inShape = inputTensor.get_shape();
                    if (inShape == null || inShape.Count < 4)
                    {
                        LastError = "检测失败：读不到模型输入尺寸。\n"
                                    + "该 ONNX 很可能是动态输入导出的（export 时加了 --dynamic），"
                                    + "请用固定尺寸重新导出：--imgsz 640（不要加 --dynamic）";
                        return null;
                    }
                    targetWidth = (int)inShape[3];   // NCHW: [N, C, H, W]
                    targetHeight = (int)inShape[2];
                }

                if (targetWidth <= 0 || targetHeight <= 0)
                {
                    LastError = "检测失败：模型输入尺寸为 0x0。\n"
                                + "该 ONNX 是动态输入导出的（export 时加了 --dynamic），"
                                + "请用固定尺寸重新导出：--imgsz 640（不要加 --dynamic）";
                    return null;
                }

                int ortImgWidth = image.Width;
                int ortImgHeight = image.Height;

                float ratio = Math.Min((float)targetWidth / ortImgWidth, (float)targetHeight / ortImgHeight);

                //Resize图片
                //Resize + 归一化一次完成（灰度走定点面积平均，彩色仍走 GDI+ 高质量插值）
                var tensor = BuildInputTensor(image, targetWidth, targetHeight);

                //输入预处理数据
                inputTensor.set_data<float>(tensor);
                time.Stop();
                preprocessTime = time.ElapsedMilliseconds;

                time.Restart();
                // 推理
                infer_request.infer();
                time.Stop();
                inferenceTime = time.ElapsedMilliseconds;

                time.Restart();
                // 获取输出张量
                var output_tensor = infer_request.get_output_tensor();
                var shape = output_tensor.get_shape();
                var output_length = (int)output_tensor.get_size();
                float[] output_data = output_tensor.get_data<float>(output_length);
                LastOutputShape = shape == null ? new long[0] : shape.ToArray();
                LastMaxScore = 0f;

                Dictionary<int, string> labelNames = GetCachedLabelNames();

                // 计算填充的像素数（letterbox 居中填充）
                float padX = (targetWidth - ratio * ortImgWidth) / 2f;
                float padY = (targetHeight - ratio * ortImgHeight) / 2f;

                List<Boxes> raw = new List<Boxes>();

                // 两种常见导出格式都要支持：
                //   A) 原始 YOLOv8 输出 [1, 4+nc, N]        —— 未内置 NMS
                //   B) 内置 NMS 输出   [1, N, 6]            —— 每行 x1,y1,x2,y2,score,cls
                //      ultralytics 8.x 的 end2end / nms=True 导出属于此类
                // 原实现只按 A 解析，遇到 B 会把 300x6 当成 296 个"类别"读，
                // 结果是垃圾框甚至越界索引。
                // 判定顺序很重要：先看最后一维是不是 6（NMS 每行 x1,y1,x2,y2,score,cls）。
                // 只有 [1, nc+4, N] 与 [1, N, 6] 在 N=6 且 nc=2 时才会撞车，属于极端情况，
                // 这里按「最后一维为 6 就是 NMS 格式」优先处理，避免 max_det 较小时误判。
                bool isNmsOutput = shape.Count == 3 && shape[2] == 6 && shape[1] != 6;

                if (isNmsOutput)
                {
                    int boxCount = (int)shape[1];
                    for (int i = 0; i < boxCount; i++)
                    {
                        float score = output_data[i * 6 + 4];
                        if (score > LastMaxScore) LastMaxScore = score;
                        if (score <= confidence) continue;

                        float x1 = output_data[i * 6 + 0];
                        float y1 = output_data[i * 6 + 1];
                        float x2 = output_data[i * 6 + 2];
                        float y2 = output_data[i * 6 + 3];
                        int cls = (int)Math.Round(output_data[i * 6 + 5]);

                        var box = new Boxes
                        {
                            Confidence = score,
                            LabelId = cls,
                            LabelName = LookupLabel(labelNames, cls),
                            Angle = 0,
                            X = (x1 + x2) / 2f,
                            Y = (y1 + y2) / 2f,
                            Width = Math.Max(0, x2 - x1),
                            Height = Math.Max(0, y2 - y1)
                        };
                        raw.Add(box);
                    }

                    // 坐标空间判定：
                    // ultralytics 的 NMSModel（nms=True / end2end 导出）输出的框
                    // 仍然是**letterbox 之后输入空间**的坐标（0..imgsz），
                    // 它只做 NMS，不做 scale_boxes 还原。所以必须减 pad 再除 ratio。
                    //
                    // 但某些第三方转换工具导出的模型已经是原图坐标，
                    // 盲目反算会把框缩到左上角。这里两种都算一遍，
                    // 取「落在图像内的框更多」的那个解释。
                    if (Math.Abs(ratio - 1f) > 1e-3 || Math.Abs(padX) > 0.5f || Math.Abs(padY) > 0.5f)
                    {
                        var asLetterbox = raw.Select(b => CloneBox(b)).ToList();
                        foreach (var b in asLetterbox)
                        {
                            b.X = (b.X - padX) / ratio;
                            b.Y = (b.Y - padY) / ratio;
                            b.Width = b.Width / ratio;
                            b.Height = b.Height / ratio;
                        }

                        int scoreRaw = CountInside(raw, ortImgWidth, ortImgHeight);
                        int scoreScaled = CountInside(asLetterbox, ortImgWidth, ortImgHeight);
                        if (scoreScaled >= scoreRaw)
                        {
                            raw = asLetterbox;
                        }
                    }

                    foreach (var b in raw)
                    {
                        ClampBox(b, ortImgWidth, ortImgHeight);
                    }

                    // 该格式模型内部已做 NMS，这里不再重复抑制，
                    // 但仍按置信度降序输出，保证 X1 是最高分框
                    raw = raw.OrderByDescending(b => b.Confidence).ToList();
                    postprocessTime = time.ElapsedMilliseconds;
                }
                else
                {
                    // 兜底：可能是 [1, 4+nc, N] 也可能是 [1, N, 4+nc]
                    var o3 = ReshapeTo3D(output_data, (int)shape[0], (int)shape[1], (int)shape[2]);

                    int channels = (int)shape[1];
                    int anchors = (int)shape[2];
                    bool transposed = false;      // true 表示 [1, N, 4+nc]
                    if (channels <= 4 && anchors > 4)
                    {
                        transposed = true;
                    }
                    else if (anchors < channels && channels > 4)
                    {
                        // 正常情况 anchors(8400) >> channels(4+nc)，若反过来说明轴反了
                        transposed = true;
                    }

                    int nc = (transposed ? anchors : channels) - 4;
                    if (nc <= 0)
                    {
                        LastError = $"检测失败：输出张量形状异常 [{shape[0]},{shape[1]},{shape[2]}]，无法解析为检测输出";
                        return null;
                    }

                    int anchorCount = transposed ? channels : anchors;

                    for (int i = 0; i < anchorCount; i++)
                    {
                        // 找分数最高的类别
                        int bestCls = -1;
                        float bestScore = 0f;
                        for (int c = 0; c < nc; c++)
                        {
                            float s = transposed ? o3[0, i, 4 + c] : o3[0, 4 + c, i];
                            if (s > bestScore)
                            {
                                bestScore = s;
                                bestCls = c;
                            }
                        }
                        if (bestScore > LastMaxScore) LastMaxScore = bestScore;
                        if (bestScore <= confidence || bestCls < 0) continue;

                        float cx = transposed ? o3[0, i, 0] : o3[0, 0, i];
                        float cy = transposed ? o3[0, i, 1] : o3[0, 1, i];
                        float w = transposed ? o3[0, i, 2] : o3[0, 2, i];
                        float h = transposed ? o3[0, i, 3] : o3[0, 3, i];

                        // 反 letterbox：先减填充再除缩放
                        var box = new Boxes
                        {
                            Confidence = bestScore,
                            LabelId = bestCls,
                            LabelName = LookupLabel(labelNames, bestCls),
                            Angle = 0,
                            X = (cx - padX) / ratio,
                            Y = (cy - padY) / ratio,
                            Width = w / ratio,
                            Height = h / ratio
                        };
                        ClampBox(box, ortImgWidth, ortImgHeight);
                        raw.Add(box);
                    }

                    //NMS
                    raw = NonMaxSuppression(raw, iou);
                    postprocessTime = time.ElapsedMilliseconds;
                }

                // 临时位图已在 BuildInputTensor 内部释放

                return new InferenceResult()
                {
                    Boxes = raw,
                    ModelType = modelType,
                    ModelInfo = modelInfo,
                    OriginalImage = image,
                    PreprocessTime = preprocessTime,
                    InferenceTime = inferenceTime,
                    PostprocessTime = postprocessTime,
                };
            }
            catch (Exception ex)
            {
                SetError("检测", ex);
                return null;
            }

        }

        /// <summary>深拷贝一个框（用于比较两种坐标解释，避免互相污染）。</summary>
        private static Boxes CloneBox(Boxes b)
        {
            return new Boxes
            {
                Confidence = b.Confidence,
                LabelId = b.LabelId,
                LabelName = b.LabelName,
                Angle = b.Angle,
                X = b.X,
                Y = b.Y,
                Width = b.Width,
                Height = b.Height,
                BoxIndex = b.BoxIndex,
                Corners = b.Corners
            };
        }

        #region OBB 几何：角点、多边形 IoU、旋转 NMS

        /// <summary>
        /// [cx, cy, w, h, theta] → 4 个角点（顺时针/逆时针一致），返回 8 个数。
        ///
        /// 与 ultralytics 的 xywhr2xyxyxyxy 完全一致：
        ///   vec1 = [ w/2*cos,  w/2*sin ]
        ///   vec2 = [-h/2*sin,  h/2*cos ]
        ///   p1 = c + v1 + v2, p2 = c + v1 - v2, p3 = c - v1 - v2, p4 = c - v1 + v2
        /// </summary>
        internal static float[] Xywhr2Corners(double cx, double cy, double w, double h, double theta)
        {
            double cos = Math.Cos(theta), sin = Math.Sin(theta);
            double v1x = w / 2 * cos, v1y = w / 2 * sin;
            double v2x = -h / 2 * sin, v2y = h / 2 * cos;

            return new[]
            {
                (float)(cx + v1x + v2x), (float)(cy + v1y + v2y),
                (float)(cx + v1x - v2x), (float)(cy + v1y - v2y),
                (float)(cx - v1x - v2x), (float)(cy - v1y - v2y),
                (float)(cx - v1x + v2x), (float)(cy - v1y + v2y)
            };
        }

        /// <summary>把旋转框的中心约束到图像内，宽高不超过图像对角线。</summary>
        private static void ClampRotatedBox(Boxes box, int imgW, int imgH)
        {
            if (box == null) return;
            box.X = Math.Min(Math.Max(box.X, 0f), imgW);
            box.Y = Math.Min(Math.Max(box.Y, 0f), imgH);
            double maxSide = Math.Sqrt((double)imgW * imgW + (double)imgH * imgH);
            box.Width = (float)Math.Min(box.Width, maxSide);
            box.Height = (float)Math.Min(box.Height, maxSide);
            // 角度归一化到 [-pi, pi)，避免不同版本的序列化差异影响下游
            double a = box.Angle % (2 * Math.PI);
            if (a >= Math.PI) a -= 2 * Math.PI;
            if (a < -Math.PI) a += 2 * Math.PI;
            box.Angle = (float)a;
        }

        /// <summary>多边形面积（鞋带公式）。points 为 [x1,y1,x2,y2,...]。</summary>
        internal static double PolygonArea(IList<float> pts)
        {
            int n = pts.Count / 2;
            if (n < 3) return 0;
            double s = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                s += (double)pts[2 * i] * pts[2 * j + 1] - (double)pts[2 * j] * pts[2 * i + 1];
            }
            return Math.Abs(s) / 2.0;
        }

        /// <summary>多边形有符号面积：正=逆时针，负=顺时针（按屏幕坐标 y 向下看）。</summary>
        private static double SignedArea(IList<float> pts)
        {
            int n = pts.Count / 2;
            if (n < 3) return 0;
            double s = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                s += (double)pts[2 * i] * pts[2 * j + 1] - (double)pts[2 * j] * pts[2 * i + 1];
            }
            return s / 2.0;
        }

        /// <summary>
        /// Sutherland–Hodgman：用一个凸多边形裁剪另一个凸多边形。
        /// 旋转矩形都是凸的，所以这个算法在这里是精确的，不需要采样近似。
        /// </summary>
        private static List<float> ClipPolygon(List<float> subject, List<float> clip)
        {
            List<float> output = new List<float>(subject);

            // 内侧判定必须跟着裁剪多边形的绕向走。
            // 角点顺序由 xywhr 公式决定，绕向不保证是逆时针；写死 >=0 会让
            // 交集恒为空（表现为「旋转框永不互相抑制」）。
            double clipSigned = SignedArea(clip);
            bool ccw = clipSigned >= 0;

            int cn = clip.Count / 2;
            for (int e = 0; e < cn && output.Count >= 6; e++)
            {
                int e2 = (e + 1) % cn;
                float ax = clip[2 * e], ay = clip[2 * e + 1];
                float bx = clip[2 * e2], by = clip[2 * e2 + 1];

                List<float> input = output;
                output = new List<float>(input.Count + 4);

                int n = input.Count / 2;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    float px = input[2 * i], py = input[2 * i + 1];
                    float qx = input[2 * j], qy = input[2 * j + 1];

                    double dp = Cross(ax, ay, bx, by, px, py);
                    double dq = Cross(ax, ay, bx, by, qx, qy);
                    bool inP = ccw ? dp >= 0 : dp <= 0;
                    bool inQ = ccw ? dq >= 0 : dq <= 0;

                    if (inP) { output.Add(px); output.Add(py); }
                    if (inP != inQ)
                    {
                        double t = dp / (dp - dq);
                        output.Add((float)(px + t * (qx - px)));
                        output.Add((float)(py + t * (qy - py)));
                    }
                }
            }
            return output;
        }

        private static double Cross(double ax, double ay, double bx, double by, double px, double py)
        {
            return (bx - ax) * (py - ay) - (by - ay) * (px - ax);
        }

        /// <summary>两个凸四边形的 IoU（交集面积 / 并集面积）。</summary>
        internal static double PolygonIoU(IList<float> a, IList<float> b)
        {
            if (a == null || b == null || a.Count < 6 || b.Count < 6) return 0;

            double areaA = PolygonArea(a);
            double areaB = PolygonArea(b);
            if (areaA <= 0 || areaB <= 0) return 0;

            var al = new List<float>(a);
            var bl = new List<float>(b);
            var inter = ClipPolygon(al, bl);
            double areaI = inter.Count >= 6 ? PolygonArea(inter) : 0;

            double union = areaA + areaB - areaI;
            return union <= 0 ? 0 : areaI / union;
        }

        /// <summary>
        /// 旋转框 NMS（class-aware）：同类之间按多边形 IoU 抑制，不同类互不影响。
        ///
        /// 原来的 NonMaxSuppression 用 Boxes 的中心/宽高算轴对齐 IoU，
        /// 对旋转框是错的：斜放的框外接矩形相交、本体其实不重叠，会被误压。
        ///
        /// 性能上做了两处改动（结果与老实现逐位一致，只是更快）：
        ///   1. 先比外接矩形（AABB）：不相交的两个凸四边形交集必为空 → IoU=0，直接跳过；
        ///      密集场景下能砍掉 95% 的裁剪运算。
        ///   2. 裁剪不再每次 new 三个 List&lt;float&gt;，改用方法内复用的定长浮点缓冲。
        ///      原来是 O(n²) 次、每次 3 个堆分配，上千个候选时 GC 会占掉几百毫秒。
        /// </summary>
        private List<Boxes> NonMaxSuppressionObb(List<Boxes> boxes, float iouThreshold, bool classAware = true)
        {
            var picked = new List<Boxes>();
            if (boxes == null || boxes.Count == 0) return picked;

            // 置信度降序，保证输出第一个是最可信的
            var sorted = boxes.OrderByDescending(b => b.Confidence).ToList();
            int n = sorted.Count;
            var suppressed = new bool[n];

            // 角点 + 外接矩形一次算好（下面每对比较都要用）
            var aabb = new float[n * 4];
            for (int i = 0; i < n; i++)
            {
                var b = sorted[i];
                if (b.Corners == null || b.Corners.Length < 8)
                    b.Corners = Xywhr2Corners(b.X, b.Y, b.Width, b.Height, b.Angle);

                float minX = float.MaxValue, minY = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue;
                for (int k = 0; k < 4; k++)
                {
                    float x = b.Corners[2 * k], y = b.Corners[2 * k + 1];
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
                aabb[4 * i] = minX; aabb[4 * i + 1] = minY;
                aabb[4 * i + 2] = maxX; aabb[4 * i + 3] = maxY;
            }

            // 复用缓冲：凸四边形的交集最多 8 个顶点
            var bufA = new float[64];
            var bufB = new float[64];

            for (int i = 0; i < n; i++)
            {
                if (suppressed[i]) continue;
                var a = sorted[i];
                picked.Add(a);

                float ax1 = aabb[4 * i], ay1 = aabb[4 * i + 1];
                float ax2 = aabb[4 * i + 2], ay2 = aabb[4 * i + 3];

                for (int j = i + 1; j < n; j++)
                {
                    if (suppressed[j]) continue;
                    var b = sorted[j];
                    if (classAware && b.LabelId != a.LabelId) continue;

                    // 外接矩形不相交 → 凸多边形交集必空，不用算
                    if (aabb[4 * j] > ax2 || aabb[4 * j + 2] < ax1) continue;
                    if (aabb[4 * j + 1] > ay2 || aabb[4 * j + 3] < ay1) continue;

                    if (PolygonIoUNoAlloc(a.Corners, b.Corners, bufA, bufB) > iouThreshold)
                        suppressed[j] = true;
                }
            }

            return picked;
        }

        /// <summary>两个凸四边形的 IoU，调用方提供缓冲，内层循环零分配。</summary>
        private static double PolygonIoUNoAlloc(float[] a, float[] b, float[] bufA, float[] bufB)
        {
            if (a == null || b == null || a.Length < 6 || b.Length < 6) return 0;

            double areaA = PolygonArea(a);
            double areaB = PolygonArea(b);
            if (areaA <= 0 || areaB <= 0) return 0;

            int interN = ClipConvexQuad(a, 8, b, 8, bufA, bufB);
            double areaI = interN >= 6 ? PolygonAreaCount(bufA, interN) : 0;

            double union = areaA + areaB - areaI;
            return union <= 0 ? 0 : areaI / union;
        }

        /// <summary>
        /// Sutherland–Hodgman 裁剪的无分配版本：结果留在 bufA 里，返回顶点个数（浮点数个数）。
        /// 语义与 <see cref="ClipPolygon"/> 完全一致（同样的绕向判定、同样的交点公式）。
        /// </summary>
        private static int ClipConvexQuad(float[] subject, int subjN, float[] clip, int clipN,
            float[] bufA, float[] bufB)
        {
            int srcN = Math.Min(subjN, bufA.Length);
            for (int k = 0; k < srcN; k++) bufA[k] = subject[k];

            double clipSigned = SignedAreaCount(clip, clipN);
            bool ccw = clipSigned >= 0;

            int cn = clipN / 2;
            for (int e = 0; e < cn && srcN >= 6; e++)
            {
                int e2 = (e + 1) % cn;
                float ax = clip[2 * e], ay = clip[2 * e + 1];
                float bx = clip[2 * e2], by = clip[2 * e2 + 1];

                int outN = 0;
                int m = srcN / 2;
                for (int i = 0; i < m; i++)
                {
                    int j = (i + 1) % m;
                    float px = bufA[2 * i], py = bufA[2 * i + 1];
                    float qx = bufA[2 * j], qy = bufA[2 * j + 1];

                    double dp = Cross(ax, ay, bx, by, px, py);
                    double dq = Cross(ax, ay, bx, by, qx, qy);
                    bool inP = ccw ? dp >= 0 : dp <= 0;
                    bool inQ = ccw ? dq >= 0 : dq <= 0;

                    if (inP && outN + 2 <= bufB.Length)
                    {
                        bufB[outN++] = px;
                        bufB[outN++] = py;
                    }
                    if (inP != inQ && outN + 2 <= bufB.Length)
                    {
                        double t = dp / (dp - dq);
                        bufB[outN++] = (float)(px + t * (qx - px));
                        bufB[outN++] = (float)(py + t * (qy - py));
                    }
                }

                // 拷回 A 继续下一轮裁剪
                for (int k = 0; k < outN; k++) bufA[k] = bufB[k];
                srcN = outN;
            }

            return srcN;
        }

        private static double SignedAreaCount(float[] pts, int count)
        {
            int n = count / 2;
            if (n < 3) return 0;
            double s = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                s += (double)pts[2 * i] * pts[2 * j + 1] - (double)pts[2 * j] * pts[2 * i + 1];
            }
            return s / 2.0;
        }

        private static double PolygonAreaCount(float[] pts, int count)
        {
            double s = SignedAreaCount(pts, count);
            return Math.Abs(s);
        }

        #endregion

        /// <summary>统计有多少个框的中心像素落在图像内，用于挑选坐标解释。</summary>
        private static int CountInside(List<Boxes> boxes, int imgW, int imgH)
        {
            int n = 0;
            foreach (var b in boxes)
            {
                if (b.X >= 0 && b.X <= imgW && b.Y >= 0 && b.Y <= imgH) n++;
            }
            return n;
        }

        /// <summary>把框裁剪到图像范围内。
        /// 原实现不做裁剪，letterbox 还原时坐标系微小误差会让框中出现
        /// 负坐标或超出图像，下游按像素取值时会越界。
        /// </summary>
        private static void ClampBox(Boxes box, int imgW, int imgH)
        {
            if (box == null) return;
            float halfW = Math.Abs(box.Width) / 2f;
            float halfH = Math.Abs(box.Height) / 2f;

            float cx = Math.Min(Math.Max(box.X, halfW), Math.Max(imgW - halfW, halfW));
            float cy = Math.Min(Math.Max(box.Y, halfH), Math.Max(imgH - halfH, halfH));

            box.X = cx;
            box.Y = cy;
            box.Width = Math.Min(Math.Abs(box.Width), imgW);
            box.Height = Math.Min(Math.Abs(box.Height), imgH);
        }

        /// <summary>安全取类别名，缺失时返回类别 id 字符串而不是抛异常。</summary>
        private static string LookupLabel(Dictionary<int, string> names, int cls)
        {
            if (names != null && names.TryGetValue(cls, out var name) && !string.IsNullOrEmpty(name))
                return name;
            return cls.ToString();
        }

        /// <summary>
        /// 解析模型 metadata 里的 names。
        /// 不同 ultralytics 版本写法不同，都要吃：
        ///   标准 JSON    {"0": "螺丝", "1": "垫片"}
        ///   Python 字面量 {0: '螺丝', 1: '垫片'}
        /// 原实现只认 JSON，遇到后者会抛异常（虽然 Newtonsoft 恰好宽容，
        /// 但换解析器或换版本就不保证了），因此这里统一做容错。
        /// </summary>
        /// <summary>
        /// 类别名只解析一次：ModelInfo 换了才重新反序列化。
        /// 原实现在 OBB/detect 的后处理里**每帧**做一次 JSON 解析，纯属白花时间。
        /// </summary>
        private Dictionary<int, string> GetCachedLabelNames()
        {
            if (_labelNameCache == null || !ReferenceEquals(_labelNameCacheSource, modelInfo))
            {
                _labelNameCache = ParseLabelNames(modelInfo);
                _labelNameCacheSource = modelInfo;
            }
            return _labelNameCache;
        }

        public static Dictionary<int, string> ParseLabelNames(ModelInfo info)
        {
            var result = new Dictionary<int, string>();
            if (info == null || string.IsNullOrWhiteSpace(info.LabelNames)) return result;

            string raw = info.LabelNames.Trim();
            try
            {
                var d = JsonConvert.DeserializeObject<Dictionary<int, string>>(raw);
                if (d != null)
                {
                    foreach (var kv in d) result[kv.Key] = kv.Value;
                    return result;
                }
            }
            catch { /* 落到下面的手工解析 */ }

            try
            {
                var d = JsonConvert.DeserializeObject<Dictionary<string, string>>(raw);
                if (d != null)
                {
                    foreach (var kv in d)
                    {
                        if (int.TryParse(kv.Key, out int id)) result[id] = kv.Value;
                    }
                    if (result.Count > 0) return result;
                }
            }
            catch { /* 落到下面的手工解析 */ }

            // 手工解析 Python dict 字面量
            var body = raw.Trim();
            if (body.StartsWith("{")) body = body.Substring(1);
            if (body.EndsWith("}")) body = body.Substring(0, body.Length - 1);
            foreach (var part in body.Split(','))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0) continue;
                string key = part.Substring(0, colon).Trim().Trim('\'', '"', ' ');
                string val = part.Substring(colon + 1).Trim().Trim('\'', '"', ' ');
                if (int.TryParse(key, out int id)) result[id] = val;
            }
            return result;
        }
        #endregion

        #region Classify检测
        /*
         张量 output: float32[1, 1000] 的结构说明
            1: 这是批次大小 batch size，通常表示模型一次处理的图片数量。在推理阶段，通常会设置为 1，表示处理单张图片。
            1000: 这是模型输出的类别数。每个数字代表对应类别的置信度分数，数值范围通常在 0 到 1 之间。1000 维的输出意味着模型被训练来识别 1000 个不同的类别。
            每个输出值代表模型对于某个类别的预测分数。通常，最高分数对应的类别就是模型对于输入图片的最终分类结果。

            分类输出张量的处理步骤
                类别置信度分数:
                    每个元素表示模型预测图片属于某个类别的置信度。值越大，模型越确定输入图像属于该类别。

                选取最高置信度的类别:
                    通常的做法是找到置信度最高的那个类别作为预测结果。这个过程可以通过找出最大值及其对应的索引来实现。

                类别映射:
                    YOLOv8 分类模型通常有预定义的 1000 个类别映射表。通过索引，可以将预测的索引值转换为相应的类别名称。
         */
        private InferenceResult InferenceClassify(Bitmap image, float confidence = 0.5f)
        {
            try
            {
                long preprocessTime = 0;
                long inferenceTime = 0;
                long postprocessTime = 0;
                Stopwatch time = new Stopwatch();

                time.Restart();
                // 调整图像尺寸以符合ONNX模型的输入要求
                int targetWidth = (int)inputTensor.get_shape()[2];
                int targetHeight = (int)inputTensor.get_shape()[3];


                //Resize图片
                //Resize + 归一化一次完成（灰度走定点面积平均，彩色仍走 GDI+ 高质量插值）
                var tensor = BuildInputTensor(image, targetWidth, targetHeight);

                //输入预处理数据
                inputTensor.set_data<float>(tensor);
                time.Stop();
                preprocessTime = time.ElapsedMilliseconds;

                time.Restart();
                // 推理
                infer_request.infer();
                time.Stop();
                inferenceTime = time.ElapsedMilliseconds;

                time.Restart();
                // 获取输出张量
                var output_tensor = infer_request.get_output_tensor();
                var shape = output_tensor.get_shape();
                var output_length = (int)output_tensor.get_size();
                float[] output_data = output_tensor.get_data<float>(output_length);

                Dictionary<int, string> labelNames = new Dictionary<int, string>();
                if (this.modelInfo != null)
                {
                    labelNames = JsonConvert.DeserializeObject<Dictionary<int, string>>(modelInfo.LabelNames);
                }

                var maxElement = output_data.Select((maxConfidence, index) => new { MaxConfidence = maxConfidence, Index = index }).OrderByDescending(x => x.MaxConfidence).First();
                var selectArrar = output_data.Select((confidences, indexes) => new { Confidences = confidences, Indexes = indexes }).Where(x => x.Confidences >= confidence).ToArray();

                ClassifyRes classifyRes = new ClassifyRes()
                {
                    AllClassifyResultIndex = selectArrar.Select(x => x.Indexes).ToArray(),
                    AllConfidence = selectArrar.Select(x => x.Confidences).ToArray(),
                    MaxClassifyResultIndex = maxElement.Index,
                    MaxClassifyResultLabelName = labelNames.Count >0 ? labelNames[maxElement.Index]:"",
                    MaxConfidence = maxElement.MaxConfidence
                };

                classifyRes.AllClassifyResultLabelName = new string[classifyRes.AllClassifyResultIndex.Count()];
                Parallel.For(0, classifyRes.AllClassifyResultIndex.Count(), i =>
                {
                    classifyRes.AllClassifyResultLabelName[i] = labelNames.Count > 0 ? labelNames[classifyRes.AllClassifyResultIndex[i]]:"";
                });
                time.Stop();
                postprocessTime = time.ElapsedMilliseconds;

                // 临时位图已在 BuildInputTensor 内部释放
                return new InferenceResult()
                {
                    ClassifyRes = classifyRes,
                    ModelType = modelType,
                    ModelInfo = modelInfo,
                    OriginalImage = image,
                    PreprocessTime = preprocessTime,
                    InferenceTime = inferenceTime,
                    PostprocessTime = postprocessTime,
                };
            }
            catch
            {
                return null;
            }

        }
        #endregion

        #region Segment检测
        /*
            1.output0: float32[1, 116, 8400]

                这个张量包含 YOLOv8 的目标检测输出，其每个部分都存储了与目标相关的信息。维度为 [1, 116, 8400]，可以分为以下几个部分：

                1: 代表批次大小 batch size，在推理时通常是 1。
                116: 代表每个预测框的总信息量，具体分解如下：
                    4: 边界框坐标（x, y, 宽度, 高度）。
                    80: 分类置信度（假设有 80 个类别，每个类别都有一个置信度值）。
                    32: 与分割（segmentation）相关的特征向量，后面用于生成分割掩码。
                8400: 代表网格上的预测点数量，即模型在每个网格点上预测了 8400 个可能的检测框。通常这是模型特征图的宽高乘积决定的，比如 80x105，这与 YOLO 网络的结构相关。
                
                总结：
                    output0 包含了每个候选目标的边界框、类别置信度以及用于分割的特征向量。

            2. output1: float32[1, 32, 160, 160]
                这个张量包含 YOLOv8 的分割掩码（segmentation mask）相关信息。维度为 [1, 32, 160, 160]：

                1: 代表批次大小 batch size，在推理时通常是 1。
                32: 代表通道数，也就是分割掩码的特征维度（segmentation features），这些特征向量将用于生成最终的分割掩码。
                160x160: 代表特征图的高和宽（通常为下采样后的尺寸）。这些大小取决于网络结构，将与目标框的特征向量组合生成掩码。

                总结：
                    output1 提供了每个通道的特征图，用于生成目标的掩码，结合 output0 中的分割特征，通过矩阵乘法和 Sigmoid 操作，生成目标的最终分割掩码。

            分割掩码生成的详细过程
                检测输出的分割特征 (output0)：
                    从 output0 中的每个候选框提取最后的 32 维特征，这些特征与 output1 的分割特征图进行结合，用于生成掩码。
                    掩码特征图 (output1)：
                        output1 包含了 32 个通道，每个通道都是 160x160 的分割特征图。这些特征图通过与检测框的 32 维分割特征（从 output0 中提取的最后 32 维）进行矩阵乘法，得到一个新的 160x160 的掩码图。
                
                生成掩码：
                    将 output0 中提取的分割特征与 output1 进行矩阵乘法，生成 N x 160 x 160 的分割掩码。
                    然后通过应用 Sigmoid 函数，将结果转换为 0 到 1 之间的值。
                    最终，将掩码值大于 0.5 的部分标记为 1，得到二值化的分割掩码。

                完整过程
                    目标检测：output0 给出每个检测框的位置信息和分类置信度。
                    分割特征提取：从 output0 中提取最后 32 维分割特征，并与 output1 中的特征图进行矩阵乘法，生成掩码。
                    Sigmoid：对结果应用 Sigmoid，将数值映射到 [0, 1] 区间。
                    二值化掩码：对掩码进行二值化，生成最终的分割图。

                总结
                    output0 主要用于目标检测，包括边界框、类别置信度和分割特征。
                    output1 用于分割掩码生成，提供了用于生成分割掩码的特征图。
         */
        private InferenceResult InferenceSegment(Bitmap image, float confidence = 0.5f, float iou = 0.5f)
        {
            try
            {
                long preprocessTime = 0;
                long inferenceTime = 0;
                long postprocessTime = 0;
                Stopwatch time = new Stopwatch();

                time.Restart();
                // 调整图像尺寸以符合ONNX模型的输入要求
                int targetWidth = (int)inputTensor.get_shape()[2];
                int targetHeight = (int)inputTensor.get_shape()[3];
                int ortImgWidth = image.Width;
                int ortImgHeight = image.Height;

                float ratio = Math.Min((float)targetWidth / ortImgWidth, (float)targetHeight / ortImgHeight);

                //Resize图片
                //Resize + 归一化一次完成（灰度走定点面积平均，彩色仍走 GDI+ 高质量插值）
                var tensor = BuildInputTensor(image, targetWidth, targetHeight);

                //输入预处理数据
                inputTensor.set_data<float>(tensor);
                time.Stop();
                preprocessTime = time.ElapsedMilliseconds;

                time.Restart();
                // 推理
                infer_request.infer();
                time.Stop();
                inferenceTime = time.ElapsedMilliseconds;

                time.Restart();
                // 获取输出张量
                var output_tensor0 = infer_request.get_output_tensor(0);
                var shape0 = output_tensor0.get_shape();
                var output_length0 = (int)output_tensor0.get_size();
                float[] output_data0 = output_tensor0.get_data<float>(output_length0);
                var output_data3D0 = ReshapeTo3D(output_data0, (int)shape0[0], (int)shape0[1], (int)shape0[2]);

                var output_tensor1 = infer_request.get_output_tensor(1);
                Shape maskShape = output_tensor1.get_shape();
                var output_length1 = (int)output_tensor1.get_size();
                float[] output_data1 = output_tensor1.get_data<float>(output_length1);
                var mask_data4D = ReshapeTo4D(output_data1, (int)maskShape[0], (int)maskShape[1], (int)maskShape[2], (int)maskShape[3]);


                //获取标签
                Dictionary<int, string> labelNames = new Dictionary<int, string>();
                if (this.modelInfo != null)
                {
                    labelNames = JsonConvert.DeserializeObject<Dictionary<int, string>>(modelInfo.LabelNames);
                }

                ConcurrentBag<Boxes> boxes = new ConcurrentBag<Boxes>();

                // 计算填充的像素数
                float padX = (targetWidth - ratio * ortImgWidth) / 2;
                float padY = (targetHeight - ratio * ortImgHeight) / 2;
                Parallel.For(0, shape0[1] - 4 - maskShape[1], j =>
                {
                    for (int i = 0; i < shape0[2]; i++)
                    {
                        float score = output_data3D0[0, 4 + j, i];
                        if (score > confidence)
                        {
                            float x = output_data3D0[0, 0, i];
                            float y = output_data3D0[0, 1, i];
                            float w = output_data3D0[0, 2, i];
                            float h = output_data3D0[0, 3, i];
                            float r = 0;

                            // 将边界框信息还原到原图中
                            Boxes box = new Boxes()
                            {
                                Confidence = score,
                                LabelId = (int)j,
                                LabelName = labelNames.Count > 0 ? labelNames[(int)j] : "",
                                Angle = r,
                                X = (x - padX) / ratio,
                                Y = (y - padY) / ratio,
                                Width = w / ratio,
                                Height = h / ratio,
                                BoxIndex = i
                            };

                            boxes.Add(box);

                        }
                    }
                });

                //NMS
                List<Boxes> boxes1 = NonMaxSuppression(boxes.ToList(), iou);

                // 处理分割掩码
                foreach (var item in boxes1)
                {
                    //计算mask权重值
                    var maskWeights = ExtractMaskWeights(output_data3D0, item.BoxIndex, (int)maskShape[1], (int)shape0[1] - (int)maskShape[1]);
                   
                    //将按原图box值转成mask的尺寸并进行权重值计算得到mask(缩小遍历次数，每次只获取box范围内的mask值)
                    float x = (item.X * ratio + padX) / (targetWidth / maskShape[2]);
                    float y = (item.Y * ratio + padY) / (targetWidth / maskShape[2]);
                    float w = item.Width * ratio / (targetWidth / maskShape[2]);
                    float h = item.Height * ratio / (targetWidth / maskShape[2]);
                    int boxX = Math.Max(0, (int)(x - w / 2));
                    int boxY = Math.Max(0, (int)(y - h / 2));
                    int maxX = Math.Min(boxX + (int)w, (int)maskShape[2]);
                    int maxY = Math.Min(boxY + (int)h, (int)maskShape[2]);
                    float[,] mask = ProcessMask(maskShape, mask_data4D, maskWeights, boxX, boxY, maxX, maxY);

                    //将mask缩放至原图尺寸大小
                    mask = ResizeMaskAfterLetterbox(mask, item, image.Width, image.Height);
                    item.Mask = mask;
                }
                time.Stop();
                postprocessTime = time.ElapsedMilliseconds;

                // 临时位图已在 BuildInputTensor 内部释放

                return new InferenceResult()
                {
                    Boxes = boxes1,
                    ModelType = modelType,
                    ModelInfo = modelInfo,
                    OriginalImage = image,
                    PreprocessTime = preprocessTime,
                    InferenceTime = inferenceTime,
                    PostprocessTime = postprocessTime,
                };
            }
            catch
            {
                //image?.Dispose();
                return null;
            }

        }

        /// <summary>
        /// 计算Mask权重值
        /// </summary>
        /// <param name="output"></param>
        /// <param name="boxIndex"></param>
        /// <param name="maskChannelCount"></param>
        /// <param name="maskWeightsOffset"></param>
        /// <returns></returns>
        private static float[] ExtractMaskWeights(float[,,] output, int boxIndex, int maskChannelCount, int maskWeightsOffset)
        {
            var maskWeights = new float[maskChannelCount];

            Parallel.For(0, maskChannelCount, i =>
            {
                maskWeights[i] = output[0, maskWeightsOffset + i, boxIndex];
            });

            return maskWeights;
        }



        /// <summary>
        /// 计算掩码160*160
        /// </summary>
        /// <param name="maskTensor"></param>
        /// <param name="maskWeights"></param>
        /// <returns></returns>
        private float[,] ProcessMask(Shape shape, float[,,,] maskTensor, float[] maskWeights, int X, int Y, int maxX, int maxY)
        {
            int maskSize = (int)shape[2]; // 掩码尺寸160x160
            float[,] mask = new float[maskSize, maskSize];

            Parallel.For(Y, maxY, y =>
            {
                for (int x = X; x < maxX; x++)
                {
                    var value = 0f;
                    // 提取对应类别的掩码
                    for (int z = 0; z < shape[1]; z++)
                    {
                        value += maskTensor[0, z, y, x] * maskWeights[z];
                    }

                    mask[y, x] = Sigmoid(value);
                }
            });

            return mask;
        }

        private static float Sigmoid(float value)
        {
            var k = Math.Exp(value);
            return Convert.ToSingle(k / (1.0f + k));
        }

        /// <summary>
        /// 缩放掩码到任意尺寸
        /// </summary>
        /// <param name="mask"></param>
        /// <param name="box"></param>
        /// <param name="targetWidth"></param>
        /// <param name="targetHeight"></param>
        /// <returns></returns>
        public static float[,] ResizeMaskAfterLetterbox(float[,] mask, Boxes box, int originalWidth, int originalHeight)
        {
            int maskWidth = mask.GetLength(1);  // 通常为 160
            int maskHeight = mask.GetLength(0); // 通常为 160

            // 计算 Letterbox 缩放比例和填充
            float scale = Math.Min((float)maskWidth / (float)originalWidth, (float)maskHeight / (float)originalHeight);
            float newWidth = (float)(originalWidth * scale);
            float newHeight = (float)(originalHeight * scale);

            float padX = (maskWidth - newWidth) / 2f;
            float padY = (maskHeight - newHeight) / 2f;

            // 计算边界框的宽度和高度
            int boxWidth = (int)box.Width;
            int boxHeight = (int)box.Height;

            // 边界框的起始位置 (左上角)
            int boxX = Math.Max(0, (int)(box.X - boxWidth / 2));
            int boxY = Math.Max(0, (int)(box.Y - boxHeight / 2));


            // 确保掩码和边界框在原图中不越界
            int maxX = Math.Min(boxX + boxWidth, originalWidth);
            int maxY = Math.Min(boxY + boxHeight, originalHeight);

            // 创建目标数组
            float[,] resizedMask = new float[originalHeight, originalWidth];

            // 遍历原图的像素
            Parallel.For(boxY, maxY, y =>
            {
                for (int x = boxX; x < maxX; x++)
                {
                    // 将原图中的点映射到缩放后的掩码坐标
                    float srcX = (x * scale) + padX - 0.5f;
                    float srcY = (y * scale) + padY - 0.5f;

                    if (srcX >= 0 && srcX < maskWidth && srcY >= 0 && srcY < maskHeight)
                    {
                        // 获取周围的像素索引
                        int x0 = Math.Max((int)Math.Floor(srcX), 0);
                        int x1 = Math.Min(x0 + 1, maskWidth - 1);
                        int y0 = Math.Max((int)Math.Floor(srcY), 0);
                        int y1 = Math.Min(y0 + 1, maskHeight - 1);

                        // 获取插值权重
                        float wx = srcX - x0;
                        float wy = srcY - y0;

                        // 双线性插值
                        float top = mask[y0, x0] * (1 - wx) + mask[y0, x1] * wx;
                        float bottom = mask[y1, x0] * (1 - wx) + mask[y1, x1] * wx;
                        resizedMask[y, x] = top * (1 - wy) + bottom * wy;
                    }
                    else
                    {
                        // 填充区域外的值
                        resizedMask[y, x] = 0; // 默认背景
                    }
                }
            });

            return resizedMask;
        }


        #endregion

        #region 图片按大小格式化
        /// <summary>
        /// 图片按大小格式化
        /// </summary>
        /// <param name="originalImage"></param>
        /// <param name="targetWidth"></param>
        /// <param name="targetHeight"></param>
        /// <returns></returns>
        private Bitmap ResizeImage(System.Drawing.Image originalImage, int targetWidth, int targetHeight)
        {
            // 原始图片的宽度和高度
            int originalWidth = originalImage.Width;
            int originalHeight = originalImage.Height;

            // 计算缩放比例
            float scale = (float)originalWidth / originalHeight;
            int newW = 0;
            int newH = 0;
            if (scale < 1)
            {
                newH = targetHeight;
                newW = (int)(targetHeight * scale);
            }
            else
            {
                newW = targetWidth;
                newH = (int)(targetWidth / scale);
            }
            int newHeight = (int)(originalHeight * scale);

            // 创建一个新的Bitmap对象，尺寸为目标尺寸
            Bitmap resizedImage = new Bitmap(targetWidth, targetHeight, PixelFormat.Format32bppRgb);

            // 使用Graphics对象来绘制调整大小后的图片
            using (Graphics graphics = Graphics.FromImage(resizedImage))
            {
                graphics.Clear(Color.FromArgb(114, 114, 114));
                // 设置高质量双三次插值模式
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;

                // 绘制原始图片到新的Bitmap对象上，保持原始尺寸
                graphics.DrawImage(originalImage, 0, 0, newW, newH);
            }

            return resizedImage;
        }

        /// <summary>
        /// Letterbox + 归一化一步到位：直接产出 NCHW 的 float 张量。
        ///
        /// 几何与 <see cref="LetterboxResize"/> 完全一致（同样的 ratio / newWidth / newHeight / 整数填充），
        /// 差别只在重采样：灰度图走面积平均（box filter）的定点缩放并直接按 CHW 写入，
        /// 省掉了「8bpp → 32bpp 中间图」「32bpp → 浮点 4 维数组」「4 维数组 → 1 维」三次搬运。
        ///
        /// 彩色/16 位图仍走原来的 GDI+ 高质量插值，只是归一化用快速版本。
        /// </summary>
        /// <param name="padXf">与老实现一致的**浮点**填充量（用于坐标还原，不要拿整数填充量替代）</param>
        private float[] BuildInputTensor(Bitmap image, int targetWidth, int targetHeight,
            out float ratio, out float padXf, out float padYf)
        {
            return BuildInputTensorStatic(image, targetWidth, targetHeight, UseFastPreprocess,
                out ratio, out padXf, out padYf);
        }

        /// <summary>不需要坐标还原参数时的简化重载（detect / classify / segment 用）。</summary>
        private float[] BuildInputTensor(Bitmap image, int targetWidth, int targetHeight)
        {
            float r, x, y;
            return BuildInputTensor(image, targetWidth, targetHeight, out r, out x, out y);
        }

        /// <summary>
        /// <see cref="BuildInputTensor"/> 的静态版：ONNX Runtime 分支（Yolo.cs）也走这一份，
        /// 保证两个后端预处理完全同源，不会出现"换后端结果就变"的问题。
        /// </summary>
        internal static float[] BuildInputTensorStatic(Bitmap image, int targetWidth, int targetHeight,
            bool fast, out float ratio, out float padXf, out float padYf)
        {
            ratio = Math.Min((float)targetWidth / image.Width, (float)targetHeight / image.Height);
            int newWidth = (int)(image.Width * ratio);
            int newHeight = (int)(image.Height * ratio);

            // 坐标还原用的浮点填充量：老代码算的是 (tw - ratio*w)/2，和整数填充最多差半个像素，
            // 这里必须照抄，否则框会整体偏移 0.5px × 放大倍数
            padXf = (targetWidth - ratio * image.Width) / 2f;
            padYf = (targetHeight - ratio * image.Height) / 2f;

            if (fast && image.PixelFormat == PixelFormat.Format8bppIndexed
                && newWidth > 0 && newHeight > 0)
            {
                return GrayLetterboxToTensor(image, targetWidth, targetHeight, newWidth, newHeight,
                    (targetWidth - newWidth) / 2, (targetHeight - newHeight) / 2);
            }

            Bitmap bitmap = null;
            try
            {
                bitmap = Letterbox(image, targetWidth, targetHeight, Color.FromArgb(114, 114, 114));
                return NormalizeImageFast(bitmap);
            }
            finally
            {
                if (bitmap != null) bitmap.Dispose();
            }
        }

        /// <summary>
        /// 8bpp 灰度 → CHW 浮点张量：面积平均缩放到 letterbox 位置，其余区域填 114。
        ///
        /// 为什么不用双线性：5472 → 1280 是 4.27 倍下采样，双线性只取 2×2 个源像素，
        /// 6px 的目标会被直接跳过（混叠）；面积平均把整个采样框平均掉，
        /// 既没有混叠，也保留了小目标的能量（在 1280 上仍能看出灰度差）。
        /// </summary>
        private static unsafe float[] GrayLetterboxToTensor(Bitmap image, int tw, int th,
            int newWidth, int newHeight, int padX, int padY)
        {
            int sw = image.Width;
            int sh = image.Height;
            int plane = tw * th;
            var flat = new float[3 * plane];
            const float inv = 1f / 255f;

            var bd = image.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.ReadOnly,
                PixelFormat.Format8bppIndexed);
            try
            {
                byte* sp = (byte*)bd.Scan0;
                int sStride = bd.Stride;

                fixed (float* fp = flat)
                {
                    // 1. 整幅先铺 letterbox 填充色（114），缩放区再覆盖
                    float padVal = 114f * inv;
                    float* p = fp;
                    for (int i = 0; i < plane; i++) p[i] = padVal;

                    // 2. 目标每一列/行对应的源区间（整数边界 = 精确的面积平均权重）
                    int* colStart = stackalloc int[newWidth + 1];
                    for (int x = 0; x <= newWidth; x++)
                        colStart[x] = (int)((long)x * sw / newWidth);
                    for (int x = 0; x < newWidth; x++)
                        if (colStart[x + 1] <= colStart[x]) colStart[x + 1] = colStart[x] + 1;

                    int* rowStart = stackalloc int[newHeight + 1];
                    for (int y = 0; y <= newHeight; y++)
                        rowStart[y] = (int)((long)y * sh / newHeight);
                    for (int y = 0; y < newHeight; y++)
                        if (rowStart[y + 1] <= rowStart[y]) rowStart[y + 1] = rowStart[y] + 1;

                    // 3. 面积平均
                    for (int dy = 0; dy < newHeight; dy++)
                    {
                        int sy0 = rowStart[dy];
                        int sy1 = rowStart[dy + 1];
                        float* drow = fp + (long)(padY + dy) * tw + padX;

                        for (int dx = 0; dx < newWidth; dx++)
                        {
                            int sx0 = colStart[dx];
                            int sx1 = colStart[dx + 1];
                            int sum = 0;
                            for (int sy = sy0; sy < sy1; sy++)
                            {
                                byte* srow = sp + (long)sy * sStride;
                                for (int sx = sx0; sx < sx1; sx++) sum += srow[sx];
                            }
                            int n = (sy1 - sy0) * (sx1 - sx0);
                            drow[dx] = sum * inv / n;
                        }
                    }

                    // 4. 灰度三通道展开（R=G=B）
                    float* g = fp + plane;
                    float* b = fp + 2 * plane;
                    for (int i = 0; i < plane; i++)
                    {
                        float v = fp[i];
                        g[i] = v;
                        b[i] = v;
                    }
                }
            }
            finally
            {
                image.UnlockBits(bd);
            }

            return flat;
        }

        /// <summary>
        /// 图像居中resize
        /// </summary>
        /// <param name="image"></param>
        /// <param name="targetWidth"></param>
        /// <param name="targetHeight"></param>
        /// <param name="paddingColor"></param>
        /// <returns></returns>
        public Bitmap LetterboxResize(Bitmap image, int targetWidth, int targetHeight, Color paddingColor)
        {
            return Letterbox(image, targetWidth, targetHeight, paddingColor);
        }

        /// <summary>LetterboxResize 的静态版（两个后端共用）。</summary>
        internal static Bitmap Letterbox(Bitmap image, int targetWidth, int targetHeight, Color paddingColor)
        {
            int originalWidth = image.Width;
            int originalHeight = image.Height;

            // 计算缩放比
            float ratio = Math.Min((float)targetWidth / originalWidth, (float)targetHeight / originalHeight);

            // 缩放后的图像尺寸
            int newWidth = (int)(originalWidth * ratio);
            int newHeight = (int)(originalHeight * ratio);

            // 计算需要的填充
            int padX = (targetWidth - newWidth) / 2;
            int padY = (targetHeight - newHeight) / 2;

            // 创建目标图像并设置背景颜色（填充颜色）
            Bitmap result = new Bitmap(targetWidth, targetHeight, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(result))
            {
                // 填充背景
                graphics.Clear(paddingColor);

                // 设置高质量插值模式，保证缩放效果
                graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

                // 将缩放后的图像绘制到居中的位置
                graphics.DrawImage(image, padX, padY, newWidth, newHeight);
            }

            return result;
        }

        /// <summary>
        /// 与 <see cref="NormalizeImage(Bitmap)"/> 取值完全一致（R/G/B 分平面、/255），
        /// 但用指针直接写、无 Span 与边界检查，两个后端共用。
        /// </summary>
        internal static unsafe float[] NormalizeImageFast(Bitmap bitmap)
        {
            int w = bitmap.Width;
            int h = bitmap.Height;
            int pixelCount = w * h;
            var data = new float[3 * pixelCount];
            const float inv = 1f / 255f;

            var pf = bitmap.PixelFormat;
            bool bgr24 = (pf == PixelFormat.Format24bppRgb);
            int bpp = bgr24 ? 3 : 4;

            var bd = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, pf);
            try
            {
                byte* p = (byte*)bd.Scan0;
                int stride = bd.Stride;
                fixed (float* fp = data)
                {
                    float* pr = fp;
                    float* pg = fp + pixelCount;
                    float* pb = fp + 2 * pixelCount;
                    int idx = 0;
                    for (int y = 0; y < h; y++)
                    {
                        byte* row = p + (long)y * stride;
                        int off = 0;
                        for (int x = 0; x < w; x++)
                        {
                            pr[idx] = row[off + 2] * inv;   // R（BGR/BGRA 布局里第 3 个字节）
                            pg[idx] = row[off + 1] * inv;   // G
                            pb[idx] = row[off] * inv;       // B
                            idx++;
                            off += bpp;
                        }
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(bd);
            }

            return data;
        }
        #endregion

        #region 内存操作图片归一化，不安全代码
        /// <summary>
        /// 内存操作图片归一化，不安全代码
        /// </summary>
        /// <param name="bitmap"></param>
        /// <param name="targetWidth"></param>
        /// <param name="targetHeight"></param>
        /// <returns></returns>
        private float[] NormalizeImage(Bitmap bitmap, int targetWidth, int targetHeight)
        {
            // 创建一个多维数组来保存归一化图像数据
            float[,,,] normalizedData = new float[1, 3, targetHeight, targetWidth];

            // 锁定位图数据
            BitmapData bmpData = bitmap.LockBits(
                new Rectangle(0, 0, targetWidth, targetHeight),
                ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);

            try
            {
                unsafe
                {
                    // 获取位图的像素数据指针
                    byte* ptr = (byte*)bmpData.Scan0;

                    // 遍历每个像素
                    for (int y = 0; y < targetHeight; y++)
                    {
                        for (int x = 0; x < targetWidth; x++)
                        {
                            // 计算当前像素的偏移量
                            int offset = (y * bmpData.Stride) + (x * 4);

                            // 将BGRA值读取为归一化值并存入多维数组
                            normalizedData[0, 0, y, x] = ptr[offset + 2] / 255.0f; // Red channel
                            normalizedData[0, 1, y, x] = ptr[offset + 1] / 255.0f; // Green channel
                            normalizedData[0, 2, y, x] = ptr[offset] / 255.0f;     // Blue channel
                        }
                    }
                }
            }
            finally
            {
                // 解锁位图数据
                bitmap.UnlockBits(bmpData);
            }

            return ConvertTo1DArray(normalizedData);
        }

        private float[] ConvertTo1DArray(float[,,,] multiDimArray)
        {
            // 获取多维数组的尺寸
            int dim0 = multiDimArray.GetLength(0); // 通常为1
            int dim1 = multiDimArray.GetLength(1); // 通道数（如3）
            int dim2 = multiDimArray.GetLength(2); // 高度
            int dim3 = multiDimArray.GetLength(3); // 宽度

            // 创建一维数组
            float[] flatArray = new float[dim0 * dim1 * dim2 * dim3];

            // 将多维数组逐元素复制到一维数组
            int index = 0;
            for (int i = 0; i < dim0; i++)
            {
                for (int j = 0; j < dim1; j++)
                {
                    for (int k = 0; k < dim2; k++)
                    {
                        for (int l = 0; l < dim3; l++)
                        {
                            flatArray[index++] = multiDimArray[i, j, k, l];
                        }
                    }
                }
            }

            return flatArray;
        }

        #region 更高效
        public float[] NormalizeImage(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            int pixelCount = width * height;
            var rectangle = new Rectangle(0, 0, width, height);
            float[] normalizedData = new float[3 * pixelCount]; // 3 通道展开为一维数组
            Span<byte> data;

            BitmapData bitmapData;
            if (bitmap.PixelFormat == PixelFormat.Format24bppRgb && width % 4 == 0)
            {
                bitmapData = bitmap.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);

                unsafe
                {
                    data = new Span<byte>((void*)bitmapData.Scan0, bitmapData.Height * bitmapData.Stride);
                }

                ExtractPixelsRgb(normalizedData, data, pixelCount);
            }
            else
            {
                // 强制转换为 32 位 PArgb 格式
                bitmapData = bitmap.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);

                unsafe
                {
                    data = new Span<byte>((void*)bitmapData.Scan0, bitmapData.Height * bitmapData.Stride);
                }

                ExtractPixelsArgb(normalizedData, data, pixelCount);
            }

            bitmap.UnlockBits(bitmapData);

            return normalizedData;
        }

        public void ExtractPixelsArgb(float[] normalizedData, Span<byte> data, int pixelCount)
        {
            int sidx = 0; // 源数据索引
            int didx = 0; // 目标数组索引
            for (int i = 0; i < pixelCount; i++)
            {
                normalizedData[didx] = data[sidx + 2] / 255.0F; // R 通道
                normalizedData[didx + pixelCount] = data[sidx + 1] / 255.0F; // G 通道
                normalizedData[didx + 2 * pixelCount] = data[sidx] / 255.0F; // B 通道
                didx++;
                sidx += 4;
            }
        }

        public void ExtractPixelsRgb(float[] normalizedData, Span<byte> data, int pixelCount)
        {
            int sidx = 0; // 源数据索引
            int didx = 0; // 目标数组索引
            for (int i = 0; i < pixelCount; i++)
            {
                normalizedData[didx] = data[sidx + 2] / 255.0F; // R 通道
                normalizedData[didx + pixelCount] = data[sidx + 1] / 255.0F; // G 通道
                normalizedData[didx + 2 * pixelCount] = data[sidx] / 255.0F; // B 通道
                didx++;
                sidx += 3;
            }
        }

        #endregion

        #endregion

        #region NMS
        private float ComputeIoU(Boxes rect1, Boxes rect2)
        {
            // 这里仅提供非旋转矩形的IoU计算方法
            // 对于旋转矩形，您可能需要使用更复杂的几何算法或库

            float left = Math.Max(rect1.X - rect1.Width / 2, rect2.X - rect2.Width / 2);
            float right = Math.Min(rect1.X + rect1.Width / 2, rect2.X + rect2.Width / 2);
            float top = Math.Max(rect1.Y - rect1.Height / 2, rect2.Y - rect2.Height / 2);
            float bottom = Math.Min(rect1.Y + rect1.Height / 2, rect2.Y + rect2.Height / 2);

            float width = right - left;
            float height = bottom - top;

            if (width <= 0 || height <= 0)
                return 0;

            float intersectionArea = width * height;
            float rect1Area = rect1.Width * rect1.Height;
            float rect2Area = rect2.Width * rect2.Height;

            return intersectionArea / (rect1Area + rect2Area - intersectionArea);
        }

        private List<Boxes> NonMaxSuppression(List<Boxes> rectangles, float iouThreshold)
        {
            List<Boxes> pickedBoxes = new List<Boxes>();

            // 根据置信度对边界框进行排序
            rectangles = rectangles.OrderByDescending(box => box.Confidence).ToList();

            while (rectangles.Count > 0)
            {
                // 选择具有最高置信度的边界框
                Boxes topBox = rectangles[0];
                pickedBoxes.Add(topBox);
                rectangles.RemoveAt(0);

                // 删除与所选框重叠面积大于阈值的其他框
                List<Boxes> overlappingBoxes = new List<Boxes>();
                foreach (Boxes box in rectangles)
                {
                    if (ComputeIoU(topBox, box) > iouThreshold)
                    {
                        overlappingBoxes.Add(box);
                    }
                }
                foreach (Boxes box in overlappingBoxes)
                {
                    rectangles.Remove(box);
                }
            }

            return pickedBoxes;
        }
        #endregion

        #region 一维数组转成多维数组(模拟张量reshape操作)
        private float[,,] ReshapeTo3D(float[] inputArray, int dim1, int dim2, int dim3)
        {
            // 检查输入数组的长度是否与目标形状匹配
            if (inputArray.Length != dim1 * dim2 * dim3)
            {
                throw new ArgumentException("输入数组的长度与目标形状不匹配。");
            }

            // 创建一个目标三维数组
            float[,,] outputArray = new float[dim1, dim2, dim3];

            // 遍历输入数组并将值填充到三维数组中
            int index = 0;
            for (int i = 0; i < dim1; i++)
            {
                for (int j = 0; j < dim2; j++)
                {
                    for (int k = 0; k < dim3; k++)
                    {
                        outputArray[i, j, k] = inputArray[index++];
                    }
                }
            }

            return outputArray;
        }

        private float[,,,] ReshapeTo4D(float[] inputArray, int dim1, int dim2, int dim3, int dim4)
        {
            // 检查输入数组的长度是否与目标形状匹配
            if (inputArray.Length != dim1 * dim2 * dim3 * dim4)
            {
                throw new ArgumentException("输入数组的长度与目标形状不匹配。");
            }

            // 创建一个目标四维数组
            float[,,,] outputArray = new float[dim1, dim2, dim3, dim4];

            // 遍历输入数组并将值填充到四维数组中
            int index = 0;
            for (int i = 0; i < dim1; i++)
            {
                for (int j = 0; j < dim2; j++)
                {
                    for (int k = 0; k < dim3; k++)
                    {
                        for (int l = 0; l < dim4; l++)
                        {
                            outputArray[i, j, k, l] = inputArray[index++];
                        }
                    }
                }
            }

            return outputArray;
        }

        #endregion
    }
}
