using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.CRCode.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class QRCodeView : ModuleViewBase
    {
        public QRCodeView()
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
