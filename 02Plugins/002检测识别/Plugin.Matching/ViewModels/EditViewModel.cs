using HalconDotNet;
using Plugin.Matching.Model;
using Plugin.Matching.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.Serialization;
using System.Windows.Forms;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Halcon.Model;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Dialogs.Views;

namespace Plugin.Matching.ViewModels
{
    [Serializable]
    public class EditViewModel : NotifyPropertyBase
    {
        #region Prop
        [NonSerialized]
        public MatchingViewModel matchingViewModel;

        public MatchingViewModel MatchingViewModel
        {
            get => matchingViewModel;
            set => matchingViewModel = value;
        }

        [NonSerialized]
        public EditView view;
        private double _StartPhi = TplParamSet.DefaultStartPhi;
        /// <summary>
        /// 起始角度
        /// </summary>
        public double StartPhi
        {
            get => _StartPhi;
            set => Set(ref _StartPhi, value);
        }
        private double _EndPhi = TplParamSet.DefaultEndPhi;
        /// <summary>
        /// 结束角度
        /// </summary>
        public double EndPhi
        {
            get => _EndPhi;
            set => Set(ref _EndPhi, value);
        }
        private double _MinScale =1;
        /// <summary>
        /// 最小缩放比例
        /// </summary>
        public double MinScale
        {
            get => _MinScale;
            set => Set(ref _MinScale, value);
        }
        private double _MaxScale =1;
        /// <summary>
        /// 最大缩放比例
        /// </summary>
        public double MaxScale
        {
            get => _MaxScale;
            set => Set(ref _MaxScale, value);
        }
        public Array CompTypes { get; set; } = Enum.GetValues(typeof(eCompType));
        private eCompType _CompType = eCompType.黑白对比局部不一致;
        /// <summary>
        /// 对比极性
        /// </summary>
        public eCompType CompType
        {
            get => _CompType;
            set => Set(ref _CompType, value);
        }
        public Array Optimizations { get; set; } = Enum.GetValues(typeof(eOptimization));
        private eOptimization _Optimization = eOptimization.正常;
        /// <summary>
        /// 精细程度
        /// </summary>
        public eOptimization Optimization
        {
            get => _Optimization;
            set => Set(ref _Optimization, value);
        }
        public Array DrawShapes { get; set; } = Enum.GetValues(typeof(eDrawShape));
        private eDrawShape _DrawShape = eDrawShape.圆形;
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

        private int _Threshold = TplParamSet.DefaultThreshold;
        /// <summary>
        /// 梯度阈值
        /// </summary>
        public int Threshold
        {
            get => _Threshold;
            set => Set(ref _Threshold, value);
        }
        
        private int minThreshold = TplParamSet.DefaultMinThreshold;
        public int MinThreshold
        {
            get => minThreshold;
            set => Set(ref minThreshold, value);
        }
        
        private int _MinLength = TplParamSet.DefaultMinLength;
        /// <summary>
        /// 最小长度
        /// </summary>
        public int MinLength
        {
            get => _MinLength;
            set => Set(ref _MinLength, value);
        }

        private double angleStep = 0;
        public double AngleStep
        {
            get => angleStep;
            set => Set(ref angleStep, value);
        }
        
        private double scaleStep = 0;

        public double ScaleStep
        {
            get => scaleStep;
            set => Set(ref scaleStep, value);
        }
        
        [NonSerialized]
        public HXLDCont contour_xld;
        [NonSerialized]
        public HObject OutImage;
        // 初始给 null（不是 new HObject()）：未初始化的 HObject 若被直接序列化会触发
        // HALCON #4056 object-ID is NULL，保存配方直接弹错。首次用到时由 PaintRegion 生成空区域。
        HObject finalRegion;

        /// <summary>
        /// 当前编辑模板自己的"建模板涂抹/干扰区"。
        /// 模板1 就是 finalRegion（老配方字段，行为逐元素不变）；模板2+ 用本窗口的临时区域，
        /// 打开窗口时从该模板自己的 JSON 还原、确认时写回它自己那份 ——
        /// 谁也不显示、不修改别人的掩膜（这正是"新增模板编辑时看到历史模板掩膜"的根因）。
        /// </summary>
        [NonSerialized]
        private HObject _paintRegion;

        private bool IsTemplateOne => matchingViewModel == null || matchingViewModel.CurrentTplId <= 1;

        public HObject PaintRegion
        {
            get
            {
                if (IsTemplateOne)
                {
                    if (finalRegion == null || !finalRegion.IsInitialized())
                    {
                        try { finalRegion?.Dispose(); } catch { }
                        finalRegion = new HObject();
                        finalRegion.GenEmptyObj();
                    }
                    return finalRegion;
                }
                if (_paintRegion == null || !_paintRegion.IsInitialized())
                {
                    _paintRegion = new HObject();
                    _paintRegion.GenEmptyObj();
                }
                return _paintRegion;
            }
            set
            {
                if (IsTemplateOne)
                {
                    finalRegion?.Dispose();
                    finalRegion = value;
                    return;
                }
                _paintRegion?.Dispose();
                _paintRegion = value;
            }
        }

        /// <summary>兜底：保存前把可能残留的未初始化图标对象清成 null，避免保存报 HALCON #4056。</summary>
        [OnSerializing]
        private void OnSerializingSanitize(StreamingContext context)
        {
            try
            {
                if (finalRegion != null && !finalRegion.IsInitialized()) finalRegion = null;
            }
            catch
            {
                finalRegion = null;
            }
        }

        /// <summary>
        /// 打开编辑窗口前调用（由 MatchingViewModel 负责）：模板1 清掉临时区、沿用 finalRegion；
        /// 模板2+ 从该模板自己的 JSON 还原涂抹区（没有就是空区域）。
        /// </summary>
        public void PreparePaintRegion()
        {
            _paintRegion?.Dispose();
            _paintRegion = null;
            if (IsTemplateOne) return;

            var p = CurrentParam();
            if (p != null && p.HasBuildMask)
                _paintRegion = TplParamSet.DecodeRegion(p.BuildMaskRows, p.BuildMaskColBegins, p.BuildMaskColEnds);
            if (_paintRegion == null)
            {
                _paintRegion = new HObject();
                _paintRegion.GenEmptyObj();
            }
        }

        /// <summary>
        /// 确认编辑时把涂抹区落回"当前模板自己"的参数。模板1 走 finalRegion 老通道，无需写回；
        /// 模板2+ 写成行程编码进它自己的 TplParamSet（空区域就把标记清掉）。
        /// </summary>
        public void CommitPaintRegion()
        {
            if (IsTemplateOne) return;
            var p = CurrentParam();
            if (p == null) return;

            HObject region = _paintRegion;
            bool valid = region != null && region.IsInitialized() && region.CountObj() > 0;
            if (valid && TplParamSet.TryEncodeRegion(region, out var rows, out var begins, out var ends))
            {
                p.HasBuildMask = true;
                p.BuildMaskRows = rows;
                p.BuildMaskColBegins = begins;
                p.BuildMaskColEnds = ends;
                return;
            }
            p.HasBuildMask = false;
            p.BuildMaskRows = new int[0];
            p.BuildMaskColBegins = new int[0];
            p.BuildMaskColEnds = new int[0];
        }

        /// <summary>建模板所用区域的中心（图像坐标）。匹配不到时用它把模型轮廓画回原位置。</summary>
        private double _modelRefRow;
        private double _modelRefCol;

        /// <summary>
        /// 当前模板"模型原点在图像里的位置"：模板1 用自身字段（老配方通道），模板2+ 用各自 JSON。
        /// 多模板共用一份旧字段时，学模板2 会把模板1 的原点顶掉 —— 兜底轮廓就画到别人的位置。
        /// </summary>
        private double RefRow
        {
            get
            {
                if (IsTemplateOne) return _modelRefRow;
                var p = CurrentParam();
                return p == null ? 0 : p.ModelRefRow;
            }
        }

        private double RefCol
        {
            get
            {
                if (IsTemplateOne) return _modelRefCol;
                var p = CurrentParam();
                return p == null ? 0 : p.ModelRefCol;
            }
        }

        /// <summary>该模板是否已有模型原点。老配方的模板1 可能一直是 0，这时不能拿它画轮廓。</summary>
        private bool HasModelRef => Math.Abs(RefRow) > 1e-9 || Math.Abs(RefCol) > 1e-9;

        /// <summary>学习后记录"当前模板"的模型原点（模板2+ 写各自 JSON，绝不污染模板1 的字段）。</summary>
        public void SetModelRef(double row, double col)
        {
            if (IsTemplateOne)
            {
                _modelRefRow = row;
                _modelRefCol = col;
                return;
            }
            var p = CurrentParam();
            if (p == null) return;
            p.ModelRefRow = row;
            p.ModelRefCol = col;
        }

        [NonSerialized]
        HObject brushRegion = new HObject();
        private eEditMode _EditMode = eEditMode.正常显示;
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
        /// 打开弹窗前把编辑模式复位成"正常显示"：ViewModel 跨次复用，上次若停在"绘制涂抹"，
        /// 下次打开单选框会直接显示在涂抹上（现场会误以为要重涂）。不走 setter，避免启动涂抹循环。
        /// </summary>
        public void ResetEditModeForOpen()
        {
            if (_EditMode == eEditMode.正常显示) return;
            _EditMode = eEditMode.正常显示;
            RaisePropertyChanged(nameof(EditMode));
        }

        private ObservableCollection<PointsParamModel> points = new ObservableCollection<PointsParamModel>();
        public ObservableCollection<PointsParamModel> Points
        {
            get
            {
                if (points == null)
                {
                    points = new ObservableCollection<PointsParamModel>();
                }
                return points;
            }
            set => Set(ref points, value);
        }

        PointsParamModel selectedPoint = null;
        public PointsParamModel SelectedPoint { get => selectedPoint; set => Set(ref selectedPoint, value); }


        Dictionary<string, ROI> rois = new Dictionary<string, ROI>();
        public Dictionary<string, ROI> RoiList { get => rois; set => Set(ref rois, value); }

        #endregion

        #region 步骤④：当前模板参数转发（模板1用自身字段，模板2+用 TplParamSet）

        /// <summary>当前模板的参数；模板1返回 null（表示用自身字段）。</summary>
        private Model.TplParamSet CurrentParam()
        {
            return matchingViewModel != null ? matchingViewModel.CurrentParamForEdit() : null;
        }

        /// <summary>切换模板后统一通知所有转发属性，界面重新取值。</summary>
        public void NotifyCurrentTemplateChanged()
        {
            foreach (var name in CurrentParamNames)
                RaisePropertyChanged(name);
            RaisePropertyChanged(nameof(Points));
        }

        private static readonly string[] CurrentParamNames =
        {
            "CurStartPhi", "CurEndPhi", "CurMinScale", "CurMaxScale", "CurCompType",
            "CurOptimization", "CurDrawShape", "CurDrawSize", "CurThreshold",
            "CurMinThreshold", "CurMinLength", "CurAngleStep", "CurScaleStep"
        };

        private double GetDouble(double own, string jsonName)
        {
            var p = CurrentParam();
            return p == null ? own : (double)p.GetType().GetField(jsonName).GetValue(p);
        }

        private void SetDouble(ref double own, double value, string jsonName, string propName)
        {
            var p = CurrentParam();
            if (p == null) { Set(ref own, value, null, propName); return; }
            var f = p.GetType().GetField(jsonName);
            double old = (double)f.GetValue(p);
            if (Math.Abs(old - value) < 1e-12) return;
            f.SetValue(p, value);
            RaisePropertyChanged(propName);
        }

        private int GetInt(int own, string jsonName)
        {
            var p = CurrentParam();
            if (p == null) return own;
            var f = p.GetType().GetField(jsonName);
            return (int)f.GetValue(p);
        }

        private void SetInt(ref int own, int value, string jsonName, string propName, Action action = null)
        {
            var p = CurrentParam();
            if (p == null) { Set(ref own, value, action, propName); return; }
            var f = p.GetType().GetField(jsonName);
            int old = (int)f.GetValue(p);
            if (old == value) return;
            f.SetValue(p, value);
            RaisePropertyChanged(propName);
            action?.Invoke();
        }

        private T GetEnum<T>(T own, string jsonName) where T : struct
        {
            var p = CurrentParam();
            if (p == null) return own;
            var f = p.GetType().GetField(jsonName);
            return (T)(object)(int)f.GetValue(p);
        }

        private void SetEnum<T>(ref T own, T value, string jsonName, string propName, Action action = null) where T : struct
        {
            var p = CurrentParam();
            if (p == null) { Set(ref own, value, action, propName); return; }
            var f = p.GetType().GetField(jsonName);
            int old = (int)f.GetValue(p);
            int now = Convert.ToInt32(value);
            if (old == now) return;
            f.SetValue(p, now);
            RaisePropertyChanged(propName);
            action?.Invoke();
        }

        public double CurStartPhi { get => GetDouble(_StartPhi, "StartPhi"); set => SetDouble(ref _StartPhi, value, "StartPhi", nameof(CurStartPhi)); }
        public double CurEndPhi { get => GetDouble(_EndPhi, "EndPhi"); set => SetDouble(ref _EndPhi, value, "EndPhi", nameof(CurEndPhi)); }
        public double CurMinScale { get => GetDouble(_MinScale, "MinScale"); set => SetDouble(ref _MinScale, value, "MinScale", nameof(CurMinScale)); }
        public double CurMaxScale { get => GetDouble(_MaxScale, "MaxScale"); set => SetDouble(ref _MaxScale, value, "MaxScale", nameof(CurMaxScale)); }
        public eCompType CurCompType { get => GetEnum(_CompType, "CompType"); set => SetEnum(ref _CompType, value, "CompType", nameof(CurCompType)); }
        public eOptimization CurOptimization { get => GetEnum(_Optimization, "Optimization"); set => SetEnum(ref _Optimization, value, "Optimization", nameof(CurOptimization)); }
        public eDrawShape CurDrawShape { get => GetEnum(_DrawShape, "DrawShape"); set => SetEnum(ref _DrawShape, value, "DrawShape", nameof(CurDrawShape), () => SetBurshRegion()); }
        public int CurDrawSize { get => GetInt(_DrawSize, "DrawSize"); set => SetInt(ref _DrawSize, value, "DrawSize", nameof(CurDrawSize), () => SetBurshRegion()); }
        public int CurThreshold { get => GetInt(_Threshold, "Threshold"); set => SetInt(ref _Threshold, value, "Threshold", nameof(CurThreshold)); }
        public int CurMinThreshold { get => GetInt(minThreshold, "MinThreshold"); set => SetInt(ref minThreshold, value, "MinThreshold", nameof(CurMinThreshold)); }
        public int CurMinLength { get => GetInt(_MinLength, "MinLength"); set => SetInt(ref _MinLength, value, "MinLength", nameof(CurMinLength)); }
        public double CurAngleStep { get => GetDouble(angleStep, "AngleStep"); set => SetDouble(ref angleStep, value, "AngleStep", nameof(CurAngleStep)); }
        public double CurScaleStep { get => GetDouble(scaleStep, "ScaleStep"); set => SetDouble(ref scaleStep, value, "ScaleStep", nameof(CurScaleStep)); }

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
                                view.mWindowH.hControl.MouseUp += HControl_MouseUp;
                                view.mWindowH.hControl.MouseMove += HControl_MouseMove;
                                view.mWindowH.hControl.MouseDown += HControl_MouseDown;
                                if (OutImage != null && OutImage.IsInitialized())
                                {
                                    FindModel();
                                }

                                if (Points.Count>=2)
                                {
                                    view.mWindowH.WindowH.genPoint(Points[1].ID.ToString(), Points[1].PointY, Points[1].PointX, ref rois);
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
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase((obj) =>
                {
                    matchingViewModel?.CommitTemplateAfterEdit();
                    view?.Close();
                }));
            }
        }
        [NonSerialized]
        private CommandBase _RelearnCommand;
        public CommandBase RelearnCommand
        {
            get
            {
                return _RelearnCommand ?? (_RelearnCommand = new CommandBase((obj) =>
                {
                    CreateModel();
                    FindModel();
                }));
            }
        }

        [NonSerialized]
        private CommandBase _ClearPaintCommand;
        public CommandBase ClearPaintCommand
        {
            get
            {
                return _ClearPaintCommand ?? (_ClearPaintCommand = new CommandBase((obj) =>
                {
                    var emptyPaint = new HRegion();
                    emptyPaint.GenEmptyObj();
                    PaintRegion = emptyPaint; // setter 负责释放旧的那份
                    // 用统一的重绘入口：空区域不再参与显示，模板轮廓照旧保留
                    RedrawTemplatePreview();
                }));
            }
        }

        [NonSerialized]
        private CommandBase _DataOperateCommand;
        public CommandBase DataOperateCommand
        {
            get
            {
                if (_DataOperateCommand == null)
                {
                    _DataOperateCommand = new CommandBase((obj) =>
                    {
                        switch (obj)
                        {
                            case "Add":
                                var newPoint = new PointsParamModel()
                                {
                                    ID = Points.Count,
                                };
                                Points.Add(newPoint);
                                HOperatorSet.GetImageSize(OutImage, out var width, out var height);
                                view.mWindowH.WindowH.genPoint(newPoint.ID.ToString(), height.I / 2, width.I / 2, ref rois);
                                break;
                            case "Delete":
                                if (SelectedPoint == null) return;
                                if (Points.Count == 0) return;
                                Points.Remove(SelectedPoint);
                                RoiList.Remove(SelectedPoint.ID.ToString());
                                
                                break;
                            case "DeleteAll":
                                Points.Clear();
                                break;
                            default:
                                break;
                        }
                    });
                }
                return _DataOperateCommand;
            }
        }

        #endregion

        #region Method
        private void SetBurshRegion()
        {
            HObject ho_temp_brush;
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
        /// <summary>
        /// 绘制或者擦除涂抹
        /// </summary>
        /// <param name="editMode"></param>
        private void DrawOrWipe(eEditMode editMode)
        {
            if (view == null) return;
            int paintGeneration = WpfFocusHelper.BeginPaintLoop();
            view.mWindowH.DrawModel = true;
            // get_mposition 不要求窗口有键盘焦点；把焦点留在 Halcon 子窗口会导致
            // 切换「绘制涂抹/擦除涂抹」后本窗口输入框无法输入数字。
            WpfFocusHelper.ReturnToWindow(view);
            HTuple hv_Column = null;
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
                        //检查当前模板的涂抹区域是否有效
                        var paintForWipe = PaintRegion;
                        if (paintForWipe == null || !paintForWipe.IsInitialized() || paintForWipe.CountObj() < 1)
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
                var paintBeforeLoop = PaintRegion;
                if (paintBeforeLoop != null && paintBeforeLoop.IsInitialized()
                    && paintBeforeLoop.CountObj() > 0)
                {
                    view.mWindowH.DispObj(paintBeforeLoop, color);
                }
                #region "循环,等待涂抹"

                //鼠标状态
                HTuple hvButton = 0;
                // 4为鼠标右键
                while (hvButton != 4)
                {
                    //一直在循环,需要让halcon控件也响应事件,不然到时候跳出循环,之前的事件会一起爆发触发,
                    WpfFocusHelper.DoEvents();
                    // 用户中途切到「正常显示 / 擦除涂抹」或窗口已关闭时立即退出。
                    // 这个 while 只认鼠标右键，鼠标一离开图像窗口就再也拿不到退出信号，
                    // 空转时界面只能靠 DoEvents 勉强响应，键盘输入会被彻底卡死。
                    if (EditMode != editMode || view == null || !WpfFocusHelper.IsCurrentPaintLoop(paintGeneration)) break;
                    HTuple hvRow = -1;
                    hv_Column = -1;
                    //获取鼠标坐标
                    try
                    {
                        HOperatorSet.GetMposition(view.mWindowH.hv_window, out hvRow, out hv_Column, out hvButton);
                    }
                    catch (HalconException ex)
                    {
                        hvButton = 0;
                    }
                    HOperatorSet.SetSystem("flush_graphic", "false");
                    HOperatorSet.DispObj(ho_Image, view.mWindowH.hv_window);
                    view.mWindowH.DispObj(contour_xld, "green");

                    var paintInLoop = PaintRegion;
                    if (paintInLoop != null && paintInLoop.IsInitialized() && paintInLoop.CountObj() > 0)
                    {
                        view.mWindowH.DispObj(paintInLoop, color);
                    }
                    //check if mouse cursor is over window
                    if (hvRow >= 0 && hv_Column >= 0)
                    {
                        //放射变换
                        HOperatorSet.VectorAngleToRigid(rowBrush, columnBrush, 0, hvRow, hv_Column, 0, out homMat2D);
                        brush_region_affine.Dispose();
                        HOperatorSet.AffineTransRegion(brushRegion, out brush_region_affine, homMat2D, "nearest_neighbor");
                        HOperatorSet.DispObj(brush_region_affine, view.mWindowH.hv_window);
                        HOperatorSet.SetSystem("flush_graphic", "true");
                        ShowTool.SetFont(view.mWindowH.hv_window, 20, "true", "false");
                        ShowTool.SetMsg(view.mWindowH.hv_window, "按下鼠标左键涂抹,右键结束!", "window", 20, 20, "green", "false");
                        //1为鼠标左键
                        if (hvButton == 1)
                        {

                            //画出笔刷
                            switch (editMode)
                            {
                                case eEditMode.绘制涂抹:
                                    {
                                        var paintUnion = PaintRegion;
                                        if (paintUnion != null && paintUnion.IsInitialized() && paintUnion.CountObj() > 0)
                                        {
                                            HOperatorSet.Union2(paintUnion, brush_region_affine, out var unionRegion);
                                            PaintRegion = unionRegion; // setter 释放旧区域
                                        }
                                        else
                                        {
                                            PaintRegion = new HObject(brush_region_affine);
                                        }

                                    }
                                    break;
                                case eEditMode.擦除涂抹:
                                    {
                                        HOperatorSet.Difference(PaintRegion, brush_region_affine, out var diffRegion);
                                        PaintRegion = diffRegion; // setter 释放旧区域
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
                    var paintAfterLoop = PaintRegion;
                    if (paintAfterLoop != null && paintAfterLoop.IsInitialized() && paintAfterLoop.CountObj() > 0)
                        view.mWindowH.DispObj(paintAfterLoop, "blue");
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
                if (!image.IsInitialized())
                {
                    Logger.AddLog($"{matchingViewModel.ModuleParam.ModuleName}无图像！", eMsgType.Warn);
                    return;
                }
                int mathNum = int.Parse(matchingViewModel.GetLinkValue(matchingViewModel.MathNum).ToString());
                // 角度范围允许写成 180/-180（跨 360°，等价于 -180/180），送 HALCON 前归一化成 [小, 大]
                double createStar = CurStartPhi;
                double createEnd = CurEndPhi;
                TplParamSet.NormalizeAngleRange(ref createStar, ref createEnd);
                var createModelParams = new CreateModelParams
                {
                    NumLevels = matchingViewModel.CurLevels,
                    StarPhi = createStar,
                    EndPhi = createEnd,
                    MinScale = Math.Round(CurMinScale, 2),
                    MaxScale = Math.Round(CurMaxScale, 2),
                    Polar = CurCompType,
                    Optimization = CurOptimization,
                    AngleStep = CurAngleStep,
                    ScaleStep = CurScaleStep,
                    ThresholdHigh = CurThreshold,
                    ThresholdLow = CurMinThreshold == 0 ? 1 : CurMinThreshold
                };
                // 模板区域：涂抹 = 干扰区，创建模板时把它排除掉（现场既定用法）。
                // 不能用 difference(image, region) 再套 HRegion：
                // 该调用的输出类型随输入变化（涂抹非空时输出 image），
                // new HRegion(image) 必抛 "Iconic object type mismatch (expected region, got image)"。
                // 改为在 region 域上求差：GetDomain(image) - 涂抹区域 → 输出恒为 region，
                // 再 reduce_domain 归约图像域，等价于"在扣除干扰区后的图像上提特征"。
                var paintForCreate = PaintRegion;
                if (paintForCreate != null && paintForCreate.IsInitialized())
                {
                    int paintCount = 0;
                    try { paintCount = paintForCreate.CountObj(); } catch { paintCount = 0; }
                    string paintClass = "";
                    if (paintCount > 0)
                    {
                        // GetObjClass 对空对象会抛 HTupleAccessException，必须 CountObj 先行判过再取
                        try { paintClass = paintForCreate.GetObjClass(); } catch { paintClass = ""; }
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
                            HOperatorSet.Difference(domainObj, paintForCreate, out keepObj);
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
                // 先自己提一次边缘：建模板用它，同时用它的外接框中心当"模型原点在图像里的位置"。
                // 原因：形状模板的轮廓坐标是"图像坐标 - XLD 外接框中心"，get_shape_model_origin 对
                // _xld 建的模型恒返回 (0,0)，所以只有 XLD 自己的外接框中心才是那个原点。
                // 以前这里用的是模板 ROI 的外接框中心，只要 ROI 里有大片没有边缘的区域，
                // 两者就能差出十几个像素 —— 兜底画出来的轮廓自然和实物错开。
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
                        // 学到哪个模板就记到哪个模板名下：模板2+ 写 JSON，不能覆盖模板1 的原点
                        SetModelRef((er1.TupleMin().D + er2.TupleMax().D) / 2.0,
                            (ec1.TupleMin().D + ec2.TupleMax().D) / 2.0);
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

                //这里剪切图片（属性不能作 ref，先用临时句柄接收，再写回 WorkModel）
                HHandle workModel = matchingViewModel.WorkModel;
                if (buildEdges != null && matchingViewModel.CurModelType == eModelType.形状模板)
                {
                    Find.CreateModelFromXld(buildEdges, createModelParams, ref workModel);
                    buildEdges.Dispose(); // 轮廓已用于建模，释放提边中间结果
                }
                else
                {
                    Find.CreateModel(matchingViewModel.CurModelType, image, createModelParams, ref workModel);
                }
                matchingViewModel.WorkModel = workModel;

                // Find.CreateModel 内部自己 try/catch，失败时只弹提示、不向上抛，
                // 所以"走到这里"不等于"建模板成功"。这里必须回头验一下模型是否真的可用，
                // 否则后面会拿一个无效/旧的句柄去匹配，界面看起来就是"重新学习不生效"。
                if (!IsModelUsable())
                {
                    Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                        + "：创建模板失败，模板句柄不可用（请检查涂抹区域与边缘阈值）", eMsgType.Error);
                    return;
                }

                Logger.AddLog(matchingViewModel.ModuleParam.ModuleName + ":创建模板成功！");

            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
            }
        }
        /// <summary>
        /// 检查当前模型句柄是否真的可用（能取到轮廓）。
        /// Find.CreateModel 内部吞异常，只靠"函数返回"判断不了建模板是否成功。
        /// </summary>
        private bool IsModelUsable()
        {
            if (matchingViewModel == null || matchingViewModel.WorkModel == null) return false;
            try
            {
                if (!matchingViewModel.WorkModel.IsInitialized()) return false;
                if (matchingViewModel.ModelType == eModelType.形状模板)
                {
                    // 取不到轮廓 = 模型没建起来（句柄存在但内容无效）
                    var c = ((HShapeModel)matchingViewModel.WorkModel).GetShapeModelContours(1);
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

        /// <summary>
        /// 重绘图像 + 涂抹区域 + 模板轮廓。不依赖匹配是否成功，
        /// 用于"模板已更新但没匹配到"时也要让界面有变化，否则现场看着像没反应。
        /// </summary>
        private void RedrawTemplatePreview()
        {
            if (view == null || view.mWindowH == null) return;
            try { view.mWindowH.HobjectToHimage(OutImage); }
            catch (Exception) { }

            var paintForDraw = PaintRegion;
            if (paintForDraw != null && paintForDraw.IsInitialized())
            {
                try
                {
                    // 空对象（清除涂抹后）CountObj()==0，不能拿去显示
                    if (paintForDraw.CountObj() > 0) view.mWindowH.DispObj(paintForDraw, "blue");
                }
                catch (Exception) { }
            }
            if (contour_xld != null && contour_xld.IsInitialized())
            {
                try { view.mWindowH.DispObj(contour_xld, "green"); } catch (Exception) { }
            }
        }

        /// <summary>
        /// 按"模型原点在图像里的位置 + 角度 + 缩放"生成模板轮廓。
        /// 形状模板的轮廓是相对坐标（原点 = 建模板时边缘的外接框中心），所以必须平移；
        /// 缩放也必须带上：最小/最大比例不是 1 时匹配可能以 0.9 或 1.1 命中，
        /// 只做平移+旋转会让轮廓和实物差一圈（模板越小越明显）。
        /// </summary>
        private HXLDCont BuildContourAt(double row, double col, double phi, double scale)
        {
            // 灰度模板（NCC）没有 shape model 轮廓，别去强转
            if (matchingViewModel.ModelType != eModelType.形状模板) return null;
            HOperatorSet.VectorAngleToRigid(0, 0, 0, row, col, phi, out HTuple mat);
            if (scale > 0.05 && scale < 20 && Math.Abs(scale - 1.0) > 1e-6)
            {
                // 必须用 ScaleLocal：它把缩放放在平移之前（轮廓先缩放、再摆到匹配位置）。
                // 用 HomMat2dScale 是"整体后缩放"，会把匹配位置一起缩掉（(100,200)→(90,180)），
                // 轮廓就会反而离开实物。
                HOperatorSet.HomMat2dScaleLocal(mat, scale, scale, out mat);
            }
            return ((HShapeModel)matchingViewModel.WorkModel).GetShapeModelContours(1)
                .AffineTransContourXld(new HHomMat2D(mat));
        }

        public void FindModel()
        {
            var mathNum = Convert.ToInt32(matchingViewModel.MathNum.Value);
            var image = new HImage(OutImage);

            if (!IsModelUsable())
            {
                RedrawTemplatePreview();
                Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                    + "：模板不可用，无法在当前图像中匹配（请重新创建模板）", eMsgType.Warn);
                return;
            }
            
            // 角度范围允许写成 180/-180（跨 360°，等价于 -180/180），送 HALCON 前归一化成 [小, 大]
            double findStar = CurStartPhi;
            double findEnd = CurEndPhi;
            TplParamSet.NormalizeAngleRange(ref findStar, ref findEnd);

            var param = new FindModelParams()
            {
                GreedDegree = matchingViewModel.CurGreedDeg,
                MaxOverlap = matchingViewModel.CurMaxOverlap,
                MinScore = matchingViewModel.CurMinScore,
                StarPhi  = findStar,
                OverPhi = findEnd,
                MaxScale = CurMaxScale,
                MinScale = CurMinScale,
                NumberMatch = mathNum,
                NumLevels = matchingViewModel.CurLevels
            };
            
            
            int found = Find.FindModel(matchingViewModel.ModelType, image, matchingViewModel.WorkModel, param,
                    out matchingViewModel.MathCoord);
            if (found <= 0)
            {
                // 没匹配到：这里必须给反馈。原先直接 return，
                // 界面既不重绘也不更新轮廓，现场看到的就是"重新学习不生效、轮廓不显示"。
                double bestScore = -1;
                try
                {
                    // 把最小分数放到 0 再匹配一次，仅用于拿到"最像"的位置和真实得分，
                    // 目的是能把模板轮廓画出来，并在日志里说清差多少分。
                    var lowParam = new FindModelParams
                    {
                        GreedDegree = param.GreedDegree,
                        MaxOverlap = param.MaxOverlap,
                        MinScore = 0,
                        StarPhi = param.StarPhi,
                        OverPhi = param.OverPhi,
                        MaxScale = param.MaxScale,
                        MinScale = param.MinScale,
                        NumberMatch = 1,
                        NumLevels = param.NumLevels
                    };
                    if (Find.FindModel(matchingViewModel.ModelType, image,
                            matchingViewModel.WorkModel, lowParam, out var best) > 0)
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
                        // 建模板的边缘外接框中心 = 模型原点在图像里的真实位置。
                        // 老配方没有这个值（恒 0）时宁可不画，也不要把轮廓画到左上角去糊现场。
                        contour_xld = HasModelRef ? BuildContourAt(RefRow, RefCol, 0, 1.0) : null;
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
                        ? $"（最高得分 {bestScore:F3}，最小分数 {param.MinScore:F3}，可调低最小分数后重试）"
                        : "（整幅图都找不到该模板，请检查涂抹区域 / 边缘阈值）")
                    , eMsgType.Warn);
                return;
            }
            // 编辑窗口里显示的就是建模板用的那张图，匹配位置理应紧贴建模板位置 _modelRef。
            // 差太远说明匹配飘了（分数不够 / 金字塔层数对这张小图太高），这时按匹配位置画，
            // 现场看到的就是"轮廓和实物不重叠"，所以退回建模板位置画，并在日志里说清差了多少。
            double offRow = matchingViewModel.MathCoord.Y - RefRow;
            double offCol = matchingViewModel.MathCoord.X - RefCol;
            double offDist = Math.Sqrt(offRow * offRow + offCol * offCol);
            double imgSpan = 0;
            try
            {
                HOperatorSet.GetImageSize(OutImage, out HTuple iw, out HTuple ih);
                imgSpan = Math.Min(iw.D, ih.D);
            }
            catch (Exception) { }

            if (!HasModelRef || imgSpan <= 0 || offDist <= Math.Max(8.0, imgSpan * 0.15))
            {
                // 匹配位置可信 → 按匹配位置画（带缩放）
                contour_xld = BuildContourAt(matchingViewModel.MathCoord.Y, matchingViewModel.MathCoord.X,
                    matchingViewModel.MathCoord.Phi, matchingViewModel.MathCoord.ScaleOrOne);
            }
            else
            {
                // 匹配飘了 → 按该模板建模板的真实位置画，保证轮廓始终贴在实物上
                contour_xld = BuildContourAt(RefRow, RefCol, 0, 1.0);
                Logger.AddLog(matchingViewModel.ModuleParam.ModuleName
                    + "：匹配位置偏离模板原始位置 " + offDist.ToString("F1") + " 像素"
                    + "（得分 " + matchingViewModel.MathCoord.Score.ToString("F3")
                    + "），轮廓已按模板原始位置显示；若运行匹配也在偏，请调低最小分数或减少金字塔层级",
                    eMsgType.Warn);
            }
            view.mWindowH.HobjectToHimage(OutImage);
            var paintForRedraw = PaintRegion;
            if (paintForRedraw != null && paintForRedraw.IsInitialized())
            {
                try
                {
                    if (paintForRedraw.CountObj() > 0) view.mWindowH.DispObj(paintForRedraw, "blue");
                }
                catch (Exception) { }
            }
            if (Points.Count > 0)
            {
                var point=Points[1];
                Points.Clear();
                Points.Add(new PointsParamModel
                {
                    ID = 0,
                    PointX = matchingViewModel.MathCoord.X,
                    PointY = matchingViewModel.MathCoord.Y
                });
                Points.Add(point);
            }
            else
            {
                Points.Add(new PointsParamModel
                {
                    ID = 0,
                    PointX = matchingViewModel.MathCoord.X,
                    PointY = matchingViewModel.MathCoord.Y
                });
                Points.Add(new PointsParamModel
                {
                    ID = 1,
                    PointX = matchingViewModel.MathCoord.X,
                    PointY = matchingViewModel.MathCoord.Y
                });           
            }
            view.mWindowH.WindowH.genPoint(Points[1].ID.ToString(), Points[1].PointY, Points[1].PointX, ref rois);
            Gen.GenCross(out var cross,Points[0].PointY,Points[0].PointX,10,0.785398);
            view.mWindowH.DispObj(cross,"green");

            if (contour_xld != null && contour_xld.IsInitialized())
            {
                view.mWindowH.DispObj(contour_xld, "green");
            }

        }



        ROIPoint roiPoint = new ROIPoint();
        private void HControl_MouseUp(object sender, MouseEventArgs e)
        {
            try
            {
                IsMouseDown = false;
                if (view == null) return;

                ROI roi = view.mWindowH.WindowH.smallestActiveROI(out string info, out string index);

                if (index.Length > 0)
                {
                    roiPoint = roi as ROIPoint;
                    if (roiPoint == null) return;
                    if (Points.Count < Convert.ToInt32(index) + 1)
                    {
                        Points.Add(new PointsParamModel() { ID = Index, PointX = Math.Round(roiPoint.midC, 3), PointY = Math.Round(roiPoint.midR, 3) });
                    }
                    else
                    {
                        Points[Index].PointY = Math.Round(roiPoint.midR, 3);
                        Points[Index].PointX = Math.Round(roiPoint.midC, 3);
                    }
                }
            }
            catch (Exception ex)
            {
                // ignored
            }
        }
        /// <summary>
        /// 记录鼠标是否按下
        /// </summary>
        bool IsMouseDown = false;
        /// <summary>
        /// 记录选择点的编号
        /// </summary>
        int Index = 0;
        private void HControl_MouseDown(object sender, MouseEventArgs e)
        {
            if (view == null) return;
            ROI roi = view.mWindowH.WindowH.smallestActiveROI(out string info, out string IndexS);
            if (IndexS.Length <= 0) return;
            roiPoint = roi as ROIPoint;
            IsMouseDown = true;
            Index = Convert.ToInt32(IndexS);
        }

        private void HControl_MouseMove(object sender, MouseEventArgs e)
        {
            if (!IsMouseDown) return;
            if (view == null) return;

            ROI roi = view.mWindowH.WindowH.smallestActiveROI(out string info, out string index);

            if (index.Length <= 0) return;
            roiPoint = roi as ROIPoint;
            if (roiPoint == null) return;
            if (Points.Count < Convert.ToInt32(index) + 1)
            {
                Points.Add(new PointsParamModel() { ID = Index, PointX = Math.Round(roiPoint.midC, 3), PointY = Math.Round(roiPoint.midR, 3) });
            }
            else
            {
                Points[Index].PointY = Math.Round(roiPoint.midR, 3);
                Points[Index].PointX = Math.Round(roiPoint.midC, 3);
            }

            //       Gen.GenCross(out HObject _Cross, ColList, RowList, LengthLinkValue, 0);
            for (var i = 0; i < RoiList.Count; i++)
            {
                var hvWindowHandle = view.mWindowH.hControl.HalconWindow;

                ShowTool.SetFont(hvWindowHandle, 20, "false", "false");
                ShowTool.SetMsg(hvWindowHandle, i.ToString(), "image", Points[i].PointY, Points[i].PointY, "red", "false");
            }
        }
    }


    #endregion

}
