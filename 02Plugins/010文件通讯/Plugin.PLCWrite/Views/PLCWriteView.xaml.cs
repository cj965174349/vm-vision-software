using System.Windows;
using VM.Start.Core;

namespace Plugin.PLCWrite.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class PLCWriteView : ModuleViewBase
    {
        public PLCWriteView()
        {
            InitializeComponent();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

    }

}
