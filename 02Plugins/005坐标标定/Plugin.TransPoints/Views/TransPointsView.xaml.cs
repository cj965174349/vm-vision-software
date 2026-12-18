using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.TransPoints.Views
{
    /// <summary>
    /// GrabImageModuleView.xaml 的交互逻辑
    /// </summary>
    public partial class TransPointsView : ModuleViewBase
    {
        public TransPointsView()
        {
            InitializeComponent();
        }
        public VMHWindowControl mWindowH;
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

    }

}
