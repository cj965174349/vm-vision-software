using System.Windows;
using VM.Start.Core;

namespace Plugin.AssignmentStr.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class AssignmentStrView : ModuleViewBase
    {
        public AssignmentStrView()
        {
            InitializeComponent();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {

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
