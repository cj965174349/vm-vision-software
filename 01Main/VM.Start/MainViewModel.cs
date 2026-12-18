using EventMgrLib;
using System.Windows.Threading;
using System.Windows;
using System;
using System.ComponentModel;
using System.IO;
using AvalonDock.Layout.Serialization;
using VM.Start.Common.Enums;
using VM.Start.Common;
using VM.Start.Common.Helper;
using VM.Start.DataAccess;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.Localization;
using VM.Start.PersistentData;
using VM.Start.Views;
using VM.Start.Common.Provide;
using VM.Start.Views.Dock;
using System.Windows.Interop;
using VM.Start.Common.RightControl;
using Microsoft.Win32;
using System.Drawing.Imaging;
using System.Globalization;
using VM.Start.Common.Const;
using VM.Start.Models;
using VM.Start.Services;
using System.Windows.Media;
using AvalonDock.Layout;
using System.Linq;
using System.Runtime.Serialization.Formatters.Binary;
using HandyControl.Controls;
using MessageBox = System.Windows.MessageBox;
using System.Collections.ObjectModel;

namespace VM.Start.ViewModels
{
    public class MainViewModel : NotifyPropertyBase
    {
        #region Singleton

        private static readonly MainViewModel _instance = new MainViewModel();

        private MainViewModel()
        {
            EventMgr.Ins.GetEvent<CurrentUserChangedEvent>().Subscribe(user => OnUserChanged(user));
            EventMgr.Ins.GetEvent<LoadSolutionEvent>()
                .Subscribe(project =>
                    SynchronousDispatcher.Instance.Post(() =>
                    {
                        OpenSolution(project.Path);
                        if (SystemConfig.Ins.SolutionAutoRun)
                        {
                            Solution.Ins.StartRun();
                        }
                        
                    }));
             var solutionList=  SolutionListView.Ins;
        }

        public static MainViewModel Ins => _instance;

        #endregion
        #region Prop
        private bool _IsCheckedUIDesign = false;
        public bool IsCheckedUIDesign
        {
            get => this._IsCheckedUIDesign;
            set
            {
                this._IsCheckedUIDesign = value;
                base.RaisePropertyChanged();
                this.VisibleOrHideView(this._IsCheckedUIDesign, "UIDesign", "LayoutDocument");
            }
        }

        private string _CurrentTime;

        /// <summary>
        /// 当前时间
        /// </summary>
        public string CurrentTime
        {
            get => _CurrentTime;
            set => Set(ref _CurrentTime, value);
        }
        private string _CurrentSolution;

        /// <summary>
        /// 当前解决方案
        /// </summary>
        public string CurrentSolution
        {
            get => _CurrentSolution;
            set => Set(ref _CurrentSolution, value);
        }
        private string _CurrentUserName;

        /// <summary>
        /// 当前用户名
        /// </summary>
        public string CurrentUserName
        {
            get => _CurrentUserName;
            set
            {
                Set(
                    ref _CurrentUserName,
                    value,
                    new Action(() =>
                    {
                        IsCheckedUIDesign = Solution.Ins.IsUseUIDesign;
                        switch (_CurrentUserName)
                        {
                            case UserType.Developer_en:
                            case UserType.Developer: //
                                Logger.AddLog($"{Resource.DeveloperLoginSystem}");
                                RightControl.Ins.CameraSet = true;
                                RightControl.Ins.QuickMode = true;
                                RightControl.Ins.HardwareConfig = true;
                                RightControl.Ins.CommunicationSet = true;
                                RightControl.Ins.Camera = true;
                                RightControl.Ins.Temperature = true;
                                RightControl.Ins.Barcode = true;
                                RightControl.Ins.HeightSensor = true;
                                RightControl.Ins.PressureSensor = true;
                                RightControl.Ins.InputAndOutput = true;
                                RightControl.Ins.ServoDebug = true;
                                RightControl.Ins.IODebug = true;
                                RightControl.Ins.Home = true;
                                RightControl.Ins.Open = true;
                                RightControl.Ins.Edit = true;
                                RightControl.Ins.Save = true;
                                //RightControl.Ins.RunOnce = true;
                                //RightControl.Ins.RunCycle = true;
                                RightControl.Ins.Stop = true;
                                RightControl.Ins.OpenFile = true;
                                RightControl.Ins.SaveFile = true;
                                RightControl.Ins.SystemConfig = true;
                                RightControl.Ins.OpenOrCloseCamera = true;
                                RightControl.Ins.RedLight = true;
                                RightControl.Ins.DeviceParam = true;
                                RightControl.Ins.SystemParam = true;
                                RightControl.Ins.View = true;
                                RightControl.Ins.ManufactureParam = true;
                                RightControl.Ins.TemplateLayout = true;
                                RightControl.Ins.CameraSetting = true;
                                RightControl.Ins.LaserDebug = true;
                                RightControl.Ins.PowerDebug = true;
                                RightControl.Ins.NewSolution = false;
                                RightControl.Ins.SolutionList = true;
                                RightControl.Ins.GlobalVar = true;
                                RightControl.Ins.UIDesign = true;
                                IsCheckedTool = true;
                                IsCheckedProcess = true;
                                IsCheckedData = true;
                                IsCheckedModuleOut = true;
                                IsCheckedDeviceState = true;
                                LoadLayoutCommand.Execute(0);
                                MainView.Ins.toolBar.Visibility = Visibility.Visible;
                                break;
                            case UserType.Administrator_en:
                            case UserType.Administrator: //
                                Logger.AddLog($"{Resource.AdministratorLoginSystem}");
                                RightControl.Ins.CameraSet = false;
                                RightControl.Ins.QuickMode = true;
                                RightControl.Ins.HardwareConfig = false;
                                RightControl.Ins.CommunicationSet = false;
                                RightControl.Ins.Camera = false;
                                RightControl.Ins.Temperature = false;
                                RightControl.Ins.Barcode = false;
                                RightControl.Ins.HeightSensor = false;
                                RightControl.Ins.PressureSensor = false;
                                RightControl.Ins.InputAndOutput = false;
                                RightControl.Ins.ServoDebug = true;
                                RightControl.Ins.IODebug = true;
                                RightControl.Ins.Home = true;
                                RightControl.Ins.Open = true;
                                RightControl.Ins.Edit = true;
                                RightControl.Ins.Save = true;
                                //RightControl.Ins.RunOnce = true;
                                //RightControl.Ins.RunCycle = true;
                                RightControl.Ins.Stop = true;
                                RightControl.Ins.OpenFile = true;
                                RightControl.Ins.SaveFile = true;
                                RightControl.Ins.SystemConfig = true;
                                RightControl.Ins.OpenOrCloseCamera = true;
                                RightControl.Ins.RedLight = true;
                                RightControl.Ins.DeviceParam = true;
                                RightControl.Ins.SystemParam = true;
                                RightControl.Ins.View = true;
                                RightControl.Ins.ManufactureParam = true;
                                RightControl.Ins.TemplateLayout = true;
                                RightControl.Ins.CameraSetting = true;
                                RightControl.Ins.LaserDebug = false;
                                RightControl.Ins.PowerDebug = false;
                                RightControl.Ins.NewSolution = false;
                                RightControl.Ins.SolutionList = true;
                                RightControl.Ins.GlobalVar = false;
                                RightControl.Ins.UIDesign = true;
                                IsCheckedTool = true;
                                IsCheckedProcess = true;
                                IsCheckedData = true;
                                IsCheckedModuleOut = true;
                                IsCheckedDeviceState = true;
                                LoadLayoutCommand.Execute(0);
                                MainView.Ins.toolBar.Visibility = Visibility.Visible;
                                break;
                            case UserType.Operator_en:
                            case UserType.Operator: //
                                Logger.AddLog($"{Resource.OperatorLoginSystem}");
                                RightControl.Ins.CameraSet = false;
                                RightControl.Ins.QuickMode = true;
                                RightControl.Ins.HardwareConfig = false;
                                RightControl.Ins.CommunicationSet = false;
                                RightControl.Ins.Camera = false;
                                RightControl.Ins.Temperature = false;
                                RightControl.Ins.Barcode = false;
                                RightControl.Ins.HeightSensor = false;
                                RightControl.Ins.PressureSensor = false;
                                RightControl.Ins.InputAndOutput = false;
                                RightControl.Ins.ServoDebug = false;
                                RightControl.Ins.IODebug = false;
                                RightControl.Ins.Home = false;
                                RightControl.Ins.Open = false;
                                RightControl.Ins.Edit = false;
                                RightControl.Ins.Save = false;
                                RightControl.Ins.RunOnce = true;
                                RightControl.Ins.RunCycle = true;
                                RightControl.Ins.Stop = true;
                                RightControl.Ins.OpenFile = false;
                                RightControl.Ins.SaveFile = false;
                                RightControl.Ins.SystemConfig = false;
                                RightControl.Ins.OpenOrCloseCamera = false;
                                RightControl.Ins.RedLight = false;
                                RightControl.Ins.DeviceParam = false;
                                RightControl.Ins.SystemParam = false;
                                RightControl.Ins.View = false;
                                RightControl.Ins.ManufactureParam = false;
                                RightControl.Ins.TemplateLayout = false;
                                RightControl.Ins.CameraSetting = false;
                                RightControl.Ins.LaserDebug = false;
                                RightControl.Ins.PowerDebug = false;
                                RightControl.Ins.NewSolution = false;
                                RightControl.Ins.SolutionList = false;
                                RightControl.Ins.GlobalVar = false;
                                RightControl.Ins.UIDesign = false;
                                IsCheckedTool = false;
                                IsCheckedProcess = false;
                                IsCheckedData = true;
                                IsCheckedModuleOut = true;
                                IsCheckedDeviceState = true;
                                MainView.Ins.toolBar.Visibility = Visibility.Visible;

                                break;

                            default:
                                RightControl.Ins.Camera = false;
                                RightControl.Ins.HardwareConfig = false;
                                RightControl.Ins.CommunicationSet = false;
                                RightControl.Ins.Temperature = false;
                                RightControl.Ins.Barcode = false;
                                RightControl.Ins.HeightSensor = false;
                                RightControl.Ins.PressureSensor = false;
                                RightControl.Ins.InputAndOutput = false;
                                RightControl.Ins.ServoDebug = false;
                                RightControl.Ins.IODebug = false;
                                RightControl.Ins.Home = false;
                                RightControl.Ins.Open = false;
                                RightControl.Ins.Edit = false;
                                RightControl.Ins.Save = false;
                                RightControl.Ins.RunOnce = true;
                                RightControl.Ins.RunCycle = true;
                                RightControl.Ins.Stop = true;
                                RightControl.Ins.OpenFile = false;
                                RightControl.Ins.SaveFile = false;
                                RightControl.Ins.SystemConfig = false;
                                RightControl.Ins.OpenOrCloseCamera = false;
                                RightControl.Ins.RedLight = false;
                                RightControl.Ins.DeviceParam = false;
                                RightControl.Ins.SystemParam = false;
                                RightControl.Ins.View = false;
                                RightControl.Ins.ManufactureParam = false;
                                RightControl.Ins.TemplateLayout = false;
                                RightControl.Ins.CameraSetting = false;
                                RightControl.Ins.LaserDebug = false;
                                RightControl.Ins.PowerDebug = false;
                                RightControl.Ins.NewSolution = false;
                                RightControl.Ins.SolutionList = false;
                                RightControl.Ins.GlobalVar = false;
                                RightControl.Ins.UIDesign = false;
                                MainView.Ins.toolBar.Visibility = Visibility.Collapsed;
                                IsCheckedTool = false;
                                IsCheckedProcess = false;
                                IsCheckedData = false;
                                IsCheckedModuleOut = false;
                                IsCheckedDeviceState = false;
                                break;
                        }
                    })
                );
            }
        }

        private System.Windows.Media.Brush _CurrentUserNameForeground = System
            .Windows
            .Media
            .Brushes
            .White;

        /// <summary>
        /// 当前用户名的字体颜色
        /// </summary>
        public System.Windows.Media.Brush CurrentUserNameForeground
        {
            get => _CurrentUserNameForeground;
            set => Set(ref _CurrentUserNameForeground, value);
        }
        private bool _IsCheckedVision = true;

        /// <summary>
        /// 视图是否选中
        /// </summary>
        public bool IsCheckedVision
        {
            get => _IsCheckedVision;
            set
            {
                _IsCheckedVision = value;
                this.RaisePropertyChanged();
                VisibleOrHideView(_IsCheckedVision, "Vision", "LayoutDocument");
            }
        }
        private bool _IsCheckedTool = true;

        /// <summary>
        /// 视图是否选中
        /// </summary>
        public bool IsCheckedTool
        {
            get => _IsCheckedTool;
            set
            {
                _IsCheckedTool = value;
                this.RaisePropertyChanged();
                VisibleOrHideView(_IsCheckedTool, "Tool");
            }
        }
        private bool _IsCheckedProcess = true;

        /// <summary>
        /// 视图是否选中
        /// </summary>
        public bool IsCheckedProcess
        {
            get => _IsCheckedProcess;
            set
            {
                _IsCheckedProcess = value;
                this.RaisePropertyChanged();
                VisibleOrHideView(_IsCheckedProcess, "Process");
            }
        }
        private bool _IsCheckedLog = true;

        /// <summary>
        /// 视图是否选中
        /// </summary>
        public bool IsCheckedLog
        {
            get => _IsCheckedLog;
            set
            {
                _IsCheckedLog = value;
                VisibleOrHideView(_IsCheckedLog, "Log");
                this.RaisePropertyChanged();
            }
        }
        private bool _IsCheckedData = true;

        /// <summary>
        /// 视图是否选中
        /// </summary>
        public bool IsCheckedData
        {
            get => _IsCheckedData;
            set
            {
                _IsCheckedData = value;
                this.RaisePropertyChanged();
                VisibleOrHideView(_IsCheckedData, "Data");
            }
        }
        private bool _IsCheckedModuleOut = true;

        /// <summary>
        /// 视图是否选中
        /// </summary>
        public bool IsCheckedModuleOut
        {
            get => _IsCheckedModuleOut;
            set
            {
                _IsCheckedModuleOut = value;
                this.RaisePropertyChanged();
                VisibleOrHideView(_IsCheckedModuleOut, "ModuleOut");
            }
        }
        private bool _IsCheckedDeviceState = true;

        /// <summary>
        /// 视图是否选中
        /// </summary>
        public bool IsCheckedDeviceState
        {
            get => _IsCheckedDeviceState;
            set
            {
                _IsCheckedDeviceState = value;
                this.RaisePropertyChanged();
                VisibleOrHideView(_IsCheckedDeviceState, "DeviceState");
            }
        }
        #endregion
        #region Command
        private CommandBase _LoadedCommand;
        public CommandBase LoadedCommand
        {
            get
            {
                return _LoadedCommand ?? (_LoadedCommand = new CommandBase(
                    (obj) =>
                    {
                        Exception failEx = null;
                        string failStage = null;
                        try
                        {
                            StartupTrace.Mark("主界面初始化：启动定时器");
                            //【1】当前时间
                            DispatcherTimer timer = new DispatcherTimer
                            {
                                Interval = TimeSpan.FromMilliseconds(100)
                            };
                            timer.Tick += Timer100ms_Tick;
                            timer.Start();
                            //【3】注册快捷键
                            RegisterHotKey();
                            UnregisterHotKey();
                            //【4】初始化UI
                            StartupTrace.Mark("主界面初始化：加载布局与视图");
                            InitUI();
                            StartupTrace.Mark("主界面初始化完成");
                        }
                        catch (Exception ex)
                        {
                            failEx = ex;
                            failStage = StartupTrace.Stage;
                            Logger.GetExceptionMsg(ex);
                            StartupTrace.MarkError("主界面初始化失败（已跳过该步骤继续启动）", ex);
                        }
                        finally
                        {
                            //【18】关闭splashScreen
                            // 必须放在 finally：原先这行是整个启动流程的最后一句，
                            // 前面任何一步抛异常都执行不到它，现场就表现为"一直显示启动界面"。
                            App.CloseSplash();
                            StartupTrace.Mark("启动界面已关闭");
                        }

                        if (failEx != null)
                        {
                            // 不再静默吞掉：明确告诉现场卡在哪一步、日志在哪
                            try
                            {
                                MessageBox.Show(
                                    "软件启动时在「" + failStage + "」阶段出错，已跳过该步骤继续启动。\n\n"
                                    + "错误信息：" + failEx.GetType().Name + "：" + failEx.Message + "\n\n"
                                    + "启动诊断日志：" + StartupTrace.FilePath + "\n"
                                    + "请把该日志发给开发人员。",
                                    "启动告警",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Warning);
                            }
                            catch { }
                        }

                        StartupTrace.Completed = true;

                        try
                        {
                            //【21】软件启动成功
                            if (failEx == null)
                            {
                                Logger.AddLog(Resource.SoftwareStartupSucceeded);
                            }
                            else
                            {
                                Logger.AddLog("启动过程中有步骤出错，已跳过并继续运行，详见 Log\\startup_trace_*.log");
                            }
                            //【22】加载配方
                            StartupTrace.Mark("加载配方");
                            if (SystemConfig.Ins.SolutionAutoLoad)
                            {
                                OpenSolution(SystemConfig.Ins.SolutionPathText);
                                OpenSolution(SystemConfig.Ins.SolutionPathText);//避免掩膜丢失问题
                                if (SystemConfig.Ins.SolutionAutoRun)
                                {
                                    //Solution.Ins.QuickMode = true;
                                    //MainView.Ins.btnQuickMode.Foreground = Brushes.Lime;
                                    StartupTrace.Mark("自动运行流程");
                                    Solution.Ins.StartRun();
                                }
                            }
                            Solution.FirstExecution = true;
                            StartupTrace.Mark("启动流程全部完成");
                        }
                        catch (Exception ex)
                        {
                            Logger.GetExceptionMsg(ex);
                            StartupTrace.MarkError("加载配方/自动运行失败", ex);
                        }
                    }
                ));
            }
        }

        private void InitUI()
        {
            //【1】加载布局
            if (SystemConfig.Ins.AutoLoadLayout)
            {
                LoadLayoutCommand.Execute(1);
            }
            //【1】急速模式背景显示
            if (Solution.Ins.QuickMode)
            {
                MainView.Ins.btnQuickMode.Foreground = Brushes.Lime;
            }
            else
            {
                MainView.Ins.btnQuickMode.Foreground = Brushes.LightGray;
            }
            //【3】图像视图显示
            IsCheckedVision = true;
        }

        private CommandBase _ClosingCommand;
        public CommandBase ClosingCommand
        {
            get
            {
                return _ClosingCommand ?? (_ClosingCommand = new CommandBase(
                    (obj) =>
                    {
                        if (Solution.Ins.ProjectList.Any(item => item.GetThreadStatus()))
                        {
                            MessageView.Ins.MessageBoxShow("程序运行状态禁止关闭软件！", eMsgType.Warn);
                            ((CancelEventArgs)obj).Cancel = true;
                            return;
                        }

                        var messageView = MessageView.Ins;
                        messageView.MessageBoxShow(
                            Resource.QuitSystem,
                            eMsgType.Warn,
                            MessageBoxButton.YesNoCancel
                        );
                        if (messageView.DialogResult == false && messageView.MessageBoxResult == MessageBoxResult.Cancel)
                        {
                            ((CancelEventArgs)obj).Cancel = true;
                        }
                        else if (messageView.DialogResult == true)
                        {
                            SaveSolution();
                            EventMgr.Ins.GetEvent<SoftwareExitEvent>().Publish();
                            CommonMethods.Exit();
                        }
                        else
                        {
                            EventMgr.Ins.GetEvent<SoftwareExitEvent>().Publish();
                            CommonMethods.Exit();
                        }
                    }
                ));
            }
        }
        private CommandBase _NavOperateCommand;
        public CommandBase NavOperateCommand
        {
            get
            {
                return _NavOperateCommand ?? (_NavOperateCommand = new CommandBase(
                    (obj) =>
                    {
                        switch (obj)
                        {
                            case "NewSolution": //新建解决方案
                                Solution.Ins.CreateSolution();
                                break;
                            case "SolutionList": //解决方案列表
                                SolutionListView.Ins.ShowDialog();
                                break;
                            case "Open": //打开
                                var openFileDialog = new OpenFileDialog
                                {
                                    Filter = "解决方案 (*.vm)|*.vm",
                                    DefaultExt = "vm"
                                };
                                if (openFileDialog.ShowDialog() == true)
                                {
                                    var view = LoadingView.Ins;
                                    view.LoadingShow("加载项目中，请稍等...");
                                    OpenSolution(openFileDialog.FileName);
                                    view.Close();
                                }
                                break;
                            case "Save": //保存
                                SaveSolution();
                                break;
                            case "SaveFile":
                               var path= Solution.Ins.SaveSolution(Solution.Ins);
                                if (path != null && File.Exists(path))
                                { CurrentSolution = path; }
                                break;
                            case "GlobalVar": //全局变量
                                GlobalVarView.Ins.ShowDialog();
                                break;
                            case "UserLogin": //用户登陆
                                CommonMethods.UserLogin();
                                break;
                            case "ScreenCapture": //截屏
                                var image = CommonMethods.ScreenCapture();
                                SaveFileDialog sfd = new SaveFileDialog();
                                sfd.Filter = "PNG图像|*.png|所有文件|*.*";
                                if (sfd.ShowDialog() == true)
                                {
                                    if (string.IsNullOrEmpty(sfd.FileName))
                                        return;
                                    image.Save(sfd.FileName, ImageFormat.Png);
                                }

                                break;
                            case "ReportQuery": //报表查询
                                break;
                            case "SystemParam": //系统参数
                                SystemParamView.Ins.ShowDialog();
                                break;
                            case "CanvasSet": //画布设置
                                CanvasSetView.Ins.ShowDialog();
                                break;
                            case "RunOnce": //运行一次
                                Solution.Ins.ExecuteOnce();
                                break;
                            case "RunCycle": //循环运行
                                Solution.Ins.QuickMode = true;
                                MainView.Ins.btnQuickMode.Foreground = Brushes.Lime;
                                Solution.Ins.StartRun();
                                break;
                            case "Stop": //停止
                                Solution.Ins.StopRun();
                                break;
                            case "QuickMode": //急速模式
                                Solution.Ins.QuickMode = !Solution.Ins.QuickMode;
                                MainView.Ins.btnQuickMode.Foreground =
                                    Solution.Ins.QuickMode ? Brushes.Lime : Brushes.LightGray;
                                break;
                            case "CameraSet": //相机设置
                                CameraSetView.Ins.DataContext = Solution.Ins.CameraSetViewModel;
                                CameraSetView.Ins.ShowDialog();
                                break;
                            case "CommunicationSet": //通讯设置
                                CommunicationSetView.Ins.ShowDialog();
                                break;
                            case "HardwareConfig": //硬件配置
                                //HardwareConfigView.Ins = new HardwareConfigView();
                                if (HardwareConfigView.Ins.IsClosed)
                                {
                                    HardwareConfigView.Ins.Show();
                                }
                                else
                                {
                                    HardwareConfigView.Ins.Activate();
                                }

                                break;
                            case "UIDesign": //UI 设计器

                                new UIDesignView().Show();
                                break;
                            case "LaserSet": //激光设置
                                if (LaserSetView.Ins.IsClosed)
                                {
                                    LaserSetView.Ins.Show();
                                }
                                else
                                {
                                    LaserSetView.Ins.Activate();
                                }

                                break;

                            default:
                                break;
                        }
                    }
                ));
            }
        }

        private void SaveSolution()
        {
            if (Solution.Ins.ProjectList.Any(item => item.GetThreadStatus()))
            {
                MessageView.Ins.MessageBoxShow(
                    "程序运行状态禁止保存工程！",
                    eMsgType.Warn
                );
                return;
            }

            if (CurrentSolution != null && File.Exists(CurrentSolution))
            {
                try
                {
                    // 检查 Solution.Ins 中可能包含 HRegion 对象的属性
                 //   CheckHRegionObjects(Solution.Ins);

                    // 先序列化到内存流
                    using (var memoryStream = new MemoryStream())
                    {   //全局变量分类
                        //************************************************************************************************
                        ObservableCollection<VarModel> recipeItems = new ObservableCollection<VarModel>(Solution.Ins.SysVar.Where(sv => sv.Note == "配方"));
                        ObservableCollection<VarModel> nonrecipeItems = new ObservableCollection<VarModel>(Solution.Ins.SysVar.Where(sv => sv.Note != "配方"));
                        SystemConfig.Ins.SysVar = nonrecipeItems;
                        Solution.Ins.SysVar = recipeItems;
                        //************************************************************************************************
                        // 2. 定义临时文件路径
                        string tempFilePath = CurrentSolution + ".tmp";
                        // 3. 序列化到临时文件，并强制刷入物理磁盘
                        using (var fileStream = new FileStream(tempFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            
                            // 如果暂时必须使用 BinaryFormatter：
                            var formatter = new BinaryFormatter();
                            formatter.Serialize(fileStream, Solution.Ins);
                            // 核心防断电操作：强制将操作系统缓存中的数据写入物理磁盘
                            fileStream.Flush(true);
                        }

                        // 4. 原子替换原文件：File.Replace 在一次系统调用内完成「备份 + 替换」，
                        //    断电时不会出现「原文件已改名、新文件还没就位」导致主文件丢失的情况
                        //    （原来的 Move + Move 两步写法，断电卡在中间会让配方文件消失）。
                        string backupFilePath = CurrentSolution + ".bak";

                        if (File.Exists(CurrentSolution))
                        {
                            if (File.Exists(backupFilePath)) File.Delete(backupFilePath);
                            File.Replace(tempFilePath, CurrentSolution, backupFilePath);
                        }
                        else
                        {
                            File.Move(tempFilePath, CurrentSolution);
                        }
                        //************************************************************************************************
                        //var formatter = new BinaryFormatter();
                        //formatter.Serialize(memoryStream, Solution.Ins);

                        //// 序列化成功，将内存流中的数据写入文件
                        //using (var fileStream = new FileStream(CurrentSolution, FileMode.Create))
                        //{
                        //    memoryStream.Position = 0;
                        //    memoryStream.CopyTo(fileStream);
                        //}
                        ////****************************************************************************
                        //// 创建备份文件
                        //string backupFilePath = CurrentSolution + ".bak";
                        //using (var backupFileStream = new FileStream(backupFilePath, FileMode.Create))
                        //{
                        //    memoryStream.Position = 0;
                        //    memoryStream.CopyTo(backupFileStream);
                        //}


                        ////将系统值重新覆盖至全局变量
                        foreach (var item in SystemConfig.Ins.SysVar)
                        {
                            if (!Solution.Ins.SysVar.Any(sv => sv.Index == item.Index))
                            {
                                Solution.Ins.SysVar.Add(item);
                            }

                        }
                        //****************************************************************************
                    }
                }
                catch (Exception ex)
                {
                    // 处理序列化异常
                    MessageBox.Show($"保存失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                
                var saveFileDialog = new SaveFileDialog
                {
                    Title = "另存为",
                    FileName = "Test.vm", // Default file name
                    DefaultExt = ".vm", // Default file extension
                    Filter = "解决方案|*.vm" // Filter files by extension
                };
                //全局变量分类
                //************************************************************************************************
                ObservableCollection<VarModel> recipeItems = new ObservableCollection<VarModel>(Solution.Ins.SysVar.Where(sv => sv.Note == "配方"));
                ObservableCollection<VarModel> nonrecipeItems = new ObservableCollection<VarModel>(Solution.Ins.SysVar.Where(sv => sv.Note != "配方"));
                SystemConfig.Ins.SysVar = nonrecipeItems;        //系统变量
                Solution.Ins.SysVar = recipeItems;               //配方变量
                //************************************************************************************************
                if (saveFileDialog.ShowDialog() == true)
                {
                    CurrentSolution = saveFileDialog.FileName;
                    SerializeHelp.BinSerializeAndSaveFile(
                        Solution.Ins,
                        CurrentSolution
                    );
                    //****************************************************************************
                    // 创建备份文件
                    string backupFilePath = CurrentSolution + ".bak";
                    SerializeHelp.BinSerializeAndSaveFile(
                        Solution.Ins,
                        backupFilePath
                    );
                    //****************************************************************************
                }

                else
                {
                    return;
                }
            }
            SystemConfig.Ins.SaveSystemConfig();
            Logger.AddLog("解决方案保存成功！", eMsgType.Success, isDispGrowl: true);
        }

        private void CheckHRegionObjects(object obj)
        {
            var type = obj.GetType();
            var properties = type.GetProperties();

            foreach (var property in properties)
            {
                var value = property.GetValue(obj);
                if (value is HalconDotNet.HRegion hRegion)
                {
                    if (!hRegion.IsInitialized())
                    {
                        MessageBox.Show($"属性 {property.Name} 中的 HRegion 对象未初始化！", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                else if (value != null)
                {
                    CheckHRegionObjects(value); // 递归检查子对象
                }
            }
        }

        private CommandBase _licenseCommand;

        public CommandBase LicenseCommand
        {
            get
            {
                return _licenseCommand ?? (_licenseCommand = new CommandBase(
                    (obj) =>
                    {
                        if (EncryptionView.License == SystemConfig.Ins.License)
                        {
                            MessageView.Ins.MessageBoxShow($"软件已激活!");
                        }
                        else
                        {
                            EncryptionView.Ins.ShowDialog();
                        }
                    }
                ));
            }
        }
        private CommandBase _SaveLayoutCommand;

        public CommandBase SaveLayoutCommand
        {
            get
            {
                return _SaveLayoutCommand ?? (_SaveLayoutCommand = new CommandBase(
                    (obj) =>
                    {
                        var layoutSerializer = new XmlLayoutSerializer(
                            DockView.Ins.dockManager
                        );
                        layoutSerializer.Serialize(FilePaths.DockLayout);
                    }
                ));
            }
        }
        private CommandBase _LoadLayoutCommand;

        public CommandBase LoadLayoutCommand
        {
            get
            {
                return _LoadLayoutCommand ?? (_LoadLayoutCommand = new CommandBase(
                    (obj) =>
                    {
                        // 布局文件在断电/异常退出时很可能被写坏（0 字节或被截断），
                        // XmlLayoutSerializer 遇到坏 XML 会直接抛异常，而它位于启动主链路上，
                        // 一抛异常启动界面就永远关不掉（现场：一直显示"程序加载中"）。
                        // 所以这里必须自愈：备份坏文件 → 回退默认布局 → 再失败就保持内置布局。
                        try
                        {
                            string path = FilePaths.DockLayout;
                            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                            {
                                throw new InvalidOperationException("布局文件不存在或为空（可能是上次断电/异常退出时未写完）");
                            }
                            var layoutSerializer = new XmlLayoutSerializer(
                                DockView.Ins.dockManager
                            );
                            layoutSerializer.Deserialize(path);
                        }
                        catch (Exception ex)
                        {
                            Logger.GetExceptionMsg(ex);
                            StartupTrace.Mark("布局加载失败，回退默认布局：" + ex.Message);
                            BackupBrokenLayout(FilePaths.DockLayout);
                            LoadDefaultLayoutInternal();
                        }
                    },
                    (O) => File.Exists(FilePaths.DockLayout)
                ));
            }
        }

        /// <summary>
        /// 回退加载默认布局（内部已兜底，绝不抛异常）
        /// </summary>
        private void LoadDefaultLayoutInternal()
        {
            try
            {
                string path = FilePaths.DefaultDockLayout;
                if (!File.Exists(path) || new FileInfo(path).Length == 0)
                {
                    StartupTrace.Mark("默认布局文件也不可用，保持程序内置布局");
                    return;
                }
                var layoutSerializer = new XmlLayoutSerializer(DockView.Ins.dockManager);
                layoutSerializer.Deserialize(path);
                StartupTrace.Mark("已回退到默认布局");
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                StartupTrace.Mark("默认布局加载失败，保持程序内置布局：" + ex.Message);
            }
        }

        /// <summary>
        /// 备份损坏的布局文件，便于事后分析（失败不影响启动）
        /// </summary>
        private void BackupBrokenLayout(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                string bak = path + ".bad_" + DateTime.Now.ToString("yyyyMMddHHmmss");
                File.Copy(path, bak, true);
                StartupTrace.Mark("已备份损坏布局：" + bak);
            }
            catch { }
        }

        private CommandBase _LoadDefaultLayoutCommand;

        public CommandBase LoadDefaultLayoutCommand
        {
            get
            {
                return _LoadDefaultLayoutCommand ?? (_LoadDefaultLayoutCommand = new CommandBase(
                    (obj) =>
                    {
                        // 同 LoadLayoutCommand：默认布局也可能被写坏，异常不能抛到启动链上
                        LoadDefaultLayoutInternal();
                    },
                    (O) => File.Exists(FilePaths.DefaultDockLayout)
                ));
            }
        }

        private CommandBase _HelpDocumentCommand;

        public CommandBase HelpDocumentCommand
        {
            get
            {
                return _HelpDocumentCommand ?? (_HelpDocumentCommand = new CommandBase(
                    (obj) =>
                    {
                        string helpDecomentFullName =
                            $"{FilePaths.HelpDecomentPath}{SystemConfig.Ins.ProjectName}Help_{SystemConfig.Ins.CurrentCultureName}.chm";
                        if (!File.Exists(helpDecomentFullName))
                        {
                            MessageView.Ins.MessageBoxShow(
                                Resource.HelpDecomentNotFind,
                                eMsgType.Warn
                            );
                            return;
                        }

                        System.Diagnostics.Process process = new System.Diagnostics.Process();
                        process.StartInfo.FileName = helpDecomentFullName;
                        process.StartInfo.Verb = "Open";
                        process.StartInfo.CreateNoWindow = true;
                        process.StartInfo.WindowStyle = System
                            .Diagnostics
                            .ProcessWindowStyle
                            .Normal;
                        process.Start();
                    }
                ));
            }
        }
        private CommandBase _AboutCommand;

        public CommandBase AboutCommand
        {
            get
            {
                if (_AboutCommand == null)
                {
                    _AboutCommand = new CommandBase(
                        (obj) =>
                        {
                            AboutView.Ins.ShowDialog();
                        }
                    );
                }
                return _AboutCommand;
            }
        }

        #endregion
        #region Method
        public void OpenSolution(string fileName)
        {
            // 断电保护一：保存时是「原文件改名为 .bak -> 临时文件改名为原文件」两步，
            // 若断电恰在两步之间，主文件会不存在，这里先用备份把它补回来。
            if (!File.Exists(fileName) && File.Exists(fileName + ".bak"))
            {
                try
                {
                    File.Copy(fileName + ".bak", fileName, true);
                    Logger.AddLog($"配方主文件缺失，已从备份恢复：{fileName}.bak", eMsgType.Warn);
                }
                catch (Exception ex) { Logger.GetExceptionMsg(ex); }
            }

            if (!File.Exists(fileName))
            {
                Growl.WarningGlobal($"配方不存在:{fileName}");
                return;
            }

            // ① 先把文件解析成新对象，任何失败都不影响当前正在使用的解决方案。
            //    原实现先 Close() 再反序列化，一旦反序列化失败，内存里连旧方案也没了，
            //    界面就停在「状态栏有路径、流程栏却空白」的状态。
            Solution newSolution = null;
            try { newSolution = SerializeHelp.BinDeserialize<Solution>(fileName); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }

            // 断电保护二：主文件损坏（读到 null 或空壳）时自动回退到上次的备份
            if (!IsSolutionUsable(newSolution) && File.Exists(fileName + ".bak"))
            {
                try
                {
                    var fromBackup = SerializeHelp.BinDeserialize<Solution>(fileName + ".bak");
                    if (IsSolutionUsable(fromBackup))
                    {
                        newSolution = fromBackup;
                        Logger.AddLog($"配方文件损坏，已从备份恢复：{fileName}.bak", eMsgType.Warn);
                    }
                }
                catch (Exception ex) { Logger.GetExceptionMsg(ex); }
            }

            if (!IsSolutionUsable(newSolution))
            {
                // 绝不能把 Solution.Ins 换成 null / 空对象：后续任何 Solution.Ins.xxx 都会 NRE，
                // 而 NRE 被全局异常吞掉后，界面就只剩一个空流程栏，没有任何提示。
                Logger.AddLog($"配方加载失败（文件损坏或内容为空），已保留当前解决方案：{fileName}", eMsgType.Alarm);
                Growl.WarningGlobal($"配方文件损坏或为空，请恢复备份：{fileName}");
                return;
            }

            // ② 新对象确认有效后才切换
            CurrentSolution = fileName;
            try { Solution.Ins?.Close(); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }
            Solution.Ins = newSolution;
            ResetSolutionRuntimeState(Solution.Ins);

            //****************************************全局变量中添加标定系统的变量****************************
            if (Solution.Ins.SysVar == null)
            {
                Solution.Ins.SysVar = new ObservableCollection<VarModel>();
            }
            foreach (var item in SystemConfig.Ins.SysVar)
            {
                if (!Solution.Ins.SysVar.Any(sv => sv.Index == item.Index))
                {
                    Solution.Ins.SysVar.Add(item);
                }
            }
            //************************************************************************************************
            try { Solution.Ins.LoadCommunacation(); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }

            MainView.Ins.btnQuickMode.Foreground = Solution.Ins.QuickMode ? Brushes.Lime : Brushes.LightGray;
            VisionView.Ins.ViewMode = Solution.Ins.ViewMode;
            ToolView.Ins.UpdateTree();

            // ③ 当前流程兜底：ID 失效或指向文件夹节点时，GetProjectById 会返回 null，
            //    而 ProcessView.UpdateTree() 遇到 null 只是静默清空流程栏，现场看不到任何异常。
            var currentProject = Solution.Ins.GetProjectById(Solution.Ins.CurrentProjectID);
            if (currentProject == null && Solution.Ins.ProjectList.Count > 0)
            {
                currentProject = Solution.Ins.ProjectList.FirstOrDefault(
                    p => p?.ProjectInfo != null
                        && p.ProjectInfo.ProjectType != eProjectType.Folder
                );
                if (currentProject != null)
                {
                    Solution.Ins.CurrentProjectID = currentProject.ProjectInfo.ProjectID;
                    Logger.AddLog($"当前流程ID无效，已自动切换到：{currentProject.ProjectInfo.ProcessName}", eMsgType.Warn);
                }
            }
            Solution.Ins.CurrentProject = currentProject;

            ProcessView.Ins.UpdateTree();
            UIDesignView.UpdateUIDesign(true);
            // 设置默认启动方案
            if (SystemConfig.Ins.SolutionPathText != fileName)
            {
                SystemConfig.Ins.SolutionPathText = fileName;
                SystemConfig.Ins.SaveSystemConfig();
            }
            Solution.FirstExecution = true;

            // 方案C：相机在反序列化（ConnectDev）时就已按序列号接管句柄并置 Connected=true，
            // 但那一刻 Solution.Ins 仍指向旧方案，硬件状态条读到的是旧对象，会残留红点。
            // 现在 Solution.Ins 已切换到新方案，补发一次事件让设备状态条按新对象重绘为绿灯。
            try
            {
                EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
            }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }
        }

        /// <summary>
        /// 复位方案里带出来的运行时状态（模块耗时 / 模块运行状态）。
        ///
        /// ModuleParam.ElapsedTime 与 ModuleParam.Status 都没有 [NonSerialized] 标记，
        /// BinaryFormatter 会把「上次运行到哪、跑了多久」一并写进配方文件（.vm），
        /// 下次打开时原样显示。一旦哪个历史版本往里写入过异常值，这份配方每次加载都会
        /// 顶着那个数字：12-11 现场主机配方恒显 35342523ms（约 9.8 小时）就是旧版共享
        /// Stopwatch 的产物，之后升级 DLL 也不会自动纠正，因为它是随文件存下来的。
        ///
        /// 所以每次加载完配方统一把这些值归零：流程栏从「未运行 / 0ms」开始，
        /// 真实耗时等本次真正跑完一轮由 ChangeModuleRunStatus 写入。
        /// 只清运行时字段，不动任何配方参数。
        /// </summary>
        private static void ResetSolutionRuntimeState(Solution solution)
        {
            if (solution?.ProjectList == null)
                return;

            foreach (var project in solution.ProjectList)
            {
                if (project?.ModuleList == null)
                    continue;

                foreach (var module in project.ModuleList)
                {
                    var moduleParam = module?.ModuleParam;
                    if (moduleParam == null)
                        continue;

                    moduleParam.ElapsedTime = 0;
                    moduleParam.Status = eRunStatus.NotRun;
                }
            }
        }

        /// <summary>
        /// 判断反序列化出来的解决方案是否可用。
        /// 断电导致文件损坏时 BinDeserialize 会返回 null，直接赋给 Solution.Ins 会让后续
        /// 所有访问抛 NRE，流程栏随之中断更新，所以必须先校验再用。
        /// </summary>
        private static bool IsSolutionUsable(Solution solution)
        {
            return solution != null
                && solution.ProjectList != null
                && solution.ProjectList.Count > 0;
        }

        private void Timer100ms_Tick(object sender, EventArgs e)
        {
            CurrentTime = DateTime.Now.ToString(CultureInfo.InvariantCulture);
        }

        private void OnUserChanged(UserModel user)
        {
            if (user == null)
            {
                CurrentUserName = Resource.PleaseLoginFirst;
                CurrentUserNameForeground = System.Windows.Media.Brushes.Red;
            }
            else
            {
                CurrentUserName = user.UserName;
                switch (user.UserName)
                {
                    case UserType.Developer_en:
                    case UserType.Developer: //
                        CurrentUserName = Resource.Developer;
                        break;
                    case UserType.Administrator_en:
                    case UserType.Administrator: //
                        CurrentUserName = Resource.Administrator;
                        break;
                    case UserType.Operator_en:
                    case UserType.Operator: //
                        CurrentUserName = Resource.Operator;
                        break;
                    default:
                        CurrentUserName = Resource.PleaseLoginFirst;
                        break;
                }
                CurrentUserNameForeground = System.Windows.Media.Brushes.White;
            }
        }

        #region HotKey
        public void RegisterHotKey()
        {
            IntPtr m_Hwnd = ((HwndSource)PresentationSource.FromVisual(MainView.Ins)).Handle;
            HwndSource hWndSource = HwndSource.FromHwnd(m_Hwnd);
            if (hWndSource != null)
            {
                hWndSource.AddHook(WndProc);
            }
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.Ctrl, SelectKey = EKey.S },
                m_Hwnd,
                HotKeyManager.SaveTemplate_ID
            );
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.Ctrl, SelectKey = EKey.O },
                m_Hwnd,
                HotKeyManager.OpenTemplate_ID
            );
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.Ctrl, SelectKey = EKey.P },
                m_Hwnd,
                HotKeyManager.OpenDeviceParam_ID
            );
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.None, SelectKey = EKey.F5 },
                m_Hwnd,
                HotKeyManager.ContinueRun_ID
            );
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.None, SelectKey = EKey.F6 },
                m_Hwnd,
                HotKeyManager.StepRun_ID
            );
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.None, SelectKey = EKey.F8 },
                m_Hwnd,
                HotKeyManager.ScreenCapture_ID
            );
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.Ctrl, SelectKey = EKey.E },
                m_Hwnd,
                HotKeyManager.EditTemplate_ID
            );
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.None, SelectKey = EKey.F9 },
                m_Hwnd,
                HotKeyManager.Help_ID
            );
            HotKeyHelper.RegisterHotKey(
                new HotKeyModel() { SelectType = EType.None, SelectKey = EKey.Escape },
                m_Hwnd,
                HotKeyManager.StopProcess_ID
            );
        }

        public void UnregisterHotKey()
        {
            IntPtr m_Hwnd = ((HwndSource)PresentationSource.FromVisual(MainView.Ins)).Handle;
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.SaveTemplate_ID);
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.OpenTemplate_ID);
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.OpenDeviceParam_ID);
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.ContinueRun_ID);
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.StepRun_ID);
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.ScreenCapture_ID);
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.EditTemplate_ID);
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.Help_ID);
            HotKeyHelper.UnregisterHotKey(m_Hwnd, HotKeyManager.StopProcess_ID);
        }

        private IntPtr WndProc(
            IntPtr hWnd,
            int msg,
            IntPtr wideParam,
            IntPtr longParam,
            ref bool handled
        )
        {
            switch (msg)
            {
                case HotKeyManager.WM_HOTKEY:
                    switch (wideParam.ToInt32())
                    {
                        case HotKeyManager.SaveTemplate_ID:
                            if (RightControl.Ins.Save)
                            {
                                NavOperateCommand.Execute("Save");
                            }
                            break;
                        case HotKeyManager.OpenTemplate_ID:
                            if (RightControl.Ins.Open)
                            {
                                NavOperateCommand.Execute("Open");
                            }
                            break;
                        case HotKeyManager.OpenDeviceParam_ID:
                            break;
                        case HotKeyManager.ContinueRun_ID:
                            Solution.Ins.CurrentProject.ContinueRunFlag = true;
                            Solution.Ins.CurrentProject.Breakpoint.Set();
                            break;
                        case HotKeyManager.StepRun_ID:
                            Solution.Ins.CurrentProject.Breakpoint.Set();
                            break;
                        case HotKeyManager.ScreenCapture_ID:
                            break;
                        case HotKeyManager.EditTemplate_ID:
                            break;
                        case HotKeyManager.Help_ID:
                            HelpDocumentCommand.Execute(1);
                            break;
                        case HotKeyManager.StopProcess_ID:
                            if (ProcessView.Ins.moduleTree.SelectedItem == null)
                                return IntPtr.Zero;
                            ModuleNode node = (
                                ProcessView.Ins.moduleTree.SelectedItem as ModuleNode
                            );
                            if (node == null)
                                return IntPtr.Zero;
                            Solution.Ins.CurrentProject.CloseModuleByName(node.DisplayName);
                            break;
                        default:
                            break;
                    }
                    handled = true;
                    break;
            }
            return IntPtr.Zero;
        }

        #endregion

        #region VisibleOrHideView
        public static LayoutDocument LayoutDocument_Vision = new LayoutDocument
        {
            Title = Resource.Dock_Vision,
            CanClose = false,
            ContentId = "Vision",
            Content = VisionView.Ins
        };

        public static LayoutDocument LayoutDocument_UIDesign = new LayoutDocument
        {
            Title = "主界面",
            CanClose = false,
            ContentId = "UIDesign",
            Content = UIDisplayView.Ins
        };
        private bool LayoutActive = true;

        public void LayoutStatusChanged()
        {
            LayoutActive = false;
            IsCheckedTool = GetLayoutStatus("Tool");
            IsCheckedProcess = GetLayoutStatus("Process");
            IsCheckedLog = GetLayoutStatus("Log");
            IsCheckedData = GetLayoutStatus("Data");
            IsCheckedModuleOut = GetLayoutStatus("ModuleOut");
            IsCheckedDeviceState = GetLayoutStatus("DeviceState");
            LayoutActive = true;
        }

        public bool GetLayoutStatus(string contentId)
        {
            if (DockView.Ins == null)
                return false;
            var toolWindow1 = DockView.Ins.dockManager.Layout
                .Descendents()
                .OfType<LayoutAnchorable>()
                .Single(a => a.ContentId == contentId);
            if (toolWindow1.IsHidden)
            {
                return false;
            }
            else
            {
                return true;
            }
        }

        public void VisibleOrHideView(
            bool isChecked,
            string contentId,
            string typeOfLayout = "LayoutAnchorable"
        )
        {
            if (DockView.Ins == null)
                return;
            if (typeOfLayout == "LayoutAnchorable")
            {
                var toolWindow1 = DockView.Ins.dockManager.Layout
                    .Descendents()
                    .OfType<LayoutAnchorable>()
                    .Single(a => a.ContentId == contentId);
                if (isChecked == true)
                {
                    if (toolWindow1.IsHidden)
                    {
                        toolWindow1.Show();
                    }
                    if (LayoutActive)
                    {
                        toolWindow1.IsActive = true;
                    }
                }
                else
                {
                    if (toolWindow1.IsVisible)
                    {
                        toolWindow1.Hide();
                    }
                    else if (toolWindow1.IsHidden) { }
                    else
                    {
                        toolWindow1.AddToLayout(
                            DockView.Ins.dockManager,
                            AnchorableShowStrategy.Bottom | AnchorableShowStrategy.Most
                        );
                    }
                }
            }
            else if (typeOfLayout == "LayoutDocument")
            {
                try
                {
                    var layoutDocumentPaneGroup = DockView.Ins.dockManager.Layout
                        .Descendents()
                        .OfType<LayoutDocumentPaneGroup>()
                        .FirstOrDefault();
                    if (layoutDocumentPaneGroup != null)
                    {
                        LayoutDocumentPane layoutDocumentPane = new LayoutDocumentPane();
                        LayoutDocument item = new LayoutDocument();

                        if (contentId == "UIDesign")
                        {
                            item = MainViewModel.LayoutDocument_UIDesign;
                            if (layoutDocumentPaneGroup.Children.Count < 2)
                            {
                                layoutDocumentPaneGroup.Children.Add(new LayoutDocumentPane());
                            }
                            layoutDocumentPane = (LayoutDocumentPane)
                                layoutDocumentPaneGroup.Children[1];
                        }
                        else if (contentId == "Vision")
                        {
                            item = LayoutDocument_Vision;
                            if (layoutDocumentPaneGroup.Children.Count < 1)
                            {
                                layoutDocumentPaneGroup.Children.Add(new LayoutDocumentPane());
                            }
                            layoutDocumentPane = (LayoutDocumentPane)
                                layoutDocumentPaneGroup.Children[0];
                        }
                        if (isChecked)
                        {
                            if (!layoutDocumentPane.Children.Contains(item))
                            {
                                layoutDocumentPane.Children.Add(item);
                            }
                        }
                        else if (layoutDocumentPane.Children.Contains(item))
                        {
                            layoutDocumentPane.Children.Clear();
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.GetExceptionMsg(ex, "", true);
                }
            }
        }
        #endregion

        #endregion
    }
}
