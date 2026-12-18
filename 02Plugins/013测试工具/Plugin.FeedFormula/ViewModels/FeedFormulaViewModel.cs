using EventMgrLib;
using Plugin.FeedFormula.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Communination.PLC;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Communacation;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.Services;
using VM.Start.ViewModels;
using System.Net.Sockets;
using System.Threading;
using System.IO;
using static VM.Start.ViewModels.MainViewModel;
using VM.Start.PersistentData;
using MiniExcelLibs;
using System.Windows;
using HandyControl.Controls;
using System.Data;
using static System.Net.Mime.MediaTypeNames;
using System.IO.Compression;
using System.Windows.Controls;
using System.Windows.Media;
using System.Runtime.CompilerServices;
using VM.Start.Dialogs.Views;
using VM.Start.Views;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.Eventing.Reader;
using System.Data.Common;


namespace Plugin.FeedFormula.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        InputImageLink,// 输入图像链接
        Line1,// 线1
        Line2,// 线2
    }

    #endregion

    [Category("测试工具")]// 类别：文件通讯
    [DisplayName("供料器配方")]// 显示名称：PLC读取
    [ModuleImageName("FeedFormula")]// 模块图像名称：PLCWrite
    [Serializable]// 可序列化
    public class FeedFormulaViewModel : ModuleBase
    {


        public override void SetDefaultLink()// 定义PlcWriteViewModel类，继承自ModuleBase类
        {
            // 设置默认链接
        }

        public override bool ExeModule()
        {
            Stopwatch.Restart();// 重启计时器
            

            try
            {
                string filename = SystemConfig.Ins.SolutionPathText;
                FileName = filename.Substring(filename.LastIndexOf('\\') + 1);
                // 检查结尾是否为 .vm 并去掉
                if (FileName.EndsWith(".vm"))
                {
                    FileName = FileName.Substring(0, FileName.Length - 3);
                }
                WorkID = FileName;
                string PLCworkname;
                // 同 Plugin.PlcFormula：PLC 未连接/读失败时驱动不抛异常，只把 varResult
                // 留成空 List，原来直接取 varResult[0] 会抛 ArgumentOutOfRangeException，
                // 被 catch 吞掉后整段切换逻辑（写 PLC + 弹提示）全被跳过。
                // 读不到就本轮跳过，等 PLC 连上下一轮再比对。
                if (!TryReadWorkNumber(out PLCworkname))
                {
                    HandlePlcNotReady();
                    return true;
                }
                _consecutiveReadFailures = 0;
                _plcNotReadySince = DateTime.MinValue;
                // 注意：_lastNotReadyWarnTime 不在这里清，否则网络抖动会变成
                // 「通一次就重置、弹一次」，10 秒限流完全失效。
                _lastConfirmedPlcWorkNumber = PLCworkname;
                if (Solution.FirstExecution && PLCworkname == WorkID)
                {
                    Solution.FirstExecution = false;
                    string warning = "当前配方无需切换（与上个配方一致），若上个配方未生产请逐一核对：" + "\n"
                                   + "1.元器件料号：" + WorkNumber1 + "\n"
                                   + "2.供料方式：" + WorkWay + "\n"
                                   + "3.取料夹爪编号：" + WorkTool1 + "（此项设备复位时自动切换）\n"
                                   + "4.翻转夹爪编号：" + WorkTool2 + "\n"
                                   + "5.输送方式：" + MoveWay + "\n"
                                   + "6.输送器编号：" + MoveNumber + "\n";
                    AddLog(warning);
                    MessageView.Ins.MessageBoxShow(warning, eMsgType.Warn);


                }
                if (PLCworkname!= WorkID) // 检查是否是第一次执行
                {
                    Solution.FirstExecution = false;
                    Loaded();
                   
                var plc = Solution.Ins.EPlcManager.Get(CurKey);// 根据当前Key获取PLC实例
                if (plc != null)
                {
                    SetPLCWriteText();
                    var VarLength = PLCWriteText.Select(x => x.VarType).ToList();// 获取所有变量的类型列表

                    var writeVar = PLCWriteText.Select(x => (object)x.DataObj).ToList();// 获取所有变量的值列表
                                                                                        //foreach (var mVar in PLCWriteText)
                                                                                        //{
                                                                                        //    mVar.DataObj = Prj.GetParamByName(mVar.DataAtrr).Value;// 设置变量的实际数据对象值
                                                                                        //}
                        string TXETA;
                        string TXETB;
                        string TXETC;
                        string TXETD;
                        if (SystemConfig.Ins.WorkTool2 == WorkTool2 || WorkTool2 == "0")
                            { TXETA = "（无需切换）"; }
                        else
                            { TXETA = "（需要切换）"; }
                        if (SystemConfig.Ins.MoveWay == MoveWay || MoveWay == "0")
                            { TXETB = "（无需切换）"; }
                        else
                            { TXETB = "（需要切换）"; }
                        if (SystemConfig.Ins.MoveNumber == MoveNumber )
                            { TXETC = "（无需切换）"; }
                        else
                            { TXETC = "（需要切换）"; }
                        if (SystemConfig.Ins.WorkNumber1 == WorkNumber1 || WorkNumber1 == "0")
                            { TXETD = "（无需清理）"; }
                        else
                            { TXETD = "（需要清理）"; }
                        plc.Write(StartAddress,writeVar,VarLength);// 向PLC写入数据
                        string warning = "当前配方需切换，请核对：" + "\n"
                                   + "1.元器件料号：" + WorkNumber1 + TXETD+"\n"
                                   + "2.供料方式：" + WorkWay + "\n"
                                   + "3.取料夹爪编号：" + WorkTool1 + "（此项设备复位时自动切换）\n"
                                   + "4.翻转夹爪编号：" + WorkTool2 + TXETA + "\n"
                                   + "5.输送方式：" + MoveWay  +"\n"
                                   + "6.治具编号：" + MoveNumber+ TXETC + "\n";
                        AddLog(warning);
                        MessageView.Ins.MessageBoxShow(warning, eMsgType.Warn);
                        if (WorkNumber1 != "0")
                        { SystemConfig.Ins.WorkTool2 = WorkTool2; 
                          SystemConfig.Ins.MoveWay = MoveWay; 
                          SystemConfig.Ins.WorkNumber1 = WorkNumber1;
                          SystemConfig.Ins.MoveNumber = MoveNumber;
                        }


                        ChangeModuleRunStatus(eRunStatus.OK);// 更改模块运行状态为成功
                }
                else
                {
                    ChangeModuleRunStatus(eRunStatus.NG);// 更改模块运行状态为失败
                }

                if (Continue)
                {
                    Prj.ExeModuleName = "";// 如果继续执行标志为真，则设置项目执行模块名称为空
                }
                }
                else
                {
                    // 规格号一致：只同步状态和耗时，避免节点一直停在
                    // 「运行中 + 上一轮耗时」。不走 ChangeModuleRunStatus 是为了不刷日志。
                    SyncRunState(eRunStatus.OK);
                }
                return true;
            }
            catch (Exception ex)
            {
                ChangeModuleRunStatus(eRunStatus.NG);// 更改模块运行状态为失败
                Logger.GetExceptionMsg(ex);// 获取异常信息
                return false;
            }
        }

        public bool Continue { get; set; }// 继续执行标志属性

        public override void AddOutputParams()// 添加输出参数
        {
            AddOutputParam("状态", "bool", ModuleParam.Status == eRunStatus.OK ? true : false);// 添加状态参数
            AddOutputParam("时间", "int", ModuleParam.ElapsedTime);// 添加时间参数
            foreach (var value in Vars)
            {
                switch (value.VarType)
                {
                    case VarType.Int16:// 16位整数
                        AddOutputParam(value.DataName, "int", value.DataObj); // 添加输出参数
                        break;
                    case VarType.Int32:// 32位整数
                        AddOutputParam(value.DataName, "int", value.DataObj);// 添加输出参数
                        break;
                    case VarType.Int64:// 64位整数
                        AddOutputParam(value.DataName, "int", value.DataObj);// 添加输出参数
                        break;
                    case VarType.Float:// 浮点数
                        AddOutputParam(value.DataName, "double", value.DataObj);// 添加输出参数
                        break;
                    case VarType.Double:// 双精度浮点数
                        AddOutputParam(value.DataName, "double", value.DataObj);// 添加输出参数
                        break;
                    case VarType.Bit:// 位
                        AddOutputParam(value.DataName, "bool", value.DataObj);// 添加输出参数
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();// 抛出参数超出范围异常
                }
            }
        }

        

        // 以下部分代码定义了属性、命令和方法
        #region Prop

        private int _repetitions = 1;

        /// <summary>
        /// 模块执行错误 重复写次数
        /// </summary>
        public int Repetitions
        {
            get => _repetitions;
            set
            {
                _repetitions = value;
                RaisePropertyChanged();// 触发属性更改通知
            }
        }

        /// <summary>
        /// 寄存器起始地址
        /// </summary>
        private int _startAddress = 7700;

        public int StartAddress
        {
            get => _startAddress;
            set => Set(ref _startAddress, value, () => { RefreshList();});// 设置寄存器起始地址，并在更改时刷新列表
        }

        /// <summary>
        /// 备注
        /// </summary>
        private string _remarks;

        public string Remarks
        {
            get => _remarks;
            set => Set(ref _remarks, value);// 设置备注
        }
        /// <summary>
        /// 密码
        /// </summary>
        private string _password;

        public string Password
        {
            get => _password;
            set => Set(ref _password, value);// 设置备注
        }

        /// <summary>
        /// 密码文本
        /// </summary>
        private string _passwordtext;

        public string PasswordText
        {
            get => _passwordtext;
            set => Set(ref _passwordtext, value);// 设置备注
        }


        /// <summary>
        /// 规格名称
        /// </summary>
        private string _fileName;

        public string FileName
        {
            get => _fileName;
            set => Set(ref _fileName, value);// 设置备注
        }

        /// <summary>
        /// 新建文件说明
        /// </summary>
        private string _newfileTEST;

        public string NewfileTEST
        {
            get => _newfileTEST;
            set => Set(ref _newfileTEST, value);// 设置备注
        }

        /// <summary>
        /// 新建文件说明2
        /// </summary>
        private string _newfileTEST2;

        public string NewfileTEST2
        {
            get => _newfileTEST2;
            set => Set(ref _newfileTEST2, value);// 设置备注
        }

        /// <summary>
        /// 保存文件说明
        /// </summary>
        private string _savefileTEST;

        public string SavefileTEST
        {
            get => _savefileTEST;
            set => Set(ref _savefileTEST, value);
        }

        /// <summary>
        /// 保存文件说明
        /// </summary>
        private string _savefileTEST2;

        public string SavefileTEST2
        {
            get => _savefileTEST2;
            set => Set(ref _savefileTEST2, value);
        }

        /// <summary>
        /// 工件信息1列表
        /// </summary>
        private List<string> _workpieces1;

        public List<string> WorkPieces1
        {
            get => _workpieces1 ?? (_workpieces1 = new List<string>());// 获取Com口数据列表
            set
            {
                _workpieces1 = value;
                RaisePropertyChanged();// 触发属性更改通知
            }
        }

        /// <summary>
        /// 工件信息1
        /// </summary>
        private string _workpiece1 = "1";

        public string WorkPiece1
        {
            get => _workpiece1;
            set
            {
                _workpiece1 = value;
                string filePath = @"D:\视觉供料器配方.xlsx";
                if (File.Exists(filePath))
                {
                    var rows = MiniExcel.Query<Test>(filePath);
                    foreach (var row in rows)
                    {
                        // 假设第一列是字符串类型
                        if (WorkPiece1 == row.元器件料号.ToString())
                        {
                            WorkNumber1 = row.元器件料号.ToString();
                            WorkName1 = row.元器件名称;
                            WorkWay = row.供料方式;
                            WorkTool1 = row.取料夹爪编号;
                            WorkTool2 = row.翻转夹爪编号;
                            MoveWay = row.输送方式;
                            MoveNumber = row.输送器编号;
                            Work1_X_1 = row.X轴放料位置.ToString();
                            Work1_Y_1 = row.Y轴放料位置.ToString();
                            Work1_Z_1 = row.Z轴放料位置.ToString();
                            Work1_R_1 = row.R轴放料位置.ToString();
                            Work1_X_2 = row.X轴取料位置1.ToString();
                            Work1_Y_2 = row.Y轴取料位置1.ToString();
                            Work1_Z_2 = row.Z轴取料位置1.ToString();
                            Work1_R_2 = row.R轴取料位置1.ToString();
                            Work1_X_3 = row.X轴取料位置2.ToString();
                            Work1_Y_3 = row.Y轴取料位置2.ToString();
                            Work1_Z_3 = row.Z轴取料位置2.ToString();
                            Work1_R_3 = row.R轴取料位置2.ToString();
                            Work1_X_4 = row.X轴取料位置3.ToString();
                            Work1_Y_4 = row.Y轴取料位置3.ToString();
                            Work1_Z_4 = row.Z轴取料位置3.ToString();
                            Work1_R_4 = row.R轴取料位置3.ToString();
                            Work1_Row = row.行数.ToString();
                            Work1_Column = row.列数.ToString();
                            WorkTime = row.柔振时间.ToString();
                            Light = row.打光方式;
                            WorkOver = row.取空盘Y轴值.ToString();
                            WorkZ = row.归正高度.ToString();
                        }
                    }
                }
                
            }
        }

        /// <summary>
        /// 工件名称1
        /// </summary>
        private string _workid = "0";

        public string WorkID
        {
            get => _workid;
            set => Set(ref _workid, value);
        }

        /// <summary>
        /// 工件信息文本1
        /// </summary>
        private string _workpiecetext1 ;

        public string WorkPieceText1
        {
            get => _workpiecetext1;
            set => Set(ref _workpiecetext1, value);
        }

        /// <summary>
        /// 工件料号
        /// </summary>
        private string _worknumber1 = "0";

        public string WorkNumber1
        {
            get => _worknumber1;
            set => Set(ref _worknumber1, value);
        }

        /// <summary>
        /// 工件名称1
        /// </summary>
        private string _workname1 = "0";

        public string WorkName1
        {   
            get => _workname1; 
            set => Set(ref _workname1, value); 
        }

        /// <summary>
        /// 供料方式列表
        /// </summary>
        private List<string> _workwaytext;

        public List<string> WorkWayText
        {
            get => _workwaytext ?? (_workwaytext = new List<string>() { "盘装", "柔振" });
            set
            {
                _workwaytext = value.Where(v => v == "盘装" || v == "柔振").ToList();

            }
        }
        /// <summary>
        /// 供料方式
        /// </summary>
        private string _workway = "0";
        public string WorkWay
        {
            get => _workway;
            set => Set(ref _workway, value);
        }


        /// <summary>
        /// 工件夹爪编号列表
        /// </summary>
        private List<string> _worktool1text;

        public List<string> WorkTool1Text
        {
            get => _worktool1text ?? (_worktool1text = new List<string>() { "1_1", "1_2","1_3", "1_4" });
            set
            {
                _worktool1text = value.Where(v => v == "1_1" || v == "1_2"|| v == "1_3"|| v == "1_4" ).ToList();

            }
        }


        /// <summary>
        /// 工件夹爪编号
        /// </summary>
        private string _worktool1 = "0";
        public string WorkTool1
        {   
            get => _worktool1; 
            set => Set(ref _worktool1, value); 
        }

        /// <summary>
        /// 打光方式列表
        /// </summary>
        private List<string> _lighttext;

        public List<string> LightText
        {
            get => _lighttext ?? (_lighttext = new List<string>() { "全关", "上光开", "背光开", "全开" });
            set
            {
                _lighttext = value.Where(v => v == "全关" || v == "上光开" || v == "背光开" || v == "全开").ToList();

            }
        }
        /// <summary>
        /// 打光编号
        /// </summary>
        private string _light = "0";
        public string Light
        {
            get => _light;
            set => Set(ref _light, value);
        }
        /// <summary>
        /// 翻转夹爪编号
        /// </summary>
        private string _worktool2 = "0";
        public string WorkTool2
        {
            get => _worktool2;
            set => Set(ref _worktool2, value);
        }

        /// <summary>
        /// 翻转夹爪编号列表
        /// </summary>
        private List<string> _worktool2text;

        public List<string> WorkTool2Text
        {
            get => _worktool2text ?? (_worktool2text = new List<string>() { "2_1", "2_2", "2_3", "2_4" });
            set
            {
                _worktool2text = value.Where(v => v == "2_1" || v == "2_2" || v == "2_3" || v == "1_4").ToList();

            }
        }

        /// <summary>
        /// 输送方式列表
        /// </summary>
        private List<string> _movewaytext;

        public List<string> MoveWayText
        {
            get => _movewaytext ?? (_movewaytext = new List<string>() { "链条","治具链条" });
            set
            {
                _movewaytext = value.Where(v => v == "链条" || v == "治具链条").ToList();

            }
        }
        /// <summary>
        /// 输送方式
        /// </summary>
        private string _moveway = "0";
        public string MoveWay
        {
            get => _moveway;
            set => Set(ref _moveway, value);
        }

        /// <summary>
        /// 输送器编号
        /// </summary>
        private string _movenumber = "0";
        public string MoveNumber
        {
            get => _movenumber;
            set => Set(ref _movenumber, value);
        }
        /// <summary>
        /// 输送器编号列表
        /// </summary>
        private List<string> _movenumbertext;

        public List<string> MoveNumberText
        {
            get => _movenumbertext ?? (_movenumbertext = new List<string>() { "无", "Z001","Z002","Z003","Z004" });
            set
            {
                _movenumbertext = value.Where(v => v == "无" || v == "Z001"|| v == "Z002"|v == "Z003"|v == "Z004" ).ToList();

            }
        }
        /// <summary>11111111111111111111111111111111111111111111111111111
        /// X轴放料位置
        /// </summary>
        private string   _work1_x_1 = "0";
        public string Work1_X_1
        {   
            get => _work1_x_1; 
            set => Set(ref _work1_x_1, value); 
        }

        /// <summary>1111111111111111111111111111111111111111111111111111
        /// Y轴放料位置
        /// </summary>
        private string _work1_y_1 = "0";
        public string Work1_Y_1
        {   
            get => _work1_y_1; 
            set => Set(ref _work1_y_1, value); 
        }

        /// <summary>222222222222222222222222222222222222222222222222222222
        /// Z轴放料位置
        /// </summary>
        private string _work1_z_1 = "0";
        public string Work1_Z_1
        {   
            get => _work1_z_1;    
            set => Set(ref _work1_z_1, value); 
        }

        /// <summary>222222222222222222222222222222222222222222222222222222
        /// R轴放料位置
        /// </summary>
        private string _work1_r_1 = "0";
        public string Work1_R_1
        {
            get => _work1_r_1;
            set => Set(ref _work1_r_1, value);
        }

        /// <summary>333333333333333333333333333333333333333333333333333333
        /// X轴取料位置1
        /// </summary>
        private string _work1_x_2 = "0";
        public string Work1_X_2
        {   
            get => _work1_x_2;    
            set => Set(ref _work1_x_2, value); 
        }

        /// <summary>3333333333333333333333333333333333333333333333333333333
        /// Y轴取料位置1
        /// </summary>
        private string _work1_y_2 = "0";
        public string Work1_Y_2
        {   
            get => _work1_y_2;    
            set => Set(ref _work1_y_2, value); 
        }

        /// <summary>44444444444444444444444444444444444444444444444444444444
        /// Z轴取料位置1
        /// </summary>
        private string _work1_z_2 = "0";
        public string Work1_Z_2
        {
            get => _work1_z_2;
            set => Set(ref _work1_z_2, value);
        }
        /// <summary>444444444444444444444444444444444444444444444444444444444
        /// R轴取料位置1
        /// </summary>
        private string _work1_r_2 = "0";
        public string Work1_R_2
        {   
            get => _work1_r_2;    
            set => Set(ref _work1_r_2, value); 
        }
        /// <summary>555555555555555555555555555555555555555555555555555555555
        /// X轴取料位置2
        /// </summary>
        private string _work1_x_3 = "0";
        public string Work1_X_3
        {   
            get => _work1_x_3;    
            set => Set(ref _work1_x_3, value); 
        }
        /// <summary>555555555555555555555555555555555555555555555555555555555
        /// Y轴取料位置2
        /// </summary>
        private string _work1_y_3 = "0";
        public string Work1_Y_3
        {   
            get => _work1_y_3;    
            set => Set(ref _work1_y_3, value); 
        }

        /// <summary>66666666666666666666666666666666666666666666666666666666666
        /// Z轴取料位置2
        /// </summary>
        private string _work1_z_3 = "0";
        public string Work1_Z_3
        {
            get => _work1_z_3;
            set => Set(ref _work1_z_3, value);
        }

        /// <summary>66666666666666666666666666666666666666666666666666666666666
        /// R轴取料位置2
        /// </summary>
        private string _work1_r_3 = "0";
        public string Work1_R_3
        {   
            get => _work1_r_3;    
            set => Set(ref _work1_r_3, value); 
        }

        /// <summary>7777777777777777777777777777777777777777777777777777777777777777
        /// X轴取料位置3
        /// </summary>
        private string _work1_x_4 = "0";
        public string Work1_X_4
        {   
            get => _work1_x_4;    
            set => Set(ref _work1_x_4, value); 
        }

        /// <summary>77777777777777777777777777777777777777777777777777777777777777777777777
        /// Y轴取料位置3
        /// </summary>
        private string _work1_y_4 = "0";
        public string Work1_Y_4
        {   
            get => _work1_y_4;    
            set => Set(ref _work1_y_4, value); 
        }
        /// <summary>888888888888888888888888888888888888888888888888888888888888888888888888888
        /// Z轴取料位置3
        /// </summary>
        private string _work1_z_4 = "0";
        public string Work1_Z_4
        {
            get => _work1_z_4;
            set => Set(ref _work1_z_4, value);
        }
        /// <summary>888888888888888888888888888888888888888888888888888888888888888888888888888
        /// R轴取料位置3
        /// </summary>
        private string _work1_r_4 = "0";
        public string Work1_R_4
        {   
            get => _work1_r_4;    
            set => Set(ref _work1_r_4, value); 
        }
        /// <summary>99999999999999999999999999999999999999999999999999999999999999999999999999999
        /// 行数
        /// </summary>
        private string   _work1_row = "0";
        public string Work1_Row
        {   
            get => _work1_row;    
            set => Set(ref _work1_row, value); 
        }
        /// <summary>99999999999999999999999999999999999999999999999999999999999999999999999999999
        /// 列数
        /// </summary>
        private string _work1_column = "0";
        public string Work1_Column
        {
            get => _work1_column;
            set => Set(ref _work1_column, value);
        }

        /// <summary>99999999999999999999999999999999999999999999999999999999999999999999999999999
        /// 柔振时间
        /// </summary>
        private string _worktime = "0";
        public string WorkTime
        {
            get => _worktime;
            set => Set(ref _worktime, value);
        }

        /// <summary>99999999999999999999999999999999999999999999999999999999999999999999999999999
        /// 取空盘Y轴位置
        /// </summary>
        private string _workover = "0";
        public string WorkOver
        {
            get => _workover;
            set => Set(ref _workover, value);
        }

        /// <summary>99999999999999999999999999999999999999999999999999999999999999999999999999999
        /// 归正Z轴位置
        /// </summary>
        private string _workz = "0";
        public string WorkZ
        {
            get => _workz;
            set => Set(ref _workz, value);
        }


        /// <summary>
        /// Com口数据,用来显示KEY列表数据源
        /// </summary>
        private List<string> _comKeys;

        public List<string> ComKeys
        {
            get => _comKeys ?? (_comKeys = new List<string>());// 获取Com口数据列表
            set
            {
                _comKeys = value;
                RaisePropertyChanged();// 触发属性更改通知
            }
        }




        /// <summary>
        /// 当前Key
        /// </summary>
        private string _curKey = "";

        public string CurKey
        {
            get => _curKey;
            set => Set(ref _curKey, value);// 设置当前Key
        }

        private ObservableCollection<EcomData> _vars = new ObservableCollection<EcomData>();



        /// <summary>
        /// 变量
        /// </summary>
        public ObservableCollection<EcomData> Vars
        {
            get => _vars;
            set
            {
                _vars = value;
                RaisePropertyChanged();// 触发属性更改通知
            }
        }

        private ObservableCollection<EcomData> _plcreadtext = new ObservableCollection<EcomData>();



        /// <summary>
        /// 读取变量
        /// </summary>
        public ObservableCollection<EcomData> PLCReadText
        {
            get => _plcreadtext;
            set
            {
                _plcreadtext = value;
                RaisePropertyChanged();// 触发属性更改通知
            }
        }

        private ObservableCollection<EcomData> _plcwritetext = new ObservableCollection<EcomData>();



        /// <summary>
        /// 写入变量
        /// </summary>
        public ObservableCollection<EcomData> PLCWriteText
        {
            get => _plcwritetext;
            set
            {
                _plcwritetext = value;
                RaisePropertyChanged();// 触发属性更改通知
            }
        }







        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            //WorkID = SystemConfig.Ins.CurrentProjectID.ToString();
            ComKeys = Solution.Ins.EPlcManager.GetList().Select(x=>x.Key).ToList();// 加载PLC Key列表
            if (string.IsNullOrEmpty(CurKey))
            {
                CurKey = ComKeys.FirstOrDefault();// 如果当前Key为空，则设置为第一个Key
            }
            string filename = SystemConfig.Ins.SolutionPathText;
            FileName = filename.Substring(filename.LastIndexOf('\\') + 1);
            // 检查结尾是否为 .vm 并去掉
            if (FileName.EndsWith(".vm"))
            {
                FileName = FileName.Substring(0, FileName.Length - 3);
            }
            //读取规格号对应料号
            string filePath1 = @"D:\视觉供料器规格号.xlsx";
            if (File.Exists(filePath1))
            {
                var filenames = MiniExcel.Query<Test1>(filePath1);
                foreach (var name in filenames)
                {
                    if (FileName==name.规格号.ToString())
                    {
                        WorkPiece1 = name.元器件料号.ToString();
                        _workpiece1 = name.元器件料号.ToString();
                        WorkNumber1= name.元器件料号.ToString();
                        
                        
                    }
                }
            }
            SetPLCWriteText();
            SetPLCReadText();

        }


        public void SetPLCReadText()
        {
            // 创建一个新的 ObservableCollection<EcomData>
            ObservableCollection<EcomData> newCollection = new ObservableCollection<EcomData>();

            // 向新集合中添加一些 EcomData 对象
                newCollection.Add(new EcomData
                {
                    DataID = 0,
                    DataAtrr = "int",
                    DataType = "int",
                    VarType = VarType.Int32,
                    DataName = 1.ToString(),
                    DataObj = 0
                });
                newCollection.Add(new EcomData
                {
                    DataID = 1,
                    DataAtrr = "int",
                    DataType = "int",
                    VarType = VarType.Int32,
                    DataName = 2.ToString(),
                    DataObj = 0
                });
            // 将新的集合赋值给 PLCReadText 属性
            PLCReadText = newCollection;
        }

        /// <summary>
        /// 读取 PLC 里保存的规格号（两个 32 位寄存器拼成 64 位）。
        ///
        /// 原实现直接取 varResult[0]、varResult[1]，但 PLC 驱动在「未连接 / 读失败 /
        /// 返回数据不足」时并不抛异常，只是把 varResult 留成空 List（或少一个元素）。
        /// 一旦赶上切换配方时先 DisConnectAll、后台再 Connect 的窗口，就会抛
        /// ArgumentOutOfRangeException，被 ExeModule 的 catch 吞掉，导致整段切换逻辑
        /// 全被跳过。这里最多试 3 次（0 / 150 / 300ms），仍读不到就返回 false。
        /// </summary>
        private bool TryReadWorkNumber(out string plcWorkNumber)
        {
            plcWorkNumber = null;

            var plc = Solution.Ins.EPlcManager.Get(CurKey);// 根据当前Key获取PLC实例
            if (plc == null)
            {
                LogReadSkipped("未找到 PLC 通讯对象，请检查配方工具的通讯设置");
                _consecutiveReadFailures++;
                return false;
            }

            if (_plcreadtext.Count == 0) { SetPLCReadText(); }
            var varLength = _plcreadtext.Select(x => x.VarType).ToList();// 获取所有变量的类型列表

            // 连续失败时只试 1 次：PLC 真断了的话，每轮都重试 3 次会把整个流程拖慢
            int attempts = _consecutiveReadFailures == 0 ? 3 : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (attempt > 0) Thread.Sleep(150);

                List<object> varResult = null;
                try
                {
                    plc.Read(StartAddress + 44, varLength, out varResult);// 从PLC读取数据
                }
                catch (Exception ex)
                {
                    varResult = null;
                    Logger.AddLog($"[上料配方] 读取 PLC 规格号异常：{ex.Message}", eMsgType.Warn);
                }

                // 两个 int 必须都在：只回来一个时取 [1] 照样越界
                if (varResult != null && varResult.Count >= 2
                    && varResult[0] is int && varResult[1] is int)
                {
                    uint A = (uint)(int)varResult[0];
                    uint B = (uint)(int)varResult[1];
                    long C = (long)A | ((long)B << 32);
                    plcWorkNumber = C.ToString();
                    return true;
                }
            }

            _consecutiveReadFailures++;
            return false;
        }

        /// <summary>
        /// 读不到 PLC 规格号时的处理。
        /// 状态绝不能用 OK（绿色对勾等于「已切换」）；10 秒内的正常重连窗口只显示
        /// 「未执行」，超过阈值才变红。
        ///
        /// 本模块每圈都会读 PLC，与有没有切配方无关。若断了就一律弹窗，
        /// 稳定生产时 PLC 抖动会变成反复停线等人按。这里区分两种情况：
        ///   · 刚加载方案（FirstExecution）→ 一定有一次参数待写入 → 弹窗；
        ///   · 生产中且上次读到的号就是当前号 → 只是通讯断了 → 只变红 + 限流日志。
        /// </summary>
        private void HandlePlcNotReady()
        {
            ModuleParam.Status = eRunStatus.NotRun;
            ModuleParam.ElapsedTime = Stopwatch.ElapsedMilliseconds;

            var now = DateTime.Now;
            if (_plcNotReadySince == DateTime.MinValue) _plcNotReadySince = now;

            if ((now - _plcNotReadySince).TotalSeconds < PlcNotReadyWarnSeconds) return;

            ModuleParam.Status = eRunStatus.NG;

            // 纯通讯故障：方案已加载过、PLC 内号也是当前号 → 没有待办写入，不弹窗
            if (!Solution.FirstExecution && _lastConfirmedPlcWorkNumber == WorkID)
            {
                LogReadSkipped("PLC 通讯异常（PLC 内规格号已是当前号，仅通讯中断）");
                return;
            }

            if ((now - _lastNotReadyWarnTime).TotalSeconds < PlcNotReadyRepeatSeconds) return;
            _lastNotReadyWarnTime = now;

            string msg = "上料配方读取 PLC 规格号失败，当前配方【未切换】。\n\n"
                       + "请检查 PLC 通讯是否正常。确认后流程会继续运行，"
                       + "PLC 连上后会自动完成配方切换。";
            Logger.AddLog("[上料配方] 读取 PLC 规格号失败，配方未切换（PLC 未连接）", eMsgType.Error);
            try
            {
                MessageView.Ins.MessageBoxShow(msg, eMsgType.Error);
            }
            catch (Exception ex)
            {
                Logger.AddLog("[上料配方] 提示窗口显示失败：" + ex.Message, eMsgType.Warn);
            }
        }

        /// <summary>连续读不到超过这个秒数才判定为「真断了」，小于它算正常重连窗口。</summary>
        private const int PlcNotReadyWarnSeconds = 10;

        /// <summary>判定为真断后，重复弹窗的间隔（秒）。</summary>
        private const int PlcNotReadyRepeatSeconds = 10;

        [NonSerialized] private DateTime _plcNotReadySince = DateTime.MinValue;
        [NonSerialized] private DateTime _lastNotReadyWarnTime = DateTime.MinValue;
        [NonSerialized] private int _consecutiveReadFailures;

        /// <summary>
        /// 上一次从 PLC 成功读回的规格号（内存值）。
        /// 用来区分「纯通讯故障」和「有待办切换」，避免稳定生产时 PLC 抖一下就弹窗停线。
        /// </summary>
        [NonSerialized] private string _lastConfirmedPlcWorkNumber;

        /// <summary>读失败提示限流：循环运行时每轮都会调用，10 秒内只记一条。</summary>
        [NonSerialized]
        private DateTime _lastReadSkipLogTime = DateTime.MinValue;

        private void LogReadSkipped(string reason)
        {
            var now = DateTime.Now;
            if ((now - _lastReadSkipLogTime).TotalSeconds < 10) return;
            _lastReadSkipLogTime = now;
            Logger.AddLog($"[上料配方] 本轮跳过配方切换校验：{reason}", eMsgType.Warn);
        }

        /// <summary>
        /// 只同步界面状态与耗时，不写执行日志。
        /// ChangeModuleRunStatus() 每调一次都会往 Info 日志记一行，循环运行时会把日志刷爆。
        /// </summary>
        private void SyncRunState(eRunStatus status)
        {
            ModuleParam.Status = status;
            ModuleParam.ElapsedTime = Stopwatch.ElapsedMilliseconds;
        }
        public void SetPLCWriteText()
        {
            // 创建一个新的 ObservableCollection<EcomData>
            ObservableCollection<EcomData> newCollection = new ObservableCollection<EcomData>();

            // 向新集合中添加一些 EcomData 对象

                newCollection.Add(new EcomData
                {
                    DataID = 0,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 1.ToString(),
                    DataObj = (float.Parse(Work1_X_1) * 1).ToString()
                }); 
                newCollection.Add(new EcomData
                {
                    DataID = 1,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 2.ToString(),
                    DataObj = (float.Parse(Work1_Y_1) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 2,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 3.ToString(),
                    DataObj = (float.Parse(Work1_Z_1) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 3,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 4.ToString(),
                    DataObj = (double.Parse(Work1_R_1) * 1).ToString()
                });

            ///////////////////////////////////////////////////////////////////////
                newCollection.Add(new EcomData
                {
                    DataID = 4,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 5.ToString(),
                    DataObj = (float.Parse(Work1_X_2) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 5,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 6.ToString(),
                    DataObj = (float.Parse(Work1_Y_2) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 6,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 7.ToString(),
                    DataObj = (float.Parse(Work1_Z_2) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 7,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 8.ToString(),
                    DataObj = (float.Parse(Work1_R_2) * 1).ToString()
                });
            ///////////////////////////////////////////////////////////////////////
                newCollection.Add(new EcomData
                {
                    DataID = 8,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 9.ToString(),
                    DataObj = (float.Parse(Work1_X_3) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 9,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 10.ToString(),
                    DataObj = (float.Parse(Work1_Y_3) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 10,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 11.ToString(),
                    DataObj = (float.Parse(Work1_Z_3) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 11,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 12.ToString(),
                    DataObj = (float.Parse(Work1_R_3) * 1).ToString()
                });
            ///////////////////////////////////////////////////////////////////////
                newCollection.Add(new EcomData
                {
                    DataID = 12,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 13.ToString(),
                    DataObj = (float.Parse(Work1_X_4) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 13,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 14.ToString(),
                    DataObj = (float.Parse(Work1_Y_4) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 14,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 15.ToString(),
                    DataObj = (float.Parse(Work1_Z_4) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 15,
                    DataType = "Float",
                    VarType = VarType.Float,
                    DataName = 16.ToString(),
                    DataObj = (float.Parse(Work1_R_4) * 1).ToString()
                });
            ///////////////////////////////////////////////////////////////////////
                newCollection.Add(new EcomData
                {
                    DataID = 16,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 17.ToString(),
                    DataObj = (double.Parse(Work1_Row) * 1).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 17,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 18.ToString(),
                    DataObj = (double.Parse(Work1_Column) * 1).ToString()
                });
            if(MoveWay == "链条") 
            { 
                newCollection.Add(new EcomData
                {
                    DataID = 18,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 19.ToString(),
                    DataObj = (double.Parse("1") * 1).ToString()
                }); 
            }
            if (MoveWay == "直振")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 18,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 19.ToString(),
                    DataObj = (double.Parse("2") * 1).ToString()
                });
            }
            if (MoveWay != "链条" && MoveWay != "直振")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 18,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 19.ToString(),
                    DataObj = (double.Parse("0") * 1).ToString()
                });
            }
            if (WorkTool1 == "1_1")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 19,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 20.ToString(),
                    DataObj = (double.Parse("1") * 1).ToString()
                });
            }
            if (WorkTool1 == "1_2")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 19,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 20.ToString(),
                    DataObj = (double.Parse("2") * 1).ToString()
                });
            }
            if (WorkTool1 == "1_3")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 19,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 20.ToString(),
                    DataObj = (double.Parse("3") * 1).ToString()
                });
            }
            if (WorkTool1 == "1_4")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 19,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 20.ToString(),
                    DataObj = (double.Parse("4") * 1).ToString()
                });
            }
            if (WorkTool1 != "1_1"&& WorkTool1 != "1_2"&& WorkTool1 != "1_3")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 19,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 20.ToString(),
                    DataObj = (double.Parse("0") * 1).ToString()
                });
            }
                newCollection.Add(new EcomData
                {
                    DataID = 20,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 21.ToString(),
                    DataObj = (double.Parse(WorkTime) * 1).ToString()
                });
            if (Light == "全关")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 21,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 22.ToString(),
                    DataObj = (double.Parse("0") * 1).ToString()
                });
            }
            if (Light == "上光开")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 21,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 22.ToString(),
                    DataObj = (double.Parse("1") * 1).ToString()
                });
            }
            if (Light == "背光开")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 21,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 22.ToString(),
                    DataObj = (double.Parse("2") * 1).ToString()
                });
            }
            if (Light == "全开")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 21,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 22.ToString(),
                    DataObj = (double.Parse("3") * 1).ToString()
                });
            }

            newCollection.Add(new EcomData
            {
                DataID = 22,
                DataType = "int64",
                VarType = VarType.Int64,
                DataName = 23.ToString(),
                DataObj = (double.Parse(WorkID) * 1).ToString()
            });

            newCollection.Add(new EcomData
            {
                DataID = 24,
                DataType = "Float",
                VarType = VarType.Float,
                DataName = 24.ToString(),
                DataObj = (float.Parse(WorkOver) * 1).ToString()
            });

            newCollection.Add(new EcomData
            {
                DataID = 25,
                DataType = "Float",
                VarType = VarType.Float,
                DataName = 25.ToString(),
                DataObj = (float.Parse(WorkZ) * 1).ToString()
            });
            if (MoveNumber == "无")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 26,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 26.ToString(),
                    DataObj = (double.Parse("0") * 1).ToString()
                });
            }
            else
            {
                newCollection.Add(new EcomData
                {
                    DataID = 26,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 26.ToString(),
                    DataObj = (double.Parse("1") * 1).ToString()
                });
            }
            // 将新的集合赋值给 PLCReadText 属性
            PLCWriteText = newCollection;
        }

        //数据筛选验证***********************************************

        //数据筛选验证***********************************************

        [NonSerialized] private CommandBase _linkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_linkCommand != null) return _linkCommand;// 如果LinkCommand不为空则返回
                //以GUID+类名作为筛选器
                EventMgr.Ins.GetEvent<VarChangedEvent>()
                    .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));// 订阅VarChangedEvent事件
                _linkCommand = new CommandBase((obj) =>
                {
                    switch (obj)
                    {
                        case PLCDataWriteReadTypeEnum.布尔:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "bool,bool[]");// 获取模块列表
                            break;
                        case PLCDataWriteReadTypeEnum.整型:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "int,int[]");// 获取模块列表
                            break;
                        case PLCDataWriteReadTypeEnum.浮点:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");// 获取模块列表
                            break;
                        case PLCDataWriteReadTypeEnum.字符串:
                            break;
                        default:
                            throw new ArgumentOutOfRangeException();// 抛出参数超出范围异常
                    }

                    EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},LinkText");// 发布OpenVarLinkViewEvent事件
                });
                return _linkCommand;
            }
        }


        //执行按钮对应程序
        [NonSerialized] private CommandBase _executeCommand;

        public CommandBase ExecuteCommand
        {
            get { return _executeCommand ?? (_executeCommand = new CommandBase((obj) => {
                Stopwatch.Restart();// 重启计时器


                try
                {
                    

                    var plc = Solution.Ins.EPlcManager.Get(CurKey);// 根据当前Key获取PLC实例
                    if (plc != null)
                    {
                        SetPLCWriteText();
                        var VarLength = PLCWriteText.Select(x => x.VarType).ToList();// 获取所有变量的类型列表

                        var writeVar = PLCWriteText.Select(x => (object)x.DataObj).ToList();// 获取所有变量的值列表
                                                                                            //foreach (var mVar in PLCWriteText)
                                                                                            //{
                                                                                            //    mVar.DataObj = Prj.GetParamByName(mVar.DataAtrr).Value;// 设置变量的实际数据对象值
                                                                                            //}
                        plc.Write(StartAddress, writeVar, VarLength);// 向PLC写入数据
                       
                        ChangeModuleRunStatus(eRunStatus.OK);// 更改模块运行状态为成功
                    }
                    else
                    {
                        ChangeModuleRunStatus(eRunStatus.NG);// 更改模块运行状态为失败
                    }

                    if (Continue)
                    {
                        Prj.ExeModuleName = "";// 如果继续执行标志为真，则设置项目执行模块名称为空
                    }

                    
                }
                catch (Exception ex)
                {
                    ChangeModuleRunStatus(eRunStatus.NG);// 更改模块运行状态为失败
                    Logger.GetExceptionMsg(ex);// 获取异常信息
                    
                }
            })); }// 执行命令
        }

        //关闭按钮对应程序
        [NonSerialized] private CommandBase _confirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _confirmCommand ?? (_confirmCommand = new CommandBase((obj) =>
                {
                    var view = this.ModuleView as Views.FeedFormula;
                    view?.Close();// 关闭视图
                }));
            }
        }
        

            public class Test
        {
            
            public double 元器件料号 { get; set; }
            public string 元器件名称 { get; set; }
            public string 供料方式 { get; set; }
            public string 取料夹爪编号 { get; set; }
            public string 翻转夹爪编号 { get; set; }
            public string 输送方式 { get; set; }
            public string 输送器编号 { get; set; }
            public double X轴放料位置 { get; set; }
            public double Y轴放料位置 { get; set; }
            public double Z轴放料位置 { get; set; }
            public double R轴放料位置 { get; set; }
            public double X轴取料位置1 { get; set; }
            public double Y轴取料位置1 { get; set; }
            public double Z轴取料位置1 { get; set; }
            public double R轴取料位置1 { get; set; }
            public double X轴取料位置2 { get; set; }
            public double Y轴取料位置2 { get; set; }
            public double Z轴取料位置2 { get; set; }
            public double R轴取料位置2 { get; set; }
            public double X轴取料位置3 { get; set; }
            public double Y轴取料位置3 { get; set; }
            public double Z轴取料位置3 { get; set; }
            public double R轴取料位置3 { get; set; }
            public double 行数 { get; set; }
            public double 列数 { get; set; }

            public double 柔振时间 { get; set; }

            public string 打光方式 { get; set; }

            public double 取空盘Y轴值 { get; set; }

            public double 归正高度 { get; set; }
        }

            public class Test1
        {
            public string 规格号 { get; set; }
            public double 元器件料号 { get; set; }
        }
        
        //新建文件按钮对应程序

        [NonSerialized] private CommandBase _newfileCommand;
        public CommandBase NewFileCommand
        {
            get { return _newfileCommand ?? (_newfileCommand = new CommandBase( (obj) => 
                    {
                        // 定义文件路径
                        string filePath = @"D:\视觉供料器配方.xlsx";
                        string filePath1 = @"D:\视觉供料器规格号.xlsx";
                        if (!File.Exists(filePath))
                        {
                            // 定义列标题
                            var data = new List<Test>
                            {new Test { 元器件料号 = 110001,元器件名称="110001",供料方式="110001",取料夹爪编号="110001",翻转夹爪编号="110001",输送方式="110001",输送器编号="110001",X轴放料位置=110001,Y轴放料位置=110001,Z轴放料位置=110001,R轴放料位置=110001,X轴取料位置1=110001,Y轴取料位置1=110001,Z轴取料位置1=110001, R轴取料位置1=110001,X轴取料位置2=110001,Y轴取料位置2=110001,Z轴取料位置2=110001,R轴取料位置2=110001,X轴取料位置3=110001,Y轴取料位置3=110001,Z轴取料位置3=110001,R轴取料位置3=110001,行数=110001,列数=110001 ,柔振时间=110001,打光方式="110001" ,取空盘Y轴值=110001,归正高度=110001},
                             new Test { 元器件料号 = 110002,元器件名称="110002",供料方式="110002",取料夹爪编号="110002",翻转夹爪编号="110002",输送方式="110002",输送器编号="110002",X轴放料位置=110002,Y轴放料位置=110002,Z轴放料位置=110002,R轴放料位置=110002,X轴取料位置1=110002,Y轴取料位置1=110002,Z轴取料位置1=110002, R轴取料位置1=110002,X轴取料位置2=110002,Y轴取料位置2=110002,Z轴取料位置2=110002,R轴取料位置2=110002,X轴取料位置3=110002,Y轴取料位置3=110002,Z轴取料位置3=110002,R轴取料位置3=110002,行数=110002,列数=110002 ,柔振时间=110002,打光方式="110002" ,取空盘Y轴值=110002,归正高度=110002},

                            };
                            
                            // 使用MiniExcel写入数据
                            MiniExcel.SaveAs(filePath, data);

                            NewfileTEST = "视觉供料器配方文件创建完成！";
                        }
                        else
                        {
                            NewfileTEST = "视觉供料器配方文件已存在，创建失败！";
                            
                        }
                        if (!File.Exists(filePath1))
                        {
                            var project = new List<Test1>
                            {
                                new Test1{ 规格号 = "88888888",元器件料号 = 110001} ,
                            };
                            MiniExcel.SaveAs(filePath1, project);
                            NewfileTEST2 = "视觉供料器规格号文件创建完成！";
                        }
                        else
                        {
                            NewfileTEST2 = "视觉供料器规格号文件已存在，创建失败！";
                        }
                    })); 
                }// 执行命令
        }

        //刷新按钮对应程序

        [NonSerialized] private CommandBase _refreshCommand;
        public CommandBase RefreshCommand
        {
            get
            {
                return _refreshCommand?? (_refreshCommand = new CommandBase((obj) =>
                {
                    string filename = SystemConfig.Ins.SolutionPathText;
                    FileName = filename.Substring(filename.LastIndexOf('\\') + 1);
                    // 检查结尾是否为 .vm 并去掉
                    if (FileName.EndsWith(".vm"))
                    {
                        FileName = FileName.Substring(0, FileName.Length - 3);
                    }
                    //读取规格号对应料号
                    string filePath1 = @"D:\视觉供料器规格号.xlsx";
                    if (File.Exists(filePath1))
                    {
                        var filenames = MiniExcel.Query<Test1>(filePath1);
                        foreach (var name in filenames)
                        {
                            if (FileName == name.规格号.ToString())
                            {
                                //WorkPiece1 = name.元器件料号1;
                                WorkNumber1 = name.元器件料号.ToString();
                                
                            }
                        }
                    }
                    //读取视觉料号配方
                        string filePath = @"D:\视觉供料器配方.xlsx";
                    if (File.Exists(filePath))
                    {
                        var rows = MiniExcel.Query<Test>(filePath);
                        WorkPieces1 = new List<string>();
                        foreach (var row in rows)
                        {
                            // 假设第一列是字符串类型
                            if (row.元器件料号 != null)
                            {
                                WorkPieces1.Add(row.元器件料号.ToString());
                            }
                        }

                        

                    }


                }
                ));
            }
        }

        //文件保存按钮对应程序

        [NonSerialized] private CommandBase _savefileCommand;
        public CommandBase SaveFileCommand
        {
            get
            {
                return _savefileCommand ?? (_savefileCommand = new CommandBase((obj) =>
                {
                    // 定义文件路径
                    if (Password == null)
                    { PasswordText ="请输入密码！！！" ; return; }
                    if (Password == "123456")
                    { PasswordText = "密码正确！！！"; }
                    else
                    { PasswordText = "密码错误，请重新输入！！！"; return; }
                    string filePath = @"D:\视觉供料器配方.xlsx";
                    
                    var rowtext = new List<Test>();
                    
                    if (File.Exists(filePath))
                    {
                        SavefileTEST = "配方更新中！";
                        int a = 0;//数据工件一更新标记
                        
                        var rows = MiniExcel.Query<Test>(filePath);
                        
                        foreach (var row in rows)
                        {
                            if (WorkNumber1 == row.元器件料号.ToString())//更新已有的数据
                            {
                                if (WorkNumber1 == row.元器件料号.ToString())//更新和第一个工件相关数据
                                {
                                    var newRow = new Test
                                    {
                                        元器件料号 = double.Parse(WorkNumber1),
                                        元器件名称 = WorkName1,
                                        供料方式 = WorkWay,
                                        取料夹爪编号 = WorkTool1,
                                        翻转夹爪编号 = WorkTool2,
                                        输送方式 = MoveWay,
                                        输送器编号 = MoveNumber,
                                        X轴放料位置 = double.Parse(Work1_X_1),
                                        Y轴放料位置 = double.Parse(Work1_Y_1),
                                        Z轴放料位置 = double.Parse(Work1_Z_1),
                                        R轴放料位置 = double.Parse(Work1_R_1),
                                        X轴取料位置1 = double.Parse(Work1_X_2),
                                        Y轴取料位置1 = double.Parse(Work1_Y_2),
                                        Z轴取料位置1 = double.Parse(Work1_Z_2),
                                        R轴取料位置1 = double.Parse(Work1_R_2),
                                        X轴取料位置2 = double.Parse(Work1_X_3),
                                        Y轴取料位置2 = double.Parse(Work1_Y_3),
                                        Z轴取料位置2 = double.Parse(Work1_Z_3),
                                        R轴取料位置2 = double.Parse(Work1_R_3),
                                        X轴取料位置3 = double.Parse(Work1_X_4),
                                        Y轴取料位置3 = double.Parse(Work1_Y_4),
                                        Z轴取料位置3 = double.Parse(Work1_Z_4),
                                        R轴取料位置3 = double.Parse(Work1_R_4),
                                        行数 = double.Parse(Work1_Row),
                                        列数 = double.Parse(Work1_Column),
                                        柔振时间 = double.Parse(WorkTime),
                                        打光方式 = Light,
                                        取空盘Y轴值 = double.Parse(WorkOver),
                                        归正高度 = double.Parse(WorkZ),
                                    };
                                    a = 1;
                                    rowtext.Add(newRow);
                                }
                                
                            }
                            else//保持原有数据
                            {
                                var newRow = new Test
                                {
                                    元器件料号 = row.元器件料号,
                                    元器件名称 = row.元器件名称,
                                    供料方式 = row.供料方式,
                                    取料夹爪编号 = row.取料夹爪编号,
                                    翻转夹爪编号 = row.翻转夹爪编号,
                                    输送方式 = row.输送方式,
                                    输送器编号 = row.输送器编号,
                                    X轴放料位置 = row.X轴放料位置,
                                    Y轴放料位置 = row.Y轴放料位置,
                                    Z轴放料位置 = row.Z轴放料位置,
                                    R轴放料位置 = row.R轴放料位置,
                                    X轴取料位置1 = row.X轴取料位置1,
                                    Y轴取料位置1 = row.Y轴取料位置1,
                                    Z轴取料位置1 = row.Z轴取料位置1,
                                    R轴取料位置1 = row.R轴取料位置1,
                                    X轴取料位置2 = row.X轴取料位置2,
                                    Y轴取料位置2 = row.Y轴取料位置2,
                                    Z轴取料位置2 = row.Z轴取料位置2,
                                    R轴取料位置2 = row.R轴取料位置2,
                                    X轴取料位置3 = row.X轴取料位置3,
                                    Y轴取料位置3 = row.Y轴取料位置3,
                                    Z轴取料位置3 = row.Z轴取料位置3,
                                    R轴取料位置3 = row.R轴取料位置3,
                                    行数 = row.行数,
                                    列数 = row.列数,
                                    柔振时间 = row.柔振时间,
                                    打光方式 = row.打光方式,
                                    取空盘Y轴值 = row.取空盘Y轴值,
                                    归正高度 = row.归正高度,
                                };
                                rowtext.Add(newRow);
                            }
                        }
                        if (a == 0)
                        {
                            var newRow = new Test
                            {
                                元器件料号 = double.Parse(WorkNumber1),
                                元器件名称 = WorkName1,
                                供料方式 = WorkWay,
                                取料夹爪编号 = WorkTool1,
                                翻转夹爪编号 = WorkTool2,
                                输送方式 = MoveWay,
                                输送器编号 = MoveNumber,
                                X轴放料位置 = double.Parse(Work1_X_1),
                                Y轴放料位置 = double.Parse(Work1_Y_1),
                                Z轴放料位置 = double.Parse(Work1_Z_1),
                                R轴放料位置 = double.Parse(Work1_R_1),
                                X轴取料位置1 = double.Parse(Work1_X_2),
                                Y轴取料位置1 = double.Parse(Work1_Y_2),
                                Z轴取料位置1 = double.Parse(Work1_Z_2),
                                R轴取料位置1 = double.Parse(Work1_R_2),
                                X轴取料位置2 = double.Parse(Work1_X_3),
                                Y轴取料位置2 = double.Parse(Work1_Y_3),
                                Z轴取料位置2 = double.Parse(Work1_Z_3),
                                R轴取料位置2 = double.Parse(Work1_R_3),
                                X轴取料位置3 = double.Parse(Work1_X_4),
                                Y轴取料位置3 = double.Parse(Work1_Y_4),
                                Z轴取料位置3 = double.Parse(Work1_Z_4),
                                R轴取料位置3 = double.Parse(Work1_R_4),
                                行数 = double.Parse(Work1_Row),
                                列数 = double.Parse(Work1_Column),
                                柔振时间 = double.Parse(WorkTime),
                                打光方式 = Light,
                                取空盘Y轴值 = double.Parse(WorkOver),
                                归正高度 = double.Parse(WorkZ),
                            };
                            a = 1;
                            rowtext.Add(newRow);
                        }
                        
                        if (a == 1 )
                        {
                            File.Delete(filePath);
                            MiniExcel.SaveAs(filePath, rowtext);
                            SavefileTEST = "配方更新完成！";
                        }
                        else
                        {
                            SavefileTEST = "配方更新失败！";
                        }
                    }
                    else
                    {
                        SavefileTEST = "配方文件不存在！";
                    }


                    //*****************************************视觉规格号保存****************************************************************************************************
                    //*****************************************视觉规格号保存****************************************************************************************************
                    //*****************************************视觉规格号保存****************************************************************************************************

                    string filePath1 = @"D:\视觉供料器规格号.xlsx";
                    string filename = SystemConfig.Ins.SolutionPathText;
                    FileName = filename.Substring(filename.LastIndexOf('\\') + 1);
                    // 检查结尾是否为 .vm 并去掉
                    if (FileName.EndsWith(".vm"))
                    {
                        FileName = FileName.Substring(0, FileName.Length - 3);
                    }
                    var filenametext = new List<Test1>();
                    if (File.Exists(filePath1))
                    {
                        SavefileTEST2 = "规格号更新中！";
                        int a = 0;//数据工件一更新标记
                        var filenames = MiniExcel.Query<Test1>(filePath1);

                        foreach (var name in filenames)
                        {
                            if (FileName == name.规格号.ToString())
                            {
                                var newName = new Test1
                                {   //已有规格号数据内容更新
                                    规格号      = FileName,
                                    元器件料号 = double.Parse(WorkNumber1),
                                    
                                };
                                a = 1;
                                filenametext.Add(newName);
                            }
                            else 
                            {    //原规格号数据内容继承
                                var newName = new Test1
                                {
                                    规格号      = name.规格号,
                                    元器件料号 = name.元器件料号,
                                    
                                };
                                filenametext.Add(newName);
                            }
                        }
                        if (a == 0)
                        {   //历遍所有数据后无该规格号，视觉内容需新增
                            var newName = new Test1
                            {
                                规格号      = FileName,
                                元器件料号 = double.Parse(WorkNumber1),

                            };
                            a = 1;
                            filenametext.Add(newName);
                        }
                        if (a == 1 )
                        {
                            File.Delete(filePath1);
                            MiniExcel.SaveAs(filePath1, filenametext);
                            SavefileTEST2 = "规格号更新完成！";
                        }
                        else
                        {
                            SavefileTEST2 = "规格号更新失败！";
                        }
                    }
                    else
                    {
                        SavefileTEST2 = "规格号文件不存在！";
                    }
                }
                ));
            }
        }




        [NonSerialized] private ObservableCollection<string> _firstColumnData;
        private void OnVarChanged(VarChangedEventParamModel obj)
        {
           var plc=    Solution.Ins.EPlcManager.Get(CurKey);// 根据当前Key获取PLC实例
            if (plc==null)
           {
               Logger.AddLog("PLC未连接",eMsgType.Alarm,"",true);// 添加日志，记录PLC未连接
                return;
           }
           var varType=VarType.Int16;// 默认变量类型为16位整数
            switch (obj.DataType.ToLower())
           {
               case "bool":
                   varType=VarType.Bit;// 如果数据类型为布尔，则设置为位
                    break;
                case "int":
                   switch (plc.Int_Type)
                   {
                       case VarType.Int16:
                           varType = VarType.Int16;// 根据PLC的整数类型设置变量类型为16位整数
                            break;
                       case VarType.Int32:
                           varType = VarType.Int32;// 根据PLC的整数类型设置变量类型为32位整数
                            break;
                       case VarType.Int64:
                           varType = VarType.Int64;// 根据PLC的整数类型设置变量类型为64位整数
                            break;
                   }
                     break;
                case "double":
                   switch (plc.Float_Type)
                   {
                       case VarType.Float:
                           varType = VarType.Float;// 根据PLC的浮点类型设置变量类型为浮点
                            break;
                       case VarType.Double:
                           varType = VarType.Double;// 根据PLC的浮点类型设置变量类型为双精度浮点
                            break;
                   }
                    
                     break;
           }
            switch (obj.SendName.Split(',')[1])
            {
                case "LinkText":
                    var v = GetLinkValue(obj.LinkName);
                    Vars.Add(new EcomData
                    {
                        DataID = 1,
                        DataAtrr = obj.LinkName,
                        DataType = obj.DataType,
                        DataName = obj.Name,
                        VarType = varType,
                        DataObj = 0
                    });
                    RefreshList();// 刷新列表
                    //  LinkValue.Text = obj.LinkName;
                    break;
            }
        }

       

        #endregion

        #region Method


        /// <summary>
        /// 刷新DatagridView
        /// </summary>
        public void RefreshList()
        {
            var currentAddress = StartAddress;// 当前寄存器地址
            var plc = Solution.Ins.EPlcManager.Get(CurKey);// 根据当前Key获取PLC实例

            foreach (var varItem in Vars)
            {
                if (plc != null) // Connected to PLC// 如果连接到PLC
                {
                    varItem.DataID = currentAddress;// 设置数据ID为当前地址

                    if (varItem.DataType.ToLower().Contains("int"))
                    {
                        switch (plc.Int_Type)
                        {
                            case VarType.Int16:
                                varItem.VarType = VarType.Int16;// 设置变量类型为16位整数
                                currentAddress += 1;// 增加地址
                                break;
                            case VarType.Int32:
                                varItem.VarType = VarType.Int32;// 设置变量类型为32位整数
                                currentAddress += 2;// 增加地址
                                break;
                            case VarType.Int64:
                                varItem.VarType = VarType.Int64;// 设置变量类型为64位整数
                                currentAddress += 4;// 增加地址
                                break;
                        }
                    }
                    else if (varItem.DataType.ToLower().Contains("double"))
                    {
                        switch (plc.Float_Type)
                        {
                            case VarType.Float:
                                varItem.VarType = VarType.Float;// 设置变量类型为浮点
                                currentAddress += 2;// 增加地址
                                break;
                            case VarType.Double:
                                varItem.VarType = VarType.Double;// 设置变量类型为双精度浮点
                                currentAddress += 4;// 增加地址
                                break;
                        }
                    }
                    else if (varItem.DataType.ToLower().Contains("bool"))
                    {
                        currentAddress += 1;// 增加地址
                    }
                }
                else // Not connected to PLC// 如果未连接到PLC
                {
                    varItem.DataID = StartAddress;// 设置数据ID为起始地址
                }
            }
            Vars = CloneObject.DeepCopy(Vars);// 深度复制变量集合
            RaisePropertyChanged(nameof(Vars));// 触发变量集合更改通知
        }

        [NonSerialized]
        ObservableCollection<String> _mLogs = new ObservableCollection<string>();
        public ObservableCollection<string> Logs
        {
            get => _mLogs ?? (_mLogs = new ObservableCollection<string>());
            set => _mLogs = value;
        }
        public void AddLog(string msg)
        {
            CommonMethods.UIAsync((() => Logs.Add(msg)));
            // Logs.Add(msg);
            Logger.AddLog(msg);
        }

        #endregion
    }
}