using System;
using EventMgrLib;
using HalconDotNet;
using VM.Start.Common;
using VM.Start.Common.Helper;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.ViewModels;

namespace Plugin.DipTool.ViewModels
{
    public partial class DipToolViewModel
    {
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
                        case eLinkCommand.JIA_ZHUA_HAOLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "int,int[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},JIA_ZHUA_HAOLINK");
                            break;
                        case eLinkCommand.KW_JIAN_GELINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "int,int[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},KW_JIAN_GELINK");
                            break;
                        case eLinkCommand.JIA_ZHUA_SHULINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "int,int[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},JIA_ZHUA_SHULINK");
                            break;
                        case eLinkCommand.CJPCLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "int,int[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CJPCLINK");
                            break;
                        case eLinkCommand.FPXXLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},FPXXLINK");
                            break;
                        case eLinkCommand.X1DWLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},X1DWLINK");
                            break;
                        case eLinkCommand.YDDWLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},YDDWLINK");
                            break;
                        case eLinkCommand.M1CLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},M1CLINK");
                            break;
                        case eLinkCommand.M2CLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},M2CLINK");
                            break;
                        case eLinkCommand.M1LINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},M1LINK");
                            break;
                        case eLinkCommand.M2LINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},M2LINK");
                            break;
                        case eLinkCommand.LLDWLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},LLDWLINK");
                            break;
                        case eLinkCommand.ROTBOTCALXLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "float,float[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},ROTBOTCALXLINK");
                            break;
                        case eLinkCommand.ROTBOTCALYLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "float,float[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},ROTBOTCALYLINK");
                            break;
                        case eLinkCommand.CAL_CXLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "float,float[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CAL_CXLINK");
                            break;
                        case eLinkCommand.CAL_CYLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "float,float[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CAL_CYLINK");
                            break;
                        case eLinkCommand.FPWZXLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},FPWZXLINK");
                            break;
                        case eLinkCommand.XLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},XLINK");
                            break;
                        case eLinkCommand.YLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},YLINK");
                            break;
                        case eLinkCommand.CLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CLINK");
                            break;
                        case eLinkCommand.MAX_OFFSET_LINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>()
                                .Publish($"{ModuleGuid},{nameof(MaxOffsetTextLink)}");
                            break;
                        case eLinkCommand.X_OFFSET_LINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>()
                                .Publish($"{ModuleGuid},{nameof(XOffsetLinkOffsetText)}");
                            break;
                        case eLinkCommand.Y_OFFSET_LINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>()
                                .Publish($"{ModuleGuid},{nameof(YOffsetLinkOffsetText)}");
                            break;
                        default:
                            break;
                    }
                });

                return _LinkCommand;
            }
        }

        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "InputImageLink":
                    InputImageLinkText = obj.LinkName;
                    break;
                case "JIA_ZHUA_HAOLINK":
                    JIA_ZHUA_HAOLINKText.Text = obj.LinkName;
                    break;
                case "KW_JIAN_GELINK":
                    KW_JIAN_GELINKText.Text = obj.LinkName;
                    break;
                case "JIA_ZHUA_SHULINK":
                    JIA_ZHUA_SHULINKText.Text = obj.LinkName;
                    break;
                case "CJPCLINK":
                    CJPCLINKText.Text = obj.LinkName;
                    break;
                case "FPXXLINK":
                    FPXXLINKText.Text = obj.LinkName;
                    break;
                case "X1DWLINK":
                    X1DWLINKText.Text = obj.LinkName;
                    break;
                case "YDDWLINK":
                    YDDWLINKText.Text = obj.LinkName;
                    break;
                case "M1CLINK":
                    M1CLINKText.Text = obj.LinkName;
                    break;
                case "M2CLINK":
                    M2CLINKText.Text = obj.LinkName;
                    break;
                case "M1LINK":
                    M1LINKText.Text = obj.LinkName;
                    break;
                case "M2LINK":
                    M2LINKText.Text = obj.LinkName;
                    break;
                case "LLDWLINK":
                    LLDWLINKText.Text = obj.LinkName;
                    break;
                case "ROTBOTCALXLINK":
                    ROTBOTCALXLINKText.Text = obj.LinkName;
                    break;
                case "ROTBOTCALYLINK":
                    ROTBOTCALYLINKText.Text = obj.LinkName;
                    break;
                case "CAL_CXLINK":
                    CAL_CXLINKText.Text = obj.LinkName;
                    break;
                case "CAL_CYLINK":
                    CAL_CYLINKText.Text = obj.LinkName;
                    break;
                case "FPWZXLINK":
                    FPWZXLINKText.Text = obj.LinkName;
                    break;
                case "XLINK":
                    XLINKText.Text = obj.LinkName;
                    break;

                case "YLINK":
                    YLINKText.Text = obj.LinkName;
                    break;
                case "CLINK":
                    CLINKText.Text = obj.LinkName;
                    break;
                case nameof(MaxOffsetTextLink):
                    MaxOffsetTextLink.Text = obj.LinkName;
                    break;
                case nameof(XOffsetLinkOffsetText):
                    XOffsetLinkOffsetText.Text = obj.LinkName;
                    break;
                case nameof(YOffsetLinkOffsetText):
                    YOffsetLinkOffsetText.Text = obj.LinkName;
                    break;
                default:
                    break;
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

        private LinkVarModel _JIA_ZHUA_HAOLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 夹爪号链接文本
        /// </summary>
        public LinkVarModel JIA_ZHUA_HAOLINKText
        {
            get => _JIA_ZHUA_HAOLINKText;
            set
            {
                Set(ref _JIA_ZHUA_HAOLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _KW_JIAN_GELINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 孔位间隔链接文本
        /// </summary>
        public LinkVarModel KW_JIAN_GELINKText
        {
            get => _KW_JIAN_GELINKText;
            set
            {
                Set(ref _KW_JIAN_GELINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _JIA_ZHUA_SHULINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 夹爪数链接文本
        /// </summary>
        public LinkVarModel JIA_ZHUA_SHULINKText
        {
            get => _JIA_ZHUA_SHULINKText;
            set
            {
                Set(ref _JIA_ZHUA_SHULINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _CJPCLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 插件批次链接文本
        /// </summary>
        public LinkVarModel CJPCLINKText
        {
            get => _CJPCLINKText;
            set { Set(ref _CJPCLINKText, value); }
        }

        private LinkVarModel _FPXXLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 飞拍信息链接文本
        /// </summary>
        public LinkVarModel FPXXLINKText
        {
            get => _FPXXLINKText;
            set { Set(ref _FPXXLINKText, value); }
        }

        private LinkVarModel _X1DWLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// X1相机对位链接文本
        /// </summary>
        public LinkVarModel X1DWLINKText
        {
            get => _X1DWLINKText;
            set { Set(ref _X1DWLINKText, value); }
        }

        private LinkVarModel _YDDWLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 移动对位链接文本
        /// </summary>
        public LinkVarModel YDDWLINKText
        {
            get => _YDDWLINKText;
            set { Set(ref _YDDWLINKText, value); }
        }

        private LinkVarModel _M1CLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 基准板mark1点坐标链接文本
        /// </summary>
        public LinkVarModel M1CLINKText
        {
            get => _M1CLINKText;
            set { Set(ref _M1CLINKText, value); }
        }

        private LinkVarModel _M2CLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 基准板mark2点坐标链接文本
        /// </summary>
        public LinkVarModel M2CLINKText
        {
            get => _M2CLINKText;
            set { Set(ref _M2CLINKText, value); }
        }

        private LinkVarModel _M1LINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 移动拍照mark点坐标X链接文本
        /// </summary>
        public LinkVarModel M1LINKText
        {
            get => _M1LINKText;
            set { Set(ref _M1LINKText, value); }
        }

        private LinkVarModel _M2LINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 移动拍照mark2点坐标链接文本
        /// </summary>
        public LinkVarModel M2LINKText
        {
            get => _M2LINKText;
            set { Set(ref _M2LINKText, value); }
        }

        private LinkVarModel _LLDWLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 基准板录入孔位坐标链接文本
        /// </summary>
        public LinkVarModel LLDWLINKText
        {
            get => _LLDWLINKText;
            set => Set(ref _LLDWLINKText, value);
        }

        private LinkVarModel _ROTBOTCALXLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 标定旋转时的机械坐标X链接文本
        /// </summary>
        public LinkVarModel ROTBOTCALXLINKText
        {
            get => _ROTBOTCALXLINKText;
            set => Set(ref _ROTBOTCALXLINKText, value);
        }

        private LinkVarModel _ROTBOTCALYLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 标定旋转时的机械坐标Y链接文本
        /// </summary>
        public LinkVarModel ROTBOTCALYLINKText
        {
            get => _ROTBOTCALYLINKText;
            set => Set(ref _ROTBOTCALYLINKText, value);
        }

        private LinkVarModel _CAL_CXLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 标定中心X链接文本
        /// </summary>
        public LinkVarModel CAL_CXLINKText
        {
            get => _CAL_CXLINKText;
            set => Set(ref _CAL_CXLINKText, value);
        }

        private LinkVarModel _CAL_CYLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 标定中心Y链接文本
        /// </summary>
        public LinkVarModel CAL_CYLINKText
        {
            get => _CAL_CYLINKText;
            set => Set(ref _CAL_CYLINKText, value);
        }

        private LinkVarModel _FPWZXLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 飞拍位置X链接文本
        /// </summary>
        public LinkVarModel FPWZXLINKText
        {
            get => _FPWZXLINKText;
            set => Set(ref _FPWZXLINKText, value);
        }

        private LinkVarModel _XLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 模板匹配X链接文本
        /// </summary>
        public LinkVarModel XLINKText
        {
            get => _XLINKText ?? (_XLINKText = new LinkVarModel() { Value = 0 });
            set => Set(ref _XLINKText, value);
        }


        private LinkVarModel _YLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 模板匹配Y链接文本
        /// </summary>
        public LinkVarModel YLINKText
        {
            get => _YLINKText ?? (_YLINKText = new LinkVarModel() { Value = 0 });
            set => Set(ref _YLINKText, value);
        }

        private LinkVarModel _yOffsetLink = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 模板匹配Y链接文本
        /// </summary>
        public LinkVarModel YOffsetLinkOffsetText
        {
            get => _yOffsetLink ?? (_yOffsetLink = new LinkVarModel() { Value = 0 });
            set => Set(ref _yOffsetLink, value);
        }

        private LinkVarModel _xOffsetLink = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 模板匹配Y链接文本
        /// </summary>
        public LinkVarModel XOffsetLinkOffsetText
        {
            get => _xOffsetLink ?? (_xOffsetLink = new LinkVarModel() { Value = 0 });
            set => Set(ref _xOffsetLink, value);
        }


        private LinkVarModel _maxOffset = new LinkVarModel() { Value = 0 };

        public LinkVarModel MaxOffsetTextLink
        {
            get => _maxOffset ?? (_maxOffset = new LinkVarModel() { Value = 0 });
            set => Set(ref _maxOffset, value);
        }


        private LinkVarModel _CLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 模板匹配旋转链接文本
        /// </summary>
        public LinkVarModel CLINKText
        {
            get => _CLINKText ?? (_CLINKText = new LinkVarModel() { Value = 0 });
            set => Set(ref _CLINKText, value);
        }

        private string _Hommat2DFilePath = "数据链接";

        public string Hommat2DFilePath
        {
            get => _Hommat2DFilePath;
            set { Set(ref _Hommat2DFilePath, value, () => { LoadCalibTuple(); }); }
        }

        private HTuple _Hommat2DTrans = new HTuple();

        public HTuple Hommat2DTrans
        {
            get => _Hommat2DTrans;
            set => _Hommat2DTrans = value;
        }
        
        
        private string _CoordinateFilePath = "";

        public string CoordinateFilePath
        {
            get => _CoordinateFilePath;
            set => Set(ref _CoordinateFilePath, value);
        }


        public double ImageCenterX { get; set; }
        public double ImageCenterY { get; set; }

        public double CurrentRotateCenterX { get; set; }
        public double CurrentRotateCenterY { get; set; }

        private bool _isMatchPoints = false;

        public bool IsMatchPoints
        {
            get => _isMatchPoints;
            set => Set(ref _isMatchPoints, value);
        }

        private bool _isMatchPoints1 = false;

        public bool IsMatchPoints1
        {
            get => _isMatchPoints1;
            set => Set(ref _isMatchPoints1, value);
        }

        private bool _texttest = false;

        public bool TextTest
        {
            get => _texttest;
            set => Set(ref _texttest, value);
        }
        #endregion
    }
}