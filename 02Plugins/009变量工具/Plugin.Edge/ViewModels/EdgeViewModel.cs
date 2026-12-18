using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using EventMgrLib;
using Plugin.Edge.Views;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.ViewModels;

namespace Plugin.Edge.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        Data,
    }

    #endregion

    [Category("变量工具")]
    [DisplayName("检测值变更")]
    [ModuleImageName("Edge")]
    [Serializable]
    public class EdgeViewModel : ModuleBase
    {
        public override void SetDefaultLink()
        {
        }


        public override bool ExeModule()
        {
            Stopwatch.Restart();
            try
            {
                // 历史方案读回后 CurrentValue 为 null：该字段标了 [field: NonSerialized]，
                // BinaryFormatter 反序列化不执行字段初始化器(= 0)，于是这里和 AddOutputParams
                // 都会对 null 调 GetType()/Equals()，抛 NullReferenceException。
                if (CurrentValue == null) CurrentValue = 0;

                var data = GetLinkValue(varValueLinkText);
                if (data == null)
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }
                Edge = !CurrentValue.Equals(data);
                CurrentValue = Edge ? data : CurrentValue;

                ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                // ChangeModuleRunStatus 末尾必调 AddOutputParams()，这里若再抛异常
                // 就会冲出到 CommandBase.Execute（无 try/catch）直接弹「程序异常」，
                // 且状态已经置 NG，故此处兜住即可。
                try { ChangeModuleRunStatus(eRunStatus.NG); }
                catch (Exception ex2) { Logger.GetExceptionMsg(ex2); }
                return false;
            }
        }

        public override void AddOutputParams()
        {
            object value = CurrentValue;
            if (value == null) value = 0;
            string typeName = value.GetType().Name;
            AddOutputParam("当前值", typeName, value);
            AddOutputParam("值变更", "bool", Edge);
            AddOutputParam("状态", "bool", ModuleParam.Status == eRunStatus.OK ? true : false);
            AddOutputParam("时间", "int", ModuleParam.ElapsedTime);
        }

        #region Prop

        private string varValueLinkText = "";

        public string VarValueLinkText
        {
            get => varValueLinkText;
            set => Set(ref varValueLinkText, value);
        }

        [field: NonSerialized] public bool Edge { get; set; }
        [field: NonSerialized] public object CurrentValue { get; set; } = 0;

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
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
                    var view = this.ModuleView as EdgeView;
                    view?.Close();
                }));
            }
        }

        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "LinkData":
                    VarValueLinkText = obj.LinkName;
                    break;
                default:
                    break;
            }
        }

        [NonSerialized] private CommandBase _LinkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_LinkCommand != null) return _LinkCommand;
                //以GUID+类名作为筛选器
                EventMgr.Ins.GetEvent<VarChangedEvent>()
                    .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                _LinkCommand = new CommandBase((obj) =>
                {
                    CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,int,string,bool");
                    EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},LinkData");
                });
                return _LinkCommand;
            }
        }

        #endregion
    }
}