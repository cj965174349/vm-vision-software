using System;
using System.Collections.Generic;
using System.Windows;
using HalconDotNet;
using MahApps.Metro.Controls;
using Plugin.ScanEdge.Model;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Common.Enums;
using VM.Start.Dialogs.Views;

namespace Plugin.ScanEdge.Views
{
    /// <summary>
    /// 【绘制排序】次级弹窗：在图像上按实际顺序点选引脚，自动推算 XY 优先级与容差。
    /// </summary>
    public partial class PinOrderDrawView : MetroWindow
    {
        public VMHWindowControl mWindowH;

        private HImage _image;
        private readonly List<PinOrderPoint> _points = new List<PinOrderPoint>();
        private double _markRadius = 6;
        private bool _closed;

        /// <summary>用户点【确定】后得到的排序参数；取消时为 null</summary>
        public PinOrderSolution Solution { get; private set; }

        public PinOrderDrawView()
        {
            InitializeComponent();
            Loaded += PinOrderDrawView_Loaded;
            Closed += PinOrderDrawView_Closed;
        }

        /// <summary>
        /// </summary>
        /// <param name="image">用于绘制顺序的图像（内部会复制一份像素，不受外部刷新影响）</param>
        public PinOrderDrawView(HObject image) : this()
        {
            try
            {
                if (image != null && image.IsInitialized())
                {
                    using (HImage tmp = new HImage(image))
                    {
                        _image = tmp.CopyImage();
                    }
                }
            }
            catch
            {
                _image = null;
            }
        }

        private void PinOrderDrawView_Loaded(object sender, RoutedEventArgs e)
        {
            if (mWindowH != null) return;

            mWindowH = new VMHWindowControl();
            winFormHost.Child = mWindowH;

            // 右键菜单在这里直接摘掉，不要靠 DrawModel=true 来关：
            // DrawModel 会把滚轮缩放一起锁死，而框架里还有一道
            // 「连续 3 次滚轮被绘制模式拦截 → 判定绘制模式残留 → 自动退出」的保护
            // （HWndCtrl.NoteDrawModelBlocked），现场想放大随手滚两下，它就把自己关了，
            // 右键菜单和拖拽跟着一起回来 —— 表现就是「菜单还在、图还能拖」。
            // 这里只清菜单，缩放与平移照常可用；点位存的是图像坐标，part 变了也跟得住。
            try { mWindowH.hControl.ContextMenuStrip = null; } catch { }

            if (_image != null && _image.IsInitialized())
            {
                try
                {
                    mWindowH.HobjectToHimage(_image);
                    _image.GetImageSize(out int width, out int height);
                    _markRadius = Math.Max(3.0, Math.Min(width, height) / 80.0);
                }
                catch
                {
                    // 图像显示失败不影响后续，仍可绘制（只是看不到底图）
                }
            }

            try
            {
                // 加点放在 MouseUp：拖动图像时松开鼠标不应留下一个点
                mWindowH.hControl.MouseDown += HControl_MouseDown;
                mWindowH.hControl.MouseUp += HControl_MouseUp;
            }
            catch
            {
            }

            UpdatePreview();
            Redraw();
        }

        private void PinOrderDrawView_Closed(object sender, EventArgs e)
        {
            _closed = true;
            try
            {
                if (mWindowH != null && mWindowH.hControl != null)
                {
                    mWindowH.hControl.MouseDown -= HControl_MouseDown;
                    mWindowH.hControl.MouseUp -= HControl_MouseUp;
                }
            }
            catch
            {
            }

            try
            {
                winFormHost.Child = null;
            }
            catch
            {
            }

            // 控件与复制出来的图像一起释放，避免每次打开弹窗都占一份全图内存
            try { mWindowH?.Dispose(); } catch { }
            mWindowH = null;

            try { _image?.Dispose(); } catch { }
            _image = null;
        }

        /// <summary>判定「单击」的位移容差（控件像素）。超过它就算拖动图像，不加点</summary>
        private const int DragTolerance = 5;

        private bool _leftDown;
        private int _leftDownX;
        private int _leftDownY;

        private void HControl_MouseDown(object sender, System.Windows.Forms.MouseEventArgs e)
        {
            if (_closed || mWindowH == null) return;

            if (e.Button == System.Windows.Forms.MouseButtons.Left)
            {
                // 只登记按下位置，不在这里加点：拖动图像松手后不该多出一个点
                _leftDown = true;
                _leftDownX = e.X;
                _leftDownY = e.Y;
            }
            else if (e.Button == System.Windows.Forms.MouseButtons.Right)
            {
                UndoLastPoint();
            }
        }

        /// <summary>
        /// 松开左键时才决定要不要加点：位移在容差内算单击，加点；否则是在拖图像，忽略。
        /// </summary>
        private void HControl_MouseUp(object sender, System.Windows.Forms.MouseEventArgs e)
        {
            if (_closed || mWindowH == null) return;
            if (e.Button != System.Windows.Forms.MouseButtons.Left) return;

            bool wasDown = _leftDown;
            _leftDown = false;
            if (!wasDown) return;

            if (Math.Abs(e.X - _leftDownX) > DragTolerance
                || Math.Abs(e.Y - _leftDownY) > DragTolerance) return;

            try
            {
                if (!TryGetImagePosition(out double row, out double col)) return;
                _points.Add(new PinOrderPoint(col, row));
                UpdatePreview();
                Redraw();
            }
            catch
            {
                // 单次点击异常不影响后续绘制
            }
        }

        private void UndoLastPoint()
        {
            if (_points.Count == 0) return;
            _points.RemoveAt(_points.Count - 1);
            UpdatePreview();
            Redraw();
        }

        /// <summary>
        /// 取鼠标当前所在的图像坐标（点在窗口空白处会返回 false）
        /// </summary>
        private bool TryGetImagePosition(out double row, out double col)
        {
            row = -1;
            col = -1;
            if (mWindowH == null) return false;

            try
            {
                HOperatorSet.GetMpositionSubPix(mWindowH.hv_window, out HTuple hvRow, out HTuple hvCol,
                    out HTuple hvButton);
                if (hvRow == null || hvCol == null || hvRow.Length == 0 || hvCol.Length == 0) return false;
                row = hvRow.D;
                col = hvCol.D;
            }
            catch
            {
                return false;
            }

            if (double.IsNaN(row) || double.IsNaN(col)) return false;
            // 点在窗口里的空白边（图像以外）时 Halcon 会返回负值
            return row >= 0 && col >= 0;
        }

        /// <summary>
        /// 重画底图 + 已绘制点位（绿线表示顺序，红点为引脚，黄字为序号）
        /// </summary>
        private void Redraw()
        {
            if (mWindowH == null || _closed) return;
            HTuple window = mWindowH.hv_window;
            if (window == null) return;

            HOperatorSet.SetSystem("flush_graphic", "false");
            try
            {
                HOperatorSet.ClearWindow(window);
                if (_image != null && _image.IsInitialized())
                {
                    HOperatorSet.DispObj(_image, window);
                }

                if (_points.Count > 1)
                {
                    HOperatorSet.SetColor(window, "green");
                    HOperatorSet.SetLineWidth(window, 2);
                    for (int i = 1; i < _points.Count; i++)
                    {
                        HOperatorSet.DispLine(window, _points[i - 1].Y, _points[i - 1].X,
                            _points[i].Y, _points[i].X);
                    }
                }

                for (int i = 0; i < _points.Count; i++)
                {
                    PinOrderPoint p = _points[i];
                    HOperatorSet.SetColor(window, "red");
                    HOperatorSet.SetDraw(window, "fill");
                    HOperatorSet.DispCircle(window, p.Y, p.X, _markRadius);
                    HOperatorSet.SetDraw(window, "margin");

                    ShowTool.SetFont(window, 24, "true", "false");
                    // 注意 SetMsg 的两个坐标是 (列, 行)，跟 DispCircle/DispLine 的 (row, col) 相反：
                    // 它内部按「第 1 个坐标→显示列、第 2 个坐标→显示行」换算。
                    // 传反了序号就会沿对角线跑到别处，和圆点对不上。
                    ShowTool.SetMsg(window, (i + 1).ToString(), "image",
                        p.X + _markRadius * 1.1,      // 显示列：圆点右侧
                        p.Y - _markRadius * 2.6,      // 显示行：圆点上方
                        "yellow", "false");
                }
            }
            catch (HalconException)
            {
                // 窗口关闭/尺寸变化时会出现临时异常，忽略即可
            }
            finally
            {
                try { HOperatorSet.SetSystem("flush_graphic", "true"); } catch { }
            }
        }

        /// <summary>
        /// 实时刷新右侧参数预览
        /// </summary>
        private void UpdatePreview()
        {
            txtCount.Text = $"已绘制：{_points.Count} 个点";

            if (_points.Count < 2)
            {
                txtPrimary.Text = "优先级 1：—";
                txtSecondary.Text = "优先级 2：—";
                txtPitch.Text = "引脚像素间距：—";
                txtHint.Text = "至少绘制 2 个点才能推算；建议把一整组的引脚都点一遍（例如 4 个角或整排）。";
                return;
            }

            PinOrderSolution sol = PinOrderSolver.Solve(_points);
            if (!sol.Valid)
            {
                txtPrimary.Text = "优先级 1：—";
                txtSecondary.Text = "优先级 2：—";
                txtPitch.Text = "引脚像素间距：—";
                txtHint.Text = sol.Message;
                return;
            }

            txtPrimary.Text =
                $"优先级 1：{sol.Primary.Property}  {sol.Primary.SortMode}    容差 {sol.Primary.Tolerance:F0}";
            txtSecondary.Text =
                $"优先级 2：{sol.Secondary.Property}  {sol.Secondary.SortMode}    容差 {sol.Secondary.Tolerance:F0}";
            txtPitch.Text = $"引脚像素间距 ≈ {sol.PinPitch:F1} px";
            txtHint.Text = sol.Message;
        }

        private void btnUndo_Click(object sender, RoutedEventArgs e)
        {
            UndoLastPoint();
        }

        private void btnClear_Click(object sender, RoutedEventArgs e)
        {
            if (_points.Count == 0) return;
            _points.Clear();
            UpdatePreview();
            Redraw();
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Solution = null;
            DialogResult = false;
        }

        private void btnOk_Click(object sender, RoutedEventArgs e)
        {
            if (_points.Count < 2)
            {
                MessageView.Ins.MessageBoxShow("请至少绘制 2 个引脚点后再点确定", eMsgType.Warn);
                return;
            }

            PinOrderSolution sol = PinOrderSolver.Solve(_points);
            if (sol == null || !sol.Valid)
            {
                MessageView.Ins.MessageBoxShow(sol?.Message ?? "无法从绘制顺序推算排序参数，请重新绘制", eMsgType.Warn);
                return;
            }

            Solution = sol;
            DialogResult = true;
        }
    }
}
