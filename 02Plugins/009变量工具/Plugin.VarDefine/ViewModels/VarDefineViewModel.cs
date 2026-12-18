using HalconDotNet;
using Plugin.VarDefine.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Models;
using VM.Start.Script;

namespace Plugin.VarDefine.ViewModels
{
    // Token: 0x02000005 RID: 5
    [Category("变量工具")]
    [DisplayName("变量定义")]
    [ModuleImageName("VarDefine")]
    [Serializable]
    public class VarDefineViewModel : ModuleBase
    {
        // Token: 0x0600001F RID: 31 RVA: 0x0000305C File Offset: 0x0000125C
        public override bool ExeModule()
        {
            base.Stopwatch.Restart();
            try
            {
                if (!this.IsAlwaysExe)
                {
                    base.ChangeModuleRunStatus(eRunStatus.OK);
                    return true;
                }

                Task.WaitAll(this.Task_Compile?.ToArray() ?? Array.Empty<Task>());

                foreach (VarModel item in this.LocalVar)
                {
                    if (string.IsNullOrEmpty(item.Expression) || item.Expression == "NULL")
                        continue;

                    if (!item.IsCompileSuccess)
                    {
                        item.m_TempScriptSupport.Source = ExpressionScriptTemplate.GetScriptCode(
                            base.ModuleParam.ProjectID,
                            base.ModuleParam.ModuleName,
                            item.Expression
                        );

                        if (!item.m_TempScriptSupport.Compile())
                        {
                            item.IsCompileSuccess = false;
                            base.ChangeModuleRunStatus(eRunStatus.NG);
                            return false;
                        }

                        item.IsCompileSuccess = true;
                    }

                    item.Value = item.m_TempScriptSupport.CodeRun();
                }

                base.ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }
            catch (Exception ex)
            {
                base.ChangeModuleRunStatus(eRunStatus.NG);
                Logger.GetExceptionMsg(ex, "", true);
                return false;
            }
        }

        // Token: 0x06000020 RID: 32 RVA: 0x00003218 File Offset: 0x00001418
        public override void AddOutputParams()
        {
            base.AddOutputParams();
            foreach (VarModel item in this.LocalVar)
            {
                if (this.IsAlwaysExe)
                {
                    base.AddOutputParam(item.Name, item.DataType, item.Value, item.Note);
                    continue;
                }

                if (base.Prj.OutputMap.TryGetValue(base.ModuleParam.ModuleName, out var moduleMap) &&
                    moduleMap.TryGetValue(item.Name, out var outputItem))
                {
                    outputItem.Note = item.Note;
                    break;
                }

                base.AddOutputParam(item.Name, item.DataType, item.Value, item.Note);
            }
        }

        // Token: 0x06000021 RID: 33 RVA: 0x00003324 File Offset: 0x00001524
        public override void CompileScript()
        {
            this.Task_Compile = this.Task_Compile ?? new List<Task>();

            foreach (VarModel item in this.LocalVar)
            {
                if (!string.IsNullOrEmpty(item.Expression) && item.Expression != "NULL")
                {
                    var varModel = item;
                    this.Task_Compile.Add(Task.Run(() =>
                    {
                        varModel.m_TempScriptSupport.Source = ExpressionScriptTemplate.GetScriptCode(
                            this.ModuleParam.ProjectID,
                            this.ModuleParam.ModuleName,
                            varModel.Expression
                        );
                        varModel.IsCompileSuccess = varModel.m_TempScriptSupport.Compile();
                    }));
                }
            }
        }

        // Token: 0x17000004 RID: 4
        // (get) Token: 0x06000022 RID: 34 RVA: 0x000033E8 File Offset: 0x000015E8
        // (set) Token: 0x06000023 RID: 35 RVA: 0x00003400 File Offset: 0x00001600
        public int SelectedIndex
        {
            get => this._SelectedIndex;
            set
            {
                this._SelectedIndex = value;
                base.RaisePropertyChanged("SelectedIndex");
            }
        }

        // Token: 0x17000005 RID: 5
        // (get) Token: 0x06000024 RID: 36 RVA: 0x00003418 File Offset: 0x00001618
        // (set) Token: 0x06000025 RID: 37 RVA: 0x00003430 File Offset: 0x00001630
        public bool IsAlwaysExe
        {
            get => this._IsAlwaysExe;
            set
            {
                this._IsAlwaysExe = value;
                base.RaisePropertyChanged("IsAlwaysExe");
            }
        }


        public ObservableCollection<VarModel> LocalVar
        {
            get => _LocalVar ?? (_LocalVar = new ObservableCollection<VarModel>());
            set => _LocalVar = value;
        }


        public ObservableCollection<ModuleList> Modules
        {
            get => _Modules ?? (_Modules = new ObservableCollection<ModuleList>());
            set => _Modules = value;
        }

        // Token: 0x0600002A RID: 42 RVA: 0x000034C0 File Offset: 0x000016C0
        public override void Loaded()
        {
            base.Loaded();
            this.ClosedView = true;
            foreach (VarModel item in this.LocalVar)
            {
                if (base.Prj.OutputMap.TryGetValue(base.ModuleParam.ModuleName, out var moduleOutputs))
                {
                    if (moduleOutputs.TryGetValue(item.Name, out var output) && output.Value != null)
                    {
                        item.Value = output.Value;
                    }
                }
            }
        }

        public CommandBase ConfirmCommand => _ConfirmCommand = _ConfirmCommand ?? new CommandBase(_ =>
        {
            if (!(base.ModuleView is VarDefineView view)) return;

            if (CommonMethods.SameNameJudge(LocalVar, out var sameName))
            {
                MessageView.Ins.MessageBoxShow($"({sameName})变量重名，请检查！", eMsgType.Warn, MessageBoxButton.OK, true);
                return;
            }

            foreach (var item in LocalVar)
            {
                if (string.IsNullOrEmpty(item.Expression) || item.Expression == "NULL" ||
                    item.IsCompileSuccess) continue;

                item.m_TempScriptSupport.Source = ExpressionScriptTemplate.GetScriptCode(
                    base.ModuleParam.ProjectID,
                    base.ModuleParam.ModuleName,
                    item.Expression
                );

                if (!item.m_TempScriptSupport.Compile())
                {
                    item.IsCompileSuccess = false;
                    base.ChangeModuleRunStatus(eRunStatus.NG);
                    MessageView.Ins.MessageBoxShow("表达式错误，无法保存！", eMsgType.Warn, MessageBoxButton.OK, true);
                    return;
                }

                item.Value = item.m_TempScriptSupport.CodeRun();
                item.IsCompileSuccess = true;
            }

            base.ChangeModuleRunStatus(eRunStatus.OK);
            view.Close();
        });

        // Token: 0x17000009 RID: 9
        // (get) Token: 0x0600002C RID: 44 RVA: 0x00003618 File Offset: 0x00001818
        public CommandBase ExecuteCommand
        {
            get
            {
                bool flag = this._ExecuteCommand == null;
                if (flag)
                {
                    this._ExecuteCommand = new CommandBase(
                        delegate(object obj)
                        {
                            bool temp = this.IsAlwaysExe;
                            this.IsAlwaysExe = true;
                            this.ExeModule();
                            this.IsAlwaysExe = temp;
                        }
                    );
                }

                return this._ExecuteCommand;
            }
        }

        // Token: 0x1700000A RID: 10
        // (get) Token: 0x0600002D RID: 45 RVA: 0x00003658 File Offset: 0x00001858
        public CommandBase AddVarCommand
        {
            get
            {
                if (_AddVarCommand == null)
                {
                    _AddVarCommand = new CommandBase(obj =>
                    {
                        string text = obj as string;
                        if (text == null) return;

                        var varModel = new VarModel
                        {
                            Index = LocalVar.Count + 1,
                            Name = CommonMethods.GetNewVarName(text, LocalVar),
                            DataType = text,
                            Value = text == "int" ? 0 :
                                text == "double" ? 0.0 :
                                text == "string" ? "" :
                                text == "bool" ? false :
                                text == "Region" ? new HRegion(10.0, 10.0, 5.0) : (object)null,
                            Note = text == "int" ? "整数类型" :
                                text == "double" ? "双精度浮点类型" :
                                text == "string" ? "字符串类型" :
                                text == "bool" ? "True为真，False为假" :
                                text == "Region" ? "区域" : string.Empty
                        };

                        if (varModel.Value != null) LocalVar.Add(varModel);

                        UpdateIndex();
                    });
                }

                return _AddVarCommand;
            }
        }

        public CommandBase DeleteCommand
        {
            get
            {
                return _DeleteCommand = _DeleteCommand ?? new CommandBase((obj) =>
                {
                    if (SelectedIndex == -1) return;
                    LocalVar.RemoveAt(SelectedIndex);
                    UpdateIndex();
                });
            }
        }

        public CommandBase MoveCommand
        {
            get
            {
                return _MoveCommand = _MoveCommand ?? new CommandBase(obj =>
                {
                    string direction = obj as string;
                    if (!string.IsNullOrEmpty(direction) && SelectedIndex != -1)
                    {
                        int newIndex = SelectedIndex;
                        switch (direction)
                        {
                            case "Down":
                                if (SelectedIndex < LocalVar.Count - 1)
                                    newIndex = SelectedIndex + 1;
                                break;
                            case "Up":
                                if (SelectedIndex > 0)
                                    newIndex = SelectedIndex - 1;
                                break;
                        }

                        if (newIndex != SelectedIndex)
                        {
                            LocalVar.Move(SelectedIndex, newIndex);
                            UpdateIndex();
                        }
                    }
                });
            }
        }

        // Token: 0x06000030 RID: 48 RVA: 0x00003718 File Offset: 0x00001918
        private void UpdateIndex()
        {
            bool flag = this.LocalVar.Count == 0;
            if (!flag)
            {
                for (int i = 0; i < this.LocalVar.Count; i++)
                {
                    this.LocalVar[i].Index = i;
                }
            }
        }

        // Token: 0x04000013 RID: 19
        [NonSerialized] private List<Task> Task_Compile = new List<Task>();

        // Token: 0x04000014 RID: 20
        [NonSerialized] private int _SelectedIndex;

        // Token: 0x04000015 RID: 21
        private bool _IsAlwaysExe;

        // Token: 0x04000016 RID: 22
        private ObservableCollection<VarModel> _LocalVar;

        // Token: 0x04000017 RID: 23
        [NonSerialized] private ObservableCollection<ModuleList> _Modules;

        // Token: 0x04000018 RID: 24
        [NonSerialized] public ExpressionView expressionView;

        // Token: 0x04000019 RID: 25
        [NonSerialized] private CommandBase _ConfirmCommand;

        // Token: 0x0400001A RID: 26
        [NonSerialized] private CommandBase _ExecuteCommand;

        // Token: 0x0400001B RID: 27
        [NonSerialized] private CommandBase _AddVarCommand;

        // Token: 0x0400001C RID: 28
        [NonSerialized] private CommandBase _DeleteCommand;

        // Token: 0x0400001D RID: 29
        [NonSerialized] private CommandBase _MoveCommand;
    }
}