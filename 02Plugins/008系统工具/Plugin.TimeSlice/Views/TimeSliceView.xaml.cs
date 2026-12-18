using System.Windows;
using VM.Start.Core;

namespace Plugin.TimeSlice.Views
{
    /// <summary>
    /// TimeSliceView.xaml 的交互逻辑
    /// </summary>
    public partial class TimeSliceView : ModuleViewBase
    {
        public TimeSliceView()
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
