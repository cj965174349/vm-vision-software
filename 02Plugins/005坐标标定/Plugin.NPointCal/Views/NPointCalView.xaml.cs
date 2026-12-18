using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.NPointCal.Views
{
    /// <summary>
    /// GrabImageModuleView.xaml 的交互逻辑
    /// </summary>
    public partial class NPointCalView : ModuleViewBase
    {
        public NPointCalView()
        {        
            InitializeComponent();
        }
        public VMHWindowControl mWindowH;
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void dg_PreviewMouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            //TextView textView = new TextView();
            //if (dg.SelectedItem == null) return;
            //textView.DataContext = this.DataContext;
            //textView.ShowDialog();
        }

        private void btnCancel(object sender, RoutedEventArgs e)
        {

        }

        private void dg1_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {

        }

        private void btn1Execute_Click(object sender, RoutedEventArgs e)
        {

        }

        private void NPointCalView_OnLoaded(object sender, RoutedEventArgs e)
        {
            if (mWindowH != null) return;
            mWindowH = new VMHWindowControl();
            winFormHost.Child = mWindowH;
        }
    }

}
