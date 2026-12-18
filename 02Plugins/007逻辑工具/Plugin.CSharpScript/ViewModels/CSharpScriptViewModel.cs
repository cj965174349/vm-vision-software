using Plugin.CSharpScript.Views;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using VM.Common.Engine;
using VM.Script.Support;
using VM.Start.Attributes;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Models;

namespace Plugin.CSharpScript.ViewModels
{
    [Category("逻辑工具")]
    [DisplayName("C#脚本")]
    [ModuleImageName("CSharpScript")]
    [Serializable]
    public class CSharpScriptViewModel : ModuleBase
    {
        public override bool ExeModule()
        {
            try
            {
                Stopwatch.Restart();
                if (IsCompiled == false)
                {
                    Compile();
                }

                if (m_ScriptSupport.CodeRun())
                {
                    ChangeModuleRunStatus(eRunStatus.OK);
                    return true;
                }
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;

            }
            catch (Exception ex)
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                Logger.AddLog($"{ModuleParam.ModuleName}未编译或编译出错，请检查!", eMsgType.Error, isDispGrowl: true);
                return false;
            }
        }

        #region Prop
        [NonSerialized]
        private bool IsCompiled = false;
        [field: NonSerialized]
        private ObservableCollection<ModuleList> _Modules;
        public VarModel Var { get; set; } = new VarModel();
        public int ModuleIndex { get; set; }
        [NonSerialized]
        public ScriptSupport _m_ScriptSupport;
        public ScriptSupport m_ScriptSupport
        {
            get
            {
                if (_m_ScriptSupport != null) return _m_ScriptSupport;
                _m_ScriptSupport = new ScriptSupport
                {
                    Source = CsharpText
                };
                _m_ScriptSupport.Compile(ModuleParam);
                return _m_ScriptSupport;
            }
            set => _m_ScriptSupport = value;
        }


        public ObservableCollection<ModuleList> Modules
        {
            get => _Modules ?? (_Modules = new ObservableCollection<ModuleList>());
            set => _Modules = value;
        }
        public string CsharpText = ScriptTemplate.s_RawScript;

        #endregion

        #region Command
        [NonSerialized]
        private CommandBase _ExecuteCommand;
        public CommandBase ExecuteCommand
        {
            get
            {
                return _ExecuteCommand ?? (_ExecuteCommand = new CommandBase((obj) =>
                {
                    if (Compile())
                    {
                        ExeModule();
                    }
                }));
            }
        }
        [NonSerialized]
        private CommandBase _CompileCommand;
        public CommandBase CompileCommand
        {
            get
            {
                return _CompileCommand ?? (_CompileCommand = new CommandBase((obj) => { Compile(); }));
            }
        }
        [NonSerialized]
        private CommandBase _FormatCommand;
        /// <summary>
        /// 格式化代码 待完善
        /// </summary>
        public CommandBase FormatCommand
        {
            get
            {
                return _FormatCommand ?? (_FormatCommand = new CommandBase((obj) =>
                {
                    var view = this.ModuleView as CSharpScriptView;
                    if (view != null)
                    {
                    }
                }));
            }
        }
        [NonSerialized]
        private CommandBase _ConfirmCommand;
        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase((obj) =>
                {
                    if (!Compile()) return;
                    var view = this.ModuleView as CSharpScriptView;
                    if (view == null) return;
                    CsharpText = view.editor.Text;
                    view.Close();
                }));
            }
        }

        #endregion
        #region Method
        private bool Compile()
        {
            var view = this.ModuleView as CSharpScriptView;
            if (view != null)
            {
                m_ScriptSupport.Source = view.editor.Text;
            }
            if (m_ScriptSupport.Compile(ModuleParam))
            {
                IsCompiled = true;
                if (view == null) return true;
                view.tip.Text = "编译成功";
                view.tip.Foreground = Brushes.Lime;
                return true;
            }

            IsCompiled = false;
            if (view == null) return false;
            view.tip.Text = m_ScriptSupport.ErrorText;
            view.tip.Foreground = Brushes.Red;
            return false;
        }
        #endregion

    }
}
