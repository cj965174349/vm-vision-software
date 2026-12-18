using MaterialDesignThemes.Wpf;
using System;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VM.Start.Communacation;
using VM.Start.Events;
using VM.Start.Services;
using VM.Start.ViewModels;
using VM.Start.ViewModels.Dock;

namespace VM.Start.Views.Dock
{
    /// <summary>
    /// DeviceStateView.xaml 的交互逻辑
    ///
    /// 现场问题：主界面「设备状态」面板不实时刷新（拔网线/PLC 掉线后图标还是绿的）。
    /// 原因：面板只在收到 HardwareChangedEvent 时才重建，而 PLC（ModbusTCP/MC）
    /// 的掉线/重连原来从不发这个事件；相机、运动卡、自由通讯则是发的。
    /// 现在两头都补齐：
    ///   1) CommunaBase.IsConnected 变化时发 HardwareChangedEvent（立即刷新）；
    ///   2) 面板自带 1 秒兜底校正，只改颜色不重建控件（谁漏发事件都能自愈）。
    /// </summary>
    public partial class DeviceStateView : UserControl
    {
        #region Singleton
        private static readonly DeviceStateView _instance = new DeviceStateView();

        public DeviceStateView()
        {
            InitializeComponent();
            this.DataContext = DeviceStateViewModel.Ins;
            EventMgrLib.EventMgr.Ins
                .GetEvent<HardwareChangedEvent>()
                .Subscribe(OnCommunicationChanged);

            // 兜底刷新：1 秒一轮，只比对颜色，不重建 Chip（避免闪烁、双击失效）
            _refreshTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _refreshTimer.Tick += (s, e) => SyncChipColors();

            Loaded += (s, e) =>
            {
                RebuildChips();
                _refreshTimer.Start();
            };
            Unloaded += (s, e) => _refreshTimer.Stop();
        }

        public static DeviceStateView Ins => _instance;

        #endregion

        #region Fields

        private readonly DispatcherTimer _refreshTimer;

        /// <summary>设备唯一键 → 读取「当前是否在线」的委托（兜底刷新用）</summary>
        private readonly Dictionary<string, Func<bool>> _stateGetters = new Dictionary<string, Func<bool>>();

        /// <summary>设备唯一键 → 界面上的 Chip（只改颜色，不重建）</summary>
        private readonly Dictionary<string, Chip> _chipMap = new Dictionary<string, Chip>();

        #endregion

        #region Method

        private void OnCommunicationChanged()
        {
            Common.CommonMethods.UIAsync(RebuildChips);
        }

        /// <summary>
        /// 全量重建面板。设备增删、连接状态变化时调用。
        /// 每类设备单独 try：某类集合在启动早期还没准备好，不能让整块面板空白。
        /// </summary>
        private void RebuildChips()
        {
            wrapPanel.Children.Clear();
            _stateGetters.Clear();
            _chipMap.Clear();

            try
            {
                foreach (var item in CameraSetViewModel.Ins.CameraModels)
                {
                    Chip chip = new Chip
                    {
                        Icon = "\ue66e",
                        Content = item.CameraNo,
                        IconBackground = item.Connected == true ? Brushes.Lime : Brushes.Red,
                        ToolTip = $"名称:{item.CameraNo}\r\n设备连接ID:{item.SerialNo}\r\n相机类型:{item.CameraType}\r\n备注:{item.Remarks}"
                    };
                    chip.MouseDoubleClick += Camera_MouseDoubleClick;
                    wrapPanel.Children.Add(chip);
                    AddChip("cam:" + item.CameraNo, chip, () => item.Connected == true);
                }
            }
            catch { }

            try
            {
                foreach (var item in HardwareConfigViewModel.Ins.MotionModels)
                {
                    Chip chip = new Chip
                    {
                        Icon = "\ue640",
                        Content = item.Remarks,
                        IconBackground = item.Connected == true ? Brushes.Lime : Brushes.Red,
                        ToolTip = item.Remarks + item.MotionNo
                    };
                    chip.MouseDoubleClick += Motion_MouseDoubleClick;
                    wrapPanel.Children.Add(chip);
                    AddChip("mot:" + item.MotionNo, chip, () => item.Connected == true);
                }
            }
            catch { }

            try
            {
                foreach (var item in EComManageer.GetEcomList())
                {
                    Chip chip = new Chip
                    {
                        Content = item.Key,
                        IconBackground = item.IsHasObjectConnected == true ? Brushes.Lime : Brushes.Red,
                        ToolTip = item.GetInfoStr()
                    };
                    chip.MouseDoubleClick += Communication_MouseDoubleClick;
                    wrapPanel.Children.Add(chip);
                    AddChip("com:" + item.Key, chip, () => item.IsHasObjectConnected == true);
                }
            }
            catch { }

            try
            {
                foreach (var item in Solution.Ins.EPlcManager.GetList())
                {
                    Chip chip = new Chip
                    {
                        Content = item.Key,
                        IconBackground = item.IsConnected ? Brushes.Lime : Brushes.Red,
                        ToolTip = $"{item.Ip}:{item.Port};{item.Remarks}"
                    };
                    chip.MouseDoubleClick += Communication_MouseDoubleClick;
                    wrapPanel.Children.Add(chip);
                    AddChip("plc:" + item.Key, chip, () => item.IsConnected);
                }
            }
            catch { }

            try
            {
                foreach (var item in LaserSetViewModel.Ins.LaserModels)
                {
                    Chip chip = new Chip
                    {
                        Icon = "\ue640",
                        Content = item.LaserName,
                        IconBackground = item.IsInit ? Brushes.Lime : Brushes.Red,
                        ToolTip = item.LaserName + item.LaserIndex
                    };
                    chip.MouseDoubleClick += Laser_MouseDoubleClick;
                    wrapPanel.Children.Add(chip);
                    AddChip("laser:" + item.LaserIndex, chip, () => item.IsInit);
                }
            }
            catch { }
        }

        private void AddChip(string key, Chip chip, Func<bool> isOnline)
        {
            if (key == null || _chipMap.ContainsKey(key)) return;
            _chipMap[key] = chip;
            _stateGetters[key] = isOnline;
        }

        /// <summary>
        /// 兜底校正：只比对 Chip 颜色，不一致才改，绝不重建控件。
        /// </summary>
        private void SyncChipColors()
        {
            try
            {
                if (_chipMap.Count == 0 || _chipMap.Count != CountDevices())
                {
                    RebuildChips();
                    return;
                }

                foreach (var pair in _chipMap)
                {
                    bool online;
                    try { online = _stateGetters[pair.Key](); }
                    catch { continue; }

                    Brush brush = online ? Brushes.Lime : Brushes.Red;
                    if (!Equals(pair.Value.IconBackground, brush))
                    {
                        pair.Value.IconBackground = brush;
                    }
                }
            }
            catch
            {
                // 定时刷新异常不能抛到 Dispatcher
            }
        }

        private static int CountDevices()
        {
            int count = 0;
            try { count += CameraSetViewModel.Ins.CameraModels.Count; } catch { }
            try { count += HardwareConfigViewModel.Ins.MotionModels.Count; } catch { }
            try { count += EComManageer.GetEcomList().Count; } catch { }
            try { count += Solution.Ins.EPlcManager.GetList().Count; } catch { }
            try { count += LaserSetViewModel.Ins.LaserModels.Count; } catch { }
            return count;
        }

        private void Laser_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            LaserSetView.Ins.ShowDialog();
        }

        private void Camera_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            CameraSetView.Ins.ShowDialog();
        }

        private void Motion_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            HardwareConfigView.Ins.ShowDialog();
        }

        private void Communication_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            CommunicationSetView.Ins.ShowDialog();
        }
        #endregion
    }
}
