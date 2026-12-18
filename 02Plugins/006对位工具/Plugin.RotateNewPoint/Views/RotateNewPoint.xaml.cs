using System.Windows;
using VM.Start.Core;

namespace Plugin.RotateNewPoint.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class RotateNewPointView : ModuleViewBase
    {
        public RotateNewPointView()
        {
            InitializeComponent();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
