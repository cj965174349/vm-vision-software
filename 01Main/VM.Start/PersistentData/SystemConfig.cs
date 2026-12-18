using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using VM.Start.Common.Const;
using VM.Start.Common.Helper;
using VM.Start.Models;
using VM.Start.ViewModels;
using VM.Start.ViewModels.SolutionList;

namespace VM.Start.PersistentData
{
    [Serializable]
    public class SystemConfig : NotifyPropertyBase
    {
        #region Singleton
        private static SystemConfig _instance = new SystemConfig();
        public SystemConfig()
        {

        }
        public static SystemConfig Ins
        {
            set => _instance = value;
            get => _instance;
        }
        #endregion
        public void LoadSystemConfig()
        {
            Ins = SerializeHelp.Deserialize<SystemConfig>(FilePaths.SystemConfig,true);
            if (Ins == null)
            {
                Ins = new SystemConfig();
                SaveSystemConfig();
            }
        }

        private static object Lock_SaveSystemConfig = new object();

        public void SaveSystemConfig()
        {
            lock (Lock_SaveSystemConfig)
            {
                SerializeHelp.SerializeAndSaveFile(SystemConfig.Ins, FilePaths.SystemConfig,true);
            }
        }
        private string _License;
        /// <summary>
        /// 永久秘钥
        /// </summary>
        public string License
        {
            get => _License;
            set { _License = value; this.RaisePropertyChanged(); }
        }
        private string _ProbationLicense;
        /// <summary>
        /// 试用期秘钥
        /// </summary>
        public string ProbationLicense
        {
            get => _ProbationLicense;
            set { _ProbationLicense = value; this.RaisePropertyChanged(); }
        }
        private int _ProbationNum = 0;
        /// <summary>
        /// 试用期次数
        /// </summary>
        public int ProbationNum
        {
            get => _ProbationNum;
            set { _ProbationNum = value; this.RaisePropertyChanged(); }
        }
        private int _ProbationTime = 0;
        /// <summary>
        /// 试用期时间
        /// </summary>
        public int ProbationTime
        {
            get => _ProbationTime;
            set { _ProbationTime = value; this.RaisePropertyChanged(); }
        }
        private string _CurrentCultureName = LanguageNames.Chinese;
        /// <summary>
        /// 当前语言
        /// </summary>
        public string CurrentCultureName
        {
            get => _CurrentCultureName;
            set { _CurrentCultureName = value; this.RaisePropertyChanged(); }
        }
        private int _SoftwareVersion;

        public int SoftwareVersion
        {
            get => _SoftwareVersion;
            set => Set(ref _SoftwareVersion, value);
        }
        private bool _AutoLoadLayout;
        /// <summary>
        /// 自动加载布局
        /// </summary>
        public bool AutoLoadLayout
        {
            get => _AutoLoadLayout;
            set { _AutoLoadLayout = value; RaisePropertyChanged(); }
        }

        /// <summary>
        /// 方案是否自动加载
        /// </summary>
        private bool _SolutionAutoLoad;
        public bool SolutionAutoLoad
        {
            get => _SolutionAutoLoad;
            set => Set(ref _SolutionAutoLoad, value);
        }
        /// <summary>
        /// 方案是否自动运行
        /// </summary>
        private bool _SolutionAutoRun;
        public bool SolutionAutoRun
        {
            get => _SolutionAutoRun;
            set => Set(ref _SolutionAutoRun, value);
        }

        private List<ProjectModel> _projectModels = new List<ProjectModel>();
        public List<ProjectModel> ProjectModels
        {
            get => _projectModels ?? (_projectModels = new List<ProjectModel>());
            set=> Set(ref _projectModels, value);
        }
        /// <summary>
        /// 方案列表 DataGrid 的列宽（按列顺序用 | 分隔，* 与 auto 原样保存），
        /// 由 SolutionListView 在点【保存】时写入，下次打开时恢复。
        /// </summary>
        private string _solutionListColumnWidths;
        public string SolutionListColumnWidths
        {
            get => _solutionListColumnWidths;
            set => Set(ref _solutionListColumnWidths, value);
        }

        private SwitchSolutionParam _switchSolutionParam;
        public SwitchSolutionParam SwitchSolutionParam
        {
            get => _switchSolutionParam ?? (_switchSolutionParam = new SwitchSolutionParam());
            set => Set(ref _switchSolutionParam, value);
        }

        /// <summary>
        /// 方案链接路径
        /// </summary>
        private string _SolutionPathText;
        public string SolutionPathText
        {
            get => _SolutionPathText;
            set => Set(ref _SolutionPathText, value);
        }
        /// <summary>
        /// 软件是否自动打开
        /// </summary>
        /// <summary>
        /// ROI 可拖动手柄（青色小方块）的半边长，单位图像像素；默认 12。
        /// 老配置文件里没有该字段时保持默认 12；非法值（≤0/NaN）也回退 12。
        /// </summary>
        private double _RoiHandleHalfSize = 12;
        public double RoiHandleHalfSize
        {
            get => (double.IsNaN(_RoiHandleHalfSize) || double.IsInfinity(_RoiHandleHalfSize) || _RoiHandleHalfSize <= 0)
                ? 12 : _RoiHandleHalfSize;
            set { _RoiHandleHalfSize = value; this.RaisePropertyChanged(); }
        }
        private bool _SoftwareAutoStartup;
        public bool SoftwareAutoStartup
        {
            get => _SoftwareAutoStartup;
            set => Set(ref _SoftwareAutoStartup, value);
        }

        private int _CurrentRecipeIndex;
        /// <summary>
        /// 当前配方序号
        /// </summary>
        public int CurrentRecipeIndex
        {
            get => _CurrentRecipeIndex;
            set { _CurrentRecipeIndex = value; this.RaisePropertyChanged(); }
        }
        private string _CurrentRecipe = "PersistentVar.rep";
        /// <summary>
        /// 当前配方名称
        /// </summary>
        public string CurrentRecipe
        {
            get => _CurrentRecipe;
            set { _CurrentRecipe = value; this.RaisePropertyChanged(); }
        }
        private string _CurrentVersion;
        /// <summary>
        /// 当前软件版本
        /// </summary>

        public string CurrentVersion
        {
            get => _CurrentVersion;
            set { _CurrentVersion = value; this.RaisePropertyChanged(); }
        }

        private string _CompanyName = "山蒲照明";
        /// <summary>
        /// 公司名称
        /// </summary>
        public string CompanyName
        {
            get => _CompanyName;
            set { _CompanyName = value; this.RaisePropertyChanged(); }
        }
        private string _ProjectName = "准同步设备";
        /// <summary>
        /// 项目名称
        /// </summary>
        public string ProjectName
        {
            get => _ProjectName;
            set { _ProjectName = value; this.RaisePropertyChanged(); }
        }
        private string _ComputerName="山蒲照明";
        /// <summary>
        /// 电脑名
        /// </summary>
        public string ComputerName
        {
            get => _ComputerName;
            set { _ComputerName = value; this.RaisePropertyChanged(); }
        }

        private string _SoftwareIcoPath = FilePaths.DefultSoftwareIcon;
        /// <summary>
        /// 软件图标
        /// </summary>
        public string SoftwareIcoPath
        {
            get => _SoftwareIcoPath;
            set { _SoftwareIcoPath = value; this.RaisePropertyChanged(); }
        }
        private int _TotalNum;

        public int TotalNum
        {
            get => _TotalNum;
            set { _TotalNum = value; this.RaisePropertyChanged(); }
        }
        private int _OKNum;

        public int OKNum
        {
            get => _OKNum;
            set { _OKNum = value; this.RaisePropertyChanged(); }
        }
        private int _NGNum;

        public int NGNum
        {
            get => _NGNum;
            set { _NGNum = value; this.RaisePropertyChanged(); }
        }
        private double _Yield;
        /// <summary>
        /// 良率
        /// </summary>
        public double Yield
        {
            get => _Yield;
            set { _Yield = value; this.RaisePropertyChanged(); }
        }
        private bool _IsShieldBuzzer = false;
        /// <summary>
        /// 屏蔽蜂鸣器
        /// </summary>
        [JsonIgnore]
        public bool IsShieldBuzzer
        {
            get => _IsShieldBuzzer;
            set { _IsShieldBuzzer = value; this.RaisePropertyChanged(); }
        }
        private uint _UltralimitTime;

        public uint UltralimitTime
        {
            get => _UltralimitTime;
            set { _UltralimitTime = value; this.RaisePropertyChanged(); }
        }

        /// <summary>
        /// 当前规格号
        /// </summary>
        private double _currentprojectid;
        public double CurrentProjectID
        {
            get => _currentprojectid;
            set => Set(ref _currentprojectid, value);
        }



        /// <summary>
        /// 配方切换硬件信息  WorkTool1
        /// </summary>
        private string _worktool2;
        public string WorkTool2 //翻转夹爪编号
        {
            get => _worktool2;
            set => Set(ref _worktool2, value);
        }

        private string _moveway;
        public string MoveWay//输送方式
        {
            get => _moveway;
            set => Set(ref _moveway, value);
        }

        private string _movenumber;
        public string MoveNumber//输送器编号
        {
            get => _movenumber;
            set => Set(ref _movenumber, value);
        }

        private string _worktool1;
        public string WorkTool1//插件夹爪编号
        {
            get => _worktool1;
            set => Set(ref _worktool1, value);
        }

        private string _pcbnumbertext;
        public string PCBNumberText
        {
            get => _pcbnumbertext;
            set => Set(ref _pcbnumbertext, value);
        }

        private string _worknumber1;
        public string WorkNumber1//插件夹爪编号
        {
            get => _worknumber1;
            set => Set(ref _worknumber1, value);
        }

        private string _blocknumber1;
        public string BlockNumber1//插件压块编号1
        {
            get => _blocknumber1;
            set => Set(ref _blocknumber1, value);
        }

        private string _blocknumber2;
        public string BlockNumber2//插件压块编号2
        {
            get => _blocknumber2;
            set => Set(ref _blocknumber2, value);
        }
        //固定在系统中的全局变量
        public ObservableCollection<VarModel> SysVar = new ObservableCollection<VarModel>();

    }
}
