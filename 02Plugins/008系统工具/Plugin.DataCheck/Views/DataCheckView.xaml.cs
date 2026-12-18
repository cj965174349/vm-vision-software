using System.Windows;
using VM.Start.Core;

namespace Plugin.DataCheck.Views
{
    /// <summary>
    /// DataCheckView.xaml 的交互逻辑
    /// </summary>
    public partial class DataCheckView : ModuleViewBase
    {
        public DataCheckView()
        {
            InitializeComponent();
        }
        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {

        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }

}
