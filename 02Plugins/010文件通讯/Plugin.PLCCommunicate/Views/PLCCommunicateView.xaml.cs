using Plugin.PLCCommunicate.ViewModels;
using System;
using System.Windows;
using VM.Start.Core;

namespace Plugin.PLCCommunicate.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class PLCCommunicateView : ModuleViewBase
    {
        public PLCCommunicateView()
        {
            InitializeComponent();
        }
        PlcCommunicateViewModel viewModel2;
        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {
            InitData();
        }
        private void ModuleViewBase_Activated(object sender, EventArgs e)
        {
            InitData();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
        #region Method
        private void InitData()
        {
            var viewModel1 = DataContext as PlcCommunicateViewModel;
            if (viewModel1 == null) return;
        }
        #endregion

    }

}
