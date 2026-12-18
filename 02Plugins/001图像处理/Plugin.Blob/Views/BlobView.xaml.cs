using System.Windows;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.Blob.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class BlobView : ModuleViewBase
    {
        public BlobView()
        {
            InitializeComponent();
            // 与 MeasureRect / YoloCls / PerProcessing 等模块保持一致：构造期就把
            // Halcon 控件挂到宿主。否则 DataContext 绑定在 Loaded 之前触发显示逻辑时
            // mWindowH 仍为 null，图像会被送进主界面/游离控件，模块窗口就是黑屏。
            if (mWindowH == null)
            {
                mWindowH = new VMHWindowControl();
                if (winFormHost != null)
                {
                    winFormHost.Child = mWindowH;
                }
            }
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
        
    }
}
