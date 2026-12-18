using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.YoloCls.Views
{
    /// <summary>
    /// DataCheckView.xaml 的交互逻辑
    /// </summary>
    public partial class YoloClsView : ModuleViewBase
    {
        public YoloClsView()
        {
            InitializeComponent();
        }

        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {
            if (mWindowH != null) return;
            mWindowH = new VMHWindowControl();
            winFormHost.Child = mWindowH;
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}