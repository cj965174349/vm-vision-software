using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace VM.Start.Common.Helper
{
    /// <summary>
    /// WPF 与 Halcon 显示控件之间的键盘焦点回收工具。
    ///
    /// 背景：Halcon 的显示控件是 WinForms 控件，装在 WindowsFormsHost 里。
    /// 「绘制涂抹 / 擦除涂抹」这类阻塞式循环为了能拿到鼠标，会先调用控件的 Focus()，
    /// 这一步把 Win32 键盘焦点交给了 WinForms 子窗口。循环结束后如果不交还，
    /// WPF 里的输入框就只拿到视觉焦点、收不到键盘消息——表现为
    /// 「涂抹之后该算法的输入框都打不进字（改不了数字）」。
    /// </summary>
    public static class WpfFocusHelper
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SetFocus(IntPtr hWnd);

        // 「绘制涂抹 / 擦除涂抹」切换时可能同时存在两轮循环：
        // 旧循环还没退出，新循环已经开始。用递增的代号标识当前有效的一轮，
        // 只有最新一轮才允许复位 EditMode / 恢复 DrawModel，否则会把新模式打回「正常显示」。
        private static int _paintLoopGeneration;

        /// <summary>
        /// 开始一轮涂抹循环，返回本轮代号。
        /// </summary>
        public static int BeginPaintLoop()
        {
            return System.Threading.Interlocked.Increment(ref _paintLoopGeneration);
        }

        /// <summary>
        /// 判断某一轮涂抹循环是否仍是当前有效的一轮。
        /// </summary>
        public static bool IsCurrentPaintLoop(int generation)
        {
            return System.Threading.Volatile.Read(ref _paintLoopGeneration) == generation;
        }

        /// <summary>
        /// 在阻塞式涂抹循环里刷新消息队列。
        ///
        /// 只调 WinForms 的 Application.DoEvents() 是不够的：它只会把 Win32 消息分派给窗口，
        /// 而 WPF 的文本输入（TextComposition）是排到 Dispatcher 的 Input 优先级队列里的。
        /// 阻塞循环一直占着 UI 线程、又不清 Dispatcher 队列，输入框就出现「有光标、打不进字」。
        /// 这里在 DoEvents 之后再把 Dispatcher 中高于 Background 的队列跑一遍。
        /// </summary>
        public static void DoEvents()
        {
            try
            {
                // 用 WPF 自己的嵌套消息循环：既分派 Win32 消息（Halcon 的 WinForms 子窗口要靠它），
                // 也把 Dispatcher 队列里 Input 优先级的文本输入跑掉。
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }
            catch
            {
            }
        }

        /// <summary>
        /// 立刻把键盘焦点交还给指定的 WPF 窗口（必须在 UI 线程调用）。
        /// </summary>
        public static void ReturnToWindow(Window window)
        {
            if (window == null) return;
            try
            {
                // 先让 WPF 自己清空当前焦点元素，否则交还后焦点可能又落回 WindowsFormsHost，
                // 宿主随即再把 Win32 焦点抢回它的子窗口，等于没做。
                Keyboard.ClearFocus();

                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    SetFocus(hwnd);
                }

                // 让 WPF 侧的焦点落在窗口本身，后续 Tab 键等键盘导航才能正常工作
                window.Focus();
            }
            catch
            {
                // 焦点回收只是使用体验，任何异常都不该影响业务流程
            }
        }

        /// <summary>
        /// 延迟到本次输入事件处理完之后再交还焦点。
        /// 涂抹循环是在属性 setter / 点击事件里同步跑的，事件还没结束就切焦点会被后续处理覆盖。
        /// </summary>
        public static void ReturnToWindowDeferred(Window window)
        {
            if (window == null) return;
            try
            {
                window.Dispatcher.BeginInvoke(
                    new Action(() => ReturnToWindow(window)),
                    DispatcherPriority.Input);
            }
            catch
            {
            }
        }
    }
}
