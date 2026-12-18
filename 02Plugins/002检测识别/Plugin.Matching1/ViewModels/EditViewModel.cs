using HalconDotNet;
using Plugin.Matching1.Views;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.UI.WebControls;
using System.Windows.Documents;
using System.Windows.Forms;
using System.Windows.Media;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Halcon.Model;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Dialogs.Views;
using VM.Start.Models;

namespace Plugin.Matching1.ViewModels
{
    [Serializable]
    public class EditViewModel : NotifyPropertyBase
    {
        #region Prop
        [NonSerialized]
        public Matching1ViewModel matchingViewModel;
        [NonSerialized]
        public EditView view;
        private double _StartPhi = -180f;
        /// <summary>
        /// 起始角度
        /// </summary>
        public double StartPhi
        {
            get { return _StartPhi; }
            set { Set(ref _StartPhi, value); }
        }
        private double _EndPhi = 180f;
        /// <summary>
        /// 结束角度
        /// </summary>
        public double EndPhi
        {
            get { return _EndPhi; }
            set { Set(ref _EndPhi, value); }
        }
        private double _MinScale = 0.8;
        /// <summary>
        /// 最小缩放比例
        /// </summary>
        public double MinScale
        {
            get { return _MinScale; }
            set { Set(ref _MinScale, value); }
        }
        private double _MaxScale = 1.1;
        /// <summary>
        /// 最大缩放比例
        /// </summary>
        public double MaxScale
        {
            get { return _MaxScale; }
            set { Set(ref _MaxScale, value); }
        }
        public Array CompTypes { get; set; } = Enum.GetValues(typeof(eCompType));
        private eCompType _CompType = eCompType.黑白对比局部不一致;
        /// <summary>
        /// 对比极性
        /// </summary>
        public eCompType CompType
        {
            get { return _CompType; }
            set { Set(ref _CompType, value); }
        }
        public Array Optimizations { get; set; } = Enum.GetValues(typeof(eOptimization));
        private eOptimization _Optimization = eOptimization.正常;
        /// <summary>
        /// 精细程度
        /// </summary>
        public eOptimization Optimization
        {
            get { return _Optimization; }
            set { Set(ref _Optimization, value); }
        }
        public Array DrawShapes { get; set; } = Enum.GetValues(typeof(eDrawShape));
        private eDrawShape _DrawShape = eDrawShape.圆形;
        /// <summary>
        /// 涂抹形状
        /// </summary>
        public eDrawShape DrawShape
        {
            get { return _DrawShape; }
            set { Set(ref _DrawShape, value, new Action(() => SetBurshRegion())); }
        }
        private int _DrawSize = 10;
        /// <summary>
        /// 涂抹尺寸
        /// </summary>
        public int DrawSize
        {
            get { return _DrawSize; }
            set { Set(ref _DrawSize, value, new Action(() => SetBurshRegion())); }
        }

        private int _Threshold = 30;
        /// <summary>
        /// 梯度阈值
        /// </summary>
        public int Threshold
        {
            get { return _Threshold; }
            set { Set(ref _Threshold, value); }
        }
        private int _MinLength = 10;
        /// <summary>
        /// 最小长度
        /// </summary>
        public int MinLength
        {
            get { return _MinLength; }
            set { Set(ref _MinLength, value); }
        }
        [NonSerialized]
        public HXLDCont contour_xld;
        [NonSerialized]
        public HObject OutImage;
        [NonSerialized]
        HObject finalRegion = new HObject();
        /// <summary>建模板所用区域的中心（图像坐标）。匹配不到时用它把模型轮廓画回原位置。</summary>
        private double _modelRefRow;
        private double _modelRefCol;
        [NonSerialized]
        HObject brushRegion = new HObject();
        private eEditMode _EditMode = eEditMode.正常显示;
        /// <summary>
        /// 指定图像
        /// </summary>
        public eEditMode EditMode
        {
            get { return _EditMode; }
            set
            {
                Set(ref _EditMode, value, new Action(() =>
                {
                    switch (_EditMode)
                    {
                        case eEditMode.正常显示:
                            view.mWindowH.DrawModel = false;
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

        #endregion

        #region Command
        [NonSerialized]
        private CommandBase _LoadedCommand;
        public CommandBase LoadedCommand
        {
            get
            {
                if (_LoadedCommand == null)
                {
                    _LoadedCommand = new CommandBase((obj) =>
                    {
                        if (view != null)
                        {
                            if (view.mWindowH == null)
                            {
                                view.mWindowH = new VMHWindowControl();
                                view.winFormHost.Child = view.mWindowH;
                                view.mWindowH.HobjectToHimage(OutImage);
                                //view.mWindowH.WindowH.DispHobject(contour_xld, "green");
                                //if (finalRegion.IsInitialized())
                                //{
                                //    view.mWindowH.DispObj(finalRegion, "blue");
                                //}
                                if (OutImage != null && OutImage.IsInitialized())
                                {
                                    FindModel();
                                }

                                DrawSize = 5;
                            }
                        }
                    });
                }
                return _LoadedCommand;
            }
        }
        [NonSerialized]
        private CommandBase _ConfirmCommand;
        public CommandBase ConfirmCommand
        {
            get
            {
                if (_ConfirmCommand == null)
                {
                    _ConfirmCommand = new CommandBase((obj) =>
                    {
                        if (view != null)
                        {
                            view.Close();
                        }
                    });
                }
                return _ConfirmCommand;
            }
        }
        [NonSerialized]
        private CommandBase _RelearnCommand;
        public CommandBase RelearnCommand
        {
            get
            {
                if (_RelearnCommand == null)
                {
                    _RelearnCommand = new CommandBase((obj) =>
                    {
                        CreateModel();
                        FindModel();
                    });
                }
                return _RelearnCommand;
            }
        }

        [NonSerialized]
        private CommandBase _ClearPaintCommand;
        public CommandBase ClearPaintCommand
        {
            get
            {
                if (_ClearPaintCommand == null)
                {
                    _ClearPaintCommand = new CommandBase((obj) =>
                    {
                        finalRegion.Dispose();
                        view.mWindowH.HobjectToHimage(OutImage);
                        view.mWindowH.WindowH.DispHobject(contour_xld, "green");
                    });
                }
                return _ClearPaintCommand;
            }
        }
        #endregion

        #region Method
        private void SetBurshRegion()
        {
            HObject ho_temp_brush = new HObject();
            HTuple hv_Row1 = 10, hv_Column1 = 10, hv_Row2 = null, hv_Column2 = null;
            HTuple imageWidth, imageHeight;
            HImage image = new HImage(OutImage);
            image.GetImageSize(out imageWidth, out imageHeight);
            switch (_DrawShape)
            {
                case eDrawShape.圆形:
                    HOperatorSet.GenCircle(out ho_temp_brush, imageWidth / 2, imageHeight / 2, DrawSize);
                    if (hv_Row1.D != 0)
                    {
                        if (brushRegion == null)
                        {
                            brushRegion = new HObject();
                        }
                        brushRegion.Dispose();
                        brushRegion = ho_temp_brush;
                    }
                    break;
                case eDrawShape.矩形:
                    HOperatorSet.GenRectangle1(out ho_temp_brush, 0, 0, DrawSize, DrawSize);
                    if (hv_Row1.D != 0)
                    {
                        brushRegion.Dispose();
                        brushRegion = ho_temp_brush;
                    }
                    break;
                default:
                    break;
            }

        }
        /// <summary>
        /// 绘制或者擦除涂抹
        /// </summary>
        /// <param name="editMode"></param>
        private void DrawOrWipe(eEditMode editMode)
        {
            if (view == null) return;
            int paintGeneration = WpfFocusHelper.BeginPaintLoop();
            view.mWindowH.DrawModel = true;
            // 不把键盘焦点交给 Halcon 子窗口，否则切换涂抹模式后输入框无法输入数字
            WpfFocusHelper.ReturnToWindow(view);
            HTuple hv_Button = null;
            HTuple hv_Row = null, hv_Column = null;
            HTuple areaBrush, rowBrush, columnBrush, homMat2D;
            HObject brush_region_affine = new HObject();
            HObject ho_Image = new HObject(OutImage);
            try
            {
                if (!brushRegion.IsInitialized())
                {
                    MessageView.Ins.MessageBoxShow("未设置画刷!", eMsgType.Warn);
                    return;
                }
                else
                {
                    HOperatorSet.AreaCenter(brushRegion, out areaBrush, out rowBrush, out columnBrush);
                }
                string color = "blue";
                //画出笔刷
                switch (editMode)
                {
                    case eEditMode.绘制涂抹:
                        color = "blue";
                        break;
                    case eEditMode.擦除涂抹:
                        color = "red";
                        //检查finalRegion是否有效
                        if (!finalRegion.IsInitialized())
                        {
                            MessageView.Ins.MessageBoxShow("请先涂抹出合适区域,再使用擦除功能!", eMsgType.Warn);
                            return;
                        }
                        break;
                    default:
                        return;
                }
                HOperatorSet.SetColor(view.mWindowH.hv_window, color);
                //显示
                view.mWindowH.HobjectToHimage(OutImage);
                view.mWindowH.DispObj(contour_xld, "green");
                if (finalRegion.IsInitialized())
                {
                    view.mWindowH.DispObj(finalRegion, color);
                }
                #region "循环,等待涂抹"

                //鼠标状态
                hv_Button = 0;
                // 4为鼠标右键
                while (hv_Button != 4)
                {
                    //一直在循环,需要让halcon控件也响应事件,不然到时候跳出循环,之前的事件会一起爆发触发,
                    WpfFocusHelper.DoEvents();
                    // 用户中途切到「正常显示 / 擦除涂抹」或窗口已关闭时立即退出。
                    // 这个 while 只认鼠标右键，鼠标一离开图像窗口就再也拿不到退出信号，
                    // 空转时界面只能靠 DoEvents 勉强响应，键盘输入会被彻底卡死。
                    if (EditMode != editMode || view == null || !WpfFocusHelper.IsCurrentPaintLoop(paintGeneration)) break;
                    hv_Row = -1;
                    hv_Column = -1;
                    //获取鼠标坐标
                    try
                    {
                        HOperatorSet.GetMposition(view.mWindowH.hv_window, out hv_Row, out hv_Column, out hv_Button);
                    }
                    catch (HalconException ex)
                    {
                        hv_Button = 0;
                    }
                    HOperatorSet.SetSystem("flush_graphic", "false");
                    HOperatorSet.DispObj(ho_Image, view.mWindowH.hv_window);
                    view.mWindowH.DispObj(contour_xld, "green");

                    if (finalRegion.IsInitialized())
                    {
                        view.mWindowH.DispObj(finalRegion, color);
                    }
                    //check if mouse cursor is over window
                    if (hv_Row >= 0 && hv_Column >= 0)
                    {
                        //放射变换
                        HOperatorSet.VectorAngleToRigid(rowBrush, columnBrush, 0, hv_Row, hv_Column, 0, out homMat2D);
                        brush_region_affine.Dispose();
                        HOperatorSet.AffineTransRegion(brushRegion, out brush_region_affine, homMat2D, "nearest_neighbor");
                        HOperatorSet.DispObj(brush_region_affine, view.mWindowH.hv_window);
                        HOperatorSet.SetSystem("flush_graphic", "true");
                        ShowTool.SetFont(view.mWindowH.hv_window, 20, "true", "false");
                        ShowTool.SetMsg(view.mWindowH.hv_window, "按下鼠标左键涂抹,右键结束!", "window", 20, 20, "green", "false");
                        //1为鼠标左键
                        if (hv_Button == 1)
                        {

                            //画出笔刷
                            switch (editMode)
                            {
                                case eEditMode.绘制涂抹:
                                    {
                                        if (finalRegion.IsInitialized())
                                        {
                                            HObject ExpTmpOutVar_0;
                                            HOperatorSet.Union2(finalRegion, brush_region_affine, out ExpTmpOutVar_0);
                                            finalRegion.Dispose();
                                            finalRegion = ExpTmpOutVar_0;
                                        }
                                        else
                                        {
                                            finalRegion = new HObject(brush_region_affine);
                                        }

                                    }
                                    break;
                                case eEditMode.擦除涂抹:
                                    {
                                        HObject ExpTmpOutVar_0;
                                        HOperatorSet.Difference(finalRegion, brush_region_affine, out ExpTmpOutVar_0);
                                        finalRegion.Dispose();
                                        finalRegion = ExpTmpOutVar_0;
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
                    // 切换模式时旧循环不能把新模式打回「正常显示」
                    if (EditMode == editMode) EditMode = eEditMode.正常显示;
                    view.mWindowH.HobjectToHimage(OutImage);
                    view.mWindowH.DispObj(finalRegion, "blue");
                    view.mWindowH.DispObj(contour_xld, "green");
                    view.mWindowH.DrawModel = false;
                }
                WpfFocusHelper.ReturnToWindowDeferred(view);
            }

        }
        public void CreateModel()
        {
            try
            {
                HImage image = new HImage(OutImage);
                if (image == null || !image.IsInitialized())
                {
                    Logger.AddLog($"{matchingViewModel.ModuleParam.ModuleName}无图像！", eMsgType.Warn);
                    return;
                }
                // 涂抹 = 干扰区，建模板时把它排除掉（现场既定用法：涂抹用来圈出要排除的区域）。
                // 不能用 difference(image, region)：该调用输出类型会变（涂抹非空时输出 image），
                // 再 new HRegion 必抛 "expected region, got image"（#3513）。
                // 改为 region 域求差：GetDomain(image) - 涂抹区域 → 输出恒为 region，
                // 再 reduce_domain 归约图像域，语义等价于"在扣除干扰区后的图像上提特征"。
                if (finalRegion != null && finalRegion.IsInitialized())
                {
                    int paintCount = 0;
                    try { paintCount = finalRegion.CountObj(); } catch { paintCount = 0; }
                    string paintClass = "";
                    if (paintCount > 0)
                    {
                        // GetObjClass 对空对象会抛 HTupleAccessException，必须 CountObj 先行判过再取
                        try { paintClass = finalRegion.GetObjClass(); } catch { paintClass = ""; }
                    }

                    if (paintCount > 0 && paintClass == "region")
                    {
                        HObject domainObj = null;
                        HObject keepObj = null;
                        HRegion keepRegion = null;
                        try
                        {
                            HOperatorSet.GetDomain(image, out domainObj);
                            // region - region：输出恒为 region（涂抹为空对象时返回全集，不会退化）
                            HOperatorSet.Difference(domainObj, finalRegion, out keepObj);
                            keepRegion = new HRegion(keepObj);
                            if (keepRegion.Area.D > 0.5)
                            {
                                HImage reducedImage = image.ReduceDomain(keepRegion);
                                image.Dispose();
                                image = reducedImage;
                            }
                            else
                            {
                                Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                                    + "：涂抹区域覆盖了整幅图像，没有可用的模板区域，本次按全图创建模板", eMsgType.Warn);
                            }
                        }
                        catch (Exception paintEx)
                        {
                            // 排除干扰区失败时不让建模板整体失败，退化为按全图建并记日志
                            Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                                + "：排除涂抹区域失败，改按全图创建模板（" + paintEx.Message + "）", eMsgType.Warn);
                        }
                        finally
                        {
                            if (keepRegion != null) keepRegion.Dispose();
                            if (keepObj != null) keepObj.Dispose();
                            if (domainObj != null) domainObj.Dispose();
                        }
                    }
                    // 未涂抹（含【清除涂抹】后的空对象）→ 直接按全图，无需处理
                }
                var createModelParams = new CreateModelParams
                {
                    ThresholdHigh = Threshold,
                    ThresholdLow = 1,
                    NumLevels = matchingViewModel.Levels,
                    StarPhi = StartPhi,
                    EndPhi = EndPhi,
                    MinScale = MinScale,
                    MaxScale = MaxScale,
                    Polar = CompType,
                    Optimization = Optimization
                };
                // 先自己提一次边缘：建模板用它，同时用它的外接框中心当"模型原点在图像里的位置"。
                // 形状模板（_xld 版本）的轮廓坐标 = 图像坐标 - XLD 外接框中心，
                // get_shape_model_origin 恒返回 (0,0)，所以只有 XLD 自己的外接框中心才是那个原点。
                // 以前用模板 ROI 的外接框中心代替，只要 ROI 里有大片没边缘的区域就会差出十几像素，
                // 兜底画出来的轮廓自然和实物错开。
                HXLDCont buildEdges = null;
                try
                {
                    buildEdges = image.EdgesSubPix("canny", 1,
                        createModelParams.ThresholdLow, createModelParams.ThresholdHigh);
                    HTuple edgeCount;
                    try { HOperatorSet.CountObj(buildEdges, out edgeCount); } catch { edgeCount = 0; }
                    if (edgeCount.I > 0)
                    {
                        HTuple er1, ec1, er2, ec2;
                        HOperatorSet.SmallestRectangle1Xld(buildEdges, out er1, out ec1, out er2, out ec2);
                        _modelRefRow = (er1.TupleMin().D + er2.TupleMax().D) / 2.0;
                        _modelRefCol = (ec1.TupleMin().D + ec2.TupleMax().D) / 2.0;
                    }
                    else
                    {
                        buildEdges = null;
                    }
                }
                catch (Exception)
                {
                    buildEdges = null;
                }

                if (buildEdges != null && matchingViewModel.ModelType == eModelType.形状模板)
                {
                    Find.CreateModelFromXld(buildEdges, createModelParams, ref matchingViewModel.ModelImage);
                    buildEdges.Dispose(); // 轮廓已用于建模，释放提边中间结果
                }
                else
                {
                    Find.CreateModel(matchingViewModel.ModelType, image, createModelParams, ref matchingViewModel.ModelImage);
                }

                // Find.CreateModel 内部自己 try/catch，失败不向上抛，
                // 所以这里要回头验一下模型是否真的可用，否则会拿无效句柄去匹配（界面像"没反应"）
                if (!IsModelUsable())
                {
                    Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                        + "：创建模板失败，模板句柄不可用（请检查涂抹区域与边缘阈值）", eMsgType.Error);
                    return;
                }

                int mathNum = int.Parse(matchingViewModel.GetLinkValue(matchingViewModel.MathNum).ToString());
                Logger.AddLog(matchingViewModel.ModuleParam.ModuleName + ":创建模板成功！");

            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
            }
        }
        /// <summary>
        /// 按"模型原点在图像里的位置 + 角度 + 缩放"生成模板轮廓。
        /// 形状模板的轮廓是相对坐标（原点 = 建模板时边缘的外接框中心），必须平移；
        /// 缩放也要带上：最小/最大比例不是 1 时匹配可能以 0.9/1.1 命中，
        /// 只做平移+旋转会让轮廓和实物差一圈。
        /// </summary>
        private HXLDCont BuildContourAt(double row, double col, double phi, double scale)
        {
            // 灰度模板（NCC）没有 shape model 轮廓，别去强转
            if (matchingViewModel.ModelType != eModelType.形状模板) return null;
            HTuple mat;
            HOperatorSet.VectorAngleToRigid(0, 0, 0, row, col, phi, out mat);
            if (scale > 0.05 && scale < 20 && Math.Abs(scale - 1.0) > 1e-6)
            {
                // 必须用 ScaleLocal：缩放放在平移之前。HomMat2dScale 是整体后缩放，
                // 会把匹配位置一起缩掉，轮廓反而离开实物。
                HOperatorSet.HomMat2dScaleLocal(mat, scale, scale, out mat);
            }
            return ((HShapeModel)matchingViewModel.ModelImage).GetShapeModelContours(1)
                .AffineTransContourXld(new HHomMat2D(mat));
        }

        public void FindModel()
        {
            int mathNum = int.Parse(matchingViewModel.GetLinkValue(matchingViewModel.MathNum).ToString());
            HImage image = new HImage(OutImage);
            var findModelParams = new FindModelParams
            {
                MinScore = matchingViewModel.MinScore,
                MaxOverlap = matchingViewModel.MaxOverlap,
                GreedDegree = matchingViewModel.GreedDeg,
                StarPhi = StartPhi,
                OverPhi = EndPhi,
                MinScale = MinScale,
                MaxScale = MaxScale,
                NumLevels = matchingViewModel.Levels,
                NumberMatch = mathNum
            };
            int found = Find.FindModel(matchingViewModel.ModelType, image, matchingViewModel.ModelImage, findModelParams, out matchingViewModel.MathCoord);
            if (found <= 0)
            {
                // 没匹配到也必须给反馈：原先什么都不做，界面停在旧画面，
                // 现场看到的就是"重新学习不生效、有效区域模板轮廓不显示"。
                if (!IsModelUsable())
                {
                    RedrawTemplatePreview();
                    Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                        + "：模板不可用，无法在当前图像中匹配（请重新创建模板）", eMsgType.Warn);
                    return;
                }
                double bestScore = -1;
                try
                {
                    // 最小分数放到 0 再匹配一次，只为拿到最像的位置与真实得分，
                    // 好把模板轮廓画出来、并在日志里说明差多少分。
                    var lowParam = new FindModelParams
                    {
                        MinScore = 0,
                        MaxOverlap = findModelParams.MaxOverlap,
                        GreedDegree = findModelParams.GreedDegree,
                        StarPhi = findModelParams.StarPhi,
                        OverPhi = findModelParams.OverPhi,
                        MinScale = findModelParams.MinScale,
                        MaxScale = findModelParams.MaxScale,
                        NumLevels = findModelParams.NumLevels,
                        NumberMatch = 1
                    };
                    if (Find.FindModel(matchingViewModel.ModelType, image,
                            matchingViewModel.ModelImage, lowParam, out var best) > 0)
                    {
                        bestScore = best.Score;
                        contour_xld = BuildContourAt(best.Y, best.X, best.Phi, best.ScaleOrOne);
                    }
                }
                catch (Exception ex)
                {
                    Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                        + "：绘制模板轮廓失败（" + ex.Message + "）", eMsgType.Warn);
                }

                if (bestScore < 0)
                {
                    // 连最低分都找不到：按建模板区域中心把轮廓画回原始位置，
                    // 至少让现场看到"模板长什么样、建在哪儿"，而不是一片没反应
                    try
                    {
                        // 建模板的边缘外接框中心 = 模型原点在图像里的真实位置
                        contour_xld = BuildContourAt(_modelRefRow, _modelRefCol, 0, 1.0);
                    }
                    catch (Exception ex2)
                    {
                        Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                            + "：按原始位置绘制模板轮廓失败（" + ex2.Message + "）", eMsgType.Warn);
                    }
                }

                RedrawTemplatePreview();
                Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                    + "：模板已重建，但当前参数下未匹配到目标"
                    + (bestScore >= 0
                        ? $"（最高得分 {bestScore:F3}，最小分数 {findModelParams.MinScore:F3}，可调低最小分数后重试）"
                        : "（整幅图都找不到该模板，请检查涂抹区域 / 边缘阈值）")
                    , eMsgType.Warn);
                return;
            }
            {
                // 编辑窗口里显示的就是建模板用的那张图，匹配位置理应紧贴 _modelRef；
                // 差太远说明匹配飘了，这时按匹配位置画会让现场看到"轮廓和实物不重叠"，
                // 所以退回建模板位置画，并在日志里说清差了多少像素。
                double offRow = matchingViewModel.MathCoord.Y - _modelRefRow;
                double offCol = matchingViewModel.MathCoord.X - _modelRefCol;
                double offDist = Math.Sqrt(offRow * offRow + offCol * offCol);
                double imgSpan = 0;
                try
                {
                    HOperatorSet.GetImageSize(OutImage, out HTuple iw, out HTuple ih);
                    imgSpan = Math.Min(iw.D, ih.D);
                }
                catch (Exception) { }

                if (imgSpan <= 0 || offDist <= Math.Max(8.0, imgSpan * 0.15))
                {
                    contour_xld = BuildContourAt(matchingViewModel.MathCoord.Y, matchingViewModel.MathCoord.X,
                        matchingViewModel.MathCoord.Phi, matchingViewModel.MathCoord.ScaleOrOne);
                }
                else
                {
                    contour_xld = BuildContourAt(_modelRefRow, _modelRefCol, 0, 1.0);
                    Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                        + "：匹配位置偏离模板原始位置 " + offDist.ToString("F1") + " 像素"
                        + "（得分 " + matchingViewModel.MathCoord.Score.ToString("F3")
                        + "），轮廓已按模板原始位置显示；若运行匹配也在偏，请调低最小分数或减少金字塔层级",
                        eMsgType.Warn);
                }
                view.mWindowH.HobjectToHimage(OutImage);
                if (finalRegion != null && finalRegion.IsInitialized())
                {
                    try
                    {
                        if (finalRegion.CountObj() > 0) view.mWindowH.DispObj(finalRegion, "blue");
                    }
                    catch (Exception) { }
                }
                if (contour_xld != null && contour_xld.IsInitialized())
                {
                    view.mWindowH.DispObj(contour_xld, "green");
                }
            }

        }

        /// <summary>
        /// 检查模型句柄是否真的可用（能取到轮廓）。Find.CreateModel 内部吞异常，
        /// 光看函数返回判断不了建模板是否成功。
        /// </summary>
        private bool IsModelUsable()
        {
            if (matchingViewModel == null || matchingViewModel.ModelImage == null) return false;
            try
            {
                if (!matchingViewModel.ModelImage.IsInitialized()) return false;
                if (matchingViewModel.ModelType == eModelType.形状模板)
                {
                    var c = ((HShapeModel)matchingViewModel.ModelImage).GetShapeModelContours(1);
                    return c != null;
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                    + "：模板校验失败（" + ex.Message + "）", eMsgType.Warn);
                return false;
            }
        }

        /// <summary>重绘图像 + 涂抹区域 + 模板轮廓，不依赖匹配是否成功。</summary>
        private void RedrawTemplatePreview()
        {
            if (view == null || view.mWindowH == null) return;
            try { view.mWindowH.HobjectToHimage(OutImage); } catch (Exception) { }
            if (finalRegion != null && finalRegion.IsInitialized())
            {
                try
                {
                    if (finalRegion.CountObj() > 0) view.mWindowH.DispObj(finalRegion, "blue");
                }
                catch (Exception) { }
            }
            if (contour_xld != null && contour_xld.IsInitialized())
            {
                try { view.mWindowH.DispObj(contour_xld, "green"); } catch (Exception) { }
            }
        }
        #endregion
    }
}
