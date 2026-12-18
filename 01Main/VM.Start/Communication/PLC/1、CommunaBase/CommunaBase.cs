
using Apps.Communication.Core;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net.NetworkInformation;
using System.Runtime.Serialization;
using System.Threading;

using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Communacation;

namespace Communination.PLC
{
    /// <summary>
    /// 通讯基础类
    /// </summary>
    [Serializable]
    public class CommunaBase : INotifyPropertyChanged
    {
        /// <summary>
        /// 属性变更通知（IsConnected 等状态会被后台通讯线程随时改写，
        /// 界面上的「连接/断开」开关依赖它实时刷新，不能省）
        /// </summary>
        [field: NonSerialized]
        public event PropertyChangedEventHandler PropertyChanged;

        [Browsable(false)]
        public string Key { get; set; }
            
            [DisplayName("备注"),Category("通用")]
        public string Remarks { get; set; }
        
        /// <summary>
        /// 通讯类型
        /// </summary>
        [DisplayName("通讯类型"),ReadOnly(true),Category("通用")]
        public PLCType communaType { get; set; }
        

        /// <summary>
        /// 从站地址
        /// </summary>
        [DisplayName("从站地址"),Category("网络参数")]
        public int SlaveAddress { get; set; } = 1;
        [DisplayName("最大周期"),Category("网络参数")]
        public int MaxCycleTimer { get; set; } = 5;

        /// <summary>
        /// 发送超时
        /// </summary>
        [DisplayName("发送超时"),Category("网络参数")]
        public int SendTimeOut { get; set; } = 1000;

        /// <summary>
        /// 接收超时
        /// </summary>
        [DisplayName("接收超时"),Category("网络参数")]
        public int ReceiveTimeOut { get; set; } = 1000;

        /// <summary>
        /// 数据格式
        /// </summary>
        [DisplayName("字节序"),Category("网络参数")]
        public DataFormat format { get; set; } = DataFormat.CDAB;

        /// <summary>
        /// 整数变量类型
        /// </summary>
        [Browsable(false)]
        public VarType Int_Type { get; set; } = VarType.Int32;

        /// <summary>
        /// 浮点变量类型
        /// </summary>
        [Browsable(false)]
        public VarType Float_Type { get; set; } = VarType.Float;
        
        protected  string _ip;
        protected  int _port;
        [DisplayName("IP"),Category("网络参数")]
        public string Ip
        {
            get => _ip;
            set => _ip = value;
        }
        [DisplayName("端口"),Category("网络参数")]
        public int Port
        {
            get => _port;
            set => _port = value;
        }

        
        /// <summary>
        /// 端口数据
        /// </summary>
        
        public ECommunacation eCom;

        /// <summary>
        /// 连接状态。掉线由后台读/写线程判定并回写，这里必须发通知，
        /// 否则通讯设置界面的「连接/断开」开关要重开窗口才刷新。
        /// </summary>
        [NonSerialized]
        private bool _isConnected;

        [Browsable(false)]
        public bool IsConnected
        {
            get => _isConnected;
            protected set
            {
                if (_isConnected == value) return;
                _isConnected = value;
                if (value)
                {
                    // 连上了，就允许掉线后自动重连
                    _wantConnected = true;
                    _manualDisconnected = false;
                }
                VM.Start.Common.Helper.NotifyPropertyBase.RaisePropertyChangedOnUi(
                    PropertyChanged, this, nameof(IsConnected));

                // 主界面「设备状态」面板只在 HardwareChangedEvent 里重建，
                // 这里不发事件的话，PLC 掉线/重连后主界面图标永远是绿的。
                // （相机、运动卡、自由通讯都是在自己状态变化时发这个事件的）
                try
                {
                    EventMgrLib.EventMgr.Ins.GetEvent<VM.Start.Events.HardwareChangedEvent>().Publish();
                }
                catch
                {
                    // 启动/退出阶段事件总线可能还没就绪，不能因此影响状态更新
                }
            }
        }

        /// <summary>
        /// 强制重发一次连接状态通知。
        /// 界面上的开关是 OneWay 绑定，用户点击时控件本地状态已经翻转，
        /// 若连接失败（值仍是 false）不会触发通知，开关就会停在错误位置，必须手动拉回。
        /// </summary>
        public void RaiseConnectedChanged()
        {
            VM.Start.Common.Helper.NotifyPropertyBase.RaisePropertyChangedOnUi(
                PropertyChanged, this, nameof(IsConnected));
        }

        #region 链路健康看门狗

        /// <summary>看门狗轮询间隔（毫秒）</summary>
        public const int HealthWatchIntervalMs = 1000;

        /// <summary>掉线后重连尝试间隔（毫秒）</summary>
        public const int ReconnectIntervalMs = 2000;

        [NonSerialized] private Thread _healthThread;
        [NonSerialized] private volatile bool _healthRunning;
        /// <summary>
        /// 看门狗代次。Stop 之后旧线程可能还在 Sleep 里没醒，此时又被 Start
        /// （切换配方就是「DisConnectAll 停、Connect 失败又启」），旧线程醒来看到
        /// _healthRunning 已恢复 true 就不会退出 —— 每切一次配方多留一个看门狗线程。
        /// 用代次让非最新一代的线程自行退出。
        /// </summary>
        [NonSerialized] private volatile int _healthGeneration;
        [NonSerialized] private volatile bool _wantConnected;
        /// <summary>true = 用户/程序主动断开，看门狗不应自动重连</summary>
        [NonSerialized] private volatile bool _manualDisconnected = true;
        [NonSerialized] private long _lastReconnectTicks;
        [NonSerialized] private volatile bool _autoReconnect = true;

        /// <summary>
        /// 掉线后是否自动重连（默认开启）。手动断开（DisConnect）不受此影响。
        /// </summary>
        [Browsable(false)]
        public bool AutoReconnect
        {
            get => _autoReconnect;
            set => _autoReconnect = value;
        }

        [Browsable(false)]
        public bool IsHealthWatchRunning => _healthRunning;

        /// <summary>
        /// 标记「期望连接」。子类 Connect() 开头必须先调用：
        /// 这样即使本次连接失败（PLC 还没上电、网线还没插），
        /// 设备恢复后看门狗也会自动连上，不用人去点一下开关。
        /// </summary>
        protected void MarkConnectRequested()
        {
            _wantConnected = true;
            _manualDisconnected = false;
        }

        /// <summary>
        /// 启动链路健康看门狗（重复调用无副作用）。
        /// 现场问题：ModbusTCP/MC 的掉线只能靠读写失败发现，不跑流程时拔掉网线
        /// 状态会一直停在“已连接”，界面重开也不刷新。这里用 1 秒轮询补上主动探测。
        /// </summary>
        public void StartHealthWatch()
        {
            if (_healthRunning) return;
            _healthRunning = true;
            int generation = ++_healthGeneration;
            _healthThread = new Thread(() => HealthWatchLoop(generation))
            {
                IsBackground = true,
                Name = "PlcHealthWatch_" + (string.IsNullOrEmpty(Key) ? communaType.ToString() : Key)
            };
            _healthThread.Start();
        }

        /// <summary>停止看门狗（删除通讯配置、程序退出时调用）</summary>
        public void StopHealthWatch()
        {
            _healthRunning = false;
            _healthThread = null;
        }

        /// <summary>
        /// 链路是否还活着。基类无法判断，由子类用真实套接字实现。
        /// 返回 false 会触发掉线处理。
        /// </summary>
        protected virtual bool ProbeLinkAlive()
        {
            return true;
        }

        /// <summary>
        /// 判定掉线时的处理：置状态并记录一次日志（由看门狗线程调用）。
        /// </summary>
        protected virtual void OnLinkLost()
        {
            if (!IsConnected) return;
            IsConnected = false;
            Logger.AddLog($"[{Key}] 连接已断开（链路探测失败），正在尝试自动重连…");
        }

        private void HealthWatchLoop(int generation)
        {
            while (_healthRunning)
            {
                try
                {
                    Thread.Sleep(HealthWatchIntervalMs);
                    if (!_healthRunning) break;
                    // 已被新一批重启（Stop→Start 快速交替）：本线程是旧代次，退出
                    if (generation != _healthGeneration) break;

                    if (IsConnected)
                    {
                        if (!ProbeLinkAlive()) OnLinkLost();
                        continue;
                    }

                    // 已断开：只有“曾经连上过 + 不是手动断开 + 开了自动重连”才重连
                    if (!_autoReconnect || !_wantConnected || _manualDisconnected) continue;

                    long now = DateTime.UtcNow.Ticks;
                    if (now - Interlocked.Read(ref _lastReconnectTicks) < ReconnectIntervalMs * TimeSpan.TicksPerMillisecond)
                        continue;
                    Interlocked.Exchange(ref _lastReconnectTicks, now);

                    // 网线还没插回去时不必白试（Connect 会阻塞到超时）
                    if (!NetworkInterface.GetIsNetworkAvailable()) continue;

                    Connect();
                }
                catch
                {
                    // 看门狗自身绝不能挂掉
                }
            }
        }

        #endregion

        //互斥锁

        /// <summary>
        /// 构造函数
        /// </summary>
        public CommunaBase(PLCType type)
        {
            communaType = type;
        }

        /// <summary>
        /// 连接
        /// </summary>
        public virtual void Connect()
        {

        }

        /// <summary>
        /// 断开连接。子类 override 时必须先调用 base.DisConnect()，
        /// 由基类把「手动断开」标记置上，否则看门狗会把这次断开当成掉线自动连回去。
        /// </summary>
        public virtual void DisConnect()
        {
            _manualDisconnected = true;
            IsConnected = false;
        }

        /// <summary>
        /// 读取数据
        /// </summary>
        public virtual void Read(int address,List<VarType> VarLength,out List<object> varResult)
        {
            varResult = new List<object>();
        }

        /// <summary>
        /// 按指定寄存器区域读取数据。
        /// 基类不支持区域概念（如三菱 MC 只有 D/M 区），默认退回保持寄存器的老行为；
        /// Modbus 子类会覆盖它，按 0x/1x/3x/4x 选对应的功能码。
        /// </summary>
        public virtual void Read(int address, List<VarType> VarLength, out List<object> varResult, PlcRegisterArea area)
        {
            Read(address, VarLength, out varResult);
        }

        /// <summary>
        /// 写入数据
        /// </summary>
        public virtual void Write(int address, List<object> writeVar,List<VarType> VarLength) { }

        /// <summary>
        /// 按指定寄存器区域写入数据。基类退回保持寄存器的老行为，Modbus 子类按区域选功能码。
        /// </summary>
        public virtual void Write(int address, List<object> writeVar, List<VarType> VarLength, PlcRegisterArea area)
        {
            Write(address, writeVar, VarLength);
        }

        /// <summary>
        /// 区域是否可写：1x 离散输入、4x 输入寄存器在 Modbus 标准里都是只读的。
        /// </summary>
        public static bool IsAreaWritable(PlcRegisterArea area)
        {
            return area != PlcRegisterArea.DiscreteInput && area != PlcRegisterArea.InputRegister;
        }

        [OnDeserialized()]
        internal void OnDeSerializedMethod(StreamingContext context)
        {
            // 反序列化不会执行字段初始化器，[NonSerialized] 的字段会回到 false。
            // 若不在这里恢复，方案保存再打开后 AutoReconnect 变成 false，
            // 掉线就再也不会自动重连了（必须打死这个坑）。
            _autoReconnect = true;
            _manualDisconnected = true;   // 刚加载，还没请求连接
            _wantConnected = false;
            _healthThread = null;
            _healthRunning = false;
         //   new SimpleHybirdLock();
            // VarLength = new List<VarType>();
            // varResult = new List<object>();
        }

    }
}
