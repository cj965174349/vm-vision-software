using System.Windows;
using VM.Start.Core;

namespace Plugin.SaveImage.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class SaveImageView : ModuleViewBase
    {
        public SaveImageView()
        {
            InitializeComponent();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
