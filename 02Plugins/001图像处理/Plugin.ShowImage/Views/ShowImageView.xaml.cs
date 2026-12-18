using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.ShowImage.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class ShowImageView : ModuleViewBase
    {
        public ShowImageView()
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
