using HalconDotNet;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Halcon.Model;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Models;
using VM.Start.Services;
using VM.Start.Views.Dock;

namespace VM.Start.Core
{
    [Serializable]
    public abstract class ModuleBase : NotifyPropertyBase, ICloneable
    {
        #region Prop

        public Guid ModuleGuid = Guid.NewGuid();

        [NonSerialized] public bool ClosedView = false;

        [NonSerialized] private RImage _DispImage;

        public RImage DispImage
        {
            get => _DispImage;
            set
            {
                RImage old = _DispImage;
                _DispImage = value;
                // 先赋值再释放旧图：这样下面的引用检查不会把本模块自己算作持有者。
                // 通过 Project 做全局引用检查，只有无人再用旧图时才真正 Dispose，
                // 避免误伤被输出变量或其它模块 DispImage 共享引用的图像。
                if (old != null && !ReferenceEquals(old, value))
                {
                    try
                    {
                        Project p = _Prj;
                        if (p != null)
                        {
                            p.SafeDisposeModuleImage(old);
                        }
                        else
                        {
                            SolutionResourceCleaner.TryDispose(old);
                        }
                    }
                    catch
                    {
                        // 构造/反序列化期 Prj 未就绪时忽略，不影响赋值
                    }
                }
            }
        }

        /// <summary>显示的ROI</summary>
        public List<HRoi> mHRoi = new List<HRoi>();

        /// <summary>取消等待流程 </summary>
        [NonSerialized] public bool CancelWait = false;

        [NonSerialized] private bool _NotWaitMotionFinish = false;

        /// <summary>不等待运动完成</summary>
        [Browsable(false)]
        public bool NotWaitMotionFinish
        {
            get => _NotWaitMotionFinish;
            set => Set(ref _NotWaitMotionFinish, value);
        }

        /// <summary>
        /// 模板坐标
        /// </summary>
        public Coord_Info ModeCoord = new Coord_Info();

        /// <summary>
        /// 匹配坐标
        /// </summary>
        [NonSerialized] public Coord_Info MathCoord = new Coord_Info();

        /// <summary>
        /// 匹配坐标集合
        /// </summary>
        public List<Coord_Info> MathCoordList = new List<Coord_Info>();


        //2D仿射矩阵
        [NonSerialized] public HTuple HomMat2D = new HTuple();

        //2D仿射矩阵反转
        [NonSerialized] public HTuple HomMat2D_Inverse = new HTuple();
        private ModuleParam _ModuleParam;

        /// <summary>
        /// 模块参数
        /// </summary>
        public ModuleParam ModuleParam
        {
            get => _ModuleParam ?? (_ModuleParam = new ModuleParam());
            set => _ModuleParam = value;
        }

        [field: NonSerialized()] public ModuleViewBase ModuleView { get; set; }

        [NonSerialized] private Stopwatch _Stopwatch;

        /// <summary>
        /// 模块计时器 —— 每个模块必须独立，绝不能共享。
        ///
        /// 历史坑：这里原来标了 [ShallowCopy]，Clone() 时直接复制引用（见下方 Clone 实现），
        /// 于是「复制流程」「粘贴模块」出来的所有模块共用同一个 Stopwatch 实例：
        /// A 模块 Restart 会把别人的计时清零，A 模块 Stop 时又可能把自己累计很久的值
        /// 写进自己的 ElapsedTime —— 界面上的耗时互相串味。
        /// 12-11 现场的直接证据：4 个采集图像模块同时报出完全相同的 70367ms，
        /// 主机配方节点显示 35342523ms（约 9.8 小时，根本不是单次耗时）。
        ///
        /// 摘掉 [ShallowCopy] 后 Clone 走 DeepCopy，_Stopwatch 因 [NonSerialized]
        /// 在拷贝里为 null，由下面的 getter 各自新建，从此互不影响。
        /// </summary>
        public Stopwatch Stopwatch
        {
            get => _Stopwatch ?? (_Stopwatch = new Stopwatch());
            set => _Stopwatch = value;
        }

        [NonSerialized] private Project _Prj;

        [ShallowCopy]
        public Project Prj
        {
            get => _Prj ?? (_Prj = Solution.Ins.GetProjectById(ModuleParam.ProjectID));
            set => _Prj = value;
        }

        private int _TimeOut = 5000;

        /// <summary>
        /// 超时时间ms
        /// </summary>
        public int TimeOut
        {
            get => _TimeOut;
            set => Set(ref _TimeOut, value);
        }

        private bool _IsFillDisp = true;

        /// <summary>
        /// 是否填充显示区域
        /// </summary>
        public bool IsFillDisp
        {
            get => _IsFillDisp;
            set => Set(ref _IsFillDisp, value);
        }

        public List<string> CanvasList { get; set; } =
            new List<string>()
            {
                "图像窗口1",
                "图像窗口2",
                "图像窗口3",
                "图像窗口4",
                "图像窗口5",
                "图像窗口6",
                "图像窗口7",
                "图像窗口8",
                "图像窗口9",
            };

        private int _DispViewID = 0;

        /// <summary>
        /// 窗口ID
        /// </summary>
        public int DispViewID
        {
            get => _DispViewID;
            set
            {
                Set(
                    ref _DispViewID,
                    value,
                    () =>
                    {
                        if (DispImage != null)
                        {
                            DispImage.DispViewID = _DispViewID;
                        }
                    }
                );
            }
        }

        private string _TimeText;

        /// <summary>
        /// 时间片段模块文本
        /// </summary>
        public string TimeText
        {
            get => _TimeText;
            set => Set(ref _TimeText, value);
        }

        private DateTime _DateTime;

        /// <summary>
        /// 时间片段模块时间
        /// </summary>
        public DateTime DateTime
        {
            get => _DateTime;
            set => _DateTime = value;
        }

        #endregion

        #region Method

        /// <summary>
        /// 执行模块
        /// </summary>
        /// <returns></returns>
        public abstract bool ExeModule();

        /// <summary>
        /// 加载视图
        /// </summary>
        public virtual void Loaded()
        {
            if (ModuleView != null)
            {
                ModuleView.IsClosed = false;
            }
        }

        public virtual void CloseView()
        {
            if (ModuleView != null)
            {
                ModuleView.Close();
            }
        }

        public virtual void GetHomMat2D()
        {
            int index = Prj.ModuleList.IndexOf(this);
            int value = 0;

            for (int i = index - 1; i >= 0; i--)
            {
                var moduleName = Prj.ModuleList[i].ModuleParam.ModuleName;

                if (moduleName.StartsWith("坐标补正结束"))
                {
                    value++;
                }
                else if (moduleName.StartsWith("坐标补正开始"))
                {
                    value--;
                    if (value >= 0) continue;
                    HomMat2D = Prj.ModuleList[i].HomMat2D;
                    HomMat2D_Inverse = Prj.ModuleList[i].HomMat2D_Inverse;
                    return;
                }
            }
        }

        /// <summary>
        /// 添加模块输出参数
        /// </summary>
        /// <returns></returns>
        public virtual void AddOutputParams()
        {
            AddOutputParam("状态", "bool", ModuleParam.Status == eRunStatus.OK ? true : false);
            AddOutputParam("时间", "int", ModuleParam.ElapsedTime);
        }

        public virtual void SetDefaultLink()
        {
        }

        public virtual void CompileScript()
        {
        }

        public object GetLinkValue(string var)
        {
            if (string.IsNullOrEmpty(var))
                return null;

            if (!var.StartsWith("&")) return var;
            var arr = var.Split('.');
            if (arr.Length == 3)
            {
                return CommonMethods.GetObject(var);
            }
            return var.Contains("[") ? HandleArrayAccess(var) : Prj.GetParamByName(var)?.Value;
        }

        // Token: 0x06000DF6 RID: 3574 RVA: 0x00039724 File Offset: 0x00037924
        public object GetLinkValue(LinkVarModel var)
        {
            return GetLinkValue(var.Text);
        }

        private object HandleArrayAccess(string var)
        {
            var parts = var.Split('[');
            var indexPart = parts[1].Split(']')[0];
            var param = parts[0];

            // Special handling for "i" index
            if (indexPart == "i")
            {
                indexPart = GetSpecialIndex();
            }

            var varModel = Prj.GetParamByName(param);
            if (varModel == null) return null;
            var dataType = Prj.GetParamByName(param).DataType;
            return ParseValue(dataType, param, indexPart);


        }

        private string GetSpecialIndex()
        {
            int currentIndex = this.Prj.ModuleList.IndexOf(this);
            for (int i = currentIndex - 1; i >= 0; i--)
            {
                if (!this.Prj.ModuleList[i].ModuleParam.ModuleName.StartsWith("循环开始")) continue;
                var index = this.Prj.ModuleList[i].ModuleParam.pIndex.ToString();
                return index == "-1" ? "0" : index;
            }

            return "0";
        }

        private object ParseValue(string dataType, string param, string indexPart)
        {
            if (dataType is null)
            {
                return null;
            }

            switch (dataType)
            {
                case "int":
                    return Convert.ToInt32(Prj.GetParamByName(param).Value);
                case "bool":
                    return this.Prj.GetParamByName(param).Value;
                case "int[]":
                    return GetValueFromList(param, indexPart, Convert.ToInt32, (list, index) => list[index]);
                case "bool[]":
                    return GetValueFromList(param, indexPart, Convert.ToBoolean, (list, index) => list[index]);
                case "string":
                    return Prj.GetParamByName(param).Value.ToString();
                case "double":
                    return Convert.ToDouble(this.Prj.GetParamByName(param).Value);
                case "string[]":
                    return GetValueFromList(param, indexPart, s => s, (list, index) => list[index]);
                case "double[]":
                    return GetValueFromList(param, indexPart, Convert.ToDouble, (list, index) => list[index]);
                default:
                    return null;
            }
        }

        private T GetValueFromList<T>(string param, string indexPart, Func<object, T> converter,
            Func<List<T>, int, T> selector)
        {
            var list = (List<T>)GetLinkValue(param);
            var index = Convert.ToInt32(indexPart);

            if (index + 1 > list.Count)
            {
                return default(T);
            }

            return selector(list, index);
        }


        private object HandleArrayAccess(LinkVarModel var)
        {
            var parts = var.Text.Split('[');
            var indexPart = parts[1].Split(']')[0];
            var paramName = parts[0];

            // Special handling for "i" index
            if (indexPart == "i")
            {
                indexPart = GetSpecialIndex();
            }

            var dataType = this.Prj.GetParamByName(paramName).DataType;
            return ParseValue(dataType, paramName, indexPart);
        }

        public void GetDispImage(string imageLinkText, bool isDispImageAtView = false)
        {
            if (imageLinkText == null)
                return;
            object image =GetLinkValue(imageLinkText);
            if (image == null)
                return;
            if (image is RImage rImage)
            {
                DispImage = rImage;
            }
            else if (image is HImage hImage)
            {
                // 链接到裸 HImage 时必须复制像素：new RImage(HImage) 会与上游共享图像内存，
                // 上游下一帧覆盖缓冲区后，本模块保存的模板图/裁切图会跟着变成后来的照片。
                DispImage = new RImage(hImage.CopyImage());
            }

            if (DispImage == null || !DispImage.IsInitialized()) return;
            if (
                ModuleView?.mWindowH != null
                && ModuleView.IsClosed == false
            )
            {
                ModuleView.mWindowH.HobjectToHimage(DispImage);
            }

            if (isDispImageAtView)
            {
                DispImage.DispViewID = DispViewID;
            }
            else
            {
                DispViewID = DispImage.DispViewID;
            }
        }

        /// <summary>
        /// 输出变量
        /// </summary>
        protected void AddOutputParam(string varName, string varType, object obj, string note = "")
        {
            this.Prj.AddOutputParam(this.ModuleParam, varName, varType, obj, note);
        }

        protected void ChangeModuleRunStatus(eRunStatus runStatus)
        {
            ModuleParam.Status = runStatus;
            Stopwatch.Stop();
            ModuleParam.ElapsedTime = Stopwatch.ElapsedMilliseconds;
            if (runStatus == eRunStatus.OK)
            {
                if (!ModuleParam.ModuleName.Contains("PLC读取") &&
                    !ModuleParam.ModuleName.Contains("如果") &&
                    !ModuleParam.ModuleName.Contains("否则") &&
                    !ModuleParam.ModuleName.Contains("结束"))
                {
                    Logger.AddLog(
                        $"流程[{Solution.Ins.GetProjectById(ModuleParam.ProjectID).ProjectInfo.ProcessName}]执行[{ModuleParam.ModuleName}]模块成功，耗时{ModuleParam.ElapsedTime}ms."
                    );
                }
            }
            else
            {
                if (DispImage == null || !DispImage.IsInitialized())
                {
                    DispImage = new RImage();
                    DispImage.ReadImage($"{FilePaths.ConfigFilePath}Background.bmp");
                }

                if (!ModuleParam.ModuleName.Contains("PLC读取") &&
                    !ModuleParam.ModuleName.Contains("如果") &&
                    !ModuleParam.ModuleName.Contains("否则") &&
                    !ModuleParam.ModuleName.Contains("结束"))
                {
                    Logger.AddLog(
                        $"流程[{Solution.Ins.GetProjectById(ModuleParam.ProjectID)?.ProjectInfo?.ProcessName}]执行[{ModuleParam.ModuleName}]模块失败，耗时{ModuleParam.ElapsedTime}ms.",
                        eMsgType.Warn
                    );
                }
            }

            AddOutputParams();
        }
        /// <summary>
        /// 解析图像 / ROI 应该显示到哪个窗口：只有模块窗口仍打开且 mWindowH 有效时才画到模块窗口，
        /// 否则一律回落到主界面【视觉图像】对应的视图。
        /// 历史坑：模块窗口关闭时未复位 IsClosed，且 mWindowH 已被 Dispose 成 null，
        /// 只判断 ModuleView / IsClosed 会拿到 null 窗口 —— 现象就是「点开过模块后，主画面再也不刷新」。
        /// </summary>
        protected VMHWindowControl ResolveDisplayWindow()
        {
            if (ModuleView != null && !ModuleView.IsClosed && ModuleView.mWindowH != null)
            {
                return ModuleView.mWindowH;
            }
            if (DispImage != null && DispImage.IsInitialized())
            {
                return ViewDic.GetView(DispImage.DispViewID);
            }
            return null;
        }

        protected VMHWindowControl WindowH => ResolveDisplayWindow();

        public virtual void DeleteModule()
        {
        }

        public virtual void Init()
        {
        }

        public virtual void ShowHRoi()
        {
            VMHWindowControl mWindowH = ResolveDisplayWindow();

            // 重画前先摘掉本模块上一批文字。窗口的文字缓存只在「送新背景图」时整体清空，
            // 而流程循环往往比主界面刷新快：同一个模块在两次送图之间会重画好几轮，
            // 每轮都往缓存里追加一份，重绘时把历史批次一起画出来 ——
            // 现场表现就是「反复拍照后主界面文字重影」，引脚一挪就能看到新旧两套序号叠着。
            // 只清本模块（按 ModuleEncode + ModuleName），不影响同窗口里别的模块。
            try
            {
                mWindowH?.WindowH?.RemoveTextsOfModule(ModuleParam.ModuleEncode, ModuleParam.ModuleName);
            }
            catch
            {
            }

            List<HRoi> roiList = mHRoi.Where(c => c.ModuleName == ModuleParam.ModuleName).ToList();
            foreach (HRoi roi in roiList)
            {
                if (roi.roiType == HRoiType.文字显示)
                {
                    HText roiText = (HText)roi;
                    mWindowH?.WindowH?.DispText(roiText);
                }
                else
                {
                    if (mWindowH == null) continue;
                    mWindowH.WindowH?.DispHobject(roi.hobject, roi.drawColor, roi.IsFillDisp);
                }
            }
        }

        public void ClearRoiAndText()
        {
            mHRoi.Clear();
        }

        public double GetDouble(string varName)
        {
            // 判断varName是否包含[\d+] 形式的数组访问
            if (varName.Contains("["))
            {
                return (double)HandleArrayAccess(varName);
            }

            return Convert.ToDouble(Prj.GetParamByName(varName)?.Value);
        }

        public int GetInt(string varName)
        {
            if (varName.Contains("["))
            {
                return (int)HandleArrayAccess(varName);
            }

            return Convert.ToInt32(Prj.GetParamByName(varName)?.Value);
        }

        public bool GetBool(string varName)
        {
            if (varName.Contains("["))
            {
                return (bool)HandleArrayAccess(varName);
            }

            return Convert.ToBoolean(Prj.GetParamByName(varName)?.Value);
        }

        public string GetString(string varName)
        {
            if (varName.Contains("["))
            {
                return (string)HandleArrayAccess(varName);
            }

            return Convert.ToString(Prj.GetParamByName(varName)?.Value);
        }

        #region ROI显示

        /// <summary>显示Roi</summary>
        public void ShowHRoi(HRoi ROI)
        {
            try
            {
                int index = mHRoi.FindIndex(
                    e => e.roiType == ROI.roiType && e.ModuleName == ROI.ModuleName
                );
                if (ROI.fors == true)
                {
                    mHRoi.Add(ROI);
                    return;
                }

                if (index > -1)
                    mHRoi[index] = ROI;
                else
                    mHRoi.Add(ROI);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex.Message);
            }
        }

        public void ShowHRoi(HObject hObject,HRoiType roiType=HRoiType.检测结果,bool isFor=true,string color="green",string remark="")
        {
            var roi = new HRoi(ModuleParam.ModuleEncode,ModuleParam.ModuleName,remark,roiType,color,hObject)
            {
                fors = isFor
            };
            ShowHRoi(roi);
        }
        

        #endregion

        #endregion

        public object Clone()
        {
            // 使用 DeepCopy 作为基础的深拷贝操作
            var copy = CloneObject.DeepCopy(this);

            // 获取当前对象的类型
            Type objectType = this.GetType();

            // 使用反射遍历所有字段
            FieldInfo[] fields =
                objectType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var field in fields)
            {
                object value = field.GetValue(this);

                // 如果标记了 ShallowCopyAttribute，使用浅拷贝（即直接复制引用）
                if (field.IsDefined(typeof(ShallowCopyAttribute), true))
                {
                    field.SetValue(copy, value); // 浅拷贝：复制引用
                }
            }

            // 使用反射遍历所有属性
            PropertyInfo[] properties =
                objectType.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var property in properties)
            {
                if (property.CanRead && property.CanWrite)
                {
                    object value = property.GetValue(this);

                    // 如果标记了 ShallowCopyAttribute，使用浅拷贝
                    if (property.IsDefined(typeof(ShallowCopyAttribute), true))
                    {
                        property.SetValue(copy, value); // 浅拷贝：复制引用
                    }
                }
            }

            return copy;
        }
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class ShallowCopyAttribute : Attribute
    {
    }
}