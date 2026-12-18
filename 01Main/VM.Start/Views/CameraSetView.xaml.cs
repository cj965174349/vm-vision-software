using MahApps.Metro.Controls;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using VM.Halcon;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.Services;
using VM.Start.ViewModels;

namespace VM.Start.Views
{
    /// <summary>
    /// SystemParamView.xaml 的交互逻辑
    /// </summary>
    public partial class CameraSetView : MetroWindow
    {
        #region Singleton
        private static CameraSetView _instance = new CameraSetView();

        private CameraSetView()
        {
            InitializeComponent();
        }

        public static CameraSetView Ins
        {
            get
            {
                // DataContext 必须由窗口自己保证，不能只靠打开它的地方赋值。
                // 原来只有工具栏的 "CameraSet" 分支会赋 DataContext，而设备状态里
                // 双击相机节点（DeviceStateView.Camera_MouseDoubleClick）以及
                // CameraSetViewModel 内部的 ShowDialog 都是直接调 ShowDialog()，
                // 于是「首次从设备状态进入」时 DataContext 为 null、相机列表空白；
                // 又因为本窗口 OnClosing 是 Hide 不销毁，先走过一次工具栏入口后
                // DataContext 就残留下来了，再进设备状态反而正常。
                var vm = CameraSetViewModel.Ins;
                if (!ReferenceEquals(_instance.DataContext, vm))
                    _instance.DataContext = vm;
                return _instance;
            }
        }

        #endregion

        #region Prop
        public VMHWindowControl mWindowH;
        #endregion

        #region Method

        public bool IsClosed { get; set; } = true;

        protected override void OnClosing(CancelEventArgs e)
        {
            EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
            // 统一走 ViewModel：停表的同时刷新「连续采集/停止采集」按钮状态
            CameraSetViewModel.Ins.StopContinuousAcq();
            e.Cancel = true;  // cancels the window close
            IsClosed = true;
            this.Hide();      // Programmatically hides the window
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
        private void window_Loaded(object sender, RoutedEventArgs e)
        {
            if (mWindowH == null)
            {
                mWindowH = new VMHWindowControl();
                winFormHost.Child = mWindowH;
            }
        }        
        private void cmbCameraType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cmbCameraType.SelectedIndex < 0) return;
            PluginsInfo pluginsInfo = PluginService.PluginDic_Camera[cmbCameraType.SelectedItem.ToString()];
            CameraBase module = (CameraBase)Activator.CreateInstance(pluginsInfo.ModuleType);
            CameraSetViewModel.Ins.CameraNos = module.SearchCameras();
            cmbCameraNo.ItemsSource = CameraSetViewModel.Ins.CameraNos;
            cmbCameraNo.SelectedIndex = 0;
        }
        private void dg_SelectedCellsChanged(object sender, SelectedCellsChangedEventArgs e)
        {
            if (CameraSetViewModel.Ins.SelectedCameraModel == null) return;
        }


        #endregion

    }
}
