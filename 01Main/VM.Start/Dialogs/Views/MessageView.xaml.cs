using MahApps.Metro.Controls;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using VM.Start.Common.Enums;
using VM.Start.Dialogs.ViewModels;
using VM.Start.Localization;
using System.Windows.Threading;


namespace VM.Start.Dialogs.Views
{
    /// <summary>
    /// MessageView.xaml 的交互逻辑
    /// </summary>
    public partial class MessageView : MetroWindow
    {
        /// <summary>
        /// /////////////////////////////////
        /// </summary>
        // 1. 定义成员变量
        private DispatcherTimer _longPressTimer;
        private bool _isMouseDown = false;
        private const int LongPressDuration = 2000; // 长按时间，单位毫秒（2秒）
        /// <summary>
        /// ////////////////////////////////
        /// </summary>
        public MessageView()
        {
            InitializeComponent();
            DataContext = new MessageViewModel();

            // 2. 初始化计时器
            _longPressTimer = new DispatcherTimer();
            _longPressTimer.Interval = TimeSpan.FromMilliseconds(LongPressDuration);
            _longPressTimer.Tick += (s, e) =>
            {
                _longPressTimer.Stop();
                if (_isMouseDown) // 确保鼠标依然处于按下状态
                {
                    // 执行原本的确认逻辑
                    btnConfirm_Click(this, null);
                }
            };
        }

        private static MessageView _instance;

        public static MessageView Ins
        {
            get
            {
                Application.Current.Dispatcher.Invoke(() => { _instance = new MessageView(); });
                return _instance;
            }
        }

        public MessageBoxResult MessageBoxResult { get; set; }

        private MessageBoxButton _MessageBoxButton;

        public void MessageBoxShow(string msg, eMsgType msgType = eMsgType.Info,
            MessageBoxButton messageBoxButton = MessageBoxButton.OK, bool allowClose = true)
        {
            Application.Current.Dispatcher.Invoke(new Action(() =>
            {
                try
                {
                    var vm = DataContext as MessageViewModel;
                    if (allowClose == false)
                    {
                        vm.ConfirmVisibility = Visibility.Collapsed;
                        vm.IsCloseButtonEnabled = false;
                        vm.IsMinButtonEnabled = false;
                    }

                    _MessageBoxButton = messageBoxButton;
                    vm.Message = msg;
                    this.Topmost = true;
                    switch (messageBoxButton)
                    {
                        case MessageBoxButton.OK:
                            vm.ConfirmVisibility = Visibility.Visible;
                            vm.CancelVisibility = Visibility.Hidden;
                            vm.YesVisibility= Visibility.Collapsed;
                            vm.NoVisibility = Visibility.Collapsed;
                            break;
                        case MessageBoxButton.OKCancel:
                            vm.ConfirmVisibility = Visibility.Visible;
                            vm.CancelVisibility = Visibility.Visible;
                            vm.YesVisibility= Visibility.Collapsed;
                            vm.NoVisibility = Visibility.Collapsed;
                            break;
                        case MessageBoxButton.YesNoCancel:
                            vm.ConfirmVisibility = Visibility.Collapsed;
                            vm.CancelVisibility = Visibility.Visible;
                            vm.YesVisibility= Visibility.Visible;
                            vm.NoVisibility = Visibility.Visible;                 
                            break;
                        case MessageBoxButton.YesNo:
                            vm.ConfirmVisibility = Visibility.Collapsed;
                            vm.CancelVisibility = Visibility.Collapsed;
                            vm.YesVisibility= Visibility.Visible;
                            vm.NoVisibility = Visibility.Visible;  
                            break;
                        default:
                            break;
                    }

                    switch (msgType)
                    {
                        case eMsgType.Info:
                            vm.ToolBarMsg = Resource.Info;
                            vm.Icon = new BitmapImage(new Uri(@"/Assets/Images/Info.png", UriKind.Relative));
                            break;
                        case eMsgType.Warn:
                            vm.ToolBarMsg = Resource.Warn;
                            vm.Icon = new BitmapImage(new Uri(@"/Assets/Images/Warn.png", UriKind.Relative));
                            break;
                        case eMsgType.Error:
                            vm.ToolBarMsg = Resource.Error;
                            vm.Icon = new BitmapImage(new Uri(@"/Assets/Images/Error.png", UriKind.Relative));
                            break;
                        default:
                            break;
                    }

                    ShowDialog();
                }
                catch (Exception ex)
                {
                }
            }));

        }

        private void btnConfirm_Click(object sender, RoutedEventArgs e)
        {
            switch (_MessageBoxButton)
            {
                case MessageBoxButton.OK:
                    this.DialogResult = true;
                    this.Tag = System.Windows.Forms.DialogResult.OK;
                    break;
                case MessageBoxButton.OKCancel:
                    this.DialogResult = true;
                    this.Tag = System.Windows.Forms.DialogResult.OK;
                    break;
                case MessageBoxButton.YesNoCancel:
                    this.DialogResult = true;
                    this.Tag = System.Windows.Forms.DialogResult.Yes;
                    break;
                case MessageBoxButton.YesNo:
                    this.DialogResult = true;
                    this.Tag = System.Windows.Forms.DialogResult.Yes;
                    break;
                default:
                    break;
            }
            this.MessageBoxResult = MessageBoxResult.OK;
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            switch (_MessageBoxButton)
            {
                case MessageBoxButton.OK:
                    this.DialogResult = false;
                    break;
                case MessageBoxButton.OKCancel:
                    this.DialogResult = false;
                 
                    break;
                case MessageBoxButton.YesNoCancel:
                    this.DialogResult = false;
                    break;
                case MessageBoxButton.YesNo:
                    this.DialogResult = false;
                    break;
                default:
                    break;
            }
            this.MessageBoxResult = MessageBoxResult.Cancel;
        }

        private void btnNo_Click(object sender, RoutedEventArgs e)
        {
            switch (_MessageBoxButton)
            {
                case MessageBoxButton.OK:
                    this.DialogResult = false;
                    break;
                case MessageBoxButton.OKCancel:
                    this.DialogResult = false;
                    break;
                case MessageBoxButton.YesNoCancel:
                    this.DialogResult = false;
                    break;
                case MessageBoxButton.YesNo:
                    this.DialogResult = false;
                    break;
                default:
                    break;
            }
            this.MessageBoxResult = MessageBoxResult.No;
        }

        private void MetroWindow_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                btnConfirm_Click(null, null);
            }
            else if (e.Key == Key.Escape)
            {
                btnCancel_Click(null, null);
            }
        }


        private void btnYes_Click(object sender, RoutedEventArgs e)
        {
            switch (_MessageBoxButton)
            {
                case MessageBoxButton.OK:
                    this.DialogResult = true;
                    break;
                case MessageBoxButton.OKCancel:
                    this.DialogResult = true;
                    break;
                case MessageBoxButton.YesNoCancel:
                    this.DialogResult = true;
                    break;
                case MessageBoxButton.YesNo:
                    this.DialogResult = true;
                    break;
                default:
                    break;
            }
            this.MessageBoxResult = MessageBoxResult.Yes;
        }

        /// <summary>
        /// 强制关闭当前的 MessageView 实例（如果存在）
        /// </summary>
        public static void CloseCurrent()
        {
            // 在UI线程上执行
            Application.Current.Dispatcher.Invoke(() =>
            {
                // 如果实例存在且处于显示状态，则关闭它
                if (_instance != null && _instance.IsLoaded)
                {
                    // 设置 DialogResult 为 false，确保 ShowDialog() 返回
                    _instance.DialogResult = false;
                    // 隐藏窗口
                    _instance.Hide();
                    // 或者使用 Close()，但 Hide() 更安全，避免对象被销毁无法再次显示
                }
            });
        }
       
        // 3. 鼠标按下事件：启动计时器
        private void btnConfirm_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            _isMouseDown = true;
            _longPressTimer.Start();
        }

        // 4. 鼠标松开事件：停止计时器（防止误触发）
        private void btnConfirm_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            _isMouseDown = false;
            _longPressTimer.Stop();
        }

        // ... 原有的 btnConfirm_Click, btnCancel_Click 等方法保持不变 ...
    }
}
