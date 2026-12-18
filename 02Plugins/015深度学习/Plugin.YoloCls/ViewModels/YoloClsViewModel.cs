using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using EventMgrLib;
using HalconDotNet;
using Microsoft.Win32;
using Newtonsoft.Json;
using Plugin.YoloCls.Models;
using Plugin.YoloCls.Views;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.ViewModels;
using System.Reflection;
using VM.Start.Views.Dock;
using YoloOnnx;

namespace Plugin.YoloCls.ViewModels
{
    /// <summary>
    /// YOLO 检测模块。
    ///
    /// 原版本名为 YOLO CLS，实际底层库 Yolo_OpenVINO 已经把 detect / obb /
    /// segment / classify 四种任务都实现了，模块里也有一个 else 分支尝试输出
    /// 检测框，但那条路径存在几处致命问题，导致现场只能用分类：
    ///
    /// 1. 异常被静默吞掉：InferenceDetect 内部 catch 后 return null，
    ///    模块只弹「检测失败」，无法知道是模型格式、OpenVINO 还是预处理的问题。
    /// 2. 输出变量只增不减：AddOutputParam 是「有则覆盖、无则新增」，
    ///    OutputMap 里旧的 LabelName3/X3… 永远不会被清掉。
    ///    上一次检测到 5 个目标、这一次只有 2 个时，下游读 X3 会拿到上一张图的数据。
    /// 3. 检测分支不画框：只把带框图赋给 Image（WPF 控件显示），
    ///    流程运行（无 ModuleView）时窗口上看不到任何检测结果。
    /// 4. 输出只有 X1..XN 这种逐项命名，没有总数，也没有数组，下游无法遍历。
    /// 5. X/Y 是框中心但命名像左上角，且不做图像范围裁剪。
    /// 6. Image 位图每次推理都新建、旧的从不 Dispose，7x24 运行会持续涨内存。
    /// 7. 模型路径含中文时 OpenVINO 的 C++ 层直接报
    ///    「onnx: Could not open the file」并乱码，用户完全看不懂。
    ///
    /// 本版本针对以上逐条修复，并把输出改为「数量 + 数组 + 逐项」三层，
    /// 兼容不同下游用法。
    /// </summary>
    [Category("深度学习")]
    [DisplayName("YOLO 检测")]
    [ModuleImageName("YOLO-DETECT")]
    [Serializable]
    public class YoloClsViewModel : ModuleBase
    {
        #region 运行时状态（不参与序列化）

        [NonSerialized] private Yolo_OpenVINO _yolo;

        /// <summary>CPU 不支持 AVX2 时启用的 ONNX Runtime 后端（OpenVINO 2025 强制要求 AVX2）。</summary>
        [NonSerialized] private Yolo _ortYolo;

        /// <summary>已加载模型对应的原始路径。换模型后必须重新加载。</summary>
        [NonSerialized] private string _loadedModelPath;

        /// <summary>
        /// 已加载模型时用的运行尺寸（0 = 跟随元数据）。改了运行尺寸必须重新加载，
        /// 否则仍按旧尺寸推理（输入张量在加载时就定形了）。
        /// </summary>
        [NonSerialized] private int _loadedModelSize = -1;

        /// <summary>临时转存出来的 ASCII 路径模型，退出/换模型时清理。</summary>
        [NonSerialized] private string _tempModelPath;

        [NonSerialized] private Bitmap _image;

        /// <summary>
        /// 最近一次写入输出变量的框列表（已按 SortMode 排好）。
        /// 画结果图时用它，保证图上 #序号 与 X[0]、X1 是同一个框。
        /// </summary>
        [NonSerialized] private List<Boxes> _orderedBoxes;

        /// <summary>「找不到显示窗口」是否已经提示过（避免每帧刷日志）。</summary>
        [NonSerialized] private bool _warnedNoWindow;

        /// <summary>
        /// 上一次执行时按置信度截断后的框（还没按「输出排序」排）。
        /// 改范围/排序时用它重排重画，不必重新推理。
        /// </summary>
        [NonSerialized] private List<Boxes> _candidates;

        /// <summary>
        /// 上一次执行时各输出位对应的 <see cref="_orderedBoxes"/> 下标，-1 表示该位空（范围内没有目标）。
        /// 只在勾选「按坐标范围指定前 3 个输出位」且本次执行走过分组时非 null，用于输出 0 占位。
        /// </summary>
        [NonSerialized] private List<int> _rangeSlotMap;

        /// <summary>
        /// 上一次执行时各输出位是否命中（与 _rangeSlotMap 等长），用于在结果图上把空框标红。
        /// </summary>
        [NonSerialized] private List<bool> _rangeSlotHit;

        /// <summary>与 _orderedBoxes 等长：每个框在输出数组里的下标（画 #序号 用）。</summary>
        [NonSerialized] private int[] _boxOutputIndex;

        /// <summary>不含范围框的结果图底版，改参数时在它上面重画（节省一次推理）。</summary>
        [NonSerialized] private Bitmap _cleanBitmap;

        /// <summary>
        /// 无任何标注的底图副本（32bpp）。改排序优先级/容差时靠它重画结果图 ——
        /// InferenceResult.DrawReg 会把 OriginalImage Dispose 掉，原图用完就没了，
        /// 不备份一份就没法在"没勾范围分组"的情况下重排重画。
        /// </summary>
        [NonSerialized] private Bitmap _baseBitmap;

        /// <summary>上一次推理结果（重画框时复用 ModelInfo / ModelType，不再推理一次）。</summary>
        [NonSerialized] private InferenceResult _lastResult;

        /// <summary>范围参数改动后延迟重画，避免 NumericUpDown 每敲一个数字就整图重画</summary>
        [NonSerialized] private System.Windows.Threading.DispatcherTimer _previewTimer;

        #endregion

        public Yolo_OpenVINO Yolo
        {
            get { return _yolo ?? (_yolo = new Yolo_OpenVINO()); }
        }

        /// <summary>
        /// 是否回退到 ONNX Runtime 推理。
        /// OpenVINO 2025 的 CPU 插件强制要求 AVX2，Pentium Gold G5420 这类老 CPU
        /// 会在加载时抛 PlatformNotSupportedException（现场表现为弹错/闪退）。
        /// 软件自带 ORT 1.20.1 与 onnxruntime.dll，可无缝接管四种任务。
        /// </summary>
        private bool UseOrtBackend
        {
            get { return !Yolo_OpenVINO.CpuSupportsAvx2; }
        }

        /// <summary>当前实际使用的推理后端名（写进界面环境信息，便于现场确认）。</summary>
        public string ActiveBackendName
        {
            get { return UseOrtBackend ? "ONNX Runtime" : "OpenVINO"; }
        }

        #region 执行

        public override bool ExeModule()
        {
            this.Stopwatch.Restart();

            // 上一轮的显示必须清掉：ShowHRoi 对 fors=true 的条目是累加的，
            // 不清就会越画越多（原来的实现就有这个现象）
            // 顺带把上一轮框的 HObject 释放掉：一轮几十个框、7x24 跑，只 Clear 不 Dispose 会一直涨内存
            DisposeAndClearRoi();

            GetDispImage(InputImageLinkText);

            // ---------- 1. 模型 ----------
            if (!EnsureModelLoaded())
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }

            // ---------- 2. 取图 ----------
            Bitmap bitmap = null;
            try
            {
                if (DispImage == null || !DispImage.IsInitialized())
                {
                    Fail("没有输入图像：请检查「输入图像」是否已链接，或上游相机是否取到图。");
                    return false;
                }

                ImageTool.HImageToBitmap(DispImage, out bitmap);
                if (bitmap == null)
                {
                    Fail("图像转换失败：上游图像为空。");
                    return false;
                }
            }
            catch (Exception ex)
            {
                // HImageToBitmap 只支持 1/3 通道，4 通道（带 Alpha）会直接抛
                Fail($"图像转换失败：{ex.Message}（本模块只支持 1 通道灰度或 3 通道彩色）");
                return false;
            }

            // ---------- 3. 推理 ----------
            InferenceResult result;
            try
            {
                if (UseOrtBackend)
                {
                    if (_ortYolo != null) _ortYolo.UseFastPreprocess = UseFastPreprocess;
                    result = _ortYolo.Inference(bitmap, Confidence, IoUThreshold);
                }
                else
                {
                    // 模型可能已在上一轮加载好（属性在加载后才被改动），这里每次同步一次，
                    // 只是赋一个 bool，没有开销
                    Yolo.UseFastPreprocess = UseFastPreprocess;
                    result = Yolo.Inference(bitmap, Confidence, IoUThreshold);
                }
            }
            catch (Exception ex)
            {
                Fail($"推理异常：{ex.GetType().Name}: {ex.Message}");
                return false;
            }

            if (result == null)
            {
                // ORT 分支原来只显示固定提示，真正的异常被 Yolo.Inference 吞掉了。
                // 现在把具体原因带出来，方便现场直接判断模型/环境问题。
                string ortReason = _ortYolo != null ? _ortYolo.LastError : null;
                Fail(UseOrtBackend
                    ? ("ONNX Runtime 推理失败：" + (string.IsNullOrWhiteSpace(ortReason)
                        ? "返回空结果（请确认模型 task 类型与当前模块匹配）"
                        : ortReason))
                    : (Yolo.LastError ?? "推理返回空结果（原因未知）"));
                return false;
            }

            // ---------- 4. 输出 ----------
            try
            {
                // 关键：先清空本模块的历史输出，避免框数变少时残留上一次的值
                ResetOutputs();

                PreprocessingTime = result.PreprocessTime;
                InferenceTime = result.InferenceTime;
                PostProcessingTime = result.PostprocessTime;

                // 绘图耗时原来永远是 0（从来没有赋值过），这里实测一下，
                // 框多的时候这个值可能是整个模块最耗时的一环
                var drawWatch = System.Diagnostics.Stopwatch.StartNew();

                if (result.ModelType == ModelType.classify)
                {
                    WriteClassifyResult(result);
                }
                else
                {
                    WriteDetectResult(result);
                }

                // 带框结果图交给模块窗口显示
                UpdateDisplayImage(result);

                drawWatch.Stop();
                DrawingTime = drawWatch.ElapsedMilliseconds;

                ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }
            catch (Exception ex)
            {
                Fail($"整理输出失败：{ex.Message}");
                return false;
            }
        }

        /// <summary>分类结果：保持原行为，只输出标签与置信度。</summary>
        private void WriteClassifyResult(InferenceResult result)
        {
            var cls = result.ClassifyRes;
            if (cls == null)
            {
                AddOutputParam("LabelName", "string", "");
                AddOutputParam("Confidence", "double", 0d);
                return;
            }

            string labelName = cls.MaxClassifyResultLabelName;
            double confidence = cls.MaxConfidence;

            AddOutputParam("LabelName", "string", labelName);
            AddOutputParam("Confidence", "double", confidence);
            // 分类也给个数量，方便下游统一用「数量>0」判断
            AddOutputParam("数量", "int", string.IsNullOrEmpty(labelName) ? 0 : 1);

            ShowHRoi(new HText("green", $"{labelName}:{confidence:F3}", 10, 10, 24)
            {
                ModuleEncode = ModuleParam.ModuleEncode,
                ModuleName = ModuleParam.ModuleName,
                Remarks = ModuleParam.Remarks,
                roiType = HRoiType.文字显示
            });
            ShowHRoi();
        }

        /// <summary>
        /// 检测结果：数量 + 数组 + 逐项，三层都给。
        ///
        /// - 数组（X/Y/... 为 List&lt;double&gt;）配合框架的「变量[i]」语法可直接遍历，
        ///   适合循环/脚本节点；注意必须是 List，框架内部会强转 (List&lt;T&gt;)。
        /// - 逐项 X1..XN / Angle1..N 保留，兼容习惯按名字取第 N 个框的老配置。
        /// - X/Y 统一为**检测框中心点**（X1/Y1 同样是中心），这是下游做定位/抓取最常用的约定；
        ///   原来的左上角另给 Left/Top（含逐项 Left1/Top1），CX/CY 仍是中心点以保持兼容。
        ///   中心点取 BoxSorter.CenterX/CenterY：OBB 旋转框用四角均值，旋转后仍准确。
        /// </summary>
        private void WriteDetectResult(InferenceResult result)
        {
            var all = result.Boxes ?? new List<Boxes>();

            // 第一步：按置信度降序截断到 MaxBoxes 个。
            // 这一步必须在排序之前——否则低分的误检框会先占掉名额，
            // 再按 XY 排序时反而把真目标挤出去。
            var candidates = all
                .Where(b => b != null && b.Width > 0 && b.Height > 0)
                .OrderByDescending(b => b.Confidence)
                .Take(Math.Max(1, MaxBoxes))
                .ToList();

            // 缓存截断后的框：界面上改范围/排序时不必重新推理就能重排重画
            _candidates = candidates;

            // 第二步：按取料顺序重排。默认仍是置信度序，行为与老配置一致。
            var boxes = SortBoxes(candidates);

            // 第三步：按坐标范围把前几个输出位固定给 P1/P2/P3（规则与模板匹配模块一致）。
            // 画图也按这个顺序，图上 #序号 才能对上 X[0]/X1
            boxes = ApplyRangeOrder(boxes);

            // 输出位序列：前 N 位对应 P1..PN（空位为 -1，输出 0），其余框按基础顺序接在后面
            var outputIndexes = BuildOutputIndexes(boxes.Count, _rangeSlotMap);
            var outBoxes = MapOutputBoxes(boxes, outputIndexes);

            AddOutputParam("数量", "int", boxes.Count);
            // 数组长度含空位占位，按这个数量遍历 X/Y 才不会漏掉尾部的框、也不会被 0 打乱
            AddOutputParam("输出位数量", "int", outBoxes.Count, "按坐标范围分组后的输出位数（含空位）");

            // ---- 数组形式 ----
            // 空位（该范围本帧没有目标）在数组里就是 0，与模板匹配的处理一致
            AddOutputParam("LabelName", "string[]", outBoxes.Select(b => b == null ? "" : (b.LabelName ?? "")).ToList());
            AddOutputParam("LabelId", "int[]", outBoxes.Select(b => b == null ? 0 : b.LabelId).ToList());
            AddOutputParam("Confidence", "double[]", outBoxes.Select(b => b == null ? 0d : (double)b.Confidence).ToList());
            AddOutputParam("X", "double[]", outBoxes.Select(b => b == null ? 0d : CenterX(b)).ToList(), "检测框中心X");
            AddOutputParam("Y", "double[]", outBoxes.Select(b => b == null ? 0d : CenterY(b)).ToList(), "检测框中心Y");
            AddOutputParam("Width", "double[]", outBoxes.Select(b => b == null ? 0d : (double)b.Width).ToList());
            AddOutputParam("Height", "double[]", outBoxes.Select(b => b == null ? 0d : (double)b.Height).ToList());
            // 左上角另存，避免改成中心点后下游做 ROI 时丢失该信息
            AddOutputParam("Left", "double[]", outBoxes.Select(b => b == null ? 0d : (double)Left(b)).ToList(), "检测框左上角X");
            AddOutputParam("Top", "double[]", outBoxes.Select(b => b == null ? 0d : (double)Top(b)).ToList(), "检测框左上角Y");
            // CX/CY 保持中心点，与原定义兼容
            AddOutputParam("CX", "double[]", outBoxes.Select(b => b == null ? 0d : CenterX(b)).ToList(), "检测框中心X");
            AddOutputParam("CY", "double[]", outBoxes.Select(b => b == null ? 0d : CenterY(b)).ToList(), "检测框中心Y");
            AddOutputParam("Angle", "double[]",
                outBoxes.Select(b => b == null ? 0d : (double)(b.Angle * 180 / Math.PI)).ToList(),
                "旋转角(度)。detect 模型恒为 0，OBB 模型才是真角度");

            // ---- 四个角点（OBB 是真角点；detect 退回轴对齐框的四个角）----
            // 有了角点，下游做纠偏/抓取时不必自己按角度算四个点——
            // 角度约定（弧度、以 x 轴为基准、正负方向）太容易搞反。
            // 无论哪种模型都输出，避免换模型后变量突然消失、下游链接断掉。
            for (int k = 1; k <= 4; k++)
            {
                int idx2 = (k - 1) * 2;
                AddOutputParam($"P{k}X", "double[]",
                    outBoxes.Select(b => b == null ? 0d : CornerAt(b, idx2)).ToList(), $"第{k}个角点X");
                AddOutputParam($"P{k}Y", "double[]",
                    outBoxes.Select(b => b == null ? 0d : CornerAt(b, idx2 + 1)).ToList(), $"第{k}个角点Y");
            }

            // ---- 逐项形式（兼容老用法，编号与数组下标一致，空位为 0）----
            for (int i = 0; i < outBoxes.Count; i++)
            {
                var b = outBoxes[i];
                int idx = i + 1;
                AddOutputParam("LabelName" + idx, "string", b == null ? "" : (b.LabelName ?? ""));
                AddOutputParam("Confidence" + idx, "double", b == null ? 0d : (double)b.Confidence);
                AddOutputParam("X" + idx, "double", b == null ? 0d : CenterX(b));
                AddOutputParam("Y" + idx, "double", b == null ? 0d : CenterY(b));
                AddOutputParam("Width" + idx, "double", b == null ? 0d : (double)b.Width);
                AddOutputParam("Height" + idx, "double", b == null ? 0d : (double)b.Height);
                // 左上角另存，避免改成中心点后下游做 ROI 时丢失该信息
                AddOutputParam("Left" + idx, "double", b == null ? 0d : (double)Left(b));
                AddOutputParam("Top" + idx, "double", b == null ? 0d : (double)Top(b));
                // 单个被测物的旋转角，与数组 Angle 同单位（度），方便下游单独指定某个目标
                AddOutputParam("Angle" + idx, "double", b == null ? 0d : (double)(b.Angle * 180 / Math.PI), "旋转角(度)");
            }

            // ---- 画框（Halcon ROI）----
            // 只在「模块窗口真的可用」时才往窗口里画：窗口打开时结果显示在 WPF 结果图里，
            // 再往隐藏的 Halcon 层塞几百个 HObject 纯属浪费。
            //
            // 判据必须包含 mWindowH != null：关掉模块窗口后，框架不会把 ModuleView 置 null，
            // OnClosing 里 IsClosed = true 也被注释掉了，只有 mWindowH 会被 Dispose 成 null。
            // 只判断 ModuleView/IsClosed 的话，一旦打开过模块窗口，主画面就再也不画框了。
            bool needHalconRoi = ModuleView == null || ModuleView.IsClosed || ModuleView.mWindowH == null;

            if (needHalconRoi)
            {
                if (ShowBox)
                {
                    // 字号按当前主画面缩放比折算一次，所有框共用
                    var win = ResolveDisplayWindow();
                    int labelSize = CalcLabelFontSize(win);
                    double labelOffsetY = CalcLabelOffsetY();

                    for (int i = 0; i < boxes.Count; i++)
                    {
                        // 序号用「输出数组下标」而不是列表位置：分组后有空位占位时两者不同，
                        // 图上 #k 必须和 X[k-1] 是同一个框，现场才能拿图核对 PLC 数据
                        DrawBoxRoi(boxes[i], OutIndex(i), labelSize, labelOffsetY);
                    }
                }
                else if (boxes.Count > 0)
                {
                    // 不画框但至少要给一句结论，避免「OK 但画面上什么都没有」的困惑
                    ShowHRoi(new HText("green", $"检测到 {boxes.Count} 个目标", 10, 10, 24)
                    {
                        ModuleEncode = ModuleParam.ModuleEncode,
                        ModuleName = ModuleParam.ModuleName,
                        Remarks = ModuleParam.Remarks,
                        roiType = HRoiType.文字显示
                    });
                }

                RenderRoiToWindow();
            }
        }

        #region 结果排序：按坐标范围指定前几个输出位（与模板匹配模块同一套规则）

        /// <summary>当前是否需要在结果图上叠加范围框</summary>
        private bool NeedRangeOverlay
        {
            get
            {
                if (!_enableRangeGroup || _outputRanges == null) return false;
                return _outputRanges.Any(r => r != null && r.IsEnabled);
            }
        }

        /// <summary>
        /// 按坐标范围重排：P1/P2/P3 范围内基础排序最靠前的框依次占输出第 1/2/3 位，
        /// 其余框保持基础排序接在后面。未勾选或一个范围都没配时原样返回（与老版本一致）。
        /// 同时把 <see cref="_rangeSlotMap"/>（每个输出位命中的框下标，-1 = 空位）准备好。
        /// </summary>
        private List<Boxes> ApplyRangeOrder(List<Boxes> boxes)
        {
            _rangeSlotMap = null;
            _rangeSlotHit = null;
            _orderedBoxes = boxes;
            if (!_enableRangeGroup || boxes == null) return boxes;

            var rangeResult = RangeSlotSorter.SortByRangeHeads(boxes, OutputRanges);
            if (rangeResult.SlotCount <= 0) return boxes;   // 三个框都留空 = 本项不起作用

            _rangeSlotHit = rangeResult.SlotHit;
            // 每个已配置的组固定占一个输出位；先全部记为"空"，框确实进了输出才写上实际下标。
            // 这样某个框里没有目标时，它那一组输出 0，不会让后面的组往前顶。
            _rangeSlotMap = Enumerable.Repeat(-1, rangeResult.SlotCount).ToList();
            for (int i = 0; i < rangeResult.SlotOfItem.Count; i++)
            {
                int slot = rangeResult.SlotOfItem[i];
                if (slot >= 0 && slot < _rangeSlotMap.Count) _rangeSlotMap[slot] = i;
            }

            _orderedBoxes = rangeResult.Items;
            return rangeResult.Items;
        }

        /// <summary>
        /// 输出位序列：先逐位（P1..PN，空位记 -1），再按基础顺序接上其余框。
        /// 返回值元素是 <see cref="_orderedBoxes"/> 的下标，-1 表示该位本帧没有目标（输出 0）。
        /// 具体实现在 RangeSlotSorter 里（脱离界面可单测）。
        /// </summary>
        private List<int> BuildOutputIndexes(int boxCount, List<int> slotMap)
        {
            int[] itemOutputIndex;
            var indexes = RangeSlotSorter.BuildOutputIndexes(slotMap, boxCount, out itemOutputIndex);
            _boxOutputIndex = itemOutputIndex;
            return indexes;
        }

        /// <summary>把输出位序列映射成框列表（空位为 null），数组与逐项输出都基于它。</summary>
        private static List<Boxes> MapOutputBoxes(List<Boxes> boxes, List<int> outputIndexes)
        {
            return RangeSlotSorter.MapOutput(boxes, outputIndexes);
        }

        /// <summary>某个框在输出数组里的下标；拿不到就退回列表位置（不会出现负数）。</summary>
        private int OutIndex(int boxIndex)
        {
            if (_boxOutputIndex == null || boxIndex < 0 || boxIndex >= _boxOutputIndex.Length) return boxIndex;
            return _boxOutputIndex[boxIndex];
        }

        /// <summary>
        /// 在结果图上画 P1/P2/P3 的范围框、位名、命中圆圈和输出序号。
        ///
        /// 必须画在 GDI 图上：本模块的结果图是 WPF Image（Halcon 宿主是隐藏的），
        /// 与模板匹配模块画在 Halcon 窗口里不同，这里用 System.Drawing 直接叠在位图上。
        /// 具体像素运算在 RangeOverlayPainter 里（脱离界面可渲染成 PNG 核对坐标）。
        /// </summary>
        private void DrawRangeOverlay(Bitmap canvas)
        {
            if (!NeedRangeOverlay || canvas == null) return;

            try
            {
                RangeOverlayPainter.Paint(canvas, OutputRanges, _orderedBoxes, _rangeSlotMap, _rangeSlotHit);

                // 不画框时只有范围框和命中圆圈，没有框可挂序号
                if (ShowBox && ShowLabel && !IsConfidenceOnlyOrder && _boxOutputIndex != null)
                {
                    RangeOverlayPainter.PaintOutputIndexes(canvas, _orderedBoxes, _boxOutputIndex, CalcLabelImageFontPx());
                }
            }
            catch (Exception ex)
            {
                // 叠加层只是可视化提示，失败不影响检测结果
                LogDebug("画范围框失败：" + ex.Message);
            }
        }

        #endregion

        #region 结果图预览刷新（改范围/排序后不必重新推理）

        /// <summary>
        /// 复制一张可以画图的位图。
        ///
        /// 坑：灰度图的输入是 <see cref="PixelFormat.Format8bppIndexed"/>（ImageTool.HImageToBitmap 的实现），
        /// 而 <c>Graphics.FromImage</c> 对索引格式的位图直接抛异常，
        /// 叠加层会静默失败、界面上什么框都看不到。所以索引/16 位一律先转 32bpp。
        /// </summary>
        private static Bitmap ToArgbCopy(Bitmap source)
        {
            if (source == null) return null;

            var pf = source.PixelFormat;
            if (pf == PixelFormat.Format32bppArgb || pf == PixelFormat.Format32bppRgb
                || pf == PixelFormat.Format24bppRgb)
            {
                return (Bitmap)source.Clone();
            }

            var copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(copy))
            {
                g.DrawImage(source, 0, 0, source.Width, source.Height);
            }
            return copy;
        }

        /// <summary>
        /// 记住一张"不含范围框"的结果图作为底版，改参数时在它上面重画。
        /// 传 null 表示不再需要（未启用分组或没画框）。
        /// </summary>
        private void RememberCleanImage(Bitmap clean)
        {
            if (ReferenceEquals(_cleanBitmap, clean)) return;
            var old = _cleanBitmap;
            _cleanBitmap = clean;
            if (old != null && !ReferenceEquals(old, clean))
            {
                try { old.Dispose(); } catch { }
            }
        }

        /// <summary>
        /// 备份一份无标注底图，改排序参数时靠它重画。
        /// 必须在 InferenceResult.DrawReg 之前调用 —— 它会把 OriginalImage Dispose 掉。
        ///
        /// **不再转 32bpp**：这一步原来每帧都做一次 ToArgbCopy（20MP 8bpp→32bpp，实测 145ms），
        /// 但底图只在用户改排序/范围参数时才需要重画。这里存原格式的克隆（memcpy 级，~10ms），
        /// 真要用时在 RenderResultBitmap 里转，代价从"每帧一次"变成"每次改参数一次"。
        /// </summary>
        private void RememberBaseImage(Bitmap source)
        {
            if (source == null) return;
            Bitmap copy = null;
            try
            {
                copy = (Bitmap)source.Clone();
            }
            catch (Exception ex)
            {
                LogDebug("备份底图失败：" + ex.Message);
                return;
            }

            var old = _baseBitmap;
            _baseBitmap = copy;
            if (old != null && !ReferenceEquals(old, copy))
            {
                try { old.Dispose(); } catch { }
            }
        }

        /// <summary>
        /// 用上次推理缓存的框重新排序 + 重画，路径只有绘图，几十毫秒级。
        /// 没有任何缓存（还没执行过）时什么也不做。
        ///
        /// **改排序优先级/容差/蛇形都会走到这里**：以前只在勾了「范围分组」时才重画，
        /// 不勾的时候改容差结果图纹丝不动，现场会误判成"容差不生效"。
        /// </summary>
        private void RefreshRangePreview()
        {
            try
            {
                if (_candidates == null || _baseBitmap == null || _lastResult == null) return;
                if (_lastResult.ModelType == ModelType.classify) return;

                var boxes = SortBoxes(_candidates);
                boxes = ApplyRangeOrder(boxes);
                BuildOutputIndexes(boxes.Count, _rangeSlotMap);

                RenderResultBitmap(boxes, NeedRangeOverlay);
            }
            catch (Exception ex)
            {
                LogDebug("刷新结果图失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 按给定顺序把框画到底图副本上并显示。
        /// 执行时（首次出结果）和改排序参数重绘时共用，保证两条路径画出来完全一致。
        /// </summary>
        /// <param name="boxes">已排好序的框</param>
        /// <param name="overlay">是否追加画 P1/P2/P3 范围框</param>
        private void RenderResultBitmap(List<Boxes> boxes, bool overlay)
        {
            if (_baseBitmap == null || _lastResult == null) return;

            _orderedBoxes = boxes;

            // 不画框：直接显示底图（勾了范围分组时再叠范围框）
            if (!ShowBox)
            {
                var plain = ToArgbCopy(_baseBitmap);
                if (!overlay)
                {
                    RememberCleanImage(null);
                    SetDisplayImage(plain);
                    return;
                }
                RememberCleanImage(plain);            // 留干净底版，后面改范围还能重画
                var shown = ToArgbCopy(plain);
                DrawRangeOverlay(shown);
                SetDisplayImage(shown);
                return;
            }

            Color color;
            try
            {
                color = string.IsNullOrEmpty(DrawColor)
                    ? Color.LimeGreen
                    : ColorTranslator.FromHtml(DrawColor);
            }
            catch
            {
                color = Color.LimeGreen;
            }

            // DrawReg 会 Dispose 传入的 OriginalImage，所以每次塞一份新副本进去
            _lastResult.OriginalImage = ToArgbCopy(_baseBitmap);

            bool showIndex = ShowLabel && !IsConfidenceOnlyOrder && !overlay;
            Bitmap drawn;
            try
            {
                drawn = _lastResult.DrawReg(color, ShowLabel, _orderedBoxes, showIndex, GdiColorSelector);
            }
            catch (Exception ex)
            {
                LogDebug("绘制结果图失败：" + ex.Message);
                return;
            }
            if (drawn == null) return;

            // 这张不带范围框的图留作改范围时的底版
            RememberCleanImage(drawn);

            if (!overlay)
            {
                SetDisplayImage(drawn);
                return;
            }

            var canvas = ToArgbCopy(drawn);
            DrawRangeOverlay(canvas);
            SetDisplayImage(canvas);
        }

        /// <summary>请求重画结果图（延迟 150ms 合并连续输入，避免 NumericUpDown 每敲一下都重画整图）。</summary>
        private void RequestPreviewRefresh()
        {
            try
            {
                if (_previewTimer == null)
                {
                    _previewTimer = new System.Windows.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(150)
                    };
                    _previewTimer.Tick += (s, e) =>
                    {
                        _previewTimer.Stop();
                        RefreshRangePreview();
                    };
                }

                _previewTimer.Stop();
                _previewTimer.Start();
            }
            catch
            {
                // 预览刷新只是可视化提示，失败不影响算法
            }
        }

        /// <summary>
        /// 监听 P1/P2/P3 的范围参数：用户一改数值，结果图上的框跟着动。
        /// 窗口每次打开都会重新挂一遍，先退订避免重复。
        /// </summary>
        private void AttachRangeWatchers()
        {
            var ranges = OutputRanges;
            ranges.CollectionChanged -= OnOutputRangesCollectionChanged;
            ranges.CollectionChanged += OnOutputRangesCollectionChanged;

            foreach (var range in ranges)
            {
                range.PropertyChanged -= OnOutputRangePropertyChanged;
                range.PropertyChanged += OnOutputRangePropertyChanged;
            }
        }

        private void OnOutputRangesCollectionChanged(object sender,
            System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            AttachRangeWatchers();
            ResetRangeResult();
            RequestPreviewRefresh();
        }

        private void OnOutputRangePropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(OutputRangeModel.Name)) return;
            ResetRangeResult();
            RequestPreviewRefresh();
        }

        /// <summary>
        /// 范围参数一改，上次执行留下的"命中/空"结论就作废，
        /// 否则框的颜色和"无结果"标注会跟新范围对不上。
        /// </summary>
        private void ResetRangeResult()
        {
            _rangeSlotMap = null;
            _rangeSlotHit = null;
        }

        #endregion

        /// <summary>
        /// 把本模块的 ROI 画到正确的显示窗口。
        ///
        /// 不复用基类的 <c>ShowHRoi()</c>：它只判断 <c>ModuleView == null || IsClosed</c>，
        /// 而关掉模块窗口后这两个条件都不成立、<c>mWindowH</c> 却已经是 null，
        /// 于是它会去画一个空窗口 —— 现象就是「流程跑完，主画面一个框都没有」。
        /// </summary>
        private void RenderRoiToWindow()
        {
            var win = ResolveDisplayWindow();
            if (win == null)
            {
                // 只在第一次失败时记一条日志：每帧都写会把日志刷满，
                // 但完全不提示的话，现场只会看到「跑完没有框」而无从下手。
                if (!_warnedNoWindow)
                {
                    _warnedNoWindow = true;
                    Logger.AddLog(
                        $"[{ModuleParam.ModuleName}] 找不到可用的显示窗口，检测框无法显示。"
                        + $"DispViewID={DispImage?.DispViewID}，请确认运行流程时主画面视图已打开。",
                        eMsgType.Warn);
                }
                return;
            }
            _warnedNoWindow = false;

            var rois = mHRoi.Where(c => c.ModuleName == ModuleParam.ModuleName).ToList();
            foreach (var roi in rois)
            {
                try
                {
                    if (roi.roiType == HRoiType.文字显示)
                    {
                        var text = roi as HText;
                        if (text != null) win.WindowH?.DispText(text);
                    }
                    else if (roi.hobject != null && roi.hobject.IsInitialized())
                    {
                        win.WindowH?.DispHobject(roi.hobject, roi.drawColor, roi.IsFillDisp);
                    }
                }
                catch (Exception ex)
                {
                    // 单个 ROI 画失败不该影响判定，继续画剩下的
                    LogDebug("ROI 绘制失败：" + ex.Message);
                }
            }
        }

        // 窗口解析已上移到 ModuleBase.ResolveDisplayWindow()（框架统一实现）。
        // 这里不再重复定义，避免隐藏基类成员；下方各处调用会自动走基类版本。
        // 注意 ViewDic.GetView(id) 内部是 GetCanvas(id + 1)，id 必须原样传 DispViewID。

        #region 结果排序

        // 排序算法放在 YoloOnnx.BoxSorter 里——它不依赖 WPF/Halcon，可以独立单测。
        // 这里只转发常量：界面绑定和工程文件里存的是这些中文字符串，必须单一来源。
        public const string SortByConfidence = BoxSorter.ByConfidence;
        public const string SortByRowAsc = BoxSorter.ByRowAsc;
        public const string SortByRowDesc = BoxSorter.ByRowDesc;
        public const string SortByRowSerpentine = BoxSorter.ByRowSerpentine;
        public const string SortByColAsc = BoxSorter.ByColAsc;
        public const string SortByXAsc = BoxSorter.ByXAsc;
        public const string SortByYAsc = BoxSorter.ByYAsc;

        /// <summary>下拉框选项（顺序即界面显示顺序）。老配方迁移时用作默认值来源。</summary>
        public static List<string> SortModes => BoxSorter.AllModes;

        /// <summary>给 XAML 绑定用的实例属性（静态属性没法直接绑定）。</summary>
        [JsonIgnore]
        public List<string> SortModeList => SortModes;

        /// <summary>可排序属性（界面下拉框选项）。</summary>
        [JsonIgnore]
        public List<string> SortProperties => YoloSortProps.All.ToList();

        /// <summary>排序方向选项：ASC / DESC。</summary>
        [JsonIgnore]
        public List<string> SortDirections => YoloSortProps.AllModes.ToList();

        /// <summary>
        /// 统一的排序入口：按优先级列表排。所有调用点（执行 / 改参数重绘）都必须走这里，
        /// 否则会出现「图上顺序和输出数组顺序不一致」——现场极难查。
        /// </summary>
        private List<Boxes> SortBoxes(List<Boxes> boxes)
        {
            // 优先级列表为空时 YoloPrioritySorter 会原样返回（设计如此：配置写错不能让检测失败）。
            // 但现场只会看到"顺序像随机的"，完全查不出原因，所以这里留一句日志。
            if (boxes != null && boxes.Count > 1 && (SortModels == null || SortModels.Count == 0))
            {
                LogDebug("结果排序未生效：优先级列表为空，本次按检测原始顺序（置信度降序）输出。");
            }

            LogToleranceHint(boxes);

            return YoloPrioritySorter.Sort(boxes, SortModels, SortSerpentine);
        }

        [NonSerialized] private bool _toleranceHintLogged;

        /// <summary>
        /// 容差填 0 时按 1px 走（与模板匹配一致），排序结果几乎等于"按这个属性精确排序"，
        /// 料盘这种有轻微倾斜的阵列会被拆成一框一档 —— 现场看不出来但顺序就是乱的。
        /// 这里在第一次遇到这种情况时写一条日志，直接给出建议值，省得反复问"容差填多少"。
        /// </summary>
        private void LogToleranceHint(List<Boxes> boxes)
        {
            if (_toleranceHintLogged || boxes == null || boxes.Count <= 1) return;

            var items = SortModels;
            if (items == null || items.Count == 0) return;

            var first = items[0];
            if (first == null || first.Tolerance > 0 || first.AutoTolerance) return;
            if (!YoloSortProps.IsPosition(first.Property)) return;

            bool byWidth = first.Property == YoloSortProps.CenterX || first.Property == YoloSortProps.Left;
            var sizes = boxes
                .Select(b => byWidth ? b.Width : b.Height)
                .Where(v => v > 0)
                .OrderBy(v => v)
                .ToList();
            if (sizes.Count == 0) return;

            double median = sizes[sizes.Count / 2];
            _toleranceHintLogged = true;
            LogDebug($"容差为 0，按 1px 精确比较（与模板匹配一致）：本帧框{(byWidth ? "宽" : "高")}中位数约 {median:0}px，" +
                     $"按行/列分组建议把容差填到 {median * 0.3:0}~{median * 0.6:0}。");
        }

        /// <summary>
        /// 当前排序是不是"纯置信度序"（只有一级、且按置信度）。
        /// 这时框的顺序与位置无关，画 #序号 反而会让人以为排序有规律，所以不画。
        /// </summary>
        private bool IsConfidenceOnlyOrder
        {
            get
            {
                var items = SortModels;
                if (items.Count != 1) return false;
                return string.Equals(items[0].Property, YoloSortProps.Confidence,
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// 输出优先级列表：按顺序逐级比较，上一级判定为"同档"的框交给下一级细分。
        ///
        /// 老配方里只有 <see cref="SortMode"/> 这个下拉字符串，首次访问时在这里
        /// 迁移成等价的优先级列表（见 <see cref="YoloPrioritySorter.FromLegacyMode"/>），
        /// 所以老配方打开后顺序与升级前完全一致，不需要重新配置。
        /// </summary>
        public ObservableCollection<YoloSortItem> SortModels
        {
            get
            {
                if (_sortModels == null)
                {
                    bool serpentine;
                    var migrated = YoloPrioritySorter.FromLegacyMode(_sortMode, _sortTolerance, out serpentine);
                    _sortModels = new ObservableCollection<YoloSortItem>(migrated);
                    _sortSerpentine = serpentine;
                    sortSpecVersion = 2;   // 迁移出来的项已经按新口径处理过，不必再补标
                    AttachSortWatchers(_sortModels);
                    RefreshSortTitles();
                }
                return _sortModels;
            }
            set
            {
                // 反序列化可能塞进来 null（老方案没有这个字段）
                if (value == null)
                {
                    _sortModels = null;
                    RaisePropertyChanged();
                    return;
                }
                if (ReferenceEquals(_sortModels, value)) return;
                _sortModels = value;
                // 反序列化进来的是上一版 DLL 存的数据，容差 0 还是"自动"语义，先补标再用
                RestoreLegacyToleranceSemantics();
                RaisePropertyChanged();
                AttachSortWatchers(_sortModels);
                RefreshSortTitles();
                RequestPreviewRefresh();
            }
        }

        /// <summary>
        /// 蛇形（弓字形）：相邻两行的行内方向相反，下游走位可以少跑空行程。
        /// 优先级列表本身表达不了"交替方向"，所以单独一个开关（老模式「行优先(蛇形)」迁移时会置上）。
        /// </summary>
        public bool SortSerpentine
        {
            get => _sortSerpentine;
            set
            {
                if (_sortSerpentine == value) return;
                _sortSerpentine = value;
                RaisePropertyChanged();
                RequestPreviewRefresh();
            }
        }

        /// <summary>监听优先级列表：增删改任何一项都要重排重画（有缓存时不重新推理）。</summary>
        private void AttachSortWatchers(ObservableCollection<YoloSortItem> items)
        {
            if (items == null) return;
            items.CollectionChanged -= OnSortItemsCollectionChanged;
            items.CollectionChanged += OnSortItemsCollectionChanged;

            foreach (var item in items)
            {
                if (item == null) continue;
                item.PropertyChanged -= OnSortItemPropertyChanged;
                item.PropertyChanged += OnSortItemPropertyChanged;
            }
        }

        private void OnSortItemsCollectionChanged(object sender,
            System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            AttachSortWatchers(_sortModels);
            RefreshSortTitles();
            RequestPreviewRefresh();
        }

        private void OnSortItemPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            // 只关心真正影响排序的三项；序号/摘要文字变了自己不用重排
            if (e.PropertyName == nameof(YoloSortItem.IndexText)) return;
            if (e.PropertyName == nameof(YoloSortItem.DisplayText)) return;
            if (e.PropertyName == nameof(YoloSortItem.ToleranceText)) return;
            RequestPreviewRefresh();
        }

        /// <summary>刷新「优先级 1/2/3…」的序号（界面靠它显示层级，不能靠 items 下标——增删后会错位）。</summary>
        private void RefreshSortTitles()
        {
            if (_sortModels == null) return;
            for (int i = 0; i < _sortModels.Count; i++)
            {
                if (_sortModels[i] == null) continue;
                _sortModels[i].IndexText = "优先级 " + (i + 1);
            }
        }

        #endregion


        // 外接框边界统一用库里的实现，避免「排序用的 Left」和「输出用的 Left」
        // 出现两套口径（OBB 旋转框下这两种算法结果不同）。
        private static double Left(Boxes b) => BoxSorter.Left(b);

        private static double Top(Boxes b) => BoxSorter.Top(b);

        /// <summary>框中心 X：OBB 旋转框取四角均值，detect 退回 b.X。</summary>
        private static double CenterX(Boxes b) => BoxSorter.CenterX(b);

        /// <summary>框中心 Y：OBB 旋转框取四角均值，detect 退回 b.Y。</summary>
        private static double CenterY(Boxes b) => BoxSorter.CenterY(b);

        /// <summary>取第 index 个角点分量；没有角点时退回轴对齐框的近似角点。</summary>
        private static double CornerAt(Boxes b, int index)
        {
            if (b.Corners != null && b.Corners.Length >= 8) return b.Corners[index];
            // detect 模型没有旋转：按 左上→右上→右下→左下 给四个角
            bool isX = index % 2 == 0;
            bool isHigh = index >= 4;
            if (isX) return isHigh ? b.X + b.Width / 2.0 : b.X - b.Width / 2.0;
            return isHigh ? b.Y + b.Height / 2.0 : b.Y - b.Height / 2.0;
        }

        /// <summary>
        /// 用 Halcon 画一个检测框：有角点就画四边形（旋转框），否则画水平矩形。
        ///
        /// 注意 Halcon 是 Row/Column（行=y，列=x），与 GDI 的 (x,y) 顺序相反，
        /// 写反了框会画到 90° 之外的地方。
        /// </summary>
        /// <param name="index">框在输出数组里的下标（0 起）。画到图上是为了能一眼看出排序对不对，
        /// 否则「顺序错了」这件事只能靠盯着变量表比对坐标才发现。</param>
        /// <param name="labelSize">标签字号（set_font 字号，已按窗口缩放折算）</param>
        /// <param name="labelOffsetY">标签文字距框上沿的行偏移（图像像素）</param>
        private void DrawBoxRoi(Boxes b, int index, int labelSize, double labelOffsetY)
        {
            try
            {
                HObject shape;
                double row1, col1;

                if (b.Corners != null && b.Corners.Length >= 8)
                {
                    // OBB：直接按四个角点连成闭合轮廓，不依赖角度约定
                    var rows = new HTuple();
                    var cols = new HTuple();
                    for (int i = 0; i < 4; i++)
                    {
                        cols = cols.TupleConcat(b.Corners[2 * i]);
                        rows = rows.TupleConcat(b.Corners[2 * i + 1]);
                    }
                    // 闭合：把首点再追加一次
                    cols = cols.TupleConcat(b.Corners[0]);
                    rows = rows.TupleConcat(b.Corners[1]);

                    HOperatorSet.GenContourPolygonXld(out shape, rows, cols);

                    row1 = b.Corners[1];
                    col1 = b.Corners[0];
                    for (int i = 0; i < 4; i++)
                    {
                        if (b.Corners[2 * i + 1] < row1) row1 = b.Corners[2 * i + 1];
                        if (b.Corners[2 * i] < col1) col1 = b.Corners[2 * i];
                    }
                }
                else
                {
                    double left = Left(b);
                    double top = Top(b);
                    row1 = top;
                    col1 = left;
                    double row2 = top + b.Height;
                    double col2 = left + b.Width;

                    // GenRectangle1 要求 row1&lt;=row2 且 col1&lt;=col2
                    if (row2 < row1) { var t = row1; row1 = row2; row2 = t; }
                    if (col2 < col1) { var t = col1; col1 = col2; col2 = t; }

                    HOperatorSet.GenRectangle1(out shape, row1, col1, row2, col2);
                }

                // 多标签分色：按类别取色，未启用时取统一色（旧行为）
                string boxColor = HalconColorSelector(b.LabelId);

                // 坑：HRoi 的 7 参构造函数那个 bool 是 **isFillDisp**，不是 fors。
                // 原来写 `new HRoi(..., shape, true)`，本意是「允许多个框共存」，
                // 实际却变成了「实心填充」+ fors 仍是 false，
                // 于是 ShowHRoi 按 (roiType, ModuleName) 找到上一个框直接覆盖 ——
                // 一轮几十个框最后只剩最后一个，主画面上就只看到一个实心绿方块。
                ShowHRoi(new HRoi(
                    ModuleParam.ModuleEncode,
                    ModuleParam.ModuleName,
                    ModuleParam.Remarks,
                    HRoiType.检测结果,
                    boxColor,
                    shape,
                    isFillDisp: false)   // 空心框，跟模块窗口里 GDI+ 画的一致
                {
                    fors = true          // 关键：累加，否则后面的框会覆盖前一个
                });

                if (ShowLabel && labelSize > 0)
                {
                    string seq = SortMode == SortByConfidence ? "" : $"#{index + 1} ";
                    string text = b.Angle != 0
                        ? $"{seq}{b.LabelName ?? b.LabelId.ToString()} {b.Confidence * 100:F1}% {b.AngleDegrees:F0}°"
                        : $"{seq}{b.LabelName ?? b.LabelId.ToString()} {b.Confidence * 100:F1}%";

                    // 坑：HText 的第 3/4 个参数是 (X, Y)，不是 (row, col)。
                    // 框架里 ShowTool.SetMsg 内部按「X 就是列、Y 就是行」去换算显示坐标
                    // （见本仓库 Plugin.DiplayData 的 new HText(color, text, xPos, yPos, ...)）。
                    // 原来这里传 (row1-8, col1)，行列整个颠倒，
                    // 结果 70 个标签全被压到画面左下角、糊成一片斜带，和模块窗口里的位置完全对不上。
                    ShowHRoi(new HText(
                        boxColor,   // 文字与框同色（多标签分色时按类别）
                        text,
                        col1,                                  // X = 列
                        Math.Max(row1 - labelOffsetY, 0),      // Y = 行，抬到框上方
                        labelSize)
                    {
                        ModuleEncode = ModuleParam.ModuleEncode,
                        ModuleName = ModuleParam.ModuleName,
                        Remarks = ModuleParam.Remarks,
                        roiType = HRoiType.文字显示,
                        fors = true
                    });
                }
            }
            catch (Exception ex)
            {
                // 画框失败不该让整个检测判定失败，记日志继续
                LogDebug(ex.Message);
            }
        }

        private void LogDebug(string msg)
        {
            System.Diagnostics.Debug.WriteLine("[YOLO] " + msg);
        }

        #region 主画面标注的坐标/字号换算

        /// <summary>
        /// 清空上一轮的 ROI，并释放它们持有的 HObject。
        ///
        /// 框现在每个都会保留（fors=true，一轮几十个），只 <c>Clear()</c> 不 Dispose
        /// 会让 7x24 运行的进程持续泄漏 Halcon 对象内存。
        /// </summary>
        private void DisposeAndClearRoi()
        {
            foreach (var roi in mHRoi)
            {
                try { roi?.hobject?.Dispose(); } catch { }
            }
            ClearRoiAndText();
        }

        /// <summary>
        /// 标签字号（set_font 的字号）。
        ///
        /// 主画面显示的是「整张相机图缩到窗口里」，字号必须跟着缩放比走：
        /// 固定 16 号字在一张缩到 40% 的图上，70 个标签会比格子本身还大，
        /// 看上去就像「标注位置全乱了」，其实只是字太大糊在一起。
        /// 折算后与模块窗口里 GDI+ 画出来的标签视觉大小一致。
        /// </summary>
        private int CalcLabelFontSize(VMHWindowControl win)
        {
            int imgFont = CalcLabelImageFontPx();
            double zoom = GetWindowZoom(win);
            // SetFont 在 Windows 下内部会 ×1.13677 把字号换算成像素高度，这里先除回去
            int px = (int)Math.Round(imgFont * zoom / 1.13677);

            // 折算后不足 4 像素的字，笔画会连成实心方块：几十个标签叠在一起就是一大片绿，
            // 比不标还难看清。这种情况只画框、不画文字；把图像区拖大或滚轮放大后会自动恢复。
            if (px < MinReadableLabelPx) return 0;

            return Math.Min(px, 24);
        }

        /// <summary>标签还能看清的最小字高（像素）。低于它就不画文字，只留检测框。</summary>
        private const int MinReadableLabelPx = 4;

        /// <summary>标签上沿相对检测框上沿的行偏移（图像像素）—— 一行字的高度，正好抬到框上方。</summary>
        private double CalcLabelOffsetY()
        {
            return CalcLabelImageFontPx();
        }

        /// <summary>
        /// 标签在**图像坐标系**下的字号，口径与 InferenceResult.DrawRects 里 GDI+ 的算法一致：
        /// 长边 / 模型输入尺寸 × 8，夹在 11~24。两边用同一套算法，标签大小才对得上。
        /// </summary>
        private int CalcLabelImageFontPx()
        {
            double maxDim = 0;
            try
            {
                if (DispImage != null && DispImage.IsInitialized())
                {
                    HTuple w, h;
                    HOperatorSet.GetImageSize(DispImage, out w, out h);
                    maxDim = Math.Max(w.D, h.D);
                }
            }
            catch { }

            if (maxDim <= 0) return 16;

            int px = (int)Math.Round(maxDim / ModelInputSize() * 8.0);
            return Math.Max(11, Math.Min(px, 24));
        }

        /// <summary>模型输入边长（ImageSize 形如 "[1280,1280]" 取第一个数），拿不到就按 640。</summary>
        private int ModelInputSize()
        {
            if (!string.IsNullOrEmpty(ImageSize))
            {
                var m = System.Text.RegularExpressions.Regex.Match(ImageSize, @"\d+");
                int v;
                if (m.Success && int.TryParse(m.Value, out v) && v > 0) return v;
            }
            return 640;
        }

        /// <summary>
        /// 「模型信息」里 IMGSZ 下面那行灰字：说清实际运行尺寸从哪来的。
        ///
        /// 这里最容易误解：动态导出的模型，元数据 imgsz 是**导出命令的默认值 640**，
        /// 跟训练用的 1280 无关。不写清楚，现场只会觉得「我明明是 1280 的模型」。
        /// </summary>
        private static string BuildModelSizeNote(string metaImgsz, int runW, bool dynamicInput)
        {
            string meta = string.IsNullOrEmpty(metaImgsz) ? "(无)" : metaImgsz;
            string metaCompact = meta.Replace(" ", "");

            if (runW <= 0)
            {
                return "（ONNX Runtime 后端按模型自带尺寸推理，不支持改运行尺寸）";
            }

            if (dynamicInput)
            {
                if (metaCompact != string.Format("[{0},{1}]", runW, runW))
                {
                    return "动态输入模型：元数据 imgsz=" + meta + " 只是导出时的默认值，不代表训练尺寸；"
                         + "当前实际按 " + runW + " 运行。";
                }
                return "动态输入模型：当前按元数据 " + meta + " 运行。训练时用了更大尺寸（如 1280），"
                     + "把上面「运行尺寸」填成那个值即可，不用重新导出。";
            }

            return "静态输入模型：导入时尺寸已写死为 " + meta + "，运行尺寸设置不生效（要改必须重新导出）。";
        }

        /// <summary>
        /// 把运行尺寸交给推理库。
        ///
        /// 走反射而不是直接赋值：现场经常只换插件 DLL、忘了换 YoloOnnx.dll，
        /// 直接调用会在加载模型时抛 MissingMethodException（界面上就是「加载模型失败」），
        /// 真正的原因却只是库没一起更新。这里降级成一条 Warn，模块照旧能跑。
        /// </summary>
        private void ApplyPreferredInputSize(int size)
        {
            try
            {
                PropertyInfo p = typeof(Yolo_OpenVINO).GetProperty(
                    "PreferredInputSize", BindingFlags.Public | BindingFlags.Instance);
                if (p == null || !p.CanWrite)
                {
                    if (size > 0)
                    {
                        Logger.AddLog("YoloOnnx.dll 是旧版本，没有「运行尺寸」能力；运行尺寸 " + size
                            + " 未生效，仍按模型元数据运行。请把 YoloOnnx.dll 与 Plugin.YoloCls.dll 一起更新。",
                            eMsgType.Warn);
                    }
                    return;
                }
                p.SetValue(Yolo, size, null);
            }
            catch (Exception ex)
            {
                Logger.AddLog("设置运行尺寸失败：" + ex.Message + "（YoloOnnx.dll 可能不是配套版本）", eMsgType.Warn);
            }
        }

        /// <summary>读「是否动态输入」。旧库没有这个属性时按静态处理，不影响推理。</summary>
        private bool ReadDynamicFlag()
        {
            try
            {
                PropertyInfo p = typeof(Yolo_OpenVINO).GetProperty(
                    "IsDynamicInput", BindingFlags.Public | BindingFlags.Instance);
                if (p == null) return false;
                object v = p.GetValue(Yolo, null);
                return v is bool && (bool)v;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 当前显示窗口的缩放比（窗口像素 / 图像像素）。
        ///
        /// Halcon 的文字是画在**窗口坐标系**上的：位置按当前 part 换算，字号却是屏幕像素。
        /// 所以只有知道缩放比，才能让标签在缩小显示的主画面上不糊成一团。
        ///
        /// 坑：必须取「宽比」和「高比」里**小的那个**。图像按比例适配窗口时会留黑边，
        /// 比如 2448×2048 的图放进 340×620 的窗口，实际是按宽度缩到 0.14 倍、上下留大片黑边；
        /// 只看高度会算成 0.30 倍，字号虚高两倍多 —— 这也是「图像区拖得越窄、标签越糊」的根因。
        /// </summary>
        private static double GetWindowZoom(VMHWindowControl win)
        {
            try
            {
                if (win == null || win.hControl == null) return 1.0;

                var hw = win.hControl.HalconWindow;
                HTuple row1, col1, row2, col2, winRow, winCol, winW, winH;
                HOperatorSet.GetPart(hw, out row1, out col1, out row2, out col2);
                HOperatorSet.GetWindowExtents(hw, out winRow, out winCol, out winW, out winH);

                double spanW = col2.D - col1.D + 1;
                double spanH = row2.D - row1.D + 1;
                if (spanW <= 0 || spanH <= 0 || winW.D <= 0 || winH.D <= 0) return 1.0;

                // 取较小者 = 图像真正被压缩/放大的倍数（与 HALCON 的 keep_aspect_ratio 一致）
                return Math.Min(winW.D / spanW, winH.D / spanH);
            }
            catch
            {
                return 1.0;
            }
        }

        #endregion

        /// <summary>
        /// 把带框结果图交给 WPF 显示。
        ///
        /// 坑：InferenceResult.DrawReg 内部会把 OriginalImage **Dispose 掉**再返回新图。
        /// 所以：
        ///   1. 不能拿 result.OriginalImage 当兜底，它已经失效
        ///   2. 旧帧必须释放，否则 7x24 跑下来内存稳定上涨
        /// </summary>
        private void UpdateDisplayImage(InferenceResult result)
        {
            if (result == null) return;

            // 留一份底图和结果对象：之后改排序优先级/容差时用它重排重画，
            // 不必重新推理一次。必须在 DrawReg 之前备份（它会 Dispose OriginalImage）。
            _lastResult = result;
            RememberBaseImage(result.OriginalImage);

            // 分类结果没有框，范围分组对它没有意义
            bool overlay = NeedRangeOverlay && result.ModelType != ModelType.classify;

            // 不画框时直接把原图交出去。
            // 注意：DrawReg 会 Dispose 掉 OriginalImage，所以「不画框」这条分支
            // 必须在不调用 DrawReg 的前提下直接用它。
            if (!ShowBox)
            {
                if (!overlay)
                {
                    RememberCleanImage(null);
                    SetDisplayImage(result.OriginalImage);
                    return;
                }

                // 勾了范围分组：原图留作底版，显示的是叠了范围框的副本，
                // 这样改数值时还能在原图上重画（原图一旦叠上去就回不去了）
                var plain = result.OriginalImage;
                if (plain == null) return;

                var shown = ToArgbCopy(plain);   // 灰度是索引格式，必须先转 32bpp 才能画
                DrawRangeOverlay(shown);
                RememberCleanImage(plain);
                SetDisplayImage(shown);
                return;
            }

            Bitmap drawn = null;
            try
            {
                Color color;
                try
                {
                    color = string.IsNullOrEmpty(DrawColor)
                        ? Color.LimeGreen
                        : ColorTranslator.FromHtml(DrawColor);
                }
                catch
                {
                    color = Color.LimeGreen;   // 用户填了非法颜色名，退回默认
                }

                // 按排好序的框画，并在非置信度序时标出 #序号，
                // 这样操作员看一眼图就能确认「第 1 个框」是不是想先取的那颗。
                // 勾了范围分组时序号改由叠加层画：库里按绘制列表位置编号，遇到空位会错位。
                bool showIndex = ShowLabel && !IsConfidenceOnlyOrder && !overlay;
                // 多标签分色：把按类别取色的委托传给结果图绘制（框与文字同色）
                drawn = result.DrawReg(color, ShowLabel, _orderedBoxes, showIndex, GdiColorSelector);
            }
            catch (Exception ex)
            {
                LogDebug("绘制结果图失败：" + ex.Message);
                drawn = null;
            }

            if (drawn == null)
            {
                // 画图失败就保留上一帧，不要塞一个已 Dispose 的位图给 WPF，
                // 那会让转换器每帧抛一次异常
                return;
            }

            // 这张图不含范围框/序号，留作底版：改范围时直接在上面重画，不必重新推理
            RememberCleanImage(overlay ? drawn : null);

            if (!overlay)
            {
                SetDisplayImage(drawn);
                return;
            }

            var overlayImage = ToArgbCopy(drawn);
            DrawRangeOverlay(overlayImage);
            SetDisplayImage(overlayImage);
        }

        /// <summary>换显示图并释放上一帧，避免 7x24 运行内存持续上涨。</summary>
        private void SetDisplayImage(Bitmap next)
        {
            if (next == null) return;

            var old = _image;
            Image = next;
            if (old != null && !ReferenceEquals(old, next))
            {
                try { old.Dispose(); } catch { }
            }
        }

        /// <summary>清空本模块的历史输出变量，避免上一轮的数据残留。</summary>
        private void ResetOutputs()
        {
            _orderedBoxes = null;
            _candidates = null;
            _rangeSlotMap = null;
            _rangeSlotHit = null;
            _boxOutputIndex = null;
            RememberCleanImage(null);
            // 底图和结果对象也一并释放：不然 5472x3648 的一份 32bpp 副本会一直占着
            var oldBase = _baseBitmap;
            _baseBitmap = null;
            if (oldBase != null) { try { oldBase.Dispose(); } catch { } }
            _lastResult = null;
            try
            {
                var prj = Prj;
                if (prj == null || prj.OutputMap == null) return;
                Dictionary<string, VarModel> dic;
                if (prj.OutputMap.TryGetValue(ModuleParam.ModuleName, out dic) && dic != null)
                {
                    dic.Clear();
                }
            }
            catch (Exception ex)
            {
                LogDebug("清空旧输出失败：" + ex.Message);
            }
        }

        private void Fail(string message)
        {
            MessageView.Ins.MessageBoxShow(message, eMsgType.Error);
            ChangeModuleRunStatus(eRunStatus.NG);
        }

        /// <summary>
        /// 确保模型已按当前 ModelPath 加载。
        /// 原实现只有一个 isLoaded 开关且换模型时不重置，换模型后仍用旧模型推理。
        /// </summary>
        private bool EnsureModelLoaded()
        {
            if (string.IsNullOrWhiteSpace(ModelPath))
            {
                Fail("请先选择模型文件（.onnx）。");
                return false;
            }

            if (Path.GetExtension(ModelPath).ToLowerInvariant() != ".onnx")
            {
                Fail($"模型必须是 .onnx 文件，当前是：{Path.GetExtension(ModelPath)}");
                return false;
            }

            if (!File.Exists(ModelPath))
            {
                Fail($"模型文件不存在：{ModelPath}");
                return false;
            }

            // 同一路径且已加载 → 直接复用
            bool backendReady = UseOrtBackend ? (_ortYolo != null) : Yolo.IsModelLoaded;
            if (_loadedModelPath == ModelPath && _loadedModelSize == ModelRunSize && backendReady)
            {
                return true;
            }

            try
            {
                string loadPath = PrepareModelPath(ModelPath);

                ModelInfo info;
                int runW = 0, runH = 0;
                bool dynamicInput = false;
                if (UseOrtBackend)
                {
                    _ortYolo = new Yolo();
                    _ortYolo.UseFastPreprocess = UseFastPreprocess;
                    info = _ortYolo.LoadOnnxModel(loadPath, false);
                }
                else
                {
                    // 动态模型必须在这里把运行尺寸交给库：输入张量在 LoadOnnxModel 里定形，
                    // 之后再改就晚了（编译好的模型不接受新的输入形状）
                    ApplyPreferredInputSize(ModelRunSize);
                    Yolo.UseFastPreprocess = UseFastPreprocess;
                    info = Yolo.LoadOnnxModel(loadPath);
                    runW = Yolo.InputWidth;
                    runH = Yolo.InputHeight;
                    dynamicInput = ReadDynamicFlag();
                }
                if (info == null || string.IsNullOrEmpty(info.TaskName))
                {
                    Fail("模型缺少 ultralytics 元数据（task/imgsz/names）。\n"
                         + "请用本工具或 ultralytics 的 export 重新导出，"
                         + "不要用第三方转换工具生成的裸 ONNX。");
                    return false;
                }

                ModelType parsed;
                if (!Enum.TryParse(info.TaskName, true, out parsed))
                {
                    Fail($"不支持的模型任务类型：{info.TaskName}（应为 detect / obb / segment / classify）");
                    return false;
                }

                _loadedModelPath = ModelPath;
                _loadedModelSize = ModelRunSize;

                Task = info.TaskName;
                Batch = info.Batch;

                // 显示**实际运行尺寸**，不是元数据。元数据那个 640 是导出默认值，
                // 照它显示会让人以为模型只有 640（这正是本次要解决的问题）。
                ImageSize = runW > 0
                    ? string.Format("[{0}, {1}]", runW, runH)
                    : info.Imgsz;
                ModelMetaInfo = BuildModelSizeNote(info.Imgsz, runW, dynamicInput);

                // 静态模型 + 设了运行尺寸：库已经说明改不了，这里落一条日志，别让人以为生效了
                if (!UseOrtBackend && !string.IsNullOrEmpty(Yolo.LastError))
                {
                    Logger.AddLog("YOLO 运行尺寸未生效：" + Yolo.LastError, eMsgType.Warn);
                }

                var labelMap = Yolo_OpenVINO.ParseLabelNames(info);
                Names = labelMap.OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList();

                if (labelMap.Count == 0)
                {
                    MessageView.Ins.MessageBoxShow(
                        "模型里没有类别名（names 为空），检测框只能显示类别编号。", eMsgType.Warn);
                }
                return true;
            }
            catch (Exception ex)
            {
                // 原生库/CPU 指令集的问题，原因在异常消息里已经写得很具体了，
                // 再叠一段「模型不是 ultralytics 导出的」只会把人带偏。
                string msg = ex.Message ?? "";
                bool environmentProblem = ex is DllNotFoundException
                    || ex is PlatformNotSupportedException
                    || msg.IndexOf("openvino_c", StringComparison.OrdinalIgnoreCase) >= 0
                    || msg.IndexOf("0x8007007E", StringComparison.OrdinalIgnoreCase) >= 0
                    || msg.IndexOf("AVX2", StringComparison.OrdinalIgnoreCase) >= 0
                    || msg.IndexOf("原生库", StringComparison.OrdinalIgnoreCase) >= 0;

                string hints = environmentProblem
                    ? ""
                    : Environment.NewLine + Environment.NewLine
                      + "常见原因：\n"
                      + "  - 模型不是 ultralytics 导出的（缺少元数据）\n"
                      + (UseOrtBackend
                          ? "  - ONNX Runtime 不支持该模型的部分算子（试 --opset 12 重新导出）\n"
                            + "  - onnxruntime.dll 缺失或版本不匹配"
                          : "  - 模型用了动态 batch/尺寸，OpenVINO 需要固定输入\n"
                            + "  - OpenVINO 运行库与该模型 opset 不匹配（试 --opset 12 重新导出）");

                Fail("加载模型失败：" + Environment.NewLine + Describe(ex)
                     + Environment.NewLine + Environment.NewLine
                     + "本机环境：" + Yolo_OpenVINO.DescribeHost()
                     + Environment.NewLine
                     + "诊断日志：" + Yolo_OpenVINO.TraceLogPath
                     + hints);
                return false;
            }
        }

        private static string Describe(Exception ex)
        {
            var sb = new StringBuilder();
            sb.Append(ex.GetType().Name).Append(": ").Append(ex.Message);
            var inner = ex.InnerException;
            int depth = 0;
            while (inner != null && depth++ < 3)
            {
                sb.Append(Environment.NewLine).Append("  → ").Append(inner.Message);
                inner = inner.InnerException;
            }
            return sb.ToString();
        }

        /// <summary>
        /// 处理中文模型路径。
        ///
        /// OpenVINO 的 C++ 层是窄字符路径，遇到中文会直接报
        /// 「onnx: Could not open the file: "D:\workbuddy???\..."」并乱码。
        /// 现场把模型放在中文目录下是常态，所以这里自动转存到临时目录
        /// （纯 ASCII），用哈希做缓存，避免每次启动都复制几十 MB。
        /// </summary>
        private string PrepareModelPath(string path)
        {
            if (IsAscii(path))
            {
                return path;
            }

            try
            {
                var fi = new FileInfo(path);
                string key;
                using (var md5 = MD5.Create())
                {
                    var raw = Encoding.UTF8.GetBytes(
                        fi.FullName + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks);
                    key = BitConverter.ToString(md5.ComputeHash(raw)).Replace("-", "").Substring(0, 16);
                }

                string dir = Path.Combine(Path.GetTempPath(), "YoloClsModelCache");
                Directory.CreateDirectory(dir);
                string target = Path.Combine(dir, key + ".onnx");

                if (!File.Exists(target) || new FileInfo(target).Length != fi.Length)
                {
                    File.Copy(path, target, true);
                }

                _tempModelPath = target;
                return target;
            }
            catch (Exception ex)
            {
                throw new IOException(
                    "模型路径包含中文，自动转存到临时目录失败：" + ex.Message
                    + Environment.NewLine + "请把模型文件放到纯英文路径（如 D:\\models\\best.onnx）。", ex);
            }
        }

        private static bool IsAscii(string s)
        {
            foreach (char c in s)
            {
                if (c > 127) return false;
            }
            return true;
        }

        public override void AddOutputParams()
        {
            base.AddOutputParams();
        }

        /// <summary>
        /// 模块窗口每次打开都会走这里：范围参数一改就重画结果图上的 P1/P2/P3 框。
        /// 窗口会重开，所以每次都重新挂一遍订阅（AttachRangeWatchers 内部先退订）。
        /// </summary>
        public override void Loaded()
        {
            base.Loaded();
            AttachRangeWatchers();
        }

        public override void DeleteModule()
        {
            CleanupTempModel();
            RememberCleanImage(null);
            var oldBase = _baseBitmap;
            _baseBitmap = null;
            if (oldBase != null) { try { oldBase.Dispose(); } catch { } }
            _lastResult = null;
            base.DeleteModule();
        }

        private void CleanupTempModel()
        {
            if (string.IsNullOrEmpty(_tempModelPath)) return;
            try
            {
                if (File.Exists(_tempModelPath)) File.Delete(_tempModelPath);
            }
            catch { }
            _tempModelPath = null;
        }

        #endregion

        #region Properties

        [NonSerialized] private long _preprocessingTime;
        [NonSerialized] private long _inferenceTime;
        [NonSerialized] private long _postProcessingTime;
        [NonSerialized] private long _drawingTime;

        public long PreprocessingTime
        {
            get => _preprocessingTime;
            set { _preprocessingTime = value; RaisePropertyChanged(); }
        }

        public long InferenceTime
        {
            get => _inferenceTime;
            set { _inferenceTime = value; RaisePropertyChanged(); }
        }

        public long PostProcessingTime
        {
            get => _postProcessingTime;
            set { _postProcessingTime = value; RaisePropertyChanged(); }
        }

        public long DrawingTime
        {
            get => _drawingTime;
            set { _drawingTime = value; RaisePropertyChanged(); }
        }

        private string _modelPath;
        [NonSerialized] private string _task;
        [NonSerialized] private string _batch;
        [NonSerialized] private string _imageSize;
        [NonSerialized] private string _modelMetaInfo;
        [NonSerialized] private List<string> _names;

        /// <summary>
        /// 动态尺寸模型的运行边长（0 = 跟随模型元数据）。
        ///
        /// **为什么要有这个**：`export --dynamic` 导出的模型输入是 symbol 维度，
        /// 元数据里的 imgsz 是**导出命令的默认值 640**，跟训练用的 1280 没有关系。
        /// 原来的实现照元数据定形，于是 1280 训练的模型一直被压到 640 跑，
        /// 界面上还显示"加载成功"，只是检测精度悄悄掉了。
        /// 所以这里给一个显式入口：填 1280 就真的按 1280 跑（不用重新导出）。
        /// 只对动态输入的模型有效；静态导出的图输入已写死，日志里会提示没生效。
        /// </summary>
        private int _modelRunSize;

        /// <summary>
        /// 预处理是否走"老路"（GDI+ 高质量双线性）。
        ///
        /// **故意存成"老路"这个反向字段**：方案文件是 BinaryFormatter 按字段序列化的，
        /// 新增字段在老配方里反序列化出来是 default(bool)=false，
        /// 也就是"不用老路"= 默认走快速预处理 —— 正好是新版本想要的默认值。
        /// 如果直接存 UseFastPreprocess，老配方读出来是 false，会莫名其妙退回慢路径。
        /// </summary>
        private bool _useHighQualityPreprocess;

        public string ModelPath
        {
            get => _modelPath;
            set { _modelPath = value; RaisePropertyChanged(); }
        }

        public string Task
        {
            get => _task;
            set { _task = value; RaisePropertyChanged(); }
        }

        public string Batch
        {
            get => _batch;
            set { _batch = value; RaisePropertyChanged(); }
        }

        public string ImageSize
        {
            get => _imageSize;
            set { _imageSize = value; RaisePropertyChanged(); }
        }

        /// <summary>界面上「运行尺寸」输入框（0 = 跟随模型元数据）。</summary>
        public int ModelRunSize
        {
            get => _modelRunSize;
            set
            {
                int next = value < 0 ? 0 : value;
                // 32 的整数倍才好对齐 640/960/1280，但允许手填任意值
                if (_modelRunSize == next) return;
                _modelRunSize = next;
                // 输入张量在加载时就定形，尺寸一变必须重新加载
                _loadedModelPath = null;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(ModelRunSizeText));
            }
        }

        /// <summary>运行尺寸的说明文字（界面灰字）。</summary>
        public string ModelRunSizeText
        {
            get
            {
                if (_modelRunSize <= 0) return "0 = 跟随模型";
                return _modelRunSize + "×" + _modelRunSize;
            }
        }

        /// <summary>模型尺寸的第二行说明：动态/静态、元数据 imgsz 与差异提醒。</summary>
        public string ModelMetaInfo
        {
            get => _modelMetaInfo;
            set { _modelMetaInfo = value; RaisePropertyChanged(); }
        }

        /// <summary>
        /// 快速预处理（默认开）。开 = 灰度图定点面积平均缩放，预处理从 ~240ms 降到 ~20ms；
        /// 关 = 退回 GDI+ 高质量双线性，像素取值与老版本一致。
        /// 两者几何完全相同，只差重采样方式 —— 现场如需与老版本 A/B 对照可关掉。
        /// </summary>
        public bool UseFastPreprocess
        {
            get => !_useHighQualityPreprocess;
            set
            {
                bool slow = !value;
                if (_useHighQualityPreprocess == slow) return;
                _useHighQualityPreprocess = slow;
                RaisePropertyChanged();
                // 注意不要走 Yolo 属性：它会顺带 new 一个实例（OpenVINO Core 初始化很重）
                if (_yolo != null) { try { _yolo.UseFastPreprocess = !slow; } catch { } }
                if (_ortYolo != null) { try { _ortYolo.UseFastPreprocess = !slow; } catch { } }
            }
        }

        public List<string> Names
        {
            get => _names;
            set
            {
                _names = value;
                RaisePropertyChanged();
                // 类别名变了，逐类别颜色配置列表要重建
                RaisePropertyChanged(nameof(LabelColorRows));
            }
        }

        private float _confidence = 0.5f;
        private float _iouThreshold = 0.5f;
        private int _selectedDeviceIndex;
        private int _maxBoxes = 100;
        private bool _showBox = true;
        private bool _showLabel = true;
        private string _drawColor = "green";
        private string _sortMode = SortByRowAsc;
        private double _sortTolerance = 0;

        /// <summary>
        /// 输出优先级列表（界面【结果排序】页）。为空时由老的 <see cref="_sortMode"/> 迁移生成，
        /// 老配方打开后顺序与原来一致。
        /// </summary>
        private ObservableCollection<YoloSortItem> _sortModels;

        /// <summary>蛇形（弓字形）：相邻两行的行内方向相反。老模式「行优先(蛇形)」迁移时会置 true。</summary>
        private bool _sortSerpentine;

        // ===== 多标签分色（框与文字按类别显示不同颜色）=====
        /// <summary>是否启用多标签分色。关闭时所有框/文字统一用 DrawColor。</summary>
        private bool _multiLabelColor;

        /// <summary>
        /// 逐类别颜色覆盖：LabelId -&gt; Halcon 色名。
        /// 参与序列化（方案保存后能记住每个类别选的颜色）；null/空表示全部自动分配。
        /// </summary>
        private Dictionary<int, string> _labelColors = new Dictionary<int, string>();

        /// <summary>运行时缓存：供两条渲染路径共用的取色委托，不参与序列化。</summary>
        [NonSerialized] private Func<int, Color> _gdiColorSelector;
        [NonSerialized] private Func<int, string> _halconColorSelector;
        [NonSerialized] private bool _colorSelectorsDirty = true;

        public float Confidence
        {
            get => _confidence;
            set { _confidence = value; RaisePropertyChanged(); }
        }

        public float IoUThreshold
        {
            get => _iouThreshold;
            set { _iouThreshold = value; RaisePropertyChanged(); }
        }

        public int SelectedDeviceIndex
        {
            get => _selectedDeviceIndex;
            set { _selectedDeviceIndex = value; RaisePropertyChanged(); }
        }

        /// <summary>最多输出多少个框（按置信度降序截断）。防止误检过多拖垮下游。</summary>
        public int MaxBoxes
        {
            get => _maxBoxes;
            set
            {
                _maxBoxes = value < 1 ? 1 : value;
                RaisePropertyChanged();
            }
        }

        /// <summary>是否在画面上画检测框。</summary>
        public bool ShowBox
        {
            get => _showBox;
            set { _showBox = value; RaisePropertyChanged(); }
        }

        /// <summary>是否显示「类别 + 置信度」文字。</summary>
        public bool ShowLabel
        {
            get => _showLabel;
            set { _showLabel = value; RaisePropertyChanged(); }
        }

        /// <summary>
        /// 本机运行环境摘要（OS / 进程位数 / CPU / AVX2）。
        /// 摆到界面上是因为「换台机器就闪退」这类问题，第一眼看的就是 AVX2 是否支持。
        /// </summary>
        [JsonIgnore]
        public string HostInfo => Yolo_OpenVINO.DescribeHost() + " | 推理后端=" + ActiveBackendName;

        /// <summary>框与文字的颜色（Halcon 颜色名，如 green / red / cyan）。未启用多标签分色时生效。</summary>
        public string DrawColor
        {
            get { return _drawColor; }
            set { _drawColor = value; RaisePropertyChanged(); RefreshColorSelectors(); }
        }

        /// <summary>是否启用多标签分色：不同类别的检测框与文字用不同颜色显示。</summary>
        public bool MultiLabelColor
        {
            get { return _multiLabelColor; }
            set
            {
                if (_multiLabelColor == value) return;
                _multiLabelColor = value;
                RaisePropertyChanged();
                RefreshColorSelectors();
            }
        }

        /// <summary>
        /// 逐类别颜色（LabelId -&gt; Halcon 色名）。为空表示全部自动分配；
        /// 界面上每个类别的下拉选择会写进这里，随方案保存。
        /// </summary>
        public Dictionary<int, string> LabelColors
        {
            get { return _labelColors; }
            set
            {
                _labelColors = value ?? new Dictionary<int, string>();
                RaisePropertyChanged();
                RefreshColorSelectors();
                RaisePropertyChanged(nameof(LabelColorRows));
            }
        }

        /// <summary>可选颜色列表（界面下拉绑定）。</summary>
        [JsonIgnore]
        public IReadOnlyList<string> AvailableColors => LabelColorPalette.Colors;

        /// <summary>
        /// 界面逐类别配置用的行数据（类别编号 + 类别名 + 当前色名）。不参与序列化。
        /// 类别名来自已加载模型的 names，未加载模型时按编号占位。
        /// </summary>
        [JsonIgnore]
        public List<LabelColorRow> LabelColorRows
        {
            get
            {
                var rows = new List<LabelColorRow>();
                int count = Names != null && Names.Count > 0 ? Names.Count : LabelColorPalette.Count;
                for (int i = 0; i < count; i++)
                {
                    string name;
                    if (_labelColors != null && _labelColors.TryGetValue(i, out name) && LabelColorPalette.IsKnown(name))
                    {
                        // 用户已指定（含自动占位由 RemoveLabelColor 处理，这里只显示实色）
                    }
                    else
                    {
                        name = LabelColorPalette.GetName(i);
                    }
                    rows.Add(new LabelColorRow
                    {
                        LabelId = i,
                        LabelName = Names != null && i < Names.Count ? Names[i] : ("类别 " + i),
                        ColorName = name,
                        Owner = this
                    });
                }
                return rows;
            }
        }

        /// <summary>供结果图（GDI+）绘制：按类别取色。未启用分色时返回统一色。</summary>
        public Func<int, Color> GdiColorSelector
        {
            get
            {
                EnsureColorSelectors();
                return _gdiColorSelector;
            }
        }

        /// <summary>供主界面 Halcon 绘制：按类别取色。未启用分色时返回统一色名。</summary>
        public Func<int, string> HalconColorSelector
        {
            get
            {
                EnsureColorSelectors();
                return _halconColorSelector;
            }
        }

        /// <summary>为某个类别设置颜色；传 null 或自动色名则移除覆盖，回归自动分配。</summary>
        public void SetLabelColor(int labelId, string colorName)
        {
            if (_labelColors == null) _labelColors = new Dictionary<int, string>();
            if (string.IsNullOrEmpty(colorName) || !LabelColorPalette.IsKnown(colorName))
                _labelColors.Remove(labelId);
            else
                _labelColors[labelId] = colorName;
            RefreshColorSelectors();
            RaisePropertyChanged(nameof(LabelColors));
        }

        private void EnsureColorSelectors()
        {
            if (!_colorSelectorsDirty && _gdiColorSelector != null) return;
            string fallback = string.IsNullOrEmpty(_drawColor) ? "green" : _drawColor;
            var overrides = _labelColors;

            if (_multiLabelColor)
            {
                _halconColorSelector = id => LabelColorPalette.GetColorName(id, overrides);
                _gdiColorSelector = id => LabelColorPalette.ToGdi(_halconColorSelector(id));
            }
            else
            {
                // 保持旧行为：所有框统一用一个颜色；该色名若不在色板里也能原样交给 Halcon
                _halconColorSelector = id => fallback;
                _gdiColorSelector = id =>
                {
                    try { return ColorTranslator.FromHtml(fallback); }
                    catch { return Color.LimeGreen; }
                };
            }
            _colorSelectorsDirty = false;
        }

        private void RefreshColorSelectors()
        {
            _colorSelectorsDirty = true;
        }

        /// <summary>
        /// **老版本的「输出排序」下拉值，界面已换成 <see cref="SortModels"/> 优先级列表。**
        ///
        /// 保留它只为一件事：现场已保存的配方里只有这个字符串，反序列化后
        /// <see cref="SortModels"/> 为空时用它迁移出等价的两级优先级（打开即原顺序）。
        /// 新方案不需要它，改界面上也不会再写这个值。
        /// </summary>
        public string SortMode
        {
            get => _sortMode;
            set
            {
                // 老工程里没有这个字段，或者手改 json 写错了值：一律退回默认排序。
                // 否则下拉框会显示空白，而实际又按原顺序输出，现场很难看出问题。
                string next = value != null && SortModes.Contains(value) ? value : SortByRowAsc;
                if (_sortMode == next) return;
                _sortMode = next;
                RaisePropertyChanged();
                // 改排序也要让结果图跟着重排（有底版时只重画，不重新推理）
                RequestPreviewRefresh();
            }
        }

        /// <summary>
        /// 排序配置口径的版本号：2 = 容差 0 表示 1px 精确比较（与模板匹配一致）。
        ///
        /// 上一版 DLL 存进方案里的优先级列表，容差 0 的含义是"自动"，
        /// 读回来时靠 <see cref="RestoreLegacyToleranceSemantics"/> 一次性补标，
        /// 之后写回新方案就带上 2，用户亲手填的 0 才真正等于精确比较。
        /// 老方案文件里没有这个字段 → 反序列化后是 0 → 触发补标（字段初始化器这时不执行，正好）。
        /// </summary>
        private int sortSpecVersion = 2;

        /// <summary>
        /// 把上一版存的"容差 0 = 自动"补成 <see cref="YoloSortItem.AutoTolerance"/>。
        /// 只跑一次，跑完置版本号；不补的话现场老配方一升级、容差 0 变 1px，
        /// 顺序会整个变掉（表现为"换了新 DLL 排版全乱"）。
        /// </summary>
        private void RestoreLegacyToleranceSemantics()
        {
            if (sortSpecVersion >= 2 || _sortModels == null) return;

            foreach (var item in _sortModels)
            {
                if (item != null && item.Tolerance <= 0) item.AutoTolerance = true;
            }
            sortSpecVersion = 2;
        }

        /// <summary>
        /// **老版本的行列容差，界面已并入优先级列表的每一项（<see cref="YoloSortItem.Tolerance"/>）。**
        ///
        /// 同样只用于老配方迁移：迁移时把它填进两级优先级的容差里，
        /// 现场原来的 0（自动）/ 手工像素值都继续生效。
        /// </summary>
        public double SortTolerance
        {
            get => _sortTolerance;
            set
            {
                double next = value < 0 ? 0 : value;
                if (Math.Abs(_sortTolerance - next) < 1e-9) return;
                _sortTolerance = next;
                RaisePropertyChanged();
                RequestPreviewRefresh();
            }
        }

        private bool _enableRangeGroup;

        /// <summary>
        /// 按坐标范围指定前几个输出位：P1 范围内「输出排序」最靠前的框作为输出第 1 位，
        /// P2、P3 依次占第 2、3 位，其余框按原顺序接在后面。规则与模板匹配模块完全一致。
        /// </summary>
        public bool EnableRangeGroup
        {
            get => _enableRangeGroup;
            set
            {
                if (_enableRangeGroup == value) return;
                _enableRangeGroup = value;
                RaisePropertyChanged();
                ResetRangeResult();
                RequestPreviewRefresh();
            }
        }

        private ObservableCollection<OutputRangeModel> _outputRanges;

        /// <summary>
        /// 输出前 3 组检测框坐标限制规则（图像坐标：X=列、Y=行）
        /// </summary>
        public ObservableCollection<OutputRangeModel> OutputRanges
        {
            get => _outputRanges ?? (_outputRanges = new ObservableCollection<OutputRangeModel>()
            {
                new OutputRangeModel() { Name = "P1" },
                new OutputRangeModel() { Name = "P2" },
                new OutputRangeModel() { Name = "P3" },
            });
            set
            {
                _outputRanges = value;
                RaisePropertyChanged();
                AttachRangeWatchers();
            }
        }

        private string _inputImageLinkText;

        /// <summary>
        /// 输入图像链接文本
        /// </summary>
        public string InputImageLinkText
        {
            get => _inputImageLinkText;
            set
            {
                _inputImageLinkText = value;
                RaisePropertyChanged();
                GetDispImage(InputImageLinkText);
                if (DispImage != null && DispImage.IsInitialized())
                {
                    ShowHRoi();
                }
            }
        }

        public Bitmap Image
        {
            get => _image;
            set { _image = value; RaisePropertyChanged(); }
        }

        #endregion

        #region Commands

        [NonSerialized] private ICommand _addSortItemCommand;

        /// <summary>在优先级列表末尾追加一级（默认：上一定义了 Y 就补 X，否则补 Y）。</summary>
        public ICommand AddSortItemCommand
        {
            get { return _addSortItemCommand ?? (_addSortItemCommand = new CommandBase(param => AddSortItem())); }
        }

        [NonSerialized] private ICommand _removeSortItemCommand;

        /// <summary>删除某一级优先级（参数是该 YoloSortItem）。至少保留一级。</summary>
        public ICommand RemoveSortItemCommand
        {
            get
            {
                return _removeSortItemCommand
                    ?? (_removeSortItemCommand = new CommandBase(param => RemoveSortItem(param as YoloSortItem)));
            }
        }

        private void AddSortItem()
        {
            var items = SortModels;
            // 默认补齐另一个方向：已经有 Y 就补 X，反之补 Y —— 这是现场最常配的两级
            string prop = items.Count > 0 && items[items.Count - 1].Property == YoloSortProps.CenterY
                ? YoloSortProps.CenterX
                : YoloSortProps.CenterY;

            items.Add(new YoloSortItem
            {
                Property = prop,
                SortMode = YoloSortProps.Asc,
                Tolerance = 0,   // 0 = 1px 精确比较（与模板匹配口径一致），按行分组时由现场填接近框高的值
            });
        }

        private void RemoveSortItem(YoloSortItem item)
        {
            if (item == null || _sortModels == null) return;
            // 一级都不留的话排序就退回推理库原始顺序（置信度序），现场会以为是"排序坏了"
            if (_sortModels.Count <= 1) return;
            _sortModels.Remove(item);
        }

        [NonSerialized] private ICommand _loadModelCommand;

        public ICommand LoadModelCommand
        {
            get { return _loadModelCommand ?? (_loadModelCommand = new CommandBase(param => LoadModel())); }
        }

        [NonSerialized] private ICommand _detectCommand;

        public ICommand DetectCommand
        {
            get { return _detectCommand ?? (_detectCommand = new CommandBase(param => ExeModule())); }
        }

        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "InputImageLink":
                    InputImageLinkText = obj.LinkName;
                    break;
                default:
                    break;
            }
        }

        [NonSerialized] private CommandBase _LinkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_LinkCommand == null)
                {
                    EventMgr.Ins.GetEvent<VarChangedEvent>()
                        .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                    _LinkCommand = new CommandBase((obj) =>
                    {
                        eLinkCommand linkCommand = (eLinkCommand)obj;
                        switch (linkCommand)
                        {
                            case eLinkCommand.InputImageLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},InputImageLink");
                                break;
                            default:
                                break;
                        }
                    });
                }

                return _LinkCommand;
            }
        }

        private void LoadModel()
        {
            try
            {
                OpenFileDialog dlg = new OpenFileDialog
                {
                    Filter = "onnx模型|*.onnx|所有文件|*.*"
                };
                if (dlg.ShowDialog() != true) return;

                ModelPath = dlg.FileName;

                // 换模型必须让下次执行重新加载（原实现不会，仍用旧模型推理）
                _loadedModelPath = null;

                if (!EnsureModelLoaded())
                {
                    return;
                }

                MessageView.Ins.MessageBoxShow(
                    $"模型加载成功：{Task} / imgsz={ImageSize} / 类别 {Names?.Count ?? 0} 个"
                    + Environment.NewLine + ModelMetaInfo, eMsgType.Success);
            }
            catch (Exception ex)
            {
                MessageView.Ins.MessageBoxShow("加载模型失败" + Environment.NewLine + Describe(ex), eMsgType.Error);
            }
        }

        public CommandBase ConfirmCommand => new CommandBase((obj) =>
        {
            if (ModuleView is YoloClsView view)
            {
                view.Close();
            }
        });

        [NonSerialized] private CommandBase _executeCommand;

        public CommandBase ExecuteCommand
        {
            get { return _executeCommand ?? (_executeCommand = new CommandBase((obj) => { ExeModule(); })); }
        }

        #endregion
    }

    /// <summary>
    /// 逐类别颜色配置的一行（供界面 ItemsControl 绑定）。
    /// 修改 ColorName 时回写到所属 ViewModel 的 LabelColors，随方案保存。
    /// </summary>
    public class LabelColorRow : VM.Start.Common.Helper.NotifyPropertyBase
    {
        public int LabelId { get; set; }
        public string LabelName { get; set; }

        [NonSerialized]
        private YoloClsViewModel _owner;
        public YoloClsViewModel Owner
        {
            get { return _owner; }
            set { _owner = value; }
        }

        private string _colorName;
        public string ColorName
        {
            get { return _colorName; }
            set
            {
                if (_colorName == value) return;
                _colorName = value;
                RaisePropertyChanged();
                _owner?.SetLabelColor(LabelId, value);
            }
        }
    }

    public enum eLinkCommand
    {
        InputImageLink
    }

    public class BitmapToImageSourceConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is Bitmap bitmap)) return null;
            try
            {
                using (var memory = new MemoryStream())
                {
                    bitmap.Save(memory, ImageFormat.Png);
                    memory.Position = 0;

                    var bitmapImage = new BitmapImage();
                    bitmapImage.BeginInit();
                    bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                    bitmapImage.StreamSource = memory;
                    bitmapImage.EndInit();

                    return bitmapImage;
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}