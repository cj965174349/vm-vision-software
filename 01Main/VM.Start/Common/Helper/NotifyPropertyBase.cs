using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace VM.Start.Common.Helper
{
    [Serializable]
    public class NotifyPropertyBase : INotifyPropertyChanged
    {
        [field: NonSerializedAttribute()]
        public event PropertyChangedEventHandler PropertyChanged;
        public void RaisePropertyChanged([CallerMemberName] string propName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }

        /// <summary>
        /// 在 UI 线程上触发属性变更通知。
        /// 通讯、相机等状态会被后台工作线程随时改写，直接 Invoke 可能让绑定方在非 UI 线程
        /// 接收到通知，故统一投递到 Dispatcher 上（已在 UI 线程时同步执行，行为不变）。
        /// </summary>
        public static void RaisePropertyChangedOnUi(PropertyChangedEventHandler handler,
            object sender, string propName)
        {
            if (handler == null) return;
            var args = new PropertyChangedEventArgs(propName ?? string.Empty);
            try
            {
                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher != null && !dispatcher.CheckAccess())
                {
                    if (dispatcher.HasShutdownStarted) return;
                    dispatcher.BeginInvoke(new Action(() => handler(sender, args)));
                    return;
                }
            }
            catch
            {
                // 程序退出等极端情况下投递失败，直接同步触发
            }
            handler(sender, args);
        }

        /// <summary>
        /// 子类用：在 UI 线程上触发自身的属性变更通知
        /// </summary>
        protected void RaisePropertyChangedSafe(string propName)
        {
            RaisePropertyChangedOnUi(PropertyChanged, this, propName);
        }
        public void Set<T>(ref T field, T value,Action action=null, [CallerMemberName] string propName = "")
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return;

            field = value;
            RaisePropertyChanged(propName);
            action?.Invoke();
        }
    }
}
