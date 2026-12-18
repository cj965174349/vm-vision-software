using System.Windows.Media;
using System.Windows;
using VM.Start.Common.Helper;

namespace VM.Start.Dialogs.ViewModels
{
    public class MessageViewModel : NotifyPropertyBase
    {
        #region Prop

        private string _Message;
        /// <summary>
        /// 显示内容
        /// </summary>
        public string Message
        {
            get => _Message;
            set => Set(ref _Message, value);
        }
        private string _ToolBarMsg;
        /// <summary>
        /// 工具条内容
        /// </summary>
        public string ToolBarMsg
        {
            get => _ToolBarMsg;
            set => Set(ref _ToolBarMsg, value);
        }
        private ImageSource _Icon;
        /// <summary>
        /// 图标
        /// </summary>
        public ImageSource Icon
        {
            get => _Icon;
            set => Set(ref _Icon, value);
        }
        /// <summary>
        /// Yes 按钮显示状态
        /// </summary>
        
        private Visibility _YesVisibility = Visibility.Collapsed;
        public Visibility YesVisibility
        {
            get => _YesVisibility;
            set=>Set(ref _YesVisibility, value);
        }
        /// <summary>
        /// No 按钮显示状态
        /// </summary>
        private Visibility _NoVisibility = Visibility.Collapsed;

        public Visibility NoVisibility
        {
            get => _NoVisibility;
            set => Set(ref _NoVisibility, value);
        }
        
        private Visibility _ConfirmVisibility = Visibility.Visible;
        /// <summary>
        /// 确认按钮显示状态
        /// </summary>
        public Visibility ConfirmVisibility
        {
            get => _ConfirmVisibility;
            set => Set(ref _ConfirmVisibility, value);
        }
        private Visibility _CancelVisibility = Visibility.Collapsed;
        /// <summary>
        /// 取消按钮显示状态
        /// </summary>
        public Visibility CancelVisibility
        {
            get => _CancelVisibility;
            set => Set(ref _CancelVisibility, value);
        }
        private bool _IsCloseButtonEnabled = true;
        /// <summary>
        /// 关闭按钮使能
        /// </summary>
        public bool IsCloseButtonEnabled
        {
            get => _IsCloseButtonEnabled;
            set => Set(ref _IsCloseButtonEnabled, value);
        }
        private bool _IsMinButtonEnabled = true;
        /// <summary>
        /// 最小化按钮使能
        /// </summary>
        public bool IsMinButtonEnabled
        {
            get => _IsMinButtonEnabled;
            set => Set(ref _IsMinButtonEnabled, value);
        }


        #endregion
    }
}
