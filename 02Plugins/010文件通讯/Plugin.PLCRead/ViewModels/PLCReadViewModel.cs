using Plugin.PLCRead.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Communination.PLC;
using VM.Start.Attributes;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Communacation;
using VM.Start.Core;
using VM.Start.Services;

namespace Plugin.PLCRead.ViewModels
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
    [DisplayName("PLC读取")]
    [ModuleImageName("PLCRead")]
    [Serializable]
    public class PlcReadViewModel : ModuleBase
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
                  var varLength = _vars.Select(x => x.VarType).ToList();
                    plc.Read(StartAddress,varLength,out var varResult, RegisterArea);
                    if (varResult == null || varResult.Count == 0)
                    {
                        ChangeModuleRunStatus(eRunStatus.NG);
                        Logger.GetExceptionMsg(new Exception("读取失败"));
                        return false;
                    }

                    //解码
                    for (int i = 0; i < varResult.Count; i++)
                    {
                        Vars[i].DataObj = varResult[i];
                    }

                    if (ModuleView is PLCReadView view && !view.IsClosed)
                    {
                        Vars = CloneObject.DeepCopy(Vars);
                    }

                    ChangeModuleRunStatus(eRunStatus.OK);
                }
                else
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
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
                        // 必须转成真正的 bool：通信库读位返回的是 int 1/0（见 VmModbusTcp.ReadCore），
                        // 原样以 "bool" 输出会被 VarModel 的 bool.TryParse("1") 判失败并改写成 false。
                        AddOutputParam(value.DataName, "bool", ToBool(value.DataObj));
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
        }

        /// <summary>
        /// PLC 位值 → 真正的 bool。
        ///
        /// **不加这一步，「拍照触发」这类位变量永远是 false**：通信库读线圈/离散输入时
        /// 返回的是 <c>int 1 / 0</c>（<c>VmModbusTcp.ReadCore</c> 里 <c>varResult.Add(bit ? 1 : 0)</c>），
        /// 而输出参数声明成 "bool"，<c>VarModel.Value</c> setter 会转成文本 "1" 再走
        /// <c>bool.TryParse("1")</c> —— 解析失败 → 值被改写成 false。
        /// 表现：PLC 侧 24060 明明读到 1，变量窗口显示 False，下游【检测值变更】【如果】
        /// 拿到的也是 false，条件永远不成立。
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

        private EcomData _selectedVar;

        public EcomData SelectedVar
        {
            get => _selectedVar;
            set
            {
                _selectedVar = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>
        /// 寄存器起始地址
        /// </summary>
        private int _StartAddress = 1;

        public int StartAddress
        {
            get => _StartAddress;
            set => Set(ref _StartAddress, value);
        }

        /// <summary>
        /// 寄存器区域代码（1=0x线圈 2=1x离散输入 3=3x保持寄存器 4=4x输入寄存器，0=未设置）。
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
            set => Set(ref _registerAreaCode, (int)value);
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

                // 换区域后地址册（DataID）要按新区域的步长重排，否则表格里显示的还是旧地址
                if (_vars != null && _vars.Count > 0) RefreshList();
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
        /// 当前Key
        /// </summary>
        private string _CurKey = "";

        public string CurKey
        {
            get => _CurKey;
            set => Set(ref _CurKey, value);
        }

        /// <summary>
        /// 备注
        /// </summary>
        private string _remarks = "";

        public string Remarks
        {
            get => _remarks;
            set => Set(ref _remarks, value);
        }


        private PLCDataWriteReadTypeEnum _dataType = PLCDataWriteReadTypeEnum.浮点;

        /// <summary>
        /// 指定图像
        /// </summary>
        public PLCDataWriteReadTypeEnum DataType
        {
            get => _dataType;
            set => Set(ref _dataType, value);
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

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            ComKeys = Solution.Ins.EPlcManager.GetList() .Select(x => x.Key).ToList();
            // if (ComKeys != null && ComKeys.Count > 0)
            // {
            //     CurKey = ComKeys[0];
            // }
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
                    var view = ModuleView as PLCReadView;
                    if (view != null)
                    {
                        view.Close();
                    }
                }));
            }
        }

        [NonSerialized] private CommandBase _AddCommand;

        public CommandBase AddCommand
        {
            get
            {
                return _AddCommand ?? (_AddCommand = new CommandBase(obj =>
                {
                    string dataType = obj.ToString();
                    Vars.Add(new EcomData
                    {
                        DataID = 1,
                        DataType = dataType,
                        VarType = VarType.Bit,
                        DataName = "Value" + Vars.Count,
                        DataObj = 0
                    });
                    RefreshList();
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
                    if (!(ModuleView is PLCReadView view)) return;
                    if (view.dgv_PlcData.SelectedIndex == -1) return;
                    Vars.RemoveAt(view.dgv_PlcData.SelectedIndex);
                    RefreshList();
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
                    if (!(ModuleView is PLCReadView view)) return;
                    switch (obj)
                    {
                        case "up":
                            if (view.dgv_PlcData.SelectedIndex <= 0 || Vars.Count <= 1) return;
                            Vars.Move(view.dgv_PlcData.SelectedIndex, view.dgv_PlcData.SelectedIndex - 1);
                            RefreshList();
                            break;
                        case "down":
                            if (view.dgv_PlcData.SelectedIndex == -1 || Vars.Count <= 1 ||
                                view.dgv_PlcData.SelectedIndex == (Vars.Count - 1)) return;
                            Vars.Move(view.dgv_PlcData.SelectedIndex, view.dgv_PlcData.SelectedIndex + 1);
                            RefreshList();
                            break;
                        default:
                            break;
                    }
                }));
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

            RaisePropertyChanged(nameof(Vars));
        }

        #endregion
    }
}