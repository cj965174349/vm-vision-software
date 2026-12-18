using EventMgrLib;
using Plugin.PLCWrite.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Communination.PLC;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Communacation;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.Services;
using VM.Start.ViewModels;

namespace Plugin.PLCWrite.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        InputImageLink,
        Line1,
        Line2,
    }

    #endregion

    [Category("文件通讯")]
    [DisplayName("PLC写入")]
    [ModuleImageName("PLCWrite")]
    [Serializable]
    public class PlcWriteViewModel : ModuleBase
    {
        public override void SetDefaultLink()
        {
            
        }

        public override bool ExeModule()
        {
            Stopwatch.Restart();
            try
            {
                var plc = Solution.Ins.EPlcManager.Get(CurKey);
                if (plc != null)
                {
                    
                    var VarLength = Vars.Select(x => x.VarType).ToList();
                    var writeVar = Vars.Select(x => Prj.GetParamByName(x.DataAtrr).Value).ToList();
                    foreach (var mVar in Vars)
                    {
                        mVar.DataObj = Prj.GetParamByName(mVar.DataAtrr).Value;
                    }
                    plc.Write(StartAddress,writeVar,VarLength, RegisterArea);
                    ChangeModuleRunStatus(eRunStatus.OK);
                }
                else
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                }

                if (Continue)
                {
                    Prj.ExeModuleName = "";
                }

                return true;
            }
            catch (Exception ex)
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                Logger.GetExceptionMsg(ex);
                return false;
            }
        }

        public bool Continue { get; set; }

        public override void AddOutputParams()
        {
            AddOutputParam("状态", "bool", ModuleParam.Status == eRunStatus.OK ? true : false);
            AddOutputParam("时间", "int", ModuleParam.ElapsedTime);
            foreach (var value in Vars)
            {
                switch (value.VarType)
                {
                    case VarType.Int16:
                        AddOutputParam(value.DataName, "int", value.DataObj);
                        break;
                    case VarType.Int32:
                        AddOutputParam(value.DataName, "int", value.DataObj);
                        break;
                    case VarType.Int64:
                        AddOutputParam(value.DataName, "int", value.DataObj);
                        break;
                    case VarType.Float:
                        AddOutputParam(value.DataName, "double", value.DataObj);
                        break;
                    case VarType.Double:
                        AddOutputParam(value.DataName, "double", value.DataObj);
                        break;
                    case VarType.Bit:
                        // 与 PLC 读取同款问题：位值可能是 int 1/0，原样以 "bool" 输出会被
                        // VarModel 的 bool.TryParse 判失败并改写成 false。
                        AddOutputParam(value.DataName, "bool", ToBool(value.DataObj));
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
        }

        /// <summary>
        /// 位值 → 真正的 bool。写模块的输出参数是"本次写入值的回显"，
        /// 上游若是 int 变量（例如寄存器读出来的 1），直接以 "bool" 输出会变成 false。
        /// </summary>
        private static bool ToBool(object value)
        {
            if (value == null) return false;
            if (value is bool) return (bool)value;

            string text = value as string;
            if (text != null)
            {
                text = text.Trim();
                bool parsed;
                if (bool.TryParse(text, out parsed)) return parsed;
                double number;
                if (double.TryParse(text, out number)) return Math.Abs(number) > 1e-9;
                return false;
            }

            try { return Convert.ToDouble(value) != 0d; }
            catch { return false; }
        }

        #region Prop

        private int _repetitions = 1;

        /// <summary>
        /// 模块执行错误 重复写次数
        /// </summary>
        public int Repetitions
        {
            get => _repetitions;
            set
            {
                _repetitions = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>
        /// 寄存器起始地址
        /// </summary>
        private int _startAddress = 1;

        public int StartAddress
        {
            get => _startAddress;
            set => Set(ref _startAddress, value, () => { RefreshList();});
        }

        /// <summary>
        /// 地址区域代码（1=0x线圈 2=1x离散输入 3=3x保持寄存器 4=4x输入寄存器，0=未设置）。
        /// 这里刻意存 int 而不是枚举：BinaryFormatter 是按字段名匹配的，枚举类型一旦进了方案文件，
        /// 没有该枚举的旧版本打开会 Cannot find type，整份配方都读不进来；
        /// 存 int 则旧版本直接忽略这个多出来的字段，方案仍能双向打开。
        /// </summary>
        private int _registerAreaCode;

        [Browsable(false)]
        public PlcRegisterArea RegisterArea
        {
            get => _registerAreaCode == 0
                ? PlcRegisterArea.HoldingRegister
                : (PlcRegisterArea)_registerAreaCode;
            set => Set(ref _registerAreaCode, (int)value, () => { RefreshList(); });
        }

        /// <summary>
        /// 下拉框选中项：0=0x线圈区 1=1x离散输入区 2=3x保持寄存器区 3=4x输入寄存器区
        /// </summary>
        [Browsable(false)]
        public int RegisterAreaIndex
        {
            get
            {
                switch (RegisterArea)
                {
                    case PlcRegisterArea.Coil: return 0;
                    case PlcRegisterArea.DiscreteInput: return 1;
                    case PlcRegisterArea.InputRegister: return 3;
                    default: return 2;
                }
            }
            set
            {
                RegisterArea = value == 0 ? PlcRegisterArea.Coil
                              : value == 1 ? PlcRegisterArea.DiscreteInput
                              : value == 3 ? PlcRegisterArea.InputRegister
                              : PlcRegisterArea.HoldingRegister;
                RaisePropertyChanged(nameof(RegisterAreaIndex));
                RaisePropertyChanged(nameof(IsBitArea));
            }
        }

        /// <summary>当前区域是否按位寻址（0x 线圈 / 1x 离散输入）</summary>
        [Browsable(false)]
        public bool IsBitArea
        {
            get
            {
                var area = RegisterArea;
                return area == PlcRegisterArea.Coil || area == PlcRegisterArea.DiscreteInput;
            }
        }

        /// <summary>
        /// 备注
        /// </summary>
        private string _remarks;

        public string Remarks
        {
            get => _remarks;
            set => Set(ref _remarks, value);
        }

        /// <summary>
        /// Com口数据,用来显示KEY列表数据源
        /// </summary>
        private List<string> _comKeys;

        public List<string> ComKeys
        {
            get => _comKeys ?? (_comKeys = new List<string>());
            set
            {
                _comKeys = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>
        /// 当前Key
        /// </summary>
        private string _curKey = "";

        public string CurKey
        {
            get => _curKey;
            set => Set(ref _curKey, value);
        }

        private ObservableCollection<EcomData> _vars = new ObservableCollection<EcomData>();

        /// <summary>
        /// 变量
        /// </summary>
        public ObservableCollection<EcomData> Vars
        {
            get => _vars;
            set
            {
                _vars = value;
                RaisePropertyChanged();
            }
        }
        
        

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            ComKeys = Solution.Ins.EPlcManager.GetList().Select(x=>x.Key).ToList();
            if(string.IsNullOrEmpty(CurKey))
            {
                CurKey = ComKeys.FirstOrDefault();
            }
        }

        [NonSerialized] private CommandBase _linkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_linkCommand != null) return _linkCommand;
                //以GUID+类名作为筛选器
                EventMgr.Ins.GetEvent<VarChangedEvent>()
                    .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                _linkCommand = new CommandBase((obj) =>
                {
                    switch (obj)
                    {
                        case PLCDataWriteReadTypeEnum.布尔:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "bool,bool[]");
                            break;
                        case PLCDataWriteReadTypeEnum.整型:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "int,int[]");
                            break;
                        case PLCDataWriteReadTypeEnum.浮点:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");
                            break;
                        case PLCDataWriteReadTypeEnum.字符串:
                            break;
                        default:
                            throw new ArgumentOutOfRangeException();
                    }

                    EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},LinkText");
                });
                return _linkCommand;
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
                    var view = this.ModuleView as PLCWriteView;
                    view?.Close();
                }));
            }
        }


        [NonSerialized] private CommandBase _moveCommand;

        public CommandBase MoveCommand
        {
            get
            {
                return _moveCommand ?? (_moveCommand = new CommandBase((obj) =>
                {
                    if (!(ModuleView is PLCWriteView view)) return;
                    switch (obj)
                    {
                        case "up":
                            if (view.dgv_PlcData.SelectedIndex <= 0 || Vars.Count <= 1) return;
                            Vars.Move(view.dgv_PlcData.SelectedIndex, view.dgv_PlcData.SelectedIndex - 1);
                            var selectedIndex = view.dgv_PlcData.SelectedIndex;
                            RefreshList();
                           view.dgv_PlcData.SelectedIndex = selectedIndex;
                            break;
                        case "down":
                            if (view.dgv_PlcData.SelectedIndex == -1 || Vars.Count <= 1 ||
                                view.dgv_PlcData.SelectedIndex == (Vars.Count - 1)) return;
                            Vars.Move(view.dgv_PlcData.SelectedIndex, view.dgv_PlcData.SelectedIndex + 1);
                             selectedIndex = view.dgv_PlcData.SelectedIndex;
                            RefreshList();
                            view.dgv_PlcData.SelectedIndex = selectedIndex;

                            break;
                        default:
                            break;
                    }
                }));
            }
        }

        [NonSerialized] private CommandBase _DeleteCommand;

        public CommandBase DeleteCommand
        {
            get
            {
                return _DeleteCommand ?? (_DeleteCommand = new CommandBase((obj) =>
                {
                    if (!(ModuleView is PLCWriteView view)) return;
                    if (view.dgv_PlcData.SelectedIndex == -1) return;
                    Vars.RemoveAt(view.dgv_PlcData.SelectedIndex);

                    RefreshList();
                    if (Vars.Any())
                        view.dgv_PlcData.SelectedIndex = 0;
                }));
            }
        }


        private void OnVarChanged(VarChangedEventParamModel obj)
        {
           var plc=    Solution.Ins.EPlcManager.Get(CurKey);
           if(plc==null)
           {
               Logger.AddLog("PLC未连接",eMsgType.Alarm,"",true);
               return;
           }
           var varType=VarType.Int16;
           switch (obj.DataType.ToLower())
           {
               case "bool":
                   varType=VarType.Bit;
                   break;
                case "int":
                   switch (plc.Int_Type)
                   {
                       case VarType.Int16:
                           varType = VarType.Int16;
                           break;
                       case VarType.Int32:
                           varType = VarType.Int32;
                           break;
                       case VarType.Int64:
                           varType = VarType.Int64;
                           break;
                   }
                     break;
                case "double":
                   switch (plc.Float_Type)
                   {
                       case VarType.Float:
                           varType = VarType.Float;
                           break;
                       case VarType.Double:
                           varType = VarType.Double;
                           break;
                   }
                    
                     break;
           }
            switch (obj.SendName.Split(',')[1])
            {
                case "LinkText":
                    var v = GetLinkValue(obj.LinkName);
                    Vars.Add(new EcomData
                    {
                        DataID = 1,
                        DataAtrr = obj.LinkName,
                        DataType = obj.DataType,
                        DataName = obj.Name,
                        VarType = varType,
                        DataObj = 0
                    });
                    RefreshList();
                    //  LinkValue.Text = obj.LinkName;
                    break;
            }
        }

        #endregion

        #region Method
        

        /// <summary>
        /// 刷新DatagridView
        /// </summary>
        public void RefreshList()
        {
            var currentAddress = StartAddress;
            var plc = Solution.Ins.EPlcManager.Get(CurKey);

            foreach (var varItem in Vars)
            {
                if (plc != null) // Connected to PLC
                {
                    varItem.DataID = currentAddress;

                    // 位区域（0x 线圈 / 1x 离散输入）按位寻址：每个变量占 1 位，与数据类型无关
                    if (IsBitArea)
                    {
                        varItem.VarType = VarType.Bit;
                        currentAddress += 1;
                        continue;
                    }

                    if (varItem.DataType.ToLower().Contains("int"))
                    {
                        switch (plc.Int_Type)
                        {
                            case VarType.Int16:
                                varItem.VarType = VarType.Int16;
                                currentAddress += 1;
                                break;
                            case VarType.Int32:
                                varItem.VarType = VarType.Int32;
                                currentAddress += 2;
                                break;
                            case VarType.Int64:
                                varItem.VarType = VarType.Int64;
                                currentAddress += 4;
                                break;
                        }
                    }
                    else if (varItem.DataType.ToLower().Contains("double"))
                    {
                        switch (plc.Float_Type)
                        {
                            case VarType.Float:
                                varItem.VarType = VarType.Float;
                                currentAddress += 2;
                                break;
                            case VarType.Double:
                                varItem.VarType = VarType.Double;
                                currentAddress += 4;
                                break;
                        }
                    }
                    else if (varItem.DataType.ToLower().Contains("bool"))
                    {
                        currentAddress += 1;
                    }
                }
                else // Not connected to PLC
                {
                    varItem.DataID = StartAddress;
                }
            }
            Vars = CloneObject.DeepCopy(Vars);
            RaisePropertyChanged(nameof(Vars));
        }

        #endregion
    }
}