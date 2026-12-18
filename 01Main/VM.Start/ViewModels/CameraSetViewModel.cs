using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;
using EventMgrLib;
using VM.Start.Common.Enums;
using VM.Start.Common.Extension;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.Services;
using VM.Start.Views;

namespace VM.Start.ViewModels
{
    [Serializable]
    public class CameraSetViewModel : NotifyPropertyBase
    {
        #region Singleton

        //private static readonly CameraSetViewModel _instance = new CameraSetViewModel();

        private CameraSetViewModel()
        {
            Timer_ContinuousAcq = new Timer();
            Timer_ContinuousAcq.Interval = 100;
            Timer_ContinuousAcq.Tick += ContinuousAcqMethod;
        }


        public static CameraSetViewModel Ins => Solution.Ins.CameraSetViewModel ??
                                                (Solution.Ins.CameraSetViewModel = new CameraSetViewModel());

        #endregion

        #region Prop

        /// <summary>
        /// 单次采集等待相机回图的超时（毫秒）。超时只提示、不弹框、不阻塞界面。
        /// </summary>
        private const int SingleAcqTimeoutMs = 3000;

        [NonSerialized] private int _SelectedIndex;

        public int SelectedIndex
        {
            get => _SelectedIndex;
            set
            {
                _SelectedIndex = value;
                RaisePropertyChanged();
            }
        }

        [NonSerialized] public Timer Timer_ContinuousAcq;

        /// <summary>启动连续采集时锁定的相机，避免切换相机后残留的 Tick 采到新相机</summary>
        [NonSerialized] private CameraBase _continuousCamera;

        /// <summary>相机列表</summary>
        public ObservableCollection<CameraBase> CameraModels { get; set; } = new ObservableCollection<CameraBase>();

        private CameraBase _SelectedCameraModel;

        public CameraBase SelectedCameraModel
        {
            get => _SelectedCameraModel;
            set
            {
                if (!ReferenceEquals(_SelectedCameraModel, value))
                {
                    // 连续采集定时器是全局唯一的，Tick 回调里直接用 SelectedCameraModel 取图。
                    // 换相机时必须停掉：否则按钮一直是「停止采集」，而且定时器会立刻
                    // 改用新选中的相机采集（可能未连接 / 未配置触发模式）。
                    StopContinuousAcq();
                }
                _SelectedCameraModel = value;
                RaisePropertyChanged();
            }
        }

        private List<string> _CameraTypes = PluginService.PluginDic_Camera.Keys.ToList();

        public List<string> CameraTypes
        {
            get => _CameraTypes;
            set => _CameraTypes = value;
        }

        private string _SelectedCameraType;

        public string SelectedCameraType
        {
            get => _SelectedCameraType;
            set => _SelectedCameraType = value;
        }

        private List<CameraInfoModel> _CameraNos = new List<CameraInfoModel>();

        public List<CameraInfoModel> CameraNos
        {
            get => _CameraNos;
            set => _CameraNos = value;
        }

        private CameraInfoModel _CameraNo = new CameraInfoModel();

        public CameraInfoModel CameraNo
        {
            get => _CameraNo;
            set => _CameraNo = value;
        }
        
        public bool IsTimerRunning
        {
            get => Timer_ContinuousAcq != null && Timer_ContinuousAcq.Enabled;
            set
            {
                if (Timer_ContinuousAcq == null) return;
                if (value)
                {
                    if (!Timer_ContinuousAcq.Enabled)
                    {
                        Timer_ContinuousAcq.Start();
                    }
                }
                else
                {
                    if (Timer_ContinuousAcq.Enabled)
                    {
                        Timer_ContinuousAcq.Stop();
                    }
                }
                RaisePropertyChanged();
            }
        }
        

        #endregion

        #region Command

        [NonSerialized] private CommandBase _DataOperateCommand;

        public CommandBase DataOperateCommand
        {
            get
            {
                if (_DataOperateCommand == null)
                {
                    _DataOperateCommand = new CommandBase((obj) =>
                    {
                        switch (obj)
                        {
                            case "Add":
                                try
                                {
                                    if (CameraSetView.Ins.cmbCameraNo.SelectedIndex == -1) return;
                                    int index = CameraModels.FindIndex(c =>
                                        c.SerialNo == CameraSetView.Ins.cmbCameraNo.SelectedValue.ToString());
                                    if (index >= 0)
                                    {
                                        MessageView.Ins.MessageBoxShow("该设备已经添加列表!");
                                        return;
                                    }

                                    //根据选中的插件 new一个 模块
                                    PluginsInfo m_PluginsInfo =
                                        PluginService.PluginDic_Camera[
                                            CameraTypes[CameraSetView.Ins.cmbCameraType.SelectedIndex]];
                                    CameraBase module = (CameraBase)Activator.CreateInstance(m_PluginsInfo.ModuleType);

                                    //确定新模块的不重名名称
                                    if (CameraModels != null)
                                    {
                                        if (CameraModels.Count > 0)
                                        {
                                            List<string> nameList = CameraModels.Select(c => c.CameraNo).ToList();
                                            while (true)
                                            {
                                                if (!nameList.Contains("Dev" + CameraBase.LastNo))
                                                {
                                                    break; //没有重名就跳出循环
                                                }

                                                CameraBase.LastNo++;
                                            }
                                        }
                                        else
                                        {
                                            CameraBase.LastNo++;
                                        }
                                    }

                                    module.CameraNo = "Dev" + CameraBase.LastNo;
                                    var cameraInfo = CameraSetView.Ins.cmbCameraNo.SelectedItem as CameraInfoModel;
                                    if (cameraInfo != null)
                                    {
                                        module.SerialNo = cameraInfo.SerialNO;
                                        module.CameraType = m_PluginsInfo.ModuleName;
                                        module.Remarks = $"{m_PluginsInfo.ModuleName}_{module.SerialNo}";
                                        module.ExtInfo = cameraInfo.ExtInfo;
                                        CameraModels.Add(module);
                                        EventMgr.Ins.GetEvent<AddCameraEvent>().Publish(new AddCameraEventParamModel()
                                            { Camera = module, OperateType = eOperateType.Add });
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Logger.GetExceptionMsg(ex);
                                }

                                break;
                            case "Delete":
                                if (SelectedCameraModel == null) return;
                                CameraModels.Remove(SelectedCameraModel);
                                break;
                            case "Modify":
                                break;

                            default:
                                break;
                        }

                        SelectedIndex = CameraModels.Count - 1;
                        EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
                    });
                }

                return _DataOperateCommand;
            }
        }

        [NonSerialized] private CommandBase _ButtonOperateCommand;

        public CommandBase ButtonOperateCommand
        {
            get
            {
                if (_ButtonOperateCommand == null)
                {
                    _ButtonOperateCommand = new CommandBase((obj) =>
                    {
                        switch (obj)
                        {
                            case "Connect":
                                if (SelectedCameraModel == null) return;
                                SelectedCameraModel.ConnectDev();
                                break;
                            case "Disconnect":
                                if (SelectedCameraModel == null) return;
                                SelectedCameraModel.DisConnectDev();
                                break;
                            case "SingleAcq":
                                {
                                    // 锁住本次要采的相机：原来 Task 内部反复读 SelectedCameraModel，
                                    // 这期间用户切了选中项，就会采到另一台相机、把图显示到当前界面。
                                    var cam = SelectedCameraModel;
                                    if (cam == null || !cam.Connected) return;

                                    // 单次采集必须放后台线程（CaptureImage + WaitOne 会阻塞 UI），
                                    // 但后台线程绝不能碰 UI：
                                    // 原来这里直接写 CameraSetView.Ins.mWindowH.Image ——
                                    // 该控件是 WinForms 的 VMHWindowControl，Image 的 setter 内部要
                                    // this.Invoke 回 UI 线程，句柄未创建 / 已释放 / UI 正忙时直接抛
                                    // InvalidOperationException / ObjectDisposedException。
                                    // 而 Task.Run 既没有 try/catch，也没人 await 或读 Exception，
                                    // 异常就成了「未观察的 Task 异常」，直到 GC 回收该 Task 才由终结器
                                    // 线程重新抛出 → 现场看到「点单次采集弹程序异常」。
                                    // 这也解释了为什么时好时坏、且「之前是好的」：抛不抛取决于那一刻
                                    // 窗口句柄与 UI 线程状态，跟采集本身没关系。
                                    // 连续采集不受影响，因为它是 WinForms Timer 的 Tick，本来就在 UI 线程。
                                    Task.Run(() =>
                                    {
                                        try
                                        {
                                            cam.SetExposureTime(cam.ExposeTime);
                                            cam.SetGain(cam.Gain);
                                            cam.EventWait.Reset();
                                            cam.CaptureImage(false);

                                            // WaitOne() 无超时：相机软触发没回图时会永久挂住线程池线程，
                                            // 每点一次多泄一个线程。加超时并明确提示「没收到图」。
                                            if (!cam.EventWait.WaitOne(SingleAcqTimeoutMs))
                                            {
                                                Logger.AddLog(
                                                    $"相机[{cam.CameraNo}]单次采集超时：{SingleAcqTimeoutMs}ms 内未收到图像，" +
                                                    "请检查触发模式 / 曝光 / 连接状态。",
                                                    eMsgType.Warn
                                                );
                                                return;
                                            }

                                            if (cam.Image == null || !cam.Image.IsInitialized())
                                                return;

                                            // 先复制一份再投递：相机下一帧会覆盖 cam.Image
                                            var image = new HalconDotNet.HImage(cam.Image);
                                            var dispatcher = System.Windows.Application.Current?.Dispatcher;
                                            if (dispatcher == null)
                                            {
                                                image.Dispose();
                                                return;
                                            }

                                            dispatcher.BeginInvoke(new Action(() =>
                                            {
                                                try
                                                {
                                                    var window = CameraSetView.Ins?.mWindowH;
                                                    // 窗口已关/控件已释放：没人显示，直接释放图像
                                                    if (window == null || window.IsDisposed || window.Disposing)
                                                    {
                                                        image.Dispose();
                                                        return;
                                                    }
                                                    // 已在 UI 线程，setter 走 else 分支，不再跨线程 Invoke
                                                    window.Image = image;
                                                }
                                                catch (Exception ex)
                                                {
                                                    Logger.GetExceptionMsg(ex);
                                                }
                                            }));
                                        }
                                        catch (Exception ex)
                                        {
                                            // 相机 SDK 报错（设备被占用 / 取图失败等）只记录，不弹窗、不外泄
                                            Logger.GetExceptionMsg(ex);
                                        }
                                    });
                                }
                                break;
                            case "ContinuousAcq":
                                if (SelectedCameraModel == null) return;

                                SelectedCameraModel.SetExposureTime(SelectedCameraModel.ExposeTime);
                                SelectedCameraModel.SetGain(SelectedCameraModel.Gain);
                                IsTimerRunning = !IsTimerRunning;
                                // 记录本次连续采集对应的相机，Tick 只采这一台
                                _continuousCamera = IsTimerRunning ? SelectedCameraModel : null;
                                break;
                            default:
                                break;
                        }
                    });
                }

                return _ButtonOperateCommand;
            }
        }
        
        
        

        [NonSerialized] private CommandBase _ActivatedCommand;

        public CommandBase ActivatedCommand
        {
            get
            {
                if (_ActivatedCommand == null)
                {
                    _ActivatedCommand = new CommandBase((obj) =>
                    {
                        if (CameraSetView.Ins.IsClosed)
                        {
                            CameraSetView.Ins.IsClosed = false;
                        }
                    });
                }

                return _ActivatedCommand;
            }
        }

        [NonSerialized] private CommandBase _ConfirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                if (_ConfirmCommand == null)
                {
                    _ConfirmCommand = new CommandBase((obj) => { 
                        CameraSetView.Ins.Close();
                    });
                }

                return _ConfirmCommand;
            }
        }

        #endregion

        #region Method

        /// <summary>
        /// 停止连续采集并刷新按钮状态（切换相机 / 关闭窗口时调用，可重复调用）。
        /// </summary>
        public void StopContinuousAcq()
        {
            _continuousCamera = null;
            if (Timer_ContinuousAcq != null && Timer_ContinuousAcq.Enabled)
            {
                Timer_ContinuousAcq.Stop();
                RaisePropertyChanged(nameof(IsTimerRunning));
            }
        }

        private void ContinuousAcqMethod(object sender, EventArgs e)
        {
            try
            {
                // 用启动连续采集时锁定的相机，避免切换选中项后残留的 Tick 误采新相机
                CameraBase cam = _continuousCamera ?? SelectedCameraModel;
                if (cam == null) return;

                cam.CaptureImage(false);
                if (cam.Image != null && cam.Image.IsInitialized())
                {
                    // 走控件层入口：不做 fit（保留缩放视图），但同步图像尺寸，
                    // 这样中心十字 / 图像信息条在每帧重绘后都能自动补回来。
                    var window = CameraSetView.Ins?.mWindowH;
                    if (window != null)
                    {
                        window.DisplayImageWithoutFit(new HalconDotNet.HImage(cam.Image));
                    }
                    // CameraSetView.Ins.mWindowH.WindowH._hWndControl.ZoomImage(2);
                }
            }
            catch (Exception ex)
            {
                // Timer.Tick 里的异常会直接冒到 DispatcherUnhandledException（弹「程序异常」），
                // 相机断线/取图失败时不该把整个界面炸掉：记日志并停掉连续采集。
                Logger.GetExceptionMsg(ex);
                try { StopContinuousAcq(); } catch { }
            }
        }

        [OnDeserialized()]
        internal void OnDeserializedMethod(StreamingContext context)
        {
            Timer_ContinuousAcq = new Timer();
            Timer_ContinuousAcq.Interval = 100;
            Timer_ContinuousAcq.Tick += ContinuousAcqMethod;
        }

        #endregion
    }
}