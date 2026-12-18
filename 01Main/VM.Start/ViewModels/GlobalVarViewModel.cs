using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using EventMgrLib;
using HalconDotNet;
using Microsoft.Win32;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.PersistentData;
using VM.Start.Services;
using VM.Start.Views;

namespace VM.Start.ViewModels
{
    public class GlobalVarViewModel : NotifyPropertyBase
    {
        #region Singleton

        private static readonly GlobalVarViewModel _instance = new GlobalVarViewModel();

        private GlobalVarViewModel()
        {
            RecipeList = CommonMethods.GetFilesName(FilePaths.RecipePath);
            CurrentRecipe = SystemConfig.Ins.CurrentRecipe;
        }

        public static GlobalVarViewModel Ins => _instance;

        #endregion

        #region Prop

        private ObservableCollection<string> _RecipeList;

        public ObservableCollection<string> RecipeList
        {
            get => _RecipeList;
            set =>
                Set(
                    ref _RecipeList,
                    value
                );
        }

        private ObservableCollection<VarModel> _SysVar = new ObservableCollection<VarModel>();
        private string _CurrentRecipe;

        public string CurrentRecipe
        {
            get => _CurrentRecipe;
            set => Set(ref _CurrentRecipe, value, null);
        }

        /// <summary>
        /// 系统变量
        /// </summary>
        public ObservableCollection<VarModel> SysVar
        {
            get => _SysVar;
            set
            {
                _SysVar = value;
                RaisePropertyChanged();
            }
        }

        private bool bSelectionChangedFlag;

        #endregion

        #region Command

        private CommandBase _ActivatedCommand;

        public CommandBase ActivatedCommand
        {
            get
            {
                if (_ActivatedCommand == null)
                {
                    _ActivatedCommand = new CommandBase(
                        obj =>
                        {
                            if (GlobalVarView.Ins.IsClosed)
                            {
                                GlobalVarView.Ins.IsClosed = false;
                                SysVar = CloneObject.DeepCopy(Solution.Ins.SysVar);
                            }
                        }
                    );
                }

                return _ActivatedCommand;
            }
        }

        private CommandBase _ConfirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase(
                    obj =>
                    {
                        Solution.Ins.SysVar = SysVar;
                        EventMgr.Ins.GetEvent<ModuleOutChangedEvent>().Publish();
                        GlobalVarView.Ins.Close();
                    }
                ));
            }
        }

        private CommandBase _AddVarCommand;

        public CommandBase AddVarCommand
        {
            get
            {
                return _AddVarCommand ?? (_AddVarCommand = new CommandBase(obj =>
                {
                    var name = obj.ToString();
                    var index = SysVar.Count + 1;

                    object value;
                    switch (name)
                    {
                        case "int":
                            value = 0;
                            break;
                        case "double":
                            value = 0.0;
                            break;
                        case "string":
                            value = "";
                            break;
                        case "bool":
                            value = false;
                            break;
                        case "short":
                            value = (short)0;
                            break;
                        case "int[]":
                            value = new List<int>();
                            break;
                        case "bool[]":
                            value = new List<bool>();
                            break;
                        case "double[]":
                            value = new List<double>();
                            break;
                        case "Region":
                            value = new HRegion(10.0, 10, 5);
                            break;
                        case "HomMat2D":
                            value = new HHomMat2D();
                            break;
                        default:
                            value = null;
                            break;
                    }

                    if (value == null) return;
                    var varName = name.Contains("[]") ? name.Replace("[]", "Ary") : name;
                    SysVar.Add(new VarModel
                    {
                        Index = index,
                        Name = CommonMethods.GetNewVarName(varName, SysVar),
                        DataType = name,
                        Value = value,
                        Note = GetNoteForType(name)
                    });

                    UpdateIndex();
                }));
            }
        }

        private string GetNoteForType(string type)
        {
            switch (type)
            {
                case "int": return "32位整数类型";
                case "double": return "双精度浮点类型";
                case "string": return "字符串类型";
                case "bool": return "True为真，False为假";
                case "short": return "16位整数类型";
                case "int[]": return "整数数组类型";
                case "bool[]": return "bool数组类型";
                case "double[]": return "双精度浮点数组类型";
                case "Region": return "区域";
                case "HomMat2D": return "矩阵";
                default: return "";
            }
        }

        private CommandBase _DeleteCommand;

        public CommandBase DeleteCommand
        {
            get
            {
                return _DeleteCommand ?? (_DeleteCommand = new CommandBase(
                    obj =>
                    {
                        if (GlobalVarView.Ins.dg.SelectedIndex == -1)
                            return;
                        SysVar.RemoveAt(GlobalVarView.Ins.dg.SelectedIndex);
                        UpdateIndex();
                    }
                ));
            }
        }

        private CommandBase _MoveCommand;

        public CommandBase MoveCommand
        {
            get
            {
                return _MoveCommand ?? (_MoveCommand = new CommandBase(
                    obj =>
                    {
                        switch (obj)
                        {
                            case "Up":
                                if (
                                    GlobalVarView.Ins.dg.SelectedIndex <= 0 || SysVar.Count <= 1
                                )
                                    return;
                                SysVar.Move(
                                    GlobalVarView.Ins.dg.SelectedIndex,
                                    GlobalVarView.Ins.dg.SelectedIndex - 1
                                );
                                UpdateIndex();
                                break;
                            case "Down":
                                if (
                                    GlobalVarView.Ins.dg.SelectedIndex == -1
                                    || SysVar.Count <= 1
                                    || GlobalVarView.Ins.dg.SelectedIndex == (SysVar.Count - 1)
                                )
                                    return;
                                SysVar.Move(
                                    GlobalVarView.Ins.dg.SelectedIndex,
                                    GlobalVarView.Ins.dg.SelectedIndex + 1
                                );
                                UpdateIndex();
                                break;
                        }
                    }
                ));
            }
        }

        private CommandBase _CobCurrentRepice_SelectionChanged;

        public CommandBase CobCurrentRepice_SelectionChanged
        {
            get
            {
                return _CobCurrentRepice_SelectionChanged ?? (_CobCurrentRepice_SelectionChanged = new CommandBase(
                    delegate
                    {
                        if (bSelectionChangedFlag)
                        {
                            bSelectionChangedFlag = false;
                        }
                        else
                        {
                            MessageView ins = MessageView.Ins;
                            ins.MessageBoxShow(
                                "确定更换该配方吗？",
                                eMsgType.Warn,
                                MessageBoxButton.OKCancel
                            );
                            bool? dialogResult = ins.DialogResult;
                            if (!dialogResult.GetValueOrDefault() & dialogResult != null)
                            {
                                bSelectionChangedFlag = true;
                                GlobalVarView.Ins.cobCurrentRepice.SelectedIndex = SystemConfig
                                    .Ins
                                    .CurrentRecipeIndex;
                            }
                            else
                            {
                                Solution.Ins.SysVar = SerializeHelp.Deserialize<
                                    ObservableCollection<VarModel>
                                >(
                                    FilePaths.RecipePath
                                    + GlobalVarView.Ins.cobCurrentRepice.SelectedItem
                                );
                                SystemConfig.Ins.CurrentRecipe =
                                    GlobalVarView.Ins.cobCurrentRepice.SelectedItem.ToString();
                                SystemConfig.Ins.CurrentRecipeIndex = GlobalVarView
                                    .Ins
                                    .cobCurrentRepice
                                    .SelectedIndex;
                                SystemConfig.Ins.SaveSystemConfig();
                                GlobalVarView.Ins.IsClosed = true;
                                ActivatedCommand.Execute(1);
                                EventMgr.Ins
                                    .GetEvent<RecipeChangedEvent>()
                                    .Publish(Solution.Ins.SysVar);
                            }
                        }
                    }
                ));
            }
        }

        private CommandBase _NewRepiceCommand;

        public CommandBase NewRepiceCommand
        {
            get
            {
                if (_NewRepiceCommand == null)
                {
                    _NewRepiceCommand = new CommandBase(
                        delegate
                        {
                            SaveFileDialog saveFileDialog = new SaveFileDialog();
                            saveFileDialog.FileName = "New file";
                            saveFileDialog.DefaultExt = ".rep";
                            saveFileDialog.Title = "New an Repice file";
                            saveFileDialog.Filter = "(.rep)|*.rep";
                            saveFileDialog.InitialDirectory = FilePaths.RecipePath;
                            string text = "";
                            bool? flag = saveFileDialog.ShowDialog();
                            if (flag.GetValueOrDefault() & flag != null)
                            {
                                text = saveFileDialog.SafeFileName;
                                SerializeHelp.SerializeAndSaveFile(
                                    Solution.Ins.SysVar,
                                    FilePaths.RecipePath + text
                                );
                            }

                            RecipeList = CommonMethods.GetFilesName(
                                FilePaths.RecipePath
                            );
                            GlobalVarView.Ins.cobCurrentRepice.SelectedIndex =
                                RecipeList.IndexOf(text);
                        }
                    );
                }

                return _NewRepiceCommand;
            }
        }

        private CommandBase _SaveRepiceCommand;

        public CommandBase SaveRepiceCommand
        {
            get
            {
                if (_SaveRepiceCommand == null)
                {
                    _SaveRepiceCommand = new CommandBase(
                        delegate
                        {
                            SerializeHelp.SerializeAndSaveFile(
                                SysVar,
                                FilePaths.RecipePath + SystemConfig.Ins.CurrentRecipe
                            );
                        }
                    );
                }

                return _SaveRepiceCommand;
            }
        }

        private CommandBase _DeleteRepiceCommand;

        public CommandBase DeleteRepiceCommand
        {
            get
            {
                if (_DeleteRepiceCommand == null)
                {
                    _DeleteRepiceCommand = new CommandBase(
                        delegate
                        {
                            MessageView ins = MessageView.Ins;
                            ins.MessageBoxShow(
                                "确认删除当前" + CurrentRecipe + "配方吗?",
                                eMsgType.Warn,
                                MessageBoxButton.OKCancel
                            );
                            bool? dialogResult = ins.DialogResult;
                            if (dialogResult.GetValueOrDefault() & dialogResult != null)
                            {
                                if (RecipeList.Count == 1)
                                {
                                    MessageView.Ins.MessageBoxShow(
                                        "违规操作，不能删除最后一个配方！",
                                        eMsgType.Warn
                                    );
                                }
                                else if (File.Exists(FilePaths.RecipePath + CurrentRecipe))
                                {
                                    File.Delete(FilePaths.RecipePath + CurrentRecipe);
                                    bSelectionChangedFlag = true;
                                    RecipeList = CommonMethods.GetFilesName(
                                        FilePaths.RecipePath
                                    );
                                    bSelectionChangedFlag = true;
                                    GlobalVarView.Ins.cobCurrentRepice.SelectedIndex = 0;
                                    Solution.Ins.SysVar = SerializeHelp.Deserialize<
                                        ObservableCollection<VarModel>
                                    >(
                                        FilePaths.RecipePath
                                        + GlobalVarView.Ins.cobCurrentRepice.SelectedItem
                                    );
                                    SystemConfig.Ins.CurrentRecipe =
                                        GlobalVarView.Ins.cobCurrentRepice.SelectedItem.ToString();
                                    SystemConfig.Ins.CurrentRecipeIndex = GlobalVarView
                                        .Ins
                                        .cobCurrentRepice
                                        .SelectedIndex;
                                    SystemConfig.Ins.SaveSystemConfig();
                                    GlobalVarView.Ins.IsClosed = true;
                                    ActivatedCommand.Execute(1);
                                }
                            }
                        }
                    );
                }

                return _DeleteRepiceCommand;
            }
        }

        private CommandBase _LoadedCommand;

        public CommandBase LoadedCommand
        {
            get
            {
                return _LoadedCommand ?? (_LoadedCommand = new CommandBase(
                    delegate
                    {
                        if (RecipeList.Count == 0)
                        {
                            File.Create(
                                    FilePaths.RecipePath + "\\" + SystemConfig.Ins.CurrentRecipe
                                )
                                .Close();
                            RecipeList = CommonMethods.GetFilesName(
                                FilePaths.RecipePath
                            );
                        }

                        if (
                            SystemConfig.Ins.CurrentRecipeIndex
                            >= GlobalVarView.Ins.cobCurrentRepice.Items.Count
                        )
                        {
                            GlobalVarView.Ins.cobCurrentRepice.SelectedIndex = 0;
                            SystemConfig.Ins.CurrentRecipeIndex = GlobalVarView
                                .Ins
                                .cobCurrentRepice
                                .SelectedIndex;
                            SystemConfig.Ins.CurrentRecipe =
                                GlobalVarView.Ins.cobCurrentRepice.SelectedItem.ToString();
                            SystemConfig.Ins.SaveSystemConfig();
                        }
                        else
                        {
                            GlobalVarView.Ins.cobCurrentRepice.SelectedIndex = SystemConfig
                                .Ins
                                .CurrentRecipeIndex;
                            if (
                                SystemConfig.Ins.CurrentRecipe
                                != GlobalVarView.Ins.cobCurrentRepice.SelectedItem.ToString()
                            )
                            {
                                SystemConfig.Ins.CurrentRecipe =
                                    GlobalVarView.Ins.cobCurrentRepice.SelectedItem.ToString();
                                SystemConfig.Ins.SaveSystemConfig();
                            }
                        }
                    }
                ));
            }
        }

        #endregion

        #region Method

        private void UpdateIndex()
        {
            if (SysVar.Count == 0)
                return;
            for (int i = 0; i < SysVar.Count; i++)
            {
                SysVar[i].Index = i;
            }
        }

        #endregion
    }
}