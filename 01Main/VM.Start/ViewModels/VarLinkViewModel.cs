using System.Collections.ObjectModel;
using EventMgrLib;
using VM.Start.Common.Helper;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.Views;

namespace VM.Start.ViewModels
{
    public class VarLinkViewModel : NotifyPropertyBase
    {
        #region Singleton

        private static readonly VarLinkViewModel _instance = new VarLinkViewModel();

        private VarLinkViewModel()
        {
            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Subscribe(OnOpenVarLinkViewEvent);
        }
        public static VarLinkViewModel Ins => _instance;

        #endregion

        #region Prop
        public ObservableCollection<ModuleList> Modules { get; set; } = new ObservableCollection<ModuleList>();
        public int ModuleIndex { get; set; }
        public VarModel Var { get; set; } = new VarModel();
        public VarChangedEventParamModel VarChangedEventParam { get; set; } = new VarChangedEventParamModel();
        #endregion

        #region Command

        private CommandBase _ActivatedCommand;
        public CommandBase ActivatedCommand
        {
            get
            {
                return _ActivatedCommand ?? (_ActivatedCommand = new CommandBase((obj) =>
                {
                    if (VarLinkView.Ins.IsClosed)
                    {
                        VarLinkView.Ins.IsClosed = false;
                    }
                }));
            }
        }
        private CommandBase _ConfirmCommand;
        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase((obj) =>
                {
                    if (ModuleIndex == -1 || Var?.Name == null) return;
                    string linkName = $"&{Modules[ModuleIndex].DisplayName}.{Var.Name}";
                    VarChangedEventParam.LinkName = linkName;
                    VarChangedEventParam.Name = Var.Name;
                    VarChangedEventParam.DataType = Var.DataType;
                    EventMgr.Ins.GetEvent<VarChangedEvent>().Publish(VarChangedEventParam);
                    VarLinkView.Ins.Close();
                }));
            }
        }
        #endregion

        #region Method
        private void OnOpenVarLinkViewEvent(string sendName)
        {
            VarChangedEventParam.SendName = sendName;
            string[] strings = sendName.Split(',');
            if (strings.Length>=3)
            {
                VarChangedEventParam.IsAdd = strings[2] == "IsAdd";
            }
            else
            {
                VarChangedEventParam.IsAdd = false;
            }
            VarLinkView.Ins.ModuleListSelectFirst();
            VarLinkView.Ins.ShowDialog();

        }
        #endregion
    }
}
