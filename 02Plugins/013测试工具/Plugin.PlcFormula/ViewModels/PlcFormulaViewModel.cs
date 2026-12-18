using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Media;
using System.Xml.Linq;
using Communination.PLC;
using EventMgrLib;
using HandyControl.Controls;
using MiniExcelLibs;
using Plugin.PlcFormula.Views;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Communacation;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Events;
using VM.Start.PersistentData;
using VM.Start.Services;
using VM.Start.ViewModels;
using VM.Start.Views;
using static System.Net.Mime.MediaTypeNames;
using static VM.Start.ViewModels.MainViewModel;


namespace Plugin.PlcFormula.ViewModels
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
    [DisplayName("主机配方")]// 显示名称：PLC读取
    [ModuleImageName("PlcFormula")]// 模块图像名称：PLCWrite
    [Serializable]// 可序列化
    public class PlcFormulaViewModel : ModuleBase
    {
        private bool _isFirstExecution = true; // 添加布尔标志字段

        public override void SetDefaultLink()// 定义PlcWriteViewModel类，继承自ModuleBase类
        {
            // 设置默认链接
        }

        public override bool ExeModule()
        {
            Stopwatch.Restart();// 重启计时器
            
            try
            {
                WorkID = SystemConfig.Ins.CurrentProjectID.ToString();
                string PLCworknumber;
                // PLC 驱动在「未连接 / 读失败 / 返回数据不足」时不会抛异常，而是把
                // varResult 留成空 List（CommunaBase.Read 第一句就是 new List<object>()）。
                // 原来直接取 varResult[0]、varResult[1]，只要赶上切换配方时
                // EPlcManager.DisConnectAll() 到后台 Connect 完成之间的窗口，就会抛
                // ArgumentOutOfRangeException，被下面的 catch 吞掉 —— 现场看到的就是
                // 「第一次切配方既不写 PLC、也不弹切换提示」，第二次重连完成后又正常。
                // 现在读不到先重试，仍失败则本轮跳过（不写 PLC），由 HandlePlcNotReady
                // 决定是安静等待还是弹窗提醒；PLC 连上后下一轮自动比对。
                if (!TryReadWorkNumber(out PLCworknumber))
                {
                    HandlePlcNotReady();
                    return true;
                }
                _consecutiveReadFailures = 0;
                _plcNotReadySince = DateTime.MinValue;
                // 注意：_lastNotReadyWarnTime 不在这里清。
                // 它只管「弹窗别太密」，清掉会让网络抖动变成「通一次就重置、弹一次」，限流形同虚设。
                _lastConfirmedPlcWorkNumber = PLCworknumber;
                if (PLCworknumber!=WorkID) // 检查是否是第一次执行
                {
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
                    plc.Write(StartAddress,writeVar,VarLength);// 向PLC写入数据
                        string TXETA;
                        string TXETB;
                        string TXETC;
                        string TXETD;
                        string TXETE;
                        if (SystemConfig.Ins.WorkTool1 == WorkTool1 || WorkTool1 == "0")
                        { TXETA = "（无需切换）"; }
                        else
                        { TXETA = "（需要切换）"; }
                        if (SystemConfig.Ins.WorkTool2 == WorkTool2 || WorkTool2 == "0")
                        { TXETB = "（无需切换）"; }
                        else
                        { TXETB = "（需要切换）"; }
                        if (SystemConfig.Ins.PCBNumberText == PCBNumberText)
                        { TXETC = "（无需切换）"; }
                        else
                        { TXETC = "（需要切换）"; }
                        if (SystemConfig.Ins.BlockNumber1 == BlockNumber1)
                        { TXETD = "（无需切换）"; }
                        else
                        { TXETD = "（需要切换）"; }
                        if (SystemConfig.Ins.BlockNumber2 == BlockNumber2)
                        { TXETE = "（无需切换）"; }
                        else
                        { TXETE = "（需要切换）"; }
                        string warning = "1.当前规格：" + SystemConfig.Ins.CurrentProjectID + "\n"
                                       + "2.PCB料号：" + PCBNumberText + "\n"
                                       + "3.元器件1料号：" + WorkPiece1Text + " \n "
                                       + "         工位1、2夹爪编号：" + WorkTool1 + TXETA + "\n"
                                       + "         工位1、2夹爪安装方向：" + ToolDirection1 + "\n"
                                       + "         工位1、2压块编号："+BlockNumber1 + TXETD + "\n"
                                       + "4.元器件2料号：" + WorkPiece2Text + " \n "
                                       + "         工位3、4夹爪编号：" + WorkTool2 + TXETB + " \n "
                                       + "         工位3、4夹爪安装方向：" + ToolDirection2 + "\n"
                                       + "         工位3、4压块编号："+BlockNumber2+ TXETE + "\n"
                                       + "5.输送轨道宽度" + TXETC + " \n ";
                        AddLog(warning);
                        MessageView.Ins.MessageBoxShow(warning, eMsgType.Warn);
                        if (WorkTool1 != "0")
                        { SystemConfig.Ins.WorkTool1 = WorkTool1; }
                        if (WorkTool2 != "0")
                        { SystemConfig.Ins.WorkTool2 = WorkTool2; }
                        SystemConfig.Ins.PCBNumberText = PCBNumberText;
                        SystemConfig.Ins.BlockNumber1 = BlockNumber1;
                        SystemConfig.Ins.BlockNumber2 = BlockNumber2;

                        _isFirstExecution = false; // 设置标志为false，表示已经执行过了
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
                    // 规格号一致：本来什么都不用做。但 Project.ExecuteCore 每轮会先把
                    // ModuleParam.Status 置成 Running，不刷新的话节点会一直停在
                    // 「运行中 + 上一轮的耗时」，现场看到 21174ms 反复出现就是这个。
                    // 这里只同步状态和耗时，不走 ChangeModuleRunStatus，避免每轮记一条日志。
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
        private int _startAddress = 10000;

        public int StartAddress
        {
            get => _startAddress;
            set => Set(ref _startAddress, value, () => { RefreshList(); });// 设置寄存器起始地址，并在更改时刷新列表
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
        /// 新建文件说明3
        /// </summary>
        private string _newfileTEST3;

        public string NewfileTEST3
        {
            get => _newfileTEST3;
            set => Set(ref _newfileTEST3, value);// 设置备注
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
        /// 保存文件说明
        /// </summary>
        private string _savefileTEST3;

        public string SavefileTEST3
        {
            get => _savefileTEST3;
            set => Set(ref _savefileTEST3, value);
        }



        /// <summary>
        /// pcb料号
        /// </summary>
        private string _pcbnumber = "1";

        public string PCBNumber
        {
            get => _pcbnumber;
            set
            {
                _pcbnumber = value;
                string filePath = @"D:\视觉主机PCB配方.xlsx";
                _isFirstExecution = true;
                if (File.Exists(filePath))
                {
                    var rows = MiniExcel.Query<pcbTest>(filePath);
                    foreach (var row in rows)
                    {
                        // 假设第一列是字符串类型
                        if (PCBNumber == row.PCB料号.ToString())
                        {
                            PCBcolumn      = row.PCB列数.ToString();
                            ColumnSpacing  = row.列间距.ToString();
                            Angle          = row.拍照角度.ToString();
                            Tool1_First_X  = row.爪1第1批次X坐标.ToString();
                            Tool1_First_Y  = row.爪1第1批次Y坐标.ToString();
                            Tool2_First_X  = row.爪2第1批次X坐标.ToString();
                            Tool2_First_Y  = row.爪2第1批次Y坐标.ToString();
                            Tool3_First_X  = row.爪3第1批次X坐标.ToString();
                            Tool3_First_Y  = row.爪3第1批次Y坐标.ToString();
                            Tool4_First_X  = row.爪4第1批次X坐标.ToString();
                            Tool4_First_Y  = row.爪4第1批次Y坐标.ToString();
                            Tool5_First_X  = row.爪5第1批次X坐标.ToString();
                            Tool5_First_Y  = row.爪5第1批次Y坐标.ToString();
                            Mark1X         = row.Mark1点X坐标.ToString();
                            Mark1Y         = row.Mark1点Y坐标.ToString();
                            Mark2X         = row.Mark2点X坐标.ToString();
                            Mark2Y         = row.Mark2点Y坐标.ToString();
                            RowSpacing     = row.行间距.ToString();
                            Angle2         = row.拍照角度2.ToString();
                            Angle3         = row.取料角度.ToString();
                            Angle4         = row.取料角度2.ToString();
                        }
                    }
                }

            }
        }
        /// <summary>
        /// PCB料号列表
        /// </summary>
        /// 
        private List<string> _pcbsnumber;

        public List<string> PCBSNumber
        {
            get => _pcbsnumber ?? (_pcbsnumber = new List<string>());// 获取Com口数据列表
            set
            {
                _pcbsnumber = value;
                RaisePropertyChanged();// 触发属性更改通知
            }
        }

        /// <summary>
        /// PCB料号文本
        /// </summary>
        private string _pcbnumbertext;

        public string PCBNumberText
        {
            get => _pcbnumbertext;
            set => Set(ref _pcbnumbertext, value);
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
                string filePath = @"D:\视觉主机配方.xlsx";
                _isFirstExecution = true;
                if (File.Exists(filePath))
                {
                    var rows = MiniExcel.Query<workTest>(filePath);
                    foreach (var row in rows)
                    {
                        // 假设第一列是字符串类型
                        if (WorkPiece1 == row.元器件料号.ToString())
                        {
                            WorkName1 = row.元器件名称;
                            WorkTool1 = row.工位夹爪编号.ToString();
                            ToolDirection1 = row.安装方向;
                            Work1_Z1 = row.取料Z1.ToString();
                            Work2_Z1 = row.拍照Z1.ToString();
                            Work3_Z1 = row.放料Z1.ToString();
                            Work4_Z1 = row.压料Z1.ToString();
                            Work1_Z2 = row.取料Z2.ToString();
                            Work2_Z2 = row.拍照Z2.ToString();
                            Work3_Z2 = row.放料Z2.ToString();
                            Work4_Z2 = row.压料Z2.ToString();
                            BlockNumber1 = row.压块编号.ToString();
                        }
                    }
                }
                
            }
        }
        /// <summary>
        /// 规格号
        /// </summary>
        private string _workid;

        public string WorkID
        {
            get => _workid;
            set => Set(ref _workid, value);
        }
        /// <summary>
        /// 工件信息文本1
        /// </summary>
        private string _workpiece1text ;

        public string WorkPiece1Text
        {
            get => _workpiece1text;
            set => Set(ref _workpiece1text, value);
        }
        /// <summary>
        /// 规格号
        /// </summary>
        private string _worknumber;

        public string WorkNumber
        {
            get => _worknumber;
            set => Set(ref _worknumber, value);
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
        /// 工件夹爪1
        /// </summary>
        private string _worktool1 = "0";
        public string WorkTool1
        {   
            get => _worktool1; 
            set => Set(ref _worktool1, value); 
        }

        /// <summary>
        /// 压块编号1
        /// </summary>
        private string _blocknumber1;

        public string BlockNumber1
        {
            get => _blocknumber1;
            set => Set(ref _blocknumber1, value);
        }
        /// <summary>
        /// 压块编号1列表
        /// </summary>
        private List<string> _blocknumber1text;

        public List<string> BlockNumber1Text
        {
            get => _blocknumber1text ?? (_blocknumber1text = new List<string>() { "01", "02" });
            set
            {
                _blocknumber1text = value.Where(v => v == "01" || v == "02").ToList();

            }
        }

        /// <summary>
        /// 夹爪方向1
        /// </summary>
        private string _tooldirection1 = "0";
        public string ToolDirection1
        {   
            get => _tooldirection1; 
            set => Set(ref _tooldirection1, value); 
        }

        /// <summary>
        /// 夹爪方向1列表
        /// </summary>
        private List<string> _tooldirection1text;

        public List<string> ToolDirection1Text
        {
            get => _tooldirection1text ?? (_tooldirection1text = new List<string>() { "正装", "侧装" });
            set
            {
                _tooldirection1text = value.Where(v => v == "正装" || v == "侧装").ToList();

            }
        }
        /// <summary>11111111111111111111111111111111111111111111111111111
        /// 取料Z1
        /// </summary>
        private string   _work1_z1 = "0";
        public string Work1_Z1
        {   
            get => _work1_z1; 
            set => Set(ref _work1_z1, value); 
        }

        /// <summary>1111111111111111111111111111111111111111111111111111
        /// 拍照Z1
        /// </summary>
        private string   _work2_z1 = "0";
        public string Work2_Z1
        {   
            get => _work2_z1; 
            set => Set(ref _work2_z1, value); 
        }

        /// <summary>222222222222222222222222222222222222222222222222222222
        /// 放料Z1
        /// </summary>
        private string   _work3_z1 = "0";
        public string Work3_Z1
        {   
            get => _work3_z1;    
            set => Set(ref _work3_z1, value); 
        }

        /// <summary>222222222222222222222222222222222222222222222222222222
        /// 压料Z1
        /// </summary>
        private string _work4_z1 = "0";
        public string Work4_Z1
        {
            get => _work4_z1;
            set => Set(ref _work4_z1, value);
        }

        /// <summary>333333333333333333333333333333333333333333333333333333
        /// 取料Z2
        /// </summary>
        private string   _work1_z2 = "0";
        public string Work1_Z2
        {   
            get => _work1_z2;    
            set => Set(ref _work1_z2, value); 
        }

        /// <summary>3333333333333333333333333333333333333333333333333333333
        /// 拍照Z2
        /// </summary>
        private string   _work2_z2 = "0";
        public string Work2_Z2
        {   
            get => _work2_z2;    
            set => Set(ref _work2_z2, value); 
        }

        /// <summary>44444444444444444444444444444444444444444444444444444444
        /// 放料Z2
        /// </summary>
        private string Work3_z2 = "0";
        public string Work3_Z2
        {
            get => Work3_z2;
            set => Set(ref Work3_z2, value);
        }
        /// <summary>444444444444444444444444444444444444444444444444444444444
        /// 压料Z2
        /// </summary>
        private string    _work4_z2 = "0";
        public string Work4_Z2
        {   
            get => _work4_z2;    
            set => Set(ref _work4_z2, value); 
        }
        /// <summary>555555555555555555555555555555555555555555555555555555555
        /// 取料Z3
        /// </summary>
        private string   _work1_z3 = "0";
        public string Work1_Z3
        {   
            get => _work1_z3;    
            set => Set(ref _work1_z3, value); 
        }
        /// <summary>555555555555555555555555555555555555555555555555555555555
        /// 拍照Z3
        /// </summary>
        private string   _work2_z3 = "0";
        public string Work2_Z3
        {   
            get => _work2_z3;    
            set => Set(ref _work2_z3, value); 
        }

        /// <summary>66666666666666666666666666666666666666666666666666666666666
        /// 放料Z3
        /// </summary>
        private string work3_z3 = "0";
        public string Work3_Z3
        {
            get => work3_z3;
            set => Set(ref work3_z3, value);
        }

        /// <summary>66666666666666666666666666666666666666666666666666666666666
        /// 压料Z3
        /// </summary>
        private string   _work4_z3 = "0";
        public string Work4_Z3
        {   
            get => _work4_z3;    
            set => Set(ref _work4_z3, value); 
        }

        /// <summary>7777777777777777777777777777777777777777777777777777777777777777
        /// 取料Z4
        /// </summary>
        private string   _work1_z4 = "0";
        public string Work1_Z4
        {   
            get => _work1_z4;    
            set => Set(ref _work1_z4, value); 
        }

        /// <summary>77777777777777777777777777777777777777777777777777777777777777777777777
        /// 拍照Z4
        /// </summary>
        private string   _work2_z4 = "0";
        public string Work2_Z4
        {   
            get => _work2_z4;    
            set => Set(ref _work2_z4, value); 
        }
        /// <summary>888888888888888888888888888888888888888888888888888888888888888888888888888
        /// 放料Z4
        /// </summary>
        private string   _work3_z4 = "0";
        public string Work3_Z4
        {
            get => _work3_z4;
            set => Set(ref _work3_z4, value);
        }
        /// <summary>888888888888888888888888888888888888888888888888888888888888888888888888888
        /// 压料Z4
        /// </summary>
        private string   _work4_z4 = "0";
        public string Work4_Z4
        {   
            get => _work4_z4;    
            set => Set(ref _work4_z4, value); 
        }
        /// <summary>99999999999999999999999999999999999999999999999999999999999999999999999999999
        /// 取料Z5
        /// </summary>
        private string   _work1_z5 = "0";
        public string Work1_Z5
        {   
            get => _work1_z5;    
            set => Set(ref _work1_z5, value); 
        }
        /// <summary>999999999999999999999999999999999999999999999999999999999999999999999999999999
        /// 拍照Z5
        /// </summary>
        private string   _work2_z5 = "0";
        public string Work2_Z5
        {   
            get => _work2_z5;    
            set => Set(ref _work2_z5, value); 
        }
        /// <summary>101010101010101010101010101010010101010101001010101010100101010101001010101010101011
        /// 放料Z5
        /// </summary>
        private string   _work3_z5 = "0";
        public string Work3_Z5
        {   
            get => _work3_z5;    
            set => Set(ref _work3_z5, value); 
        }
        /// <summary>101010101010101010101010101010010101010101001010101010100101010101001010101010101011
        /// 压料Z5
        /// </summary>
        private string   _work4_z5 = "0";
        public string Work4_Z5
        {   
            get => _work4_z5;    
            set => Set(ref _work4_z5, value); 
        }

        private string _rowspacing = "0";
        public string RowSpacing
        {
            get => _rowspacing;
            set => Set(ref _rowspacing, value);
        }
        /// <summary>
        /// 
        /// </summary>
        private string  _pcbcolumn = "0";
        public string PCBcolumn
        {
            get => _pcbcolumn;
            set => Set(ref _pcbcolumn, value);
        }

        private string _columnspacing = "0";
        public string ColumnSpacing
        {
            get => _columnspacing;
            set => Set(ref _columnspacing, value);
        }

        private string _angle = "0";
        public string Angle
        {
            get => _angle;
            set => Set(ref _angle, value);
        }

        private string _angle2 = "0";
        public string Angle2
        {
            get => _angle2;
            set => Set(ref _angle2, value);
        }

        private string _angle3 = "0";
        public string Angle3
        {
            get => _angle3;
            set => Set(ref _angle3, value);
        }

        private string _angle4 = "0";
        public string Angle4
        {
            get => _angle4;
            set => Set(ref _angle4, value);
        }

        private string _tool1_first_x = "0";
        public string Tool1_First_X
        {
            get => _tool1_first_x;
            set => Set(ref _tool1_first_x, value);
        }
        private string _tool1_first_y = "0";
        public string Tool1_First_Y
        {
            get => _tool1_first_y;
            set => Set(ref _tool1_first_y, value);
        }
        private string _tool2_first_x = "0";
        public string Tool2_First_X
        {
            get => _tool2_first_x;
            set => Set(ref _tool2_first_x, value);
        }
        private string _tool2_first_y = "0";
        public string Tool2_First_Y
        {
            get => _tool2_first_y;
            set => Set(ref _tool2_first_y, value);
        }
        private string _tool3_first_x = "0";
        public string Tool3_First_X
        {
            get => _tool3_first_x;
            set => Set(ref _tool3_first_x, value);
        }
        private string _tool3_first_y = "0";
        public string Tool3_First_Y
        {
            get => _tool3_first_y;
            set => Set(ref _tool3_first_y, value);
        }
        private string _tool4_first_x = "0";
        public string Tool4_First_X
        {
            get => _tool4_first_x;
            set => Set(ref _tool4_first_x, value);
        }
        private string _tool4_first_y = "0";
        public string Tool4_First_Y
        {
            get => _tool4_first_y;
            set => Set(ref _tool4_first_y, value);
        }
        private string _tool5_first_x = "0";
        public string Tool5_First_X
        {
            get => _tool5_first_x;
            set => Set(ref _tool5_first_x, value);
        }
        private string _tool5_first_y = "0";
        public string Tool5_First_Y
        {
            get => _tool5_first_y;
            set => Set(ref _tool5_first_y, value);
        }
        private string _mark1x = "0";
        public string Mark1X
        {
            get => _mark1x;
            set => Set(ref _mark1x, value);
        }
        private string _mark1y = "0";
        public string Mark1Y
        {
            get => _mark1y;
            set => Set(ref _mark1y, value);
        }
        private string _mark2x = "0";
        public string Mark2X
        {
            get => _mark2x;
            set => Set(ref _mark2x, value);
        }
        private string _mark2y = "0";
        public string Mark2Y
        {
            get => _mark2y;
            set => Set(ref _mark2y, value);
        }




        ///工件2的数据**********************************************************************************************
        /// <summary>
        /// <summary>
        /// 工件信息2列表
        /// </summary>
        private List<string> _workpieces2;

        public List<string> WorkPieces2
        {
            get => _workpieces2 ?? (_workpieces2 = new List<string>());// 获取Com口数据列表
            set
            {
                _workpieces2 = value;
                RaisePropertyChanged();// 触发属性更改通知
            }
        }

        /// <summary>
        /// 工件信息2
        /// </summary>
        private string _workpiece2 = "";

        public string WorkPiece2
        {
            get => _workpiece2;
            set
            {
                _workpiece2 = value;
                string filePath = @"D:\视觉主机配方.xlsx";
                _isFirstExecution = true;
                if (File.Exists(filePath))
                {
                    var rows = MiniExcel.Query<workTest>(filePath);
                    foreach (var row in rows)
                    {
                        // 假设第一列是字符串类型
                        if (WorkPiece2 == row.元器件料号.ToString())
                        {
                            WorkName2 = row.元器件名称;
                            WorkTool2 = row.工位夹爪编号.ToString();
                            ToolDirection2 = row.安装方向;
                            Work1_Z3 = row.取料Z1.ToString();
                            Work2_Z3 = row.拍照Z1.ToString();
                            Work3_Z3 = row.放料Z1.ToString();
                            Work4_Z3 = row.压料Z1.ToString();
                            Work1_Z4 = row.取料Z2.ToString();
                            Work2_Z4 = row.拍照Z2.ToString();
                            Work3_Z4 = row.放料Z2.ToString();
                            Work4_Z4 = row.压料Z2.ToString();
                            BlockNumber2 = row.压块编号.ToString();


                        }
                    }
                }

            }
        }
        /// <summary>
        /// 工件信息文本2
        /// </summary>
        private string _workpiece2text ;

        public string WorkPiece2Text
        {
            get => _workpiece2text;
            set => Set(ref _workpiece2text, value);
        }

        /// <summary>
        /// 工件名称2
        /// </summary>
        private string _workname2 = "0";

        public string WorkName2
        {
            get => _workname2;
            set => Set(ref _workname2, value);
        }

        /// <summary>
        /// 工件夹爪2
        /// </summary>
        private string _worktool2 = "0";
        public string WorkTool2
        {
            get => _worktool2;
            set => Set(ref _worktool2, value);
        }

        /// <summary>
        /// 夹爪方向2
        /// </summary>
        private string _tooldirection2 = "0";
        public string ToolDirection2
        {
            get => _tooldirection2;
            set => Set(ref _tooldirection2, value);
        }
        /// <summary>
        /// 夹爪方向2列表
        /// </summary>
        private List<string> _tooldirection2text;

        public List<string> ToolDirection2Text
        {
            get => _tooldirection2text ?? (_tooldirection2text = new List<string>() { "正装", "侧装" });
            set
            {
                _tooldirection2text = value.Where(v => v == "正装" || v == "侧装").ToList();

            }
        }
        /// <summary>
        /// 压块编号2
        /// </summary>
        private string _blocknumber2;

        public string BlockNumber2
        {
            get => _blocknumber2;
            set => Set(ref _blocknumber2,value);
        }
        /// <summary>
        /// 压块编号2列表
        /// </summary>
        private List<string> _blocknumber2text;

        public List<string> BlockNumber2Text
        {
            get => _blocknumber2text ?? (_blocknumber2text = new List<string>() { "01", "02" });
            set
            {
                _blocknumber2text = value.Where(v => v == "01" || v == "02").ToList();

            }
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


        /// <summary>
        /// 夹爪屏蔽用
        /// </summary>
        private bool _tooluse1 = false;
        public bool ToolUse1
        {
            get => _tooluse1;
            set => Set(ref _tooluse1, value);
        }

        private bool _tooluse2 = false;
        public bool ToolUse2
        {
            get => _tooluse2;
            set => Set(ref _tooluse2, value);
        }

        private bool _tooluse3 = false;
        public bool ToolUse3
        {
            get => _tooluse3;
            set => Set(ref _tooluse3, value);
        }

        private bool _tooluse4 = false;
        public bool ToolUse4
        {
            get => _tooluse4;
            set => Set(ref _tooluse4, value);
        }





        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            WorkID = SystemConfig.Ins.CurrentProjectID.ToString();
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
            string filePath1 = @"D:\视觉主机规格号.xlsx";
            if (File.Exists(filePath1))
            {
                var filenames = MiniExcel.Query<Test1>(filePath1);
                foreach (var name in filenames)
                {
                    if (FileName==name.规格名)
                    {
                        WorkPiece1 = name.元器件料号1.ToString();
                        _workpiece1 = name.元器件料号1.ToString();
                        WorkPiece1Text = name.元器件料号1.ToString();
                        WorkPiece2 = name.元器件料号2.ToString();
                        _workpiece2 = name.元器件料号2.ToString();
                        WorkPiece2Text = name.元器件料号2.ToString();
                        PCBNumber = name.PCB料号.ToString();
                        _pcbnumber = name.PCB料号.ToString();
                        PCBNumberText = name.PCB料号.ToString();
                        _worknumber = name.规格号.ToString();
                        //WorkNumber = name.规格号.ToString();
                        SetPLCWriteText();
                        SetPLCReadText();
                    }
                }

            }

        }


        public void SetPLCReadText()
        {
            // 创建一个新的 ObservableCollection<EcomData>
            ObservableCollection<EcomData> newCollection = new ObservableCollection<EcomData>();

            // 向新集合中添加一些 EcomData 对象
            
            newCollection.Add(new EcomData
                {
                    DataID = 0,
                    DataAtrr = "long",
                    DataType = "long",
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
        /// （写 PLC + 弹提示）全被跳过 —— 现场表现就是「第一次切配方没反应，
        /// 第二次就好了」。
        ///
        /// 这里最多试 3 次（0 / 150 / 300ms），仍读不到就返回 false，
        /// 由调用方跳过本轮，等 PLC 连上后下一轮自动恢复。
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

            SetPLCReadText();
            var varLength = _plcreadtext.Select(x => x.VarType).ToList();// 获取所有变量的类型列表

            // 连续失败时只试 1 次：PLC 真断了的话，每轮都重试 3 次会把整个流程拖慢
            int attempts = _consecutiveReadFailures == 0 ? 3 : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (attempt > 0) Thread.Sleep(150);

                List<object> varResult = null;
                try
                {
                    plc.Read(StartAddress + 78, varLength, out varResult);// 从PLC读取数据
                }
                catch (Exception ex)
                {
                    varResult = null;
                    Logger.AddLog($"[主机配方] 读取 PLC 规格号异常：{ex.Message}", eMsgType.Warn);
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
        ///
        /// 关键一：状态绝不能用 OK —— 产线上绿色对勾等于「配方已切换」，而实际 PLC 里
        /// 什么都没写。10 秒内属切换配方后的正常重连窗口，只显示「未执行」（灰）不打扰人。
        ///
        /// 关键二：要区分「纯通讯故障」和「有待办切换」。
        /// 这个模块每一圈都会读 PLC，跟有没有人切配方无关；如果断了就一律弹窗，
        /// 稳定生产时 PLC 抖一下就得停线等人按，真正的切换失败反而被淹没。
        /// 上一次读到的号就是当前号 → PLC 里内容本来就是对的，只是线断了，不弹窗；
        /// 号不相等或从未读到 → 确实有一次切换没落地，必须弹窗。
        ///
        /// 确认后流程继续跑，每轮仍会重试，PLC 连上后自动完成切换。
        /// </summary>
        private void HandlePlcNotReady()
        {
            ModuleParam.Status = eRunStatus.NotRun;
            ModuleParam.ElapsedTime = Stopwatch.ElapsedMilliseconds;

            var now = DateTime.Now;
            if (_plcNotReadySince == DateTime.MinValue) _plcNotReadySince = now;

            // 正常重连窗口：不打扰操作员
            if ((now - _plcNotReadySince).TotalSeconds < PlcNotReadyWarnSeconds) return;

            ModuleParam.Status = eRunStatus.NG;

            // 纯通讯故障：PLC 里已经是当前规格，没有待办切换 → 只变红 + 限流日志。
            // 后续读写 PLC 的模块自己会报故障，这类断线漏不掉。
            if (_lastConfirmedPlcWorkNumber == WorkID)
            {
                LogReadSkipped("PLC 通讯异常（PLC 内规格号已是当前号，仅通讯中断）");
                return;
            }

            // 确实有一次切换等着写进 PLC：真断了要弹窗，每 10 秒一次
            if ((now - _lastNotReadyWarnTime).TotalSeconds < PlcNotReadyRepeatSeconds) return;
            _lastNotReadyWarnTime = now;

            string msg = "主机配方读取 PLC 规格号失败，当前配方【未切换】。\n\n"
                       + "请检查 PLC 通讯是否正常。确认后流程会继续运行，"
                       + "PLC 连上后会自动完成配方切换。";
            Logger.AddLog("[主机配方] 读取 PLC 规格号失败，配方未切换（PLC 未连接）", eMsgType.Error);
            try
            {
                MessageView.Ins.MessageBoxShow(msg, eMsgType.Error);
            }
            catch (Exception ex)
            {
                Logger.AddLog("[主机配方] 提示窗口显示失败：" + ex.Message, eMsgType.Warn);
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
        ///
        /// 用来区分两种「读不到」：
        ///   ① 它 == 当前 WorkID：PLC 里本来就是当前规格，只是通讯断了，没有待办切换 → 不弹窗；
        ///   ② 它 != 当前 WorkID 或为空：确实有一次配方切换等着写进 PLC → 必须弹窗。
        /// 否则稳定生产时 PLC 抖一下就要停线等人按，真正的切换故障反而被淹掉。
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
            Logger.AddLog($"[主机配方] 本轮跳过配方切换校验：{reason}", eMsgType.Warn);
        }

        /// <summary>
        /// 只同步界面状态与耗时，不写执行日志。
        /// ChangeModuleRunStatus() 每调一次都会往 Info 日志记一行「执行[xxx]模块成功，
        /// 耗时Nms」，循环运行时会把日志刷爆，所以这里直接改 ModuleParam。
        /// </summary>
        private void SyncRunState(eRunStatus status)
        {
            ModuleParam.Status = status;
            ModuleParam.ElapsedTime = Stopwatch.ElapsedMilliseconds;
        }
        /// <summary>
        /// 数值解析（带兜底）。
        /// 本模块的坐标 / 角度 / 间距 / 料号等字段都是用户手输的字符串，历史配方里
        /// 可能存了空格、全角字符、多个小数点甚至汉字。原来直接用 double.Parse，
        /// 一旦遇到这类脏数据，在打开模块窗口（Loaded）时就会抛 FormatException，
        /// 整个窗口都打不开，现场也就没法再回去把它改掉。
        /// 这里统一兜底：解析不出来按 0 处理，窗口能正常打开，用户自己再改。
        /// 输入端的拦截见 Views\PlcFormulaView.xaml.cs（数字字段只允许数字/小数点/负号，
        /// 所有输入框都不允许空格）。
        /// </summary>
        private static double ToDouble(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;

            string s = text.Trim();
            double value;
            if (double.TryParse(s, out value)) return value;
            // 兜一层固定区域性：避免个别系统区域设置下小数点解析不出来
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return value;
            return 0;
        }

        public void SetPLCWriteText()
        {
            // 创建一个新的 ObservableCollection<EcomData>
            ObservableCollection<EcomData> newCollection = new ObservableCollection<EcomData>();

            // 向新集合中添加一些 EcomData 对象

                newCollection.Add(new EcomData
                {
                    DataID = 0,
                    DataAtrr = "int",
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 1.ToString(),
                    DataObj = (ToDouble(PCBcolumn) *1).ToString()
                }); 
                newCollection.Add(new EcomData
                {
                    DataID = 1,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 2.ToString(),
                    DataObj = (ToDouble(ColumnSpacing) * 10000).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 2,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 3.ToString(),
                    DataObj = (ToDouble(Angle) * 100000).ToString()
                });
            /////////////////////////////////////pcb板示教位置///////////////////////////////////////////////////////////////////////////////
            newCollection.Add(new EcomData
                {
                    DataID = 3,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 4.ToString(),
                    DataObj = (ToDouble(Tool1_First_X) * 10000).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 4,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 5.ToString(),
                    DataObj = (ToDouble(Tool1_First_Y) * 10000).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 5,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 6.ToString(),
                    DataObj = (ToDouble(Tool2_First_X) * 10000).ToString()
                });
                newCollection.Add(new EcomData
                {
                    DataID = 6,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 7.ToString(),
                    DataObj = (ToDouble(Tool2_First_Y) * 10000).ToString()
                });
            newCollection.Add(new EcomData
            {
                DataID = 7,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 8.ToString(),
                DataObj = (ToDouble(Tool3_First_X) * 10000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 8,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 9.ToString(),
                DataObj = (ToDouble(Tool3_First_Y) * 10000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 9,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 10.ToString(),
                DataObj = (ToDouble(Tool4_First_X) * 10000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 10,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 11.ToString(),
                DataObj = (ToDouble(Tool4_First_Y) * 10000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 11,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 12.ToString(),
               DataObj = (ToDouble(Tool5_First_X) * 10000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 12,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 13.ToString(),
                DataObj = (ToDouble(Tool5_First_Y) * 10000).ToString()
            });
            //////////////////////////////////////MARK点///////////////////////////////////////////////////////////////////////////////
            newCollection.Add(new EcomData
            {
                DataID = 13,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 14.ToString(),
                DataObj =  (ToDouble(Mark1X) * 10000).ToString()
            });

            newCollection.Add(new EcomData
            {
                DataID = 14,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 15.ToString(),
                DataObj = (ToDouble(Mark1Y) * 10000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 15,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 16.ToString(),
                DataObj = (ToDouble(Mark2X) * 10000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 16,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 17.ToString(),
                DataObj = (ToDouble(Mark2Y) * 10000).ToString()
            });
            //////////////////////////////////////////爪1高度//////////////////////////////////////////////////////////////////////////////
            newCollection.Add(new EcomData
            {
                DataID = 17,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 18.ToString(),
                DataObj = (ToDouble(Work1_Z1) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 18,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 19.ToString(),
                DataObj = (ToDouble(Work2_Z1) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 19,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 20.ToString(),
                DataObj = ((ToDouble(Work3_Z1) + ToDouble(Work3_Z5)) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 20,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 21.ToString(),
                DataObj = ((ToDouble(Work4_Z1) + ToDouble(Work4_Z5)) * 1000).ToString()
            });
            //////////////////////////////////////////爪2高度////////////////////////////////////////////////////
            newCollection.Add(new EcomData
            {
                DataID = 21,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 22.ToString(),
                DataObj = (ToDouble(Work1_Z2) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 22,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 23.ToString(),
                DataObj = (ToDouble(Work2_Z2) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 23,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 24.ToString(),
                DataObj = ((ToDouble(Work3_Z2) + ToDouble(Work3_Z5)) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 24,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 25.ToString(),
                DataObj = ((ToDouble(Work4_Z2) + ToDouble(Work4_Z5)) * 1000).ToString()
            });
            ///////////////////////////////////爪3高度///////////////////////////////////////////////////////////////////
            newCollection.Add(new EcomData
            {
                DataID = 25,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 26.ToString(),
                DataObj = (ToDouble(Work1_Z3) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 26,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 27.ToString(),
                DataObj = (ToDouble(Work2_Z3) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 27,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 28.ToString(),
                DataObj = ((ToDouble(Work3_Z3) + ToDouble(Work3_Z5)) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 28,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 29.ToString(),
                DataObj = ((ToDouble(Work4_Z3) + ToDouble(Work4_Z5)) * 1000).ToString()
            });
            ///////////////////////////////////爪4高度///////////////////////////////////////////////////////////////////////
            newCollection.Add(new EcomData
            {
                DataID = 29,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 30.ToString(),
                DataObj = (ToDouble(Work1_Z4) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 30,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 31.ToString(),
                DataObj = (ToDouble(Work2_Z4) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 31,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 32.ToString(),
                DataObj = ((ToDouble(Work3_Z4) + ToDouble(Work3_Z5)) * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 32,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 33.ToString(),
                DataObj = ((ToDouble(Work4_Z4) + ToDouble(Work4_Z5)) * 1000).ToString()
            });
            //////////////////////////////////////爪5高度////////////////////////////////////////////////////////////////////////////////
            newCollection.Add(new EcomData
            {
                DataID = 33,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 34.ToString(),
                DataObj = (ToDouble("0") * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 34,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 35.ToString(),
                DataObj = (ToDouble("0") * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 35,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 36.ToString(),
                DataObj = (ToDouble("0") * 1000).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 36,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 37.ToString(),
                DataObj = (ToDouble("0") * 1000).ToString()
            });
            
            ////////////////////////////////////////////////////////////////////////////////////////////
            /////////////////////////////夹爪屏蔽用//////////////////////////////
            if (WorkTool1 == "0")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 37,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 38.ToString(),
                    DataObj = "1"
                });
            }
            else 
            {
                newCollection.Add(new EcomData
                {
                    DataID = 37,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 38.ToString(),
                    DataObj = "0"
                });
            }
            if (WorkTool2 == "0")
            {
                newCollection.Add(new EcomData
                {
                    DataID = 38,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 39.ToString(),
                    DataObj = "1"
                });
            }
            else 
            {
                newCollection.Add(new EcomData
                {
                    DataID = 38,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 39.ToString(),
                    DataObj = "0"
                });
            }
            newCollection.Add(new EcomData
            {
                DataID = 39,
                DataType = "int64",
                VarType = VarType.Int64,
                DataName = 40.ToString(),
                DataObj = (ToDouble(WorkID) * 1).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 41,
                DataType = "int64",
                VarType = VarType.Int64,
                DataName = 41.ToString(),
                DataObj = (ToDouble(WorkPiece1Text) * 1).ToString()
            });
            newCollection.Add(new EcomData
            {
                DataID = 43,
                DataType = "int64",
                VarType = VarType.Int64,
                DataName = 42.ToString(),
                DataObj = (ToDouble(WorkPiece2Text) * 1).ToString()
            });
            if (ToolUse1 == false)
            {
                newCollection.Add(new EcomData
                {
                    DataID = 45,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 43.ToString(),
                    DataObj = "0"
                });
            }
            else
            {
                newCollection.Add(new EcomData
                {
                    DataID = 45,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 43.ToString(),
                    DataObj = "1"
                });
            }
            if (ToolUse2 == false)
            {
                newCollection.Add(new EcomData
                {
                    DataID = 46,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 44.ToString(),
                    DataObj = "0"
                });
            }
            else
            {
                newCollection.Add(new EcomData
                {
                    DataID = 46,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 44.ToString(),
                    DataObj = "1"
                });
            }
            if (ToolUse3 == false)
            {
                newCollection.Add(new EcomData
                {
                    DataID = 47,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 45.ToString(),
                    DataObj = "0"
                });
            }
            else
            {
                newCollection.Add(new EcomData
                {
                    DataID = 47,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 45.ToString(),
                    DataObj = "1"
                });
            }
            if (ToolUse4 == false)
            {
                newCollection.Add(new EcomData
                {
                    DataID = 48,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 46.ToString(),
                    DataObj = "0"
                });
            }
            else
            {
                newCollection.Add(new EcomData
                {
                    DataID = 48,
                    DataType = "double",
                    VarType = VarType.Int32,
                    DataName = 46.ToString(),
                    DataObj = "1"
                });
            }
            newCollection.Add(new EcomData
            {
                DataID = 49,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 47.ToString(),
                DataObj = (ToDouble(RowSpacing) * 10000).ToString()
            });

            newCollection.Add(new EcomData
            {
                DataID = 50,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 48.ToString(),
                DataObj = (ToDouble(Angle2) * 100000).ToString()
            });

            newCollection.Add(new EcomData
            {
                DataID = 51,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 49.ToString(),
                DataObj = (ToDouble(Angle3) * 100000).ToString()
            });

            newCollection.Add(new EcomData
            {
                DataID = 52,
                DataType = "double",
                VarType = VarType.Int32,
                DataName = 50.ToString(),
                DataObj = (ToDouble(Angle4) * 100000).ToString()
            });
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
                    var view = this.ModuleView as Views.PlcFormula;
                    view?.Close();// 关闭视图
                }));
            }
        }
        

            public class workTest
        {
            
            public double 元器件料号 { get; set; }
            public string 元器件名称 { get; set; }
            public string 工位夹爪编号 { get; set; }
            public string 安装方向 { get; set; }
            public double 取料Z1 { get; set; }
            public double 拍照Z1 { get; set; }
            public double 放料Z1 { get; set; }
            public double 压料Z1 { get; set; }
            public double 取料Z2 { get; set; }
            public double 拍照Z2 { get; set; }
            public double 放料Z2 { get; set; }
            public double 压料Z2 { get; set; }
            public string 压块编号{ get; set; }
        }

            public class Test1
        {
            public string 规格名 { get; set; }
            public double 元器件料号1 { get; set; }
            public double 元器件料号2 { get; set; }
            public double PCB料号 { get; set; }

            public double 规格号 { get; set; }

        }

        public class pcbTest
        {

            public double PCB料号 { get; set; }
            public double PCB列数 { get; set; }
            public double 列间距 { get; set; }
            public double 拍照角度 { get; set; }
            public double 爪1第1批次X坐标 { get; set; }
            public double 爪1第1批次Y坐标 { get; set; }
            public double 爪2第1批次X坐标 { get; set; }
            public double 爪2第1批次Y坐标 { get; set; }
            public double 爪3第1批次X坐标 { get; set; }
            public double 爪3第1批次Y坐标 { get; set; }
            public double 爪4第1批次X坐标 { get; set; }
            public double 爪4第1批次Y坐标 { get; set; }
            public double 爪5第1批次X坐标 { get; set; }
            public double 爪5第1批次Y坐标 { get; set; }
            public double Mark1点X坐标 { get; set; }
            public double Mark1点Y坐标 { get; set; }
            public double Mark2点X坐标 { get; set; }
            public double Mark2点Y坐标 { get; set; }
            public double 行间距 { get; set; }

            public double 拍照角度2 { get; set; }

            public double 取料角度 { get; set; }

            public double 取料角度2 { get; set; }

        }

        public class PCBTXT
        {
            public double PCB料号 { get; set; }

            public double 单板该爪插件总数 { get; set; }
            public double 列间距 { get; set; }
            public double 行间距 { get; set; }
            public double 拍照角度 { get; set; }
            public double Mark2X { get; set; }
            public double Mark2Y { get; set; }
            public double 爪1第1批次X { get; set; }
            public double 爪1第1批次Y { get; set; }
            public double 爪2第1批次X { get; set; }
            public double 爪2第1批次Y { get; set; }
            public double 爪3第1批次X { get; set; }
            public double 爪3第1批次Y { get; set; }
            public double 爪4第1批次X { get; set; }
            public double 爪4第1批次Y { get; set; }

            public double 拍照角度2 { get; set; }
            public double 取料角度 { get; set; }
            public double 取料角度2 { get; set; }

        }
        //新建文件按钮对应程序

        [NonSerialized] private CommandBase _newfileCommand;
        public CommandBase NewFileCommand
        {
            get { return _newfileCommand ?? (_newfileCommand = new CommandBase( (obj) => 
                    {
                        // 定义文件路径
                        string filePath = @"D:\视觉主机配方.xlsx";
                        string filePath1 = @"D:\视觉主机规格号.xlsx";
                        string filePath2 = @"D:\视觉主机PCB配方.xlsx";
                        if (!File.Exists(filePath))
                        {
                            // 定义列标题
                            var data = new List<workTest>
                            {new workTest { 元器件料号 = 110001,元器件名称="110001",工位夹爪编号="110001",安装方向="110001",取料Z1=110001,拍照Z1=110001,放料Z1=110001,压料Z1=110001,取料Z2=110001,拍照Z2=110001,放料Z2=110001,压料Z2=110001,压块编号="01"},
                             new workTest { 元器件料号 = 120002,元器件名称="120002",工位夹爪编号="120002",安装方向="120002",取料Z1=120002,拍照Z1=120002,放料Z1=120002,压料Z1=120002,取料Z2=120002,拍照Z2=120002,放料Z2=120002,压料Z2=120002,压块编号="01"},
                                new workTest { 元器件料号 = 130003,元器件名称="130003",工位夹爪编号="130003",安装方向="130003",取料Z1=130003,拍照Z1=130003,放料Z1=130003,压料Z1=130003,取料Z2=130003,拍照Z2=130003,放料Z2=130003,压料Z2=130003,压块编号="02"},
                                new workTest { 元器件料号 = 140004,元器件名称="140004",工位夹爪编号="140004",安装方向="140004",取料Z1=140004,拍照Z1=140004,放料Z1=140004,压料Z1=140004,取料Z2=140004,拍照Z2=140004,放料Z2=140004,压料Z2=140004,压块编号="02"},
                                new workTest { 元器件料号 = 150005,元器件名称="150005",工位夹爪编号="150005",安装方向="150005",取料Z1=150005,拍照Z1=150005,放料Z1=150005,压料Z1=150005,取料Z2=150005,拍照Z2=150005,放料Z2=150005,压料Z2=150005,压块编号="01"},

                            };
                            
                            // 使用MiniExcel写入数据
                            MiniExcel.SaveAs(filePath, data);

                            NewfileTEST = "视觉主机配方文件创建完成！";
                        }
                        else
                        {
                            NewfileTEST = "视觉主机配方文件已存在，创建失败！";
                            
                        }
                        if (!File.Exists(filePath1))
                        {
                            var project = new List<Test1>
                            {
                                new Test1{ 规格名 = "88888888",元器件料号1 = 110001,元器件料号2 =120002,PCB料号=12,规格号=12345} ,
                            };
                            MiniExcel.SaveAs(filePath1, project);
                            NewfileTEST2 = "视觉主机规格号文件创建完成！";
                        }
                        else
                        {
                            NewfileTEST2 = "视觉主机规格号文件已存在，创建失败！";
                        }

                        if (!File.Exists(filePath2))
                        {
                            var project = new List<pcbTest>
                            {
                                new pcbTest{ PCB料号 = 12,PCB列数 = 12,列间距 =12,拍照角度 = 12,爪1第1批次X坐标 = 12,爪1第1批次Y坐标 = 12,爪2第1批次X坐标 = 12,爪2第1批次Y坐标 =12,爪3第1批次X坐标 = 12,爪3第1批次Y坐标 = 12,爪4第1批次X坐标 = 12,爪4第1批次Y坐标 = 12,爪5第1批次X坐标 = 12,爪5第1批次Y坐标 = 12,Mark1点X坐标 = 12,Mark1点Y坐标 = 12,Mark2点X坐标 = 12,Mark2点Y坐标 = 12,行间距=12,拍照角度2=12,取料角度=12,取料角度2=12,} ,
                            };
                            MiniExcel.SaveAs(filePath2, project);
                            NewfileTEST3 = "视觉主机PCB配方文件创建完成！";
                        }
                        else
                        {
                            NewfileTEST3 = "视觉主机PCB配方文件已存在，创建失败！";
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
                    //读取视觉料号配方
                    string filePath = @"D:\视觉主机配方.xlsx";
                    if (File.Exists(filePath))
                    {
                        var rows = MiniExcel.Query<workTest>(filePath);
                        WorkPieces1 = new List<string>();
                        foreach (var row in rows)
                        {
                            // 假设第一列是字符串类型
                            if (row.元器件料号 != null)
                            {
                                WorkPieces1.Add(row.元器件料号.ToString());
                            }
                        }

                        WorkPieces2 = new List<string>();
                        foreach (var row in rows)
                        {
                            // 假设第一列是字符串类型
                            if (row.元器件料号 != null)
                            {
                                WorkPieces2.Add(row.元器件料号.ToString());
                            }
                        }

                    }
                    //读取视觉PCB配方
                    string filePath2 = @"D:\视觉主机PCB配方.xlsx";
                    if (File.Exists(filePath2))
                    {
                        var pcbs = MiniExcel.Query<pcbTest>(filePath2);
                        PCBSNumber = new List<string>();
                        foreach (var pcb in pcbs)
                        {
                            // 假设第一列是字符串类型
                            if (pcb.PCB料号.ToString() != null)
                            {
                                PCBSNumber.Add(pcb.PCB料号.ToString());
                            }

                        }



                    }
                    ////////////////////////读取视觉规格号文件/
                    string filename = SystemConfig.Ins.SolutionPathText;
                    FileName = filename.Substring(filename.LastIndexOf('\\') + 1);
                    // 检查结尾是否为 .vm 并去掉
                    if (FileName.EndsWith(".vm"))
                    {
                        FileName = FileName.Substring(0, FileName.Length - 3);
                    }
                    //读取规格号对应料号
                    string filePath1 = @"D:\视觉主机规格号.xlsx";
                    if (File.Exists(filePath1))
                    {
                        var filenames = MiniExcel.Query<Test1>(filePath1);
                        foreach (var name in filenames)
                        {
                            if (FileName == name.规格名)
                            {
                                
                                WorkPiece1Text = name.元器件料号1.ToString();
                                WorkPiece2Text = name.元器件料号2.ToString();
                                PCBNumberText = name.PCB料号.ToString();
                                //WorkNumber = name.规格号.ToString();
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

                    //*****************************************视觉配方保存****************************************************************************************************
                    //*****************************************视觉配方保存****************************************************************************************************
                    //*****************************************视觉配方保存****************************************************************************************************
                    string filePath = @"D:\视觉主机配方.xlsx";
                    
                    var rowtext = new List<workTest>();
                    
                    if (File.Exists(filePath))
                    {
                        SavefileTEST = "配方更新中！";
                        int a = 0;//数据工件一更新标记
                        int b = 0;//数据工件二更新标记
                        var rows = MiniExcel.Query<workTest>(filePath);
                        
                        foreach (var row in rows)
                        {
                            if ((WorkPiece1Text == row.元器件料号.ToString()&&a==0) || (WorkPiece2Text == row.元器件料号.ToString()&&b==0))//更新已有的数据
                            {
                                if (WorkPiece1Text == row.元器件料号.ToString())//更新和第一个工件相关数据
                                {
                                    var newRow = new workTest
                                    {
                                        元器件料号 = ToDouble(WorkPiece1Text),
                                        元器件名称 = WorkName1,
                                        工位夹爪编号 = WorkTool1,
                                        安装方向 = ToolDirection1,
                                        取料Z1 = ToDouble(Work1_Z1),
                                        拍照Z1 = ToDouble(Work2_Z1),
                                        放料Z1 = ToDouble(Work3_Z1),
                                        压料Z1 = ToDouble(Work4_Z1),
                                        取料Z2 = ToDouble(Work1_Z2),
                                        拍照Z2 = ToDouble(Work2_Z2),
                                        放料Z2 = ToDouble(Work3_Z2),
                                        压料Z2 = ToDouble(Work4_Z2),
                                        压块编号 = BlockNumber1,
                                    };
                                    a = 1;
                                    rowtext.Add(newRow);
                                }
                                if (WorkPiece2Text == row.元器件料号.ToString())//更新和第二个工件相关数据
                                {
                                    var newRow = new workTest
                                    {
                                        元器件料号 = ToDouble(WorkPiece2Text),
                                        元器件名称 = WorkName2,
                                        工位夹爪编号 = WorkTool2,
                                        安装方向 = ToolDirection2,
                                        取料Z1 = ToDouble(Work1_Z3),
                                        拍照Z1 = ToDouble(Work2_Z3),
                                        放料Z1 = ToDouble(Work3_Z3),
                                        压料Z1 = ToDouble(Work4_Z3),
                                        取料Z2 = ToDouble(Work1_Z4),
                                        拍照Z2 = ToDouble(Work2_Z4),
                                        放料Z2 = ToDouble(Work3_Z4),
                                        压料Z2 = ToDouble(Work4_Z4),
                                        压块编号 = BlockNumber2,
                                    };
                                    b = 1;
                                    rowtext.Add(newRow);
                                }
                            }
                            else//保持原有数据
                            {
                                var newRow = new workTest
                                {
                                    元器件料号 = row.元器件料号,
                                    元器件名称 = row.元器件名称,
                                    工位夹爪编号 = row.工位夹爪编号,
                                    安装方向 = row.安装方向,
                                    取料Z1 = row.取料Z1,
                                    拍照Z1 = row.拍照Z1,
                                    放料Z1 = row.放料Z1,
                                    压料Z1 = row.压料Z1,
                                    取料Z2 = row.取料Z2,
                                    拍照Z2 = row.拍照Z2,
                                    放料Z2 = row.放料Z2,
                                    压料Z2 = row.压料Z2,
                                    压块编号 = row.压块编号,
                                };
                                rowtext.Add(newRow);
                            }
                        }
                        if (a == 0)//添加元器件1新数据
                        {
                            var newRow = new workTest
                            {
                                元器件料号 = ToDouble(WorkPiece1Text),
                                元器件名称 = WorkName1,
                                工位夹爪编号 = WorkTool1,
                                安装方向 = ToolDirection1,
                                取料Z1 = ToDouble(Work1_Z1),
                                拍照Z1 = ToDouble(Work2_Z1),
                                放料Z1 = ToDouble(Work3_Z1),
                                压料Z1 = ToDouble(Work4_Z1),
                                取料Z2 = ToDouble(Work1_Z2),
                                拍照Z2 = ToDouble(Work2_Z2),
                                放料Z2 = ToDouble(Work3_Z2),
                                压料Z2 = ToDouble(Work4_Z2),
                                压块编号 = BlockNumber1,
                            };
                            a = 1;
                            rowtext.Add(newRow);
                        }
                        if (b == 0)//添加元器件2新数据
                        {
                            var newRow = new workTest
                            {
                                元器件料号 = ToDouble(WorkPiece2Text),
                                元器件名称 = WorkName2,
                                工位夹爪编号 = WorkTool2,
                                安装方向 = ToolDirection2,
                                取料Z1 = ToDouble(Work1_Z3),
                                拍照Z1 = ToDouble(Work2_Z3),
                                放料Z1 = ToDouble(Work3_Z3),
                                压料Z1 = ToDouble(Work4_Z3),
                                取料Z2 = ToDouble(Work1_Z4),
                                拍照Z2 = ToDouble(Work2_Z4),
                                放料Z2 = ToDouble(Work3_Z4),
                                压料Z2 = ToDouble(Work4_Z4),
                                压块编号 = BlockNumber2,
                            };
                            b = 1;
                            rowtext.Add(newRow);
                        }
                        if (a == 1 && b == 1)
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
                    //*****************************************视觉PCB配方保存****************************************************************************************************
                    //*****************************************视觉PCB配方保存****************************************************************************************************
                    //*****************************************视觉PCB配方保存****************************************************************************************************
                    string filePath2 = @"D:\视觉主机PCB配方.xlsx";
                    var pcbtext = new List<pcbTest>();
                    if (File.Exists(filePath2))
                    {
                        SavefileTEST3 = "规格号更新中！";

                        int a = 0;//数据工件一更新标记
                        var pcbs = MiniExcel.Query<pcbTest>(filePath2);
                        foreach (var pcb in pcbs)
                        {
                            if (PCBNumberText == pcb.PCB料号.ToString())//更新和第一个工件相关数据
                            {
                                var newpcb = new pcbTest
                                {
                                    PCB料号 = ToDouble(PCBNumberText),
                                    PCB列数 = ToDouble(PCBcolumn),
                                    列间距 = ToDouble(ColumnSpacing),
                                    拍照角度 = ToDouble(Angle),
                                    爪1第1批次X坐标 = ToDouble(Tool1_First_X),
                                    爪1第1批次Y坐标 = ToDouble(Tool1_First_Y),
                                    爪2第1批次X坐标 = ToDouble(Tool2_First_X),
                                    爪2第1批次Y坐标 = ToDouble(Tool2_First_Y),
                                    爪3第1批次X坐标 = ToDouble(Tool3_First_X),
                                    爪3第1批次Y坐标 = ToDouble(Tool3_First_Y),
                                    爪4第1批次X坐标 = ToDouble(Tool4_First_X),
                                    爪4第1批次Y坐标 = ToDouble(Tool4_First_Y),
                                    爪5第1批次X坐标 = ToDouble(Tool5_First_X),
                                    爪5第1批次Y坐标 = ToDouble(Tool5_First_Y),
                                    Mark1点X坐标 = ToDouble(Mark1X),
                                    Mark1点Y坐标 = ToDouble(Mark1Y),
                                    Mark2点X坐标 = ToDouble(Mark2X),
                                    Mark2点Y坐标 = ToDouble(Mark2Y),
                                    行间距       = ToDouble(RowSpacing),
                                    拍照角度2    = ToDouble(Angle2),
                                    取料角度     = ToDouble(Angle3),
                                    取料角度2    = ToDouble(Angle4),
                                };
                                a = 1;
                                pcbtext.Add(newpcb);
                            }
                            else //保持原有数据
                            {
                                var newpcb = new pcbTest
                                {
                                    PCB料号 = pcb.PCB料号,
                                    PCB列数 = pcb.PCB列数,
                                    列间距 = pcb.列间距,
                                    拍照角度 = pcb.拍照角度,
                                    爪1第1批次X坐标 = pcb.爪1第1批次X坐标,
                                    爪1第1批次Y坐标 = pcb.爪1第1批次Y坐标,
                                    爪2第1批次X坐标 = pcb.爪2第1批次X坐标,
                                    爪2第1批次Y坐标 = pcb.爪2第1批次Y坐标,
                                    爪3第1批次X坐标 = pcb.爪3第1批次X坐标,
                                    爪3第1批次Y坐标 = pcb.爪3第1批次Y坐标,
                                    爪4第1批次X坐标 = pcb.爪4第1批次X坐标,
                                    爪4第1批次Y坐标 = pcb.爪4第1批次Y坐标,
                                    爪5第1批次X坐标 = pcb.爪5第1批次X坐标,
                                    爪5第1批次Y坐标 = pcb.爪5第1批次Y坐标,
                                    Mark1点X坐标 = pcb.Mark1点X坐标,
                                    Mark1点Y坐标 = pcb.Mark1点Y坐标,
                                    Mark2点X坐标 = pcb.Mark2点X坐标,
                                    Mark2点Y坐标 = pcb.Mark2点Y坐标,
                                    行间距 = pcb.行间距,
                                    拍照角度2    = pcb.拍照角度2,
                                    取料角度     = pcb.取料角度,
                                    取料角度2    = pcb.取料角度2,
                                };
                                pcbtext.Add(newpcb);

                            }
                        }
                        if (a == 0)//添加元器件1新数据
                        {
                            var newpcb = new pcbTest
                            {
                                PCB料号 = ToDouble(PCBNumberText),
                                PCB列数 = ToDouble(PCBcolumn),
                                列间距 = ToDouble(ColumnSpacing),
                                拍照角度 = ToDouble(Angle),
                                爪1第1批次X坐标 = ToDouble(Tool1_First_X),
                                爪1第1批次Y坐标 = ToDouble(Tool1_First_Y),
                                爪2第1批次X坐标 = ToDouble(Tool2_First_X),
                                爪2第1批次Y坐标 = ToDouble(Tool2_First_Y),
                                爪3第1批次X坐标 = ToDouble(Tool3_First_X),
                                爪3第1批次Y坐标 = ToDouble(Tool3_First_Y),
                                爪4第1批次X坐标 = ToDouble(Tool4_First_X),
                                爪4第1批次Y坐标 = ToDouble(Tool4_First_Y),
                                爪5第1批次X坐标 = ToDouble(Tool5_First_X),
                                爪5第1批次Y坐标 = ToDouble(Tool5_First_Y),
                                Mark1点X坐标 = ToDouble(Mark1X),
                                Mark1点Y坐标 = ToDouble(Mark1Y),
                                Mark2点X坐标 = ToDouble(Mark2X),
                                Mark2点Y坐标 = ToDouble(Mark2Y),
                                行间距       = ToDouble(RowSpacing),
                                拍照角度2    = ToDouble(Angle2),
                                取料角度     = ToDouble(Angle3),
                                取料角度2    = ToDouble(Angle4),
                            };
                            a = 1;
                            pcbtext.Add(newpcb);
                        }
                        if (a == 1 )
                        {
                            File.Delete(filePath2);
                            MiniExcel.SaveAs(filePath2, pcbtext);
                            SavefileTEST3 = "配方更新完成！";
                        }
                        else
                        {
                            SavefileTEST3 = "配方更新失败！";
                        }
                    }
                    else
                    {
                        SavefileTEST3 = "配方文件不存在！";
                        
                    }
                    //*****************************************视觉规格号保存****************************************************************************************************
                    //*****************************************视觉规格号保存****************************************************************************************************
                    //*****************************************视觉规格号保存****************************************************************************************************
                    string filePath1 = @"D:\视觉主机规格号.xlsx";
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
                            if (FileName == name.规格名)
                            {
                                var newName = new Test1
                                {   //已有规格号数据内容更新
                                    规格名      = FileName,
                                    元器件料号1 = ToDouble(WorkPiece1Text),
                                    元器件料号2 = ToDouble(WorkPiece2Text),
                                    PCB料号     = ToDouble(PCBNumberText),
                                    规格号      = ToDouble(WorkNumber),
                                };
                                a = 1;
                                filenametext.Add(newName);
                            }
                            else 
                            {    //原规格号数据内容继承
                                var newName = new Test1
                                {
                                    规格名      = name.规格名,
                                    元器件料号1 = name.元器件料号1,
                                    元器件料号2 = name.元器件料号2,
                                    PCB料号     = name.PCB料号,
                                    规格号      = name.规格号,
                                };
                                filenametext.Add(newName);
                            }
                        }
                        if (a == 0)
                        {   //历遍所有数据后无该规格号，视觉内容需新增
                            var newName = new Test1
                            {
                                规格名      = FileName,
                                元器件料号1 = WorkPiece1Text != null ? ToDouble(WorkPiece1Text) : 0,
                                元器件料号2 = WorkPiece2Text != null ? ToDouble(WorkPiece2Text):0,
                                PCB料号     = PCBNumberText != null ? ToDouble(PCBNumberText) : 0,
                                规格号      = WorkNumber != null ? ToDouble(WorkNumber):0,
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
        
        //PCB文档读取按钮
        [NonSerialized] private CommandBase _txtreadcommand;
        public CommandBase TXTReadCommand
        {
            get
            {
                

                return _txtreadcommand ?? (_txtreadcommand = new CommandBase((obj) =>
                {
                    var result = HandyControl.Controls.MessageBox.Show(
                            "Mark1位置是否确认？",
                            "操作确认",
                            System.Windows.MessageBoxButton.YesNo,
                            System.Windows.MessageBoxImage.Question
                            );
                    if (result == System.Windows.MessageBoxResult.Yes)
                    {
                        string filePath1 = @"D:\" + PCBNumber + ".xlsx";
                        if (File.Exists(filePath1))
                        {
                            var filenames = MiniExcel.Query<PCBTXT>(filePath1);
                            foreach (var name in filenames)
                            {
                                if (PCBNumber == name.PCB料号.ToString())
                                {

                                    PCBcolumn = name.单板该爪插件总数.ToString();
                                    ColumnSpacing = name.列间距.ToString();
                                    RowSpacing = name.行间距.ToString();
                                    Angle = name.拍照角度.ToString();
                                    Mark2X = name.Mark2X.ToString() + Mark1X;
                                    Mark2Y = name.Mark2Y.ToString() + Mark1Y;
                                    Tool1_First_X = name.爪1第1批次X.ToString() + Mark1X;
                                    Tool1_First_Y = name.爪1第1批次Y.ToString() + Mark1Y;
                                    Tool2_First_X = name.爪2第1批次X.ToString() + Mark1X;
                                    Tool2_First_Y = name.爪2第1批次Y.ToString() + Mark1Y;
                                    Tool3_First_X = name.爪3第1批次X.ToString() + Mark1X;
                                    Tool3_First_Y = name.爪3第1批次Y.ToString() + Mark1Y;
                                    Tool4_First_X = name.爪4第1批次X.ToString() + Mark1X;
                                    Tool4_First_Y = name.爪4第1批次Y.ToString() + Mark1Y;
                                    Angle2        = name.拍照角度2.ToString();
                                    Angle3        = name.取料角度.ToString();
                                    Angle4        = name.取料角度2.ToString();
                                }

                            }
                        }
                        else
                        {
                            MessageView.Ins.MessageBoxShow("D盘根目录中不存在名称为" + PCBNumber + "的料号文件");
                        }
                    }


                }
                ));
            }
        }

        //位置读取按钮
        [NonSerialized] private CommandBase _plcreadcommand;
        public CommandBase PLCReadCommand
        {
            get
            {
                return _plcreadcommand ?? (_plcreadcommand = new CommandBase((obj) =>
                {
                    var plc = Solution.Ins.EPlcManager.Get(CurKey);// 根据当前Key获取PLC实例
                    if (plc != null)
                    {
                        //if(_plcreadtext.Count==0)
                        //{ 
                        SetPLCReadText();
                        //}
                        var varLength = _plcreadtext.Select(x => x.VarType).ToList();// 获取所有变量的类型列表
                        plc.Read(4002, varLength, out var varResultX);// 从PLC读取数据
                        if (varResultX[0] is int intValueX)
                        {
                            long C = (long)(uint)varResultX[0] | ((long)(uint)varResultX[1] << 32);
                            string Mark1X = (C / 10000.0).ToString();
                        }
                        else
                        { }
                        plc.Read(4022, varLength, out var varResultY);// 从PLC读取数据
                        if (varResultY[0] is int intValueY)
                        {
                            uint A = (uint)(int)varResultY[0];
                            uint B = (uint)(int)varResultY[1];
                            long C = (long)A | ((long)B << 32);
                            Mark1Y = ((long)C / 10000).ToString();
                        }
                        else
                        {
                            MessageView.Ins.MessageBoxShow("读取失败,数据类型错误"); 
                        }
                    }
                    else
                    {
                        MessageView.Ins.MessageBoxShow("读取失败,请检查配方工具通讯设置");
                        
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