using System.Windows;
using VM.Start.Core;

namespace Plugin.CreateROI.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class CreateROIView : ModuleViewBase
    {
        public CreateROIView()
        {
            InitializeComponent();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();

        }
    }
}
