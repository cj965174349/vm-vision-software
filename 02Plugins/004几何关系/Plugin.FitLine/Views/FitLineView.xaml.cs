using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.FitLine.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class FitLineView : ModuleViewBase
    {
        public FitLineView()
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
