using System.Collections.Generic;
using System;
using HalconDotNet;
using VM.Halcon.Config;
using VM.Halcon.Diagnostics;
using VM.Halcon.Model;

namespace VM.Halcon
{
    public class ViewWindow : IViewWindow, IDisposable
    {
        public HWndCtrl _hWndControl;
        private ROIController _roiController;

        public object HalconWindow { get; internal set; }

        public ViewWindow(HWindowControl window)
        {
            this._hWndControl = new HWndCtrl(window);
            this._roiController = new ROIController();
            this._hWndControl.SetROIController(_roiController);
            this._hWndControl.SetViewState(HWndCtrl.MODE_VIEW_NONE);
        }
        /// <summary>
        /// 清空所有显示内容
        /// </summary>
        public void ClearWindow()
        {
            _hWndControl.ClearList();       //清空显示image
            _hWndControl.ClearHObjectList();//清空hobjectList
        }
        /// <summary>
        /// 显示图片
        /// </summary>
        /// <param name="img"></param>
        public void displayImage(HObject img)
        {
            // 整个送图流程与拖拽/缩放互斥：三步都会改 part，交错执行就会出现
            // 「这一帧按旧视图画、下一帧按新视图画」的跳动。
            using (HangWatchdog.Phase("Halcon.displayImage"))
            lock (this._hWndControl.ViewSyncRoot)
            {
                // 先送图：addImageShow 会同步 ImageWidth/ImageHeight（内部可能 SetImagePart 到整图），
                // 之后才能判断「当前快照是不是这张图的」。
                this._hWndControl.addImageShow(img);    //添加背景图片
                this._roiController.ResetVar();         //清空roi容器,不让roi显示

                // 主界面拖拽改变显示区域大小时，UI 线程只在拿得到视图锁时才自己适配；
                // 拿不到（本线程正在刷图）就把请求留成标记，由这里补做 ——
                // 本线程已经持锁，补做不会和 UI 抢 HALCON 窗口，也就不会互等。
                if (this._hWndControl.ConsumeResizeFit())
                {
                    ResetWindowImageOnResize();
                }

                // 采图等「新的显示会话」会先 RequestForceFit()：这一次必须按适应图片显示，
                // 既不受滚轮后 300ms 冷却影响，也不沿用旧快照。
                bool forceFit = this._hWndControl.ConsumeForceFit();

                // 用户正在拖拽（左键按下~松开）或刚刚滚过滚轮：这段时间绝对不动视图。
                // 循环运行时这里是每帧都会走到的路径，一旦在这里 fit/恢复快照，
                // 拖拽基准就会突变，现场表现就是「图像乱跳」。
                if (!forceFit && this._hWndControl.IsUserInteracting)
                {
                    // 交互中不动视图；唯一例外是「窗口还没有任何有效视图」
                    // （第一次送图 + MousePressed 卡在 true）：此时保留默认 part
                    // 就是「停在被放大的左上角」，必须做一次整图适配。
                    if (this._hWndControl.NeedsInitialFit)
                    {
                        this._hWndControl.ResetWindow(true);
                        this._hWndControl.EnsureViewApplied("displayImage-Busy");
                    }
                    // 交互中不动视图（位置/缩放保持），但如果这期间窗口尺寸变了，
                    // 宽高比还是要跟窗口走，否则 HALCON 会把旧矩形拉满新窗口 → 图像变形。
                    // 拖拽本身按光标像素增量算，改可见范围不会让画面跟着跳。
                    this._hWndControl.FitCurrentViewToWindow("displayImage-Busy");
                    this._roiController.ResetWindowImage(); //只重画新图，视图保持不动
                    return;
                }

                // 循环刷图时是否要保留用户手动缩放/平移的视图：
                // 只要有快照就保留。流程里交替送不同尺寸的图时，RestoreUserView 会按比例
                // 把视图映射到新图上（不再「丢弃快照 + 重新 fit」，那种做法会让视图每两帧
                // 被弹回整图一次，现场就是「循环运行时拖拽乱跳」）。
                bool keepUserView = !forceFit
                                 && this._hWndControl.UserViewChanged
                                 && this._hWndControl.HasUserViewSnapshot;
                if (keepUserView)
                {
                    this._hWndControl.RestoreUserView();
                }
                else
                {
                    // 强制适应图片时顺手丢掉旧快照，避免下一帧循环刷图又把放大视图恢复回来。
                    if (forceFit) this._hWndControl.ClearUserView();
                    this._hWndControl.ResetWindow(true);   //适应图片窗口大小 要在resetWindowImage前面
                }

                // 窗口刚被拉宽/拉高过（最大化、拖边缘、停靠重排）：
                // 保留的视图还按旧窗口的宽高比，HALCON 会把它非等比铺满新窗口
                // → 图像看着被拉伸变形。这里按新窗口把可见范围换一次，
                // 中心与缩放比例不变，只是宽高比跟着窗口走。窗口没变时立即返回。
                this._hWndControl.FitCurrentViewToWindow("displayImage");
                this._roiController.ResetWindowImage(); //显示图片
                // 兜底：HWindowControl 在句柄未创建/重建时会把 ImagePart 赋值静默丢弃，
                // 窗口 part 就停在 HALCON 默认的 128x128（= 左上角被放大）。
                // 显示结束后读一次真实 part，不一致就直接 SetPart 补上。
                this._hWndControl.EnsureViewApplied("displayImage");
            }
        }
        public void displayImageWithoutFit(HObject img)
        {
            lock (this._hWndControl.ViewSyncRoot)
            {
                //TODO:20210104
                this._hWndControl.addImageShow(img);    //添加背景图片         
                this._roiController.ResetVar();         //清空roi容器,不让roi显示
                // 连续采集预览本来就不改视图，窗口尺寸一变同样会被拉伸：
                // 按新窗口宽高比换一次可见范围（中心、缩放比例不变）。
                this._hWndControl.FitCurrentViewToWindow("displayNoFit");
                this._roiController.ResetWindowImage();
                this._hWndControl.EnsureViewApplied("displayNoFit");
            }
        }
        /// <summary>
        /// 自适应窗口
        /// </summary>
        public void resetWindow()
        {
            this._hWndControl.ResetWindow();
        }
        public void notDisplayRoi()
        {
            this._roiController.ResetVar();
            this._roiController.ResetWindowImage(); //显示图片
        }
        /// <summary>
        /// 获取当前窗口显示的roi数量
        /// </summary>
        /// <returns></returns>
        public int getRoiCount()
        {
            return _roiController.ROIList.Count;
        }
        /// <summary>
        /// 是否开启缩放事件
        /// </summary>
        /// <param name="flag"></param>
        public void setDrawModel(bool flag)
        {
            _hWndControl.drawModel = flag;
        }
        public void ResetWindowImage(bool fitImage = true)
        {
            // 用户主动点了「适应图片/适应窗口」，恢复到整图视图：
            // 清掉标志和快照，让后续循环刷图继续自动适配。
            this._hWndControl.ClearUserView();
            this._hWndControl.ResetWindow(fitImage);
            this._roiController.ResetWindowImage();
        }

        /// <summary>
        /// 窗口尺寸变化（SizeChanged）时的视图处理：
        /// 用户已手动缩放/平移过就保留其视图（只恢复快照、不清快照、不 fit），
        /// 只有从未调整过视图时才按新窗口尺寸重新适应图片。
        /// 循环运行时布局/状态条/滚动条微变会频繁触发 SizeChanged，
        /// 若此时走 DispImageFitImage 清快照，用户视图会被周期性打回整图左上角 → 闪烁。
        /// </summary>
        public void ResetWindowImageOnResize()
        {
            // 用户正在拖拽/缩放时不处理：布局微变（信息条文字、滚动条）在循环运行时
            // 会频繁触发 SizeChanged，此时去恢复快照/重新 fit 会把拖拽基准顶掉 → 乱跳。
            // 例外：窗口还没有任何有效视图（首次显示/part 停在默认 128x128）时必须修。
            if (this._hWndControl.IsUserInteracting && !this._hWndControl.NeedsInitialFit) return;

            // 判据必须和 displayImage 一致（UserViewChanged && 有快照）：
            // 只看 HasUserViewSnapshot 会把「从未手动缩放、只是被 Capture 过」的旧视图
            // 恢复回来，窗口尺寸一变画面就停在放大状态。
            if (this._hWndControl.UserViewChanged && this._hWndControl.HasUserViewSnapshot)
            {
                this._hWndControl.RestoreUserView();
                this._roiController.ResetWindowImage();
                return;
            }
            this._hWndControl.ResetWindow(true);
            this._roiController.ResetWindowImage();
        }

        /// <summary>
        /// 与 <see cref="ResetWindowImageOnResize"/> 相同，但**不等待**视图锁：
        /// 拿到锁才做，拿不到就返回 false，由调用方决定稍后重试或交给流程线程补做。
        ///
        /// 为什么必须这样：主界面拖拽改变显示区域大小时，UI 线程会走到这里；
        /// 而流程线程正常刷图时也持有同一把锁并且在调 HALCON。UI 线程一旦死等，
        /// 就可能出现「UI 等锁 / 流程等 UI 消息」的互等，表现为整界面未响应。
        /// </summary>
        public bool TryResetWindowImageOnResize(int timeoutMs, Action afterFit = null)
        {
            if (!_hWndControl.TryEnterViewLock(timeoutMs)) return false;
            try
            {
                using (HangWatchdog.Phase("Halcon.ResizeFit"))
                {
                    ResetWindowImageOnResize();
                    // 保留用户视图时 Resize 只是把旧矩形恢复回来，宽高比还是旧窗口的，
                    // HALCON 非等比铺满新窗口 → 图像拉伸。这里再按新窗口换一次。
                    this._hWndControl.FitCurrentViewToWindow("resize");
                    if (afterFit != null) afterFit();
                    this._hWndControl.EnsureViewApplied("resize");

                    // 尺寸变化后必须**重新把画面画一遍**，只改 part 不够。
                    //
                    // HALCON 窗口在控件尺寸变化（拉大主窗口、最大化、停靠重排）时
                    // 会丢掉已经画好的内容；而 HWindowControl 只负责重绘它自己
                    // Image 属性里的图 —— 我们是直接用 HOperatorSet 往窗口上 disp 的，
                    // 它根本不知道有内容可画。所以 resize 之后屏幕上就是整块黑，
                    // 直到下一次滚轮/送图触发重绘才恢复（2026-12-02 现场现象：
                    // 「软件窗口放大后主界面图像区域黑屏，滚轮滚一次就恢复」）。
                    // 这里主动重放一遍背景图 + 叠加物 + ROI，避免那一段空白。
                    this._hWndControl.Repaint();
                }
                return true;
            }
            catch (Exception)
            {
                return true;
            }
            finally
            {
                _hWndControl.ExitViewLock();
            }
        }
        public void mouseleave()
        {
            _hWndControl.RaiseMouseup();
        }
        public void zoomWindowImage()
        {
            this._roiController.zoomWindowImage();
        }
        public void moveWindowImage()
        {
            this._roiController.moveWindowImage();
        }
        public void noneWindowImage()
        {
            this._roiController.noneWindowImage();
        }
        public void genPoint(string name, double beginRow, double beginCol, ref Dictionary<string, ROI> rois)
        {
            this._roiController.genPoint(name, beginRow, beginCol, ref rois);
        }
        public void genCircle(string name, double row, double col, double radius, ref Dictionary<string, ROI> rois)
        {
            this._roiController.genCircle(name, row, col, radius, ref rois);
        }
        public void genCircleArr(string name, double row, double col, double radius, ref Dictionary<string, ROI> rois)
        {
            this._roiController.genCircleAre(name, row, col, radius, ref rois);
        }
        public void genLine(string name, double beginRow, double beginCol, double endRow, double endCol, ref Dictionary<string, ROI> rois)
        {
            this._roiController.genLine(name, beginRow, beginCol, endRow, endCol, ref rois);
        }
        public void genRect1(string name, double row1, double col1, double row2, double col2, ref Dictionary<string, ROI> rois)
        {
            this._roiController.genRect1(name, row1, col1, row2, col2, ref rois);
        }
        public void genRect2(string name, double row, double col, double phi, double length1, double length2, ref Dictionary<string, ROI> rois)
        {
            this._roiController.genRect2(name, row, col, phi, length1, length2, ref rois);
        }
        public void genCoordLine(string name, double beginRow, double beginCol, double endRow, double endCol, ref Dictionary<string, ROI> rois)
        {
            this._roiController.genCoordLine(name, beginRow, beginCol, endRow, endCol, ref rois);
        }
        public ROI smallestActiveROI(out string name, out string index)
        {
            ROI resual = this._roiController.smallestActiveROI(out name, out index);
            return resual;
        }
        public ROI smallestActiveROI(out List<double> data, out string index)
        {
            ROI roi = this._roiController.smallestActiveROI(out data, out index);
            return roi;
        }
        public void selectROI(string index)
        {
            this._roiController.selectROI(index);
        }
        public void selectROI(Dictionary<string, ROI> rois, string index)
        {
            //this._roiController.selectROI(index);
            foreach (KeyValuePair<string, ROI> roi in rois)
            {
                this._hWndControl.ResetAll();
                this._hWndControl.Repaint();
                HTuple m_roiData = null;
                m_roiData = rois[index].GetModelData();
                switch (rois[index].Type)
                {
                    case ROIType.Rectangle1:
                        if (m_roiData != null)
                        {
                            this._roiController.displayRect1(roi.Key, rois[index].Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D);
                        }
                        break;
                    case ROIType.Rectangle2:
                        if (m_roiData != null)
                        {
                            this._roiController.displayRect2(roi.Key, rois[index].Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D, m_roiData[4].D);
                        }
                        break;
                    case ROIType.Circle:
                        if (m_roiData != null)
                        {
                            this._roiController.displayCircle(roi.Key, rois[index].Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D);
                        }
                        break;
                    case ROIType.Line:
                        if (m_roiData != null)
                        {
                            this._roiController.displayLine(roi.Key, rois[index].Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D);
                        }
                        break;
                    default:
                        break;
                }
            }
        }
        public void DispROI(Dictionary<string, ROI> rois)
        {
            if (rois == null)
            {
                return;
            }
            //this._hWndControl.resetAll();
            //this._hWndControl.repaint();
            foreach (KeyValuePair<string, ROI> roi in rois)
            {
                HTuple m_roiData = null;
                m_roiData = roi.Value.GetModelData();
                switch (roi.Value.Type)
                {
                    case ROIType.Point:
                        if (m_roiData != null)
                        {
                            this._roiController.displayPoint(roi.Key, roi.Value.Color, m_roiData[0].D, m_roiData[1].D);
                        }
                        break;
                    case ROIType.Circle:
                        if (m_roiData != null)
                        {
                            this._roiController.displayCircle(roi.Key, roi.Value.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D);
                        }
                        break;
                    case ROIType.Line:
                        if (m_roiData != null)
                        {
                            this._roiController.displayLine(roi.Key, roi.Value.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D);
                        }
                        break;
                    case ROIType.Rectangle1:
                        if (m_roiData != null)
                        {
                            this._roiController.displayRect1(roi.Key, roi.Value.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D);
                        }
                        break;
                    case ROIType.Rectangle2:
                        if (m_roiData != null)
                        {
                            this._roiController.displayRect2(roi.Key, roi.Value.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D, m_roiData[4].D);
                        }
                        break;
                    default:
                        break;
                }
            }
        }
        public void DispROI(string name, ROI roi)
        {
            if (roi == null)
            {
                return;
            }
            HTuple m_roiData = roi.GetModelData();
            switch (roi.Type)
            {
                case ROIType.Point:
                    if (m_roiData != null)
                    {
                        this._roiController.displayPoint(name, roi.Color, m_roiData[0].D, m_roiData[1].D);
                    }
                    break;
                case ROIType.Circle:
                    if (m_roiData != null)
                    {
                        this._roiController.displayCircle(name, roi.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D);
                    }
                    break;
                case ROIType.Line:
                    if (m_roiData != null)
                    {
                        this._roiController.displayLine(name, roi.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D);
                    }
                    break;
                case ROIType.Rectangle1:
                    if (m_roiData != null)
                    {
                        this._roiController.displayRect1(name, roi.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D);
                    }
                    break;
                case ROIType.Rectangle2:
                    if (m_roiData != null)
                    {
                        this._roiController.displayRect2(name, roi.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D, m_roiData[4].D);
                    }
                    break;
                case ROIType.CoordLine:
                    if (m_roiData != null)
                    {
                        this._roiController.displayCoordLine(name, roi.Color, m_roiData[0].D, m_roiData[1].D, m_roiData[2].D, m_roiData[3].D);
                    }
                    break;
            }
        }
        public void removeActiveROI(ref Dictionary<string, ROI> rois)
        {
            this._roiController.removeActiveROI(ref rois);
        }
        public void setActiveRoi(string index)
        {
            this._roiController.ActiveROIId = index;
        }
        public void saveROI(Dictionary<string, ROI> rois, string fileNmae)
        {
            List<ROIInfo> m_RoiData = new List<ROIInfo>();
            foreach (KeyValuePair<string, ROI> kvp in rois)
            {
                m_RoiData.Add(new ROIInfo(kvp.Key, kvp.Value));
            }
            SerializeHelper.Save(m_RoiData, fileNmae);
        }
        public void loadROI(string fileName, out Dictionary<string, ROI> rois)
        {
            rois = new Dictionary<string, ROI>();
            //List<ROIInfo> m_RoiData = new List<ROIInfo>();
            //m_RoiData = (List<ROIInfo>)SerializeHelper.Load(m_RoiData.GetType(), fileName);
            //for (int i = 0; i < m_RoiData.Count; i++)
            //{
            //    switch (m_RoiData[i].Name)
            //    {
            //        case "Rectangle1":
            //            this._roiController.genRect1("",m_RoiData[i].Rectangle1.Row1, m_RoiData[i].Rectangle1.Column1,m_RoiData[i].Rectangle1.Row2, m_RoiData[i].Rectangle1.Column2, ref rois);
            //            break;
            //        case "Rectangle2":
            //            this._roiController.genRect2(m_RoiData[i].Rectangle2.Row, m_RoiData[i].Rectangle2.Column,
            //                m_RoiData[i].Rectangle2.Phi, m_RoiData[i].Rectangle2.Lenth1, m_RoiData[i].Rectangle2.Lenth2, ref rois);
            //            rois.Last().Color = m_RoiData[i].Rectangle2.Color;
            //            break;
            //        case "Circle":
            //            this._roiController.genCircle(m_RoiData[i].Circle.Row, m_RoiData[i].Circle.Column, m_RoiData[i].Circle.Radius, ref rois);
            //            rois.Last().Color = m_RoiData[i].Circle.Color;
            //            break;
            //        case "Line":
            //            this._roiController.genLine(m_RoiData[i].Line.RowBegin, m_RoiData[i].Line.ColumnBegin,
            //                m_RoiData[i].Line.RowEnd, m_RoiData[i].Line.ColumnEnd, ref rois);
            //            rois.Last().Color = m_RoiData[i].Line.Color;
            //            break;
            //        default:
            //            break;
            //    }
            //}
            //this._hWndControl.ResetAll();
            //this._hWndControl.Repaint();
        }
        #region 专门用于 显示region 和xld的方法
        public void DispHobject(HObject obj, string color,bool isFillDisp)
        {
            _hWndControl.DispObj(obj, color, isFillDisp);
        }
        public void DispHobject(HObject obj, string color)
        {
            _hWndControl.DispObj(obj, color, false);
        }
        public void DispHobject(HObject obj,bool isFillDisp)
        {
            _hWndControl.DispObj(obj, null, isFillDisp);
        }
        public void DispText(HText MeasROIText)
        {
            _hWndControl.DispObj(MeasROIText);
        }

        /// <summary>
        /// 摘掉某个模块已登记的文字（重画本模块 ROI 之前调用，避免文字越叠越多）
        /// </summary>
        public void RemoveTextsOfModule(int moduleEncode, string moduleName)
        {
            _hWndControl?.RemoveTextsOfModule(moduleEncode, moduleName);
        }

        public void ResetWindowImage()
        {
        }
        #endregion

        public void Dispose()
        {
            try
            {
                ClearWindow();
            }
            catch
            {
            }

            try
            {
                _hWndControl?.Dispose();
            }
            catch
            {
            }

            _hWndControl = null;
            _roiController = null;
        }
    }
}
