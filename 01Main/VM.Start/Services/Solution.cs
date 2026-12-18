using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Threading.Tasks;
using System.Windows;
using EventMgrLib;
using Masuit.Tools;
using Microsoft.Win32;
//using VisionCore.PLC.Communacation;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Common.RightControl;
using VM.Start.Communacation;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.PersistentData;
using VM.Start.ViewModels;
using VM.Start.ViewModels.SolutionList;
using VM.Start.Views;
using VM.Start.Views.Dock;

namespace VM.Start.Services
{
    [Serializable]
    public class Solution : NotifyPropertyBase
    {
        #region 单例模式

        private static Solution _Instance = null;

        public Solution()
        {
        }

        public static Solution Ins
        {
            get => _Instance ?? (_Instance = new Solution());
            set => _Instance = value;
        }

        private static bool _FirstExecution = true;
        public static bool FirstExecution
        {
            get => _FirstExecution;
            set => _FirstExecution = value;
        }

        #endregion

        #region Prop

        public int CurrentProjectID = -1;
        public Project CurrentProject = null;
        public bool QuickMode = false;
        private eViewMode _ViewMode = eViewMode.One;
        public CameraSetViewModel CameraSetViewModel;
        public HardwareConfigViewModel HardwareConfigViewModel;

        [NonSerialized] public UIDesignViewModel UIDesignViewModel;

        public LaserSetViewModel LaserSetViewModel;
        private bool _IsUseUIDesign = false;

        private string _UIDesignText = "";

        public string UIDesignText
        {
            get => _UIDesignText;
            set
            {
                _UIDesignText = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>
        /// 画布模式
        /// </summary>
        public eViewMode ViewMode
        {
            get => _ViewMode;
            set
            {
                _ViewMode = value;
                RaisePropertyChanged();
            }
        }

        public bool IsUseUIDesign
        {
            get => this._IsUseUIDesign;
            set
            {
                this._IsUseUIDesign = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>
        /// 流程列表
        /// </summary>
        public List<Project> ProjectList = new List<Project>();

        /// <summary>
        /// 系统变量
        /// </summary>
        public ObservableCollection<VarModel> SysVar = new ObservableCollection<VarModel>();

        public List<ECommunacation> eCommunacations = new List<ECommunacation>();
        
        /// <summary>
        /// 协议通讯
        /// </summary>
        private EPlcManager _ePlcManager = new EPlcManager();

        public EPlcManager EPlcManager => _ePlcManager ?? (_ePlcManager = new EPlcManager());

 #endregion

        #region Method

        public void SetIsEnable()
        {
            bool running = GetStates();
            if (running == true)
            {
                CommonMethods.UIAsync(() =>
                {
                    IsEnableControl.Ins.Stop = true;
                    IsEnableControl.Ins.RunCycle = false;
                    IsEnableControl.Ins.RunOnce = false;
                    IsEnableControl.Ins.NewSolution = false;
                    IsEnableControl.Ins.SolutionList = false;
                    IsEnableControl.Ins.Open = false;
                    IsEnableControl.Ins.Save = false;
                    IsEnableControl.Ins.GlobalVar = false;
                    IsEnableControl.Ins.CameraSet = false;
                    IsEnableControl.Ins.CommunicationSet = false;
                    IsEnableControl.Ins.HardwareConfig = false;
                    IsEnableControl.Ins.UIDesign = false;
                    ProcessView.Ins.btnRunOnce.Content = "\ue8f0";
                    ProcessView.Ins.btnRunCycle.Content = "\ue6ef";
                    ProcessView.Ins.btnRunOnce.ToolTip = "继续运行(F5)";
                    ProcessView.Ins.btnRunCycle.ToolTip = "逐过程,一步一步运行(F6)";
                });
            }
            else
            {
                CommonMethods.UIAsync(() =>
                {
                    IsEnableControl.Ins.Stop = false;
                    IsEnableControl.Ins.RunCycle = true;
                    IsEnableControl.Ins.RunOnce = true;
                    IsEnableControl.Ins.NewSolution = true;
                    IsEnableControl.Ins.SolutionList = true;
                    IsEnableControl.Ins.Open = true;
                    IsEnableControl.Ins.Save = true;
                    IsEnableControl.Ins.GlobalVar = true;
                    IsEnableControl.Ins.CameraSet = true;
                    IsEnableControl.Ins.CommunicationSet = true;
                    IsEnableControl.Ins.HardwareConfig = true;
                    IsEnableControl.Ins.UIDesign = true;
                    ProcessView.Ins.btnRunOnce.Content = "\ue67b";
                    ProcessView.Ins.btnRunCycle.Content = "\ue612";
                    ProcessView.Ins.btnRunOnce.ToolTip = "当前项目单次执行";
                    ProcessView.Ins.btnRunCycle.ToolTip = "当前项目连续执行";
                });
            }
        }

        public void LoadCommunacation()
        {
            EPlcManager.DisConnectAll();

            // 连接必须放后台：PLC 不在线/网线没插时 Connect 要等满超时，
            // 放在这里同步执行会把「打开方案」卡成未响应。
            var plcList = EPlcManager.GetList();
            System.Threading.Tasks.Task.Run(() =>
            {
                foreach (var plc in plcList)
                {
                    try { plc.Connect(); }
                    catch (Exception ex) { Logger.AddLog($"连接 {plc.Key} 失败：{ex.Message}"); }
                }
            });

            if (eCommunacations == null)
                return;
            foreach (var item in eCommunacations)
            {
                item.IsConnected = false;
                item.IsHasObjectConnected = false;
            }

            EComManageer.setEcomList(eCommunacations); //将反序列化的LIST转为字典，并连接通信设备
        }

        public void UpdataCommunacation()
        {
            eCommunacations = EComManageer.GetEcomList();
        }

        /// <summary>
        /// 创建解决方案
        /// </summary>
        public void CreateSolution()
        {
            Ins = new Solution();
            Ins.CreateProject(eProjectType.Process);
            Ins.CreateProject(eProjectType.Process);
            Ins.CreateProject(eProjectType.Process);
            Ins.ProjectList[0].ProjectInfo.ProcessName = "Home";
            Ins.ProjectList[1].ProjectInfo.ProcessName = "主流程";
            Ins.ProjectList[2].ProjectInfo.ProcessName = "End";
            var filePath = SaveSolution(Ins);

            EventMgr.Ins.GetEvent<LoadSolutionEvent>().Publish(new ProjectModel()
            {
                Path = filePath,
                Name = Path.GetFileNameWithoutExtension(filePath),
            });
        }

        public int CreateProject(eProjectType projectType)
        {
            Project project = new Project
            {
                ProjectInfo = { ProjectType = projectType }
            };

            int id = 0;
            bool flag;
            do
            {
                flag = true;
                foreach (Project prj in ProjectList)
                {
                    bool idExists = false;

                    switch (projectType)
                    {
                        case eProjectType.Process:
                        case eProjectType.Method:
                            idExists = prj.ProjectInfo.ProjectID == id &&
                                       (prj.ProjectInfo.ProjectType == eProjectType.Method ||
                                        prj.ProjectInfo.ProjectType == eProjectType.Process);
                            break;

                        case eProjectType.Folder:
                            idExists = prj.ProjectInfo.FolderID == id &&
                                       prj.ProjectInfo.ProjectType == eProjectType.Folder;
                            break;

                        default:
                            idExists = false;
                            break;
                    }

                    if (idExists)
                    {
                        id++;
                        flag = false;
                        break;
                    }
                }
            } while (!flag);

            project.ProjectInfo.ProjectID = id;
            project.ProjectInfo.ProcessName = projectType == eProjectType.Process ? "流程" + id :
                projectType == eProjectType.Method ? "方法" + id :
                projectType == eProjectType.Folder ? "文件夹" + id : project.ProjectInfo.ProcessName;

            if (ProjectList.Count >= 3)
            {
                ProjectList.Insert(ProjectList.Count - 1, project);
            }
            else
            {
                ProjectList.Add(project);
            }

            CurrentProjectID = project.ProjectInfo.ProjectID;
            CurrentProject = project;
            return id;
        }

        /// <summary>
        /// 根据id获取对应的project
        /// </summary>
        /// <param name="id"></param>
        /// <returns></returns>
        public Project GetProjectById(int id)
        {
            return ProjectList.FirstOrDefault(
                c =>
                    c.ProjectInfo.ProjectID == id
                    && c.ProjectInfo.ProjectType != eProjectType.Folder
            );
        }

        public void DeleteProjectById(int id)
        {
            if (ProjectList.Count <= id)
                return;
            ProjectList.RemoveAt(id);
        }

        /// <summary>
        /// 获取所有项目运行状态
        /// </summary>
        /// <returns></returns>
        public bool GetStates()
        {
            foreach (Project prj in ProjectList)
            {
                if (prj.GetThreadStatus())
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 连续运行
        /// </summary>
        public void StartRun()
        {
            RightControl.Ins.RunCycle = false;
            RightControl.Ins.RunOnce = false;

            ProjectList.Where(x=>x.ProjectInfo.ProjectRunMode==eProjectAutoRunMode.初始执行)
                .ForEach(project =>
                {
                    project.RunMode = eRunMode.RunOnce;
                    project.Start();
                });
            ProjectList.ForEach(item =>
            {
                if (item.ProjectInfo.ProjectRunMode != eProjectAutoRunMode.主动执行
                    || item.ProjectInfo.ProcessName == "Home"
                    || item.ProjectInfo.ProcessName == "End") return;
                item.RunMode = eRunMode.RunCycle;
                item.Start();
            });
        }

        /// <summary>
        /// 执行一次
        /// </summary>
        public void ExecuteOnce()
        {
            ProjectList.ForEach(item =>
            {
                if (item.ProjectInfo.ProjectRunMode != eProjectAutoRunMode.主动执行
                    ||item.ProjectInfo.ProjectRunMode != eProjectAutoRunMode.初始执行
                    || item.ProjectInfo.ProcessName == "Home"
                    || item.ProjectInfo.ProcessName == "End") return;
                item.RunMode = eRunMode.RunOnce;
                item.Start();
            });
        }

        /// <summary>
        /// 停止运行
        /// </summary>
        public void StopRun()
        {
            RightControl.Ins.RunCycle = true;
            RightControl.Ins.RunOnce = true;

            ProjectList.ForEach(item =>
            {
                switch (item.ProjectInfo.ProcessName)
                {
                    case "End":
                        item.RunMode = eRunMode.RunOnce;
                        item.Start();
                        break;
                    case "Home":
                        break;
                    default:
                        item.RunMode = eRunMode.None;
                        item.Stop();
                        break;
                }
            });
        }

        /// <summary>
        /// 连续运行
        /// </summary>
        /// <param name="projectID"></param>
        public void StartRun(int projectID)
        {
            var project = ProjectList.FirstOrDefault(c => c.ProjectInfo.ProjectID == projectID);
            if (project == null) return;
            project.RunMode = eRunMode.RunCycle; //循环
            project.Start();
        }

        /// <summary>
        /// 执行一次
        /// </summary>
        /// <param name="projectID"></param>
        public void ExecuteOnce(int projectID)
        {
            var project = ProjectList.FirstOrDefault(c => c.ProjectInfo.ProjectID == projectID);
            if (project == null) return;
            project.RunMode = eRunMode.RunOnce; // 循环
            project.Start();
        }

        /// <summary>
        /// 停止运行
        /// </summary>
        /// <param name="projectID"></param>
        public void StopRun(int projectID)
        {
            var project = ProjectList.FirstOrDefault(c => c.ProjectInfo.ProjectID == projectID);
            if (project == null) return;
            project.RunMode = eRunMode.None; // 停止
            project.Stop();
        }
        
        
        public VarModel GetProjectVar(int projectID, string varName){
            var project = ProjectList.FirstOrDefault(c => c.ProjectInfo.ProjectID == projectID);
            return project?.GetParamByName(varName);
        }

        public void Close()
        {
            // 每个释放动作独立容错：断电重启后设备（相机 / PLC / 通讯）常处于异常状态，
            // 任一 DisConnect 抛异常都会中断整个关闭流程，使后面的清空与重新加载被跳过，
            // 现场表现就是"已读取到配方文件，但流程栏空白"。这里保证关闭流程一定走完且不外抛。
            try { ProjectList?.ForEach(project => project?.ReleaseRuntimeResources()); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }

            try { ViewDic.DisposeAll(); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }

            try { eCommunacations?.ForEach(x => x?.DisConnect()); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }

            try { eCommunacations?.Clear(); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }

            try { EPlcManager.DisConnectAll(); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }

            try { CameraSetViewModel?.CameraModels?.ForEach(x => x?.DisConnectDev()); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }

            CurrentProject = null;
            CurrentProjectID = -1;
            try { ProjectList?.Clear(); }
            catch (Exception ex) { Logger.GetExceptionMsg(ex); }
        }
        #endregion
        
        public string SaveSolution(Solution solution)
        {
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "Solution Files (*.vm)|*.vm|All Files (*.*)|*.*",
                DefaultExt = ".vm",
                FileName = "NewSolution"
            };

            if (saveFileDialog.ShowDialog() != true) return "";
            string filePath = saveFileDialog.FileName;
            //全局变量分类
            //************************************************************************************************
            ObservableCollection<VarModel> recipeItems = new ObservableCollection<VarModel>(Solution.Ins.SysVar.Where(sv => sv.Note == "配方"));
            ObservableCollection<VarModel> nonrecipeItems = new ObservableCollection<VarModel>(Solution.Ins.SysVar.Where(sv => sv.Note != "配方"));
            SystemConfig.Ins.SysVar = nonrecipeItems;
            Solution.Ins.SysVar = recipeItems;
            //************************************************************************************************
            // 在这里可以将 Solution 保存到指定路径
            // 例如，使用序列化的方法将当前的 Solution 对象保存到文件
            try
            {
                // 先序列化到内存流
                using (var memoryStream = new MemoryStream())
                {
                    var formatter = new BinaryFormatter();
                    formatter.Serialize(memoryStream, solution);

                    // 序列化成功，将内存流中的数据写入文件
                    using (var fileStream = new FileStream(filePath, FileMode.Create))
                    {
                        memoryStream.Position = 0;
                        memoryStream.CopyTo(fileStream);
                    }
                    //**********************************************************************************
                    // 创建备份文件
                    string backupFilePath = filePath + ".bak";
                    using (var backupFileStream = new FileStream(backupFilePath, FileMode.Create))
                    {
                        memoryStream.Position = 0;
                        memoryStream.CopyTo(backupFileStream);
                    }
                    //将系统值重新覆盖至全局变量
                    foreach (var item in SystemConfig.Ins.SysVar)
                    {
                        if (!Solution.Ins.SysVar.Any(sv => sv.Index == item.Index))
                        {
                            Solution.Ins.SysVar.Add(item);
                        }

                    }
                    //**********************************************************************************
                }
            }
            catch (Exception ex)
            {
                // 处理序列化异常
                MessageBox.Show($"序列化失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return string.Empty;
            }

            return filePath;
        }
        /// <summary>
        /// ///0417///////////////////////////////////////////////////////////////////////////
        /// </summary>
        public void Reset()
        {
            // 1. 取消所有事件订阅（非常重要！防止旧对象被 EventMgr 抓着）
            // 如果你有提供 Unsubscribe 的方法，在这里调用
            // EventMgr.UnsubscribeAll(this); 

            // 2. 清空集合数据
            ProjectList?.Clear();
            SysVar?.Clear();
            // 其他 List<T> 都要 Clear()

            // 3. 重置基本属性
            CurrentProject = null;
            CurrentProjectID = 0;
            // ... 重置其他属性到初始状态
        }
        ///////////////////////////////////////////////////////////////////////////////////////////
        /// <param name="context"></param>
        [OnDeserialized()]
        internal void OnDeSerializedMethod(StreamingContext context)
        {

        }


    }
}
