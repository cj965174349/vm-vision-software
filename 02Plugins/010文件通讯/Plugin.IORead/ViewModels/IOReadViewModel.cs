using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Plugin.IORead.Views;
using VM.Start.Attributes;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Services;

namespace Plugin.IORead.ViewModels
{
    [Category("文件通讯")]
    [DisplayName("IO读取")]
    [ModuleImageName("IoRead")]
    [Serializable]
    public class IoReadViewModel : ModuleBase
    {
        public ObservableCollection<MotionBase> MotionModels => Solution.Ins.HardwareConfigViewModel.MotionModels;

        private MotionBase _selectedMotion;

        public MotionBase SelectedMotion
        {
            get => _selectedMotion;
            set => Set(ref _selectedMotion, value, () => RaisePropertyChanged(nameof(Di)));
        }

        public ObservableCollection<IOIn> Di => SelectedMotion?.DI;
        

        public override bool ExeModule()
        {
            if (SelectedMotion != null)
            {
                ChangeModuleRunStatus(eRunStatus.OK); 
                return true;
            }
            MessageView.Ins.MessageBoxShow("请选择一个卡", eMsgType.Error);
            ChangeModuleRunStatus(eRunStatus.NG); 
            return false;
        }

        public override void AddOutputParams()
        {
            base.AddOutputParams();
            if (Di == null) return;
            foreach (var ioIn in Di)
            {
                AddOutputParam($"{ioIn.CardID}-{ioIn.InputID}-{ioIn.Name}", "bool", ioIn.State);
            }
        }

        #region Commands

        public CommandBase ConfirmCommand => new CommandBase((obj) =>
        {
            if (this.ModuleView is IoReadView view)
            {
                view.Close();
            }
        });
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
}