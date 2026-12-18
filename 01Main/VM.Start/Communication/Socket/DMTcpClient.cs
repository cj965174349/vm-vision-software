using VM.Start.Communacation;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace DMSkin.Socket
{
    public class DMTcpClient : Component
    {
        public DMTcpClient()
        {
            _ReConnectionTime = 3000;
            CreateContainer();
        }

        public DMTcpClient(IContainer container)
        {
            _ReConnectionTime = 3000;
            container.Add(this);
            CreateContainer();
        }
        /// <summary>
        /// 服务器IP地址
        /// </summary>
        [Description("服务端IP")]
        [Category("TcpClient属性")]
        public string ServerIp
        {
            get => _ServerIp;
            set => _ServerIp = value;
        }
        /// <summary>
        /// 服务器监听端口
        /// </summary>
        [Description("服务端监听端口")]
        [Category("TcpClient属性")]
        public int ServerPort
        {
            get => _ServerPort;
            set => _ServerPort = value;
        }
        /// <summary>
        /// TcpClient操作类
        /// </summary>
        [Description("TcpClient操作类")]
        [Browsable(false)]
        [Category("TcpClient隐藏属性")]
        public TcpClient Tcpclient
        {
            get => _Tcpclient;
            set => _Tcpclient = value;
        }
        /// <summary>
        /// TcpClient连接服务端线程
        /// </summary>
        [Description("TcpClient连接服务端线程")]
        [Category("TcpClient隐藏属性")]
        [Browsable(false)]
        public Thread Tcpthread
        {
            get => _Tcpthread;
            set => _Tcpthread = value;
        }
        /// <summary>
        /// TcpClient隐藏属性
        /// </summary>
        [Browsable(false)]
        [Category("TcpClient隐藏属性")]
        [Description("是否启动Tcp连接线程")]
        public bool IsStartTcpthreading
        {
            get => _IsStartTcpthreading;
            set => _IsStartTcpthreading = value;
        }
        /// <summary>
        /// 连接是否关闭（用来断开重连）
        /// </summary>
        [Description("连接是否关闭（用来断开重连）")]
        [Category("TcpClient属性")]
        public bool IsClosed
        {
            get => _isClosed;
            set => _isClosed = value;
        }
        /// <summary>
        /// 设置断开重连时间间隔单位（毫秒）（默认3000毫秒）
        /// </summary>
        [Category("TcpClient属性")]
        [Description("设置断开重连时间间隔单位（毫秒）（默认3000毫秒）")]
        public int ReConnectionTime
        {
            get => _ReConnectionTime;
            set => _ReConnectionTime = value;
        }
        /// <summary>
        /// 接收Socket数据包 缓存字符串
        /// </summary>
        [Description("接收Socket数据包 缓存字符串")]
        [Category("TcpClient隐藏属性")]
        [Browsable(false)]
        public string Receivestr
        {
            get => _Receivestr;
            set => _Receivestr = value;
        }
        /// <summary>
        /// 重连次数
        /// </summary>
        [Description("重连次数")]
        [Category("TcpClient隐藏属性")]
        [Browsable(false)]
        public int ReConectedCount
        {
            get => _ReConectedCount;
            set => _ReConectedCount = value;
        }

        /// <summary>
        /// 秒级 TCP 保活是否设置成功（false 表示退化为系统默认的 2 小时保活，
        /// 拔网线将无法及时发现，需要排查系统/驱动支持情况）
        /// </summary>
        [Browsable(false)]
        public bool IsKeepAliveEnabled { get; private set; }
        /// <summary>
        /// 开始连接
        /// </summary>
        public void StartConnection()
        {
            try
            {
                CreateConnection();
            }
            catch (Exception ex)
            {
                OnTcpClientErrorMsgEnterHead("错误信息：" + ex.Message);
            }
        }
        /// <summary>
        /// 创建连接 延时时间 ms  开始连接的时候不要延时,断线后需要延时
        /// </summary>
        private void CreateConnection(bool delayFlag = false)
        {
            if (IsClosed)
            {
                return;
            }

            int gen = _connectionGeneration;
            if (delayFlag) Thread.Sleep(ReConnectionTime);
            // 等待重连的这几秒里可能已经被用户手动断开，代次已变，不能再建连接
            if (gen != _connectionGeneration) return;

            IsClosed = true;
            Tcpclient = new TcpClient();
            gen = Interlocked.Increment(ref _connectionGeneration);
            Tcpthread = new Thread(() => MinitorConnection(gen));
            IsStartTcpthreading = true;
            Tcpthread.Start();
        }
        /// <summary>
        /// 断开连接
        /// </summary>
        public void StopConnection()
        {
            // 递增代次：让所有还在跑的收发线程立刻失效，
            // 避免「刚断开又自己连回去」「新旧两个线程抢同一个连接」这类竞态
            Interlocked.Increment(ref _connectionGeneration);

            IsStartTcpthreading = false;
            IsClosed = false;
            if (Tcpclient != null)
            {
                Tcpclient.Close();
                Tcpclient = null;//设置为null 则不会激活断线重连  magical 2019-3-9 12:47:16
            }
            // 注意：这里绝对不能调用 Tcpthread.Abort()/Interrupt()。
            // 收发线程此刻通常正阻塞在 socket.Receive 上，Thread.Abort 会一直等到那个
            // 阻塞调用返回才真正生效；而拔掉网线时 Receive 永远不会返回，
            // 于是这个方法就会永久卡住 —— 界面线程一调用就是「未响应」。
            // 上面的 Close() 已经让 Receive 立刻抛异常返回，线程会自行退出循环。
            Tcpthread = null;
            OnTcpClientStateInfoEnterHead("断开连接", SocketState.Disconnect);
        }

        private void MinitorConnection(int generation)
        {
            byte[] array = new byte[1024];
            // 用局部引用：StopConnection 会把字段置 null，若直接读字段可能中途变成 null 而报空引用
            TcpClient client = Tcpclient;
            if (client == null) return;

            try
            {
                // generation 不是当前代次说明已经被主动断开/被新线程取代，立即退出
                while (IsStartTcpthreading && generation == _connectionGeneration)
                {
                    if (!client.Connected)
                    {
                        try
                        {
                            if (ReConectedCount != 0)
                            {
                                OnTcpClientStateInfoEnterHead(string.Format("正在第{0}次重新连接服务器... ...", ReConectedCount), SocketState.Reconnection);
                            }
                            else
                            {
                                OnTcpClientStateInfoEnterHead("正在连接服务器... ...", SocketState.Connecting);
                            }
                            client.Connect(IPAddress.Parse(ServerIp), ServerPort);

                            // 连接成功后立刻开启保活：拔网线这类“静默断链”只能靠它发现
                            IsKeepAliveEnabled = SocketKeepAlive.Apply(client.Client);

                            OnTcpClientStateInfoEnterHead("已连接服务器", SocketState.Connected);
                        }
                        catch
                        {
                            ReConectedCount++;
                            IsClosed = false;
                            IsStartTcpthreading = false;
                           continue;
                        }
                    }
                  
                    int num = client.Client.Receive(array);
                    if (num == 0)
                    {
                        OnTcpClientStateInfoEnterHead("与服务器断开连接... ...", SocketState.Disconnect);
                        IsClosed = false;
                        ReConectedCount = 1;
                        IsStartTcpthreading = false;
                    }
                    else 
                    {
                        Receivestr = Encoding.Default.GetString(array, 0, num);
                        if (Receivestr.Trim() == "") continue;
                        byte[] array2 = new byte[num];
                        Array.Copy(array, 0, array2, 0, num);
                        OnTcpClientReceviceByte(array2);
                    }
                }
                // 循环结束只可能是连接失败（IsStartTcpthreading 被置 false）；
                // 主动断开时代次已变、字段也被置 null，不重连
                if (Tcpclient != null && generation == _connectionGeneration) CreateConnection(true);//断线重连
            }
            catch (Exception ex)
            {
                // 主动断开：StopConnection 已经关掉套接字并递增代次，这里静默退出，不报警也不重连
                if (Tcpclient == null || generation != _connectionGeneration) return;

                OnTcpClientErrorMsgEnterHead("错误信息：" + ex.Message);
                Debug.WriteLine($"{ServerIp}:{ServerPort} 发生异常, 异常信息为: {ex.Message} ");
                IsClosed = false;
                ReConectedCount = 1;
                CreateConnection(true);//断线重连
            }
        }

        /// <summary>
        /// 发送字符串
        /// </summary>
        /// <param name="cmdstr"></param>
        /// <param name="IsSendByHex">使用十六进制</param>
        /// <returns></returns>
        public bool SendCommand(string cmdstr,bool isSendByHex)
        {
            try
            {
                byte[] bytes;
                if (isSendByHex == true)
                {
                    bytes = HexTool.ToBytesFromHexString(cmdstr);
                }
                else
                {
                    bytes = Encoding.Default.GetBytes(cmdstr);
                }

                List<System.Net.Sockets.Socket> tempList = new List<System.Net.Sockets.Socket>();
                TcpClient client = Tcpclient;
                if (client == null || client.Client == null) return false;
                tempList.Add(client.Client);
                //需要先判断发送的socket是否可用,如果对面没有接收,会导致在发送缓存区满了后,一直阻塞在这里 magical 2019-3-23 21:31:55
                //超时压到 300ms：拔网线后对端不可达，等待过久会让调用方（界面线程）看起来像卡死
                System.Net.Sockets.Socket.Select(null, tempList, null, 300);
                if (tempList.Count == 0)
                {
                    OnTcpClientErrorMsgEnterHead("发送超时：连接已不可用");
                    return false;
                }
                foreach (System.Net.Sockets.Socket tempSocket in tempList)
                {
                    tempSocket.Send(bytes);
                }

                return true;
            }
            catch (Exception ex)
            {
                OnTcpClientErrorMsgEnterHead(ex.Message);
                return false;
            }
        }
        /// <summary>
        /// 发送文件
        /// </summary>
        /// <param name="filename"></param>
        public void SendFile(string filename)
        {
            Tcpclient.Client.BeginSendFile(filename, new AsyncCallback(SendFile), Tcpclient);
        }

        private void SendFile(IAsyncResult input)
        {
            try
            {
                TcpClient tcpClient = (TcpClient)input.AsyncState;
                tcpClient.Client.EndSendFile(input);
            }
            catch (SocketException)
            {
            }
        }
        /// <summary>
        /// 发送byte（）
        /// </summary>
        /// <param name="byteMsg"></param>
        public void SendCommand(byte[] byteMsg)
        {
            try
            {
                Tcpclient.Client.Send(byteMsg);
            }
            catch (Exception ex)
            {
                OnTcpClientErrorMsgEnterHead("错误信息：" + ex.Message);
            }
        }

        [Category("TcpClient事件")]
        [Description("接收Byte数据事件")]
        public event ReceviceByteEventHandler OnReceviceByte
        {
            add
            {
                ReceviceByteEventHandler receviceByteEventHandler = _ReceviceByteEventHandler;
                ReceviceByteEventHandler temp;
                do
                {
                    temp = receviceByteEventHandler;
                    ReceviceByteEventHandler value2 = (ReceviceByteEventHandler)Delegate.Combine(temp, value);
                    receviceByteEventHandler = Interlocked.CompareExchange<ReceviceByteEventHandler>(ref _ReceviceByteEventHandler, value2, temp);
                }
                while (receviceByteEventHandler != temp);
            }
            remove
            {
                ReceviceByteEventHandler receviceByteEventHandler = _ReceviceByteEventHandler;
                ReceviceByteEventHandler temp;
                do
                {
                    temp = receviceByteEventHandler;
                    ReceviceByteEventHandler value2 = (ReceviceByteEventHandler)Delegate.Remove(temp, value);
                    receviceByteEventHandler = Interlocked.CompareExchange<ReceviceByteEventHandler>(ref _ReceviceByteEventHandler, value2, temp);
                }
                while (receviceByteEventHandler != temp);
            }
        }

        protected virtual void OnTcpClientReceviceByte(byte[] date)
        {
            if (_ReceviceByteEventHandler != null)
            {
                _ReceviceByteEventHandler(date);
            }
        }

        [Category("TcpClient事件")]
        [Description("返回错误消息事件")]
        public event ErrorMsgEventHandler OnErrorMsg
        {
            add
            {
                ErrorMsgEventHandler errorMsgEventHandler = _ErrorMsgEventHandler;
                ErrorMsgEventHandler temp;
                do
                {
                    temp = errorMsgEventHandler;
                    ErrorMsgEventHandler value2 = (ErrorMsgEventHandler)Delegate.Combine(temp, value);
                    errorMsgEventHandler = Interlocked.CompareExchange<ErrorMsgEventHandler>(ref _ErrorMsgEventHandler, value2, temp);
                }
                while (errorMsgEventHandler != temp);
            }
            remove
            {
                ErrorMsgEventHandler errorMsgEventHandler = _ErrorMsgEventHandler;
                ErrorMsgEventHandler temp;
                do
                {
                    temp = errorMsgEventHandler;
                    ErrorMsgEventHandler value2 = (ErrorMsgEventHandler)Delegate.Remove(temp, value);
                    errorMsgEventHandler = Interlocked.CompareExchange<ErrorMsgEventHandler>(ref _ErrorMsgEventHandler, value2, temp);
                }
                while (errorMsgEventHandler != temp);
            }
        }

        protected virtual void OnTcpClientErrorMsgEnterHead(string msg)
        {
            if (_ErrorMsgEventHandler != null)
            {
                _ErrorMsgEventHandler(msg);
            }
        }
        /// <summary>
        /// 连接状态改变时返回连接状态事件
        /// </summary>
        [Description("连接状态改变时返回连接状态事件")]
        [Category("TcpClient事件")]
        public event StateInfoEventHandler OnStateInfo
        {
            add
            {
                StateInfoEventHandler stateInfoEventHandler = _StateInfoEventHandler;
                StateInfoEventHandler temp;
                do
                {
                    temp = stateInfoEventHandler;
                    StateInfoEventHandler value2 = (StateInfoEventHandler)Delegate.Combine(temp, value);
                    stateInfoEventHandler = Interlocked.CompareExchange<StateInfoEventHandler>(ref _StateInfoEventHandler, value2, temp);
                }
                while (stateInfoEventHandler != temp);
            }
            remove
            {
                StateInfoEventHandler stateInfoEventHandler = _StateInfoEventHandler;
                StateInfoEventHandler temp;
                do
                {
                    temp = stateInfoEventHandler;
                    StateInfoEventHandler value2 = (StateInfoEventHandler)Delegate.Remove(temp, value);
                    stateInfoEventHandler = Interlocked.CompareExchange<StateInfoEventHandler>(ref _StateInfoEventHandler, value2, temp);
                }
                while (stateInfoEventHandler != temp);
            }
        }

        protected virtual void OnTcpClientStateInfoEnterHead(string msg, SocketState state)
        {
            if (_StateInfoEventHandler != null)
            {
                _StateInfoEventHandler(msg, state);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _Container != null)
            {
                _Container.Dispose();
            }
            base.Dispose(disposing);
        }
        /// <summary>
        /// 创建container对象
        /// </summary>
        private void CreateContainer()
        {
            _Container = new Container();
        }

        private string _ServerIp;
        private int _ServerPort;
        private TcpClient _Tcpclient;
        private Thread _Tcpthread;
        private bool _IsStartTcpthreading;
        private bool _isClosed;
        private int _ReConnectionTime;
        private string _Receivestr;
        private int _ReConectedCount;
        /// <summary>连接代次：每次建立连接/主动断开都会变化，用于让旧的收发线程自动失效</summary>
        private int _connectionGeneration;

        private ReceviceByteEventHandler _ReceviceByteEventHandler;
        private ErrorMsgEventHandler _ErrorMsgEventHandler;
        private StateInfoEventHandler _StateInfoEventHandler;

        private IContainer _Container;

        public delegate void ReceviceByteEventHandler(byte[] date);
        public delegate void ErrorMsgEventHandler(string msg);
        public delegate void StateInfoEventHandler(string msg, SocketState state);
    }
}
