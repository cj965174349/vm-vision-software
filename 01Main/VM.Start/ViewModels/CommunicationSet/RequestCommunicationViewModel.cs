using System;
using System.Collections.Generic;
using System.Linq;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Communacation;
using VM.Start.Views;

namespace VM.Start.ViewModels
{
    public class RequestCommunicationViewModel : NotifyPropertyBase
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

        public List<ECommunacation> CommunicationModels => EComManageer.GetEcomList().ToList();
        private ECommunacation _currentCommunication;
        public ECommunacation CurrentCommunication
        {
            set
            {
                _currentCommunication = value;
                RaisePropertyChanged(nameof(DataOperateCommand));
                RaisePropertyChanged(nameof(CommunicationType));
                RaisePropertyChanged();
            }
            get => _currentCommunication;
        }
        private Array _CommunicationTypes = Enum.GetValues(typeof(eCommunicationType));

        public Array CommunicationTypes
        {
            get => _CommunicationTypes;
            set => _CommunicationTypes = value;
        }
        private eCommunicationType _CommunicationType = eCommunicationType.TcpClient;

        public eCommunicationType CommunicationType
        {
            get => _CommunicationType;
            set
            {
                _CommunicationType = value;
                RaisePropertyChanged();
            }
        }

        #endregion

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
                                    case eCommunicationType.TcpClient:
                                        name = EComManageer.CreateECom(
                                            eCommunicationType.TcpClient
                                        );
                                        break;
                                    case eCommunicationType.TcpServer:
                                        name = EComManageer.CreateECom(
                                            eCommunicationType.TcpServer
                                        );
                                        break;
                                    case eCommunicationType.COM:
                                        name = EComManageer.CreateECom(eCommunicationType.COM);
                                        break;
                                    case eCommunicationType.UDP:
                                        name = EComManageer.CreateECom(
                                            eCommunicationType.UDP
                                        );
                                        break;
                                    default:
                                        break;
                                }

                                break;
                            case "Delete":
                                if (CurrentCommunication == null)
                                    return;
                                EComManageer.DisConnect(CurrentCommunication.Key);
                                EComManageer.s_ECommunacationDic.Remove(
                                    CurrentCommunication.Key
                                );
                                break;
                            default:
                                break;
                        }
                        RaisePropertyChanged(nameof(CommunicationModels));
                    //    CommunicationSetView.Ins.dg.ItemsSource = CommunicationModels;
                        Communication_SelectedIndex = CommunicationModels.Count - 1;
                    }
                ));
            }
        }
        
        public CommandBase ClearReceiveTextCommand =>
            new CommandBase((o =>
            {
                CurrentCommunication.StopRecStrSignal();
            }));

        public void Refresh()
        {
            this.RaisePropertyChanged("");
        }
    }
}