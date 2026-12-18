using System.Collections.ObjectModel;
using System.Windows.Documents;
using VM.Start.Common.Helper;
using VM.Start.Services;
using VM.Start.Views;

namespace VM.Start.ViewModels
{
    public  class CommunicationSetViewModel : NotifyPropertyBase
    {
        #region Singleton

        private static readonly CommunicationSetViewModel _instance =
            new CommunicationSetViewModel();
        

        public static CommunicationSetViewModel Ins => _instance;

        #endregion
        
        RequestCommunicationViewModel _requestCommunicationViewModel=new RequestCommunicationViewModel();

        public RequestCommunicationViewModel RequestViewModel
        {
            get => _requestCommunicationViewModel;
            set=>Set(ref _requestCommunicationViewModel,value);
        }

        

        private ProtocolCommunicationViewModel _protocolCommunicationViewModel = new ProtocolCommunicationViewModel();

        public ProtocolCommunicationViewModel ProtocolViewModel
        {
            get => _protocolCommunicationViewModel;
            set=>Set(ref _protocolCommunicationViewModel,value);
        }
        
        private object _activeView = new RequestCommunicationViewModel();
        public object ActiveView
        {
            get => _activeView;
            set => Set(ref _activeView, value);
        }
        
        public ObservableCollection<string> CommunicationList=>new ObservableCollection<string>(new []{"自由通讯","总线通讯"});
        
        private string _selectedCommunication="自由通讯";

        public string SelectedCommunication
        {
            get => _selectedCommunication;
            set=>Set(ref _selectedCommunication,value,()=>SwitchCommand.Execute(value));
        }
        
        

        public CommandBase SwitchCommand => new CommandBase((o =>
        {
            switch (o.ToString())
            {
                case "自由通讯":
                    ActiveView=RequestViewModel;
                    break;
                case "总线通讯":
                    ActiveView=ProtocolViewModel;
                    break;
                    
            }

        }));
        private CommandBase _ConfirmCommand;
        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase(
                    (obj) =>
                    {
                        Solution.Ins.UpdataCommunacation();
                        CommunicationSetView.Ins.Close();
                    }
                ));
            }
        }




        public void Onload()
        {
            RaisePropertyChanged("");
            SwitchCommand.Execute("自由通讯");
        }
        
    }
}
