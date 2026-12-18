using DMSkin.Socket;
using PCComm;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using VM.Start.Common.Provide;
using VM.Start.Common.Enums;
using System.Runtime.Serialization;
using Communination.PLC;
using VM.Start.Common.Helper;
using VM.Start.Core;
using VM.Start.Events;

namespace VM.Start.Communacation
{
    ////通讯模式
    //[Serializable]
    //public enum eCommunicationType
    //{
    //    TCP客户端 = 0,//客户端
    //    TCP服务器 = 1,//服务端
    //    UDP通讯 = 2,//udp
    //    串口通讯 = 3,//串口
    //}

    //  通讯模式

    public delegate void ReceiveString(string str);

    [Serializable]
    public class ECommunacation:NotifyPropertyBase
    {
        [NonSerialized] private AutoResetEvent m_RecStrSignal = new AutoResetEvent(false);

        [NonSerialized] private Queue<string> m_RecStrQueue = new Queue<string>(); //接收信号总数 为0 的时候 表示没有接收到信号

        /// <summary>
        /// 发送与接收改用各自的锁。原来全部 lock(this)：一旦 Send 在对端不可达时阻塞，
        /// 「断开连接」「停止接收」都会一起卡在这个锁上，界面线程调用即未响应。
        /// </summary>
        [NonSerialized] private object m_SendLock;
        [NonSerialized] private object m_RecLock;

        private object SendLock
        {
            get
            {
                if (m_SendLock != null) return m_SendLock;
                Interlocked.CompareExchange(ref m_SendLock, new object(), null);
                return m_SendLock ?? (m_SendLock = new object());
            }
        }

        private object RecLock
        {
            get
            {
                if (m_RecLock != null) return m_RecLock;
                Interlocked.CompareExchange(ref m_RecLock, new object(), null);
                return m_RecLock ?? (m_RecLock = new object());
            }
        }

        /// <summary>
        /// 连接健康看门狗。网线被拔掉时对端不会发 FIN/RST，收发线程会一直阻塞在
        /// socket.Receive 上，连接状态永远停在“已连接”，界面怎么刷都不会变。
        /// 这里按秒轮询链路与套接字状态，发现异常立即把状态置为断开。
        /// </summary>
        [NonSerialized] private Thread m_HealthWatchThread;
        [NonSerialized] private volatile bool m_HealthWatchRunning;
        [NonSerialized] private volatile int m_HealthWatchGen;
        [NonSerialized] private int m_LostHandling;

        /// <summary>看门狗轮询间隔（毫秒）</summary>
        private const int HealthWatchIntervalMs = 1000;

        private bool m_IsStartRec = false; //是否开始监听接收

        [field: NonSerialized] public event ReceiveString ReceiveString; //接受数据事件
        public string Key { get; set; } //
        public int Encode { get; set; } //编号
        private eCommunicationType _mECommunicationType=eCommunicationType.TcpClient;
        public eCommunicationType ECommunicationType //通讯模式
        {
            get => _mECommunicationType;
            set
            {
                _mECommunicationType = value;
                RaisePropertyChanged();
            }
        }
        private bool _isConnected;
        /// <summary>
        /// 是否开始连接 或监听。掉线由后台收发线程判定并回写，
        /// 必须发通知，否则通讯设置界面的「连接/断开」开关要重开窗口才刷新。
        /// </summary>
        public bool IsConnected
        {
            get => _isConnected;
            set
            {
                if (_isConnected == value) return;
                _isConnected = value;
                RaisePropertyChangedSafe(nameof(IsConnected));
            }
        }
        public bool IsSendByHex { get; set; } // 使用十六进制发送
        public bool IsReceivedByHex { get; set; } // 使用十六进制接收

        private bool m_IsPlcDisconnect; //plc断开连接的时候 不显示下线提示 目前只有tcp客户端才会用到

        #region "网口参数"

        public string RemoteIP { get; set; } = "127.0.0.1"; //远程ip
        public int RemotePort { get; set; } = 9000; //远程端口
        public int LocalPort { get; set; } = 8000; //本地端口

        private List<string> m_SocketIpPortList = new List<string>(); //作为tcp服务端的时候 显示客户端的信息

        #endregion

        #region "串口参数"

        public string PortName { get; set; } = "COM1"; //串口号
        public string BaudRate { get; set; } = "9600"; //波特率
        public string Parity { get; set; } = "None"; //校验位
        public string DataBits { get; set; } = "8"; //数据位
        public string StopBits { get; set; } = "One"; //停止位

        #endregion
        

        [NonSerialized]
        private string _SendText;

        /// <summary>
        /// 发送的文本
        /// </summary>
        public string SendText
        {
            get => _SendText;
            set
            {
                _SendText = value;
                RaisePropertyChanged();
            }
        }

        [NonSerialized]
        private string _ReceiveText;

        /// <summary>
        /// 接收的文本
        /// </summary>
        public string ReceiveText
        {
            get => _ReceiveText;
            set
            {
                _ReceiveText = value;
                RaisePropertyChanged();
            }
        }

        #region Command
        [NonSerialized]
        private CommandBase _ConnectCommand;
        public CommandBase ConnectCommand
        {
            get
            {
                if (_ConnectCommand == null)
                {
                    _ConnectCommand = new CommandBase(
                        (obj) =>
                        {
                            try
                            {
                                if (IsConnected)
                                {
                                    DisConnect();
                                }
                                else
                                {
                                    Connect();
                                }
                            }
                            catch (Exception ex)
                            {
                                Logger.AddLog($"[{Key}]切换连接状态失败：{ex.Message}");
                            }
                            finally
                            {
                                // 界面开关是 OneWay 绑定：若连接失败、属性值没有变化，
                                // 就不会有任何通知，开关会一直停在用户点下去的样子，
                                // 看起来就是「状态不刷新」。这里无条件重发一次，强制界面回读真实值。
                                RaisePropertyChangedSafe(nameof(IsConnected));
                                RaisePropertyChangedSafe(nameof(IsHasObjectConnected));
                            }
                            EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
                        }
                    );
                }
                return _ConnectCommand;
            }
        }

        [NonSerialized]
        private CommandBase _SendCommand;
        public CommandBase SendCommand
        {
            get
            {
                if (_SendCommand == null)
                {
                    _SendCommand = new CommandBase(
                        (obj) =>
                        {
                            if (IsConnected)
                            {
                                SendStr(SendText);
                            }
                        }
                    );
                }
                return _SendCommand;
            }
        }

        [NonSerialized]
        private CommandBase _ClearSendTextCommand;
        public CommandBase ClearSendTextCommand
        {
            get
            {
                if (_ClearSendTextCommand == null)
                {
                    _ClearSendTextCommand = new CommandBase(
                        (obj) =>
                        {
                            SendText = "";
                        }
                    );
                }
                return _ClearSendTextCommand;
            }
        }

        [NonSerialized]
        private CommandBase _ClearReceiveTextCommand;
        public CommandBase ClearReceiveTextCommand
        {
            get
            {
                if (_ClearReceiveTextCommand == null)
                {
                    _ClearReceiveTextCommand = new CommandBase(
                        (obj) =>
                        {
                            ReceiveText = "";
                        }
                    );
                }
                return _ClearReceiveTextCommand;
            }
        }

        #endregion

        public string Remarks { get; set; } //备注

        [NonSerialized] private DMTcpServer m_DMTcpServer; //tcp服务端
        [NonSerialized] private DMTcpClient m_DMTcpClient; //tcp客户端
        [NonSerialized] private DMUdpClient m_DMUdpClient; //udp
        [NonSerialized] private MySerialPort m_MySerialPort; //串口

        

        public DMTcpClient DMTcpClient() //返回tcp客户端
        {
            return m_DMTcpClient;
        }

        // public bool IsHasObjectConnected { get; set; }// 是否已经连接上对象

        private int m_ObjectConnectedCount = 0; //已经连接目标数量 tcp服务端会有多个的可能

        public bool IsHasObjectConnected
        {
            get => m_ObjectConnectedCount > 0 ? true : false;
            set
            {
                bool before = m_ObjectConnectedCount > 0;
                if (value == true)
                {
                    if (m_ObjectConnectedCount < 0)
                    {
                        m_ObjectConnectedCount = 1;
                    }
                    else
                    {
                        m_ObjectConnectedCount++;
                    }
                }
                else
                {
                    m_ObjectConnectedCount--;
                }

                // 只有「有没有对端连接」这个结果变化时才通知，避免计数抖动刷屏
                if (before != (m_ObjectConnectedCount > 0))
                {
                    RaisePropertyChangedSafe(nameof(IsHasObjectConnected));
                }
            }
        }

        /// <summary>
        /// 手动 设置连接状态 针对eplc添加的功能
        /// </summary>
        /// <param name="flag"></param>
        public void SetObjectConnected(bool flag)
        {
            bool before = m_ObjectConnectedCount > 0;
            m_ObjectConnectedCount = flag == true ? 1 : 0;
            if (before != (m_ObjectConnectedCount > 0))
            {
                RaisePropertyChangedSafe(nameof(IsHasObjectConnected));
            }
        }

        public ECommunacation()
        {
            ReceiveString += ECommunacation_ReceiveString;
        }

        /// <summary>
        /// 添加接收的数据到队列中
        /// </summary>
        public void AddRecString(string recStr)
        {
            if (m_IsStartRec != true) return;
            m_RecStrQueue.Enqueue(recStr);

            if (m_RecStrQueue.Count == 1)
            {
                m_RecStrSignal.Set();
            }
        }

        private void ECommunacation_ReceiveString(string str)
        {
            Logger.AddLog($"[{Key}]接收数据:{str}");
        }

        public bool Connect()
        {
            if (IsConnected) return true; //已经连接 则不执行

            switch (ECommunicationType)
            {
                case eCommunicationType.TcpClient:
                    if (m_DMTcpClient == null)
                    {
                        m_DMTcpClient = new DMTcpClient();
                        m_DMTcpClient.OnReceviceByte += M_DMTcpClient_OnReceviceByte;
                        m_DMTcpClient.OnStateInfo += M_DMTcpClient_OnStateInfo;
                        m_DMTcpClient.OnErrorMsg += M_DMTcpClient_OnErrorMsg;
                    }

                    m_DMTcpClient.ServerIp = RemoteIP;
                    m_DMTcpClient.ServerPort = RemotePort;
                    m_DMTcpClient.StartConnection();
                    
                    break;
                case eCommunicationType.TcpServer:
                    if (m_DMTcpServer == null)
                    {
                        m_DMTcpServer = new DMTcpServer();
                        m_DMTcpServer.OnReceviceByte += M_DMTcpServer_OnReceviceByte;
                        m_DMTcpServer.OnOnlineClient += M_DMTcpServer_OnOnlineClient;
                        m_DMTcpServer.OnOfflineClient += M_DMTcpServer_OnOfflineClient;
                    }

                    m_DMTcpServer.ServerIp = "0.0.0.0";
                    m_DMTcpServer.ServerPort = LocalPort;
                    IsConnected = m_DMTcpServer.Start();

                    break;
                case eCommunicationType.UDP:
                    if (m_DMUdpClient == null)
                    {
                        m_DMUdpClient = new DMUdpClient();

                        m_DMUdpClient.ReceiveByte += M_DMUdpClient_ReceiveByte;
                    }

                    m_DMUdpClient.RemoteIp = RemoteIP;
                    m_DMUdpClient.RemotePort = RemotePort;
                    m_DMUdpClient.LocalPort = LocalPort;
                    IsConnected = m_DMUdpClient.Start();
                    IsHasObjectConnected = IsConnected;

                    break;
                case eCommunicationType.COM:

                    if (m_MySerialPort == null)
                    {
                        m_MySerialPort = new MySerialPort();
                        m_MySerialPort.OnReceiveString += M_MySerialPort_OnReceiveString;
                    }

                    m_MySerialPort.PortName = PortName;
                    m_MySerialPort.BaudRate = BaudRate;
                    m_MySerialPort.DataBits = DataBits;
                    m_MySerialPort.StopBits = StopBits;
                    m_MySerialPort.Parity = Parity;

                    IsConnected = m_MySerialPort.OpenPort();

                    IsHasObjectConnected = IsConnected;
                    break;
                default:
                    break;
            }

            // 启动连接健康看门狗：拔网线这类静默断链只能靠主动轮询发现
            StartHealthWatch();

            return IsConnected;
        }

        private void M_DMTcpClient_OnErrorMsg(string msg)
        {
            // 收发出错（包括保活探测失败返回的 SocketException）一定意味着连接已经不可用，
            // 不能再拿 IsHasObjectConnected 当判断条件，否则状态会永远停在「已连接」。
            if (!IsConnected && !IsHasObjectConnected) return;

            IsHasObjectConnected = false;
            IsConnected = false;
            Logger.AddLog(
                $"与服务器的连接已断开（{msg}）  {RemoteIP}:{RemotePort}",
                Common.Enums.eMsgType.Error,
                isDispGrowl: true
            );
            EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
        }

        private void M_DMTcpClient_OnStateInfo(string msg, SocketState state)
        {
            if (m_IsPlcDisconnect) return;

            switch (state)
            {
                case SocketState.Connecting:
                    break;
                case SocketState.Connected:
                    IsHasObjectConnected = true;
                    IsConnected = true;
                    EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
                    Logger.AddLog(
                        $"已成功连接服务器  {RemoteIP}:{RemotePort}（TCP保活：{(m_DMTcpClient != null && m_DMTcpClient.IsKeepAliveEnabled ? "已启用 1s/1s" : "未启用，掉线识别依赖网络状态轮询")}）");
                    break;
                case SocketState.Reconnection: //重新连接服务器
                    EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
                    Logger.AddLog($"重新连接服务器  {RemoteIP}:{RemotePort}");
                    break;
                case SocketState.Disconnect:
                    {
                        bool wasConnected = IsConnected;
                        IsHasObjectConnected = false;
                        IsConnected = false;

                        if (wasConnected)
                        {
                            EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
                            Logger.AddLog($"与服务器的连接断开  {RemoteIP}:{RemotePort}");
                        }
                    }

                    break;
                case SocketState.StartListening:
                    break;
                case SocketState.StopListening:
                    break;
                case SocketState.ClientOnline:
                    break;
                case SocketState.ClientOnOff:
                    break;
                default:
                    break;
            }
        }

        //作为服务器 ,客户端已经下线
        private void M_DMTcpServer_OnOfflineClient(Socket temp)
        {
            IsHasObjectConnected = false;
            m_SocketIpPortList.Remove(temp.RemoteEndPoint.ToString());
            Logger.AddLog(
                $"{temp.RemoteEndPoint.ToString()}客户端已断开连接",
                Common.Enums.eMsgType.Error,
                isDispGrowl: true
            );
            if (IsHasObjectConnected == true) //还有连接则提示剩余信息
            {
                Logger.AddLog(
                    $"当前连接的客户端数量为 {m_ObjectConnectedCount} , \r\n{string.Join("\r\n", m_SocketIpPortList)}",
                    Common.Enums.eMsgType.Info,
                    isDispGrowl: true
                );
            }
            EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
        }

        //作为服务器 ,客户端已经上线
        private void M_DMTcpServer_OnOnlineClient(Socket temp)
        {
            IsHasObjectConnected = true;
            m_SocketIpPortList.Add(temp.RemoteEndPoint.ToString());
            Logger.AddLog(
                $"{temp.RemoteEndPoint.ToString()} 客户端已经连接",
                Common.Enums.eMsgType.Info,
                isDispGrowl: true
            );
            if (m_ObjectConnectedCount > 1) //还有连接则提示剩余信息
            {
                Logger.AddLog(
                    $"当前连接的客户端数量为 {m_ObjectConnectedCount} , \r\n{string.Join("\r\n", m_SocketIpPortList)}",
                    Common.Enums.eMsgType.Info,
                    isDispGrowl: true
                );
            }
            EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
        }

        public void DisConnect()
        {
            StopHealthWatch();
            m_IsPlcDisconnect = false;
            IsConnected = false;
            StopRecStrSignal();

            switch (ECommunicationType)
            {
                case eCommunicationType.TcpClient:
                    if (m_DMTcpClient != null) m_DMTcpClient.StopConnection();
                    break;
                case eCommunicationType.TcpServer:
                    if (m_DMTcpServer != null) m_DMTcpServer.Stop();
                    break;
                case eCommunicationType.UDP:
                    if (m_DMUdpClient != null) m_DMUdpClient.Stop();
                    IsHasObjectConnected = false;
                    break;
                case eCommunicationType.COM:
                    if (m_MySerialPort != null) m_MySerialPort.ClosePort();
                    IsHasObjectConnected = false;
                    break;
                default:
                    break;
            }
        }

        /// <summary>
        /// 三菱plc连接的时候 只能有一个客户端连接,plc访问的时候 先断开 eplc 故单独使用这个
        /// </summary>
        public void PlcDisConnect()
        {
            m_IsPlcDisconnect = true;
            StopRecStrSignal();

            switch (ECommunicationType)
            {
                case eCommunicationType.TcpClient:
                    m_DMTcpClient?.StopConnection();
                    break;
                default:
                    break;
            }

            EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
        }

        public bool SendStr(string str)
        {
            lock (SendLock)
            {
                bool flag = false;
                if (IsConnected == false)
                {
                    return false;
                }

                if (IsSendByHex == true)
                {
                    Logger.AddLog($"16进制数据:{HexTool.StrToHexStr(str)}");
                }

                switch (ECommunicationType)
                {
                    case eCommunicationType.TcpClient:
                        if (m_DMTcpClient != null)
                        {
                            flag = (bool)m_DMTcpClient?.SendCommand(str, IsSendByHex);
                        }

                        break;
                    case eCommunicationType.TcpServer:
                        if (m_DMTcpServer != null)
                        {
                            try
                            {
                                //强制下线,而此时正在发送数据,会到导致ClientSocketList内容变了 magical 2019-3-23 21:44:30
                                foreach (Socket s in m_DMTcpServer.ClientSocketList)
                                {
                                    if (s.Connected)
                                    {
                                        m_DMTcpServer?.SendData(((IPEndPoint)s.RemoteEndPoint).Address.ToString(),
                                            ((IPEndPoint)s.RemoteEndPoint).Port, str, IsSendByHex);
                                        flag = true;
                                    }
                                }
                            }
                            catch (Exception)
                            {
                            }
                        }

                        break;
                    case eCommunicationType.UDP:
                        if (m_DMUdpClient != null)
                        {
                            m_DMUdpClient?.SendText(str, IsSendByHex);
                            flag = true;
                        }

                        break;
                    case eCommunicationType.COM:
                        if (m_MySerialPort != null)
                        {
                            flag = (bool)m_MySerialPort?.WriteData(str, IsSendByHex);
                        }

                        break;
                    default:
                        break;
                }

                if (flag == true)
                {
                    Logger.AddLog($"[{Key}]发送数据:{str}");
                }
                else
                {
                    Logger.AddLog($"[{Key}]发送数据失败", Common.Enums.eMsgType.Error);
                }

                return flag;
            }
        }

        public void GetStr(out string pReturnStr)
        {
            string str = "";

            m_IsStartRec = true; //开始监听回调

            if (m_RecStrSignal == null)
                m_RecStrSignal = new AutoResetEvent(false);
            m_RecStrSignal.Reset(); //需要加这一句,因为断开连接的时候会执行 m_RecStrSignal.Set()

            if (m_RecStrQueue.Count > 0)
            {
                str = m_RecStrQueue.Dequeue();
            }
            else
            {
                if (m_RecStrSignal == null)
                    m_RecStrSignal = new AutoResetEvent(false);
                m_RecStrSignal.WaitOne();

                if (m_RecStrQueue.Count > 0)
                {
                    str = m_RecStrQueue.Dequeue();
                }
            }

            pReturnStr = str.Trim(); //最终赋值
        }

        public void StopRecStrSignal()
        {
            lock (RecLock)
            {
                m_IsStartRec = false;
                m_RecStrQueue.Clear();
                if (m_RecStrSignal == null)
                    m_RecStrSignal = new AutoResetEvent(false);
                m_RecStrSignal.Set(); //停止阻塞 当项目停止的时候 停止阻塞
            }
        }

        #region 连接健康看门狗

        /// <summary>
        /// 启动连接健康看门狗（重复调用无副作用）
        /// </summary>
        public void StartHealthWatch()
        {
            if (m_HealthWatchRunning) return;
            m_HealthWatchRunning = true;
            int gen = ++m_HealthWatchGen;
            m_HealthWatchThread = new Thread(() => HealthWatchLoop(gen));
            m_HealthWatchThread.IsBackground = true;
            m_HealthWatchThread.Name = "EComHealthWatch_" + Key;
            m_HealthWatchThread.Start();
        }

        /// <summary>
        /// 停止看门狗
        /// </summary>
        public void StopHealthWatch()
        {
            m_HealthWatchRunning = false;
            // 递增代次：正在 Sleep 的旧线程醒来后会自行退出，
            // 不会和随后新启动的看门狗同时存在
            m_HealthWatchGen++;
            m_HealthWatchThread = null;
        }

        private void HealthWatchLoop(int generation)
        {
            while (m_HealthWatchRunning && generation == m_HealthWatchGen)
            {
                try
                {
                    Thread.Sleep(HealthWatchIntervalMs);
                    if (!m_HealthWatchRunning || generation != m_HealthWatchGen) break;
                    if (!IsConnected) continue;

                    string reason = null;

                    switch (ECommunicationType)
                    {
                        case eCommunicationType.TcpClient:
                            {
                                // 网线拔出后本机网络会整体不可用，这一条通常在 1 秒内就能判定，
                                // 比等 TCP 保活（约 5~6 秒）更快
                                if (!NetworkInterface.GetIsNetworkAvailable())
                                {
                                    reason = "本机网络连接已断开";
                                    break;
                                }

                                // 对端主动关闭（收到 FIN）或套接字句柄已失效
                                if (SocketKeepAlive.IsPeerClosed(m_DMTcpClient?.Tcpclient?.Client))
                                {
                                    reason = "套接字已断开";
                                }

                                break;
                            }
                        case eCommunicationType.TcpServer:
                            {
                                if (m_DMTcpServer == null)
                                {
                                    reason = "服务端已释放";
                                }

                                break;
                            }
                        default:
                            break;
                    }

                    if (reason != null) HandleConnectionLost(reason);
                }
                catch (ThreadAbortException)
                {
                    break;
                }
                catch
                {
                    // 看门狗自身绝对不能把异常抛到线程外，否则状态就更没人维护了
                }
            }
        }

        /// <summary>
        /// 判定连接已丢失：回写状态、通知界面、关掉底层套接字让阻塞中的收发线程返回。
        /// </summary>
        private void HandleConnectionLost(string reason)
        {
            if (Interlocked.CompareExchange(ref m_LostHandling, 1, 0) != 0) return;
            try
            {
                if (!IsConnected) return;

                IsHasObjectConnected = false;
                IsConnected = false;

                Logger.AddLog(
                    $"[{Key}]连接已断开：{reason}  {RemoteIP}:{RemotePort}",
                    Common.Enums.eMsgType.Error,
                    isDispGrowl: true
                );

                // 关掉套接字，让阻塞在 Receive 上的收发线程立刻抛异常返回，
                // 由它自己走「延时重连」逻辑；网络恢复后会自动连回去
                try
                {
                    var client = m_DMTcpClient?.Tcpclient;
                    if (client != null) client.Close();
                }
                catch
                {
                }

                EventMgrLib.EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();
            }
            finally
            {
                Interlocked.Exchange(ref m_LostHandling, 0);
            }
        }

        #endregion

        // tcp服务端接收数据
        private void M_DMTcpServer_OnReceviceByte(Socket temp, byte[] dataBytes)
        {
            lock (RecLock)
            {
                string str = Encoding.Default.GetString(dataBytes).Trim().Trim('\0');
                if (!string.IsNullOrWhiteSpace(str))
                {
                    if (IsReceivedByHex == true) str = HexTool.StrToHexStr(str);
                    ReceiveString?.Invoke(str);
                    AddRecString(str);
                }
            }
        }

        // tcp客户端接收数据
        private void M_DMTcpClient_OnReceviceByte(byte[] dataBytes)
        {
            lock (RecLock)
            {
                string str = Encoding.Default.GetString(dataBytes).Trim().Trim('\0');
                if (!string.IsNullOrWhiteSpace(str))
                {
                    if (IsReceivedByHex == true) str = HexTool.StrToHexStr(str);
                    ReceiveString?.Invoke(str);
                    AddRecString(str);
                }
            }
        }

        //串口接收数据
        private void M_MySerialPort_OnReceiveString(string str)
        {
            lock (RecLock)
            {
                str = str.Trim('\0');
                if (!string.IsNullOrWhiteSpace(str))
                {
                    if (IsReceivedByHex) str = HexTool.StrToHexStr(str);
                    ReceiveString?.Invoke(str);
                    AddRecString(str);
                }
            }
        }

        //udp接收数据
        private void M_DMUdpClient_ReceiveByte(ReceiveDataEventArgs e)
        {
            lock (RecLock)
            {
                string str = Encoding.Default.GetString(e.Buffer).Trim().Trim('\0');
                if (!string.IsNullOrWhiteSpace(str))
                {
                    if (IsReceivedByHex == true) str = HexTool.StrToHexStr(str);
                    ReceiveString?.Invoke(str);
                    AddRecString(str);
                }
            }
        }

        /// <summary>
        /// 返回当前ecom的 Socket 只有网络通讯才有,目前只支持tcpclient
        /// </summary>
        /// <returns></returns>
        public Socket GetSocket()
        {
            switch (ECommunicationType)
            {
                case eCommunicationType.TcpClient:
                    if (m_DMTcpClient != null)
                    {
                        return m_DMTcpClient.Tcpclient?.Client;
                    }

                    break;
                case eCommunicationType.TcpServer:
                    Logger.AddLog(" TcpServer暂不支持获取 socket");
                    break;
                case eCommunicationType.UDP:
                    Logger.AddLog(" UDP暂不支持获取 socket");
                    break;
                case eCommunicationType.COM:
                    Logger.AddLog(" COM不支持获取 socket");
                    break;
                default:
                    break;
            }

            return null;
        }

        public string GetInfoStr()
        {
            string str = "";
            switch (ECommunicationType)
            {
                case eCommunicationType.TcpClient:
                    str = $"远程主机: {RemoteIP}:{RemotePort}";
                    break;
                case eCommunicationType.TcpServer:
                    str =
                        $"本地主机: 0.0.0.0:{LocalPort}\r\n客户端连接数量: {m_ObjectConnectedCount}\r\n客户端信息:\r\n{String.Join("\r\n", m_SocketIpPortList)}";

                    break;
                case eCommunicationType.UDP:
                    str = $"本地主机: 0.0.0.0:{LocalPort}\r\n远程主机: {RemoteIP}:{RemotePort}";
                    break;
                case eCommunicationType.COM:
                    str = $"串口号: {PortName}\r\n波特率: {BaudRate}\r\n校验位: {Parity}\r\n数据位: {DataBits}\r\n停止位: {StopBits}";
                    break;
                default:
                    break;
            }

            return str;
        }

        /// <summary>
        /// 设置串口回调数据解析规则 
        /// </summary>
        /// <param name="function"></param>
        public void SetSerialPortDataReceivedFunction(SerialPortDataReceivedFunction function)
        {
            //
            if (ECommunicationType == eCommunicationType.COM)
            {
                m_MySerialPort.DataReceivedFunction = function;
            }
        }

        [OnDeserializing()]
        internal void OnDeSerializingMethod(StreamingContext context)
        {
            m_RecStrSignal = new AutoResetEvent(false);
            m_RecStrQueue = new Queue<string>();
            IsConnected = false;
        }
        [field: NonSerialized]
        [ShallowCopy]
         public CommunaBase PLC { get; set; }
    }
}