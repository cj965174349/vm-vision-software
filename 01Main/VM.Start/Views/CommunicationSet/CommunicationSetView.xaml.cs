using System;
using MahApps.Metro.Controls;
using System.ComponentModel;
using System.Windows;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.ViewModels;

namespace VM.Start.Views
{
    /// <summary>
    /// SystemParamView.xaml 的交互逻辑
    /// </summary>
    public partial class CommunicationSetView : MetroWindow
    {
        #region Singleton
        private static CommunicationSetView _instance = new CommunicationSetView();

        public CommunicationSetView()
        {
            InitializeComponent();
            this.DataContext = CommunicationSetViewModel.Ins;

            this.Loaded += ((sender, args) => { CommunicationSetViewModel.Ins.Onload(); });
        }
        public static CommunicationSetView Ins => _instance;

        #endregion

        #region Method

        public bool IsClosed { get; set; } = true;

        protected override void OnClosing(CancelEventArgs e)
        {
            EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
            e.Cancel = true;  // cancels the window close
            IsClosed = true;
            this.Hide();      // Programmatically hides the window
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {           
            this.Close();
        }
        #endregion

        private void CommunicationSetView_OnActivated(object sender, EventArgs e)
        {
        }
    }
}
