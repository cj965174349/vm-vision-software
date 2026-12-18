using Plugin.PerProcessing.ViewModels;
using System.Windows;
using System.Windows.Input;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.PerProcessing.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class PerProcessingView : ModuleViewBase
    {
        public PerProcessingView()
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

        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {
            if (mWindowH == null)
            {
                mWindowH = new VMHWindowControl();
                winFormHost.Child = mWindowH;
            }
        }

        private void btnComp_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var viewModel1 = DataContext as PerProcessingViewModel;
            if (viewModel1 == null) return;
            if (viewModel1.DispImage != null && viewModel1.DispImage.IsInitialized())
                mWindowH.Image = viewModel1.DispImage;
            mWindowH.DispObj(mWindowH.Image);
        }

        private void btnComp_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            var viewModel1 = DataContext as PerProcessingViewModel;
            if (viewModel1 == null) return;
            viewModel1.ExeModule();
            if (viewModel1.m_outImage != null && viewModel1.m_outImage.IsInitialized())
                mWindowH.Image = viewModel1.m_outImage;
            mWindowH.DispObj(mWindowH.Image);
        }
    }
}
