using MahApps.Metro.Controls;
using System.Windows;
using VM.Halcon;

namespace Plugin.Matching.Views
{
    /// <summary>
    /// EditView.xaml 的交互逻辑
    /// </summary>
    public partial class EditOutSideView : MetroWindow
    {
        public EditOutSideView()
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
