using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.ScanEdge.Views
{
    /// <summary>
    /// DataCheckView.xaml 的交互逻辑
    /// </summary>
    public partial class ScanEdgeView : ModuleViewBase
    {
        public ScanEdgeView()
        {
            InitializeComponent();
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void ScanEdgeView_OnLoaded(object sender, RoutedEventArgs e)
        {
            if (mWindowH == null)
            {
                mWindowH = new VMHWindowControl();
                winFormHost.Child = mWindowH;
            }
        }
    }
}