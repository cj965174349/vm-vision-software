using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Windows.Forms;
using System.Windows.Input;
using EventMgrLib;
using HalconDotNet;
using Plugin.Matching.Model;
using Plugin.ScanEdge.Model;
using Plugin.ScanEdge.Views;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Halcon.Model;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Helper.UI;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.ViewModels;

namespace Plugin.ScanEdge.ViewModels
{
    [Category("检测识别")]
    [DisplayName("边缘扫描")]
    [ModuleImageName("ScanEdge")]
    [Serializable]
    public partial class ScanEdgeViewModel : ModuleBase
    {
        public override void SetDefaultLink()
        {
            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
            var moduls = VarLinkViewModel.Ins.Modules.LastOrDefault();
            if (moduls == null || moduls.VarModels.Count == 0)
            {
                return;
            }

            InputImageLinkText = $"&{moduls.DisplayName}.{moduls.VarModels[0].Name}";

            GetDispImage(InputImageLinkText);
        }

        private string _inputImageLinkText;


        Dictionary<string, ROI> _roiList = new Dictionary<string, ROI>();

        /// <summary> 区域列表 </summary>
        public Dictionary<string, ROI> RoiList
        {
            get => _roiList ?? (_roiList = new Dictionary<string, ROI>());
            set => _roiList = value;
        }

        /// <summary>
        /// 输入图像链接文本
        /// </summary>
        public string InputImageLinkText
        {
            get => _inputImageLinkText;
            set
            {
                _inputImageLinkText = value;
                RaisePropertyChanged();
                GetDispImage(InputImageLinkText);
            }
        }

        private eDrawShape _targetRoiType = eDrawShape.原图;

        /// <summary>
        /// 搜索区域源
        /// </summary>
        public eDrawShape TargetRoiType
        {
            get => _targetRoiType;
            set => Set(ref _targetRoiType, value, ShowRoi);
        }


        private eDrawShape _targetSearchType = eDrawShape.矩形;

        /// <summary>
        /// 搜索区域源
        /// </summary>
        public eDrawShape TargetSearchType
        {
            get => _targetSearchType;
            set => Set(ref _targetSearchType, value, ShowRoi);
        }

        private int _threshold = 100;
        private bool _isAutoThreshold = true;

        private bool _isDark = false;
        
        ObservableCollection<SortModel> sortModels = new ObservableCollection<SortModel>()
        {
            new SortModel() { Property = "X", SortMode = "DESC" },
            new SortModel() { Property = "Y", SortMode = "DESC" }
        };


        public ObservableCollection<SortModel> SortModels
        {
            get =>
                sortModels ?? (sortModels = new ObservableCollection<SortModel>()
                {
                    new SortModel() { Property = "X", SortMode = "DESC" },
                    new SortModel() { Property = "Y", SortMode = "DESC" }
                });
            set => Set(ref sortModels, value);
        }
        
        
        public List<string> SortProperties =>new List<string>() { "X", "Y" };

        public List<string> SortModes => new List<string>() { "ASC", "DESC" };

        /// <summary>
        /// 阈值
        /// </summary>
        public int Threshold
        {
            get => _threshold;
            set => Set(ref _threshold, value, drawThreshold);
        }


        void drawThreshold()
        {
            RoiList.TryGetValue(RoiName, out var roi);
            HObject hoImageReduced = null;
            if (roi == null)
            {
                hoImageReduced = DispImage;
            }
            else
            {
                HOperatorSet.ReduceDomain(DispImage, roi.GetRegion(), out hoImageReduced);
            }


            var minThreshold = _isDark ? 0 : Threshold;
            var maxThreshold = _isDark ? Threshold : 255;

            HOperatorSet.Threshold(hoImageReduced, out var hoRegions, minThreshold, maxThreshold);


            ShowHRoi(new HRoi(ModuleParam.ModuleEncode, ModuleParam.ModuleName, "", HRoiType.检测结果, "green", hoRegions,
                true));
            ShowHRoi();
        }

        public bool IsDark
        {
            get => _isDark;
            set => Set(ref _isDark, value);
        }


        /// <summary>
        /// 是否使用自动阈值
        /// </summary>
        public bool IsAutoThreshold
        {
            get => _isAutoThreshold;
            set => Set(ref _isAutoThreshold, value);
        }

        /// <summary>
        ///  边缘滤波器
        /// </summary>
        private string _filter = "canny";

        /// <summary>
        ///  边缘滤波器
        /// </summary>
        public string Filter
        {
            get => string.IsNullOrEmpty(_filter) ? (_filter = "canny") : _filter;
            set
            {
                if (value == _filter) return;
                _filter = value;
                RaisePropertyChanged();
            }
        }

        public string[] FilterList { get; set; } = { "canny", "sobel" };

        [NonSerialized] private ObservableCollection<string> _conditionTypes = new ObservableCollection<string>
        {
            "area",
            "circularity",
            "anisometry",
            "rectangularity",
        };

        public ObservableCollection<string> ConditionTypes
        {
            get => _conditionTypes ?? (_conditionTypes =
                new ObservableCollection<string>
                {
                    "area",
                    "circularity",
                    "anisometry",
                    "rectangularity",
                });
            set => Set(ref _conditionTypes, value);
        }

        private ObservableCollection<ValueLimit> _valueLimits = new ObservableCollection<ValueLimit>()
        {
            new ValueLimit()
            {
                Name = "area",
                Min = 0,
                Max = 100
            }
        };

        public ObservableCollection<ValueLimit> ValueLimits
        {
            get => _valueLimits ?? (_valueLimits = new ObservableCollection<ValueLimit>()
            {
                new ValueLimit()
                {
                    Name = "area",
                    Min = 0,
                    Max = 100
                }
            });
            set => Set(ref _valueLimits, value);
        }

        private ValueLimit _selectedCondition;

        public ValueLimit SelectedCondition
        {
            get => _selectedCondition;
            set => Set(ref _selectedCondition, value);
        }

        [NonSerialized] private ObservableCollection<BlobResult> mathList = new ObservableCollection<BlobResult>();

        public ObservableCollection<BlobResult> MathList
        {
           get=>  mathList ?? (mathList = new ObservableCollection<BlobResult>());
           set => Set(ref mathList, value);
        }


        private double _alpha = 1;

        public double Alpha
        {
            get => _alpha == 0 ? 1 : _alpha;
            set => Set(ref _alpha, value);
        }

        private double _edgeLow = 20;

        public double EdgeLow
        {
            get => _edgeLow == 0 ? 20 : _edgeLow;
            set => Set(ref _edgeLow, value);
        }

        private double _edgeHigh = 40;

        public double EdgeHigh
        {
            get => _edgeHigh == 0 ? 40 : _edgeHigh;
            set => Set(ref _edgeHigh, value);
        }


        public override bool ExeModule()
        {
           
            
            // Local control variables 
            Stopwatch.Restart();
            ClearRoiAndText();
            GetDispImage(InputImageLinkText);

            HOperatorSet.CopyObj(finalRegion, out HObject freshRegion, 1, 1);
            if (DispImage == null || !DispImage.IsInitialized())
            {
                return false;
            }

            //**分割区域
            //选取圆所在区域，缩小图像处理范围
            RoiList.TryGetValue(RoiName, out var roi);
            HObject hoImageReduced;
            if (roi != null)
            {
                var region = roi.GetRegion();
                ShowHRoi(region, HRoiType.搜索范围);
                HOperatorSet.ReduceDomain(DispImage, region, out hoImageReduced);
            }
            else
            {
                hoImageReduced = DispImage;
            }

            if (finalRegion != null && finalRegion.IsInitialized())
            {
                HOperatorSet.Difference(hoImageReduced, finalRegion, out var hoImageReducedRegion);
                HOperatorSet.ReduceDomain(hoImageReduced, hoImageReducedRegion, out hoImageReduced);
            }
            if (TargetSearchType == eDrawShape.圆形)
            {
                //*阈值分割
                HObject hoRegions;
                if (IsAutoThreshold)
                {
                    var lightDark = _isDark ? "dark" : "light";
                    HOperatorSet.BinaryThreshold(hoImageReduced, out hoRegions, "max_separability", lightDark,
                        out var threshold);
                    Threshold = (int)threshold;
                }
                else
                {
                    var minThreshold = _isDark ? 0 : Threshold;
                    var maxThreshold = _isDark ? Threshold : 255;
                    HOperatorSet.Threshold(hoImageReduced, out hoRegions, minThreshold, maxThreshold);
                }

                HOperatorSet.Connection(hoRegions, out var ho_ConnectedRegions);
                HOperatorSet.ShapeTrans(ho_ConnectedRegions, out var ho_RegionTrans, "convex");
                // 根据条件列表筛选区域
                ShowHRoi(ho_RegionTrans, HRoiType.检测结果, true, "green");
                // //内部孔洞填充
                // 根据条件列表筛选区域
                HOperatorSet.SelectShape(ho_RegionTrans, out var ho_SelectedRegions,
                        ValueLimits.Select(o => o.Name).ToArray(), "and",
                        ValueLimits.Select(o => o.Min).ToArray(),
                        ValueLimits.Select(o => o.Max).ToArray())
                    ;
                var list = new List<BlobResult>();
                for (int i = 1; i <= ho_SelectedRegions.CountObj(); i++)
                {
                    HOperatorSet.SelectObj(ho_SelectedRegions, out var hoObjectSelected, i);
                    HOperatorSet.SmallestCircle(hoObjectSelected, out var hv_Row, out var hv_Column, out var hv_Radius);
                    HOperatorSet.GenCircleContourXld(out var ho_circle, hv_Row, hv_Column, hv_Radius, 0,
                        (new HTuple(360)).TupleRad(), "positive", 1.0);
                    ShowHRoi(ho_circle, HRoiType.检测结果, true, "magenta");
                    HOperatorSet.RegionFeatures(hoObjectSelected, "area", out HTuple area);
                    HOperatorSet.RegionFeatures(hoObjectSelected, "circularity", out HTuple circularity);
                    HOperatorSet.RegionFeatures(hoObjectSelected, "anisometry", out HTuple anisometry);
                    HOperatorSet.RegionFeatures(hoObjectSelected, "rectangularity", out HTuple rectangularity);
                    // 将特征添加到blobResult对象中
                    var blobResult = new BlobResult()
                    {
                        Area = area.D,
                        Y = hv_Row.D,
                        X = hv_Column.D,
                        Circularity = circularity.D,
                        Anisometry = anisometry.D,
                        Rectangularity = rectangularity.D
                    };
                    list.Add(blobResult);
                }
                MathList= new BindableCollection<BlobResult>(  SortHelper.SortByPriorities(list, SortModels).ToList());
                ShowPinIndex();
                ShowHRoi();
                // WindowH.WindowH.DispHobject(hoRegions, "green", true);

                // HOperatorSet.Threshold(hoImageReduced, out var hoRegions, 0, 125);
                //取Region边界
                // HOperatorSet.Boundary(hoRegions, out var hoRegionBorder, "inner");
                // //膨胀
                // HOperatorSet.DilationCircle(hoRegionBorder, out var hoRegionDilation, 3);
                // // 裁剪图像
                // HOperatorSet.ReduceDomain(hoImageReduced, hoRegionDilation, out hoImageReduced);
                // //边缘检
                //
                // //在弧形区域进行边缘检测
                // HOperatorSet.EdgesSubPix(hoImageReduced, out var hoEdges, Filter, Alpha, EdgeLow, EdgeHigh);
                // //分割边缘：线和圆
                // //对检测的边缘进行分割，识别线或者圆'lines_circles'，
                // HOperatorSet.SegmentContoursXld(hoEdges, out var hoContoursSplit, "lines_circles",
                //     5, 5, 2);
                // //统计识别出圆或线的数量
                // HOperatorSet.CountObj(hoContoursSplit, out var hvNumber);
                // //储存拟合圆的圆心坐标和半径
                // for (var i = 1; i <= hvNumber; i++)
                // {
                //     //选择轮廓并根据特性确定是否拟合圆：* Attrib = -1 线段 0 椭圆 1圆
                //     HOperatorSet.SelectObj(hoContoursSplit, out var hoObjectSelected, i);
                //     HOperatorSet.GetContourGlobalAttribXld(hoObjectSelected, "cont_approx", out var hvAttrib);
                //     if (hvAttrib > 0)
                //     {
                //         //逼近结果生成一个圆轮廓
                //         HOperatorSet.FitCircleContourXld(hoObjectSelected, "ahuber", -1, 2, 0, 3,
                //             2, row: out var hvRow, out var hvColumn, radius: out var hvRadius, out _, out var hvEndPhi,
                //             out var hvPointOrder);
                //         //这里会生成大量的拟合圆，通过添加条件，选取自己需要的圆，这里W
                //         //条件为半径，（可以自己注释条件，查看所有拟合圆结果 ）
                //         // if ((int)((new HTuple(hvRadius.TupleLess(73))).TupleAnd(new HTuple(hvRadius.TupleGreater(
                //         //         70)))) == 0) continue;
                //         //生成轮廓
                //         HOperatorSet.GenCircleContourXld(out var hoContCircle, hvRow, hvColumn,
                //             hvRadius, 0, (new HTuple(360)).TupleRad(), "positive", 1.0);
                //         ShowHRoi(hoContCircle);
                //     }
                // }
            }
            else
            {
                HObject hoRegions;
                if (IsAutoThreshold)
                {
                    var lightDark = _isDark ? "dark" : "light";
                    HOperatorSet.BinaryThreshold(hoImageReduced, out hoRegions, "max_separability", lightDark,
                        out var threshold);
                    Threshold = (int)threshold;
                }
                else
                {
                    var minThreshold = _isDark ? 0 : Threshold;
                    var maxThreshold = _isDark ? Threshold : 255;
                    HOperatorSet.Threshold(hoImageReduced, out hoRegions, minThreshold, maxThreshold);
                }
                // HOperatorSet.FillUp(hoRegions, out var ho_RegionFillUp);


                HOperatorSet.Connection(hoRegions, out var ho_ConnectedRegions);
                // //内部孔洞填充
                HOperatorSet.ShapeTrans(ho_ConnectedRegions, out var ho_RegionTrans, "convex");
                // 根据条件列表筛选区域
                ShowHRoi(ho_RegionTrans, HRoiType.检测结果, true, "green");
                HOperatorSet.SelectShape(ho_RegionTrans, out var ho_SelectedRegions,
                    ValueLimits.Select(o => o.Name).ToArray(), "and",
                    ValueLimits.Select(o => o.Min).ToArray(),
                    ValueLimits.Select(o => o.Max).ToArray());
                var list = new List<BlobResult>();
                for (var i = 1; i <= ho_SelectedRegions.CountObj(); i++)
                {
                    HOperatorSet.SelectObj(ho_SelectedRegions, out var hoObjectSelected, i);
                    HOperatorSet.SmallestRectangle2(hoObjectSelected, out var hv_Row, out var hv_Column,
                        out var hv_Phi, out var hv_Length1, out var hv_Length2);
                    HOperatorSet.GenRectangle2ContourXld(out var ho_Rectangle, hv_Row, hv_Column, hv_Phi,
                        hv_Length1, hv_Length2);
                    
                    ShowHRoi(ho_Rectangle, HRoiType.检测结果, true, "magenta");
                    
                    HOperatorSet.RegionFeatures(hoObjectSelected, "area", out HTuple area);
                    HOperatorSet.RegionFeatures(hoObjectSelected, "width", out HTuple width);
                    HOperatorSet.RegionFeatures(hoObjectSelected, "height", out HTuple height);
                    HOperatorSet.RegionFeatures(hoObjectSelected, "circularity", out HTuple circularity);
                    HOperatorSet.RegionFeatures(hoObjectSelected, "anisometry", out HTuple anisometry);
                    HOperatorSet.RegionFeatures(hoObjectSelected, "rectangularity", out HTuple rectangularity);

// 将特征添加到blobResult对象中
                    var blobResult = new BlobResult()
                    {
                        Area = area.D,
                        Y = hv_Row.D,
                        X = hv_Column.D,
                        Circularity = circularity.D,
                        Anisometry = anisometry.D,
                        Rectangularity = rectangularity.D
                    };
                    list.Add(blobResult);
                }
                MathList= new BindableCollection<BlobResult>(  SortHelper.SortByPriorities(list, SortModels).ToList());
                ShowPinIndex();
          
                ShowHRoi();
                // 将筛选后的区域取最小外界矩形并显示


                //     ShowHRoi();


                // HOperatorSet.SelectShape(ho_ConnectedRegions, out var ho_SelectedRegions,
                //     (new HTuple("area")).TupleConcat(
                //         "anisometry"), "and", (new HTuple(200)).TupleConcat(1), (new HTuple(1200)).TupleConcat(
                //         2));
                // HOperatorSet.Connection(hoRegions, out var ho_ConnectedRegions);
                // //使用面积和长短轴比值筛选区域
                // HOperatorSet.SelectShape(ho_ConnectedRegions, out var ho_SelectedRegions,
                //     (new HTuple("area")).TupleConcat(
                //         "anisometry"), "and", (new HTuple(200)).TupleConcat(1), (new HTuple(1200)).TupleConcat(
                //         2));
                // //Construct a ROI for subpixel-accurate edge detection.
                // //内部孔洞填充
                // HOperatorSet.FillUp(ho_SelectedRegions, out var ho_RegionFillUp);
                // //用“convex”凸包性变换区域的形状
                // HOperatorSet.ShapeTrans(ho_RegionFillUp, out var ho_RegionTrans, "convex");
                // //将区域缩小到这个边界
                // HOperatorSet.Boundary(ho_RegionTrans, out var ho_RegionBorder, "inner");
                // //利用圆形元素进行膨胀
                // HOperatorSet.DilationCircle(ho_RegionBorder, out var ho_RegionDilation, 2.5);
                // //连通各个区域
                // HOperatorSet.Union1(ho_RegionDilation, out var ho_RegionUnion);
                // //Perform the subpixel-accurate edge detection.
                // //分离区域，减小图片定义域
                // HOperatorSet.ReduceDomain(DispImage, ho_RegionUnion, out var ho_ImageReduced);
                // //用来求取边界
                // HOperatorSet.EdgesSubPix(ho_ImageReduced, out var ho_Edges, "sobel_fast", 0.5, 20,
                //     40);
                // //Select the edge fragments that belong to the pads.
                // //使用长度特征筛选边界
                // HOperatorSet.SelectShapeXld(ho_Edges, out var ho_SelectedContours, "contlength",
                //     "and", 10, 200);
                // //Merge adjacent edge fragments to obtain one contour per pad.
                // //计算端点靠近的轮廓的并集
                // HOperatorSet.UnionAdjacentContoursXld(ho_SelectedContours, out var ho_UnionContours,
                //     2, 1, "attr_keep");
                // //Fit rectangles robustly to the pads' edges.
                // //利用可旋转的矩形拟合轮廓
                // HOperatorSet.FitRectangle2ContourXld(ho_UnionContours, "tukey", -1, 0, 0, 3,
                //     2, out var hv_Row, out var hv_Column, out var hv_Phi, out var hv_Length1, out var hv_Length2,
                //     out var hv_PointOrder);
                // //Generate rectangles from the fitting result for visualization purposes.
                // //创建矩形轮廓
                // HOperatorSet.GenRectangle2ContourXld(out var ho_Rectangle, hv_Row, hv_Column, hv_Phi,
                //     hv_Length1, hv_Length2);
                // ShowHRoi(ho_Rectangle);
            }
            AddOutputParam("Area","double[]",MathList.Select(o=>o.Area).ToList());
            AddOutputParam("Circularity","double[]",MathList.Select(o=>o.Circularity).ToList());
            AddOutputParam("Anisometry","double[]",MathList.Select(o=>o.Anisometry).ToList());
            AddOutputParam("Rectangularity","double[]",MathList.Select(o=>o.Rectangularity).ToList());
            AddOutputParam("X","double[]",MathList.Select(o=>o.X).ToList());
            AddOutputParam("Y","double[]",MathList.Select(o=>o.Y).ToList());
            ChangeModuleRunStatus(eRunStatus.OK);
            return true;
        }


        public override void AddOutputParams()
        {
            base.AddOutputParams();
        }

        public string RoiName
        {
            get
            {
                switch (_targetRoiType)
                {
                    case eDrawShape.矩形:
                        return ModuleParam.ModuleName + ROIDefine.Rectangle2;
                        break;
                    case eDrawShape.圆形:
                        return ModuleParam.ModuleName + ROIDefine.Circle;
                    default:
                        return ModuleParam.ModuleName + ROIDefine.None;
                }
            }
        }

        public override void Loaded()
        {
            base.Loaded();
            GetDispImage(InputImageLinkText);
        }


        public void ShowRoi()
        {
            GetDispImage(InputImageLinkText);
            if (DispImage == null || !DispImage.IsInitialized())
                return;
            var name = RoiName;
            switch (TargetRoiType)
            {
                case eDrawShape.矩形:

                    if (RoiList.TryGetValue(name, out var rectangle2) && rectangle2 is ROIRectangle2 rect)
                    {
                        WindowH.WindowH.genRect2(name, rect.MidR, rect.MidC, rect.Phi, rect.Length1,
                            rect.Length2, ref _roiList);
                    }
                    else
                    {
                        DispImage.GetImageSize(out int width, out int height);
                        WindowH.WindowH.genRect2(name, width / 2, height / 2, 0, width / 4, width / 4,
                            ref _roiList);
                    }

                    break;

                case eDrawShape.圆形:

                    if (RoiList.TryGetValue(name, out var circle) && circle is ROICircle roiCircle)
                    {
                        WindowH.WindowH.genCircle(name, roiCircle.CenterY, roiCircle.CenterX,
                            roiCircle.Radius, ref _roiList);
                    }
                    else
                    {
                        DispImage.GetImageSize(out int width, out int height);
                        WindowH.WindowH.genCircle(name, height / 2, width / 2, height / 4, ref _roiList);
                    }

                    break;
                case eDrawShape.原图:
                    //     GetDispImage(InputImageLinkText);
                    break;
            }
        }

        public string DictionaryToString(Dictionary<string, HTuple> dictionary)
        {
            var sb = new StringBuilder();
            foreach (var kvp in dictionary)
            {
                sb.Append($"{kvp.Key}:{kvp.Value.ToString()},");
            }

            return sb.ToString();
        }
        [NonSerialized]
        private bool IsDrawing = false;


        #region Commands

        public CommandBase ConfirmCommand => new CommandBase((obj) =>
        {
            if (ModuleView is ScanEdgeView view)
            {
                view.Close();
            }
        });

        [NonSerialized] private CommandBase _executeCommand;

        public CommandBase ExecuteCommand
        {
            get { return _executeCommand ?? (_executeCommand = new CommandBase((obj) => { ExeModule(); })); }
        }

        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            eLinkCommand linkCommand =
                (eLinkCommand)Enum.Parse(typeof(eLinkCommand), obj.SendName.Split(',')[1].ToString());
            switch (linkCommand)
            {
                case eLinkCommand.InputImageLink:
                    InputImageLinkText = obj.LinkName;
                    GetDispImage(InputImageLinkText);
                    break;
            }
        }

        [NonSerialized] private ICommand _linkCommand;

        public ICommand LinkCommand
        {
            get
            {
                if (_linkCommand != null) return _linkCommand;
                //以GUID+类名作为筛选器
                EventMgr.Ins.GetEvent<VarChangedEvent>()
                    .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                _linkCommand = new CommandBase((obj) =>
                {
                    eLinkCommand linkCommand = (eLinkCommand)obj;
                    switch (linkCommand)
                    {
                        case eLinkCommand.InputImageLink:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},InputImageLink");
                            break;
                        default:
                            break;
                    }
                });
                return _linkCommand;
            }
        }

        [NonSerialized] private CommandBase _addConditionCommand;

        public CommandBase AddConditionCommand
        {
            get
            {
                return _addConditionCommand ?? (_addConditionCommand = new CommandBase((obj) =>
                {
                    ValueLimits.Add(new ValueLimit { Name = "area", Min = 0, Max = 1 });
                }));
            }
        }

        [NonSerialized] private CommandBase _removeConditionCommand;

        public CommandBase RemoveConditionCommand
        {
            get
            {
                return _removeConditionCommand ?? (_removeConditionCommand = new CommandBase((obj) =>
                {
                    if (SelectedCondition != null)
                    {
                        ValueLimits.Remove(SelectedCondition);
                    }
                }));
            }
        }

        #region 绘制排序

        [NonSerialized] private CommandBase _drawSortCommand;

        /// <summary>
        /// 绘制排序：弹窗在图像上按实际顺序点选引脚，
        /// 由算法反算 XY 优先级与分层容差（二分之一的引脚像素间距）。
        /// </summary>
        public CommandBase DrawSortCommand
        {
            get
            {
                return _drawSortCommand ?? (_drawSortCommand = new CommandBase((obj) =>
                {
                    try
                    {
                        if (DispImage == null || !DispImage.IsInitialized())
                        {
                            GetDispImage(InputImageLinkText);
                        }

                        if (DispImage == null || !DispImage.IsInitialized())
                        {
                            MessageView.Ins.MessageBoxShow("没有可显示的图像，请先链接输入图像或点一次【执行】", eMsgType.Warn);
                            return;
                        }

                        var dialog = new PinOrderDrawView(DispImage);
                        if (ModuleView is ScanEdgeView view)
                        {
                            dialog.Owner = view;
                        }

                        if (dialog.ShowDialog() != true) return;

                        PinOrderSolution solution = dialog.Solution;
                        if (solution == null || !solution.Valid) return;
                        ApplySortSolution(solution);
                    }
                    catch (Exception ex)
                    {
                        MessageView.Ins.MessageBoxShow($"绘制排序失败：{ex.Message}", eMsgType.Error);
                    }
                }));
            }
        }

        /// <summary>
        /// 把绘制排序算出的参数写回「结果排序」，并立即按新规则重排已有结果
        /// </summary>
        private void ApplySortSolution(PinOrderSolution solution)
        {
            if (SortModels == null)
            {
                SortModels = new ObservableCollection<SortModel>();
            }
            // 列表固定是「优先级 1 / 优先级 2」两项，缺了就补
            while (SortModels.Count < 2)
            {
                SortModels.Add(new SortModel());
            }

            // 直接替换列表项而不是逐属性赋值：SortModel 的字段要跟方案序列化格式保持一致，
            // 不能在它身上加属性通知；替换元素会触发集合变更，界面下拉框与容差框照样刷新。
            SortModels[0] = new SortModel
            {
                Property = solution.Primary.Property,
                SortMode = solution.Primary.SortMode,
                Tolerance = solution.Primary.Tolerance
            };
            SortModels[1] = new SortModel
            {
                Property = solution.Secondary.Property,
                SortMode = solution.Secondary.SortMode,
                Tolerance = solution.Secondary.Tolerance
            };

            // 已经有检测结果时立刻按新规则重排，界面上的顺序和数据表马上就对
            if (MathList != null && MathList.Count > 0)
            {
                List<BlobResult> resorted = SortHelper
                    .SortByPriorities(MathList.ToList(), SortModels)
                    .ToList();
                MathList = new BindableCollection<BlobResult>(resorted);
                ShowPinIndex();
                ShowHRoi();
            }

            Logger.AddLog(
                $"[{ModuleParam.ModuleName}] 绘制排序：优先级1 {solution.Primary.Property} {solution.Primary.SortMode}"
                + $" 容差 {solution.Primary.Tolerance:F0}，优先级2 {solution.Secondary.Property} {solution.Secondary.SortMode}"
                + $" 容差 {solution.Secondary.Tolerance:F0}（引脚像素间距≈{solution.PinPitch:F1}，绘制 {solution.PointCount} 点）");
        }

        /// <summary>序号文字的 Remarks 标记：重画时按它精确摘掉上一轮的序号，不误伤其它文字</summary>
        private const string PinIndexRemarks = "引脚序号";

        /// <summary>序号字号（图像像素）。随图像缩放由框架自动放大，这里给基础值即可</summary>
        private const int PinIndexFontSize = 20;

        private bool _isShowPinIndex;

        /// <summary>
        /// 是否在图像上标注引脚序号。
        /// 默认关闭：下游【插件对位】也会在同样的引脚坐标上标绿色序号，
        /// 两个模块各标一遍会叠在一起，看着像重影。需要核对排序结果时再手动勾选。
        /// </summary>
        public bool IsShowPinIndex
        {
            get => _isShowPinIndex;
            set
            {
                if (value == _isShowPinIndex) return;
                _isShowPinIndex = value;
                RaisePropertyChanged();
                RefreshPinIndexDisplay();
            }
        }

        /// <summary>
        /// 开关切换后立刻让画面跟着变：重建序号列表，并让显示窗口重画一遍背景与 ROI，
        /// 否则取消勾选后已经画到窗口上的旧序号还留在那里（像素擦不掉）。
        /// </summary>
        private void RefreshPinIndexDisplay()
        {
            try
            {
                ShowPinIndex();

                VMHWindowControl win = ResolveDisplayWindow();
                if (win == null) return;

                if (ModuleView != null && !ModuleView.IsClosed
                    && DispImage != null && DispImage.IsInitialized())
                {
                    // 强制走一次 Image setter：它会重画背景并清掉窗口上叠加的旧标记
                    win.Image = DispImage;
                }

                ShowHRoi();
            }
            catch
            {
                // 刷新失败不影响参数本身
            }
        }

        /// <summary>
        /// 在图像上标出排序后的引脚序号，便于直接确认排序是否符合产线顺序
        /// </summary>
        private void ShowPinIndex()
        {
            // 先摘掉本模块上一轮画的序号文字。
            // ShowHRoi 对 fors=true 的条目是「累加」，不清就会每执行一次多堆一批：
            // 屏上是同一位置反复叠画，mHRoi 还会随方案一起序列化，配方文件会越存越大。
            mHRoi.RemoveAll(c => c != null
                                 && c.ModuleName == ModuleParam.ModuleName
                                 && c.roiType == HRoiType.文字显示
                                 && c.Remarks == PinIndexRemarks);

            if (!_isShowPinIndex) return;
            if (MathList == null || MathList.Count == 0) return;

            for (int i = 0; i < MathList.Count; i++)
            {
                BlobResult blob = MathList[i];
                // 坑：HText 的第 7/8 个参数实际是 (X, Y)，不是 (row, col)。
                // ShowTool.SetMsg 内部把「第 1 个坐标当列、第 2 个坐标当行」去换算显示位置
                // （见 ShowTool.cs 里 Column←row / Row←col 两句），
                // 按 (row, col) 传就会行列颠倒，序号全被压到画面下方、和引脚对不上。
                // Plugin.YoloCls 的标签当年也是这个问题。
                var text = new HText(ModuleParam.ModuleEncode, ModuleParam.ModuleName, PinIndexRemarks,
                    HRoiType.文字显示, "red", (i + 1).ToString(), blob.X, blob.Y, PinIndexFontSize)
                {
                    fors = true
                };
                ShowHRoi(text);
            }
        }

        #endregion


        [OnDeserializing]
        void OnDeserializing(StreamingContext context)
        {
            FilterList = new[] { "canny", "sobel" };
            ConditionTypes = new ObservableCollection<string>
            {
                "area",
                "circularity",
                "anisometry",
                "rectangularity",
            };
            BrushShapes = Enum.GetValues(typeof(eBrushShape));
        }

        [OnDeserialized]
        void OnDeserialized(StreamingContext context)
        {

            finalRegion_Temp = finalRegion_Temp ?? new HRegion();
            brushRegion = brushRegion ?? new HRegion(10.0, 10, 10);
            finalRegion = finalRegion ?? new HRegion();
            if (!finalRegion.IsInitialized())
            {
                finalRegion.GenEmptyObj();
            }
            if (DrawSize == 0)
            {
                DrawSize = 10;
            }

        }
      

        #endregion
    }

    public enum eDrawShape
    {
        矩形,
        圆形,
        原图
    }
    

    
    

    public enum eLinkCommand
    {
        InputImageLink,
        MathNum,
        InputX,
        InputY,
        InputWidth,
        InputHeight
    }
    
    public enum eEditMode
    {
        正常显示,
        绘制涂抹,
        擦除涂抹,
    }
}