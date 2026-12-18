using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.ViewModels.Dock;

namespace VM.Start.Views.Dock
{
    /// <summary>
    /// DataView.xaml 的交互逻辑
    /// </summary>
    public partial class VisionView : System.Windows.Controls.UserControl
    {
        #region Singleton
        private static readonly VisionView _instance = new VisionView();
        private VisionView()
        {
            InitializeComponent();
            this.DataContext = VisionViewModel.Ins;

            // 9 个画布控件必须在 UI 线程一次性建好，并各自挂在一个常驻宿主上。
            // 原因（现场问题：只显示画布1 时触发其他画布流程，再切回显示该画布就未响应）：
            // 画布控件原来是懒创建的（ViewDic.GetCanvas），若画布2 从未显示过，
            // 第一次取它的就是流程线程 —— WinForms 控件对象连同窗口句柄都落在那个后台线程上。
            // 之后 UI 线程把控件塞进 WindowsFormsHost 需要跨线程建窗口，直接死锁，界面永久无响应。
            // 这里预创建 + 常驻宿主，保证句柄从生到死都归 UI 线程所有。
            BuildCanvasHosts();
            ShowCanvasAll();
        }

        public static VisionView Ins => _instance;

        #endregion

        #region Prop
        private eViewMode _ViewMode = eViewMode.One;
        private bool _layoutEverApplied;

        public eViewMode ViewMode
        {
            get => _ViewMode;
            set
            {
                if (_ViewMode == value && _layoutEverApplied) return;
                _ViewMode = value;
                ShowCanvasAll();
            }
        }

        #endregion

        #region 画布宿主

        /// <summary>画布数量（与“画布设置”里的 1~9 一一对应）</summary>
        private const int CanvasCount = 9;

        /// <summary>
        /// 每个画布一个固定宿主。宿主一旦加进 grid 就永不摘下，
        /// 切换布局只改行列位置与可见性，句柄全程有效。
        /// </summary>
        private readonly WindowsFormsHost[] _hosts = new WindowsFormsHost[CanvasCount];

        private void BuildCanvasHosts()
        {
            for (int i = 0; i < CanvasCount; i++)
            {
                VMHWindowControl control = ViewDic.GetCanvas(i + 1);
                if (control == null) continue;

                var host = new WindowsFormsHost
                {
                    Margin = new Thickness(5),
                    Visibility = Visibility.Collapsed
                };
                host.Child = control;
                grid.Children.Add(host);
                _hosts[i] = host;
            }
        }

        /// <summary>
        /// 按当前模式重排画布。只动行列与可见性 ——
        /// 绝不 Child = null、绝不 grid.Children.Clear()：那会销毁 WinForms 句柄，
        /// 流程线程随后在画布上画图就会把句柄重建到后台线程，UI 再挂回去必卡死。
        /// </summary>
        private void ApplyLayout()
        {
            foreach (var host in _hosts)
            {
                if (host == null) continue;
                host.Visibility = Visibility.Collapsed;
                Grid.SetRow(host, 0);
                Grid.SetColumn(host, 0);
                Grid.SetRowSpan(host, 1);
                Grid.SetColumnSpan(host, 1);
            }

            grid.RowDefinitions.Clear();
            grid.ColumnDefinitions.Clear();

            switch (_ViewMode)
            {
                case eViewMode.One:
                    EnsureGrid(1, 1);
                    Place(1, 0, 0, 1, 1);
                    break;
                case eViewMode.Two:
                    EnsureGrid(1, 2);
                    Place(1, 0, 0, 1, 1);
                    Place(2, 0, 1, 1, 1);
                    break;
                case eViewMode.Three:
                    EnsureGrid(2, 2);
                    Place(1, 0, 0, 2, 1);
                    Place(2, 0, 1, 1, 1);
                    Place(3, 1, 1, 1, 1);
                    break;
                case eViewMode.Four:
                    EnsureGrid(2, 2);
                    Place(1, 0, 0, 1, 1);
                    Place(2, 0, 1, 1, 1);
                    Place(3, 1, 0, 1, 1);
                    Place(4, 1, 1, 1, 1);
                    break;
                case eViewMode.Five:
                    EnsureGrid(2, 3);
                    Place(1, 0, 0, 1, 2);
                    Place(2, 0, 2, 1, 1);
                    Place(3, 1, 0, 1, 1);
                    Place(4, 1, 1, 1, 1);
                    Place(5, 1, 2, 1, 1);
                    break;
                case eViewMode.Six:
                    EnsureGrid(2, 3);
                    Place(1, 0, 0, 1, 1);
                    Place(2, 0, 1, 1, 1);
                    Place(3, 0, 2, 1, 1);
                    Place(4, 1, 0, 1, 1);
                    Place(5, 1, 1, 1, 1);
                    Place(6, 1, 2, 1, 1);
                    break;
                case eViewMode.Seven:
                    EnsureGrid(2, 4);
                    Place(1, 0, 0, 1, 2);
                    Place(2, 0, 2, 1, 1);
                    Place(3, 0, 3, 1, 1);
                    Place(4, 1, 0, 1, 1);
                    Place(5, 1, 1, 1, 1);
                    Place(6, 1, 2, 1, 1);
                    Place(7, 1, 3, 1, 1);
                    break;
                case eViewMode.Eight:
                    EnsureGrid(2, 4);
                    Place(1, 0, 0, 1, 1);
                    Place(2, 0, 1, 1, 1);
                    Place(3, 0, 2, 1, 1);
                    Place(4, 0, 3, 1, 1);
                    Place(5, 1, 0, 1, 1);
                    Place(6, 1, 1, 1, 1);
                    Place(7, 1, 2, 1, 1);
                    Place(8, 1, 3, 1, 1);
                    break;
                case eViewMode.Night:
                    EnsureGrid(3, 3);
                    Place(1, 0, 0, 1, 1);
                    Place(2, 0, 1, 1, 1);
                    Place(3, 0, 2, 1, 1);
                    Place(4, 1, 0, 1, 1);
                    Place(5, 1, 1, 1, 1);
                    Place(6, 1, 2, 1, 1);
                    Place(7, 2, 0, 1, 1);
                    Place(8, 2, 1, 1, 1);
                    Place(9, 2, 2, 1, 1);
                    break;
                default:
                    EnsureGrid(1, 1);
                    Place(1, 0, 0, 1, 1);
                    break;
            }

            _layoutEverApplied = true;
        }

        private void EnsureGrid(int rows, int columns)
        {
            for (int i = 0; i < rows; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition());
            }
            for (int i = 0; i < columns; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition());
            }
        }

        /// <summary>显示指定画布（1~9）到指定单元格</summary>
        private void Place(int canvasIndex, int row, int column, int rowSpan, int columnSpan)
        {
            if (canvasIndex < 1 || canvasIndex > CanvasCount) return;
            var host = _hosts[canvasIndex - 1];
            if (host == null) return;

            Grid.SetRow(host, row);
            Grid.SetColumn(host, column);
            Grid.SetRowSpan(host, rowSpan);
            Grid.SetColumnSpan(host, columnSpan);
            host.Visibility = Visibility.Visible;
        }

        #endregion

        #region Method
        public void Show(RImage rImage)
        {
            if (rImage != null && rImage.DispViewID > 0 && rImage.DispViewID < 10)
            {
                var canvas = ViewDic.GetCanvas(rImage.DispViewID);
                if (canvas != null) canvas.ShowHImage(rImage);
            }
        }

        public VMHWindowControl GetImageBox(int key)
        {
            return ViewDic.GetCanvas(key);
        }

        private void ShowCanvasAll()
        {
            // 布局操作必须在 UI 线程：方案加载、画布设置确认都有可能在后台线程触发
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(ApplyLayout), DispatcherPriority.Loaded);
                return;
            }
            ApplyLayout();
        }

        /// <summary>
        /// 只显示某一个画布（下拉框 WINDOW1~WINDOW9）
        /// </summary>
        private void ShowSingleCanvas(int canvasIndex)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => ShowSingleCanvas(canvasIndex)), DispatcherPriority.Loaded);
                return;
            }

            foreach (var host in _hosts)
            {
                if (host == null) continue;
                host.Visibility = Visibility.Collapsed;
                Grid.SetRow(host, 0);
                Grid.SetColumn(host, 0);
                Grid.SetRowSpan(host, 1);
                Grid.SetColumnSpan(host, 1);
            }

            grid.RowDefinitions.Clear();
            grid.ColumnDefinitions.Clear();
            EnsureGrid(1, 1);
            Place(canvasIndex, 0, 0, 1, 1);
            _layoutEverApplied = true;
        }
        #endregion

        private void WindowSelector_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 获取选中的Item
            if (WindowSelector.SelectedIndex < 0) return;
            if (WindowSelector.SelectedIndex == 0)
            {
                ShowCanvasAll();
                return;
            }
            ShowSingleCanvas(WindowSelector.SelectedIndex);
        }
    }

    /// <summary>
    /// 画布控件池。所有控件都必须在 UI 线程创建：
    /// WinForms 控件的窗口句柄归创建它的线程所有，一旦落在流程线程上，
    /// UI 线程把它挂进 WindowsFormsHost 就会跨线程建窗口，界面直接卡死。
    /// </summary>
    public class ViewDic
    {
        private static readonly object _syncRoot = new object();
        public static Dictionary<int, VMHWindowControl> mViewDic = new Dictionary<int, VMHWindowControl>();

        public static VMHWindowControl GetCanvas(int key)
        {
            lock (_syncRoot)
            {
                if (mViewDic.TryGetValue(key, out var exist) && exist != null)
                {
                    return exist;
                }
            }

            // 字典里没有：必须在 UI 线程创建
            return CreateOnUiThread(key);
        }

        private static VMHWindowControl CreateOnUiThread(int key)
        {
            var app = System.Windows.Application.Current;
            if (app == null || app.Dispatcher == null)
            {
                // 没有 WPF 应用上下文（单测/脱离界面），只能就地创建
                return CreateAndStore(key);
            }

            if (app.Dispatcher.CheckAccess())
            {
                return CreateAndStore(key);
            }

            try
            {
                // 流程线程首次取画布：等 UI 线程建完再返回。
                // 正常路径下 VisionView 启动时已预建 1~9，这里只是兜底。
                return (VMHWindowControl)app.Dispatcher.Invoke(
                    new Func<VMHWindowControl>(() => CreateAndStore(key)));
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return null;
            }
        }

        private static VMHWindowControl CreateAndStore(int key)
        {
            lock (_syncRoot)
            {
                if (mViewDic.TryGetValue(key, out var exist) && exist != null)
                {
                    return exist;
                }

                var view = new VMHWindowControl
                {
                    BackgroundImageLayout = System.Windows.Forms.ImageLayout.Center
                };
                mViewDic[key] = view;
                return view;
            }
        }

        public static VMHWindowControl GetView(int key)
        {
            return GetCanvas(key + 1);
        }

        /// <summary>
        /// 清空所有画布显示内容。
        /// 注意这里不再 Dispose 控件本身：画布是全局 UI 资源，跨方案复用。
        /// 一旦 Dispose，下一次 GetCanvas 会重建，而重建可能发生在流程线程上
        /// （现场表现为切换方案后第一次触发流程就卡死）。
        /// </summary>
        public static void ResetAll()
        {
            List<VMHWindowControl> list;
            lock (_syncRoot)
            {
                list = new List<VMHWindowControl>(mViewDic.Values);
            }

            foreach (var view in list)
            {
                try { view?.ClearWindow(); }
                catch (Exception ex) { Logger.GetExceptionMsg(ex); }
            }
        }

        public static void DisposeAll()
        {
            // 仅进程退出时使用：先清图，再由调用方决定是否释放
            ResetAll();
        }

        public static void DisposeOne()
        {

        }
    }
}
