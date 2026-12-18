using System;
using System.Windows;
using System.Windows.Interop;

namespace VM.Start.Common.Helper
{
    /// <summary>
    /// 无边框窗口（WindowStyle=None）的边缘拖拽缩放。
    ///
    /// 背景：MetroWindow / ModuleViewBase 走的都是无边框样式，窗口的非客户区被整套重画，
    /// Windows 收到的 WM_NCHITTEST 结果全部是 HTCLIENT，于是「鼠标移到角点变双箭头、
    /// 按住拖拽改大小」这条系统行为完全失效 —— 光把 ResizeMode 改成 CanResize 也没用，
    /// 因为 ResizeMode 只是允许缩放，真正决定「这一下算不算拖边框」的是命中测试。
    ///
    /// 做法：挂 HwndSource 消息钩子，在 WM_NCHITTEST 里自己判断鼠标是否落在窗口边缘
    /// N 个像素内，是则返回 HTLEFT / HTBOTTOMRIGHT 等标准值。窗口本身带 WS_THICKFRAME
    /// 样式，系统收到这些值后会按常规流程缩放窗口，并自动切换成对应方向的鼠标指针。
    ///
    /// 只对 WindowState.Normal 生效：最大化时窗口边缘在屏幕外，缩放没有意义；
    /// 需要缩放时先双击标题栏还原即可（这是 Windows 的通用习惯）。
    /// </summary>
    public static class WindowResizeHelper
    {
        private const int WM_NCHITTEST = 0x0084;

        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        /// <summary>边缘可拖拽的宽度（DIP，96DPI 下等于像素）</summary>
        public const int DefaultResizeBorder = 6;

        /// <summary>
        /// 让无边框窗口支持拖拽边缘 / 角点缩放。可重复调用，重复挂载会被忽略。
        /// </summary>
        public static void EnableEdgeResize(Window window, int border = DefaultResizeBorder)
        {
            if (window == null) return;
            if (window.ResizeMode == ResizeMode.NoResize) return;

            int borderValue = border < 2 ? DefaultResizeBorder : border;

            if (window.IsLoaded)
            {
                Attach(window, borderValue);
            }
            else
            {
                // SourceInitialized 之后句柄才存在，但那时窗口还没第一次显示，
                // 挂早了会对 ActualWidth=0 做判断，所以两者都挂、内部去重。
                window.SourceInitialized += (s, e) => Attach(window, borderValue);
                window.Loaded += (s, e) => Attach(window, borderValue);
            }
        }

        private static void Attach(Window window, int border)
        {
            if (window == null) return;

            HwndSource source = PresentationSource.FromVisual(window) as HwndSource;
            if (source == null) return;

            // 用窗口对象做标记，避免 SourceInitialized 与 Loaded 各挂一次。
            // 不按 HWND 记：窗口关闭后句柄会被系统复用，会误判成「已经挂过」。
            if (source.Handle == IntPtr.Zero) return;
            if (WindowHookTable.IsHooked(window)) return;
            WindowHookTable.MarkHooked(window);

            source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (msg != WM_NCHITTEST) return IntPtr.Zero;
                if (window.WindowState != WindowState.Normal) return IntPtr.Zero;
                if (window.ResizeMode == ResizeMode.NoResize) return IntPtr.Zero;

                try
                {
                    // lParam 低 16 位 = X，高 16 位 = Y（屏幕坐标，物理像素）
                    long lp = lParam.ToInt64();
                    int screenX = (short)(lp & 0xFFFF);
                    int screenY = (short)((lp >> 16) & 0xFFFF);

                    Point p = window.PointFromScreen(new Point(screenX, screenY));

                    double w = window.ActualWidth;
                    double h = window.ActualHeight;
                    if (w <= 0 || h <= 0) return IntPtr.Zero;

                    // 允许在窗口外一点点也算命中，拖拽手感更自然
                    double outer = border * 2;
                    if (p.X < -outer || p.X > w + outer || p.Y < -outer || p.Y > h + outer)
                        return IntPtr.Zero;

                    bool left = p.X <= border;
                    bool right = p.X >= w - border;
                    bool top = p.Y <= border;
                    bool bottom = p.Y >= h - border;

                    int ht = 0;
                    if (top && left) ht = HTTOPLEFT;
                    else if (top && right) ht = HTTOPRIGHT;
                    else if (bottom && left) ht = HTBOTTOMLEFT;
                    else if (bottom && right) ht = HTBOTTOMRIGHT;
                    else if (left) ht = HTLEFT;
                    else if (right) ht = HTRIGHT;
                    else if (top) ht = HTTOP;
                    else if (bottom) ht = HTBOTTOM;

                    if (ht != 0)
                    {
                        handled = true;
                        return new IntPtr(ht);
                    }
                }
                catch
                {
                    // 命中测试出错不能影响窗口正常消息循环，直接交给系统默认处理
                }

                return IntPtr.Zero;
            });
        }
    }

    /// <summary>
    /// 记录已挂过缩放的窗口实例，防止重复挂载导致同一条消息被处理多次。
    /// </summary>
    internal static class WindowHookTable
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> Hooked =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Window, object>();

        public static bool IsHooked(Window window)
        {
            object dummy;
            return Hooked.TryGetValue(window, out dummy);
        }

        public static void MarkHooked(Window window)
        {
            if (!IsHooked(window)) Hooked.Add(window, new object());
        }
    }
}
