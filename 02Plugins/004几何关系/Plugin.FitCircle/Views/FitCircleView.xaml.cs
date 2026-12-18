using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.FitCircle.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class FitCircleView : ModuleViewBase
    {
        public FitCircleView()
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
