using System;
using System.Windows;

namespace VM.Start.Dialogs.SplashScreen
{
    /// <summary>
    /// SplashScreenWindow.xaml 的交互逻辑
    /// </summary>
    public partial class SplashScreenWindow : Window
    {
        public SplashScreenWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 更新启动阶段文字（现场可据此看出卡在哪一步）
        /// </summary>
        public void SetStatus(string text)
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    Dispatcher.BeginInvoke(new Action(() => SetStatus(text)));
                    return;
                }
                if (StatusText != null) StatusText.Text = text ?? string.Empty;
                // 立刻把这一帧刷出去，避免 UI 线程随后被阻塞时文字没画出来
                try { UpdateLayout(); } catch { }
            }
            catch { }
        }
    }
}
