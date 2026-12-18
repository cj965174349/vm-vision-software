using System.Windows;
using VM.Start.Core;

namespace Plugin.LoadSolution.Views
{
    /// <summary>
    ///     SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class LoadSolutionView : ModuleViewBase
    {
        public LoadSolutionView()
        {
            InitializeComponent();
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {
        }
    }
}