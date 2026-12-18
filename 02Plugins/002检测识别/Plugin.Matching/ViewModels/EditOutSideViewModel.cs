using HalconDotNet;
using Plugin.Matching.Views;
using System;
using System.Runtime.Serialization;
using System.Windows.Forms;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Dialogs.Views;
using VM.Start.Services;

namespace Plugin.Matching.ViewModels
{
    [Serializable]
    public class EditOutSideViewModel : NotifyPropertyBase
    {
        #region Prop
        [NonSerialized]
        public MatchingViewModel matchingViewModel;
        [NonSerialized]
        public EditOutSideView view;

        public Array DrawShapes { get; set; } = Enum.GetValues(typeof(eDrawShape));
        private eDrawShape _DrawShape = eDrawShape.矩形;
        /// <summary>
        /// 涂抹形状
        /// </summary>
        public eDrawShape DrawShape
        {
            get => _DrawShape;
            set { Set(ref _DrawShape, value, new Action(() => SetBurshRegion())); }
        }
        private int _DrawSize = 10;
        /// <summary>
        /// 涂抹尺寸
        /// </summary>
        public int DrawSize
        {
            get => _DrawSize;
            set { Set(ref _DrawSize, value, new Action(() => SetBurshRegion())); }
        }
        /// <summary>
        /// 阈值下限值
        /// </summary>
        private int lowerValue=0;
        public int LowerValue { get => lowerValue; set => Set(ref lowerValue, value); }

        /// <summary>
        /// 阈值上限值
        /// </summary>
        private int upperValue=75;
        public int UpperValue { get => upperValue; set => Set(ref upperValue, value); }



        [NonSerialized]
        public HXLDCont contour_xld;
        [NonSerialized]
        public HObject OutImage;
        /// <summary>
        /// 最终选区（模板1 的干涉区域就存在这里，老配方/旧版本软件兼容的通道）
        /// </summary>
        public HObject FinalRegion { get; private set; }

        /// <summary>
        /// 正在编辑的模板2/3/4 的干涉区域。null 表示"这次编辑的是模板1"，此时所有读写都落到
        /// FinalRegion；非 null（哪怕是未初始化的空 HObject）时读写都落到这里，
        /// 保证编辑模板2 时绝不会把模板1 的区域顶掉。
        /// </summary>
        [NonSerialized]
        public HObject EditingRegion;

        /// <summary>当前这次涂抹真正读写的那份区域。</summary>
        public HObject ActiveRegion
        {
            get => EditingRegion ?? FinalRegion;
            private set
            {
                if (EditingRegion != null)
                    EditingRegion = value;
                else
                    FinalRegion = value;
            }
        }

        /// <summary>本次编辑对应哪个模板（1 起，仅用于标题提示）。</summary>
        [NonSerialized]
        public int EditingTemplateId = 1;

        /// <summary>点了【确认】：只有为 true 才把本次涂抹写回该模板。</summary>
        [NonSerialized]
        public bool Confirmed;

        private string _TitleText = "编辑干涉区域";
        /// <summary>窗口左上角标题（带模板名，避免不知道在改哪个模板）</summary>
        public string TitleText
        {
            get => _TitleText;
            set => Set(ref _TitleText, value);
        }


        [NonSerialized]
        HObject brushRegion = new HObject();
        private eEditMode _EditMode = eEditMode.正常显示;
        
        
        private bool _reverse_gray=false;
        
        public bool ReverseGray
        {
            get => _reverse_gray;
            set => Set(ref _reverse_gray, value);
        }

        private int _allowArea=10;

        public int AllowArea
        {
            get => _allowArea;
            set => Set(ref _allowArea, value);
        }
        
        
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

        /// <summary>
        /// 打开弹窗前把编辑模式复位成"正常显示"。
        /// 这个 ViewModel 是模块字段、跨次复用：上次关窗口时如果停在"绘制涂抹"
        /// （比如点 X 关闭，涂抹循环的 finally 被跳过），下次一打开单选框就显示在涂抹上，
        /// 现场会以为要重新涂。直接改字段 + 发通知，不走 setter —— 那个 setter 会启动涂抹循环。
        /// </summary>
        public void ResetEditModeForOpen()
        {
            if (_EditMode == eEditMode.正常显示) return;
            _EditMode = eEditMode.正常显示;
            RaisePropertyChanged(nameof(EditMode));
        }

        #endregion

        #region Command
        [NonSerialized]
        private CommandBase _LoadedCommand;
        public CommandBase LoadedCommand
        {
            get
            {
                return _LoadedCommand ?? (_LoadedCommand = new CommandBase((obj) =>
                {
                    if (view == null) return;
                    if (view.mWindowH != null) return;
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
                    // 没重新匹配到（或灰度模板无轮廓）时也要把已存的干涉区域画出来，
                    // 否则打开窗口一片空白，看不出这个模板到底设过区域没有
                    DispActiveRegionSafe("blue");

                    // 设置DrawSize 为OutImage的1/10
                    HOperatorSet.GetImageSize(OutImage, out HTuple width, out HTuple height);
                    DrawSize = Math.Min(width.I, height.I) / 10;

                    DrawSize = 10;
                }));
            }
        }
        [NonSerialized]
        private CommandBase _ConfirmCommand;
        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase((obj) =>
                {
                    if (view == null) return;
                    // 只置标记：把本次涂抹写回哪个模板由 MatchingViewModel 关闭窗口后处理，
                    // 这里不能碰 FinalRegion，否则编辑模板2 会把模板1 的区域一起改掉。
                    Confirmed = true;
                    EditMode = eEditMode.正常显示;
                    view.Close();
                }));
            }
        }

        [NonSerialized]
        private CommandBase _clearPaintCommand;
        public CommandBase ClearPaintCommand
        {
            get
            {
                return _clearPaintCommand ?? (_clearPaintCommand = new CommandBase((obj) =>
                {
                    ActiveRegion?.Dispose();
                    // 清空后留一份「已初始化的空区域」：未初始化的 new HObject() 如果留在
                    // FinalRegion 上，保存配方时 BinaryFormatter 调 HALCON serialize_object
                    // 会报 #4056 object-ID is NULL。空区域 CountObj()==0，各处判空仍当"没设区域"。
                    var empty = new HObject();
                    empty.GenEmptyObj();
                    ActiveRegion = empty;

                    view.mWindowH.HobjectToHimage(OutImage);
                    if (contour_xld != null && contour_xld.IsInitialized())
                        view.mWindowH.WindowH.DispHobject(contour_xld, "green");
                }));
            }
        }
        #endregion

        #region Method
        /// <summary>
        /// 绘制笔刷区域
        /// </summary>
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
                        brushRegion?.Dispose();
                        brushRegion = ho_temp_brush;
                    }
                    break;
                default:
                    break;
            }

        }
        /// <summary>兜底：保存前把可能残留的未初始化图标对象清成 null，
        /// 绝不让它进 BinaryFormatter（HALCON serialize_object 报 #4056 object-ID is NULL）。</summary>
        [OnSerializing]
        private void OnSerializingSanitize(StreamingContext context)
        {
            try
            {
                if (FinalRegion != null && !FinalRegion.IsInitialized()) FinalRegion = null;
            }
            catch
            {
                FinalRegion = null;
            }
        }

        /// <summary>
        /// 显示本次编辑的那份区域。模板2/3/4 没设过区域时 EditingRegion 是"未初始化的空对象"，
        /// 直接交给 DispObj 会抛 HTupleAccessException（窗口一打开就少画轮廓），所以先 CountObj 判过。
        /// </summary>
        private void DispActiveRegionSafe(string color)
        {
            try
            {
                var r = ActiveRegion;
                if (r == null || !r.IsInitialized() || r.CountObj() < 1) return;
                view.mWindowH.DispObj(r, color);
            }
            catch (Exception) { }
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
                if (brushRegion == null || !brushRegion.IsInitialized())
                    SetBurshRegion();

                HOperatorSet.AreaCenter(brushRegion, out areaBrush, out rowBrush, out columnBrush);

                string color = "blue";
                //画出笔刷
                switch (editMode)
                {
                    case eEditMode.绘制涂抹:
                        color = "blue";
                        break;
                    case eEditMode.擦除涂抹:
                        color = "red";
                        //检查本次编辑的那份区域是否真的有内容（模板2/3/4 的"空占位"对象 CountObj=0）
                        var curRegion = ActiveRegion;
                        if (curRegion == null || !curRegion.IsInitialized() || curRegion.CountObj() < 1)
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
                if (ActiveRegion == null)
                {
                    // 同上：不能用未初始化的 new HObject()，否则确认后可能留在 FinalRegion 上导致保存 #4056
                    var emptyRegion = new HObject();
                    emptyRegion.GenEmptyObj();
                    ActiveRegion = emptyRegion;
                }
                DispActiveRegionSafe(color);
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

                    DispActiveRegionSafe(color);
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
                                        if (ActiveRegion != null && ActiveRegion.IsInitialized())
                                        {
                                            HObject ExpTmpOutVar_0;
                                            HOperatorSet.Union2(ActiveRegion, brush_region_affine, out ExpTmpOutVar_0);
                                            ActiveRegion.Dispose();
                                            ActiveRegion = ExpTmpOutVar_0;
                                        }
                                        else
                                        {
                                            ActiveRegion = new HObject(brush_region_affine);
                                        }

                                    }
                                    break;
                                case eEditMode.擦除涂抹:
                                    {
                                        HObject ExpTmpOutVar_0;
                                        HOperatorSet.Difference(ActiveRegion, brush_region_affine, out ExpTmpOutVar_0);
                                        ActiveRegion.Dispose();
                                        ActiveRegion = ExpTmpOutVar_0;
                                    }
                                    break;
                                default:
                                    return;
                            }
                        }
                    }
                }

                this.EditMode=eEditMode.正常显示;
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
                    DispActiveRegionSafe("blue");
                    view.mWindowH.DispObj(contour_xld, "green");
                    view.mWindowH.DrawModel = false;
                }
                WpfFocusHelper.ReturnToWindowDeferred(view);
            }

        }

        /// <summary>
        /// 查找裁切的图上显示模板匹配
        /// </summary>
        ///
        
        /// <summary>
        /// 匹配坐标
        /// </summary>
        public Coord_Info MathCoord = new Coord_Info();
        public void FindModel()
        {
            int mathNum = int.Parse(matchingViewModel.GetLinkValue(matchingViewModel.MathNum).ToString());
            HImage image = new HImage(OutImage);

            // 必须用"当前模板"自己的句柄与查找参数：模板2/3/4 的模板图和模板1 不是同一个工件，
            // 拿模板1 的句柄去找模板2 的裁剪图，参考位姿就会算错，干涉区域跟着错位。
            var tplParam = matchingViewModel.CurrentParamForEdit();
            bool tpl1 = tplParam == null;

            // 角度范围允许写成 180/-180（跨 360°，等价于 -180/180），送 HALCON 前归一化成 [小, 大]
            double outStar = matchingViewModel.EditViewModel.CurStartPhi;
            double outEnd = matchingViewModel.EditViewModel.CurEndPhi;
            Plugin.Matching.Model.TplParamSet.NormalizeAngleRange(ref outStar, ref outEnd);

            var param = new FindModelParams()
            {
                GreedDegree = tpl1 ? matchingViewModel.GreedDeg : tplParam.GreedDeg,
                MaxOverlap = tpl1 ? matchingViewModel.MaxOverlap : tplParam.MaxOverlap,
                MinScore = tpl1 ? matchingViewModel.MinScore : tplParam.MinScore,
                StarPhi  = outStar,
                OverPhi = outEnd,
                MaxScale = matchingViewModel.EditViewModel.CurMaxScale,
                MinScale = matchingViewModel.EditViewModel.CurMinScale,
                NumberMatch = mathNum,
                NumLevels = tpl1 ? matchingViewModel.Levels : tplParam.Levels
            };

            var workModel = matchingViewModel.WorkModel;
            if (workModel == null || !workModel.IsInitialized()) return;

            if (Find.FindModel(matchingViewModel.CurModelType, image, workModel, param,
                    out MathCoord) <= 0) return;
            //仿射变换-检测结果
            HTuple tempMat2D = new HTuple();
            HOperatorSet.VectorAngleToRigid(0, 0, 0, MathCoord.Y, MathCoord.X, MathCoord.Phi, out tempMat2D);
            // 匹配带缩放时轮廓也要跟着缩放，否则和实物差一圈
            double matchScale = MathCoord.ScaleOrOne;
            if (Math.Abs(matchScale - 1.0) > 1e-6)
            {
                // ScaleLocal：先缩放轮廓再摆到匹配位置，位置不会被缩放带走
                HOperatorSet.HomMat2dScaleLocal(tempMat2D, matchScale, matchScale, out tempMat2D);
            }
            //检测结果-对XLD应用任意加法 2D 变换（灰度模板没有形状轮廓，别强转）
            contour_xld = workModel is HShapeModel shapeModel
                ? shapeModel.GetShapeModelContours(1).AffineTransContourXld(new HHomMat2D(tempMat2D))
                : null;
            view.mWindowH.HobjectToHimage(OutImage);
            DispActiveRegionSafe("blue");
            if (contour_xld != null && contour_xld.IsInitialized())
                view.mWindowH.DispObj(contour_xld, "green");

        }
        #endregion
    }
}
