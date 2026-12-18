using EventMgrLib;
using Plugin.DiplayData.Model;
using Plugin.DiplayData.Views;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.ViewModels;
using VM.Start.Views.Dock;

namespace Plugin.DiplayData.ViewModels
{
    #region enum
    public enum eLinkCommand
    {
        DispContentLink,
        StatusLink,
        InputImageLink,
        XPos,
        YPos
    }
    #endregion
    [Category("图像处理")]
    [DisplayName("数据显示")]
    [ModuleImageName("DisplayData")]
    [Serializable]
    public class DisplayDataViewModel : ModuleBase
    {
        public override void SetDefaultLink()
        {
            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
            var moduls = VarLinkViewModel.Ins.Modules.LastOrDefault();
            if (moduls==null || moduls.VarModels.Count==0)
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
                if (InputImageLinkText == null)
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }
                GetDispImage(InputImageLinkText,false);
                if (DispImage != null && DispImage.IsInitialized() && TextModels.Count>0)
                {
                    foreach (var t in TextModels)
                    {
                        var xPos= Convert.ToInt32( GetLinkValue( t.XPosLink));
                        var yPos= Convert.ToInt32( GetLinkValue( t.YPosLink));

                        var varModStatusLink = Prj.GetParamByName(t.StatusLink);
                        if (varModStatusLink == null)
                        {
                            ChangeModuleRunStatus(eRunStatus.NG);
                            return false;
                        }
                        var color = bool.Parse(varModStatusLink.Value.ToString()) ? "green" : "red";
                        var dispText = "";
                        if (t.DispContent.StartsWith("&"))
                        {
                            var varModDispContent = Prj.GetParamByName(t.DispContent);
                            if (varModDispContent == null)
                            {
                                ChangeModuleRunStatus(eRunStatus.NG);
                                return false;
                            }
                            if (varModDispContent.DataType == "bool")
                            {
                                dispText = bool.Parse(varModDispContent.Value.ToString()) ? OK_Label : NG_Label;
                            }
                            else
                            {
                                dispText = varModDispContent.Value is double value ? Math.Round(value, DecimalPlaces).ToString() : varModDispContent.Value.ToString();
                            }
                        }
                        else
                        {
                            dispText = t.DispContent;
                        }
                        var view = ModuleView as DisplayDataView;
                        VMHWindowControl window;
                        if (view == null || view.IsClosed)
                        {
                            window = ViewDic.GetView(DispViewID);
                        }
                        else
                        {
                            window = view.mWindowH;
                        }
                        string showText = t.Prefix + dispText + t.Suffix;
                        window.WindowH.DispText(new HText(color, showText, xPos, yPos, FontSize));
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
        #region Prop
        public ObservableCollection<TextModel> TextModels { get; set; } = new ObservableCollection<TextModel>();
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

        private TextModel _SelectedText = new TextModel();
        /// <summary>
        /// 选中的文本
        /// </summary>
        public TextModel SelectedText
        {
            get => _SelectedText;
            set => Set(ref _SelectedText, value);
        }
        private int _DecimalPlaces=3;
        /// <summary>
        /// 小数位数
        /// </summary>
        public int DecimalPlaces
        {
            get => _DecimalPlaces;
            set => Set(ref _DecimalPlaces, value);
        }
        private int _FontSize=25;
        /// <summary>
        /// 文字大小
        /// </summary>
        public int FontSize
        {
            get => _FontSize;
            set => Set(ref _FontSize, value);
        }
        private string _OK_Label="OK";
        /// <summary>
        /// OK标记
        /// </summary>
        public string OK_Label
        {
            get => _OK_Label;
            set => Set(ref _OK_Label, value);
        }
        private string _NG_Label = "NG";
        /// <summary>
        /// NG标记
        /// </summary>
        public string NG_Label
        {
            get => _NG_Label;
            set => Set(ref _NG_Label, value);
        }
        private bool _IsBlod = true;
        /// <summary>
        /// 粗体显示
        /// </summary>
        public bool IsBlod
        {
            get => _IsBlod;
            set => Set(ref _IsBlod, value);
        }

        #endregion

        #region Command
        public override void Loaded()
        {
            base.Loaded();
            var view = ModuleView as DisplayDataView;
            if (view != null)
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
                GetDispImage(InputImageLinkText,true);
            }
        }
        [NonSerialized]
        private CommandBase _ExecuteCommand;
        public CommandBase ExecuteCommand
        {
            get
            {
                if (_ExecuteCommand == null)
                {
                    _ExecuteCommand = new CommandBase((obj) =>
                    {
                        ExeModule();
                    });
                }
                return _ExecuteCommand;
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
                        var view = this.ModuleView as DisplayDataView;
                        if (view != null)
                        {
                            view.Close();
                        }
                    });
                }
                return _ConfirmCommand;
            }
        }
        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "InputImageLink":
                    InputImageLinkText = obj.LinkName;
                    break;
                case "StatusLink":
                    SelectedText.StatusLink = obj.LinkName;
                    break;
                case "DispContent":
                    SelectedText.DispContent = obj.LinkName;
                    break;
                case "XPos":
                    SelectedText.XPosLink = obj.LinkName;
                    break;
                case "YPos":
                    SelectedText.YPosLink = obj.LinkName;
                    break;
                default:
                    break;
            }
        }
        [NonSerialized]
        private CommandBase _LinkCommand;
        public CommandBase LinkCommand
        {
            get
            {
                if (_LinkCommand == null)
                {
                    //以GUID+类名作为筛选器
                    EventMgr.Ins.GetEvent<VarChangedEvent>().Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                    _LinkCommand = new CommandBase((obj) =>
                    {
                        eLinkCommand linkCommand = (eLinkCommand)obj;
                        switch (linkCommand)
                        {
                            case eLinkCommand.DispContentLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "bool,string,double,int,bool[],string[],double[],int[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},DispContent");
                                break;
                            case eLinkCommand.StatusLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "bool");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},StatusLink");
                                break;
                            case eLinkCommand.InputImageLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},InputImageLink");
                                break;
                            case eLinkCommand.XPos:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "int,double,int[],double[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},XPos");
                                break;
                            case eLinkCommand.YPos:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "int,double,int[],double[]");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},YPos");
                                break;
                            default:
                                break;
                        }

                    });
                }
                return _LinkCommand;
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
                                TextModels.Add(new TextModel()
                                {
                                    ID = TextModels.Count + 1,
                                });
                                break;
                            case "Delete":
                                if (SelectedText == null) return;
                                TextModels.Remove(SelectedText);
                                break;
                            case "Modify":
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

        #endregion

    }

}
