using HalconDotNet;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using VM.Halcon.Config;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Extension;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Communacation;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.ViewModels;
using VM.Start.Views;
using VM.Start.Views.Dock;

namespace VM.Start.Services
{
    [Serializable]
    public class Project
    {
        #region Prop

        /// <summary>
        /// 模块列表
        /// </summary>
        public ObservableCollection<ModuleBase> ModuleList = new ObservableCollection<ModuleBase>();

        /// <summary>
        /// 线程控制
        /// </summary>
        [NonSerialized] private Thread m_Thread;
        [NonSerialized] private bool _IsClosing = false;

        /// <summary>
        /// 急速模式下界面状态刷新的节流计时器（每个流程实例一个，绝不参与序列化）。
        /// </summary>
        [NonSerialized] private Stopwatch _uiRefreshWatch;

        private Stopwatch UiRefreshWatch => _uiRefreshWatch ?? (_uiRefreshWatch = Stopwatch.StartNew());

        /// <summary>
        /// 急速模式下流程栏状态的最小刷新间隔（毫秒）。
        ///
        /// 原来急速模式把 UpdateStatus 整段跳过（为了不拖慢流程），结果界面在急速模式下
        /// 一次都不刷新 —— 切配方后软件默认进入急速模式，流程栏就永久停在最后一次非急速
        /// 刷新时的状态上：行底色停在「运行中」的绿色、耗时停在那一刻的值，跑多久都不变。
        /// 12-11 现场「急速模式下主机配方还是显示 35342523ms」就是这个形态，那个数字
        /// 从来不是本轮跑出来的，是界面根本没再刷过。
        /// 现在急速模式也刷，但按此间隔限频：急速模式一轮可能只有几毫秒、几十个模块，
        /// 不限频会把 UI 消息队列刷爆，反而比不刷更卡。
        /// </summary>
        private const int QuickModeUiRefreshMs = 120;

        /// <summary>
        /// 控制流程
        /// </summary>
        [NonSerialized] private AutoResetEvent _m_AutoResetEvent = new AutoResetEvent(false);

        public AutoResetEvent m_AutoResetEvent
        {
            get => _m_AutoResetEvent ?? (_m_AutoResetEvent = new AutoResetEvent(false));
            set => _m_AutoResetEvent = value;
        }

        [NonSerialized] public AutoResetEvent Breakpoint = new AutoResetEvent(false);

        [NonSerialized] public bool ContinueRunFlag = false;

        [NonSerialized] public bool BreakpointFlag = false;

        /// <summary>
        /// 线程状态 true执行中 false阻塞中
        /// </summary>
        private bool _ThreadStatus = false;

        public bool ThreadStatus
        {
            get => _ThreadStatus;
            set
            {
                _ThreadStatus = value;
                Solution.Ins.SetIsEnable();
            }
        }

        /// <summary>
        /// 正在执行的模块名称
        /// </summary>
        public string ExeModuleName;

        /// <summary>
        /// module树节点容器 不需要序列化
        /// </summary>
        [NonSerialized] private Dictionary<string, ModuleNameTreeNode> _ModuleTreeNodeMap;

        public Dictionary<string, ModuleNameTreeNode> ModuleTreeNodeMap
        {
            get
            {
                if (_ModuleTreeNodeMap == null)
                {
                    _ModuleTreeNodeMap = new Dictionary<string, ModuleNameTreeNode>();
                }

                return _ModuleTreeNodeMap;
            }
            set => _ModuleTreeNodeMap = value;
        }

        [NonSerialized] private Dictionary<string, ModuleBase> _ModuleDic;

        /// <summary>
        /// module容器
        /// </summary>

        public Dictionary<string, ModuleBase> ModuleDic
        {
            get
            {
                if (_ModuleDic == null)
                {
                    _ModuleDic = new Dictionary<string, ModuleBase>();
                }

                return _ModuleDic;
            }
            set => _ModuleDic = value;
        }

        /// <summary>
        /// module 树形容器 临时组装 不需要序列化 每次增加和删除后 都要重新组装
        /// </summary>
        [NonSerialized] private ModuleNameTreeNode _BaseTreeNode = new ModuleNameTreeNode("");

        public ModuleNameTreeNode BaseTreeNode
        {
            get { return _BaseTreeNode ?? (_BaseTreeNode = new ModuleNameTreeNode("")); }
            set => _BaseTreeNode = value;
        }

        //项目信息
        private ProjectInfo _ProjectInfo;

        public ProjectInfo ProjectInfo
        {
            get => _ProjectInfo ?? (_ProjectInfo = new ProjectInfo());
            set => _ProjectInfo = value;
        }

        /// <summary>
        /// 运行模式
        /// </summary>
        public eRunMode RunMode { set; get; } = eRunMode.None;

        /// <summary>
        /// 输出容器 每个模块 都把自己的输出放到该容器中 第一个KEY是模块名 第二个KEY是变量名
        /// </summary>
        [NonSerialized] public Dictionary<string, Dictionary<string, VarModel>>  OutputMap=
            new Dictionary<string, Dictionary<string, VarModel>>();

        #endregion

        #region Ctor

        public Project()
        {
            _IsClosing = false;
            m_Thread = new Thread(Process)
            {
                IsBackground = true
            };
            m_Thread.Start();
            ModuleList.CollectionChanged += ModuleList_CollectionChanged;
        }

        public void ModuleList_CollectionChanged(
            object sender,
            System.Collections.Specialized.NotifyCollectionChangedEventArgs e
        )
        {
            ModuleDic.Clear();
            foreach (var item in ModuleList)
            {
                ModuleDic.Add(item.ModuleParam.ModuleName, item);
            }
        }

        #endregion

        #region Method

        [OnDeserialized()] //反序列化之后
        internal void OnDeserializedMethod(StreamingContext context)
        {
            OutputMap = new Dictionary<string, Dictionary<string, VarModel>>();
            Breakpoint = new AutoResetEvent(false);
            _IsClosing = false;
            m_Thread = new Thread(Process)
            {
                IsBackground = true
            };
            m_Thread.Start();
            ModuleList.CollectionChanged += ModuleList_CollectionChanged;
            ModuleList_CollectionChanged(null, null);
        }

        public void Start()
        {
            if (ThreadStatus == true)
                return;
            foreach (var item in ModuleList)
            {
                item.ModuleParam.FirstRunFlag = true;
            }

            ThreadStatus = true;
            m_AutoResetEvent.Set();
        }

        public void Stop()
        {
            ThreadStatus = false;
            foreach (var item in CameraSetViewModel.Ins.CameraModels)
            {
                item.EventWait.Set();
            }

            foreach (var item in EComManageer.GetKeyList().ToList())
            {
                try
                {
                    if (item.IsConnected)
                    {
                        EComManageer.StopRecStrSignal(item.Key);
                    }
                }
                catch
                {
                }
            }

            foreach (var item in ModuleList)
            {
                item.CancelWait = true;
            }

            EventMgrLib.EventMgr.Ins.GetEvent<ProjStopEvent>().Publish();
            BreakpointFlag = false;
            Breakpoint.Set();
        }

        public void ReleaseRuntimeResources()
        {
            _IsClosing = true;
            _ThreadStatus = false;
            ContinueRunFlag = false;
            BreakpointFlag = false;

            foreach (var item in ModuleList)
            {
                item.CancelWait = true;
            }

            try
            {
                m_AutoResetEvent?.Set();
            }
            catch
            {
            }

            try
            {
                Breakpoint?.Set();
            }
            catch
            {
            }

            try
            {
                if (m_Thread != null && m_Thread.IsAlive && m_Thread != Thread.CurrentThread)
                {
                    m_Thread.Join(500);
                }
            }
            catch
            {
            }

            var disposableItems = new List<object>();
            foreach (var module in ModuleList)
            {
                if (module == null)
                {
                    continue;
                }

                if (module.DispImage != null)
                {
                    disposableItems.Add(module.DispImage);
                }

                if (module.mHRoi != null)
                {
                    disposableItems.AddRange(module.mHRoi.Select(roi => roi?.hobject));
                }

                try
                {
                    module.ClosedView = true;
                    module.ModuleView?.Close();
                }
                catch
                {
                }
                finally
                {
                    module.ModuleView = null;
                }

                module.DispImage = null;
                module.ClearRoiAndText();
            }

            foreach (var moduleOutput in OutputMap.Values)
            {
                disposableItems.AddRange(moduleOutput.Values.Select(varModel => varModel?.Value));
            }

            SolutionResourceCleaner.DisposeItems(disposableItems);

            foreach (var moduleOutput in OutputMap.Values)
            {
                foreach (var varModel in moduleOutput.Values)
                {
                    if (varModel != null)
                    {
                        varModel.Value = null;
                    }
                }
            }

            OutputMap.Clear();
            ModuleDic.Clear();
            ModuleTreeNodeMap.Clear();
            ExeModuleName = string.Empty;
        }

        public bool GetThreadStatus()
        {
            return ThreadStatus;
        }

        /// <summary>
        /// 获取所有模块名称
        /// </summary>
        /// <returns></returns>
        public List<string> GetModuleNameList()
        {
            return ModuleList.Select(c => c.ModuleParam.ModuleName).ToList();
        }

        /// <summary>
        /// 根据模块名称获取模块实例
        /// </summary>
        /// <returns></returns>
        public ModuleBase GetModuleByName(string moduelName)
        {
            return ModuleList.FirstOrDefault(c => c.ModuleParam.ModuleName == moduelName);
        }

        /// <summary>
        /// 根据模块名称获取Index
        /// </summary>
        /// <returns></returns>
        public int GetModuleIndexByName(string moduelName)
        {
            return ModuleList.FindIndex(c => c.ModuleParam.ModuleName == moduelName);
        }

        /// <summary>
        /// 还原模块数据
        /// </summary>
        /// <param name="backModuleObjBase"></param>
        public void RecoverModuleObj(ModuleBase backModuleObjBase)
        {
            int index = ModuleList.FindIndex(
                c => c.ModuleParam.ModuleName == backModuleObjBase.ModuleParam.ModuleName
            );
            ModuleList[index] = backModuleObjBase;
        }

        /// <summary>
        /// 添加输出
        /// </summary>
        /// <param name="moduleName"></param>
        /// <param name="varName"></param>
        /// <param name="obj"></param>
        public void AddOutputParam(
            ModuleParam moduleParam,
            string varName,
            string varType,
            object obj,
            string note = ""
        )
        {
            if (!this.OutputMap.ContainsKey(moduleParam.ModuleName))
            {
                this.OutputMap[moduleParam.ModuleName] = new Dictionary<string, VarModel>();
            }

            Dictionary<string, VarModel> dictionary = this.OutputMap[moduleParam.ModuleName];
            if (!dictionary.ContainsKey(varName))
            {
                dictionary.Add(
                    varName,
                    new VarModel
                    {
                        ModuleParam = moduleParam,
                        DataType = varType,
                        Name = varName,
                        Value = obj,
                        Note = note
                    }
                );
            }
            else
            {
                // 覆盖已有输出前，先安全释放旧值（连续采集每帧都会走这里）。
                // 不能直接 Dispose：同一张图可能仍被其它输出变量引用，或被下游模块的 DispImage
                // 共享持有（GetDispImage 对 RImage 是直接引用）。SolutionResourceCleaner 会遍历
                // 全部输出与全部模块的 DispImage 做引用去重，只有无人再引用时才真正释放。
                try
                {
                    SafeDisposeOutputValue(dictionary[varName].Value, moduleParam.ModuleName, varName, obj);
                }
                catch
                {
                    // 释放失败不影响本帧新值的写入
                }

                switch (obj)
                {
                    case RImage image:
                        dictionary[varName].Value = image;
                        break;
                    case HImage image:
                        dictionary[varName].Value = image;
                        break;
                    case HRegion region:
                        dictionary[varName].Value = region;
                        break;
                    default:
                        dictionary[varName].DataType = varType;
                        dictionary[varName].Value = obj;
                        break;
                }

                dictionary[varName].Note = note;
            }
        }

        /// <summary>
        /// 覆盖输出变量时安全释放旧值：只有当旧 Halcon 图形对象不再被任何输出变量、
        /// 也不被任何模块的 DispImage 持有时才 Dispose。堵住连续采集每帧覆盖输出、
        /// 旧整图从不释放导致的句柄与大对象堆泄漏。
        /// </summary>
        private void SafeDisposeOutputValue(object oldValue, string moduleName, string varName, object newValue)
        {
            if (!(oldValue is HObject)) return;                       // 只处理 Halcon 图形对象
            if (ReferenceEquals(oldValue, newValue)) return;          // 新旧同一对象不能释放
            if (IsValueStillReferenced(oldValue, moduleName, varName)) return;

            SolutionResourceCleaner.TryDispose(oldValue);
        }

        /// <summary>
        /// 模块更换 DispImage 时由 ModuleBase 调用的安全释放入口。
        /// 调用方须先把 DispImage 赋为新值，再调用本方法；这样本模块不再持有旧图，
        /// 只有当其它输出变量或其它模块仍持有旧图时才放弃释放。
        /// </summary>
        public void SafeDisposeModuleImage(object oldImage)
        {
            if (!(oldImage is HObject)) return;
            if (IsValueStillReferenced(oldImage, null, null)) return;
            SolutionResourceCleaner.TryDispose(oldImage);
        }

        /// <summary>
        /// 判断某个对象是否仍被"除了即将被覆盖的那个变量之外"的其它输出变量，
        /// 或任意模块的 DispImage 引用。
        /// </summary>
        private bool IsValueStillReferenced(object value, string excludeModule, string excludeVar)
        {
            foreach (var moduleOutput in OutputMap)
            {
                foreach (var kv in moduleOutput.Value)
                {
                    if (moduleOutput.Key == excludeModule && kv.Key == excludeVar) continue;
                    if (ReferenceEquals(kv.Value?.Value, value)) return true;
                }
            }

            foreach (var module in ModuleList)
            {
                if (module == null) continue;
                if (ReferenceEquals(module.DispImage, value)) return true;
            }

            return false;
        }

        /// <summary>
        /// 根据名称获取对应的模块的输出
        /// </summary>
        /// <param name="moduleName"></param>
        /// <param name="varName"></param>
        /// <returns></returns>
        public VarModel GetParamByName(string linkName)
        {
            if (string.IsNullOrEmpty(linkName))
                return null;
            string[] arr = linkName.Split('.');
            if (arr.Length == 2)
            {
                string moduleName = arr[0].Substring(1);
                string varName = arr[1];
                if (moduleName == "全局变量")
                {
                    var data = Solution.Ins.SysVar.FirstOrDefault(o => o.Name == varName);
                    return data;
                }
                if (!OutputMap.TryGetValue(moduleName, out var dic)) return null;
                if (dic.TryGetValue(varName, out var name))
                {
                    return name;
                }
            }

            return null;
        }

        public bool SetParamByName(string linkName, VarModel data)
        {
            if (string.IsNullOrEmpty(linkName))
                return false;
            string[] arr = linkName.Split('.');
            if (arr.Length != 2) return false;
            string moduleName = arr[0].Substring(1);
            string varName = arr[1];
            if (moduleName == "全局变量")
            {
                foreach (var t in Solution.Ins.SysVar)
                {
                    if (t.Name != varName) continue;
                    t.Value = data.Value;
                    return true;
                }

                return false;
            }
            if (!OutputMap.TryGetValue(moduleName, out var dic)) return false;
            if (dic.TryGetValue(varName, out var value))
            {
                //return dic[varName];
                value.Value = data.Value;
            }

            return false;
        }

        /// <summary>
        /// 流程运行
        /// </summary>
        private void Process()
        {
            while (!_IsClosing)
            {
                if (ThreadStatus == false)
                {
                    m_AutoResetEvent.WaitOne(); //阻塞等待
                    if (_IsClosing)
                    {
                        break;
                    }
                }
                else
                {
                    if (RunMode == eRunMode.RunOnce || RunMode == eRunMode.RunCycle)
                    {
                        if (!Solution.Ins.QuickMode)
                        {
                            Application.Current.Dispatcher.Invoke(
                                () => { ProcessView.Ins.ClearStatus(); }
                            );
                        }

                        try
                        {
                            Execute();
                        }
                        catch (Exception ex)
                        {
                            // 后台流程线程异常兜底：若单个模块或整轮流程抛出未捕获异常，
                            // 会一路冒泡到 AppDomain.UnhandledException 直接导致整个进程闪退。
                            // 这里记录日志并复位运行状态，让流程线程存活、可再次启动，
                            // 避免一次图像处理异常拖垮整个软件。
                            Logger.GetExceptionMsg(ex, ShowDialog: false);
                            ThreadStatus = false;
                            RunMode = eRunMode.None;
                            ContinueRunFlag = false;
                            BreakpointFlag = false;
                        }
                    }

                    if (this.ProjectInfo.IsRefreshUi)
                    {
                        CommonMethods.UIAsync(
                            delegate { UIDesignView.UpdateUIDesign(false); }
                        );
                    }

                    switch (RunMode)
                    {
                        case eRunMode.None:
                            ThreadStatus = false;
                            ContinueRunFlag = false;
                            BreakpointFlag = false;
                            break;
                        case eRunMode.RunOnce:
                            ThreadStatus = false;
                            RunMode = eRunMode.None;
                            ContinueRunFlag = false;
                            BreakpointFlag = false;
                            break;
                        case eRunMode.RunCycle:
                            Thread.Sleep(100); //连续运行设置延时时间,以免速度过快
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        public void ExcuteOneModuleByName(string moduleName)
        {
            var module = ModuleList
                .FirstOrDefault(o => o.ModuleParam.ModuleName == moduleName);
            module?.ExeModule();
        }

        public void CloseModuleByName(string moduleName)
        {
            var module = ModuleList
                .FirstOrDefault(o => o.ModuleParam.ModuleName == moduleName);
            module?.CloseView();
        }

        /// <summary>
        /// 是否正有一轮流程在执行（常驻线程与「从此处执行」共用这一个标志）。
        /// </summary>
        public bool IsExecuting
        {
            get { return Thread.VolatileRead(ref _executing) != 0; }
        }

        [NonSerialized] private int _executing;

        /// <summary>
        /// 从指定模块开始执行一遍（流程栏右键「从此处执行」）。
        /// </summary>
        public void ExcuteMultiModuleByName(string moduleName)
        {
            // 【修复 12-08】原来这里直接 ThreadStatus = true 就开始跑，不看当前是否在运行。
            // 循环运行时点「从此处执行」，常驻线程正在 Execute 里跑同一份流程，于是两个线程：
            //   ① 同时改 ExeModuleName（共享字段），互相把对方的位置改掉，流程会跳错模块；
            //   ② 同时抢同一个相机的 EventWait，Reset 会清掉对方刚等到的信号 ——
            //      抢输的那个只能等下一轮相机触发，现场表现就是这一模块卡十几秒
            //      （实测采集图像 34238ms，约等于两个产线节拍）；
            //   ③ 这里跑完把 ThreadStatus 置 false，循环运行被静默停掉，按钮状态还不复位。
            // 所以先停掉当前运行、等常驻线程真正退出 Execute，再单独跑这一遍。
            if (ThreadStatus || RunMode == eRunMode.RunCycle || RunMode == eRunMode.RunOnce)
            {
                RunMode = eRunMode.None;   // 先掐掉循环，否则常驻线程跑完这一轮又会开下一轮
                Stop();                    // ThreadStatus=false，并 Set 相机 EventWait 唤醒卡在采集的线程

                var sw = Stopwatch.StartNew();
                while (IsExecuting && sw.ElapsedMilliseconds < 5000)
                    Thread.Sleep(10);

                // 常驻线程退出 Execute 后还要走 switch(None) 才会回到 WaitOne，
                // 这里让出一点时间，确保它已经睡着，不会和我们抢执行权。
                Thread.Sleep(50);

                // Stop() 把所有模块的 CancelWait 置了 true，带等待的模块（延时/循环/通讯）会直接跳过，
                // 从运行中切过来时必须清掉，否则「从此处执行」跑起来像是漏了模块。
                foreach (var item in ModuleList)
                    item.CancelWait = false;
            }

            ThreadStatus = true;
            try
            {
                Execute(moduleName);
            }
            finally
            {
                // 中途抛异常也要复位，否则界面一直显示运行中、再也不能启动。
                ThreadStatus = false;
            }
        }

        /// <summary>
        /// 执行
        /// </summary>
        public void Execute(string moduleName = "")
        {
            // 同一 Project 只允许一个执行体。ExeModuleName、ModuleDic、相机 EventWait
            // 都是共享的，两个线程同时跑轻则卡住等触发，重则整轮流程走到别的分支上去。
            if (Interlocked.CompareExchange(ref _executing, 1, 0) != 0)
            {
                Logger.AddLog("流程正在执行，已忽略重复的启动请求", eMsgType.Warn);
                return;
            }

            try
            {
                ExecuteCore(moduleName);
            }
            finally
            {
                Thread.VolatileWrite(ref _executing, 0);
            }
        }

        private void ExecuteCore(string moduleName)
        {
            Convert2ModuleNameTreeNode();
            if (ModuleList == null || ModuleList.Count == 0)
                return;
            ExeModuleName = moduleName == ""
                ? ModuleList[0].ModuleParam.ModuleName
                : //获取第一个ModuleName
                moduleName;
            while (ExeModuleName != "")
            {
                if (!Solution.Ins.QuickMode)
                {
                    Thread.Sleep(6);
                }

                if (ThreadStatus == false)
                    break; //退出流程
                bool flag = false; //模块执行结果
                bool IsNextModuleUpdate = false; //下一个执行的模块是否被逻辑工具修改
                //在此处执行模块
                ModuleDic[ExeModuleName].CancelWait = false;
                ModuleParam moduleParam = ModuleDic[ExeModuleName].ModuleParam;
                // 只有真正会执行的模块才置「运行中」。被禁用（IsUse=false）的模块根本不会
                // 调到 ExeModule()，若这里仍无条件置 Running，界面上它会永久停在
                // 「运行中 + 上一轮耗时」——操作员看到的是一个永远跑不完的模块。
                // 12-11 现场主机配方节点冻结在 35342523ms 就是这个形态的极端例子。
                moduleParam.Status = moduleParam.IsUse ? eRunStatus.Running : eRunStatus.NotRun;
                //****************************************************************
                //if (!Solution.Ins.QuickMode)
                //{
                //    Application.Current.Dispatcher.BeginInvoke(
                //        new Action(() => { ProcessView.Ins.UpdateStatus(moduleParam); })
                //    );
                //}
                //****************************************************************

                if (moduleParam.IsEnableBreakPoint)
                {
                    Breakpoint.Reset();
                    BreakpointFlag = true;
                    ContinueRunFlag = false;
                }

                if (BreakpointFlag && !ContinueRunFlag)
                {
                    Breakpoint.WaitOne();
                }
                if (moduleParam.IsUse)
                {
                    flag = ModuleDic[ExeModuleName].ExeModule();
                }
            
                if (ExeModuleName.StartsWith("循环开始"))
                {
                    if (moduleParam.FirstRunFlag)
                    {
                        moduleParam.FirstRunFlag = false;
                        moduleParam.pIndex = -1; //第一次运行，这里要重置为-1
                    }

                    moduleParam.pIndex++;
                    if (moduleParam.CyclicCount > moduleParam.pIndex)
                    {
                        flag = true; //继续循环
                    }
                    else
                    {
                        moduleParam.pIndex = -1; //这里要重置为-1,嵌套后,
                        flag = false; //循环完成 停止循环
                    }

                    ModuleDic[ExeModuleName].AddOutputParams(); //此处的目的是刷新pIndex
                }
                else
                {
                    //flag = moduleParam.ExeFlag;
                }

                // 界面状态刷新。
                // 原来整段被 if (!Solution.Ins.QuickMode) 包住：急速模式下一律不刷。
                // 但切配方后软件默认就进急速模式（RunCycle 里置 QuickMode=true），于是流程栏
                // 永远停在最后一次非急速刷新的画面上 —— 模块行一直是绿底(IsRunning=true)、
                // 耗时一直是那一刻的旧值，实际早就是 1ms 也不更新。现场据此判断「主机配方跑得
                // 很久」，完全是界面假象。
                // 折中：急速模式也刷新，但按 QuickModeUiRefreshMs 限频，肉眼能跟上真实耗时，
                // 又不会让数百次/秒的 BeginInvoke 把 UI 线程压死。
                bool needRefreshUi = !Solution.Ins.QuickMode || UiRefreshWatch.ElapsedMilliseconds >= QuickModeUiRefreshMs;
                if (needRefreshUi)
                {
                    if (Solution.Ins.QuickMode)
                    {
                        UiRefreshWatch.Restart();
                    }

                    if (this.Equals(Solution.Ins.CurrentProject))
                    {
                        EventMgrLib.EventMgr.Ins.GetEvent<ModuleOutChangedEvent>().Publish();
                    }

                    Application.Current.Dispatcher.BeginInvoke(
                        new Action(() => { ProcessView.Ins.UpdateStatus(moduleParam); })
                    );
                }

                if (!ExeModuleName.StartsWith("&")) //&开头代表模块跳转 非&开头代表不跳转
                {
                    //执行逻辑工具处理
                    LogicMethod(ref moduleParam, flag, ref IsNextModuleUpdate);

                    if (IsNextModuleUpdate != false) continue; //
                    int index = GetModuleIndexByName(ExeModuleName);
                    if (index < ModuleList.Count() - 1 && index != -1)
                    {
                        ExeModuleName = ModuleList[index + 1].ModuleParam.ModuleName;
                    }
                    else
                    {
                        ExeModuleName = "";
                        EventMgrLib.EventMgr.Ins.GetEvent<ProjDoneEvent>().Publish(ProjectInfo);
                      //  GC.Collect();
                    }
                }
                else
                {
                    ExeModuleName = ExeModuleName.Substring(1);
                    Thread.Sleep(20); //连续运行设置延时时间,以免速度过快
                }
            }
        }

        /// <summary>
        /// 以下逻辑十分复杂 实现了各种循环工具和条件分支深度嵌套跳转 不要轻易修改任何地方!!!
        /// </summary>
        /// <param name="moduleParam"></param>
        /// <param name="flag"></param>
        /// <param name="IsNextModuleUpdate"></param>
        void LogicMethod(ref ModuleParam moduleParam, bool flag, ref bool IsNextModuleUpdate)
        {
            if (moduleParam.PluginName == "条件分支")
            {
                List<string> logicList = ModuleTreeNodeMap[ExeModuleName].Parent.ChildList; //m_ExeModuleName的同级模块名称

                if (
                    flag == false
                    && (ExeModuleName.StartsWith("如果") || ExeModuleName.StartsWith("否则如果"))
                )
                {
                    // 跳转到  下一个否则如果 否则 结束
                    int curIndex = logicList.IndexOf(ExeModuleName); //当前执行模块的位置
                    // 查找一个执行的模块
                    for (int i = curIndex + 1; i < logicList.Count(); i++)
                    {
                        if (!logicList[i].StartsWith("否则如果")
                            && !logicList[i].StartsWith("否则")
                            && !logicList[i].StartsWith("结束")) continue;
                        ExeModuleName = logicList[i];
                        IsNextModuleUpdate = true;
                        break;
                    }
                }
                else if (ExeModuleName.StartsWith("结束"))
                {
                    //do nothing
                }
            }
            else if (moduleParam.PluginName == "循环工具")
            {
                List<string> childlist = ModuleTreeNodeMap[ExeModuleName].Parent.ChildList; //m_ExeModuleName的同级模块名称

                //增加禁用是 跳出循环
                if (
                    (flag == false && ExeModuleName.StartsWith("循环开始"))
                    || moduleParam.IsUse == false
                )
                {
                    //从 开始循环 跳转到 结束循环的下一个
                    int curIndex = childlist.IndexOf(ExeModuleName); //当前循环开始的位置
                    // 查找 循环结束
                    for (int i = curIndex + 1; i < childlist.Count(); i++)
                    {
                        if (!childlist[i].StartsWith("循环结束")) continue;
                        ExeModuleName = childlist[i];
                        flag = true;
                        IsNextModuleUpdate = false; //故意写出false 这样后面的代码执行 就会执行 循环结束的下一个模块
                        break;
                    }
                }
                else if (ExeModuleName.StartsWith("循环结束"))
                {
                    int curIndex = childlist.IndexOf(ExeModuleName); //当前循环结束的位置

                    // 查找 循环开始
                    for (int i = curIndex - 1; i >= 0; i--)
                    {
                        if (childlist[i].StartsWith("循环开始"))
                        {
                            ExeModuleName = childlist[i];
                            break;
                        }
                    }

                    IsNextModuleUpdate = true; //从 结束循环  跳转到 开始循环
                }
            }
            else if (moduleParam.PluginName == "停止循环" && moduleParam.IsUse == true)
            {
                //判断是是否有父类 没有父类 则是不和要求的停止循环,
                if (
                    ModuleTreeNodeMap[ExeModuleName].Parent != null
                    && ModuleTreeNodeMap[ExeModuleName].Parent.Parent != null
                )
                {
                    List<string> parentlist = GetModuleNameList();
                    //从 停止循环 跳转到 结束循环的下一个
                    int curIndex = parentlist.IndexOf(ModuleTreeNodeMap[ExeModuleName].Parent.Name); //当前模块的父节点位置
                    // 查找 循环结束
                    for (int i = curIndex + 1; i < parentlist.Count(); i++)
                    {
                        if (parentlist[i].StartsWith("循环开始")) //如果先找到循环开始 则该停止循环模块是非法的 默认不处理
                        {
                            break;
                        }

                        if (!parentlist[i].StartsWith("循环结束")) continue; //没有找到则默认执行下一个
                        //先将循环开始停止,索引停止后变为-1
                        ModuleParam tempModuleParam = ModuleDic[
                            ModuleTreeNodeMap[ExeModuleName].Parent.Name
                        ].ModuleParam;

                        //PluginManager::Ins().StopModule(tempModuleParam); 停止模块 抽demo 故意注释
                        //
                        ExeModuleName = parentlist[i];
                        flag = true;
                        IsNextModuleUpdate = false; //故意写出false 这样后面的代码执行 就会执行 循环结束的下一个模块
                        break;
                    }

                    //还需要将当前的循环开始停止, 解决深度嵌套循环的问题 magical 2019-7-22 09:33:27
                    for (int i = curIndex - 1; i >= 0; i--)
                    {
                        if (!parentlist[i].StartsWith("循环开始")) continue; //
                        ModuleParam tempModuleParam = ModuleDic[parentlist[i]].ModuleParam;
                        // PluginManager::Ins().StopModule(tempModuleParam);//将当前循环开始停止 抽demo 故意注释
                        break;
                    }
                }
            }

            //如果下一个模块是 "否则如果" "否则" , 则直接跳转到结束
            if (moduleParam.PluginName != "条件分支" || flag == true) //条件分支模块返回为true
            {
                int curIndex = GetModuleIndexByName(ExeModuleName);

                if (curIndex >= ModuleList.Count() - 1) return; //判断是否是最后一个
                string nextModuleName = ModuleList[curIndex + 1].ModuleParam.ModuleName;
                if (!nextModuleName.StartsWith("否则如果") && !nextModuleName.StartsWith("否则")) return;
                List<string> logicList = null;
                if (moduleParam.PluginName != "条件分支" || ExeModuleName.StartsWith("结束"))
                {
                    var moduleNameTreeNode = ModuleTreeNodeMap[ExeModuleName].Parent?.Parent;
                    if (moduleNameTreeNode != null)
                    {
                        logicList = moduleNameTreeNode?.ChildList; //获取父一级的上一级名称 if else
                        curIndex = logicList.IndexOf(
                            ModuleTreeNodeMap[ExeModuleName].Parent.Name
                        );
                    }
                }
                else
                {
                    logicList = ModuleTreeNodeMap[ExeModuleName].Parent?.ChildList; //获取同级的上一级名称 if else
                    if (logicList != null) curIndex = logicList.IndexOf(ExeModuleName);
                }

                // 查找结束模块
                if (logicList == null) return;
                for (int i = curIndex + 1; i < logicList.Count(); i++)
                {
                    if (!logicList[i].StartsWith("结束")) continue;
                    ExeModuleName = logicList[i];
                    IsNextModuleUpdate = true;
                    break;
                }
            }
        }

        //转换为树形结构
        public bool Convert2ModuleNameTreeNode()
        {
            ModuleTreeNodeMap.Clear();
            BaseTreeNode.ChildList.Clear();

            Stack<ModuleNameTreeNode> stack = new Stack<ModuleNameTreeNode>(); //流程列表
            Stack<int> eIndexStack = new Stack<int>(); //循环索引
            int index = 0;

            foreach (var item in ModuleList)
            {
                string moduleName = item.ModuleParam.ModuleName;
                ModuleNameTreeNode node = new ModuleNameTreeNode(moduleName);

                if (
                    moduleName.StartsWith("结束")
                    || moduleName.StartsWith("否则")
                    || moduleName.StartsWith("坐标补正结束")
                    || moduleName.StartsWith("点云补正结束")
                    || moduleName.StartsWith("循环结束")
                ) //
                {
                    if (stack.Count > 0)
                    {
                        stack.Pop();
                    }
                }

                //~~~~~~~~~~~~~~~
                if (stack.Any())
                {
                    ModuleNameTreeNode parentNameNode = stack.Peek();
                    node.Parent = parentNameNode;
                    parentNameNode.ChildList.Add(moduleName);
                }
                else
                {
                    node.Parent = BaseTreeNode;
                    BaseTreeNode.ChildList.Add(moduleName); //根目录
                }

                ModuleTreeNodeMap.Add(moduleName, node); //放入到容器中 便于查找
                //判断当前节点是否是父节点开始
                if (
                    (moduleName.StartsWith("如果"))
                    || moduleName.StartsWith("否则")
                    || Regex.IsMatch(moduleName, "坐标补正[0-9]*$")
                    || Regex.IsMatch(moduleName, "点云补正[0-9]*$")
                    || Regex.IsMatch(moduleName, "文件夹[0-9]*$")
                    || Regex.IsMatch(moduleName, "执行片段[0-9]*$")
                    || Regex.IsMatch(moduleName, "循环开始[0-9]*$")
                )
                {
                    stack.Push(node);
                }
                //文件夹结束也放入到文件夹中
                else if ((moduleName.StartsWith("文件夹结束")))
                {
                    stack.Pop();
                }
                //执行片段结束也放入到执行片段中
                else if ((moduleName.StartsWith("执行片段结束")))
                {
                    stack.Pop();
                }

                ModuleParam moduleParam = ModuleDic[moduleName].ModuleParam;
                if (!moduleParam.ModuleName.Contains("执行片段结束"))
                {
                    index++;
                }

                #region 循环索引专用

                if (moduleName.StartsWith("循环结束"))
                {
                    eIndexStack.Pop();
                }
                else if (moduleName.StartsWith("循环开始"))
                {
                    eIndexStack.Push(moduleParam.pIndex);
                }
                else
                {
                    if (eIndexStack.Any())
                    {
                        moduleParam.pIndex = eIndexStack.Peek();
                    }
                    else
                    {
                        moduleParam.pIndex = -1;
                    }
                }

                #endregion
            }

            return true;
        }

        #endregion
    }

    public class ModuleNameTreeNode // 用于项目执行顺序控制
    {
        public ModuleNameTreeNode Parent = null;
        public string Name;
        public List<string> ChildList = new List<string>();

        public ModuleNameTreeNode(string name)
        {
            Name = name;
        }
    };
}
