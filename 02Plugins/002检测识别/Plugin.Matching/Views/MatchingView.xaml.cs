using Plugin.Matching.ViewModels;
using System;
using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.Matching.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class MatchingView : ModuleViewBase
    {
        public MatchingView()
        {
            InitializeComponent();
        }
        [NonSerialized]
        public VMHWindowControl mWindowH_Template;
        MatchingViewModel viewModel;

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

       
    }
}
