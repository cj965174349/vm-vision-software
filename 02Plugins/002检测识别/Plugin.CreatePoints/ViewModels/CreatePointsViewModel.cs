using EventMgrLib;
using HalconDotNet;
using Plugin.CreatePoints.Model;
using Plugin.CreatePoints.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Media;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Halcon.Model;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.ViewModels;
using VM.Start.Views.Dock;

namespace Plugin.CreatePoints.ViewModels
{
    #region enum
    public enum eLinkCommand
    {
        InputImageLink,
        Length,
    }
    #endregion

    [Category("检测识别")]
    [DisplayName("创建点集")]
    [ModuleImageName("CreatePoints")]
    [Serializable]
    public class CreatePointsViewModel : ModuleBase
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
        }

        public override bool ExeModule()
        {
            Stopwatch.Restart();
            try
            {
                ClearRoiAndText();
                if (InputImageLinkText == null)
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }
                GetDispImage(InputImageLinkText);
                if (DispImage != null && DispImage.IsInitialized())
                {
                    GetHomMat2D();
                    if (DisenableAffine2d && HomMat2D_Inverse != null && HomMat2D_Inverse.Length > 0)
                    {
                        DisenableAffine2d = false;

                        Aff.Affine2d(HomMat2D_Inverse, TempPoints[Index].PointX,
                            TempPoints[Index].PointY, out var x, out var y);
                        Points[Index].PointX = Math.Round(x, 3);
                        Points[Index].PointY = Math.Round(y, 3);
                    }
                    if (HomMat2D != null && HomMat2D.Length > 0)
                    {
                        for (var i = 0; i < Points.Count; i++)
                        {
                            Aff.Affine2d(HomMat2D, Points[i].PointX, Points[i].PointY,
                                out var x, out var y);
                            TranPoints[i].PointX = Math.Round(x, 3);
                            TranPoints[i].PointY = Math.Round(y, 3);
                        }

                    }
                    else
                    {
                        for (var i = 0; i < TempPoints.Count; i++)
                        {
                            Points[i].PointX =
                                TranPoints[i].PointX = TempPoints[i].PointX;
                            Points[i].PointY =
                                TranPoints[i].PointY = TempPoints[i].PointY;
                        }
                    }


                    var rowList = new HTuple();
                    var colList = new HTuple();
                    for (var i = 0; i < TranPoints.Count; i++)
                    {
                        rowList[i] = TranPoints[i].PointX;
                        colList[i] = TranPoints[i].PointY;
                    }

                    LengthLinkValue = Convert.ToDouble(GetLinkValue(LengthLinkText));
                    GenCross(out var cross, colList, rowList, LengthLinkValue, 0, PointsShow[PointsShowSelectIndex]);
                    if (ShowResultPoints)
                    {
                        ShowHRoi(new HRoi(ModuleParam.ModuleEncode, ModuleParam.ModuleName, ModuleParam.Remarks, HRoiType.检测结果, _ColorLinkText.Remove(1, 2), new HObject(cross), true));
                    }
                    ShowHRoi();
                    ShowHRoi1();
                    if (ShowResultNum)
                    {
                        for (var i = 0; i < rowList.Length; i++)
                        {
                            var view = ModuleView as CreatePointsView;
                            HTuple hvWindowHandle;
                            if (view == null || view.IsClosed)
                            {
                                hvWindowHandle = ViewDic.GetView(DispViewID).hControl.HalconWindow;
                            }
                            else
                            {
                                hvWindowHandle = view.mWindowH.hControl.HalconWindow;
                            }
                            ShowTool.SetFont(hvWindowHandle, 20, "false", "false");
                            ShowTool.SetMsg(hvWindowHandle, i.ToString(), "image", rowList[i], colList[i], "red", "false");
                        }
                    }
                    ChangeModuleRunStatus(eRunStatus.OK);
                    return true;
                }
                else
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }
            }
            catch (Exception ex)
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                Logger.GetExceptionMsg(ex);
                return false;
            }
        }
        public override void AddOutputParams()
        {
            //增加输出前，先把原先字典里的输出清除
            if (Prj.OutputMap.ContainsKey(ModuleParam.ModuleName))
            {
                Prj.OutputMap.Remove(ModuleParam.ModuleName);
            }
            for (int i = 0; i < TranPoints.Count; i++)
            {
                AddOutputParam("输出点" + i.ToString() + "X", "double", TranPoints[i].PointX);
                AddOutputParam("输出点" + i.ToString() + "Y", "double", TranPoints[i].PointY);
            }
            AddOutputParam("状态", "bool", ModuleParam.Status == eRunStatus.OK ? true : false);
            AddOutputParam("时间", "int", ModuleParam.ElapsedTime);
        }
        #region Prop
        private bool DisenableAffine2d = false;
        private string _InputImageLinkText;
        /// <summary>
        /// 输入图像链接文本
        /// </summary>
        public string InputImageLinkText
        {
            get => _InputImageLinkText;
            set
            {
                _InputImageLinkText = value;
                RaisePropertyChanged();
                GetDispImage(InputImageLinkText);
            }
        }

        private string _LengthLinkText = "60";
        /// <summary>
        /// 线长度链接文本
        /// </summary>
        public string LengthLinkText
        {
            get => _LengthLinkText;
            set => Set(ref _LengthLinkText, value);
        }
        private double _LengthLinkValue;
        public double LengthLinkValue
        {
            get => _LengthLinkValue;
            set => _LengthLinkValue = value;
        }

        private string _ColorLinkText = "#ffffff00";
        /// <summary>
        /// 线颜色链接文本
        /// </summary>
        public Color ColorLinkText
        {
            get => (Color)ColorConverter.ConvertFromString(_ColorLinkText);
            set => Set(ref _ColorLinkText, value.ToString());
        }
        private string _ColorLinkValue;
        public string ColorLinkValue
        {
            get => _ColorLinkValue;
            set => _ColorLinkValue = value;
        }
        /// <summary>
        /// 变换前初始点集信息
        /// </summary>
        public ObservableCollection<PointsParamModel> Points { get; set; } = new ObservableCollection<PointsParamModel>();
        /// <summary>
        /// 变换后点集信息
        /// </summary>
        public ObservableCollection<PointsParamModel> TranPoints { get; set; } = new ObservableCollection<PointsParamModel>();
        /// <summary>
        /// 临时点集信息
        /// </summary>
        public ObservableCollection<PointsParamModel> TempPoints { get; set; } = new ObservableCollection<PointsParamModel>();

        private PointsParamModel _SelectedPoint = new PointsParamModel();
        /// <summary>
        /// 选中的文本
        /// </summary>
        public PointsParamModel SelectedPoint
        {
            get => _SelectedPoint;
            set => Set(ref _SelectedPoint, value);
        }
        public List<string> PointsShow { get; set; } = new List<string>() { "十字线", "实心圆", "实心矩形", };

        private int _PointsShowSelectIndex;
        /// <summary>
        /// 点形态选择
        /// </summary>
        public int PointsShowSelectIndex
        {
            get => _PointsShowSelectIndex;
            set => Set(ref _PointsShowSelectIndex, value);
        }
        private bool _ShowResultPoints = true;

        public bool ShowResultPoints
        {
            get => _ShowResultPoints;
            set => Set(ref _ShowResultPoints, value);
        }

        private bool _ShowResultNum = true;

        public bool ShowResultNum
        {
            get => _ShowResultNum;
            set => Set(ref _ShowResultNum, value);
        }

        /// <summary> 区域列表 </summary>
        public Dictionary<string, ROI> RoiList = new Dictionary<string, ROI>();

        #endregion
        #region Command
        public override void Loaded()
        {
            base.Loaded();

            if (ModuleView is CreatePointsView view)
            {
                ClosedView = true;
                if (view.mWindowH == null)
                {
                    view.mWindowH = new VMHWindowControl();
                    view.winFormHost.Child = view.mWindowH;
                }
                if (DispImage == null || !DispImage.IsInitialized())
                {
                    SetDefaultLink();
                    if (InputImageLinkText == null) return;
                }
                GetDispImage(InputImageLinkText);
                if (DispImage != null && DispImage.IsInitialized())
                {
                    view.mWindowH.HobjectToHimage(DispImage);
                    view.mWindowH.hControl.MouseUp += HControl_MouseUp;
                    view.mWindowH.hControl.MouseMove += HControl_MouseMove;
                    view.mWindowH.hControl.MouseDown += HControl_MouseDown;
                    if (Points.Count > 0)
                    {
                        for (int i = 0; i < Points.Count; i++)
                        {
                            InitPointMethod(i);
                        }
                    }
                }

            }
            ExeModule();
        }

        [NonSerialized]
        private CommandBase _executeCommand;
        public CommandBase ExecuteCommand
        {
            get
            {
                return _executeCommand ?? (_executeCommand = new CommandBase((obj) => { ExeModule(); }));
            }
        }
        [NonSerialized]
        private CommandBase _confirmCommand;
        public CommandBase ConfirmCommand
        {
            get
            {
                return _confirmCommand ?? (_confirmCommand = new CommandBase((obj) =>
                {
                    var view = this.ModuleView as CreatePointsView;
                    view?.Close();
                }));
            }
        }
        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "InputImageLink":
                    InputImageLinkText = obj.LinkName;
                    break;
                case "Length":
                    LengthLinkText = obj.LinkName;
                    break;
                default:
                    break;
            }
        }
        [NonSerialized]
        private CommandBase _linkCommand;
        public CommandBase LinkCommand
        {
            get
            {
                if (_linkCommand != null) return _linkCommand;
                //以GUID+类名作为筛选器
                EventMgr.Ins.GetEvent<VarChangedEvent>().Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                _linkCommand = new CommandBase((obj) =>
                {
                    eLinkCommand linkCommand = (eLinkCommand)obj;
                    switch (linkCommand)
                    {
                        case eLinkCommand.Length:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},Length");
                            break;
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
        [NonSerialized]
        private CommandBase _dataOperateCommand;
        public CommandBase DataOperateCommand
        {
            get
            {
                return _dataOperateCommand ?? (_dataOperateCommand = new CommandBase((obj) =>
                {
                    switch (obj)
                    {
                        case "Add":
                            if (InputImageLinkText == null) return;
                            TranPoints.Add(new PointsParamModel()
                            {
                                ID = TranPoints.Count,
                            });
                            InitPointMethod(TranPoints.Count - 1);
                            break;
                        case "Delete":
                            if (SelectedPoint == null) return;
                            if (TranPoints.Count == 0) return;
                            DeletePoint();
                            break;
                        case "DeleteAll":
                            Points.Clear();
                            TranPoints.Clear();
                            TempPoints.Clear();
                            RoiList.Clear();
                            ShowHRoi();
                            ShowHRoi1();
                            break;
                        default:
                            break;
                    }
                }));
            }
        }
        #endregion
        #region Method

        private void InitPointMethod(int id)
        {
            var view = ModuleView as CreatePointsView;
            if (view == null)
            {
                return;
            }
            if (DispImage != null && !RoiList.ContainsKey(id.ToString()))
            {
                view.mWindowH.WindowH.genPoint(id.ToString(), TranPoints[id].PointY, TranPoints[id].PointX, ref RoiList);
                Points.Add(new PointsParamModel() { ID = id, PointX = TranPoints[id].PointX, PointY = TranPoints[id].PointY });
                TempPoints.Add(new PointsParamModel() { ID = id, PointX = TranPoints[id].PointX, PointY = TranPoints[id].PointY });
            }
            GetHomMat2D();
            if (HomMat2D_Inverse != null && HomMat2D_Inverse.Length > 0)
            {
                for (int i = 0; i < TranPoints.Count; i++)
                {
                    view.mWindowH.WindowH.genPoint(i.ToString(), TranPoints[i].PointY, TranPoints[i].PointX,
                        ref RoiList);

                    Aff.Affine2d(HomMat2D_Inverse, TranPoints[i].PointX, TranPoints[i].PointY,
                        out double x, out double y);
                    if (Points.Count < id + 1)
                    {
                        Points.Add(new PointsParamModel() { ID = id, PointX = x, PointY = y });
                    }
                    else
                    {
                        Points[i].PointX = Math.Round(x, 3);
                        Points[i].PointY = Math.Round(y, 3);
                    }
                }
            }
            else
            {
                for (int i = 0; i < Points.Count; i++)
                {
                    view.mWindowH.WindowH.genPoint(i.ToString(), Points[i].PointY, Points[i].PointX, ref RoiList);
                }
            }
            ShowHRoi1();
        }

        private void DeletePoint()
        {
            int selectId = Convert.ToInt32(SelectedPoint.ID.ToString());
            var view = ModuleView as CreatePointsView;
            RoiList.Remove((SelectedPoint.ID.ToString()));

            TranPoints.Remove(TranPoints[selectId]);
            for (int i = 0; i < TranPoints.Count; i++)
            {
                TranPoints[i].ID = i;
            }
            Points.Remove(Points[selectId]);
            for (int i = 0; i < Points.Count; i++)
            {
                Points[i].ID = i;
            }
            if (TempPoints.Count > 0)
            {
                TempPoints.Remove(TempPoints[selectId]);
                for (int i = 0; i < TempPoints.Count; i++)
                {
                    TempPoints[i].ID = i;
                }
            }
            ShowHRoi();
            ShowHRoi1();
            ////ExeModule();
        }
        /// <summary>
        /// 用于删除点集后，显示剩余点
        /// </summary>
        public void ShowHRoi1()
        {
            ClearRoiAndText();
            //删除点后，刷新下RoiList
            var view = ModuleView as CreatePointsView;
            if (view == null) return;
            RoiList.Clear();

            HTuple rowList = new HTuple();
            HTuple colList = new HTuple();
            HTuple hvWindowHandle = view.mWindowH.hControl.HalconWindow;
            for (int i = 0; i < TranPoints.Count; i++)
            {
                view.mWindowH.WindowH.genPoint(i.ToString(), TranPoints[i].PointY, TranPoints[i].PointX, ref RoiList);
                rowList[i] = TranPoints[i].PointX;
                colList[i] = TranPoints[i].PointY;
            }
            if (ShowResultNum)
            {
                for (int i = 0; i < TranPoints.Count; i++)
                {
                    ShowTool.SetFont(hvWindowHandle, 20, "false", "false");
                    ShowTool.SetMsg(hvWindowHandle, i.ToString(), "image", rowList[i], colList[i], "red", "false");
                }
            }
            //删除完最后一个刷新下图片
            if (TranPoints.Count == 0)
            {
                GetDispImage(InputImageLinkText, true);
            }
        }
        ROIPoint roiPoint = new ROIPoint();
        private void HControl_MouseUp(object sender, MouseEventArgs e)
        {
            try
            {
                IsMouseDown = false;
                var view = ModuleView as CreatePointsView;
                if (view == null) return;

                ROI roi = view.mWindowH.WindowH.smallestActiveROI(out string info, out string index);

                if (index.Length <= 0) return;
                roiPoint = roi as ROIPoint;
                if (roiPoint == null) return;
                if (TempPoints.Count < Convert.ToInt32(index) + 1)
                {
                    TempPoints.Add(new PointsParamModel() { ID = Index, PointX = Math.Round(roiPoint.midC, 3), PointY = Math.Round(roiPoint.midR, 3) });
                }
                else
                {
                    TempPoints[Index].PointY = Math.Round(roiPoint.midR, 3);
                    TempPoints[Index].PointX = Math.Round(roiPoint.midC, 3);
                }
                DisenableAffine2d = true;

                ExeModule();
                ShowHRoi1();

                //InitPointMethod(Index);
            }
            catch (Exception ex)
            {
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
            var view = ModuleView as CreatePointsView;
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
            var view = ModuleView as CreatePointsView;
            if (view == null) return;

            ROI roi = view.mWindowH.WindowH.smallestActiveROI(out string info, out string index);

            if (index.Length > 0)
            {
                roiPoint = roi as ROIPoint;
                if (roiPoint == null) return;
                if (TempPoints.Count < Convert.ToInt32(index) + 1)
                {
                    TempPoints.Add(new PointsParamModel() { ID = Index, PointX = Math.Round(roiPoint.midC, 3), PointY = Math.Round(roiPoint.midR, 3) });
                }
                else
                {
                    TempPoints[Index].PointY = Math.Round(roiPoint.midR, 3);
                    TempPoints[Index].PointX = Math.Round(roiPoint.midC, 3);
                }
                GetHomMat2D();
                if (HomMat2D_Inverse != null && HomMat2D_Inverse.Length > 0)
                {

                    Aff.Affine2d(HomMat2D_Inverse, TempPoints[Index].PointX,
                        TempPoints[Index].PointY, out double x, out double y);
                    Points[Index].PointX = Math.Round(x, 3);
                    Points[Index].PointY = Math.Round(y, 3);
                }
                if (HomMat2D != null && HomMat2D.Length > 0)
                {
                    for (int i = 0; i < Points.Count; i++)
                    {
                        Aff.Affine2d(HomMat2D, Points[i].PointX, Points[i].PointY,
                            out double x, out double y);
                        TranPoints[i].PointX = Math.Round(x, 3);
                        TranPoints[i].PointY = Math.Round(y, 3);
                    }

                }
                else
                {
                    for (int i = 0; i < TempPoints.Count; i++)
                    {
                        Points[i].PointX =
                            TranPoints[i].PointX = TempPoints[i].PointX;
                        Points[i].PointY =
                            TranPoints[i].PointY = TempPoints[i].PointY;
                    }
                }


                var rowList = new HTuple();
                var colList = new HTuple();
                for (int i = 0; i < TranPoints.Count; i++)
                {
                    rowList[i] = TranPoints[i].PointX;
                    colList[i] = TranPoints[i].PointY;
                }

                LengthLinkValue = Convert.ToDouble(GetLinkValue(LengthLinkText));
                Gen.GenCross(out HObject cross, colList, rowList, LengthLinkValue, 0);

                if (!ShowResultNum) return;
                {
                    for (int i = 0; i < rowList.Length; i++)
                    {
                        HTuple hvWindowHandle = view.IsClosed ? ViewDic.GetView(DispViewID).hControl.HalconWindow : view.mWindowH.hControl.HalconWindow;
                        ShowTool.SetFont(hvWindowHandle, 20, "false", "false");
                        ShowTool.SetMsg(hvWindowHandle, i.ToString(), "image", rowList[i], colList[i], "red", "false");
                    }
                }
            }
        }
        private void GenCross(out HObject measCross, HTuple rowList, HTuple colList, HTuple size, HTuple angle, string type)
        {
            switch (type)
            {
                case "十字线":
                    HOperatorSet.GenCrossContourXld(out measCross, rowList, colList, size, angle);
                    break;
                case "实心圆":
                    HOperatorSet.GenEmptyObj(out var uCircle);
                    for (int i = 0; i < rowList.Length; i++)
                    {
                        HOperatorSet.GenCircle(out HObject circle, rowList[i], colList[i], size);
                        HOperatorSet.Union2(circle, uCircle, out uCircle);
                    }
                    HOperatorSet.Union1(uCircle, out measCross);
                    break;
                case "实心矩形":
                    HOperatorSet.GenEmptyObj(out var uRect2);
                    for (int i = 0; i < rowList.Length; i++)
                    {
                        HOperatorSet.GenRectangle2(out var rect2, rowList[i], colList[i], angle, size, size);
                        HOperatorSet.Union2(rect2, uRect2, out uRect2);
                    }
                    HOperatorSet.Union1(uRect2, out measCross);
                    break;
                default:
                    HOperatorSet.GenCrossContourXld(out measCross, rowList, colList, size, angle);
                    break;
            }

        }


        #endregion
    }
}
