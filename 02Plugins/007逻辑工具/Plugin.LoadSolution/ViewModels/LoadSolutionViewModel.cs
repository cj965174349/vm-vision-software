using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Communination.PLC;
using EventMgrLib;
using Plugin.LoadSolution.Views;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.PersistentData;
using VM.Start.Services;
using VM.Start.ViewModels;

namespace Plugin.LoadSolution.ViewModels
{
    public enum eLinkCommand
    {
        DataValueLink,
        VarValueLinK
    }

    [Category("逻辑工具")]
    [DisplayName("载入解决方案")]
    [ModuleImageName("LoadSolution")]
    [Serializable]
    public class LoadSolutionViewModel : ModuleBase
    {
        private ObservableCollection<string> _comKeys = new ObservableCollection<string>();

        public ObservableCollection<string> ComKeys
        {
            get => _comKeys;
            set
            {
                if (_comKeys == value) return;
                _comKeys = value;
                RaisePropertyChanged();
            }
        }

        private string _curKey = "";

        public string CurKey
        {
            get => _curKey;
            set => Set(ref _curKey, value);
        }

        private int _addrRead = 1;

        public int AddrRead
        {
            get => _addrRead;
            set => Set(ref _addrRead, value);
        }

        private int _addrWrite = 1;

        public int AddrWrite
        {
            get => _addrWrite;
            set => Set(ref _addrWrite, value);
        }

        private int currentModel = 0;

        public int CurrentModel
        {
            get => currentModel;
            set => Set(ref currentModel, value);
        }


        public override bool ExeModule()
        {
            Stopwatch.Restart();
            try
            {
                Stopwatch.Restart();
                if (string.IsNullOrEmpty(CurKey))
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    Logger.AddLog("未选择连接的PLC为空！", eMsgType.Alarm);
                    return false;
                }

                var plc = Solution.Ins.EPlcManager.Get(CurKey);
                if (plc == null)
                {
                    Logger.AddLog("未找到PLC类型：" + CurKey, eMsgType.Alarm);
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }
                plc.Read(AddrRead, new List<VarType>(new[]
                {
                    plc.Int_Type
                }), out var valueList);
                CurrentModel = Convert.ToInt32(valueList[0]);
                var result = CurrentModel;
                var total = SystemConfig.Ins.ProjectModels.Count;
                if (result >= 1 && result <= total)
                {
                    var model = SystemConfig.Ins.ProjectModels[result - 1];
                    if (SystemConfig.Ins.SolutionPathText != model.Path)
                    {
                        Solution.Ins.StopRun();
                        EventMgr.Ins.GetEvent<LoadSolutionEvent>().Publish(model);
                        //              ChangeModuleRunStatus(eRunStatus.OK);         
                    }
                    // 写入当前机种编号
                    var currModel = SystemConfig.Ins.ProjectModels
                        .FirstOrDefault(x => x.Path == SystemConfig.Ins.SolutionPathText);
                    var modelId = currModel?.ID ?? -1;
                    plc.Write(AddrWrite,new List<object> {modelId},new List<VarType>(new []{plc.Int_Type}));
                    
                    
                    ChangeModuleRunStatus(eRunStatus.OK);
                    return true;
                }
                Logger.AddLog("程序号不存在！", eMsgType.Alarm);
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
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
            base.AddOutputParams();
            AddOutputParam("当前机种编号","int", CurrentModel);
        }

        #region Prop

        #endregion

        #region Command


        [NonSerialized] private CommandBase _ConfirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase(obj =>
                {
                    if (ModuleView is LoadSolutionView view) view.Close();
                }));
            }
        }

        [NonSerialized] private CommandBase _ExecuteCommand;

        public CommandBase ExecuteCommand
        {
            get { return _ExecuteCommand ?? (_ExecuteCommand = new CommandBase(obj => { ExeModule(); })); }
        }

        public override void Loaded()
        {
            base.Loaded();
            var list = Solution.Ins.EPlcManager.GetList().Select(x => x.Key).ToList();
            ComKeys = new ObservableCollection<string>(list);
        }

        #endregion
    }
}