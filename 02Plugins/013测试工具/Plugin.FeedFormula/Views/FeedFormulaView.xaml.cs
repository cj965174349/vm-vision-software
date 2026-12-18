using System.Windows;
using System.Windows.Controls;
using Plugin.FeedFormula.ViewModels;
using VM.Start.Core;

namespace Plugin.FeedFormula.Views
{

    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class FeedFormula : ModuleViewBase
    {
        public FeedFormula()
        {
            InitializeComponent();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void ComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {

        }

        private void TextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {

        }

        private void btnNewFile_Click(object sender, RoutedEventArgs e)
        {

        }

        private void btnSaveFile_Click(object sender, RoutedEventArgs e)
        {

        }

        private void ComboBox_SelectionChanged_1(object sender, SelectionChangedEventArgs e)
        {

        }
    }


}
