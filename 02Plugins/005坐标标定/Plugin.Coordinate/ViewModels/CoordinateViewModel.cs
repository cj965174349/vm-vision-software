using EventMgrLib;
using HalconDotNet;
using Plugin.Coordinate.Views;
using System;
using System.ComponentModel;
using System.Linq;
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

namespace Plugin.Coordinate.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        InputImageLink,
        XLink,
        YLink,
        DegLink,
    }

    #endregion

    [Category("坐标标定")]
    [DisplayName("坐标补正")]
    [ModuleImageName("Coordinate")]
    [Serializable]
    public class CoordinateViewModel : ModuleBase
    {
        public override void SetDefaultLink()
        {
            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
            var moduls = VarLinkViewModel.Ins.Modules.LastOrDefault();
            if (moduls == null || moduls.VarModels.Count == 0)
            {
                return;
            }

            var lastModule = Prj.ModuleList.LastOrDefault(m => m.ModuleParam.ModuleName.StartsWith("模板匹配"));
            if (lastModule == null) return;
            InputImageLinkText = $"&{moduls.DisplayName}.{moduls.VarModels[0].Name}";
            HomMat2D = lastModule.HomMat2D;
            
            XLinkText.Text = $"&{lastModule.ModuleParam.ModuleName}.X[0]";
            YLinkText.Text = $"&{lastModule.ModuleParam.ModuleName}.Y[0]";
            DegLinkText.Text = $"&{lastModule.ModuleParam.ModuleName}.Deg[0]";
        }

        public override bool ExeModule()
        {
            if (ModuleParam.ModuleName.StartsWith("坐标补正结束"))
            {
                ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }

            Stopwatch.Restart();
            try
            {
                if (InputImageLinkText == null)
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                GetModeCoord();
                MathCoord.X = double.Parse(GetLinkValue(XLinkText).ToString());
                MathCoord.Y = double.Parse(GetLinkValue(YLinkText).ToString());
                MathCoord.Phi = double.Parse(GetLinkValue(DegLinkText).ToString())/180*Math.PI;
                HOperatorSet.VectorAngleToRigid(ModeCoord.Y, ModeCoord.X, ModeCoord.Phi, MathCoord.Y, MathCoord.X,
                    MathCoord.Phi, out HomMat2D);
                HOperatorSet.VectorAngleToRigid(MathCoord.Y, MathCoord.X, MathCoord.Phi, ModeCoord.Y, ModeCoord.X,
                    ModeCoord.Phi, out HomMat2D_Inverse);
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

        private string _inputImageLinkText;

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
                if (DispImage != null && DispImage.IsInitialized())
                {
                    ExeModule();
                }
            }
        }

        private LinkVarModel _XLinkText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// X链接文本
        /// </summary>
        public LinkVarModel XLinkText
        {
            get => _XLinkText;
            set => Set(ref _XLinkText, value);
        }

        private LinkVarModel _YLinkText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// Y链接文本
        /// </summary>
        public LinkVarModel YLinkText
        {
            get => _YLinkText;
            set => Set(ref _YLinkText, value);
        }

        private LinkVarModel _DegLinkText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// Deg链接文本
        /// </summary>
        public LinkVarModel DegLinkText
        {
            get => _DegLinkText;
            set => Set(ref _DegLinkText, value);
        }

        private bool _ShowCoordinate = true;

        /// <summary>
        /// 显示坐标轴
        /// </summary>
        public bool ShowCoordinate
        {
            get => _ShowCoordinate;
            set => Set(ref _ShowCoordinate, value);
        }

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            if (!(ModuleView is CoordinateView view)) return;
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

            GetDispImage(InputImageLinkText, true);
        }

        [NonSerialized] private CommandBase _executeCommand;

        public CommandBase ExecuteCommand
        {
            get
            {
                if (_executeCommand == null)
                {
                    _executeCommand = new CommandBase((obj) => { ExeModule(); });
                }

                return _executeCommand;
            }
        }

        [NonSerialized] private CommandBase _confirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _confirmCommand ?? (_confirmCommand = new CommandBase((obj) =>
                {
                    if (this.ModuleView is CoordinateView view)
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

        [NonSerialized] private CommandBase _linkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_linkCommand == null)
                {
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
                            case eLinkCommand.XLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},XLink");
                                break;
                            case eLinkCommand.YLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},YLink");
                                break;
                            case eLinkCommand.DegLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},DegLink");
                                break;
                            default:
                                break;
                        }
                    });
                }

                return _linkCommand;
            }
        }

        #endregion

        #region Method

        /// <summary>
        /// 获取模板坐标
        /// </summary>
        private void GetModeCoord()
        {
            var index = Prj.ModuleList.IndexOf(this);
            for (int i = index - 1; i >= 0; i--)
            {
                if (!Prj.ModuleList[i].ModuleParam.ModuleName.StartsWith("模板匹配")) continue;
                ModeCoord = Prj.ModuleList[i].ModeCoord;
                return;
            }
        }

        #endregion
    }
}