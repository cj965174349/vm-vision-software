using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Communination.PLC;
using Mono.CSharp;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Communacation;
using VM.Start.Dialogs.Views;
using VM.Start.Services;
using VM.Start.Views;
using Enum = System.Enum;

namespace VM.Start.ViewModels
{
    public class ProtocolCommunicationViewModel : NotifyPropertyBase
    {
        #region Prop

        private int _Communication_SelectedIndex;

        public int Communication_SelectedIndex
        {
            get => _Communication_SelectedIndex;
            set
            {
                _Communication_SelectedIndex = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(CurrentCommunication));
            }
        }

        public List<CommunaBase> CommunicationModels =>
            Solution.Ins.EPlcManager.GetList();

        private CommunaBase _currentCommunication;

        public CommunaBase CurrentCommunication
        {
            set
            {
                Set(ref _currentCommunication, value);
                //   _currentCommunication = value;
                RaisePropertyChanged(nameof(DataOperateCommand));
                RaisePropertyChanged(nameof(CommunicationType));

                // RaisePropertyChanged("");
            }
            get => _currentCommunication;
        }

        private Array _CommunicationTypes = Enum.GetValues(typeof(PLCType));

        public Array CommunicationTypes
        {
            get => _CommunicationTypes;
            set => _CommunicationTypes = value;
        }

        private PLCType _CommunicationType = PLCType.ModbusTCP;

        public PLCType CommunicationType
        {
            get => _CommunicationType;
            set
            {
                _CommunicationType = value;
                RaisePropertyChanged();
            }
        }

        #endregion


        public CommandBase ConnectCommand => new CommandBase(async o =>
        {
            if (!(o is CommunaBase communaBase)) return;
            try
            {
                if (!communaBase.IsConnected)
                {
                    // 连接/断开都可能阻塞到超时，绝不能放在界面线程
                    await Task.Run(() => communaBase.Connect());
                }
                else
                {
                    await Task.Run(() => communaBase.DisConnect());
                }
            }
            catch
            {
                // Connect/DisConnect 内部已记录日志，这里只保证界面状态能回弹
            }
            finally
            {
                // OneWay 绑定的开关点下去时本地状态已翻转，连接失败必须强制重发通知拉回真实状态
                communaBase.RaiseConnectedChanged();
                RaisePropertyChanged(nameof(CommunicationModels));
                RaisePropertyChanged(nameof(CurrentCommunication));
            }
        });


        private CommandBase _DataOperateCommand;

        public CommandBase DataOperateCommand
        {
            get
            {
                return _DataOperateCommand ?? (_DataOperateCommand = new CommandBase(
                    (obj) =>
                    {
                        switch (obj)
                        {
                            case "Add":
                                string name = "";
                                switch (CommunicationType)
                                {
                                    case PLCType.ModbusTCP:
                                        Solution.Ins.EPlcManager.Create(CommunicationType, "127.0.0.1", 502);
                                        break;
                                    case PLCType.MelsecMcNet:
                                        Solution.Ins.EPlcManager.Create(CommunicationType, "127.0.0.1", 502);
                                        break;
                                    default:
                                        break;
                                }

                                break;
                            case "Delete":
                                if (CurrentCommunication == null)
                                    return;
                                Solution.Ins.EPlcManager.Delete(CurrentCommunication);

                                break;
                            default:
                                break;
                        }

                        RaisePropertyChanged(nameof(CommunicationModels));
                        
                    }
                ));
            }
        }
        public void Refresh()
        {
            this.RaisePropertyChanged("");
            this.RaisePropertyChanged(nameof(CommunicationModels));
        }
    }
    
}