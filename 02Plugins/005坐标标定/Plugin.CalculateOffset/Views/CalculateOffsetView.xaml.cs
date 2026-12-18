using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.CalculateOffset.Views
{
    /// <summary>
    /// GrabImageModuleView.xaml 的交互逻辑
    /// </summary>
    public partial class CalculateOffsetView : ModuleViewBase
    {
        public CalculateOffsetView()
        {
            InitializeComponent();
            // 2. 【关键修改】在这里立即初始化 mWindowH   26年6月17日
            // 这样无论 ExeModule 何时调用，mWindowH 都已经存在了
            if (mWindowH == null)
            {
                mWindowH = new VMHWindowControl();
                // 确保 winFormHost 已经在 XAML 中定义并初始化，否则这里也会报空
                if (winFormHost != null)
                {
                    winFormHost.Child = mWindowH;
                }
            }
            //////////////////////////////////////////////////////////////
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {
            if (mWindowH == null)
            {
                mWindowH = new VMHWindowControl();
                winFormHost.Child = mWindowH;
            }
        }
    }

}
