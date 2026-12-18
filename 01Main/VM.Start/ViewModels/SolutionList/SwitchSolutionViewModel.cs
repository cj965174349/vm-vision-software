using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Communination.PLC;
using EventMgrLib;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.PersistentData;
using VM.Start.Services;


namespace VM.Start.ViewModels.SolutionList
{
    public class SwitchSolutionParam
    {
        public int AddrRead { get; set; } = 1000;
        public int AddrWrite { get; set; } = 1002;
        public string  CurKey { get; set; }
        
        public bool Enable { get; set; }
        
    }
    
    public class SwitchSolutionViewModel:NotifyPropertyBase
    {
        private ObservableCollection<string> _comKeys = new ObservableCollection<string>();
        readonly DispatcherTimer _timer = new DispatcherTimer();


        public SwitchSolutionViewModel()
        {
                _timer.Interval = TimeSpan.FromSeconds(3);
                _timer.Tick += (s, e) =>
                {
                    Execute();
                };
                IsTimerEnable = SystemConfig.Ins.SwitchSolutionParam.Enable;
        }
        
        /// <summary>
        /// 定时切换功能是否启用
        /// </summary>
        public bool IsTimerEnable
        {
            get => _timer.IsEnabled;
            set
            {
                if (_timer.IsEnabled == value) return;
                _timer.IsEnabled = value;
                SystemConfig.Ins.SwitchSolutionParam.Enable = value;
                //SystemConfig.Ins.SaveSystemConfig();
                RaisePropertyChanged();
            }
        }




        public ObservableCollection<string> ComKeys
        {
            get => _comKeys;
            private set
            {
                if (_comKeys == value) return;
                _comKeys = value;
                RaisePropertyChanged();
            }
        }

        public string CurKey
        {
            get => SystemConfig.Ins.SwitchSolutionParam.CurKey;
            set
            {
                SystemConfig.Ins.SwitchSolutionParam.CurKey = value;
                //SystemConfig.Ins.SaveSystemConfig();
                RaisePropertyChanged();
            }
        }

        public int AddrRead
        {
            get => SystemConfig.Ins.SwitchSolutionParam.AddrRead;
            set
            {
                SystemConfig.Ins.SwitchSolutionParam.AddrRead = value;
                //SystemConfig.Ins.SaveSystemConfig();
                RaisePropertyChanged();
            }
        }

        public int AddrWrite
        {
            get => SystemConfig.Ins.SwitchSolutionParam.AddrWrite;
            set
            {
                SystemConfig.Ins.SwitchSolutionParam.AddrWrite = value;
                //SystemConfig.Ins.SaveSystemConfig();
                RaisePropertyChanged();
            }
        }

        private long _currentModel = 0;

        public long CurrentModel
        {
            get => _currentModel;
            private set => Set(ref _currentModel, value);
        }


        private bool Execute()
        {
        
            try
            {
                if (string.IsNullOrEmpty(CurKey))
                {
               
                    Logger.AddLog("未选择连接的PLC！", eMsgType.Alarm);
                    return false;
                }

                var plc = Solution.Ins.EPlcManager.Get(CurKey);
                if (plc == null)
                {
                    Logger.AddLog("切换配方：未找到PLC类型：" + CurKey, eMsgType.Alarm);
                    return false;
                }
                plc.Read(AddrRead, new List<VarType>(new[]
                {
                    plc.Int_Type,
                    plc.Int_Type
                }), out var valueList);
                if (valueList == null || valueList.Count == 0)
                {
                    Logger.AddLog("切换配方：PLC 未连接！", eMsgType.Alarm);
                    return false;
                }
                uint A = (uint)(int)valueList[0];
                uint B = (uint)(int)valueList[1];
                long C = (long)A | ((long)B << 32);
                //CurrentModel = Convert.ToInt32(valueList[0]);
                CurrentModel = (long)C;
                var model = SystemConfig.Ins.ProjectModels.FirstOrDefault(x => x.ID == CurrentModel);
                if (model != null)
                {
                    //var pcCurrModel = SystemConfig.Ins.ProjectModels
                    //    .FirstOrDefault(x => x.Path == SystemConfig.Ins.SolutionPathText);
                    //var pcModel = pcCurrModel?.ID ?? -1;
                    // 1. 获取当前路径下的所有配方对象
                    var currentPathModels = SystemConfig.Ins.ProjectModels
                        .Where(x => x.Path == SystemConfig.Ins.SolutionPathText)
                        .ToList();

                    // 2. 提取出这些配方对应的所有 ID
                    var availableIds = currentPathModels.Select(x => x.ID).ToList();

                    long pcModel = -1;

                    // 3. 核心逻辑：优先寻找和 CurrentModel 相等的 ID
                    if (availableIds.Contains(CurrentModel))
                    {
                        // 如果当前读上来的 CurrentModel 就在我们已有的 ID 列表里，直接用 CurrentModel
                        pcModel = CurrentModel;
                    }
                    else
                    {
                        // 如果 CurrentModel 不在列表里（或者这是第一次启动），就取列表里的第一个 ID 作为当前 ID 进行反馈
                        pcModel = availableIds.FirstOrDefault();
                    }
                    int F = (int)(pcModel >> 32);
                    int D = (int)(pcModel & 0xFFFFFFFF);

                    // 回写 PC 当前实际使用的配方 ID。
                    // 读取侧是按两个 Int32（低32位 + 高32位）解析的，写入侧必须用同样的布局，
                    // 否则 PLC 只能看到半个 ID 或一直保持 0。
                    // 注意：这两行原代码被注释掉了，所以界面上填了「写入地址」也从来不会执行写入。
                    try
                    {
                        plc.Write(AddrWrite, new List<object> { D, F },
                            new List<VarType>(new[] { plc.Int_Type, plc.Int_Type }));
                    }
                    catch (Exception exWrite)
                    {
                        Logger.AddLog($"切换配方：回写PLC地址{AddrWrite}失败：{exWrite.Message}", eMsgType.Alarm);
                    }

                    if (model.ID == pcModel) return true;

                    Solution.Ins.StopRun();
                    // --- 新增代码：在打开新项目前，强制关闭所有可能存在的 MessageView 弹窗 ---
                    MessageView.CloseCurrent();
                    // --------------------------------------------------------------
                    EventMgr.Ins.GetEvent<LoadSolutionEvent>().Publish(model);
                    return true;
                }
                //1.只要集合中存在任意一条记录的 ID 等于 CurrentModel，就返回 true


                Logger.AddLog($"切换配方：程序号{CurrentModel}不存在！", eMsgType.Alarm);
                return false;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return false;
            }
        }

        #region Command
        public CommandBase ActivateCommand=>new CommandBase(obj =>
        {
            Loaded();
        });
        

        [NonSerialized] private CommandBase _ExecuteCommand;

        public CommandBase ExecuteCommand
        {
            get { return _ExecuteCommand ?? (_ExecuteCommand = new CommandBase(obj => { Execute(); })); }
        }

        private void Loaded()
        {
            var list = Solution.Ins.EPlcManager.GetList().Select(x => x.Key).ToList();
            ComKeys = new ObservableCollection<string>(list);
            CurKey = SystemConfig.Ins.SwitchSolutionParam.CurKey;
        }

        #endregion       
    }
    
}