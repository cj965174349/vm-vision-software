using System.Windows;
using VM.Start.Core;

namespace Plugin.SplitString.Views
{
    /// <summary>
    /// SplitStringView.xaml 的交互逻辑
    /// </summary>
    public partial class SplitStringView : ModuleViewBase
    {
        public SplitStringView()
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
