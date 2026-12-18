using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VM.Halcon;
using VM.Start.Core;

namespace Plugin.YoloCls.Views
{
    /// <summary>
    /// YoloClsView.xaml 的交互逻辑
    /// </summary>
    public partial class YoloClsView : ModuleViewBase
    {
        private const double ZoomMin = 0.05;
        private const double ZoomMax = 20.0;

        private double _zoom = 1.0;

        /// <summary>上一次自动适应窗口时图像的像素尺寸，用于判断是否换了不同尺寸的图。</summary>
        private int _fittedPixelW = -1;
        private int _fittedPixelH = -1;

        // 拖动平移
        private bool _panning;
        private Point _panStart;
        private double _panOffsetX;
        private double _panOffsetY;

        public YoloClsView()
        {
            InitializeComponent();

            // Halcon 宿主仍然要创建：框架的 ShowHRoi 会往 ModuleView.mWindowH 上画，
            // 为 null 时不画（有 ?. 保护），但保持存在更稳妥。
            if (mWindowH == null)
            {
                mWindowH = new VMHWindowControl();
                if (winFormHost != null)
                {
                    winFormHost.Child = mWindowH;
                }
            }
        }

        private void ModuleViewBase_Loaded(object sender, RoutedEventArgs e)
        {
            if (mWindowH == null)
            {
                mWindowH = new VMHWindowControl();
                winFormHost.Child = mWindowH;
            }

            UpdateZoomText();
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        /// <summary>
        /// 【参数设置】/【结果排序】页签切换。
        ///
        /// 刻意不用 TabControl：这套软件加载的是 HandyControl 深色皮肤，
        /// 它的 TabControl 模板只适配左侧竖排页签，把 TabStripPlacement 设成 Top
        /// 后页签会被模板整块裁掉（现场现象就是"页签完全看不见"）。
        /// 这里两个 ToggleButton 自己做互斥，两块内容切换可见性，
        /// 不依赖任何主题模板，换皮肤也不会消失。
        /// </summary>
        private void TabButton_Click(object sender, RoutedEventArgs e)
        {
            bool showSort = ReferenceEquals(sender, TabSortButton);

            // 主动回写：点已选中的那个不会把它自己取消掉（否则两块内容会同时隐藏）
            TabParamsButton.IsChecked = !showSort;
            TabSortButton.IsChecked = showSort;

            PanelParams.Visibility = showSort ? Visibility.Collapsed : Visibility.Visible;
            PanelSort.Visibility = showSort ? Visibility.Visible : Visibility.Collapsed;
        }

        #region 缩放 / 平移

        /// <summary>
        /// 图像换了就判断要不要自动适应窗口。
        ///
        /// 只在**像素尺寸变化**时重新适应：否则每次点「检测」都会把用户
        /// 手动放大到某处的视图重置掉，反复确认缺陷时很难受。
        /// </summary>
        private void ResultImage_TargetUpdated(object sender, EventArgs e)
        {
            var src = resultImage.Source as System.Windows.Media.Imaging.BitmapSource;
            if (src == null) return;

            if (src.PixelWidth != _fittedPixelW || src.PixelHeight != _fittedPixelH)
            {
                _fittedPixelW = src.PixelWidth;
                _fittedPixelH = src.PixelHeight;
                // 布局还没算完，等一轮再适应，否则 viewport 是 0
                Dispatcher.BeginInvoke(new Action(ZoomFit), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        private void ZoomIn_Click(object sender, RoutedEventArgs e)
        {
            ApplyZoom(_zoom * 1.25, true);
        }

        private void ZoomOut_Click(object sender, RoutedEventArgs e)
        {
            ApplyZoom(_zoom / 1.25, true);
        }

        private void ZoomOne_Click(object sender, RoutedEventArgs e)
        {
            ApplyZoom(1.0, true);
        }

        private void ZoomFit_Click(object sender, RoutedEventArgs e)
        {
            ZoomFit();
        }

        private void ZoomFit()
        {
            var src = resultImage.Source as System.Windows.Media.Imaging.BitmapSource;
            if (src == null) return;

            double vw = imgScroll.ViewportWidth;
            double vh = imgScroll.ViewportHeight;
            // Viewport 在滚动条可见时会缩小，用 ActualWidth 兜底更稳
            if (vw <= 1) vw = imgScroll.ActualWidth;
            if (vh <= 1) vh = imgScroll.ActualHeight;
            if (vw <= 1 || vh <= 1 || src.PixelWidth <= 0 || src.PixelHeight <= 0) return;

            double scale = Math.Min(vw / src.PixelWidth, vh / src.PixelHeight);
            // 小图不放大，避免马赛克
            if (scale > 1.0) scale = 1.0;

            ApplyZoom(scale, false);
            imgScroll.ScrollToHome();
        }

        /// <summary>滚轮缩放，以鼠标位置为锚点（不然每次都会跳走）。</summary>
        private void ResultImage_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (resultImage.Source == null) return;

            Point mouseInScroll = e.GetPosition(imgScroll);
            // 缩放前，鼠标指向的图像内容坐标
            double contentX = (imgScroll.HorizontalOffset + mouseInScroll.X) / _zoom;
            double contentY = (imgScroll.VerticalOffset + mouseInScroll.Y) / _zoom;

            double factor = e.Delta > 0 ? 1.15 : 1.0 / 1.15;
            double target = Clamp(_zoom * factor, ZoomMin, ZoomMax);
            if (Math.Abs(target - _zoom) < 1e-6) return;

            ApplyZoom(target, false);

            // 缩放后把同一块内容挪回鼠标下面
            imgScroll.UpdateLayout();
            imgScroll.ScrollToHorizontalOffset(contentX * _zoom - mouseInScroll.X);
            imgScroll.ScrollToVerticalOffset(contentY * _zoom - mouseInScroll.Y);

            e.Handled = true;
        }

        private void ResultImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (resultImage.Source == null) return;
            _panning = true;
            _panStart = e.GetPosition(imgScroll);
            _panOffsetX = imgScroll.HorizontalOffset;
            _panOffsetY = imgScroll.VerticalOffset;
            resultImage.CaptureMouse();
            resultImage.Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        private void ResultImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_panning) return;
            _panning = false;
            resultImage.ReleaseMouseCapture();
            resultImage.Cursor = Cursors.Arrow;
        }

        private void ResultImage_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_panning) return;
            Point now = e.GetPosition(imgScroll);
            imgScroll.ScrollToHorizontalOffset(_panOffsetX - (now.X - _panStart.X));
            imgScroll.ScrollToVerticalOffset(_panOffsetY - (now.Y - _panStart.Y));
        }

        private void ApplyZoom(double zoom, bool keepCenter)
        {
            zoom = Clamp(zoom, ZoomMin, ZoomMax);

            Point centerContent = new Point(0, 0);
            Point centerView = new Point(0, 0);
            if (keepCenter)
            {
                centerView = new Point(imgScroll.ViewportWidth / 2, imgScroll.ViewportHeight / 2);
                centerContent = new Point(
                    (imgScroll.HorizontalOffset + centerView.X) / _zoom,
                    (imgScroll.VerticalOffset + centerView.Y) / _zoom);
            }

            _zoom = zoom;
            if (imgScale != null)
            {
                imgScale.ScaleX = _zoom;
                imgScale.ScaleY = _zoom;
            }

            // 放大时用最近邻，保留真实像素边缘（质检放大看缺陷时不能糊）；
            // 缩小时用高质量插值，避免细框被采样成虚线
            if (resultImage != null)
            {
                RenderOptions.SetBitmapScalingMode(
                    resultImage,
                    _zoom >= 1.0 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            }

            UpdateZoomText();

            if (keepCenter)
            {
                imgScroll.UpdateLayout();
                imgScroll.ScrollToHorizontalOffset(centerContent.X * _zoom - centerView.X);
                imgScroll.ScrollToVerticalOffset(centerContent.Y * _zoom - centerView.Y);
            }
        }

        private void UpdateZoomText()
        {
            if (txtZoom != null)
            {
                txtZoom.Text = (_zoom * 100).ToString("F0") + "%";
            }
        }

        private static double Clamp(double v, double min, double max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        #endregion
    }
}