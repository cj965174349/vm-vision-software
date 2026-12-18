using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using EventMgrLib;
using VM.Start.Common.Helper;
using VM.Start.Common.Helper.UI;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.PersistentData;
using VM.Start.Views;
using VM.Start.Views.SolutionList;
using static Microsoft.CodeAnalysis.AssemblyIdentityComparer;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace VM.Start.ViewModels.SolutionList
{
    public enum eSolutionOperation
    {
        OPEN,
        STARTUP,
        ADD_CURRENT,
        ADD,
        DELETE,
        UP,
        DOWN,
        EDIT,
        FILTER,
    }

    public class SolutionListViewModel : NotifyPropertyBase
    {
        #region Singleton

        private SolutionListViewModel()
        {
        }

        public static readonly SolutionListViewModel Ins = new SolutionListViewModel();

        #endregion

        #region Properties

        public BindableCollection<ProjectModel> ProjectModels { get; set; } = new BindableCollection<ProjectModel>();
        public ProjectModel SelectedProject { get; set; }

        private string _autoLoadPath;

        public string AutoLoadPath
        {
            get => _autoLoadPath;
            set
            {
                _autoLoadPath = value;
                RaisePropertyChanged();
            }
        }

        #endregion

        #region Command

        private CommandBase _activatedCommand;

        public CommandBase ActivatedCommand
        {
            get
            {
                return _activatedCommand ?? (_activatedCommand = new CommandBase((obj) =>
                {
                    if (SolutionListView.Ins.IsClosed)
                    {
                        SolutionListView.Ins.IsClosed = false;
                    }
                }));
            }
        }

        private CommandBase confirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return confirmCommand ?? (confirmCommand = new CommandBase((obj) =>
                {if(FilterID!=null)
                    {
                        this.ProjectModels.Clear();
                        this.ProjectModels.AddRange(SystemConfig.Ins.ProjectModels);
                        FilterID=null;
                    }
                    SystemConfig.Ins.ProjectModels = this.ProjectModels.ToList();
                    SystemConfig.Ins.SaveSystemConfig();
                    MessageView.Ins.MessageBoxShow("保存成功！");
                    //SolutionListView.Ins.Close();
                }));
            }
        }

        public CommandBase LoadedCommand => new CommandBase(obj =>
        {
            this.ProjectModels.Clear();
            this.ProjectModels.AddRange(SystemConfig.Ins.ProjectModels);
            this.AutoLoadPath = SystemConfig.Ins.SolutionPathText;
        });

        public CommandBase UnloadedCommand => new CommandBase(obj => { });

        //**************************************************************
        /// <summary>
        /// 筛选内容
        /// </summary>
        private string _filterid;

        public string FilterID
        {
            get => _filterid;
            set => Set(ref _filterid, value);
        }
        private string _comparisonresults;

        public string ComparisonResults
        {
            get => _comparisonresults;
            set
            {
                _comparisonresults = value;
                RaisePropertyChanged();
            }
        }

        //**************************************************************
        public CommandBase OperationCommand => new CommandBase(obj =>
        {
            if (!(obj is eSolutionOperation operation)) return;
            
            switch (operation)
            {
                case eSolutionOperation.OPEN:
                    if (SelectedProject == null)
                        return;
                    // 保存当前选中的项目的ID到系统配置中
                    SystemConfig.Ins.CurrentProjectID = SelectedProject.ID;
                    EventMgr.Ins.GetEvent<LoadSolutionEvent>().Publish(SelectedProject);
                    SolutionListView.Ins.Hide();
                    break;
                case eSolutionOperation.STARTUP:
                    // SystemConfig.Ins.SolutionPathText
                    if (SelectedProject == null)
                        return;
                    SystemConfig.Ins.SolutionPathText = SelectedProject.Path;
                    MessageView.Ins.MessageBoxShow(SelectedProject.Name + "已设为默认启动！");
                    SystemConfig.Ins.SaveSystemConfig();

                    break;
                case eSolutionOperation.ADD_CURRENT:
                    if (FilterID != null)
                    {
                        this.ProjectModels.Clear();
                        this.ProjectModels.AddRange(SystemConfig.Ins.ProjectModels);
                        FilterID = null;
                    }
                    ProjectModels.Add(new ProjectModel()
                    {
                        ID = ProjectModels.Count + 1,
                        Name = Path.GetFileNameWithoutExtension(MainViewModel.Ins.CurrentSolution),
                        Path = MainViewModel.Ins.CurrentSolution
                    });
                    break;
                case eSolutionOperation.EDIT:
                    if (SelectedProject == null)
                        return;
                    var editDialog = new EditProjectDialogView(SelectedProject);
                    editDialog.ShowDialog();

                    break;
                case eSolutionOperation.ADD:
                    if (FilterID != null)
                    {
                        this.ProjectModels.Clear();
                        this.ProjectModels.AddRange(SystemConfig.Ins.ProjectModels);
                        FilterID = null;
                    }
                    var openFileDialog = new OpenFileDialog
                    {
                        Filter = "解决方案 (*.vm)|*.vm",
                        DefaultExt = "vm",
                        Multiselect = true,
                        Title = "添加解决方案"
                    };
                    if (openFileDialog.ShowDialog() == true)
                    {
                        foreach (var file in openFileDialog.FileNames)
                            ProjectModels.Add(new ProjectModel()
                            {
                                ID = ProjectModels.Count + 1,
                                Name = Path.GetFileNameWithoutExtension(file),
                                Path =file
                            });
                    }

                    break;
                case eSolutionOperation.DELETE:
                    if (SelectedProject == null)
                        return;
                    if (MessageBox.Show("确定要删除选中的项目吗？", "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        SystemConfig.Ins.ProjectModels.Remove(SelectedProject);
                        ProjectModels.Remove(SelectedProject);
                        ProjectModels.Refresh();
                    }
                    break;
                case eSolutionOperation.UP:
                    if (FilterID != null)
                    {
                        this.ProjectModels.Clear();
                        this.ProjectModels.AddRange(SystemConfig.Ins.ProjectModels);
                        FilterID = null;
                    }
                    MoveUp();
                    break;
                case eSolutionOperation.DOWN:
                    if (FilterID != null)
                    {
                        this.ProjectModels.Clear();
                        this.ProjectModels.AddRange(SystemConfig.Ins.ProjectModels);
                        FilterID = null;
                    }
                    MoveDown();
                    break;
                case eSolutionOperation.FILTER:
                    FilterStart();
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }
        });


        private void MoveDown()
        {
            if (SelectedProject == null)
            {
                return;
            }

            var index2 = ProjectModels.IndexOf(SelectedProject);
            if (index2 < ProjectModels.Count - 1)
            {
                ProjectModels.Move(index2, index2 + 1);
            }

            // 对Id进行重新赋值
            // for (var i = 0; i < ProjectModels.Count; i++)
            // {
            //     ProjectModels[i].ID = i + 1;
            // }

            ProjectModels.Refresh();
        }

        private void MoveUp()
        {
            if (SelectedProject == null)
            {
                return;
            }

            var index = ProjectModels.IndexOf(SelectedProject);
            if (index > 0)
            {
                ProjectModels.Move(index, index - 1);
            }

            // 对Id进行重新赋值
            // for (var i = 0; i < ProjectModels.Count; i++)
            // {
            //     ProjectModels[i].ID = i + 1;
            // }

            ProjectModels.Refresh();
        }
        //**********************************************************************************************
        
        private void FilterStart()
        {

            // 清空当前的 ProjectModels 集合
            ComparisonResults = null;
            this.ProjectModels.Clear();
            if (double.TryParse(FilterID, out double filterId))
            {   // 筛选 SystemConfig 中的项目模型集合，只保留 ID 属性与 Filter 相等的项目
                var filteredModels = SystemConfig.Ins.ProjectModels.Where(model => model.ID == filterId).ToList();

                // 将筛选后的项目模型集合添加到 ProjectModels 中
                this.ProjectModels.AddRange(filteredModels);


                //当前信息与选中信息对比
                string filename = SystemConfig.Ins.SolutionPathText;
                string FileName = filename.Substring(filename.LastIndexOf('\\') + 1);
                string[] OLDfilname = FileName.Split('+');
                if (filteredModels.Count > 0)
                {
                    string[] NEWfilname = filteredModels[0].Name.Split('+');
                    // 现在 ABC 包含了第一个项目的 Name 属性值
                    if (OLDfilname.Length == 4 && NEWfilname.Length == 4)
                    {
                        if (OLDfilname[0] == NEWfilname[0])
                        { ComparisonResults += "电源名称相同；"; }
                        else
                        { ComparisonResults += "电源名称不相同；"; }
                        if (OLDfilname[1] == NEWfilname[1])
                        { ComparisonResults += "电源板相同；"; }
                        else
                        { ComparisonResults += "电源板不相同；"; }
                        if (OLDfilname[2] == NEWfilname[2])
                        { ComparisonResults += "工位1元器件相同；"; }
                        else
                        { ComparisonResults += "工位1元器件不相同！！！需更换对应配件；"; }
                        if (OLDfilname[3] == NEWfilname[3])
                        { ComparisonResults += "工位2元器件相同；"; }
                        else
                        { ComparisonResults += "工位2元器件不相同！！！需更换对应配件；"; }
                    }
                    else
                    { ComparisonResults += "当前文件名或选中文件名不合法，请改为“电源名称+电源板料号+工位1元器件料号+工位2元器件料号”格式；"; }
                }
                else
                { ComparisonResults += "未找到该规格，请确认规格号或联系工程师添加规格；"; }


            }
            else
            {   // 将 SystemConfig 中的项目模型集合添加到 ProjectModels 中
                this.ProjectModels.AddRange(SystemConfig.Ins.ProjectModels);
            }
            
        }
        //**********************************************************************************************
        #endregion
    }
}

// 保存ProjectModels信息