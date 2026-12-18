using Plugin.PLCCommunicate.Views;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Communination.PLC;
using VM.Start.Attributes;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Communacation;
using VM.Start.Communication.PLC.Impl;
using VM.Start.Core;
using VM.Start.Events;

namespace Plugin.PLCCommunicate.ViewModels
{
    [Category("文件通讯")]
    [DisplayName("PLC通讯")]
    [ModuleImageName("PLCCommunicate")]
    [Serializable]
    public class PlcCommunicateViewModel : ModuleBase
    {
        //         ////通讯类型
        public CommunaBase m_Communa;

        public override void SetDefaultLink()
        {
        }

        public override bool ExeModule()
        {
            Stopwatch.Restart();
            try
            {
                var comm = EComManageer.GetECommunacation(CurKey);
                if (comm.PLC == null)
                {
                    ApplyUiConfig();
                }
                if (comm.PLC != null && !comm.PLC.IsConnected)
                {
                    comm.PlcDisConnect();
                    comm.PLC.Connect();
                }
                ChangeModuleRunStatus(  comm.PLC != null && comm.PLC.IsConnected ? eRunStatus.OK : eRunStatus.NG);
                return   comm.PLC.IsConnected;
            }
            catch (Exception ex)
            {
                //运行失败
                ChangeModuleRunStatus(eRunStatus.NG);
                Logger.AddLog($"{Prj.ProjectInfo.ProcessName},{ModuleParam.ModuleName},执行失败,{ex}");
                return false;
            }
        }

        public override void AddOutputParams()
        {
            base.AddOutputParams();
            AddOutputParam("Comm", "Comm", m_Communa);
        }

        #region Prop

        /// <summary>
        /// PLC类型
        /// </summary>
        [field: NonSerialized]
        public Array PlcCommunicationTypes => Enum.GetValues(typeof(PLCType));

        private PLCType _PlcCommunicationType = PLCType.ModbusTCP;

        public PLCType PlcCommunicationType
        {
            get => _PlcCommunicationType;
            set => Set(ref _PlcCommunicationType, value);
        }

        /// <summary>
        /// 数据解析格式
        /// </summary>
        [field: NonSerialized]
        public Array PLCDataFormats => Enum.GetValues(typeof(Communination.PLC.DataFormat));

        private Communination.PLC.DataFormat _PLCDataFormat = DataFormat.CDAB;

        public Communination.PLC.DataFormat PLCDataFormat
        {
            get => _PLCDataFormat;
            set => Set(ref _PLCDataFormat, value);
        }

        /// <summary>
        /// 站号
        /// </summary>
        private int _StationNumber = 1;

        public int StationNumber
        {
            get => _StationNumber;
            set => Set(ref _StationNumber, value);
        }

        /// <summary>
        /// 地址是否从零开始
        /// </summary>
        private bool _AddressStartWithZero = false;

        public bool AddressStartWithZero
        {
            get => _AddressStartWithZero;
            set => Set(ref _AddressStartWithZero, value);
        }

        /// <summary>
        /// 当前Key
        /// </summary>
        private string _CurKey = "";

        public string CurKey
        {
            get => _CurKey;
            set
            {
                Set(ref _CurKey, value, () =>
                {
                    Remarks = EComManageer.GetRemarks(_CurKey);
                    Logger.AddLog("2:" + _CurKey);
                });
            }
        }

        /// <summary>
        /// 备注
        /// </summary>
        private string _Remarks;

        public string Remarks
        {
            get => _Remarks;
            set => Set(ref _Remarks, value);
        }

        /// <summary>
        /// Com口数据,用来显示KEY列表数据源
        /// </summary>
        private List<string> _ComKeys;

        public List<string> ComKeys
        {
            get { return EComManageer.GetKeyList().Select(x => x.Key).ToList(); }
        }

        /// <summary>
        /// PLC int数据长度
        /// </summary>
        private PLCIntDataLengthEnum _IntDataLength = PLCIntDataLengthEnum._32位;

        public PLCIntDataLengthEnum IntDataLength
        {
            get => _IntDataLength;
            set => Set(ref _IntDataLength, value);
        }

        /// <summary>
        /// PLC double数据长度
        /// </summary>
        private PLCDoubleDataLengthEnum _DoubleDataLength = PLCDoubleDataLengthEnum._32位;

        public PLCDoubleDataLengthEnum DoubleDataLength
        {
            get => _DoubleDataLength;
            set => Set(ref _DoubleDataLength, value);
        }

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
        }

        [NonSerialized] private CommandBase _ExecuteCommand;

        public CommandBase ExecuteCommand
        {
            get
            {
                return _ExecuteCommand ?? (_ExecuteCommand = new CommandBase((obj) =>
                {
                    EComManageer.DisConnect(CurKey);
                    EComManageer.Connect(CurKey);
                    ExeModule();
                }));
            }
        }

        [NonSerialized] private CommandBase _ConfirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase((obj) =>
                {
                    var view = this.ModuleView as PLCCommunicateView;
                    if (view == null) return;
                    EComManageer.DisConnect(CurKey);
                    ApplyUiConfig();
                    EComManageer.Connect(CurKey);
                    view.Close();
                }));
            }
        }

        private void ApplyUiConfig()
        {
            var comm = EComManageer.GetECommunacation(CurKey);
            if (CurKey == "")
            {
                ChangeModuleRunStatus(eRunStatus.NG);
            }

            switch (PlcCommunicationType)
            {
                case PLCType.ModbusTCP:
                    m_Communa = new VmModbusTcp(PlcCommunicationType, comm);
                    break;
                case PLCType.ModbusRtu:
                    // m_Communa = new CommunaBase(PlcCommunicationType, comm);
                    break;
                case PLCType.MelsecMcNet:
                    m_Communa = new VmMcNet(PlcCommunicationType, comm);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }

            m_Communa.format = PLCDataFormat; //解码格式

            m_Communa.SlaveAddress = Convert.ToInt32(StationNumber); //从站地址

            m_Communa.Int_Type = IntDataLength == PLCIntDataLengthEnum._32位 ? VarType.Int32 :
                IntDataLength == PLCIntDataLengthEnum._16位 ? VarType.Int16 : VarType.Int64; //Int变量类型

            m_Communa.Float_Type =
                DoubleDataLength == PLCDoubleDataLengthEnum._32位
                    ? VarType.Float
                    : VarType.Double; //Float变量类型  
            // comm.PlcDisConnect();
            // comm?.PLC?.DisConnect();
            comm.PLC = m_Communa;
        }

        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                default:
                    break;
            }
        }

        #endregion
    }
}