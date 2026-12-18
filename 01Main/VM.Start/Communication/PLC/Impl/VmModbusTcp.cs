using System;
using System.Buffers;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Threading;
using Apps.Communication;
using Apps.Communication.Core;
using Apps.Communication.ModBus;
using Communination.PLC;
using DMSkin.Socket;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Communacation;
using DataFormat = Communination.PLC.DataFormat;

namespace VM.Start.Communication.PLC.Impl
{
    /// <summary>
    /// ModbusTcp
    /// </summary>
    [Serializable]
    public class VmModbusTcp : CommunaBase
    {
        [NonSerialized] private ModbusTcpNet _client = null;

        /// <summary>读写互斥：流程里读、写、看门狗探测可能并发，共用一个锁避免抢同一个 socket</summary>
        [NonSerialized] private object _lock;

        /// <summary>
        /// 锁对象惰性创建：对象会被序列化保存到方案里，[NonSerialized] 字段反序列化后是 null，
        /// 不能直接 lock(_lock)。
        /// </summary>
        private object SyncRoot
        {
            get
            {
                var sync = _lock;
                if (sync != null) return sync;
                var created = new object();
                return Interlocked.CompareExchange(ref _lock, created, null) ?? created;
            }
        }

        /// <summary>已经挂过保活的 socket（换连接后要重新挂）</summary>
        [NonSerialized] private System.Net.Sockets.Socket _watchedSocket;

        /// <summary>失败日志限流，避免掉线时每秒刷屏</summary>
        [NonSerialized] private DateTime _lastFailLogTime = DateTime.MinValue;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="type"></param>
        public VmModbusTcp(PLCType type, ECommunacation communa) : base(type)
        {
            eCom = communa; //端口数据

            _ip = eCom.RemoteIP;
            _port = eCom.RemotePort;
        }

        public VmModbusTcp(string ip, int port) : base(PLCType.ModbusTCP)
        {
            _ip = ip;
            _port = port;
        }

        /// <summary>
        /// 把界面上的超时收进合理区间。
        /// 库默认连接/接收超时都是 5 秒，掉线或 IP 不通时一次调用就能把界面卡住，
        /// 这里限制在 0.3~2 秒，既不影响正常读写，也不会出现「未响应」。
        /// </summary>
        private static int ClampTimeout(int ms)
        {
            if (ms <= 0) return 1000;
            if (ms < 300) return 300;
            if (ms > 2000) return 2000;
            return ms;
        }

        /// <summary>
        /// 连接
        /// </summary>
        public override void Connect()
        {
            try
            {
                // 标记期望连接：本次失败也没关系，设备恢复后看门狗会自动重连
                MarkConnectRequested();

                //如果连接
                if (IsConnected)
                {
                    StartHealthWatch();
                    return;
                }

                // 重建之前先关掉旧通道：拔过网线的 socket 已经废了，不能复用
                try { _client?.ConnectClose(); } catch { }
                _watchedSocket = null;

                //连接对象
                _client = new ModbusTcpNet(_ip, _port, (byte)SlaveAddress);

                // 必须显式设超时，否则一次调用会阻塞 5 秒（界面「未响应」的主因）
                _client.ConnectTimeOut = ClampTimeout(SendTimeOut);
                _client.ReceiveTimeOut = ClampTimeout(ReceiveTimeOut);

                //设置ABCD
                switch (format)
                {
                    case DataFormat.ABCD:
                        _client.DataFormat = Apps.Communication.Core.DataFormat.ABCD;
                        break;
                    case DataFormat.BADC:
                        _client.DataFormat = Apps.Communication.Core.DataFormat.BADC;
                        break;
                    case DataFormat.CDAB:
                        _client.DataFormat = Apps.Communication.Core.DataFormat.CDAB;
                        break;
                    case DataFormat.DCBA:
                        _client.DataFormat = Apps.Communication.Core.DataFormat.DCBA;
                        break;
                    default:
                        break;
                }

                OperateResult connect = _client.ConnectServer();

                if (connect.IsSuccess)
                {
                    IsConnected = true;
                    // 立刻挂秒级保活，并启动 1 秒链路探测
                    bool keepAlive = ApplyKeepAlive();
                    StartHealthWatch();
                    Logger.AddLog($"[{Key}] {StringResources.Language.ConnectedSuccess} {_ip}:{_port}（TCP保活：{(keepAlive ? "已启用 1s/1s" : "系统默认")}）");
                }
                else
                {
                    IsConnected = false;
                    LogConnectFailed(connect.Message);
                    // 关键：首次连接就失败时也必须把看门狗跑起来。
                    // 切换配方/加载方案会先 DisConnectAll()（内部 StopHealthWatch），
                    // 再在后台逐个 Connect。若这一台正好在此刻没就绪（PLC 端旧连接
                    // 还没释放、刚上电、网线未插），MarkConnectRequested 已把
                    // _wantConnected 置 true，但没有线程去读它 —— 该设备就永久停在
                    // 「断开」，只能手动点一次开关才能恢复。这里补上启动。
                    StartHealthWatch();
                }
            }
            catch (Exception ex)
            {
                IsConnected = false;
                LogConnectFailed(ex.Message);
                StartHealthWatch();
            }
        }

        /// <summary>
        /// 连接失败日志限流：自动重连每 2 秒一次，不限流会刷爆日志。
        /// </summary>
        private void LogConnectFailed(string msg)
        {
            if ((DateTime.Now - _lastFailLogTime).TotalSeconds < 10) return;
            _lastFailLogTime = DateTime.Now;
            Logger.AddLog($"[{Key}] {StringResources.Language.ConnectedFailed}{msg}", eMsgType.Error);
        }

        /// <summary>
        /// 断开连接
        /// </summary>
        public override void DisConnect()
        {
            // 先让基类打上「手动断开」标记，看门狗才不会自动连回来
            base.DisConnect();
            try { _client?.ConnectClose(); } catch { }
            _client = null;
            _watchedSocket = null;
        }

        /// <summary>
        /// 给底层套接字挂保活。返回是否设置成功。
        /// </summary>
        private bool ApplyKeepAlive()
        {
            try
            {
                var client = _client;
                if (client == null) return false;
                var res = client.GetAvailableSocket();
                if (res == null || !res.IsSuccess || res.Content == null) return false;
                _watchedSocket = res.Content;
                return SocketKeepAlive.Apply(_watchedSocket);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 链路探测（看门狗每秒调用）：拔网线属静默断链，只能靠网络可用性 + 套接字状态判断。
        /// </summary>
        protected override bool ProbeLinkAlive()
        {
            if (_client == null) return false;

            // 网卡整体断链（单网卡机器拔线就是这个），立即判定
            if (!NetworkInterface.GetIsNetworkAvailable()) return false;

            try
            {
                var res = _client.GetAvailableSocket();
                if (res == null || !res.IsSuccess || res.Content == null) return false;

                var sock = res.Content;
                if (!ReferenceEquals(_watchedSocket, sock))
                {
                    _watchedSocket = sock;
                    SocketKeepAlive.Apply(sock);
                }

                // 对端已发 FIN（正常关闭）或被内核判定失效
                return !SocketKeepAlive.IsPeerClosed(sock);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 通讯失败统一处理：状态置断开 + 日志限流。
        /// </summary>
        private void OnCommFailed(string msg)
        {
            bool wasConnected = IsConnected;
            IsConnected = false;

            if (!wasConnected && (DateTime.Now - _lastFailLogTime).TotalSeconds < 10) return;
            _lastFailLogTime = DateTime.Now;
            Logger.AddLog($"[{Key}] {msg}", eMsgType.Error);
        }

        /// <summary>
        /// 读取数据（默认 3x 保持寄存器区，保持老配方/老调用方行为不变）
        /// </summary>
        public override void Read(int address, List<VarType> VarLength, out List<object> varResult)
        {
            ReadCore(address, VarLength, PlcRegisterArea.HoldingRegister, out varResult);
        }

        /// <summary>
        /// 按指定寄存器区域读取：0x 线圈 / 1x 离散输入走位读取（功能码 01 / 02），
        /// 3x 保持寄存器 / 4x 输入寄存器走字读取（功能码 03 / 04）
        /// </summary>
        public override void Read(int address, List<VarType> VarLength, out List<object> varResult, PlcRegisterArea area)
        {
            ReadCore(address, VarLength, area, out varResult);
        }

        private void ReadCore(int address, List<VarType> VarLength, PlcRegisterArea area, out List<object> varResult)
        {
            varResult = new List<object>();
            if (!IsConnected) return;

            lock (SyncRoot)
            {
                int length = 0;
                int start = 0;

                // Calculate total length based on variable types
                foreach (var t in VarLength)
                {
                    switch (t)
                    {
                        case VarType.Bit:
                        case VarType.Int16:
                            length += 1;
                            break;
                        case VarType.Int32:
                        case VarType.Float:
                            length += 2;
                            break;
                        case VarType.Int64:
                        case VarType.Double:
                            length += 4;
                            break;
                        default:
                            break;
                    }
                }

                try
                {
                    var client = _client;
                    if (client == null)
                    {
                        OnCommFailed("读取失败：通讯对象已关闭");
                        return;
                    }

                    // ---- 位区域：0x 线圈区 / 1x 离散输入区，每个变量占 1 位 ----
                    if (area == PlcRegisterArea.Coil || area == PlcRegisterArea.DiscreteInput)
                    {
                        ushort bitCount = (ushort)VarLength.Count;
                        if (bitCount == 0) return;

                        OperateResult<bool[]> readBits = area == PlcRegisterArea.Coil
                            ? client.ReadCoil(address.ToString(), bitCount)
                            : client.ReadDiscrete(address.ToString(), bitCount);

                        if (!readBits.IsSuccess)
                        {
                            OnCommFailed("读取失败：" + readBits.Message);
                            return;
                        }
                        if (readBits.Content == null || readBits.Content.Length < bitCount)
                        {
                            OnCommFailed("读取失败：返回的位数据不足");
                            return;
                        }

                        IsConnected = true;
                        varResult.Clear();
                        for (int i = 0; i < bitCount; i++)
                        {
                            varResult.Add(readBits.Content[i] ? 1 : 0);
                        }
                        return;
                    }

                    // 4x 输入寄存器：库支持富地址前缀，x=4; 即指定功能码 04
                    string addr = area == PlcRegisterArea.InputRegister
                        ? "x=4;" + address
                        : address.ToString();

                    // 注意：这里必须用 read.IsSuccess 判断，不能拿返回字节数当成功标志。
                    // 原实现读取失败返回空数组，却走了 else 分支把 IsConnected 置 true，
                    // 导致掉线时状态永远显示「已连接」。
                    var read = client.Read(addr, (ushort)length);
                    if (!read.IsSuccess)
                    {
                        OnCommFailed("读取失败：" + read.Message);
                        return;
                    }

                    byte[] bytes = read.Content ?? new byte[0];
                    if (bytes.Length <= 0)
                    {
                        OnCommFailed("读取失败：返回数据为空");
                        return;
                    }

                    IsConnected = true; // 读成功才是真的在线
                    varResult.Clear();

                    foreach (var t in VarLength)
                    {
                        switch (t)
                        {
                            case VarType.Bit:
                                if (start + 2 > bytes.Length) return;
                                int index1 = client.ByteTransform.TransInt16(bytes, start, 1)[0];
                                varResult.Add(index1 > 0 ? 1 : 0);
                                start += 2;
                                break;
                            case VarType.Int16:
                                if (start + 2 > bytes.Length) return;
                                int index2 = client.ByteTransform.TransInt16(bytes, start, 1)[0];
                                varResult.Add(index2);
                                start += 2;
                                break;
                            case VarType.Int32:
                                if (start + 4 > bytes.Length) return;
                                int index3 = client.ByteTransform.TransInt32(bytes, start, 1)[0];
                                varResult.Add(index3);
                                start += 4;
                                break;
                            case VarType.Int64:
                                if (start + 8 > bytes.Length) return;
                                long index4 = client.ByteTransform.TransInt64(bytes, start, 1)[0];
                                varResult.Add(index4);
                                start += 8;
                                break;
                            case VarType.Float:
                                if (start + 4 > bytes.Length) return;
                                var f = client.ByteTransform.TransSingle(bytes, start, 1)[0];
                                varResult.Add(f);
                                start += 4;
                                break;
                            case VarType.Double:
                                if (start + 8 > bytes.Length) return;
                                var f2 = client.ByteTransform.TransDouble(bytes, start, 1)[0];
                                varResult.Add(f2);
                                start += 8;
                                break;
                            default:
                                break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    OnCommFailed("读取异常：" + ex.Message);
                }
            }
        }

        /// <summary>
        /// 写入数据（默认 3x 保持寄存器区，保持老配方/老调用方行为不变）
        /// </summary>
        public override void Write(int address, List<object> writeVar, List<VarType> VarLength)
        {
            WriteCore(address, writeVar, VarLength, PlcRegisterArea.HoldingRegister);
        }

        /// <summary>
        /// 按指定寄存器区域写入：0x 线圈区用位写入（功能码 15），3x 保持寄存器用字写入（功能码 16）；
        /// 1x 离散输入区、4x 输入寄存器区在 Modbus 标准里是只读的，直接判失败，不白发报文。
        /// </summary>
        public override void Write(int address, List<object> writeVar, List<VarType> VarLength, PlcRegisterArea area)
        {
            WriteCore(address, writeVar, VarLength, area);
        }

        private void WriteCore(int address, List<object> writeVar, List<VarType> VarLength, PlcRegisterArea area)
        {
            if (!CommunaBase.IsAreaWritable(area))
            {
                OnCommFailed($"写入失败：{AreaName(area)}是只读区域，不能写入");
                return;
            }

            lock (SyncRoot)
            {
                try
                {
                    var client = _client;
                    if (client == null)
                    {
                        OnCommFailed("写入失败：通讯对象已关闭");
                        return;
                    }

                    // ---- 0x 线圈区：按位写入，功能码 15 ----
                    if (area == PlcRegisterArea.Coil)
                    {
                        bool[] bits = new bool[writeVar.Count];
                        for (int i = 0; i < writeVar.Count; i++)
                        {
                            bits[i] = ToBool(writeVar[i]);
                        }
                        if (bits.Length == 0) return;

                        OperateResult writeCoil = client.Write(address.ToString(), bits);
                        if (writeCoil.IsSuccess)
                        {
                            IsConnected = true;
                        }
                        else
                        {
                            OnCommFailed("写入失败：" + writeCoil.Message);
                        }
                        return;
                    }

                    List<byte> writelist = new List<byte>();
                    for (int i = 0; i < VarLength.Count; i++)
                    {
                        switch (VarLength[i])
                        {
                            case VarType.Bit:
                                writelist.AddRange(
                                    client.ByteTransform.TransByte(
                                        Convert.ToBoolean(writeVar[i]) ? (short)1 : (short)0));
                                break;
                            case VarType.Int16:
                                writelist.AddRange(
                                    client.ByteTransform.TransByte(short.Parse(writeVar[i].ToString())));
                                break;
                            case VarType.Int32:
                                writelist.AddRange(
                                    client.ByteTransform.TransByte(int.Parse(writeVar[i].ToString())));
                                break;
                            case VarType.Int64:
                                writelist.AddRange(
                                    client.ByteTransform.TransByte(long.Parse(writeVar[i].ToString())));
                                break;
                            case VarType.Float:
                                writelist.AddRange(
                                    client.ByteTransform.TransByte(float.Parse(writeVar[i].ToString())));
                                break;
                            default:
                                // No action needed for other types
                                break;
                        }
                    }

                    byte[] values = writelist.ToArray();
                    OperateResult write = client.Write(address.ToString(), values);
                    if (write.IsSuccess)
                    {
                        IsConnected = true;
                    }
                    else
                    {
                        OnCommFailed("写入失败：" + write.Message);
                    }
                }
                catch (Exception ex)
                {
                    OnCommFailed("写入异常：" + ex.Message);
                }
            }
        }

        /// <summary>位变量取布尔值：兼容 bool、0/1 数字、"True"/"1" 字符串</summary>
        private static bool ToBool(object v)
        {
            if (v == null) return false;
            if (v is bool b) return b;
            string s = Convert.ToString(v);
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim();
            if (s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (s == "0" || s.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            double d;
            return double.TryParse(s, out d) && d != 0;
        }

        /// <summary>区域名（日志用）</summary>
        private static string AreaName(PlcRegisterArea area)
        {
            switch (area)
            {
                case PlcRegisterArea.Coil: return "0x 线圈区";
                case PlcRegisterArea.DiscreteInput: return "1x 离散输入区";
                case PlcRegisterArea.InputRegister: return "4x 输入寄存器区";
                default: return "3x 保持寄存器区";
            }
        }

        /// <summary>
        /// 批量读取数据
        /// </summary>
        /// <param name="readWrite">通讯对象</param>
        /// <param name="addTextBox">起始地址</param>
        /// <param name="lengthTextBox">长度</param>
        /// <param name="resultTextBox">结果</param>
        public byte[] BulkReadRenderResult(IReadWriteNet readWrite, string addTextBox,
            ushort lengthTextBox)
        {
            try
            {
                OperateResult<byte[]> read = readWrite.Read(addTextBox, lengthTextBox);
                if (read.IsSuccess)
                {
                    IsConnected = true;
                    return read.Content;
                }
                IsConnected = false;

                Logger.AddLog("Read Failed：" + read.ToMessageShowString(), eMsgType.Error);
                return new byte[] { };
            }
            catch (Exception ex)
            {
                IsConnected = false;
                Logger.AddLog("Read Failed：" + ex.Message, eMsgType.Error);
                return new byte[] { };
            }
        }
    }
}
