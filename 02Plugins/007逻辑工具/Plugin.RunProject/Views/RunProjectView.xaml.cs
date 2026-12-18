using Plugin.RunProject.ViewModels;
using System.Windows;
using VM.Start.Common.Provide;
using VM.Start.Core;

namespace Plugin.RunProject.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class RunProjectView : ModuleViewBase
    {
        public RunProjectView()
        {
            InitializeComponent();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {
            var viewModel = DataContext as RunProjectViewModel;
            if (viewModel == null) return;
            viewModel.InitDataSource();
            Logger.AddLog("Load");
        }        

        //public VMHWindowControl mWindowH;
        //AssignmentStrView viewModel;
        //private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        //{
        //    if (mWindowH == null)
        //    {
        //        mWindowH = new VMHWindowControl();
        //        winFormHost.Child = mWindowH;
        //    }
        //}
    }
}
