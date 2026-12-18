using EventMgrLib;
using HalconDotNet;
using Plugin.TransPoints.Views;
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using VM.Halcon;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.ViewModels;

namespace Plugin.TransPoints.ViewModels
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
    [DisplayName("模板偏移量")]
    [ModuleImageName("TransPoints")]
    [Serializable]
    public class TransPointsViewModel : ModuleBase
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
            var index = Prj.ModuleList.IndexOf(this);
            for (int i = index - 1; i >= 0; i--)
            {
                if (!Prj.ModuleList[i].ModuleParam.ModuleName.StartsWith("模板匹配")) continue;
                HomMat2D = Prj.ModuleList[i].HomMat2D;
                if(string.IsNullOrEmpty( XLinkText.Text))
                {
                    XLinkText.Text = $"&{Prj.ModuleList[i].ModuleParam.ModuleName}.X[0]";
                    YLinkText.Text = $"&{Prj.ModuleList[i].ModuleParam.ModuleName}.Y[0]";
                    DegLinkText.Text = $"&{Prj.ModuleList[i].ModuleParam.ModuleName}.Deg[0]"; 
                }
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
            
            Stopwatch.Restart();
            if (!LoadCalibTuple())
            {
                return false;
            }
            if (Hommat2DTrans.Length == 0) return false;
            if ((EnableRotateCenter) && (CenterX == -999) || (CenterY == -999)) return false;
            HTuple hvRealFindXw;
            try
            {
                if (InputImageLinkText == null)
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }
                GetDispImage(InputImageLinkText);
                if (DispImage == null || !DispImage.IsInitialized())
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                GetModeCoord();
                MathCoord.X = double.Parse(GetLinkValue(XLinkText).ToString());
                MathCoord.Y = double.Parse(GetLinkValue(YLinkText).ToString());
                MathCoord.Phi =  double.Parse(GetLinkValue(DegLinkText).ToString())/180*Math.PI;
                HTuple hvRealXRef;
                HTuple hvRealYRef;
                HTuple hvRealFindYw;
                if (!EnableRotateCenter)
                {
                    HOperatorSet.AffineTransPoint2d(Hommat2DTrans,
                        ModeCoord.Y, ModeCoord.X,
                        out hvRealYRef, out hvRealXRef);
                    HOperatorSet.AffineTransPoint2d(Hommat2DTrans,
                        MathCoord.Y, MathCoord.X,
                        out hvRealFindYw, out hvRealFindXw);
                    OffsetX = -(hvRealXRef.D - hvRealFindXw.D);
                    OffsetY = -(hvRealYRef.D - hvRealFindYw.D);
                    OffsetR = -(ModeCoord.Phi - MathCoord.Phi);
                    
                    // 图像的中心点
                    HOperatorSet.AreaCenter(DispImage, out var hvArea, out var hvRow, out var hvColumn);
                    // 图像中心转换成机械坐标
                    HOperatorSet.AffineTransPoint2d(Hommat2DTrans, hvRow, hvColumn, out hvRow, out hvColumn);
                    
                    ImageCenterX = hvColumn.D;
                    ImageCenterY = hvRow.D;
                    
                    SelectionCordX = hvRealFindXw.D;
                    SelectionCordY = hvRealFindYw.D;
                    
                }
                else
                {
                    HTuple hommat2dRotate = new HTuple();
                    hommat2dRotate.Dispose();
                    // 模板旋转
                    HOperatorSet.HomMat2dIdentity(out hommat2dRotate);
                    HOperatorSet.HomMat2dRotate(hommat2dRotate, -(ModeCoord.Phi - MathCoord.Phi), CenterY, CenterX,
                        out hommat2dRotate);
                    // 求模板旋转后的点的位置
                    HOperatorSet.AffineTransPoint2d(hommat2dRotate, ModeCoord.Y, ModeCoord.X, out hvRealYRef,
                        out hvRealXRef);

                    // 生成平移矩阵
                    HOperatorSet.VectorAngleToRigid(hvRealYRef, hvRealXRef, 0, MathCoord.Y, MathCoord.X, 0,
                        out var homMatTransfer);
                    // 计算匹配点转换到模板角度的位置
                    HOperatorSet.AffineTransPoint2d(homMatTransfer, ModeCoord.Y, ModeCoord.X, out var hvSelectionCoordY, out var hvSelectionCoordX);
                    HOperatorSet.AffineTransPoint2d(Hommat2DTrans,hvSelectionCoordY,hvSelectionCoordX,out var hvSelectionCoordYw,out var hvSelectionCoordXw);
                    SelectionCordX = hvSelectionCoordXw.D;
                    SelectionCordY = hvSelectionCoordYw.D;
                    // 计算匹配点的旋转中
                    HOperatorSet.AffineTransPoint2d(homMatTransfer,CenterY,CenterX,out var hvCenterYw,out var hvCenterXw);
                    HOperatorSet.AffineTransPoint2d(Hommat2DTrans,hvCenterYw,hvCenterXw,out hvCenterYw,out hvCenterXw);
                    CurrentRotateCenterX = hvCenterXw.D;
                    CurrentRotateCenterY = hvCenterYw.D;
                    
                    // 图像的中心点
                    HOperatorSet.AreaCenter(DispImage, out var hvArea, out var hvRow, out var hvColumn);
                    // 图像中心转换成机械坐标
                    HOperatorSet.AffineTransPoint2d(Hommat2DTrans, hvRow, hvColumn, out var hvRowW, out var hvColumnW);
                    
                    ImageCenterX = hvColumnW.D;
                    ImageCenterY = hvRowW.D;
                    
                    // 与模板的偏差转成机械坐标
                    HOperatorSet.AffineTransPoint2d(Hommat2DTrans, hvRealYRef, hvRealXRef, out var hvRealYRefW,
                        out var hvRealXRefW);
                    HOperatorSet.AffineTransPoint2d(Hommat2DTrans, MathCoord.Y, MathCoord.X, out hvRealFindYw,
                        out hvRealFindXw);


                    hommat2dRotate.Dispose();
                    OffsetX = Math.Round(-(hvRealXRefW.D - hvRealFindXw.D), 2);
                    OffsetY = Math.Round(-(hvRealYRefW.D - hvRealFindYw.D), 2);
                    OffsetR = Math.Round(-(ModeCoord.Phi - MathCoord.Phi), 2);
                }

                hvRealXRef.Dispose();
                hvRealYRef.Dispose();
                hvRealFindXw.Dispose();
                hvRealFindYw.Dispose();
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

        public double ImageCenterX { get; set; }
        public double ImageCenterY { get; set; }
        
        public double CurrentRotateCenterX { get; set; }
        public double CurrentRotateCenterY { get; set; }
        public double SelectionCordX { get; set; }
        public double SelectionCordY { get; set; }


        private bool _EnableRotateCenter = false;

        public bool EnableRotateCenter
        {
            get => _EnableRotateCenter;
            set => _EnableRotateCenter = value;
        }

        private double _OffsetX;

        public double OffsetX
        {
            get => _OffsetX;
            set => _OffsetX = value;
        }

        private double _OffsetY;

        public double OffsetY
        {
            get => _OffsetY;
            set => _OffsetY = value;
        }

        private double _OffsetR;

        public double OffsetR
        {
            get => _OffsetR;
            set => _OffsetR = value;
        }

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            if (!(ModuleView is TransPointsView view)) return;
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

        [NonSerialized] private CommandBase _ExecuteCommand;

        public CommandBase ExecuteCommand
        {
            get { return _ExecuteCommand ?? (_ExecuteCommand = new CommandBase((obj) => { ExeModule(); })); }
        }

        [NonSerialized] private CommandBase _ConfirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase((obj) =>
                {
                    if (this.ModuleView is TransPointsView view)
                    {
                        view.Close();
                    }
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
                if (_LinkCommand != null) return _LinkCommand;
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

                return _LinkCommand;
            }
        }

        public override void AddOutputParams()
        {
            HTuple deg = new HTuple();
            deg.Dispose();
            HOperatorSet.TupleDeg(OffsetR, out deg);
            MathCoord.Phi = deg.D;
            base.AddOutputParams();
            AddOutputParam("模板偏移X", "double", OffsetX);
            AddOutputParam("模板偏移Y", "double", OffsetY);
            AddOutputParam("模板偏移R", "double", MathCoord.Phi);
            AddOutputParam("中心点X", "double", ImageCenterX);
            AddOutputParam("中心点Y", "double", ImageCenterY);           
            AddOutputParam("输入点X", "double", SelectionCordX);
            AddOutputParam("输入点Y", "double", SelectionCordY);                
            AddOutputParam("中心点偏移X", "double", ImageCenterX-SelectionCordX);
            AddOutputParam("中心点偏移Y", "double", ImageCenterY-SelectionCordY);
            AddOutputParam("旋转轴中心偏移X","double",ImageCenterX-CurrentRotateCenterX);
            AddOutputParam("旋转轴中心偏移Y","double",ImageCenterY-CurrentRotateCenterY);
            deg.Dispose();
        }

        [NonSerialized] private CommandBase _OpenFileCommand;

        public CommandBase OpenFileCommand
        {
            get
            {
                return _OpenFileCommand ?? (_OpenFileCommand = new CommandBase((obj) =>
                {
                    var op = new OpenFileDialog();
                    op.Filter = "标定结果文件(*.tup)|*.tup";
                    if (op.ShowDialog() != DialogResult.OK) return;
                    Hommat2DFilePath = op.FileName;
                    LoadCalibTuple();
                }));
            }
        }

        private bool LoadCalibTuple()
        {
            // 判断文件是否存在
            if (!File.Exists(Hommat2DFilePath))
            {
                Logger.AddLog($"标定结果文件{Hommat2DFilePath}不存在！");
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
            var index = Prj.ModuleList.IndexOf(this);
            for (var i = index - 1; i >= 0; i--)
            {
                if (!Prj.ModuleList[i].ModuleParam.ModuleName.StartsWith("模板匹配")) continue;
                ModeCoord = Prj.ModuleList[i].ModeCoord;
                return;
            }
        }

        #endregion
    }
}