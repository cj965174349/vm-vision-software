using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Forms;
using HalconDotNet;
using System.Diagnostics;
using VM.Halcon.Model;
using VM.Halcon.Config;
using System.IO;

namespace VM.Halcon
{
    /// <summary>
    /// halcon鼠标缩放控件
    ///
    /// 描述:
    ///      1, 必须首先通过this.HobjectToHimage(HObject hobject)传入图片,此图片称为"背景图"
    ///      2, 有了背景图,就可以通过本控件自定义的 this.DispObj(HObject hObj)显示HObject,类似原方法
    ///      3,默认显示红色,DispObj(HObject hObj,string color)可显示其他颜色
    /// </summary>
    public partial class VMHWindowControl : UserControl
    {
        #region 私有变量定义.
        public HWindow /**/
        hv_window; //halcon窗体控件的句柄 this.mCtrl_HWindow.HalconWindow;
        private ContextMenuStrip /**/
        hv_MenuStrip; //右键菜单控件

        // 窗体控件右键菜单内容
        ToolStripMenuItem fitWindow_strip; //适应窗口
        ToolStripMenuItem fitImage_strip; //适应图片
        ToolStripMenuItem saveImg_strip; //保存图像
        ToolStripMenuItem saveWindow_strip; //保存截图
        ToolStripMenuItem barVisible_strip; //显示状态
        ToolStripMenuItem crossVisible_strip; //显示十字
        ToolStripMenuItem histogram_strip;
        ToolStripMenuItem openImage_strip; //打开图片
        private HImage /**/
        hv_image; //缩放时操作的图片  此处千万不要使用hv_image = new HImage(),不然在生成控件dll的时候,会导致无法序列化,去你妈隔壁,还好老子有版本控制,不然都找不到这种恶心问题
        public int /**/
            hv_imageWidth,
            hv_imageHeight; //图片宽,高
        private string /**/
        str_imgSize; //图片尺寸大小 5120X3840
        private bool /**/
        drawModel = false; //绘制模式下,不允许缩放和鼠标右键菜单
        #endregion
        public ViewWindow WindowH; /**/ //ViewWindow
        public HWindowControl hControl; /**/ // 当前halcon窗口
        public double positionX,
            positionY;

        public static bool IsDesignMode() //是否处于设计模式判断
        {
            bool returnFlag = false;
#if DEBUG
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime)
            {
                returnFlag = true;
            }
            else if (Process.GetCurrentProcess().ProcessName == "devenv")
            {
                returnFlag = true;
            }
#endif
            return returnFlag;
        }

        /// <summary>
        /// 视图互斥锁：所有会改 HALCON 窗口 / part / 显示列表的操作都用**同一把**锁。
        ///
        /// 这里原来用的是 lock (this)（本控件对象），而 HWndCtrl 内部用的是 ViewSyncRoot，
        /// 两把锁的获取顺序是相反的：
        ///   本类：控件锁（DispObj/ShowHImage）→ 视图锁（HWndCtrl.DispObj）；
        ///   刷图：视图锁（displayImage/Repaint）→ 控件锁（_roiController 重画时回调）。
        /// 流程运行中主界面一拖拽改变大小，UI 线程与流程线程就可能互相等对方手里的锁，
        /// 现场表现就是整个界面「未响应」。统一成一把锁后，这个互等从结构上不存在了。
        /// </summary>
        private object ViewLock
        {
            get
            {
                ViewWindow w = WindowH;
                if (w != null && w._hWndControl != null) return w._hWndControl.ViewSyncRoot;
                return this;
            }
        }

        /// <summary>
        /// 初始化控件
        /// </summary>
        public VMHWindowControl()
        {
            InitializeComponent();
            //
            WindowH = new ViewWindow(mCtrl_HWindow);
            hControl = this.mCtrl_HWindow;
            WindowH._hWndControl.PaintCrossEvent += PaintCross;
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime)
            {
                return;
            }
            hv_window = this.mCtrl_HWindow.HalconWindow;
            //设定鼠标按下时图标的形状
            //'arrow'  'default' 'crosshair' 'text I-beam' 'Slashed circle' 'Size All'
            //'Size NESW' 'Size S' 'Size NWSE' 'Size WE' 'Vertical Arrow' 'Hourglass'
            // hv_window.SetMshape("Hourglass");
            fitWindow_strip = new ToolStripMenuItem("适应窗口");
            fitWindow_strip.Click += new EventHandler((s, e) => DispImageFitWindow());
            fitImage_strip = new ToolStripMenuItem("适应图片");
            fitImage_strip.Click += new EventHandler((s, e) => DispImageFitImage());
            barVisible_strip = new ToolStripMenuItem("显示/隐藏图像信息");
            barVisible_strip.CheckOnClick = true;
            barVisible_strip.CheckedChanged += new EventHandler(barVisible_strip_CheckedChanged);
            crossVisible_strip = new ToolStripMenuItem("显示/隐藏十字");
            crossVisible_strip.CheckOnClick = true;
            crossVisible_strip.CheckedChanged += new EventHandler(
                crossVisible_strip_CheckedChanged
            );
            m_CtrlHStatusLabelCtrl.Visible = false;
            mCtrl_HWindow.Height = this.Height;
            saveImg_strip = new ToolStripMenuItem("保存原始图像");
            saveImg_strip.Click += new EventHandler((s, e) => SaveImage());
            saveWindow_strip = new ToolStripMenuItem("保存缩略图像");
            saveWindow_strip.Click += new EventHandler((s, e) => SaveWindowDump());
            openImage_strip = new ToolStripMenuItem("打开图片");
            openImage_strip.Click += new EventHandler((s, e) => OpenImage());
            histogram_strip = new ToolStripMenuItem("显示直方图(H)");
            histogram_strip.CheckOnClick = true;
            histogram_strip.Checked = false;
            hv_MenuStrip = new ContextMenuStrip();
            hv_MenuStrip.Items.Add(fitWindow_strip);
            hv_MenuStrip.Items.Add(fitImage_strip);
            hv_MenuStrip.Items.Add(new ToolStripSeparator());
            hv_MenuStrip.Items.Add(crossVisible_strip);
            hv_MenuStrip.Items.Add(barVisible_strip);
            hv_MenuStrip.Items.Add(new ToolStripSeparator());
            hv_MenuStrip.Items.Add(saveImg_strip);
            hv_MenuStrip.Items.Add(saveWindow_strip);
            hv_MenuStrip.Items.Add(new ToolStripSeparator());
            hv_MenuStrip.Items.Add(openImage_strip);

            fitWindow_strip.Enabled = false;
            fitImage_strip.Enabled = false;
            crossVisible_strip.Enabled = false;
            barVisible_strip.Enabled = false;
            histogram_strip.Enabled = false;
            saveImg_strip.Enabled = false;
            saveWindow_strip.Enabled = false;

            mCtrl_HWindow.ContextMenuStrip = hv_MenuStrip;
            // 绘制模式被判定为残留时，HWndCtrl 会自己清掉 drawModel 并抛出事件，
            // 这里走属性 setter 补一次（恢复右键菜单、同步 ViewWindow 状态）。
            if (WindowH != null && WindowH._hWndControl != null)
            {
                WindowH._hWndControl.DrawModelStuckRecovered += () =>
                {
                    try { this.DrawModel = false; } catch { }
                };
            }
            // 尺寸变化时不能直接 DispImageFitImage()：它会 ClearUserView() 清掉用户快照。
            // 循环运行时布局/状态条/滚动条微变会频繁触发 SizeChanged，导致用户缩放的
            // 视图被周期性打回整图左上角（闪烁）。改为保留用户视图的专用处理。
            // 另外这里只做「登记 + 防抖」，真正进 HALCON 是在 120ms 后的计时器里：
            // 拖拽改变显示区域时 SizeChanged 一秒来几十次，逐次进 HALCON 会让 UI 线程
            // 长时间不处理消息，现场表现就是「拖拽调整大小时未响应」。
            mCtrl_HWindow.SizeChanged += new EventHandler((s, e) => RequestFitOnResize());

            // 句柄创建晚于首次送图的时序兜底：控件还没创建窗柄时 HWindowControl
            // 会把 ImagePart 赋值静默丢弃，等窗柄建好后 HALCON 窗口的 part 就是
            // 默认的 128x128 —— 屏幕上是「图像左上角被放大」，而这段时序里
            // 通常也不会再触发 SizeChanged（尺寸早就定了）。
            mCtrl_HWindow.HandleCreated += new EventHandler((s, e) =>
            {
                try
                {
                    if (!this.IsHandleCreated) return;
                    this.BeginInvoke(new Action(() =>
                    {
                        try { DispImageFitImageOnResize(); } catch { }
                    }));
                }
                catch (Exception) { }
            });
        }

        private void DisposeManagedResources()
        {
            // 窗口关闭/销毁时一定要退出绘制模式。
            // 绘制循环的 finally 里有「只让最新一轮复位」的判断（跨窗口的全局代号），
            // 一旦该窗口不是最新一轮，DrawModel 就会被留在 true；窗口对象被复用后
            // 表现为「滚轮和拖拽全都没反应」。这里直接复位，避免残留跨窗口传播。
            try
            {
                this.DrawModel = false;
            }
            catch
            {
            }

            try
            {
                if (WindowH != null && WindowH._hWndControl != null)
                {
                    WindowH._hWndControl.PaintCrossEvent -= PaintCross;
                }
            }
            catch
            {
            }

            try
            {
                if (mCtrl_HWindow != null)
                {
                    mCtrl_HWindow.ContextMenuStrip = null;
                    mCtrl_HWindow.HMouseMove -= HWindowControl_HMouseMove;
                    mCtrl_HWindow.MouseLeave -= mCtrl_HWindow_MouseLeave;
                }
            }
            catch
            {
            }

            try
            {
                WindowH?.ClearWindow();
            }
            catch
            {
            }

            try
            {
                hv_image?.Dispose();
                hv_image = null;
            }
            catch
            {
            }

            try
            {
                hv_MenuStrip?.Dispose();
                hv_MenuStrip = null;
            }
            catch
            {
            }

            try
            {
                WindowH?.Dispose();
                WindowH = null;
            }
            catch
            {
            }

            hControl = null;
            hv_window = null;
        }

        /// <summary>
        /// 绘制模式下,不允许缩放和鼠标右键菜单
        /// </summary>
        public bool DrawModel
        {
            get => drawModel;
            set
            {
                //缩放控制
                if (WindowH != null)
                {
                    WindowH.setDrawModel(value);
                }
                //绘制模式 不显示右键菜单
                if (mCtrl_HWindow != null)
                {
                    mCtrl_HWindow.ContextMenuStrip = value ? null : hv_MenuStrip;
                }
                drawModel = value;
            }
        }

        /// <summary>
        /// 设置image,初始化控件参数
        /// </summary>
        public HImage Image
        {
            get => this.hv_image;
            set
            {
                if (value == null) return;
                try
                {
                    // 这里不再立刻 Dispose 上一张图。
                    // 上一张图同时还在显示列表 HObjImageList 里，马上释放会出现
                    // 「UI 线程正在重绘它、采集线程已经把它 dispose」的窗口，
                    // 极端情况下画面会花掉/闪一下。交给下一次 addImageShow 的
                    // ClearList() 在 UI 线程里统一释放即可。
                    hv_image = value;
                    hv_image.GetImageSize(out hv_imageWidth, out hv_imageHeight);
                    str_imgSize = String.Format("W:{0},H:{1}", hv_imageWidth, hv_imageHeight);
                }
                catch (Exception) { }
                if (this.InvokeRequired)
                {
                    this.Invoke(
                        new Action(() =>
                        {
                            ChangeEnable();
                        })
                    );
                }
                else
                {
                    ChangeEnable();
                }
            }
        }

        private void ChangeEnable()
        {
            fitWindow_strip.Enabled = true;
            fitImage_strip.Enabled = true;
            barVisible_strip.Enabled = true;
            crossVisible_strip.Enabled = true;
            histogram_strip.Enabled = true;
            saveImg_strip.Enabled = true;
            saveWindow_strip.Enabled = true;
            WindowH.displayImage(hv_image);
            PaintCross();
            // 每次换图都按用户的勾选状态重建状态条：
            // ClearWindow 会清窗口，若不在这里恢复，重新拍照后信息条就一直不显示。
            SyncStatusBar();
        }

        /// <summary>
        /// 按右键菜单「显示/隐藏图像信息」的勾选状态，同步底部状态条与鼠标事件订阅。
        /// 只由 Checked 这一个状态驱动，避免 ClearWindow / 换图把 Visible 单独改掉后
        /// 出现「菜单仍勾选、信息却不见了」的不一致。
        /// </summary>
        private void SyncStatusBar()
        {
            if (barVisible_strip == null || m_CtrlHStatusLabelCtrl == null || mCtrl_HWindow == null)
            {
                return;
            }

            bool show = barVisible_strip.Checked;
            m_CtrlHStatusLabelCtrl.Visible = show;

            // 先摘再挂，保证幂等，避免一次鼠标移动触发多次灰度计算
            mCtrl_HWindow.HMouseMove -= HWindowControl_HMouseMove;
            if (show)
            {
                mCtrl_HWindow.HMouseMove += HWindowControl_HMouseMove;
                // 新图进来立刻刷新尺寸，不必等鼠标移动才更新
                m_CtrlHStatusLabelCtrl.Text = str_imgSize ?? string.Empty;
            }
        }

        /// <summary>
        /// 获得halcon窗体控件的句柄
        /// </summary>
        public IntPtr HWindowHalconID => this.mCtrl_HWindow.HalconWindow;

        public HWindowControl getHWindowControl()
        {
            return this.mCtrl_HWindow;
        }

        public void ClearROI()
        {
            if (crossVisible_strip.Checked)
            {
                PaintCross();
            }
            else
            {
                WindowH.ClearWindow();
                if (Image != null && Image.IsInitialized())
                {
                    WindowH.displayImageWithoutFit(Image);
                }
            }
        }

        void crossVisible_strip_CheckedChanged(object sender, EventArgs e)
        {
            if (crossVisible_strip.Checked)
            {
                PaintCross();
            }
            else
            {
                WindowH._hWndControl.Repaint();
            }
        }

        /// <summary>
        /// 画中心十字。十字是直接 DispLine 画到窗口像素上的（不在显示列表里），
        /// 所以由 HWndCtrl.Repaint / ClearROI 通过 PaintCrossEvent 在每次重绘末尾补画，
        /// 连续采集或重新拍照时才能一直保持。
        /// </summary>
        private void PaintCross()
        {
            if (crossVisible_strip == null || !crossVisible_strip.Checked) return;
            // 图像尺寸还没同步时不要画，否则十字会落在 (0,0)
            if (hv_imageWidth <= 0 || hv_imageHeight <= 0) return;

            try
            {
                double row = hv_imageHeight / 2.0;
                double col = hv_imageWidth / 2.0;
                mCtrl_HWindow.HalconWindow.SetColor("green");
                //小十字
                mCtrl_HWindow.HalconWindow.DispLine(row - 5, col, row + 5, col);
                mCtrl_HWindow.HalconWindow.DispLine(row, col - 5, row, col + 5);
                //大十字-横（中心留空）
                mCtrl_HWindow.HalconWindow.DispLine(row, col + 50, row, col * 2);
                mCtrl_HWindow.HalconWindow.DispLine(row, 0, row, col - 50);
                //大十字-竖
                mCtrl_HWindow.HalconWindow.DispLine(0, col, row - 50, col);
                mCtrl_HWindow.HalconWindow.DispLine(row + 50, col, row * 2, col);
            }
            catch (Exception) { }
            finally
            {
                // 十字把绘图色留在 green，恢复成与 Repaint 一致的默认色，
                // 避免影响下一帧 ROI / 文字标注的颜色。
                try { mCtrl_HWindow.HalconWindow.SetColor("black"); }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 状态条 显示/隐藏 CheckedChanged事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void barVisible_strip_CheckedChanged(object sender, EventArgs e)
        {
            this.SuspendLayout();
            SyncStatusBar();
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        public void showStatusBar()
        {
            barVisible_strip.Checked = true;
            // Checked 已经是 true 时不会触发 CheckedChanged，这里显式同步一次
            SyncStatusBar();
        }

        /// <summary>
        /// 保存窗体截图到本地
        /// </summary>
        private void SaveWindowDump()
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Filter = "PNG图像|*.png"; //|所有文件|*.*
            sfd.FilterIndex = 1;
            if (sfd.ShowDialog() == DialogResult.OK)
            {
                if (string.IsNullOrEmpty(sfd.FileName))
                {
                    return;
                }

                HWindow hWindow = new HWindow();
                Image.GetImagePointer1(out string type, out int width, out int height);
                hWindow.OpenWindow(0,0,width,height,0,"buffer","");
                hWindow.SetPart(0,0,height - 1, width - 1);
                WindowH._hWndControl.Repaint(hWindow);
                HOperatorSet.DumpWindowImage(out var hvImage, hWindow);
                HOperatorSet.WriteImage(
                    hvImage,
                    Path.GetExtension(sfd.FileName).Replace(".", ""),
                    0,
                    sfd.FileName
                );
                hWindow.CloseWindow();
            }
        }

        /// <summary>
        /// 保存原始图片到本地
        /// </summary>
        private void SaveImage()
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Filter = "PNG图像|*.png|BMP图像|*.bmp|JPG图像|*.jpg"; //|所有文件|*.*
            sfd.FilterIndex = 1;
            if (sfd.ShowDialog() == DialogResult.OK)
            {
                if (string.IsNullOrEmpty(sfd.FileName))
                {
                    return;
                }
                FileInfo _FileInfo = new FileInfo(sfd.FileName);
                HOperatorSet.WriteImage(
                    hv_image,
                    Path.GetExtension(sfd.FileName).Replace(".", ""),
                    0,
                    sfd.FileName
                );
            }
        }

        /// <summary>
        /// 打开图片
        /// </summary>
        public void OpenImage()
        {
            try
            {
                OpenFileDialog openFileDialog = new OpenFileDialog();
                openFileDialog.Filter =
                    "所有图像文件 | *.bmp; *.pcx; *.png; *.jpg; *.gif;*.tif; *.ico; *.dxf; *.cgm; *.cdr; *.wmf; *.eps; *.emf";
                if (openFileDialog.ShowDialog() == DialogResult.OK)
                {
                    HTuple ImagePath = openFileDialog.FileName;
                    HImage image = new HImage();
                    image.ReadImage(ImagePath);
                    this.HobjectToHimage(image);
                }
            }
            catch (HalconException ex)
            {
                throw ex;
            }
        }

        /// <summary>
        /// 连续采集等高频刷新场景：送图但保持当前视图（不做 fit）。
        /// 不能走 Image setter —— 它每帧都会 ResetWindow(true) 适应图片，
        /// 会把用户手动缩放/拖动的视图重置掉。
        /// 这里同步图像尺寸信息，让中心十字、图像信息条按新图计算；
        /// displayImageWithoutFit 内部的 Repaint 会自动补画十字。
        /// </summary>
        public void DisplayImageWithoutFit(HImage image)
        {
            if (image == null || !image.IsInitialized()) return;
            try
            {
                image.GetImageSize(out hv_imageWidth, out hv_imageHeight);
                str_imgSize = String.Format("W:{0},H:{1}", hv_imageWidth, hv_imageHeight);
            }
            catch (Exception) { }

            // 首次只通过本方法送图时，右键菜单项默认还是 disabled
            fitWindow_strip.Enabled = true;
            fitImage_strip.Enabled = true;
            barVisible_strip.Enabled = true;
            crossVisible_strip.Enabled = true;
            histogram_strip.Enabled = true;
            saveImg_strip.Enabled = true;
            saveWindow_strip.Enabled = true;

            WindowH.displayImageWithoutFit(image);
            SyncStatusBar();
        }

        /// <summary>
        /// 图片适应大小显示在窗体
        /// </summary>
        /// <param name="hw_Ctrl">halcon窗体控件</param>
        public void DispImageFitImage()
        {
            try
            {
                // 点「适应图片」= 想让窗口回到可正常操作的状态。
                // 绘制/涂抹循环是阻塞 UI 线程的，此刻还能点菜单就说明没有活动绘制会话，
                // 这里强制退出绘制模式是安全的；不退的话滚轮/左键会一直被 drawModel 拦住，
                // 现场就是「画面停在被放大的一处、怎么滚都不动，点适应图片才恢复」。
                this.DrawModel = false;
                this.WindowH.ResetWindowImage(true);
                PaintCross();
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 图片适应大小显示在窗体
        /// </summary>
        /// <param name="hw_Ctrl">halcon窗体控件</param>
        public void DispImageFitWindow()
        {
            try
            {
                this.DrawModel = false;   // 同「适应图片」：一键回到可操作状态
                this.WindowH.ResetWindowImage(false);
                PaintCross();
            }
            catch (Exception) { }
        }

        #region 尺寸变化适配（2026-12-02）
        // 现场问题：主界面拖拽调整显示区域大小时，整个软件未响应（只在现场机器上出现）。
        // 根因方向：SizeChanged 每来一次就同步进 HALCON 改 part + 补画十字，
        // 而流程线程此刻也在同一块 HALCON 窗口上刷图，UI 线程一旦在那里等锁/等窗口，
        // 就会长时间不处理消息 → Windows 判定未响应。
        // 处理三条：
        //   1. 防抖：连续 SizeChanged 合并成最后一次，隔 120ms 再做；
        //   2. UI 线程只用 TryEnter 拿视图锁，拿不到立刻放弃，绝不阻塞；
        //   3. 放弃时把「重新适配」记成标记，交给流程线程下一帧送图时补做。
        private System.Windows.Threading.DispatcherTimer _fitOnResizeTimer;
        private int _fitOnResizeRetry;
        private const int FitOnResizeRetryMax = 8;

        /// <summary>
        /// 从隐藏变可见（切页签、最小化恢复、停靠重排后重新显示）时，
        /// HALCON 窗口内容也可能已经被系统丢弃，而尺寸没变、根本不触发 SizeChanged，
        /// 表现同样是「一块黑，动一下鼠标滚轮才恢复」。
        /// 复用同一套防抖 + 重放流程。
        /// </summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            try
            {
                // 藏在不可见的页签/面板里时不做，等真正显示出来再说
                if (this.Visible) RequestFitOnResize();
                else StopFitOnResizeTimer();
            }
            catch (Exception) { }
        }

        /// <summary>SizeChanged 入口：只登记 + 重启防抖计时器，不在这里碰 HALCON</summary>
        private void RequestFitOnResize()
        {
            _fitOnResizeRetry = 0;
            ArmFitOnResizeTimer(120);
        }

        private void ArmFitOnResizeTimer(int ms)
        {
            try
            {
                if (_fitOnResizeTimer == null)
                {
                    // 默认构造函数用当前线程的 Dispatcher（此处必为 UI 线程）
                    _fitOnResizeTimer = new System.Windows.Threading.DispatcherTimer();
                    _fitOnResizeTimer.Tick += (s, e) => DispImageFitImageOnResize();
                }
                _fitOnResizeTimer.Interval = TimeSpan.FromMilliseconds(ms);
                _fitOnResizeTimer.Stop();
                _fitOnResizeTimer.Start();
            }
            catch (Exception) { }
        }

        private void StopFitOnResizeTimer()
        {
            try
            {
                if (_fitOnResizeTimer != null) _fitOnResizeTimer.Stop();
            }
            catch (Exception) { }
        }
        #endregion

        /// <summary>
        /// 窗口尺寸变化时的适配：用户缩放过就保留其视图，不清快照。
        /// 与右键菜单「适应图片」的区别是后者会主动清掉用户视图。
        /// </summary>
        private void DispImageFitImageOnResize()
        {
            StopFitOnResizeTimer();
            try
            {
                // 布局过程中控件会被临时改成 0 尺寸（隐藏页签、面板折叠、停靠重排），
                // 这时算出来的 part 是退化的，重新显示后就成了「左上角被放大很多」。
                // 0 尺寸 / 不可见时一律不动视图，等真正可见且有尺寸再处理。
                if (mCtrl_HWindow == null) return;
                if (mCtrl_HWindow.Width <= 0 || mCtrl_HWindow.Height <= 0) return;
                if (!this.Visible) return;

                // 视图锁被流程线程占着（正在刷图）时立刻放弃，绝不等待：
                // 稍后重试，并同时挂上「下一帧送图补做」的标记，两条路谁先到谁做。
                if (!this.WindowH.TryResetWindowImageOnResize(0, PaintCross))
                {
                    this.WindowH._hWndControl.RequestResizeFit();
                    if (++_fitOnResizeRetry <= FitOnResizeRetryMax)
                    {
                        ArmFitOnResizeTimer(150);
                    }
                    return;
                }
                _fitOnResizeRetry = 0;
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 鼠标在空间窗体里滑动,显示鼠标所在位置的灰度值
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void HWindowControl_HMouseMove(object sender, HMouseEventArgs e)
        {
            if (hv_image != null && barVisible_strip.Checked)
            {
                try
                {
                    string str_value;
                    HOperatorSet.CountChannels(hv_image, out HTuple channel_count);
                    hv_window.GetMpositionSubPix(
                        out positionY,
                        out positionX,
                        out int button_state
                    );
                    string str_position = string.Format(
                        "X: {0:0000}, Y: {1:0000}",
                        positionX,
                        positionY
                    );
                    bool _isXOut = (positionX < 0 || positionX >= hv_imageWidth);
                    bool _isYOut = (positionY < 0 || positionY >= hv_imageHeight);
                    if (!_isXOut && !_isYOut)
                    {
                        if (channel_count == 1)
                        {
                            double grayVal = hv_image.GetGrayval((int)positionY, (int)positionX);
                            str_value = string.Format("Gray: {0:000.0}", grayVal);
                        }
                        else if (channel_count == 3)
                        {
                            HImage _RedChannel = hv_image.AccessChannel(1);
                            HImage _GreenChannel = hv_image.AccessChannel(2);
                            HImage _BlueChannel = hv_image.AccessChannel(3);
                            double grayValRed = _RedChannel.GetGrayval(
                                (int)positionY,
                                (int)positionX
                            );
                            double grayValGreen = _GreenChannel.GetGrayval(
                                (int)positionY,
                                (int)positionX
                            );
                            double grayValBlue = _BlueChannel.GetGrayval(
                                (int)positionY,
                                (int)positionX
                            );
                            _RedChannel.Dispose();
                            _GreenChannel.Dispose();
                            _BlueChannel.Dispose();
                            str_value = String.Format(
                                "|  {0:000.0}, {1:000.0}, {2:000.0}",
                                "R:" + grayValRed,
                                "G:" + grayValGreen,
                                "B:" + grayValBlue
                            );
                        }
                        else
                        {
                            str_value = "";
                        }
                        m_CtrlHStatusLabelCtrl.Text =
                            str_imgSize + "    " + str_position + "    " + str_value;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex.Message);
                }
            }
        }

        public void ClearWindow()
        {
            try
            {
                this.Invoke(
                    new Action(() =>
                    {
                        //this.hv_image = null;
                        // 清窗口不应该改变用户的显示偏好：保留勾选状态与状态条可见性，
                        // 否则每次重新拍照都要再去右键勾一次「显示图像信息」。
                        SyncStatusBar();
                        fitWindow_strip.Enabled = false;
                        //histogram_strip.Enabled = false;
                        saveImg_strip.Enabled = false;
                        saveWindow_strip.Enabled = false;
                        mCtrl_HWindow.HalconWindow.ClearWindow();
                        WindowH.ClearWindow();
                        PaintCross();
                    })
                );
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());
            }
        }

        public void HobjectToHimage(HObject hobject)
        {
            if (hobject == Image)
            {
                return;
            }
            if (hobject == null || !hobject.IsInitialized())
            {
                ClearWindow();
                return;
            }
            this.Image = new HImage(hobject);
        }

        #region 缩放后,再次显示传入的HObject
        /// <summary>
        /// 默认红颜色显示
        /// </summary>
        /// <param name="hObj">传入的region.xld,image</param>
        public void DispObj(HObject hObj, bool isFillDis)
        {
            lock (ViewLock)
            {
                WindowH.DispHobject(hObj, null, isFillDis);
            }
        }

        public void DispObj(HObject hObj)
        {
            lock (ViewLock)
            {
                WindowH.DispHobject(hObj, null, false);
            }
        }

        /// <summary>
        /// 重新开辟内存保存 防止被传入的HObject在其他地方dispose后,不能重现
        /// </summary>
        /// <param name="hObj">传入的region.xld,image</param>
        /// <param name="color">颜色</param>
        public void DispObj(HObject hObj, string color, bool isFillDis)
        {
            lock (ViewLock)
            {
                WindowH.DispHobject(hObj, color, isFillDis);
            }
        }

        public void DispObj(HObject hObj, string color)
        {
            lock (ViewLock)
            {
                WindowH.DispHobject(hObj, color, false);
            }
        }

        private void mCtrl_HWindow_Click(object sender, EventArgs e)
        {
            //int button_state;
            //hv_window.GetMpositionSubPix(out PositionY, out PositionX, out button_state);
        }
        #endregion
        /// <summary>
        /// 鼠标离开事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void mCtrl_HWindow_MouseLeave(object sender, EventArgs e)
        {
            //避免鼠标离开窗口,再返回的时候,图表随着鼠标移动
            WindowH.mouseleave();
        }

        /// <summary>
        /// 显示he文件
        /// </summary>
        /// <param name="he"></param>
        public void ShowHImage(RImage hobject)
        {
            try
            {
                if (hobject == null)
                    return;
                HobjectToHimage(hobject);
                foreach (HRoi roi in hobject.mHRoi)
                {
                    if (roi != null)
                    {
                        lock (ViewLock)
                        {
                            WindowH.DispHobject(roi.hobject, roi.drawColor, false);
                        }
                    }
                    else
                    {
                        if (roi != null && roi.hobject.IsInitialized())
                        {
                            DispObj(roi.hobject, roi.drawColor, false);
                        }
                    }
                }
                foreach (HText roi in hobject.mHText)
                {
                    if (roi != null && roi.roiType == HRoiType.文字显示)
                    {
                        lock (ViewLock)
                        {
                            WindowH.DispText(roi);
                        }
                    }
                    else
                    {
                        if (roi != null && roi.hobject.IsInitialized())
                        {
                            DispObj(roi.hobject, roi.drawColor, false);
                        }
                    }
                }
            }
            catch { }
        }

        #region 涂抹部分
        /// <summary>灰度值，坐标位置</summary>
        public string message;

        ///<summary>喷涂区域</summary>
        public HRegion BrushRegion;

        ///<summary>掩膜区域</summary>
        public HRegion MaskRegion;
        private int StateView;
        public List<HObjectEntry> HObjList;
        #endregion
        /// <summary>
        /// 擦除区域
        /// </summary>
        /// <param name="Row"></param>
        /// <param name="Column"></param>
        /// <param name="zoomWndFactor"></param>
        public HRegion Eraser(double Row, double Column, double zoomWndFactor)
        {
            BrushRegion = new HRegion();
            using (HRegion tmpDiff = new HRegion())
            {
                tmpDiff.GenEmptyRegion();
                if (10 * zoomWndFactor < 1)
                {
                    BrushRegion.GenCircle(Row, Column, 0.5);
                }
                else
                {
                    BrushRegion.GenCircle(Row, Column, 10 * zoomWndFactor);
                }
                if (Row >= 0 && Column >= 0)
                {
                    if (MaskRegion == null)
                    {
                        MaskRegion = new HRegion();
                        MaskRegion = tmpDiff.Difference(BrushRegion);
                    }
                    else
                        MaskRegion = MaskRegion.Difference(BrushRegion);
                    return BrushRegion;
                }
                else
                {
                    return BrushRegion;
                }
            }
        }

        /// <summary>
        ///  喷涂区域
        /// </summary>
        /// <param name="Row"></param>
        /// <param name="Column"></param>
        /// <param name="zoomWndFactor"></param>
        public HRegion Paint(double Row, double Column, double zoomWndFactor)
        {
            BrushRegion = new HRegion();
            using (HRegion tmpAdd = new HRegion())
            {
                tmpAdd.GenEmptyRegion();
                if (10 * zoomWndFactor < 1)
                {
                    BrushRegion.GenCircle(Row, Column, 0.5);
                }
                else
                {
                    BrushRegion.GenCircle(Row, Column, 10 * zoomWndFactor);
                }
                if (Row >= 0 && Column >= 0)
                {
                    if (MaskRegion == null)
                    {
                        MaskRegion = new HRegion();
                        MaskRegion = tmpAdd.Union2(BrushRegion);
                    }
                    else
                        MaskRegion = MaskRegion.Union2(BrushRegion);
                    return BrushRegion;
                }
                else
                {
                    return BrushRegion;
                }
            }
        }

        //是否涂抹
        private bool blnDraw = false;
        private HRegion brushRegion = new HRegion();

        // 获取图像的当前显示部分
        private int current_beginRow,
            current_beginCol,
            current_endRow,
            current_endCol;

        /// <summary>
        /// 绘制任意屏蔽区域
        /// </summary>
        /// <param name="region"></param>
        /// <returns></returns>
        public HRegion SetROI(HRegion region, int drawMode)
        {
            hv_window.SetDraw("fill"); //margin
            this.mCtrl_HWindow.Focus(); //必须先聚焦
            try
            {
                mCtrl_HWindow.HMouseMove -= HWindowControl_HMouseMove;
                blnDraw = true;
                double Row = 0,
                    Column = 0;
                #region "循环,等待涂抹"
                brushRegion.GenRectangle1(0.0, 0, 3, 3);
                //鼠标状态
                int hv_Button = 0;
                // 4为鼠标右键
                while (hv_Button != 4)
                {
                    //一直在循环,需要让halcon控件也响应事件,不然到时候跳出循环,之前的事件会一起爆发触发,
                    Application.DoEvents();
                    //获取鼠标坐标
                    try
                    {
                        hv_window.GetMpositionSubPix(out Row, out Column, out hv_Button);
                        hv_window.GetPart(
                            out current_beginRow,
                            out current_beginCol,
                            out current_endRow,
                            out current_endCol
                        );
                        double d = Math.Sqrt(
                            Math.Pow(current_endRow - current_beginRow, 2)
                                + Math.Pow(current_endCol - current_beginCol, 2)
                        );
                        //brushRegion.GenCircle(Row, Column, d / 50.0);
                        brushRegion.GenRectangle1(Row - 2, Column - 2, Row + 2, Column + 2);
                    }
                    catch (HalconException ex)
                    {
                        Debug.WriteLine(ex.Message);
                        hv_Button = 0;
                    }
                    //check if mouse cursor is over window
                    if (Row >= 0 && Column >= 0)
                    {
                        //1为鼠标左键
                        if (hv_Button == 1)
                        {
                            //画出笔刷
                            switch (drawMode)
                            {
                                case 0:

                                    {
                                        if (region != null && region.IsInitialized())
                                            region = region.Union2(brushRegion);
                                        else
                                            region = brushRegion;
                                    }
                                    break;
                                case 1:
                                    region = region.Difference(brushRegion);
                                    break;
                                default:
                                    MessageBox.Show("设置错误");
                                    break;
                            } //end switch
                        } //end if
                    }
                    HOperatorSet.SetSystem("flush_graphic", "false"); //magical 20171028 防止画面闪烁
                    hv_window.DispObj(hv_image);
                    //hv_window.SetLineWidth(1.2);
                    hv_window.SetColor("magenta"); //这一段也必须放在中间
                    //hv_window.SetRgba(255, 0, 0, 120);
                    hv_window.SetColor("orange");
                    if (region != null)
                        hv_window.DispObj(region);
                    HOperatorSet.SetSystem("flush_graphic", "true"); //很奇怪必须放在这里,不能把下面的给包含进去 magical20171028

                    double a = 1;
                    double b = 50;
                    //brushRegion.FillUpShape("red", a, b);
                    if (drawMode == 0)
                    {
                        hv_window.SetColor("red");
                    }
                    else
                        hv_window.SetColor("green");
                    if (brushRegion != null)
                        hv_window.DispObj(brushRegion);
                    hv_window.SetColor("#00ff00a0");
                    //hv_window.SetRgba(255, 0, 0, 120);
                } //end while
                #endregion
                blnDraw = false;
                mCtrl_HWindow.HMouseMove += HWindowControl_HMouseMove;
                return region;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex.Message);
                return null;
            }
        }
    }
}
