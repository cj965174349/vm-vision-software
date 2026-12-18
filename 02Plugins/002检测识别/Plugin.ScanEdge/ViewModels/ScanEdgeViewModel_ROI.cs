using System;
using System.Windows.Forms;
using HalconDotNet;
using Plugin.ScanEdge.Views;
using VM.Halcon.Config;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Dialogs.Views;

namespace Plugin.ScanEdge.ViewModels
{
    public partial class ScanEdgeViewModel
    {
        [NonSerialized] private HRegion finalRegion_Temp = new HRegion(1.0, 1, 1);
        private HRegion finalRegion = new HRegion(1.0, 1, 1);

        [NonSerialized] private HRegion brushRegion = new HRegion(10.0, 10, 10);
        private eEditMode _EditMode = eEditMode.正常显示;

        /// <summary>
        /// 指定图像
        /// </summary>
        public eEditMode EditMode
        {
            get => _EditMode;
            set
            {
                Set(ref _EditMode, value, new Action(() =>
                {
                    switch (_EditMode)
                    {
                        case eEditMode.正常显示:
                            if (ModuleView is ScanEdgeView view)
                            {
                                view.mWindowH.DrawModel = false;
                            }

                            break;
                        case eEditMode.绘制涂抹:
                            DrawOrWipe(_EditMode);
                            break;
                        case eEditMode.擦除涂抹:
                            DrawOrWipe(_EditMode);
                            break;
                        default:
                            break;
                    }
                }));
            }
        }

        public Array BrushShapes { get; set; } = Enum.GetValues(typeof(eBrushShape));
        private eBrushShape _eBrushShape = eBrushShape.圆形;

        /// <summary>
        /// 涂抹形状
        /// </summary>
        public eBrushShape BrushShape
        {
            get => _eBrushShape;
            set { Set(ref _eBrushShape, value, () => SetBurshRegion()); }
        }

        private int _DrawSize = 10;

        /// <summary>
        /// 涂抹尺寸
        /// </summary>
        public int DrawSize
        {
            get => _DrawSize;
            set { Set(ref _DrawSize, value, () => SetBurshRegion()); }
        }

        private void SetBurshRegion()
        {
            HObject ho_temp_brush = new HObject();
            HTuple hv_Row1 = 10, hv_Column1 = 10, hv_Row2 = null, hv_Column2 = null;
            HTuple imageWidth, imageHeight;
            if (DispImage == null || !DispImage.IsInitialized())
            {
                return;
            }

            HImage image = new HImage(DispImage);
            image.GetImageSize(out imageWidth, out imageHeight);
            image.Dispose();
            switch (_eBrushShape)
            {
                case eBrushShape.圆形:
                    HOperatorSet.GenCircle(out ho_temp_brush, imageWidth / 2, imageHeight / 2, DrawSize);
                    if (hv_Row1.D != 0)
                    {
                        brushRegion.Dispose();
                        brushRegion = new HRegion(ho_temp_brush);
                    }
                    ho_temp_brush.Dispose();
                    break;
                case eBrushShape.矩形:
                    HOperatorSet.GenRectangle1(out ho_temp_brush, 0, 0, DrawSize, DrawSize);
                    if (hv_Row1.D != 0)
                    {
                        brushRegion.Dispose();
                        brushRegion = new HRegion(ho_temp_brush);
                    }
                    ho_temp_brush.Dispose();
                    break;
                default:
                    ho_temp_brush.Dispose();
                    break;
            }
        }

        /// <summary>
        /// 绘制或者擦除涂抹
        /// </summary>
        /// <param name="editMode"></param>
        private void DrawOrWipe(eEditMode editMode)
        {
            IsDrawing = true;// 设置正在绘制的状态为 true
            var view = ModuleView as ScanEdgeView;// 将 ModuleView 转换为 ScanEdgeView 类型
            if (view == null) return;// 如果转换失败，直接返回
            int paintGeneration = WpfFocusHelper.BeginPaintLoop();
            view.mWindowH.DrawModel = true;// 设置窗口的绘制模式为 true
            // 不把键盘焦点交给 Halcon 子窗口：get_mposition 只要求鼠标在窗口内，
            // 焦点留在 WinForms 子窗口会导致切换涂抹模式后输入框无法输入数字。
            WpfFocusHelper.ReturnToWindow(view);
            HTuple hv_Button = null; // 声明用于存储按钮、行、列信息的 HTuple 变量
            HTuple hv_Row = null, hv_Column = null;
            HTuple areaBrush, rowBrush, columnBrush, homMat2D; // 声明用于存储区域、行、列画刷以及仿射变换矩阵的 HTuple 变量
            HObject brush_region_affine = new HObject(); // 声明用于存储仿射变换后画刷区域的 HObject 变量
            if (DispImage == null)// 检查显示图像是否为空，如果为空则显示警告信息并返回
            {
                MessageView.Ins.MessageBoxShow("显示图像为空", eMsgType.Warn);
                return;
            }
            
            HObject ho_Image = new HObject(DispImage);// 创建一个 HObject 对象来存储显示图像
            try
            {
                if (brushRegion == null || !brushRegion.IsInitialized())// 检查画刷区域是否已经初始化，如果没有初始化则显示警告信息并返回
                {
                    MessageView.Ins.MessageBoxShow("未设置画刷!", eMsgType.Warn);
                    return;
                }
                else
                {
                    HOperatorSet.AreaCenter(brushRegion, out areaBrush, out rowBrush, out columnBrush);// 计算画刷区域的中心点
                }
        
                string color = "green";// 定义画刷的颜色
                //画出笔刷
                switch (editMode)// 根据编辑模式执行不同的操作
                {
                    case eEditMode.绘制涂抹:
                        color = "green";// 设置涂鸦模式下的画刷颜色为绿色
                        break;
                    case eEditMode.擦除涂抹:// 设置擦除模式下的画刷颜色为绿色
                        color = "green";
                        // 检查 finalRegion 是否有效，若无效则初始化
                        if (!finalRegion.IsInitialized())
                        {
                            finalRegion = new HRegion(); 
                            MessageView.Ins.MessageBoxShow("finalRegion 未初始化，已重新初始化", eMsgType.Warn);
                            return;
                        }
                        break;
                    default:
                        return; // 如果编辑模式不是绘制涂抹或擦除涂抹，则直接返回
                }
        
                HOperatorSet.SetColor(view.mWindowH.hv_window, color);// 设置窗口的前景色为指定的颜色
                if (finalRegion.IsInitialized())
                {
                    if (HomMat2D != null && HomMat2D.Length > 0)// 如果HomMat2D不为空且长度大于0，则对finalRegion进行放射变换
                    {
                        finalRegion_Temp =
                            new HRegion(finalRegion).AffineTransRegion(new HHomMat2D(HomMat2D), "nearest_neighbor");
                    }
                    else // 否则直接复制finalRegion
                    {
                        finalRegion_Temp = new HRegion(finalRegion);
                    }
        
                    view.mWindowH.DispObj(finalRegion_Temp, color);// 在窗口中显示变换后的finalRegion
                }
        
                #region "循环,等待涂抹"
        
                //鼠标状态
                hv_Button = 0;
                // 4为鼠标右键
                while (hv_Button != 4)
                {
                    //一直在循环,需要让halcon控件也响应事件,不然到时候跳出循环,之前的事件会一起爆发触发,
                    WpfFocusHelper.DoEvents();// 同时刷新 WinForms 消息与 WPF Dispatcher 输入队列，否则循环中打不进字
                    // 用户中途切到「正常显示 / 擦除涂抹」或模块窗口已关闭时立即退出。
                    // 这个 while 只认鼠标右键，鼠标一离开图像窗口就再也拿不到退出信号，
                    // 空转时界面只能靠 DoEvents 勉强响应，键盘输入会被彻底卡死。
                    if (EditMode != editMode || view.IsClosed || !WpfFocusHelper.IsCurrentPaintLoop(paintGeneration)) break;
                    hv_Row = -1;// 初始化鼠标坐标
                    hv_Column = -1;
                    //获取鼠标坐标
                    try
                    {
                        HOperatorSet.GetMposition(view.mWindowH.hv_window, out hv_Row, out hv_Column, out hv_Button);
                    }
                    catch (HalconException ex)// 如果获取鼠标位置时出现异常，将hv_Button重置为0
                    {
                        hv_Button = 0;
                    }
        
                    HOperatorSet.SetSystem("flush_graphic", "false");// 设置系统参数，避免图形在每次绘制时自动刷新
                    HOperatorSet.DispObj(ho_Image, view.mWindowH.hv_window);// 显示图像到窗口
                    ShowHRoi();// 显示ROI（感兴趣的区域）
                    //view.mWindowH.ClearROI();
                    if (finalRegion != null && finalRegion.IsInitialized())// 如果finalRegion已经初始化
                    {
                        if (HomMat2D != null && HomMat2D.Length > 0)// 同样的逻辑，对finalRegion进行变换或直接复制
                        {
                            finalRegion_Temp =
                                ((HRegion)finalRegion).AffineTransRegion(new HHomMat2D(HomMat2D), "nearest_neighbor");
                        }
                        else
                        {
                            finalRegion_Temp = ((HRegion)finalRegion);
                        }
                        // 在窗口中显示变换后的finalRegion
                        view.mWindowH.DispObj(finalRegion_Temp, color);
                    }

                    //check if mouse cursor is over window// 检查鼠标是否在窗口内
                    if (hv_Row >= 0 && hv_Column >= 0)
                    {
                        //放射变换  // 计算放射变换矩阵，根据当前鼠标位置和笔刷位置
                        HOperatorSet.VectorAngleToRigid(rowBrush, columnBrush, 0, hv_Row, hv_Column, 0, out homMat2D);
                        brush_region_affine.Dispose();// 释放之前的brush_region_affine对象
                        HOperatorSet.AffineTransRegion(brushRegion, out brush_region_affine, homMat2D,// 对笔刷区域进行放射变换
                            "nearest_neighbor");
                        HOperatorSet.DispObj(brush_region_affine, view.mWindowH.hv_window);// 在窗口中显示变换后的笔刷区域
                        HOperatorSet.SetSystem("flush_graphic", "true");// 设置系统参数，允许图形刷新
                        ShowTool.SetFont(view.mWindowH.hv_window, 20, "true", "false");// 设置字体和消息显示
                        ShowTool.SetMsg(view.mWindowH.hv_window, "按下鼠标左键涂抹,右键结束!", "window", 20, 20, "green", "false");
                        //1为鼠标左键
                        if (hv_Button == 1)// 检查鼠标左键是否被按下，1代表鼠标左键
                        {
                            //画出笔刷
                            switch (editMode)
                            {    // 根据不同的编辑模式进行不同的操作
                                case eEditMode.绘制涂抹:
                                {    // 如果finalRegion_Temp已经初始化，则与brush_region_affine进行合并
                                    if (finalRegion_Temp.IsInitialized())
                                    {
                                        HOperatorSet.Union2(finalRegion_Temp, brush_region_affine,// 从finalRegion_Temp中减去brush_region_affine
                                            out var ExpTmpOutVar_0);
                                        finalRegion_Temp.Dispose();
                                        finalRegion_Temp = new HRegion(ExpTmpOutVar_0);
                                        ExpTmpOutVar_0.Dispose();
                                    }
                                    else
                                    {   // 否则直接复制brush_region_affine
                                        finalRegion_Temp = new HRegion(brush_region_affine);
                                    }
                                    // 如果HomMat2D_Inverse不为空且长度大于0，则对finalRegion_Temp进行逆变换
                                    if (HomMat2D_Inverse != null && HomMat2D_Inverse.Length > 0)
                                    {
                                        finalRegion =
                                            finalRegion_Temp.AffineTransRegion(new HHomMat2D(HomMat2D_Inverse),
                                                "nearest_neighbor");
                                    }
                                    else// 否则直接复制finalRegion_Temp
                                    {
                                        finalRegion = new HRegion(finalRegion_Temp);
                                    }
                                }
                                    break;
                                case eEditMode.擦除涂抹:
                                {   // 从finalRegion_Temp中减去brush_region_affine
                                    HOperatorSet.Difference(finalRegion_Temp, brush_region_affine,
                                        out var ExpTmpOutVar_0);
                                    finalRegion_Temp.Dispose();
                                    finalRegion_Temp = new HRegion(ExpTmpOutVar_0);
                                    ExpTmpOutVar_0.Dispose();
                                    if (HomMat2D_Inverse != null && HomMat2D_Inverse.Length > 0)// 如果HomMat2D_Inverse不为空且长度大于0，则对finalRegion_Temp进行逆变换
                                    {
                                        finalRegion =
                                            finalRegion_Temp.AffineTransRegion(new HHomMat2D(HomMat2D_Inverse),
                                                "nearest_neighbor");
                                    }
                                    else// 否则直接复制finalRegion_Temp
                                    {
                                        finalRegion = new HRegion(finalRegion_Temp);
                                    }
                                }
                                    break;
                                default:
                                    return;
                            }
                        }
                    }
                }
        
                #endregion
            }
            catch (HalconException HDevExpDefaultException)
            {
                throw HDevExpDefaultException;
            }
            finally
            {
                if (WpfFocusHelper.IsCurrentPaintLoop(paintGeneration))
                {
                    // 旧循环被新模式取代时不能复位新模式，也不能把绘制状态/绘制标志改掉
                    if (EditMode == editMode) EditMode = eEditMode.正常显示;
                    view.mWindowH.ClearROI();
                    if (HomMat2D_Inverse != null && HomMat2D_Inverse.Length > 0)
                    {
                        finalRegion =
                            finalRegion_Temp.AffineTransRegion(new HHomMat2D(HomMat2D_Inverse), "nearest_neighbor");
                    }
                    else
                    {
                        finalRegion = new HRegion(finalRegion_Temp);
                    }

                    ShowHRoi();
                    view.mWindowH.DispObj(finalRegion, "blue");
                    view.mWindowH.DrawModel = false;
                    IsDrawing = false;
                }
                ho_Image?.Dispose();
                brush_region_affine?.Dispose();
                // 鼠标右键会再次把焦点交给 Halcon 子窗口，统一在输入队列之后还给 WPF 窗口
                WpfFocusHelper.ReturnToWindowDeferred(view);
            }
        }

        #region Commands

        [NonSerialized] private CommandBase _clearPaintCommand;

        public CommandBase ClearPaintCommand
        {
            get
            {
                return _clearPaintCommand ?? (_clearPaintCommand = new CommandBase((obj) =>
                {
                    finalRegion.Dispose();
                    finalRegion_Temp.Dispose();
                    finalRegion = new HRegion();
                    finalRegion.GenEmptyObj();
                    finalRegion_Temp = new HRegion();
                    finalRegion_Temp.GenEmptyObj();
                    if (!(ModuleView is ScanEdgeView view)) return;
                    ShowHRoi();
                }));
            }
        }

        #endregion
    }
}
public enum eBrushShape
{
    矩形,
    圆形,
}