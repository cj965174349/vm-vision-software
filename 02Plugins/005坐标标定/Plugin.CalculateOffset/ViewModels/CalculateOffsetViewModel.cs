using EventMgrLib;
using HalconDotNet;
using Plugin.CalculateOffset.Views;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Resources;
using System.Windows.Forms;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.Services;
using VM.Start.ViewModels;

namespace Plugin.CalculateOffset.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        InputImageLink,
        XLink,
        YLink,
        DegLink,
        OpenFile
    }

    #endregion

    [Category("坐标标定")]
    [DisplayName("计算偏移")]
    [ModuleImageName("CalculateOffset")]
    [Serializable]
    public class CalculateOffsetViewModel : ModuleBase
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
            int index = Prj.ModuleList.IndexOf(this);

            if (!string.IsNullOrWhiteSpace(XLinkText.Text) && !string.IsNullOrWhiteSpace(YLinkText.Text)) return;
            for (int i = index - 1; i >= 0; i--)
            {
                if (!Prj.ModuleList[i].ModuleParam.ModuleName.StartsWith("模板匹配")) continue;
                HomMat2D = Prj.ModuleList[i].HomMat2D;
                XLinkText.Text = $"&{Prj.ModuleList[i].ModuleParam.ModuleName}.X[0]";
                YLinkText.Text = $"&{Prj.ModuleList[i].ModuleParam.ModuleName}.Y[0]";
                DegLinkText.Text = $"&{Prj.ModuleList[i].ModuleParam.ModuleName}.Deg[0]";
                return;
            }
        }

        public override bool ExeModule()
        {
            if (ModuleParam.ModuleName.StartsWith("坐标补正结束"))
            {
                ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }

            Offsets.Clear();
            Stopwatch.Restart();
            ClearRoiAndText();

            if (!LoadCalibTuple() || Hommat2DTrans.Length == 0)
            {
                Logger.AddLog("没有找到位置转换矩阵，请先链接标定文件！", eMsgType.Error);
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }

            if (EnableRotateCenter && (CenterX == -999 || CenterY == -999)) return false;

            try
            {
                if (InputImageLinkText == null)
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                GetModeCoord();
                GetDispImage(InputImageLinkText);

                if (DispImage?.IsInitialized() == true && ModuleView is CalculateOffsetView view && !view.IsClosed)
                {
                    view.mWindowH.HobjectToHimage(DispImage);
                }

                var linkXValue = GetLinkValue(XLinkText);
                var linkYValue = GetLinkValue(YLinkText);
                var linkDegreeValue = GetLinkValue(DegLinkText);

                var listXValue = ConvertToList(linkXValue);
                var listYValue = ConvertToList(linkYValue);
                var listDegreeValue = ConvertToList(linkDegreeValue);

                HTuple[] hvRealValues = { new HTuple(), new HTuple(), new HTuple(), new HTuple() };

                for (int i = 0; i < listXValue.Count; i++)
                {
                    MathCoord = new Coord_Info
                    {
                        X = listXValue[i],
                        Y = listYValue[i],
                        Phi = listDegreeValue[i] * Math.PI / 180
                    };

                    if (!EnableRotateCenter)
                    {
                        HOperatorSet.AffineTransPoint2d(Hommat2DTrans, MathCoord.Y, MathCoord.X, out hvRealValues[2],
                            out hvRealValues[3]);
                    }
                    else
                    {
                        AffinePointWithRotate(MathCoord, out hvRealValues[2], out hvRealValues[3]);
                    }

                    Offsets.Add(new Offset
                    {
                        X = hvRealValues[3].D,
                        Y = hvRealValues[2].D,
                        R = -(ModeCoord.Phi - MathCoord.Phi) * 180 / Math.PI
                    });
                }

                ShowHRoi();
                ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }
            catch (Exception ex)
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                Logger.GetExceptionMsg(ex);
                return false;
            }
        }

        private List<double> ConvertToList(object value)
        {
            return value is List<double> values
                ? values.Select(Convert.ToDouble).ToList()
                : new List<double> { Convert.ToDouble(value) };
        }

        private void AffinePointWithRotate(Coord_Info MathCoord, out HTuple hv_RealFindY, out HTuple hv_RealFindX)
        {
            HOperatorSet.HomMat2dIdentity(homMat2DIdentity: out var hommat2dRotate);
            HOperatorSet.HomMat2dRotate(homMat2D: hommat2dRotate, phi: MathCoord.Phi,
                px: CenterY, py: CenterX,
                homMat2DRotate: out hommat2dRotate);
            // RealX 转换成图像坐标
            HOperatorSet.HomMat2dInvert(Hommat2DTrans, out var hommat2DTransInvert);
            // 机械坐标转换成图像坐标
            HOperatorSet.AffineTransPoint2d(hommat2DTransInvert,
                _templateRealY , _templateRealX ,
                out var templateY, out var templateX);
            HOperatorSet.AffineTransPoint2d(homMat2D: hommat2dRotate, px: templateY, py: templateX,
                qx: out var modeRotateY,
                qy: out var modeRotateX);

            HOperatorSet.VectorAngleToRigid(row1: modeRotateY, column1: modeRotateX, angle1: 0,
                row2: MathCoord.Y, column2: MathCoord.X, angle2: 0,
                homMat2D: out var homMat2D);
            HOperatorSet.AffineTransPoint2d(homMat2D: homMat2D, px: templateY, py: templateX,
                qx: out var hvRealPyRef,
                qy: out var hvRealPxRef);
            HOperatorSet.AffineTransPoint2d(homMat2D: Hommat2DTrans, px: hvRealPyRef, py: hvRealPxRef,
                qx: out hv_RealFindY,
                qy: out hv_RealFindX);
        }


        private void DisplayRotateInfo(HTuple ModeRotateY, HTuple ModeRotateX, double centerY, double centerX, double y,
            double x, string color = "red")
        {
            var circleR = Math.Sqrt(Math.Pow(centerY - y, 2) + Math.Pow(centerX - x, 2));
            // 模板圆
            HOperatorSet.GenCircleContourXld(out var modeCircle, centerY, centerX, circleR, 0, MathCoord.Phi,
                "positive", 1);

            // 模板圆中心十字
            HOperatorSet.GenCrossContourXld(out var modeCenterCross, centerY, centerX, 20, 0);
            // 模板匹配点
            HOperatorSet.GenCrossContourXld(out var modeCross1, ModeRotateY, ModeRotateX, 20, 0);
            // 模板匹配旋转点
            HOperatorSet.GenCrossContourXld(out var modeCross2, y, x, 20, 0);
            // 显示圆心
            ShowHRoi(new HRoi(ModuleParam.ModuleEncode, ModuleParam.ModuleName, ModuleParam.Remarks, HRoiType.检测点,
                color, new HObject(modeCircle), true, false));
            ShowHRoi(new HRoi(ModuleParam.ModuleEncode, ModuleParam.ModuleName, ModuleParam.Remarks, HRoiType.检测点,
                color, new HObject(modeCenterCross), true, false));
            ShowHRoi(new HRoi(ModuleParam.ModuleEncode, ModuleParam.ModuleName, ModuleParam.Remarks, HRoiType.检测点,
                color, new HObject(modeCross1), true, false));
            ShowHRoi(new HRoi(ModuleParam.ModuleEncode, ModuleParam.ModuleName, ModuleParam.Remarks, HRoiType.检测点,
                color, new HObject(modeCross2), true, false));
        }

        #region Prop

        private string _InputImageLinkText;

        /// <summary>
        /// 输入图像链接文本
        /// </summary>
        public string InputImageLinkText
        {
            get => _InputImageLinkText;
            set => Set(ref _InputImageLinkText, value);
        }

        private LinkVarModel _XLinkText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// X链接文本
        /// </summary>
        public LinkVarModel XLinkText
        {
            get => _XLinkText;
            set
            {
                Set(ref _XLinkText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _YLinkText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// Y链接文本
        /// </summary>
        public LinkVarModel YLinkText
        {
            get => _YLinkText;
            set
            {
                Set(ref _YLinkText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _DegLinkText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// Deg链接文本
        /// </summary>
        public LinkVarModel DegLinkText
        {
            get => _DegLinkText;
            set
            {
                Set(ref _DegLinkText, value);
                RaisePropertyChanged();
            }
        }

        private string _Hommat2DFilePath = "数据链接";

        public string Hommat2DFilePath
        {
            get => _Hommat2DFilePath;
            set
            {
                Set(ref _Hommat2DFilePath, value);
                RaisePropertyChanged();
            }
        }

        private HTuple _Hommat2DTrans = new HTuple();

        public HTuple Hommat2DTrans
        {
            get => _Hommat2DTrans;
            set => _Hommat2DTrans = value;
        }

        private double _CenterX = -999;

        public double CenterX
        {
            get => _CenterX;
            set => _CenterX = value;
        }

        private double _CenterY = -999;

        public double CenterY
        {
            get => _CenterY;
            set => _CenterY = value;
        }

        private double _templateRealX = -999;

        public double TemplateRealX
        {
            get => _templateRealX;
            set => _templateRealX = value;
        }

        private double _templateRealY = -999;

        public double TemplateRealY
        {
            get => _templateRealY;
            set => _templateRealY = value;
        }

        private bool _EnableRotateCenter = false;

        public bool EnableRotateCenter
        {
            get => _EnableRotateCenter;
            set => _EnableRotateCenter = value;
        }

        [NonSerialized] private List<Offset> offsets = new List<Offset>();

        public List<Offset> Offsets
        {
            get
            {
                if (offsets == null) offsets = new List<Offset>();
                return offsets;
            }
            set => offsets = value;
        }

        [NonSerialized] private string verifyOutput;

        public string VerifyOutput
        {
            get => verifyOutput;
            set => Set(ref verifyOutput, value);
        }

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            if (!(ModuleView is CalculateOffsetView view)) return;
            if (view.mWindowH == null)
            {
                view.mWindowH = new VMHWindowControl();
                view.winFormHost.Child = view.mWindowH;
            }

            SetDefaultLink();
            GetDispImage(InputImageLinkText);
            if (DispImage != null && DispImage.IsInitialized())
            {
                view.mWindowH.Image = DispImage;
            }
        }


        [NonSerialized] private CommandBase _verifyRotateCommand;

        public CommandBase VerifyRotateCommand
        {
            get
            {
                return _verifyRotateCommand ?? (_verifyRotateCommand = new CommandBase((obj) =>
                {
                    GetModeCoord();
                    GetDispImage(InputImageLinkText);

                    if (DispImage?.IsInitialized() == true && ModuleView is CalculateOffsetView view && !view.IsClosed)
                    {
                        view.mWindowH.HobjectToHimage(DispImage);
                    }

                    var linkXValue = GetLinkValue(XLinkText);
                    var linkYValue = GetLinkValue(YLinkText);


                    var listXValue = ConvertToList(linkXValue);
                    var listYValue = ConvertToList(linkYValue);
                    VerifyOutput = "";
                    for (int i = 0; i < 6; i++)
                    {
                        var deg = 60 * i;

                        var mathcoord = new Coord_Info
                        {
                            X = listXValue[0],
                            Y = listYValue[0],
                            Phi = deg * Math.PI / 180
                        };
                        AffinePointWithRotate(mathcoord, out var realY, out var realX);
                        
                        VerifyOutput+= $"X: {realX.D}, Y: {realY.D}, Deg: {deg}{Environment.NewLine}";
                    }
                }));
            }
        }

        [NonSerialized] private CommandBase _executeCommand;

        public CommandBase ExecuteCommand
        {
            get { return _executeCommand ?? (_executeCommand = new CommandBase((obj) => { ExeModule(); })); }
        }

        [NonSerialized] private CommandBase _confirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _confirmCommand ?? (_confirmCommand = new CommandBase((obj) =>
                {
                    var view = this.ModuleView as CalculateOffsetView;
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
                case "XLink":
                    XLinkText.Text = obj.LinkName;
                    break;
                case "YLink":
                    YLinkText.Text = obj.LinkName;
                    break;
                case "DegLink":
                    DegLinkText.Text = obj.LinkName;
                    break;
                default:
                    break;
            }
        }

        [NonSerialized] private CommandBase _LinkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_LinkCommand == null)
                {
                    //以GUID+类名作为筛选器
                    EventMgr.Ins.GetEvent<VarChangedEvent>()
                        .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                    _LinkCommand = new CommandBase((obj) =>
                    {
                        eLinkCommand linkCommand = (eLinkCommand)obj;
                        switch (linkCommand)
                        {
                            case eLinkCommand.InputImageLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},InputImageLink");
                                break;
                            case eLinkCommand.XLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                    "double,double[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},XLink");
                                break;
                            case eLinkCommand.YLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                    "double,double[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},YLink");
                                break;
                            case eLinkCommand.DegLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                    "double,double[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},DegLink");
                                break;
                            default:
                                break;
                        }
                    });
                }

                return _LinkCommand;
            }
        }

        public override void AddOutputParams()
        {
            base.AddOutputParams();
            AddOutputParam("OffsetX", "double[]", Offsets.Select(x => x.X).ToList());
            AddOutputParam("OffsetY", "double[]", Offsets.Select(x => x.Y).ToList());
            AddOutputParam("OffsetR", "double[]", Offsets.Select(x => x.R).ToList());
        }

        [NonSerialized] private CommandBase _OpenFileCommand;

        public CommandBase OpenFileCommand
        {
            get
            {
                return _OpenFileCommand ?? (_OpenFileCommand = new CommandBase((obj) =>
                {
                    System.Windows.Forms.OpenFileDialog op = new System.Windows.Forms.OpenFileDialog();
                    op.Filter = "标定结果文件(*.tup)|*.tup";
                    if (op.ShowDialog() == DialogResult.OK)
                    {
                        HOperatorSet.ReadTuple(op.FileName, out var hTuple);
                        if ((hTuple == null) || (hTuple.Length < 1)) return;
                        if (hTuple.Length > 1)
                        {
                            HOperatorSet.TupleSelectRange(hTuple, 0, 5, out var n);
                            Hommat2DTrans = n;
                            TemplateRealX = hTuple[hTuple.Length - 4].D;
                            TemplateRealY = hTuple[hTuple.Length - 3].D;
                            CenterX = hTuple[hTuple.Length - 2].D;
                            CenterY = hTuple[hTuple.Length - 1].D;
                        }
                        else
                        {
                            Hommat2DTrans = hTuple[0];
                        }

                        Hommat2DFilePath = op.FileName;
                    }
                }));
            }
        }

        private bool LoadCalibTuple()
        {
            // 判断文件是否存在
            if (!File.Exists(Hommat2DFilePath))
            {
                Logger.AddLog($"标定结果文件{Hommat2DFilePath}不存在！", eMsgType.Error);
                return false;
            }

            HOperatorSet.ReadTuple(Hommat2DFilePath, out var hTuple);
            if ((hTuple == null) || (hTuple.Length < 1)) return false;
            if (hTuple.Length > 1)
            {
                if (hTuple.Length > 1)
                {
                    HOperatorSet.TupleSelectRange(hTuple, 0, 5, out var n);
                    Hommat2DTrans = n;
                    TemplateRealX = hTuple[hTuple.Length - 4].D;
                    TemplateRealY = hTuple[hTuple.Length - 3].D;
                    CenterX = hTuple[hTuple.Length - 2].D;
                    CenterY = hTuple[hTuple.Length - 1].D;
                }
            }
            else
            {
                Hommat2DTrans = hTuple[0];
            }

            return true;
        }

        #endregion

        #region Method

        /// <summary>
        /// 获取模板坐标
        /// </summary>
        private void GetModeCoord()
        {
            int index = Prj.ModuleList.IndexOf(this);
            for (int i = index - 1; i >= 0; i--)
            {
                if (Prj.ModuleList[i].ModuleParam.ModuleName.StartsWith("模板匹配"))
                {
                    ModeCoord = Prj.ModuleList[i].ModeCoord;
                    return;
                }
            }
        }

        #endregion
    }


    [Serializable]
    public class Offset
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double R { get; set; }
    }
}

//      CenterX = CenterX - calTemplateX;


//HOperatorSet.VectorAngleToRigid( calTemplateY, calTemplateX, 0,ModeCoord.Y, ModeCoord.X,0, out var templateOffset);
//HOperatorSet.AffineTransPoint2d(templateOffset, CenterY, CenterX, out var centerY, out var centerX);
//HOperatorSet.HomMat2dIdentity(out Hommat2dRotate);
//HOperatorSet.HomMat2dRotate(Hommat2dRotate, -(ModeCoord.Phi - MathCoord.Phi), centerY, centerX, out Hommat2dRotate);
//// 在原图上旋转后的点
//HOperatorSet.AffineTransPoint2d(Hommat2dRotate, ModeCoord.Y, ModeCoord.X, out var rPixY, out var rPixX);
//// 获取模板点和旋转后的点之间的位置关系
//HOperatorSet.VectorAngleToRigid(rPixY, rPixX, 0, ModeCoord.Y, ModeCoord.X, 0, out var homMat2D);
//// 如果在该位置假定匹配未旋转模板的坐标
//HOperatorSet.AffineTransPoint2d(homMat2D, MathCoord.Y, MathCoord.X, out var hv_RealPYRef, out var hv_RealPXRef);
//// 如果在该位置假定匹配未旋转模板的坐标
//HOperatorSet.AffineTransPoint2d(homMat2D, centerY, centerX, out var centerY1, out var centerX1);

//// 转换成物理坐标, 训练的时候x在前面- -！
//HOperatorSet.AffineTransPoint2d(Hommat2DTrans, hv_RealPXRef, hv_RealPYRef, out hv_RealFindX, out hv_RealFindY);