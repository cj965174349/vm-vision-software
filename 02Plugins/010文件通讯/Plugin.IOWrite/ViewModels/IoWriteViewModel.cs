using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using EventMgrLib;
using Plugin.IO.Views;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.Services;
using VM.Start.ViewModels;

namespace Plugin.IOWrite.ViewModels
{
    [Category("文件通讯")]
    [DisplayName("IO写入")]
    [ModuleImageName("IoWrite")]
    [Serializable]
    public class IoWriteViewModel : ModuleBase
    {
        public ObservableCollection<MotionBase> MotionModels => Solution.Ins.HardwareConfigViewModel.MotionModels;

        private MotionBase _selectedMotion;

        public MotionBase SelectedMotion
        {
            get => _selectedMotion;
            set => Set(ref _selectedMotion, value, () => RaisePropertyChanged(nameof(Do)));
        }

        public ObservableCollection<IOOut> Do => SelectedMotion?.DO;
        
        private IOOut _selectDo;

        public IOOut SelectDo
        {
            get => _selectDo;
            set => Set(ref _selectDo, value);
        }

        private string _varValueLinkText = "";

        public string VarValueLinkText
        {
            get => _varValueLinkText;
            set => Set(ref _varValueLinkText, value);
        }
        
        

        public override bool ExeModule()
        {
            if (_selectDo != null)
            {
               var value=Convert.ToBoolean( GetLinkValue(VarValueLinkText));
               _selectDo.SetValue(value);
                ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }
            Logger.AddLog("请选择一个输出");
            MessageView.Ins.MessageBoxShow("请选择一个输出", eMsgType.Error);
            ChangeModuleRunStatus(eRunStatus.NG);
            return false;

        }

        public override void AddOutputParams()
        {
            base.AddOutputParams();
        }
        
        
        #region Command
        
        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "Data":
                    VarValueLinkText = obj.LinkName;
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
                if (_LinkCommand != null) return _LinkCommand;
                //以GUID+类名作为筛选器
                EventMgr.Ins.GetEvent<VarChangedEvent>().Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                _LinkCommand = new CommandBase((obj) =>
                {
                    CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "bool,int,double");
                    EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},Data");
                });
                return _LinkCommand;
            }
        }
        [NonSerialized]
        private CommandBase _confirmCommand;
        public CommandBase ConfirmCommand
        {
            get
            {
                return _confirmCommand ?? (_confirmCommand = new CommandBase((obj) =>
                {
                    if (this.ModuleView is IoWriteView view)
                    {
                        view.Close();
                    }
                }));
            }
        }
        [NonSerialized]
        private CommandBase _executeCommand;
        public CommandBase ExecuteCommand
        {
            get
            {
                return _executeCommand ?? (_executeCommand = new CommandBase((obj) => { ExeModule(); }));
            }
        }

        #endregion
    }
    
    public enum eLinkCommand
    {
        Data,
    }
}