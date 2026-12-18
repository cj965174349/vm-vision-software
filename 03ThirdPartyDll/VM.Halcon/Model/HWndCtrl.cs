using System;
using System.Collections;
using HalconDotNet;
using VM.Halcon.Config;
using VM.Halcon.Diagnostics;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace VM.Halcon.Model
{
	public delegate void IconicDelegate(int val);
	public delegate void FuncDelegate();

    /// <summary>
    /// This class works as a wrapper class for the HALCON window
    /// HWindow. HWndCtrl is in charge of the visualization.
    /// You can move and zoom the visible image part by using GUI component 
    /// inputs or with the mouse. The class HWndCtrl uses a graphics stack 
    /// to manage the iconic objects for the display. Each object is linked 
    /// to a graphical context, which determines how the object is to be drawn.
    /// The context can be changed by calling changeGraphicSettings().
    /// The graphical "modes" are defined by the class GraphicsContext and 
    /// map most of the dev_set_* operators provided in HDevelop.
    /// </summary>
    public class HWndCtrl
    {
        /// <summary>显示ROI</summary>
        public const int MODE_INCLUDE_ROI = 1;
        /// <summary>不显示ROI</summary>
		public const int MODE_EXCLUDE_ROI = 2;
        /// <summary>对鼠标事件不执行任何操作</summary>
        public const int MODE_VIEW_NONE = 10;
        /// <summary>缩放在鼠标事件上执行</summary>
        public const int MODE_VIEW_ZOOM = 11;
        /// <summary>在鼠标事件上执行移动</summary>
        public const int MODE_VIEW_MOVE = 12;
        /// <summary>对鼠标事件进行放大</summary>
        public const int MODE_VIEW_ZOOMWINDOW = 13;
        /// <summary>擦除</summary>
        public const int MODE_ERASER = 14;
        /// <summary>喷涂</summary>
        public const int MODE_PAINT = 15;
        /// <summary>设置ROI模式的常数:ROI正符号。</summary>
        public const int MODE_ROI_POS = 21;
        /// <summary>设置ROI模式的常数:负的ROI符号。</summary>
        public const int MODE_ROI_NEG = 22;
        /// <summary>设置ROI模式的常数:没有模型区域计算为/// 所有ROI对象的总和.</summary>
        public const int MODE_ROI_NONE = 23;
        /// <summary>描述为新图像发出信号的委托消息</summary>
        public const int EVENT_UPDATE_IMAGE = 31;
        /// <summary>常量描述从文件中读取图像时发出错误信号的委托消息 </summary>
        public const int ERR_READING_IMG = 32;
        /// <summary>常量在定义图形上下文时，将委托消息描述为信号错误</summary>
        public const int ERR_DEFINING_GC = 33;
        /// <summary>描述模型区域更新的常数</summary>
        public const int EVENT_UPDATE_ROI = 50;
        public const int EVENT_CHANGED_ROI_SIGN = 51;
        /// <summary>描述模型区域更新的常数</summary>
        public const int EVENT_MOVING_ROI = 52;
        public const int EVENT_DELETED_ACTROI = 53;
        public const int EVENT_DELETED_ALL_ROIS = 54;
        public const int EVENT_ACTIVATED_ROI = 55;
        public const int EVENT_CREATED_ROI = 56;
        /// <summary> 可以放置在图形上的HALCON对象的最大数量,堆栈不丢失。对于每个额外的对象，第一个条目,被再次从栈中移除。</summary>
        private const int MAXNUMOBJLIST = 2;//原始值为50 实际上2都可以,因这里只是存储背景图片
        public Action PaintCrossEvent;
        private int ViewState;
        private bool MousePressed = false;
        private double StartX, StartY;
        /// <summary>HALCON window</summary>
        private HWindowControl ViewPort;
        /// <summary>ROIController的实例，它管理ROI交互</summary>
        private ROIController ROIManager;
        /// <summary>绘制例程和是否响应鼠标事件 </summary>
        private int DispROI;
        /// <summary>缩放事件开关</summary>
        public bool drawModel = false;
        #region 基本参数，如窗口尺寸和显示图像部分
        private int WindowWidth, WindowHeight, ImageWidth, ImageHeight, PrevCompX, PrevCompY;
        private int[] CompRangeX;
        private int[] CompRangeY;
        /// <summary> 图像坐标，用于描述HALCON窗口中显示的图像部分 </summary>
        private double ImgRow1, ImgCol1, ImgRow2, ImgCol2, StepSizeX, StepSizeY;
        /// <summary>抛出异常时的错误消息</summary>
        public string ExceptionText = "";
        /// <summary>委托发送通知消息到其他类 </summary>
        public FuncDelegate AddInfoDelegate;
        /// <summary>通知HWndCtrl实例的失败任务 </summary>
        public IconicDelegate NotifyIconObserver;
        private HWindow ZoomWindow;
        /// <summary> 缩放操作</summary>
        private double ZoomWndFactor, ZoomAddOn;
        private int ZoomWndSize;

        /// <summary>
        /// 用户是否手动缩放/平移过视图。
        /// true 时循环刷图保留当前视图（不做整图 fit），避免每帧把用户缩放弹回整图造成闪烁/偏移；
        /// 只有用户主动"适应图片/适应窗口"时才清零，恢复自动适配。
        /// 滚轮事件与刷图 Invoke 都在 UI 线程，读写无竞态。
        /// </summary>
        public bool UserViewChanged = false;

        /// <summary>
        /// 用户视图快照。旧方案只靠 UserViewChanged 标志，AddIconicVar 一旦判定尺寸变化
        /// 就会 SetImagePart(整图) 并清零标志，导致流程里多个显示模块交替送图时视图被弹掉。
        /// 现在缩放/平移成功后立即存快照，每次刷图送完图再恢复，确保用户视图稳定保持。
        /// </summary>
        private double _userRow1, _userCol1, _userRow2, _userCol2, _userZoomFactor;
        private System.Drawing.Rectangle _userImagePart;
        private bool _hasUserViewSnapshot = false;
        private int _userImageWidth = 0;
        private int _userImageHeight = 0;
        private DateTime _lastWheelTime = DateTime.MinValue;

        /// <summary>
        /// 当前视图（ImgRow1..ImgCol2）是按多大的窗口像素尺寸算出来的。
        /// 窗口宽高比一变，同一块矩形被 HALCON 硬拉到新窗口上就是「图像被拉伸变形」
        /// （2026-12-10 现场：缩放软件窗口后主界面图像变形）。
        /// 记下这个尺寸，才能在 resize 后按原来的缩放比例换算出新窗口下的可见范围。
        /// </summary>
        private int _viewWinW = -1, _viewWinH = -1;
        /// <summary>用户视图快照对应的窗口像素尺寸（同上，用于 resize 后换算快照）</summary>
        private int _snapWinW = -1, _snapWinH = -1;
        /// <summary>窗口尺寸还不确定时做过整图兜底，等尺寸确定后要重新适配一次</summary>
        private bool _needFitWhenSized = false;

        #region 视图互斥与交互保护（2026-11-26 第九轮）
        // 现场问题：循环运行（流程线程 25fps 送图）时左键拖拽图像乱跳，停掉循环就正常。
        // 原因不是拖拽算术，而是「拖拽基准」和「后台刷图」互相踩：
        //   · 拖拽位移原来用 HALCON 给的 e.X（= 按当前 part 换算的图像坐标），
        //     后台每帧送图时只要改动了一次 part（尺寸变化 → SetImagePart、fit、
        //     快照恢复、SizeChanged 适配），下一帧的 e.X 就换了参照系，位移算错 → 跳。
        //   · 两边（UI 线程拖拽 / 流程线程送图）同时改 part 与 ImgRow1..ImgCol2，
        //     还会读到「一半新一半旧」的中间状态。
        // 对策：
        //   1. 拖拽改用「光标在控件内的像素增量」，与 part 完全无关，任何 part 改动都不影响跟手；
        //   2. 用户交互期间（按下~松开、滚轮后 300ms）后台刷图一律不动视图；
        //   3. 所有改 part / 改视图状态的地方用同一把锁串行化。
        #endregion
        /// <summary>视图状态互斥锁：拖拽/缩放与后台刷图共用</summary>
        public readonly object ViewSyncRoot = new object();

        /// <summary>
        /// 尝试进入视图锁（不等待/限时等待）。**UI 线程只允许走这个入口**：
        /// 流程线程正常刷图时会较长时间持有视图锁，UI 线程若在 resize 里用 lock 死等，
        /// 两边一旦交叉（UI 已进入 HALCON、流程持锁等 UI 消息）就是永久未响应。
        /// 拿不到锁就放弃本次、稍后重试，界面始终保持可响应。
        /// </summary>
        public bool TryEnterViewLock(int timeoutMs)
        {
            return Monitor.TryEnter(ViewSyncRoot, timeoutMs);
        }

        /// <summary>与 <see cref="TryEnterViewLock"/> 配对，必须在 finally 中调用</summary>
        public void ExitViewLock()
        {
            Monitor.Exit(ViewSyncRoot);
        }

        /// <summary>
        /// 请求「下一次送图时按当前窗口尺寸重新适配视图」。
        ///
        /// 用途：UI 线程 resize 时若视图锁被流程线程占着，就把这件事**交给流程线程**
        /// 在下一帧里做（它本来就持锁、也只在自己的线程里调 HALCON），
        /// 避免 UI 线程去抢 HALCON 窗口造成互等。
        /// </summary>
        public void RequestResizeFit()
        {
            Interlocked.Exchange(ref _pendingResizeFit, 1);
        }

        /// <summary>取出并清除「下一次送图重新适配」标记</summary>
        public bool ConsumeResizeFit()
        {
            return Interlocked.Exchange(ref _pendingResizeFit, 0) == 1;
        }

        private int _pendingResizeFit;

        private DateTime _lastInteractUtc = DateTime.MinValue;
        /// <summary>拖拽时上一次的光标位置（控件客户区像素）</summary>
        private int _dragLastClientX, _dragLastClientY;

        /// <summary>标记一次用户交互，交互刚结束的一小段时间内也不要动视图</summary>
        private void MarkInteraction()
        {
            _lastInteractUtc = DateTime.UtcNow;
        }

        /// <summary>
        /// 用户是否正在（或刚刚）操作视图。
        /// 循环运行时刷图/尺寸变化据此跳过一切 part 改动，避免把用户视图顶掉。
        /// </summary>
        public bool IsUserInteracting
        {
            get
            {
                if (MousePressed) return true;
                return (DateTime.UtcNow - _lastInteractUtc).TotalMilliseconds < 300;
            }
        }

        /// <summary>保存当前用户视图（缩放/平移成功后调用）</summary>
        public void CaptureUserView()
        {
            // 退化 part 不能进快照，否则每帧刷图都会把坏视图恢复回来。
            if (ImgCol2 - ImgCol1 < 2 || ImgRow2 - ImgRow1 < 2) return;

            System.Drawing.Rectangle part = ViewPort.ImagePart;
            if (part.Width < 2 || part.Height < 2) return;

            _userRow1 = ImgRow1;
            _userCol1 = ImgCol1;
            _userRow2 = ImgRow2;
            _userCol2 = ImgCol2;
            _userZoomFactor = ZoomWndFactor;
            _userImagePart = part;
            _userImageWidth = ImageWidth;
            _userImageHeight = ImageHeight;
            _hasUserViewSnapshot = true;
            // 快照必须记下当时窗口的像素尺寸：窗口宽高比变了以后，
            // 直接按旧矩形恢复就是「同一块矩形拉到新窗口」→ 图像拉伸变形。
            _snapWinW = ViewPort != null ? ViewPort.Width : -1;
            _snapWinH = ViewPort != null ? ViewPort.Height : -1;
            _viewWinW = _snapWinW;
            _viewWinH = _snapWinH;
        }

        /// <summary>
        /// 快照是否属于当前这张图。流程里不同模块可能送出不同尺寸的图，
        /// 把按大图算出来的 part 恢复到小图上，就会显示成「某一块被放大」的画面，
        /// 下一帧又换回大图 → 来回闪。尺寸不一致时视为无快照，按整图重新适配。
        /// </summary>
        public bool IsSnapshotForCurrentImage
        {
            get
            {
                return _hasUserViewSnapshot
                    && _userImageWidth == ImageWidth
                    && _userImageHeight == ImageHeight;
            }
        }

        /// <summary>恢复用户视图（循环刷图送完新图后调用）</summary>
        public void RestoreUserView()
        {
            lock (ViewSyncRoot)
            {
                RestoreUserViewCore();
            }
        }

        private void RestoreUserViewCore()
        {
            if (!_hasUserViewSnapshot) return;

            // 快照本身坏掉（宽高 <2）就直接丢弃，别把退化 part 恢复回窗口。
            if (_userImagePart.Width < 2 || _userImagePart.Height < 2)
            {
                _hasUserViewSnapshot = false;
                UserViewChanged = false;
                return;
            }

            double r1 = _userRow1, c1 = _userCol1, r2 = _userRow2, c2 = _userCol2;

            // 图片尺寸与快照不一致：流程里不同模块会交替送不同尺寸的图（原图 / 缩放图 / 裁切图），
            // 这时按比例把用户视图映射到新图上，而不是「丢弃快照 + 重新 fit」。
            // 旧做法每遇到一张不同尺寸的图就把视图弹回整图，下一帧又恢复，
            // 循环运行时表现就是画面来回跳、拖拽也跟不住。
            if (_userImageWidth > 0 && _userImageHeight > 0
                && ImageWidth > 0 && ImageHeight > 0
                && (ImageWidth != _userImageWidth || ImageHeight != _userImageHeight))
            {
                double sx = (double)ImageWidth / _userImageWidth;
                double sy = (double)ImageHeight / _userImageHeight;
                r1 *= sy; r2 *= sy;
                c1 *= sx; c2 *= sx;
            }

            // 窗口宽高比变了（拉宽/拉高/最大化/停靠重排）：
            // 快照里的矩形是旧窗口比例下的，直接恢复就是「同一块矩形硬拉到新窗口」
            // → 圆变椭圆，图像被拉伸。这里先按原缩放比例换算出新窗口下的可见范围。
            AdaptRectToWindow(ref r1, ref c1, ref r2, ref c2, _snapWinW, _snapWinH);

            // 视图没变就不要重复 SetPart：循环运行时这段每帧都会走，
            // 多余的 SetPart/重绘会让画面持续轻微闪烁。
            bool same = Math.Abs(ImgRow1 - r1) < 0.0001
                     && Math.Abs(ImgCol1 - c1) < 0.0001
                     && Math.Abs(ImgRow2 - r2) < 0.0001
                     && Math.Abs(ImgCol2 - c2) < 0.0001
                     && ViewPort.ImagePart.Equals(_userImagePart);
            if (same) return;

            ImgRow1 = r1;
            ImgCol1 = c1;
            ImgRow2 = r2;
            ImgCol2 = c2;
            ZoomWndFactor = _userZoomFactor;

            // 快照本身也可能越界（旧版本存的、或中途换过图），恢复前再校一次，
            // 免得每帧刷图都把「一半露在图像外」的视图恢复回来。
            ClampPartBounds("Restore");

            System.Drawing.Rectangle part = new System.Drawing.Rectangle(
                (int)Math.Round(ImgCol1), (int)Math.Round(ImgRow1),
                Math.Max(2, (int)Math.Round(ImgCol2 - ImgCol1)),
                Math.Max(2, (int)Math.Round(ImgRow2 - ImgRow1)));
            ViewPort.ImagePart = part;

            // 快照同步成「当前这张图」的坐标，换图后第一次换算完就不再重复做缩放映射。
            _userRow1 = ImgRow1;
            _userCol1 = ImgCol1;
            _userRow2 = ImgRow2;
            _userCol2 = ImgCol2;
            _userImagePart = part;
            _userImageWidth = ImageWidth;
            _userImageHeight = ImageHeight;
            _snapWinW = ViewPort.Width;
            _snapWinH = ViewPort.Height;
            _viewWinW = _snapWinW;
            _viewWinH = _snapWinH;
        }

        /// <summary>
        /// 整幅图「适应到 winW×winH 窗口」时所需的可见宽度（图像像素）。
        /// 与 ResetWindowCore 的留边公式保持一致：宽窗口按高度铺，窄窗口按宽度铺。
        /// </summary>
        private double FitVisibleWidth(int winW, int winH)
        {
            if (ImageWidth <= 1 || ImageHeight <= 1 || winW <= 0 || winH <= 0) return 0;
            double ratioWin = (double)winW / (double)winH;
            double ratioImg = (double)ImageWidth / (double)ImageHeight;
            return ratioWin >= ratioImg ? ImageHeight * ratioWin : (double)ImageWidth;
        }

        /// <summary>
        /// 把「按 oldW×oldH 窗口算出来的可见范围」换算到 newW×newH 的窗口上。
        ///
        /// 换算基准是「整图适应窗口」：窗口能放多大，图像就跟着放多大 ——
        /// 拉大窗口图像跟着变大，拉扁窗口图像跟着变扁，而**宽高比始终等于图像自身比例**
        /// （整图状态下还会完整留边显示，不会被裁掉）。
        /// 之前按「屏幕像素密度不变」换算，结果窗口变大图像大小不动、只多露出空白，
        /// 看上去就是「图像没跟着缩放」。
        ///
        /// 换算后 part 的宽高比 == 新窗口宽高比，HALCON 就不会非等比拉变形。
        /// 返回是否真的改了矩形。
        /// </summary>
        private bool AdaptRectToWindow(ref double r1, ref double c1, ref double r2, ref double c2,
                                       int oldW, int oldH)
        {
            try
            {
                if (ViewPort == null) return false;
                int newW = ViewPort.Width, newH = ViewPort.Height;
                if (oldW <= 0 || oldH <= 0 || newW <= 0 || newH <= 0) return false;
                if (oldW == newW && oldH == newH) return false;

                double w = c2 - c1, h = r2 - r1;
                if (w < 2 || h < 2) return false;
                if (double.IsNaN(w) || double.IsNaN(h)) return false;

                double fitOld = FitVisibleWidth(oldW, oldH);
                double fitNew = FitVisibleWidth(newW, newH);
                if (fitOld <= 1 || fitNew <= 1) return false;

                // k = 新窗口的「整图适应尺寸 / 旧窗口的整图适应尺寸」。
                // 整图视图（w == fitOld）时 k 直接把整图放大/缩小到新窗口；
                // 手动放大过则保留同一个放大倍数，图像同样随窗口一起缩放。
                double k = fitNew / fitOld;
                if (double.IsNaN(k) || k <= 0) return false;

                double nw = w * k;
                double nh = nw * (double)newH / (double)newW;  // 宽高比锁定成新窗口的
                if (nw < 2 || nh < 2) return false;
                // 窗口被拉成极长条时不要算出荒谬视图（8 倍以上判定异常，交给上层重新适配）
                if (ImageWidth > 0 && ImageHeight > 0
                    && (nw > ImageWidth * 8.0 || nh > ImageHeight * 8.0)) return false;

                double cx = c1 + w / 2.0, cy = r1 + h / 2.0;
                c1 = cx - nw / 2.0; c2 = cx + nw / 2.0;
                r1 = cy - nh / 2.0; r2 = cy + nh / 2.0;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 窗口尺寸变化后，把当前视图换算到新窗口上：图像按自身比例随窗口一起缩放
        /// （整图视图换算完就是「重新适应窗口」，放大视图保留同一个放大倍数）。
        /// 每帧刷图/每次 resize 适配都可以直接调：窗口没变时只有两次整数比较，立即返回。
        /// 这是「缩放软件窗口后主界面图像被拉伸变形」的正面处理：
        /// HALCON 是把 part 非等比地铺满整个窗口的，只要 part 宽高比和窗口不一致，
        /// 图像就一定被拉长或压扁；光改 part 的位置不管用，必须改宽高。
        /// </summary>
        public void FitCurrentViewToWindow(string tag)
        {
            lock (ViewSyncRoot)
            {
                try
                {
                    if (ViewPort == null || ViewPort.HalconWindow == null) return;
                    int w = ViewPort.Width, h = ViewPort.Height;
                    if (w <= 0 || h <= 0) return;

                    // 之前窗口尺寸不确定（布局中/句柄未建）时按整图兜底过，
                    // 现在有真实尺寸了，按窗口重新适配一次，免得停在"整图拉伸"。
                    if (_needFitWhenSized && ImageWidth > 0 && ImageHeight > 0
                        && !(_hasUserViewSnapshot && UserViewChanged))
                    {
                        _needFitWhenSized = false;
                        ResetWindowCore(true);
                        return;
                    }
                    _needFitWhenSized = false;

                    if (ImageWidth <= 0 || ImageHeight <= 0) { NoteViewWindowSize(w, h); return; }
                    if (ImgCol2 - ImgCol1 < 2 || ImgRow2 - ImgRow1 < 2) { NoteViewWindowSize(w, h); return; }

                    bool sizeChanged = _viewWinW > 0 && _viewWinH > 0
                                    && (_viewWinW != w || _viewWinH != h);

                    double r1 = ImgRow1, c1 = ImgCol1, r2 = ImgRow2, c2 = ImgCol2;
                    if (AdaptRectToWindow(ref r1, ref c1, ref r2, ref c2, _viewWinW, _viewWinH))
                    {
                        ImgRow1 = r1; ImgCol1 = c1; ImgRow2 = r2; ImgCol2 = c2;
                        ClampPartBounds(tag);
                        ApplyInternalPart(tag);
                        // 快照与当前视图是同一份内容，跟着一起换，否则下一帧
                        // RestoreUserView 又会把旧比例的矩形恢复回来。
                        // 窗口尺寸也一并记成"当前窗口" —— 否则下一帧恢复时会再按
                        // 旧窗口→新窗口换算一次，等于把同一份缩放乘两遍，画面会突然跳大。
                        if (_hasUserViewSnapshot)
                        {
                            _userRow1 = ImgRow1; _userCol1 = ImgCol1;
                            _userRow2 = ImgRow2; _userCol2 = ImgCol2;
                            _userImagePart = ViewPort.ImagePart;
                            _userImageWidth = ImageWidth;
                            _userImageHeight = ImageHeight;
                            _snapWinW = w;
                            _snapWinH = h;
                        }
                    }
                    else if (sizeChanged)
                    {
                        // 换算不出来（窗口被拉成极长条、比例超出 8 倍上限等）时，
                        // 宁可退回「适应图片」，也不要让画面停在拉伸状态。
                        ResetWindowCore(true);
                        return;
                    }
                    NoteViewWindowSize(w, h);
                }
                catch (Exception) { }
            }
        }

        private void NoteViewWindowSize(int w, int h)
        {
            _viewWinW = w;
            _viewWinH = h;
        }

        /// <summary>
        /// 只把内部记录的视图写进窗口 part，不修改 ImageWidth/ImageHeight。
        /// （SetImagePart 会顺手把 ImageWidth/ImageHeight 覆盖成 part 的右下角，
        ///   换图时那样写会把图像尺寸改坏，所以这里单独一个入口。）
        /// </summary>
        private void ApplyInternalPart(string tag = "Apply")
        {
            try
            {
                if (ViewPort == null || ViewPort.HalconWindow == null) return;
                int x = (int)Math.Round(ImgCol1);
                int y = (int)Math.Round(ImgRow1);
                int w = (int)Math.Round(ImgCol2 - ImgCol1);
                int h = (int)Math.Round(ImgRow2 - ImgRow1);
                if (w < 2 || h < 2) return;
                ViewPort.ImagePart = new System.Drawing.Rectangle(x, y, w, h);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 校验内部视图是否真的落到了 HALCON 窗口上，没落到就用 SetPart 直接补一次。
        /// 
        /// 现场问题（2026-11-26 第一次采图停在被放大的左上角）：
        /// HWindowControl.ImagePart 只是控件的缓存，窗口句柄还没创建（模块刚打开、
        /// 控件还在布局、句柄正在重建）时赋值会被静默丢弃；等句柄创建出来，
        /// HALCON 窗口的 part 就是默认的 (0,0,127,127) —— 屏幕上是「图像左上角被放大」。
        /// 此时内部记录可能已经正确，靠 EnsurePartConsistent 也补不上（它只在 Repaint 时
        /// 比对、且用同一个失效通道写）。这里在显示结束后主动读一次真实 part，
        /// 不一致就直接调 HalconWindow.SetPart，绕过控件缓存。
        /// </summary>
        public void EnsureViewApplied(string tag)
        {
            using (HangWatchdog.Phase("Halcon.EnsureView"))
            {
                lock (ViewSyncRoot)
                {
                    try
                    {
                        if (ViewPort == null || ViewPort.HalconWindow == null) return;
                        if (ImageWidth <= 0 || ImageHeight <= 0) return;
                        if (!IsPartSane()) return;

                        int x = (int)Math.Round(ImgCol1);
                        int y = (int)Math.Round(ImgRow1);
                        int w = (int)Math.Round(ImgCol2 - ImgCol1);
                        int h = (int)Math.Round(ImgRow2 - ImgRow1);
                        if (w < 2 || h < 2) return;

                        ViewPort.HalconWindow.GetPart(out int r1, out int c1, out int r2, out int c2);
                        if (Math.Abs(c1 - x) <= 2 && Math.Abs(r1 - y) <= 2
                            && Math.Abs((c2 - c1) - w) <= 2 && Math.Abs((r2 - r1) - h) <= 2)
                        {
                            return;
                        }

                        LogInteractDiag(tag, string.Format(
                            "part 未落到窗口，强制写回 [{0},{1} {2}x{3}]（窗口原为 [{4},{5}..{6},{7}]）",
                            x, y, w, h, r1, c1, r2, c2), true);
                        ViewPort.HalconWindow.SetPart(y, x, y + h, x + w);
                    }
                    catch (Exception) { }
                }
            }
        }

        /// <summary>是否存在有效的用户视图快照</summary>
        public bool HasUserViewSnapshot => _hasUserViewSnapshot;

        private int _forceFitNextDisplay = 0;

        /// <summary>
        /// 要求「下一次送图」强制按适应图片显示，即使此刻刚滚过滚轮
        /// （IsUserInteracting 的 300ms 冷却）、即使有用户视图快照。
        /// 采集图像每次采图都要重新适配整图，不能沿用上一次的缩放；
        /// 但循环刷图仍需要冷却保护，所以用一次性标记区分这两条路径。
        /// </summary>
        public void RequestForceFit()
        {
            System.Threading.Interlocked.Exchange(ref _forceFitNextDisplay, 1);
        }

        /// <summary>取出并清除「强制适应图片」标记</summary>
        public bool ConsumeForceFit()
        {
            return System.Threading.Interlocked.Exchange(ref _forceFitNextDisplay, 0) == 1;
        }

        /// <summary>
        /// 窗口当前还没有一个可用的视图（首次送图、视图记录被清零、part 停在默认值）。
        /// 此时即使「用户正在交互」也必须做一次整图适配，否则画面会停在被放大的左上角。
        /// </summary>
        public bool NeedsInitialFit => !IsPartSane();

        /// <summary>用户主动适应图片/窗口时弃用快照</summary>
        public void ClearUserView()
        {
            _hasUserViewSnapshot = false;
            UserViewChanged = false;
        }

        #region part 自愈（2026-11-26 第七轮）
        // 现场现象：循环运行中缩放/拖动时，画面会「突然显示放大很多的左上角」。
        // 那个画面正是 HALCON 窗口的**默认 part**：(0, 0, 窗口高-1, 窗口宽-1)，
        // 也就是「按窗口像素 1:1 显示图像左上角」。HALCON 在窗口句柄被重建
        // （控件重新挂到新的 WinFormsHost、HwndHost 重建、句柄被销毁后重建等）时
        // 会把 part 悄悄复位成这个默认值，而我们的内部记录 ImgRow1..ImgCol2 还是用户的视图，
        // 两边一旦不同步，之后所有缩放都以错误的 part 为基准，越缩越偏。
        // 解决办法：每次重绘前用内部记录去校验真实 part，不一致就立刻写回。
        private static int _partRepairLogCount = 0;
        private static readonly object _partRepairLogLock = new object();

        /// <summary>
        /// 内部记录的视图（ImgRow1..ImgCol2）是否是一个「可用」的矩形。
        /// 采集/换图/句柄重建的时序错乱时，这些字段可能残留成 0 尺寸、
        /// NaN 或远远超出图像范围的值；此时任何按百分比算的缩放/拖拽都算不出结果，
        /// 表现为「画面停在放大的一处，滚轮和拖拽都没反应」。判为不可用时由调用方主动恢复。
        /// </summary>
        private bool IsPartSane()
        {
            try
            {
                if (ViewPort == null || ViewPort.HalconWindow == null) return false;
                if (ImageWidth <= 0 || ImageHeight <= 0) return false;
                if (ViewPort.Width <= 0 || ViewPort.Height <= 0) return false;

                double w = ImgCol2 - ImgCol1;
                double h = ImgRow2 - ImgRow1;
                if (double.IsNaN(w) || double.IsNaN(h) || double.IsInfinity(w) || double.IsInfinity(h)) return false;
                if (w < 2 || h < 2) return false;
                // 缩小显示时视图会比图像大（留黑边），但不可能大出 8 倍
                if (w > ImageWidth * 8.0 || h > ImageHeight * 8.0) return false;

                // 视图中心必须落在图像范围内（允许极端情况贴边留白）
                double cx = ImgCol1 + w / 2.0;
                double cy = ImgRow1 + h / 2.0;
                if (cx < 0 || cx > ImageWidth || cy < 0 || cy > ImageHeight) return false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 视图异常时的自愈：按当前控件尺寸重新适应整图并重绘。
        /// 只在 IsPartSane() 为 false 时调用，用户滚一下/点一下就能恢复正常。
        /// </summary>
        private void RecoverBadView(string tag)
        {
            LogInteractDiag(tag, "内部视图异常，自动恢复整图", true);
            try
            {
                ResetWindow(true);
            }
            catch (Exception) { }
            try
            {
                Repaint();
            }
            catch (Exception) { }
        }

        /// <summary>用内部记录的用户视图校验并修复窗口 part，返回是否做了修复</summary>
        private bool EnsurePartConsistent(string tag)
        {
            try
            {
                if (ViewPort == null || ViewPort.HalconWindow == null) return false;
                if (ImageWidth <= 0 || ImageHeight <= 0) return false;
                if (ImgCol2 - ImgCol1 < 2 || ImgRow2 - ImgRow1 < 2) return false;
                // 内部记录本身就不合理时绝对不能写回：那样会把「已经正确的 part」
                // 改成脏值，之后滚轮/拖拽全都按错误视图算，现场就是
                // 「画面停在放大的一处、怎么滚都不动，点适应图片才恢复」。
                if (!IsPartSane()) return false;

                int wantX = (int)Math.Round(ImgCol1);
                int wantY = (int)Math.Round(ImgRow1);
                int wantW = (int)Math.Round(ImgCol2 - ImgCol1);
                int wantH = (int)Math.Round(ImgRow2 - ImgRow1);
                if (wantW < 2 || wantH < 2) return false;

                ViewPort.HalconWindow.GetPart(out int r1, out int c1, out int r2, out int c2);

                bool ok = Math.Abs(c1 - wantX) <= 1 && Math.Abs(r1 - wantY) <= 1
                       && Math.Abs((c2 - c1) - wantW) <= 1
                       && Math.Abs((r2 - r1) - wantH) <= 1;
                if (ok) return false;

                LogPartRepair(tag, r1, c1, r2, c2, wantY, wantX, wantH, wantW);

                ViewPort.ImagePart = new System.Drawing.Rectangle(wantX, wantY, wantW, wantH);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void LogPartRepair(string tag, int r1, int c1, int r2, int c2,
                                          int wantRow, int wantCol, int wantH, int wantW)
        {
            lock (_partRepairLogLock)
            {
                if (_partRepairLogCount > 200) return;   // 每进程最多记 200 条，避免日志爆炸
                _partRepairLogCount++;
                try
                {
                    string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Log");
                    if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                    string file = System.IO.Path.Combine(dir,
                        "PartRepair_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                    string line = string.Format(
                        "{0:HH:mm:ss.fff} [{1}] 实际part=[{2},{3}-{4},{5}] 应为=[{6},{7}-{8},{9}]{10}",
                        DateTime.Now, tag, r1, c1, r2, c2,
                        wantRow, wantCol, wantRow + wantH - 1, wantCol + wantW - 1,
                        Environment.NewLine);
                    System.IO.File.AppendAllText(file, line, System.Text.Encoding.UTF8);
                }
                catch (Exception)
                {
                    // 日志失败不影响显示
                }
            }
        }
        #endregion

        #region 文字标记随图像缩放（2026-11-12）
        /// <summary>
        /// 文字标记是否跟随图像放大。默认开启；设为 false 可恢复为「固定像素字号」的旧行为。
        /// 影响所有通过 HText / ViewWindow.DispText 显示的文字（YOLO 标签、测量标注等）。
        /// </summary>
        public static bool TextScaleWithImage = true;
        /// <summary>文字缩放的最小倍率：图像缩小时不再把字一起缩小，避免看不清</summary>
        public static double TextScaleMin = 1.0;
        /// <summary>文字缩放的最大倍率：防止高倍放大时字号爆炸、遮挡画面</summary>
        public static double TextScaleMax = 6.0;
        /// <summary>换算后字号的绝对上限（像素）</summary>
        public static int TextScaleMaxFontSize = 120;
        /// <summary>
        /// 文字高度占「窗口短边」的上限比例。
        ///
        /// HALCON 的字号单位是**窗口像素**，与图像无关：主界面图像区被拖得很小之后，
        /// 窗口只剩几百像素、图像被缩到十几分之一，同一句 14 号字占的比例就从 1% 涨到 5% 以上，
        /// 一屏几十个标签直接糊成一整块绿。这里按窗口短边封顶，**只压小、不放大**，
        /// 所以窗口正常时行为不变。
        /// </summary>
        public static double TextMaxWindowRatio = 0.035;
        /// <summary>封顶后的绝对下限（字号）。再小就纯粹是一团点，没有可读性了。</summary>
        public static int TextMinWindowFontSize = 4;

        /// <summary>
        /// 计算「相对整图适配窗口」的放大倍率。
        /// ViewPort.ImagePart.Width 是当前可见的图像列数，ImageWidth 是整图列数；
        /// 整图显示时 = 1，滚轮放大后 &gt; 1。
        /// </summary>
        private double GetTextScaleFactor()
        {
            if (!TextScaleWithImage) return 1.0;
            try
            {
                if (ImageWidth <= 0 || ViewPort == null) return 1.0;
                double partWidth = ViewPort.ImagePart.Width;
                if (partWidth <= 0) return 1.0;
                double factor = ImageWidth / partWidth;
                if (double.IsNaN(factor) || double.IsInfinity(factor)) return 1.0;
                if (factor < TextScaleMin) factor = TextScaleMin;
                if (factor > TextScaleMax) factor = TextScaleMax;
                return factor;
            }
            catch
            {
                return 1.0;
            }
        }

        /// <summary>按当前缩放倍率换算文字字号（放大跟随图像；窗口太小时按窗口短边封顶）</summary>
        private int GetScaledFontSize(int baseSize)
        {
            if (!TextScaleWithImage || baseSize <= 0) return baseSize;
            int size = (int)Math.Round(baseSize * GetTextScaleFactor());
            if (size < baseSize) size = baseSize;
            if (size > TextScaleMaxFontSize) size = TextScaleMaxFontSize;
            return LimitFontToWindow(size);
        }

        /// <summary>
        /// 把字号压到「不超过窗口短边的 TextMaxWindowRatio」。
        /// 只在窗口很小时生效（窗口正常时算出来的上限远大于传入字号，原样返回）。
        /// 上限按 200ms 缓存：一屏几十上百个标签会把这里调上百次，
        /// 每次都去查 GetWindowExtents 没必要，窗口尺寸也不可能在 200ms 内反复跳。
        /// </summary>
        private int LimitFontToWindow(int pt)
        {
            if (pt <= 0) return pt;
            try
            {
                if (ViewPort == null || ViewPort.HalconWindow == null) return pt;

                long now = Environment.TickCount;
                if (_fontCapPt > 0 && (uint)(now - _fontCapTick) < 200)
                {
                    return pt > _fontCapPt ? _fontCapPt : pt;
                }

                HTuple winRow, winCol, winW, winH;
                HOperatorSet.GetWindowExtents(ViewPort.HalconWindow,
                    out winRow, out winCol, out winW, out winH);
                double w = winW.D, h = winH.D;
                if (w <= 1 || h <= 1) return pt;

                double shortSide = Math.Min(w, h);
                // SetFont 在 Windows 下内部会 ×1.13677 把字号换算成像素高度，这里先除回去
                double maxPt = shortSide * TextMaxWindowRatio / 1.13677;
                if (maxPt < TextMinWindowFontSize) maxPt = TextMinWindowFontSize;

                _fontCapPt = (int)Math.Round(maxPt);
                _fontCapTick = now;

                return pt > _fontCapPt ? _fontCapPt : pt;
            }
            catch
            {
                return pt;
            }
        }

        private int _fontCapPt = -1;
        private long _fontCapTick;
        #endregion
        /// <summary> 绘制到HALCON窗口的HALCON对象列表 </summary>
        private ArrayList HObjImageList;
        /// <summary>用于描述图形上下文的实例， HALCON窗口。根据图形设置</summary>
        private GraphicsContext mGC;
        #region 涂抹部分
        /// <summary>灰度值，坐标位置</summary>
        string message;
        HRegion BrushRegion;
        private int StateView;
        public List<HObjectEntry> HObjList;
        #endregion
        #endregion
        /// <summary>初始化图像尺寸、鼠标委托和实例的图形上下文设置。 </summary>
        protected internal HWndCtrl(HWindowControl view)
        {
            ViewPort = view;
            ViewState = MODE_VIEW_NONE;
            WindowWidth = ViewPort.Size.Width;
            WindowHeight = ViewPort.Size.Height;
            ZoomWndFactor = (double)ImageWidth / ViewPort.Width;
            ZoomAddOn = Math.Pow(0.9, 5);
            ZoomWndSize = 150;
            /*default*/
            CompRangeX = new int[] { 0, 100 };
            CompRangeY = new int[] { 0, 100 };
            PrevCompX = PrevCompY = 0;
            DispROI = MODE_INCLUDE_ROI;//1;
            ViewPort.HMouseUp += new HMouseEventHandler(this.MouseUp);
            ViewPort.HMouseDown += new HMouseEventHandler(this.MouseDown);
            ViewPort.HMouseWheel += new HMouseEventHandler(this.MouseWheel);
            ViewPort.HMouseMove += new HMouseEventHandler(this.MouseMoved);
            AddInfoDelegate = new FuncDelegate(dummyV);
            NotifyIconObserver = new IconicDelegate(dummy);
            // graphical stack 
            HObjImageList = new ArrayList(20);
            mGC = new GraphicsContext();
            mGC.gcNotification = new GCDelegate(ExceptionGC);
        }

        private void MouseWheel(object sender, HMouseEventArgs e)
        {
            //关闭缩放事件
            if (drawModel)
            {
                NoteDrawModelBlocked("Wheel", "滚轮被绘制模式丢弃");
                return;
            }
            // 鼠标在窗口外松开时 MouseUp 可能收不到，MousePressed 会一直保持 true。
            // 那只影响 IsUserInteracting（刷图不再 fit），这里顺手复位，避免叠加故障。
            RecoverMousePressedIfStuck("Wheel");
            // 视图记录异常（0 尺寸/NaN/远超图像范围）时，ZoomImage 会因 part 退化直接返回，
            // 用户滚多少下都没反应。这里先自愈成整图，再照常缩放。
            if (!IsPartSane()) RecoverBadView("Wheel");
            // 滚轮节流：触控板/高精度鼠标一次物理滚动会连发多个事件，
            // 若每个事件都缩放，幅度会成倍放大。80ms 内的重复事件丢弃。
            DateTime now = DateTime.Now;
            if ((now - _lastWheelTime).TotalMilliseconds < 80) return;
            _lastWheelTime = now;
            MarkInteraction();

            // 每格缩放 12%（0.88）。现场反馈 5%（0.95）→8%（0.92）后仍偏小，再加大一档。
            // 按 Delta 倍数微调，单格最多算 2 格，避免某些驱动一次给大 Delta 导致跳变。
            double steps = Math.Abs(e.Delta) / 120.0;
            if (steps <= 0) steps = 1;
            if (steps > 2) steps = 2;
            double scale = Math.Pow(e.Delta > 0 ? 0.88 : 1.0 / 0.88, steps);

            // 实测确认：HWindowControl 的 HMouseEventArgs.X/Y 已经是「图像坐标」
            // （窗口 884 像素宽、part 0..2447 时，鼠标在像素 450 处 e.X=1247），
            // 所以这里必须直接传 e.X/e.Y。之前按窗口像素再换算一次是重复换算，
            // 会把缩放锚点算到错误位置，导致滚轮缩放时图像往一侧偏移。
            ZoomImage(e.X, e.Y, scale);
        }
        /// <summary>读取图像的尺寸以调整自己的窗口设置 </summary>
        private void SetImagePart(HImage image)
        {
            string s;
            int w, h;

            image.GetImagePointer1(out s, out w, out h);
            SetImagePart(0, 0, h, w);
        }
        /// <summary>根据左边提供的值调整窗口设置，右上角和右下角 </summary>
        private void SetImagePart(int r1, int c1, int r2, int c2)
        {
            // 退化矩形直接忽略：一旦把 0 宽/0 高的 part 交给 Halcon，
            // 窗口会显示「左上角一点被无限放大」的画面。
            if (r2 <= r1 || c2 <= c1) return;

            ImgRow1 = r1;
            ImgCol1 = c1;
            ImgRow2 = ImageHeight = r2;
            ImgCol2 = ImageWidth = c2;

            System.Drawing.Rectangle rect = ViewPort.ImagePart;
            rect.X = (int)ImgCol1;
            rect.Y = (int)ImgRow1;
            rect.Height = (int)ImageHeight;
            rect.Width = (int)ImageWidth;
            ViewPort.ImagePart = rect;
        }
        /// <summary>设置HALCON窗口中的鼠标事件的视图模式(缩放，移动，放大或无)。 </summary>
        public void SetViewState(int mode)
        {
            ViewState = mode;
            if (ROIManager != null)
                ROIManager.ResetROI();
        }
        /********************************************************************/
        private void dummy(int val)
        {
        }
        private void dummyV()
        {
        }
        /*******************************************************************/
        private void ExceptionGC(string message)
        {
            ExceptionText = message;
            NotifyIconObserver(ERR_DEFINING_GC);
        }

        /// <summary>
        /// Paint or don't paint the ROIs into the HALCON window by 
        /// defining the parameter to be equal to 1 or not equal to 1.
        /// </summary>
        public void SetDispLevel(int mode)
        {
            DispROI = mode;
        }

        /****************************************************************************/
        /*                          graphical element                               */
        /****************************************************************************/
        private void ZoomImage(double x, double y, double scale)
        {
            lock (ViewSyncRoot)
            {
                ZoomImageCore(x, y, scale);
            }
        }

        private void ZoomImageCore(double x, double y, double scale)
        {
            //关闭缩放事件
            if (drawModel)
            {
                return;
            }
            double lengthC, lengthR, percentC, percentR;
            int lenC, lenR;

            // part 已经退化（宽或高 <= 0）时不能再按百分比算锚点，否则会算出 NaN 并写进 part。
            double partW = ImgCol2 - ImgCol1;
            double partH = ImgRow2 - ImgRow1;
            if (partW <= 0.5 || partH <= 0.5)
            {
                return;
            }

            // 锚点必须落在当前视图内。越界时不能「贴边处理」：贴边等于每次都往
            // 左上角挤一点，连续滚动就会一路缩成「左上角被放大很多」。
            // 实测：鼠标移出窗口后滚轮仍会触发，HALCON 给的是**上一次**的位置，
            // 这个旧坐标一旦落在当前 part 之外，贴边缩放就会把视图推到角落。
            // 因此越界时改为以视图中心为锚点。
            if (x < ImgCol1 || x > ImgCol2 || y < ImgRow1 || y > ImgRow2)
            {
                x = (ImgCol1 + ImgCol2) / 2.0;
                y = (ImgRow1 + ImgRow2) / 2.0;
            }

            percentC = (x - ImgCol1) / partW;
            percentR = (y - ImgRow1) / partH;
            if (percentC < 0) percentC = 0;
            if (percentC > 1) percentC = 1;
            if (percentR < 0) percentR = 0;
            if (percentR > 1) percentR = 1;

            lengthC = partW * scale;
            lengthR = partH * scale;

            // 缩到小于 2 个像素就没有意义了（Halcon 会把这一点无限放大）
            if (lengthC < 2 || lengthR < 2)
            {
                return;
            }

            ImgCol1 = x - lengthC * percentC;
            ImgCol2 = x + lengthC * (1 - percentC);

            ImgRow1 = y - lengthR * percentR;
            ImgRow2 = y + lengthR * (1 - percentR);

            // 视图不能跑到图像外面：只限制「视图中心」是不够的（中心可以贴边），
            // 那样放大后拖到图像边角时，part 会有一半落在图像外，屏幕上就是
            // 「只剩放大后的一个角 + 大块黑边」——现场截图正是这个画面。
            ClampPartBounds("Zoom");

            lenC = (int)Math.Round(ImgCol2 - ImgCol1);
            lenR = (int)Math.Round(ImgRow2 - ImgRow1);
            if (lenC < 2 || lenR < 2) return;

            System.Drawing.Rectangle rect = ViewPort.ImagePart;
            rect.X = (int)Math.Round(ImgCol1);
            rect.Y = (int)Math.Round(ImgRow1);
            rect.Width = (lenC > 0) ? lenC : 1;
            rect.Height = (lenR > 0) ? lenR : 1;

            ViewPort.ImagePart = rect;

            double _zoomWndFactor = 1;
            _zoomWndFactor = scale * ZoomWndFactor;

            if (ZoomWndFactor < 0.001 && _zoomWndFactor < ZoomWndFactor)
            {
                //超过一定缩放比例就不在缩放
                ResetWindow();
                ClearUserView();   // 越界复位后回到整图视图
                return;
            }
            if (ZoomWndFactor > 100 && _zoomWndFactor > ZoomWndFactor)
            {
                //超过一定缩放比例就不在缩放
                ResetWindow();
                ClearUserView();   // 越界复位后回到整图视图
                return;
            }
            ZoomWndFactor = _zoomWndFactor;
            UserViewChanged = true;        // 用户已手动缩放，循环刷图应保留该视图
            CaptureUserView();             // 存快照：刷图送新图后会用它恢复视图

            Repaint();
        }
        /// <summary>
        /// Scales the image in the HALCON window according to the 
        /// value scaleFactor
        /// </summary>
        public void ZoomImage(double scaleFactor)
        {

            double midPointX, midPointY;

            if (((ImgRow2 - ImgRow1) == scaleFactor * ImageHeight) &&
                ((ImgCol2 - ImgCol1) == scaleFactor * ImageWidth))
            {
                Repaint();
                return;
            }

            ImgRow2 = ImgRow1 + ImageHeight;
            ImgCol2 = ImgCol1 + ImageWidth;

            midPointX = ImgCol1;
            midPointY = ImgRow1;

            ZoomWndFactor = (double)ImageWidth / ViewPort.Width;
            ZoomImage(midPointX, midPointY, scaleFactor);
        }
        /// <summary>
        /// Scales the HALCON window according to the value scale
        /// </summary>
        public void ScaleWindow(double scale)
        {
            ImgRow1 = 0;
            ImgCol1 = 0;

            ImgRow2 = ImageHeight;
            ImgCol2 = ImageWidth;

            ViewPort.Width = (int)(ImgCol2 * scale);
            ViewPort.Height = (int)(ImgRow2 * scale);

            ZoomWndFactor = ((double)ImageWidth / ViewPort.Width);
        }
        /// <summary>
        /// Recalculates the image-window-factor, which needs to be added to 
        /// the scale factor for zooming an image. This way the zoom gets 
        /// adjusted to the window-image relation, expressed by the equation 
        /// ImageWidth/ViewPort.Width.
        /// </summary>
        public void SetZoomWndFactor()
        {
            ZoomWndFactor = ((double)ImageWidth / ViewPort.Width);
        }
        /// <summary>
        /// Sets the image-window-factor to the value zoomF
        /// </summary>
        public void SetZoomWndFactor(double zoomF)
        {
            ZoomWndFactor = zoomF;
        }
        /*******************************************************************/
        private void MoveImage(double MotionX, double MotionY)
        {
            // 与后台刷图串行化：两边都会改 part 和 ImgRow1..ImgCol2，
            // 不加锁会出现「拖拽读到一半新一半旧」的中间状态 → 画面跳。
            lock (ViewSyncRoot)
            {
            ImgRow1 += -MotionY;
            ImgRow2 += -MotionY;

            ImgCol1 += -MotionX;
            ImgCol2 += -MotionX;

            // 视图必须整块留在图像内：拖到边角时把视图拉回来，而不是让它
            // 一半露在图像外面（那样会显示成「放大后的一个角 + 黑边」）。
            ClampPartBounds("Move");

            // part 只能取整像素，而 ImgCol1/ImgRow1 是 double。
            // 若让两者各自累积小数部分，几十帧后视图和内部状态会错开，
            // 拖拽表现为轻微「发抖」。这里把内部值与真正设定的 part 对齐。
            //
            // 注意：宽高必须由内部记录（ImgCol2-ImgCol1）算，不能沿用
            // ViewPort.ImagePart 里的宽高 —— 万一 HALCON 把 part 复位成了
            // 「窗口像素」，沿用它的宽高就会把用户的缩放比例一次性改成窗口大小，
            // 之后画面看着像「突然放大到某个局部」。
            int rectX = (int)Math.Round(ImgCol1);
            int rectY = (int)Math.Round(ImgRow1);
            int rectW = (int)Math.Round(ImgCol2 - ImgCol1);
            int rectH = (int)Math.Round(ImgRow2 - ImgRow1);
            if (rectW < 2 || rectH < 2)
            {
                // 视图已退化：放弃这一帧，同时恢复整图，避免用户「怎么拖都没反应」
                RecoverBadView("Move");
                return;
            }

            ViewPort.ImagePart = new System.Drawing.Rectangle(rectX, rectY, rectW, rectH);

            ImgCol1 = rectX;
            ImgRow1 = rectY;
            ImgCol2 = rectX + rectW;
            ImgRow2 = rectY + rectH;

            UserViewChanged = true;        // 用户已手动平移，循环刷图应保留该视图
            CaptureUserView();             // 存快照，避免被每帧送图重置

            Repaint();
            }
        }

        /// <summary>
        /// 把视图（part）限制在图像范围内：
        ///  - 视图比图像小（放大状态）：整块必须落在图像内，不许露出图像外的黑边；
        ///  - 视图比图像大（缩小状态）：图像居中，两侧/上下对称留黑。
        /// 现场问题（2026-11-26 第八轮）：原来只把「视图中心」限制在图像内，
        /// 放大后拖到图像边角时 part 会有一半跑到图像外 —— 屏幕上就是
        /// 「只剩放大后的一个角 + 大块黑边」，并且下一次缩放/拖动继续按错误基准走。
        /// </summary>
        private void ClampPartBounds(string tag)
        {
            if (ImageWidth <= 1 || ImageHeight <= 1) return;
            double w = ImgCol2 - ImgCol1;
            double h = ImgRow2 - ImgRow1;
            if (w < 2 || h < 2) return;

            double x = (w >= ImageWidth)
                ? (ImageWidth - w) / 2.0
                : Math.Max(0, Math.Min(ImageWidth - w, ImgCol1));
            double y = (h >= ImageHeight)
                ? (ImageHeight - h) / 2.0
                : Math.Max(0, Math.Min(ImageHeight - h, ImgRow1));

            // 半像素以内算一致，避免每帧都当作越界并反复写 part
            if (Math.Abs(x - ImgCol1) < 0.6 && Math.Abs(y - ImgRow1) < 0.6) return;

            LogViewDiag(tag, ImgRow1, ImgCol1, h, w, y, x);

            ImgCol1 = x;
            ImgCol2 = x + w;
            ImgRow1 = y;
            ImgRow2 = y + h;
        }

        /// <summary>
        /// 视图越界修正的痕迹日志。只记「真的被拉回来了」的情况，
        /// 平时不写文件；万一现场再现可以直接看是谁把视图拖出图像。
        /// </summary>
        private static int _viewDiagCount = 0;
        private static readonly object _viewDiagLock = new object();

        private static void LogViewDiag(string tag, double r1, double c1,
                                        double h, double w, double newR1, double newC1)
        {
            lock (_viewDiagLock)
            {
                if (_viewDiagCount > 200) return;
                _viewDiagCount++;
                try
                {
                    string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Log");
                    if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                    string file = System.IO.Path.Combine(dir,
                        "ViewDiag_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                    string line = string.Format(
                        "{0:HH:mm:ss.fff} [{1}] 视图越界 原=[{2:F0},{3:F0} 尺寸 {4:F0}x{5:F0}] 修正为=[{6:F0},{7:F0}]{8}",
                        DateTime.Now, tag, r1, c1, h, w, newR1, newC1, Environment.NewLine);
                    System.IO.File.AppendAllText(file, line, System.Text.Encoding.UTF8);
                }
                catch (Exception)
                {
                    // 日志失败不影响显示
                }
            }
        }

        /// <summary>
        /// 交互失效诊断日志。
        /// 现场现象：画面停在被放大的一处，滚轮和拖拽都没反应，点「适应图片」才恢复。
        /// 滚轮/拖拽在 drawModel（绘制模式）下是被直接丢弃的，所以要么是绘制模式残留，
        /// 要么是 MousePressed 卡住导致 IsUserInteracting 永久为真。这里把「被拦截」的
        /// 情况记下来，复现时能直接判断是哪一条。
        /// 限频：同一窗口 5 秒内最多一条，避免鼠标移动刷满磁盘。
        /// </summary>
        private DateTime _lastInteractLogUtc = DateTime.MinValue;

        /// <summary>绘制模式被判定为「残留」并自动退出时触发（由 VMHWindowControl 恢复右键菜单）</summary>
        public event Action DrawModelStuckRecovered;

        private int _drawModelBlockCount = 0;

        /// <summary>
        /// 记录一次「因为绘制模式而丢弃鼠标操作」。
        /// 真正的绘制/涂抹里，用户不会连续几十次滚轮或左键；如果连续被拦这么多次，
        /// 说明绘制会话其实早就结束了（finally 里「只让最新一轮复位」的判断是跨窗口的全局代号，
        /// 该窗口不是最新一轮时 DrawModel 就永远留在 true），此时自动退出绘制模式。
        /// </summary>
        private void NoteDrawModelBlocked(string tag, string detail)
        {
            LogInteractDiag(tag, detail);
            // 阈值从 12 降到 3：现场反馈「滚两下没反应就直接认为坏了」，
            // 12 次太多；3 次仍远大于「想缩放时随手滚一下」的量，不会误伤涂抹会话。
            if (++_drawModelBlockCount < 3) return;
            _drawModelBlockCount = 0;
            drawModel = false;
            // 关键结论必须落盘，绕过 5 秒限频
            LogInteractDiag(tag, "连续 3 次滚轮被绘制模式拦截，判定为残留并自动退出绘制模式", true);
            try { DrawModelStuckRecovered?.Invoke(); } catch (Exception) { }
        }

        private void LogInteractDiag(string tag, string detail, bool force = false)
        {
            DateTime now = DateTime.UtcNow;
            if (!force && (now - _lastInteractLogUtc).TotalSeconds < 5) return;
            _lastInteractLogUtc = now;
            try
            {
                string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Log");
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                string file = System.IO.Path.Combine(dir,
                    "InteractDiag_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                string line = string.Format(
                    "{0:HH:mm:ss.fff} [{1}] {2}；绘制模式={3} 鼠标按下={4} 图像={5}x{6} part=[{7:F0},{8:F0} {9:F0}x{10:F0}] 实际part={11}{12}",
                    DateTime.Now, tag, detail, drawModel, MousePressed,
                    ImageWidth, ImageHeight,
                    ImgRow1, ImgCol1, ImgRow2 - ImgRow1, ImgCol2 - ImgCol1,
                    SafeGetPartText(), Environment.NewLine);
                System.IO.File.AppendAllText(file, line, System.Text.Encoding.UTF8);
            }
            catch (Exception)
            {
                // 日志失败不影响显示
            }
        }

        private string SafeGetPartText()
        {
            try
            {
                if (ViewPort == null || ViewPort.HalconWindow == null) return "-";
                ViewPort.HalconWindow.GetPart(out int r1, out int c1, out int r2, out int c2);
                return string.Format("[{0},{1}..{2},{3}]", r1, c1, r2, c2);
            }
            catch (Exception)
            {
                return "-";
            }
        }

        /// <summary>
        /// MousePressed 卡住自愈。
        /// 鼠标在窗口外松开（拖到窗口外放手、切窗口、弹窗抢焦点）时 HMouseUp 收不到，
        /// MousePressed 会一直保持 true。后果是 IsUserInteracting 永久为真：
        ///     · 刷图只重画、不做尺寸适配（换图后 part 还按上一张算 → 画面停在被放大的一处）
        ///     · 尺寸变化时的适配全部跳过
        /// 用真实的按键状态纠正即可，正常拖拽时左键是按下的，不会被误判。
        /// </summary>
        private void RecoverMousePressedIfStuck(string tag)
        {
            if (!MousePressed) return;
            try
            {
                if ((System.Windows.Forms.Control.MouseButtons & System.Windows.Forms.MouseButtons.Left) == 0)
                {
                    MousePressed = false;
                    LogInteractDiag(tag, "MousePressed 卡住已自愈");
                }
            }
            catch (Exception) { }
        }

        /// <summary>把当前视图中心限制在图像范围内（允许图像边缘贴边显示）</summary>
        private void ClampViewCenter()
        {
            if (ImageWidth <= 0 || ImageHeight <= 0) return;
            double w = ImgCol2 - ImgCol1;
            double h = ImgRow2 - ImgRow1;
            if (w <= 0 || h <= 0) return;

            double cx = (ImgCol1 + ImgCol2) / 2.0;
            double cy = (ImgRow1 + ImgRow2) / 2.0;
            double ncx = Math.Max(0, Math.Min(ImageWidth, cx));
            double ncy = Math.Max(0, Math.Min(ImageHeight, cy));

            if (Math.Abs(ncx - cx) > 1e-6)
            {
                ImgCol1 += ncx - cx;
                ImgCol2 += ncx - cx;
            }
            if (Math.Abs(ncy - cy) > 1e-6)
            {
                ImgRow1 += ncy - cy;
                ImgRow2 += ncy - cy;
            }
        }
        /// <summary>
        /// Resets all parameters that concern the HALCON window display 
        /// setup to their initial values and clears the ROI list.
        /// </summary>
        protected internal void ResetAll()
        {
            ImgRow1 = 0;
            ImgCol1 = 0;
            ImgRow2 = ImageHeight;
            ImgCol2 = ImageWidth;

            ZoomWndFactor = (double)ImageWidth / ViewPort.Width;

            System.Drawing.Rectangle rect = ViewPort.ImagePart;
            rect.X = (int)ImgCol1;
            rect.Y = (int)ImgRow1;
            rect.Width = (int)ImageWidth;
            rect.Height = (int)ImageHeight;
            ViewPort.ImagePart = rect;


            if (ROIManager != null)
                ROIManager.ResetVar();
        }
        protected internal void ResetWindow(bool fitImage = false)
        {
            using (HangWatchdog.Phase("Halcon.ResetWindow"))
            {
                lock (ViewSyncRoot)
                {
                    ResetWindowCore(fitImage);
                }
            }
        }

        private void ResetWindowCore(bool fitImage)
        {

            if (ImageHeight == 0 || ImageWidth == 0)
            {
                return;
            }

            // 窗口尺寸取不到（控件还没布局、被隐藏、或正在 SizeChanged 中）时，
            // ratio_win 会变成 0/0=NaN，下面的 (int) 强转会得到 0，
            // part 被写成 0x0 → Halcon 把左上角一点无限放大，看起来就是
            // 「突然显示放大很多的左上角」。这里先兜底，取不到就不动视图。
            double winW = ViewPort.WindowSize.Width;
            double winH = ViewPort.WindowSize.Height;
            if (winW <= 0 || winH <= 0)
            {
                winW = ViewPort.Width;
                winH = ViewPort.Height;
            }
            if (winW <= 0 || winH <= 0)
            {
                // 窗口尺寸取不到（控件还是 0 尺寸、句柄尚未创建）时不能什么都不做：
                // part 会停在 HALCON 默认的 128x128，屏幕上是「图像左上角被放大」，
                // 而且窗口就绪后若没有 SizeChanged 就再没人来修。
                // 先按整图兜底 —— 但这个 part 的宽高比是图像的、不是窗口的，
                // 看着就是「整幅图被拉满窗口」。所以同时挂个标记，
                // 等真正拿到窗口尺寸时由 FitCurrentViewToWindow 重新按窗口适配。
                SetImagePart(0, 0, ImageHeight, ImageWidth);
                _needFitWhenSized = true;
                _viewWinW = -1;
                _viewWinH = -1;
                return;
            }

            double ratio_win = winW / winH;
            double ratio_img = (double)ImageWidth / (double)ImageHeight;
            if (double.IsNaN(ratio_win) || double.IsInfinity(ratio_win) || ratio_win <= 0)
            {
                return;
            }

            int _beginRow, _begin_Col, _endRow, _endCol;
            //
            if (ratio_win >= ratio_img)
            {
                _beginRow = 0;
                _endRow = ImageHeight - 1;
                _begin_Col = (int)(-ImageWidth * (ratio_win / ratio_img - 1d) / 2d);
                _endCol = (int)(ImageWidth + ImageWidth * (ratio_win / ratio_img - 1d) / 2d);
            }
            else
            {
                _begin_Col = 0;
                _endCol = ImageWidth - 1;
                _beginRow = (int)(-ImageHeight * (ratio_img / ratio_win - 1d) / 2d);
                _endRow = (int)(ImageHeight + ImageHeight * (ratio_img / ratio_win - 1d) / 2d);
            }

            // 结果必须是一个有效矩形，否则宁可退回整图，也不要交给 Halcon 一个退化 part。
            if (_endCol - _begin_Col < 2 || _endRow - _beginRow < 2)
            {
                _begin_Col = 0;
                _beginRow = 0;
                _endCol = ImageWidth - 1;
                _endRow = ImageHeight - 1;
            }

            //缩放比例为1
            ZoomWndFactor = 1;

            System.Drawing.Rectangle rect = ViewPort.ImagePart;
            if (fitImage)
            {
                rect.X = (int)_begin_Col;
                rect.Y = (int)_beginRow;
                rect.Width = (int)_endCol - _begin_Col;
                rect.Height = (int)_endRow - _beginRow;
                ViewPort.ImagePart = rect;
            }
            else
            {
                SetImagePart(0, 0, ImageHeight, ImageWidth);
                // 「适应窗口」时 part 是整图，内部记录也必须是整图：
                // 若沿用上面 fit 带的留白矩形，ImgRow1..ImgCol2 与真实 part 对不上，
                // 之后第一次拖拽/缩放会按错误的宽高算比例（画面像被突然放大）。
                _beginRow = 0;
                _begin_Col = 0;
                _endRow = ImageHeight;
                _endCol = ImageWidth;
            }
            ImgRow1 = _beginRow;
            ImgCol1 = _begin_Col;
            ImgRow2 = _endRow;
            ImgCol2 = _endCol;

            // 记下这次视图是按多大的窗口算的：之后窗口尺寸一变，
            // FitCurrentViewToWindow 就靠它把缩放比例原样搬到新窗口上。
            NoteViewWindowSize((int)winW, (int)winH);
        }
        /*************************************************************************/
        /*      			 Event handling for mouse	   	                     */
        /*************************************************************************/
        private void MouseDown(object sender, HMouseEventArgs e)
        {
            //关闭缩放事件
            if (drawModel)
            {
                // 左键只记日志、不计数：涂抹/擦除时用户会反复点左键（画多个点），
                // 用点击次数判定「残留」会误伤正在绘制的会话。滚轮才是可靠信号
                // （绘制中想缩放，滚多少都没反应，才会连续滚几十次）。
                LogInteractDiag("Down", "左键按下被绘制模式丢弃（拖拽无法启动）");
                return;
            }
            // 原来这里每按一次鼠标都 Repaint()（ClearWindow + 全量重画），
            // 在连续采集/循环运行时会造成明显的闪白，且对拖拽没有任何帮助，去掉。
            ViewPort.Cursor = System.Windows.Forms.Cursors.Hand;
            ViewState = MODE_VIEW_MOVE;
            MousePressed = true;
            // 视图记录异常时拖拽也算不出位移（MoveImage 会直接放弃该帧），先恢复整图再拖。
            if (!IsPartSane()) RecoverBadView("Down");
            string ActiveROIId = "";
            if (ROIManager != null && (DispROI == MODE_INCLUDE_ROI))
            {
                ActiveROIId = ROIManager.mouseDownAction(e.X, e.Y);
            }
            switch (ViewState)
            {
                case MODE_VIEW_MOVE:
                    StartX = e.X;
                    StartY = e.Y;
                    // 拖拽锚点用「光标在控件内的像素位置」：它只和屏幕/控件有关，
                    // 不受 part 变化影响，后台刷图改 part 也不会让位移算错。
                    try
                    {
                        System.Drawing.Point cp = ViewPort.PointToClient(System.Windows.Forms.Control.MousePosition);
                        _dragLastClientX = cp.X;
                        _dragLastClientY = cp.Y;
                    }
                    catch
                    {
                        _dragLastClientX = (int)e.X;
                        _dragLastClientY = (int)e.Y;
                    }
                    MarkInteraction();
                    break;

                case MODE_VIEW_NONE:
                    break;
                case MODE_VIEW_ZOOMWINDOW:
                    ActivateZoomWindow((int)e.X, (int)e.Y);
                    break;
                default:
                    break;
            }
            //end of if
        }

        /*******************************************************************/
        private void ActivateZoomWindow(int X, int Y)
        {
            double posX, posY;
            int ZoomZone;

            if (ZoomWindow != null)
                ZoomWindow.Dispose();

            HOperatorSet.SetSystem("border_width", 10);
            ZoomWindow = new HWindow();

            posX = ((X - ImgCol1) / (ImgCol2 - ImgCol1)) * ViewPort.Width;
            posY = ((Y - ImgRow1) / (ImgRow2 - ImgRow1)) * ViewPort.Height;

            ZoomZone = (int)((ZoomWndSize / 2) * ZoomWndFactor * ZoomAddOn);
            ZoomWindow.OpenWindow((int)(posY - (ZoomWndSize / 2)), (int)(posX - (ZoomWndSize / 2)), (int)ZoomWndSize, (int)ZoomWndSize,
                                   ViewPort.HalconID, "visible", "");
            ZoomWindow.SetPart(Y - ZoomZone, X - ZoomZone, Y + ZoomZone, X + ZoomZone);
            Repaint(ZoomWindow);
            ZoomWindow.SetColor("black");
        }
        public void RaiseMouseup()
        {
            MousePressed = false;
            MarkInteraction();

            if (ROIManager != null && (ROIManager.ActiveROIId.Length > 0) && (DispROI == MODE_INCLUDE_ROI))
            {
                ROIManager.NotifyRCObserver(EVENT_UPDATE_ROI);
            }
            else if (ViewState == MODE_VIEW_ZOOMWINDOW)
            {
                ZoomWindow.Dispose();
            }
        }
        /*******************************************************************/
        private void MouseUp(object sender, HMouseEventArgs e)
        {
            //关闭缩放事件
            if (drawModel)
            {
                return;
            }

            MousePressed = false;
            MarkInteraction();

            if (ROIManager != null && (ROIManager.ActiveROIId.Length > 0) && (DispROI == MODE_INCLUDE_ROI))
            {
                ROIManager.NotifyRCObserver(EVENT_UPDATE_ROI);
            }
            else if (ViewState == MODE_VIEW_ZOOMWINDOW)
            {
                ZoomWindow.Dispose();
            }
            PaintCrossEvent?.Invoke();
        }
        /*******************************************************************/
        private void MouseMoved(object sender, HMouseEventArgs e)
        {
            //关闭缩放事件
            if (drawModel)
            {
                LogInteractDiag("Move", "鼠标移动被绘制模式丢弃（拖拽无效）");
                return;
            }
            RecoverMousePressedIfStuck("Move");
            double MotionX, MotionY, PosX, PosY, ZoomZone;
            if (!MousePressed) return;
            if (ROIManager != null && (ROIManager.ActiveROIId.Length > 0) && (DispROI == MODE_INCLUDE_ROI))
            {
                ROIManager.mouseMoveAction(e.X, e.Y);
            }
            else if (ViewState == MODE_VIEW_MOVE)//平移图像
            {
                // 拖拽位移改成「光标在控件内的像素增量 × 当前 图像/窗口 比例」。
                //
                // 以前用 HALCON 给的 e.X/e.Y 做位移：它们是按**当前 part** 换算出来的图像坐标。
                // 循环运行时后台每帧都在送图，只要某一帧改了 part（尺寸变化、fit、快照恢复、
                // SizeChanged 适配），同一个屏幕位置对应的 e.X 就变了，位移立刻算错 → 画面乱跳；
                // 而且锚点如果再用 e.X 推进，还会出现「动一帧停一帧」。
                // 光标像素只和屏幕有关，与 part 无关，任何 part 改动都不会影响跟手度。
                System.Drawing.Point cur;
                try
                {
                    cur = ViewPort.PointToClient(System.Windows.Forms.Control.MousePosition);
                }
                catch
                {
                    cur = new System.Drawing.Point((int)e.X, (int)e.Y);
                }

                double dxPix = cur.X - _dragLastClientX;
                double dyPix = cur.Y - _dragLastClientY;
                if (Math.Abs(dxPix) < 0.5 && Math.Abs(dyPix) < 0.5) return;

                double vw = ViewPort.Width, vh = ViewPort.Height;
                double partW = ImgCol2 - ImgCol1;
                double partH = ImgRow2 - ImgRow1;
                if (vw <= 0 || vh <= 0 || partW < 2 || partH < 2) return;

                // 异常帧保护：单帧跳半个窗口以上一律丢弃（正常拖拽不会这么猛）。
                if (Math.Abs(dxPix) > vw * 0.5 || Math.Abs(dyPix) > vh * 0.5)
                {
                    _dragLastClientX = cur.X;
                    _dragLastClientY = cur.Y;
                    return;
                }

                // 先推进锚点：这一帧的像素位移只结算一次，下次从新位置继续。
                _dragLastClientX = cur.X;
                _dragLastClientY = cur.Y;

                double scaleX = partW / vw;      // 每窗口像素对应多少个图像单位
                double scaleY = partH / vh;

                MarkInteraction();
                MoveImage(dxPix * scaleX, dyPix * scaleY);

                // 拖动过程中不再算灰度值/拼信息条字符串：这些在 500 万像素图上
                // 每次鼠标移动都要跑一遍，是拖拽发涩的主要原因。松手后画面自然刷新。
                return;
            }
            else if (ViewState == MODE_VIEW_ZOOMWINDOW)//局部放大
            {
                HSystem.SetSystem("flush_graphic", "false");
                ZoomWindow.ClearWindow();
                PosX = ((e.X - ImgCol1) / (ImgCol2 - ImgCol1)) * ViewPort.Width;
                PosY = ((e.Y - ImgRow1) / (ImgRow2 - ImgRow1)) * ViewPort.Height;
                ZoomZone = (ZoomWndSize / 2) * ZoomWndFactor * ZoomAddOn;
                ZoomWindow.SetWindowExtents((int)(PosY - (ZoomWndSize / 2)), (int)(PosX - (ZoomWndSize / 2)), ZoomWndSize, ZoomWndSize);
                ZoomWindow.SetPart((int)(e.Y - ZoomZone), (int)(e.X - ZoomZone), (int)(e.Y + ZoomZone), (int)(e.X + ZoomZone));
                Repaint(ZoomWindow);
                HSystem.SetSystem("flush_graphic", "true");
                ZoomWindow.DispLine(-100.0, -100.0, -100.0, -100.0);
            }
            double currX, currY;
            try
            {
                if (HObjList == null || HObjList.Count < 1 || HObjList[0].HObj == null || (HObjList[0].HObj is HImage) == false)
                {
                    return;
                }
                ViewPort.HalconWindow.GetMpositionSubPix(out currY, out currX, out int state);
                HImage hv_image = HObjList[0].HObj as HImage;
                bool _isXOut = true, _isYOut = true;
                string str_imgSize = string.Format("图像:W:{0}*H:{1}", ImageWidth, ImageHeight);
                int channel_count = hv_image.CountChannels();
                string str_position = string.Format("|X:{0:F0},Y:{1:F0}", currX, currY);
                _isXOut = (currX < 0 || currX >= ImageWidth);
                _isYOut = (currY < 0 || currY >= ImageHeight);
                //获取图片当前鼠标位置灰度值。
                string str_value = "";
                if (!_isXOut && !_isYOut)
                {
                    if (channel_count == 1)
                    {
                        double grayVal;
                        grayVal = hv_image.GetGrayval((int)currY, (int)currX);
                        str_value = string.Format("|GrayVal:{0}", grayVal);
                    }
                    else if ((int)channel_count == 3)
                    {
                        double grayValRed, grayValGreen, grayValBlue;
                        using (HImage _RedChannel = hv_image.AccessChannel(1))
                        using (HImage _GreenChannel = hv_image.AccessChannel(2))
                        using (HImage _BlueChannel = hv_image.AccessChannel(3))
                        {
                            grayValRed = _RedChannel.GetGrayval((int)currY, (int)currX);
                            grayValGreen = _GreenChannel.GetGrayval((int)currY, (int)currX);
                            grayValBlue = _BlueChannel.GetGrayval((int)currY, (int)currX);
                        }
                        str_value = string.Format("| R:{0}, G:{1}, B:{2})", grayValRed, grayValGreen, grayValBlue);
                    }
                    message = str_imgSize + str_position + str_value;
                    switch (StateView)
                    {
                        case MODE_ERASER://擦除区域
                            if (state == 1)
                            {   //刷子
                                BrushRegion = ROIManager.Eraser(currY, currX, ZoomWndFactor);
                            }
                            break;
                        case MODE_PAINT://喷涂区域
                            if (state == 1)
                            {   //刷子
                                BrushRegion = ROIManager.Paint(currY, currX, ZoomWndFactor);
                            }
                            break;
                        case MODE_VIEW_NONE:
                            //刷子
                            BrushRegion = new HRegion(0, 0, 0.0);
                            break;
                    }
                    Repaint();
                }
            }
            catch (Exception ex)
            {
                Repaint();
            }
        }

        /// <summary>
        /// To initialize the move function using a GUI component, the HWndCtrl
        /// first needs to know the range supplied by the GUI component. 
        /// For the x direction it is specified by xRange, which is 
        /// calculated as follows: GuiComponentX.Max()-GuiComponentX.Min().
        /// The starting value of the GUI component has to be supplied 
        /// by the parameter Init
        /// </summary>
        public void SetGUICompRangeX(int[] xRange, int Init)
        {
            CompRangeX = xRange;
            int RangeX = xRange[1] - xRange[0];
            PrevCompX = Init;
            StepSizeX = ((double)ImageWidth / RangeX) * (ImageWidth / WindowWidth);
        }

        /// <summary>
        /// To initialize the move function using a GUI component, the HWndCtrl
        /// first needs to know the range supplied by the GUI component. 
        /// For the y direction it is specified by yRange, which is 
        /// calculated as follows: GuiComponentY.Max()-GuiComponentY.Min().
        /// The starting value of the GUI component has to be supplied 
        /// by the parameter Init
        /// </summary>
        public void SetGUICompRangeY(int[] yRange, int Init)
        {
            CompRangeY = yRange;
            int RangeY = yRange[1] - yRange[0];
            PrevCompY = Init;
            StepSizeY = ((double)ImageHeight / RangeY) * (ImageHeight / WindowHeight);
        }

        /// <summary>
        /// Resets to the starting value of the GUI component.
        /// </summary>
        public void ResetGUIInitValues(int xVal, int yVal)
        {
            PrevCompX = xVal;
            PrevCompY = yVal;
        }

        /// <summary>
        /// Moves the image by the value valX supplied by the GUI component
        /// </summary>
        public void MoveXByGUIHandle(int valX)
        {
            double MotionX;

            MotionX = (valX - PrevCompX) * StepSizeX;

            if (MotionX == 0)
                return;

            MoveImage(MotionX, 0.0);
            PrevCompX = valX;
        }

        /// <summary>
        /// Moves the image by the value valY supplied by the GUI component
        /// </summary>
        public void MoveYByGUIHandle(int valY)
        {
            double MotionY;

            MotionY = (valY - PrevCompY) * StepSizeY;

            if (MotionY == 0)
                return;

            MoveImage(0.0, MotionY);
            PrevCompY = valY;
        }

        /// <summary>
        /// Zooms the image by the value valF supplied by the GUI component
        /// </summary>
        public void ZoomByGUIHandle(double valF)
        {
            double x, y, scale;
            double prevScaleC;

            x = (ImgCol1 + (ImgCol2 - ImgCol1) / 2);
            y = (ImgRow1 + (ImgRow2 - ImgRow1) / 2);

            prevScaleC = (double)((ImgCol2 - ImgCol1) / ImageWidth);
            scale = ((double)1.0 / prevScaleC * (100.0 / valF));

            ZoomImage(x, y, scale);
        }
        /// <summary>
        /// Triggers a Repaint of the HALCON window
        /// </summary>
        public void Repaint()
        {
            // 与拖拽/缩放串行化：循环送图每帧都会走到这里，
            // 若与 UI 线程的 MoveImage 交错，就会出现「这一帧按旧 part 画」的跳动。
            using (HangWatchdog.Phase("Halcon.Repaint"))
            {
                lock (ViewSyncRoot)
                {
                    // 每次重绘前先把 part 和内部记录对齐：HALCON 在窗口句柄重建时会静默把
                    // part 复位成 (0,0,窗口高-1,窗口宽-1)，画面就变成「左上角被放大很多」。
                    // 这里一旦发现不一致就写回用户的视图（见 EnsurePartConsistent 注释）。
                    EnsurePartConsistent("Repaint");
                    Repaint(ViewPort.HalconWindow);
                }
            }
        }
        public void ClearROI()
        {
            try
            {
                EnsurePartConsistent("ClearROI");
                ViewPort.HalconWindow.SetDraw("margin");
                HSystem.SetSystem("flush_graphic", "false");
                ViewPort.HalconWindow.ClearWindow();
                mGC.stateOfSettings.Clear();
                //显示图片
                for (int i = 0; i < HObjImageList.Count; i++)
                {
                    HObjectEntry entry = (HObjectEntry)HObjImageList[i];
                    mGC.ApplyContext(ViewPort.HalconWindow, entry.gContext);
                    ViewPort.HalconWindow.DispObj(entry.HObj);
                }
                //显示region
                //ShowHObjectList();
                //AddInfoDelegate();
                //if (ROIManager != null && (DispROI == MODE_INCLUDE_ROI))
                //{
                //    ROIManager.PaintData(ViewPort.HalconWindow);
                //}
                HSystem.SetSystem("flush_graphic", "true");
                //注释了下面语句,会导致窗口无法实现缩放和拖动
                ViewPort.HalconWindow.SetColor("black");
                ViewPort.HalconWindow.DispLine(-100.0, -100.0, -101.0, -101.0);
                // 与 Repaint 保持一致：清 ROI 也会重画窗口，补回十字
                PaintCrossEvent?.Invoke();
            }
            catch (Exception ex)
            {
            }
        }
        /// <summary>
        /// Repaints the HALCON window 'window'
        /// </summary>
        public void Repaint(HWindow window)
        {
            try
            {
                window.SetDraw("margin");
                HSystem.SetSystem("flush_graphic", "false");
                window.ClearWindow();
                mGC.stateOfSettings.Clear();
                //显示图片
                for (int i = 0; i < HObjImageList.Count; i++)
                {
                    HObjectEntry entry = (HObjectEntry)HObjImageList[i];
                    mGC.ApplyContext(window, entry.gContext);
                    window.DispObj(entry.HObj);
                }
                //显示region
                ShowHObjectList(window);
                AddInfoDelegate();
                if (ROIManager != null && (DispROI == MODE_INCLUDE_ROI))
                {
                    // ROI 绘制单独兜异常：任何一个 ROI 画出错（例如尺寸退化成 0）
                    // 都不能把整段重绘带崩 —— 那样图像已经画好了、ROI 却一个都不显示，
                    // 现场就是「轮廓莫名消失」。
                    try
                    {
                        ROIManager.PaintData(window);
                    }
                    catch (Exception)
                    {
                    }
                }
                HSystem.SetSystem("flush_graphic", "true");
                //注释了下面语句,会导致窗口无法实现缩放和拖动
                window.SetColor("black");
                window.DispLine(-100.0, -100.0, -101.0, -101.0);
                // 十字是直接 DispLine 画在窗口像素上的，不在这个显示列表里。
                // 上面的 ClearWindow 会把上一次画的十字冲掉，所以每次重绘结束都要补画一次，
                // 否则连续采集 / 重新拍照时十字只在勾选的那一帧出现，下一帧就消失。
                PaintCrossEvent?.Invoke();
            }
            catch (Exception ex)
            {
            }
        }

        /*******************************************************************
        /*                      GRAPHICSSTACK                               */
        /********************************************************************/

        /// <summary>
        /// Adds an iconic object to the graphics stack similar to the way
        /// it is defined for the HDevelop graphics stack.
        /// </summary>
        /// <param name="obj">Iconic object</param>
        public void AddIconicVar(HObject img)
        {
            //先把HObjImageList给全部释放了,源代码 会出现内存泄漏问题
            ClearList();
            if (img == null|| !img.IsInitialized()) return;
            HOperatorSet.GetObjClass(img, out HTuple classValue);
            if (classValue.Length == 0) return;
            if (!classValue.S.Equals("image"))
            { return; }
            if (img is HImage image)
            {
                int area = image.GetDomain().AreaCenter(out double r, out double c);
                image.GetImagePointer1(out string s, out int w, out int h);

                if (area == (w * h))
                {
                    ClearList();
                    if (w != ImageWidth || h != ImageHeight)
                    {
                        int oldW = ImageWidth, oldH = ImageHeight;
                        ImageWidth = w;
                        ImageHeight = h;
                        // 控件还没布局完时 Width 可能为 0，除出来是 Infinity，
                        // 会让后续缩放比例失控。取不到就按 1 处理。
                        ZoomWndFactor = ViewPort.Width > 0 ? (double)ImageWidth / ViewPort.Width : 1;
                        // 用户正在拖拽/缩放时不要改 part：把 part 改成整图会让
                        // 这一帧的拖拽基准突变 → 画面跳。等交互结束后的下一帧，
                        // displayImage 会因为「快照尺寸不匹配」重新适配。
                        if (!IsUserInteracting)
                        {
                            SetImagePart(0, 0, h, w);
                        }
                        else if (oldW > 0 && oldH > 0)
                        {
                            // 交互中不把视图拉回整图，但**必须**按新图比例映射当前视图。
                            // 旧代码在交互中什么都不做：part 仍停留在上一张图的坐标范围，
                            // 若新图尺寸不同（换相机/换分辨率/流程交替送裁切图），
                            // 画面就永远停在「被放大的一处」，直到用户点「适应图片」。
                            double sx = (double)w / oldW;
                            double sy = (double)h / oldH;
                            ImgCol1 *= sx; ImgCol2 *= sx;
                            ImgRow1 *= sy; ImgRow2 *= sy;
                            ClampPartBounds("AddIconicVar");
                            ApplyInternalPart();
                        }
                        else
                        {
                            // 第一张图（没有旧视图可保留）+ MousePressed 卡在 true：
                            // 旧代码这个组合什么都不做，内部视图记录停在 0x0、
                            // 窗口 part 停在 HALCON 默认的 128x128，画面就是
                            // 「停在被放大的左上角，点适应图片才恢复」。
                            // 没有任何视图可言，直接按整图设置。
                            SetImagePart(0, 0, h, w);
                        }
                        // 注意：这里不再清 UserViewChanged。
                        // 旧方案在此清零标志，流程里多个显示模块交替送不同尺寸的图时，
                        // 每来一帧就把用户缩放弹回整图 —— 这正是"循环运行时滚轮缩放仍会跳动"。
                        // 用户视图依靠快照在 displayImage 末尾恢复；只有用户主动点
                        // "适应图片/适应窗口"才会真正清除快照、恢复自动适配。
                    }
                    else if (!IsPartSane())
                    {
                        // 图像尺寸没变，但视图记录已经不可用（被清零 / 越界 / 窗口刚重建）。
                        // 旧代码在这种情况下什么都不做，part 就一直停在窗口默认值上。
                        // 交互中不做，避免打断正在进行的拖拽；交互结束后由
                        // displayImage/RecoverBadView 兜底。
                        if (!IsUserInteracting) SetImagePart(0, 0, h, w);
                    }
                }//if
                else
                {
                    // 图像 domain 不是完整矩形（裁切图 / region 转图像）时，
                    // 这里不会更新 ImageWidth/Height，但 Halcon 是按矩阵尺寸显示的。
                    // 尺寸对不上就会出现「视图按旧图算、画面是新图」的错位（表现为放大某一处）。
                    // 记一条日志便于现场确认是否走了这条路径。
                    LogInteractDiag("Iconic",
                        string.Format("domain 非满矩形，尺寸未同步 area={0} w*h={1}", area, w * h));
                }
            }//if
            HObjectEntry entry = new HObjectEntry((HImage)img, mGC.copyContextList());
            HObjImageList.Add(entry);
            //每当传入背景图的时候 都清空HObjectList
            ClearHObjectList();
            if (HObjImageList.Count > MAXNUMOBJLIST)
            {
                //需要自己手动释放
                ((HObjectEntry)HObjImageList[0]).clear();
                HObjImageList.RemoveAt(0);
            }
        }

        /// <summary>
        /// Clears all entries from the graphics stack 
        /// </summary>
        public void ClearList()
        {
            for (int i = 0; i < HObjImageList.Count; i++)
            {
                try
                {
                    ((HObjectEntry)HObjImageList[i]).clear();
                }
                catch
                {
                }
            }
            HObjImageList.Clear();
        }

        /// <summary>
        /// Returns the number of items on the graphics stack
        /// </summary>
        public int GetListCount()
        {
            return HObjImageList.Count;
        }

        /// <summary>
        /// Changes the current graphical context by setting the specified mode
        /// (constant starting by GC_*) to the specified value.
        /// </summary>
        /// <param name="mode">
        /// Constant that is provided by the class GraphicsContext
        /// and describes the mode that has to be changed, 
        /// e.g., GraphicsContext.GC_COLOR
        /// </param>
        /// <param name="val">
        /// Value, provided as a string, 
        /// the mode is to be changed to, e.g., "blue" 
        /// </param>
        public void ChangeGraphicSettings(string mode, string val)
        {
            switch (mode)
            {
                case GraphicsContext.GC_COLOR:
                    mGC.setColorAttribute(val);
                    break;
                case GraphicsContext.GC_DRAWMODE:
                    mGC.setDrawModeAttribute(val);
                    break;
                case GraphicsContext.GC_LUT:
                    mGC.setLutAttribute(val);
                    break;
                case GraphicsContext.GC_PAINT:
                    mGC.setPaintAttribute(val);
                    break;
                case GraphicsContext.GC_SHAPE:
                    mGC.setShapeAttribute(val);
                    break;
                default:
                    break;
            }
        }

        /// <summary>
        /// Changes the current graphical context by setting the specified mode
        /// (constant starting by GC_*) to the specified value.
        /// </summary>
        /// <param name="mode">
        /// Constant that is provided by the class GraphicsContext
        /// and describes the mode that has to be changed, 
        /// e.g., GraphicsContext.GC_LINEWIDTH
        /// </param>
        /// <param name="val">
        /// Value, provided as an integer, the mode is to be changed to, 
        /// e.g., 5 
        /// </param>
        public void ChangeGraphicSettings(string mode, int val)
        {
            switch (mode)
            {
                case GraphicsContext.GC_COLORED:
                    mGC.setColoredAttribute(val);
                    break;
                case GraphicsContext.GC_LINEWIDTH:
                    mGC.setLineWidthAttribute(val);
                    break;
                default:
                    break;
            }
        }

        /// <summary>
        /// Changes the current graphical context by setting the specified mode
        /// (constant starting by GC_*) to the specified value.
        /// </summary>
        /// <param name="mode">
        /// Constant that is provided by the class GraphicsContext
        /// and describes the mode that has to be changed, 
        /// e.g.,  GraphicsContext.GC_LINESTYLE
        /// </param>
        /// <param name="val">
        /// Value, provided as an HTuple instance, the mode is 
        /// to be changed to, e.g., new HTuple(new int[]{2,2})
        /// </param>
        public void ChangeGraphicSettings(string mode, HTuple val)
        {
            switch (mode)
            {
                case GraphicsContext.GC_LINESTYLE:
                    mGC.setLineStyleAttribute(val);
                    break;
                default:
                    break;
            }
        }

        /// <summary>
        /// Clears all entries from the graphical context list
        /// </summary>
        public void ClearGraphicContext()
        {
            mGC.clear();
        }

        /// <summary>
        /// Returns a clone of the graphical context list (hashtable)
        /// </summary>
        public Hashtable GetGraphicContext()
        {
            return mGC.copyContextList();
        }

        /// <summary>
        /// Registers an instance of an ROIController with this window 
        /// controller (and vice versa).
        /// </summary>
        /// <param name="rC"> 
        /// Controller that manages interactive ROIs for the HALCON window 
        /// </param>
        protected internal void SetROIController(ROIController rC)
        {
            ROIManager = rC;
            rC.SetViewController(this);
            this.SetViewState(HWndCtrl.MODE_VIEW_NONE);
        }
        /// <summary>
        /// 添加设定显示的图像
        /// </summary>
        /// <param name="image"></param>
        protected internal void addImageShow(HObject image)
        {
            if (image == null || !image.IsInitialized()) return;
            // 送图前先纠正「左键按下」的假状态：鼠标在窗口外松开、弹窗抢焦点、
            // 切窗口时 HMouseUp 收不到，MousePressed 会一直是 true，于是
            // IsUserInteracting 永久为真 —— 换图后既不 fit 也不映射视图，
            // 第一次采图就停在被放大的左上角（2026-11-26 现场日志实测）。
            // 用真实按键状态纠正；用户真的按住左键拖拽时不会被误判。
            RecoverMousePressedIfStuck("Image");
            AddIconicVar(image);
        }
        #region 再次显示region和 xld

        /// <summary>
        /// hObjectList用来存储存入的HObject
        /// </summary>
        private List<HObjectWithColor> hObjectList = new List<HObjectWithColor>();
        /// <summary>
        /// roiTextList用来存储存入的显示文本
        /// </summary>
        private List<HText> roiTextList = new List<HText>();

        /// <summary>
        /// 默认红颜色显示
        /// </summary>
        /// <param name="hObj">传入的region.xld,image</param>
        public void DispObj(HObject hObj,bool isFillDis)
        {
            DispObj(hObj, null, isFillDis);
        }

        /// <summary>
        /// 重新开辟内存保存 防止被传入的HObject在其他地方dispose后,不能重现
        /// </summary>
        /// <param name="hObj">传入的region.xld,image</param>
        /// <param name="color">颜色</param>
        public void DispObj(HObject hObj, string color,bool isFillDisp)
        {
            lock (ViewSyncRoot)
            {
                try
                {
                    //显示指定的颜色
                    if (color != null)
                    {
                        HOperatorSet.SetColor(ViewPort.HalconWindow, color);
                    }
                    else
                    {
                        HOperatorSet.SetColor(ViewPort.HalconWindow, "red");
                    }
                    if (hObj != null && hObj.IsInitialized())
                    {
                        HObject temp = new HObject(hObj);
                        hObjectList.Add(new HObjectWithColor(temp, color, isFillDisp));
                        if (isFillDisp)
                            HOperatorSet.SetDraw(ViewPort.HalconWindow, "fill");
                        else
                            HOperatorSet.SetDraw(ViewPort.HalconWindow, "margin");
                        ViewPort.HalconWindow.DispObj(temp);
                    }
                    //恢复默认的红色
                    HOperatorSet.SetColor(ViewPort.HalconWindow, "red");
                }
                catch { }
            }
        }

        /// <summary>
        /// 摘掉某个模块已登记的文字，供「全量重画本模块 ROI」之前调用。
        /// roiTextList 是窗口级的重绘缓存，只在送新背景图（addImageShow → ClearHObjectList）
        /// 时整体清空。流程循环比主界面刷新快的时候，同一个模块会在两次送图之间重画好几轮，
        /// 每轮都往这里追加一份 —— 重绘时把历史批次一起画出来，就是现场看到的
        /// 「反复拍照后主界面文字重影」：引脚位置一动，屏幕上就并排出现新旧两套序号。
        /// 同一批里的多条文字（每个引脚一条）不受影响：调用方在整批开始前清一次，
        /// 之后同批次逐条追加。
        /// </summary>
        public void RemoveTextsOfModule(int moduleEncode, string moduleName)
        {
            lock (ViewSyncRoot)
            {
                roiTextList.RemoveAll(t => t != null
                    && t.ModuleEncode == moduleEncode
                    && t.ModuleName == moduleName);
            }
        }

        /// <summary>
        /// 重新开辟内存保存 防止被传入的HObject在其他地方dispose后,不能重现
        /// </summary>
        /// <param name="hObj">传入的region.xld,image</param>
        /// <param name="color">颜色</param>
        public void DispObj(HText roiText)
        {
            lock (ViewSyncRoot)
            {
                roiTextList.Add(roiText);
                ShowTool.SetFont(ViewPort.HalconWindow, GetScaledFontSize(roiText.size), "false", "false");
                ShowTool.SetMsg(ViewPort.HalconWindow, roiText.text, "image", roiText.row, roiText.col, roiText.drawColor, "false");
            }
        }

        /// <summary>
        /// 每次传入新的背景Image时,清空hObjectList,避免内存没有被释放
        /// </summary>
        public void ClearHObjectList()
        {

            foreach (HObjectWithColor hObjectWithColor in hObjectList)
            {
                try
                {
                    hObjectWithColor.HObject.Dispose();
                }
                catch
                {
                }
            }
            hObjectList.Clear();
            foreach (HText roiText in roiTextList)
            {
                try
                {
                    roiText.hobject?.Dispose();
                }
                catch
                {
                }
            }
            roiTextList.Clear();
        }

        /// <summary>
        /// 将hObjectList中的HObject,按照先后顺序显示出来
        /// </summary>
        private void ShowHObjectList(HWindow hWindow=null)
        {
              hWindow=hWindow?? ViewPort.HalconWindow;
            try
            {
                foreach (HObjectWithColor hObjectWithColor in hObjectList)
                {
                    if (hObjectWithColor.Color != null)
                    {
                        HOperatorSet.SetColor(hWindow, hObjectWithColor.Color);
                    }
                    else
                    {
                        HOperatorSet.SetColor(hWindow, "red");
                    }
                    if (hObjectWithColor != null && hObjectWithColor.HObject.IsInitialized())
                    {
                        if (hObjectWithColor.IsFill)
                        {
                            HOperatorSet.SetDraw(hWindow, "fill");
                        }
                        else
                        {
                            HOperatorSet.SetDraw(hWindow, "margin");
                        }
                        hWindow.DispObj(hObjectWithColor.HObject);
                        //恢复默认的红色
                        HOperatorSet.SetColor(hWindow, "red");
                    }
                }

                int lastFontSize = -1;
                foreach (HText roiText in roiTextList)
                {
                    // 缩放后重绘：字号跟随当前放大倍率；相同字号只设置一次字体，避免重复 QueryFont
                    int fontSize = GetScaledFontSize(roiText.size);
                    if (fontSize != lastFontSize)
                    {
                        ShowTool.SetFont(hWindow, fontSize, "false", "false");
                        lastFontSize = fontSize;
                    }
                    ShowTool.SetMsg(hWindow, roiText.text, "image", roiText.row, roiText.col, roiText.drawColor, "false");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex.Message);
                //有时候hobj被dispose了,但是其本身不为null,此时则报错. 已经使用IsInitialized解决了 
            }
        }

        public void Dispose()
        {
            try
            {
                if (ViewPort != null)
                {
                    ViewPort.HMouseUp -= this.MouseUp;
                    ViewPort.HMouseDown -= this.MouseDown;
                    ViewPort.HMouseWheel -= this.MouseWheel;
                    ViewPort.HMouseMove -= this.MouseMoved;
                }
            }
            catch
            {
            }

            try
            {
                ClearList();
            }
            catch
            {
            }

            try
            {
                ClearHObjectList();
            }
            catch
            {
            }

            try
            {
                BrushRegion?.Dispose();
                BrushRegion = null;
            }
            catch
            {
            }

            try
            {
                ZoomWindow?.Dispose();
                ZoomWindow = null;
            }
            catch
            {
            }

            PaintCrossEvent = null;
            AddInfoDelegate = null;
            NotifyIconObserver = null;
            ROIManager = null;
            ViewPort = null;
            mGC = null;
        }

        #endregion
    }//end of class
}//end of namespace
