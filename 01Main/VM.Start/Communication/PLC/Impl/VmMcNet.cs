using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Threading;
using Apps.Communication;
using Apps.Communication.Core;
using Apps.Communication.Profinet.Melsec;
using Communination.PLC;
using DMSkin.Socket;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Communacation;

namespace VM.Start.Communication.PLC.Impl
{
    /// <summary>
    /// 三菱 MC 协议（MelsecMcNet）
    /// </summary>
    [Serializable]
    public class VmMcNet : CommunaBase
    {
        [NonSerialized] private MelsecMcNet _client = null;

        /// <summary>读写互斥：流程读、写与看门狗探测可能并发</summary>
        [NonSerialized] private object _lock;

        /// <summary>已挂保活的 socket，换连接后重新挂</summary>
        [NonSerialized] private System.Net.Sockets.Socket _watchedSocket;

        /// <summary>失败日志限流</summary>
        [NonSerialized] private DateTime _lastFailLogTime = DateTime.MinValue;

        /// <summary>
        /// 锁对象惰性创建（[NonSerialized] 字段反序列化后为 null）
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

        /// <summary>
        /// 构造函数
        /// </summary>
        public VmMcNet(PLCType type, ECommunacation communa) : base(type)
        {
            eCom = communa; //端口数据
            _ip = eCom.RemoteIP;
            _port = eCom.RemotePort;
        }

        public VmMcNet(string ip, int port) : base(PLCType.MelsecMcNet)
        {
            _ip = ip;
            _port = port;
        }

        /// <summary>
        /// 超时收进 0.3~2 秒区间，避免一次调用卡住界面 5 秒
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

                // 丢旧通道，拔过网线的 socket 已失效
                try { _client?.ConnectClose(); } catch { }
                _watchedSocket = null;

                //连接对象
                _client = new MelsecMcNet(Ip, Port);
                _client.ConnectTimeOut = ClampTimeout(SendTimeOut);
                _client.ReceiveTimeOut = ClampTimeout(ReceiveTimeOut);

                OperateResult connect = _client.ConnectServer();

                if (connect.IsSuccess)
                {
                    IsConnected = true;
                    bool keepAlive = ApplyKeepAlive();
                    StartHealthWatch();
                    Logger.AddLog($"[{Key}] {StringResources.Language.ConnectedSuccess} {Ip}:{Port}（TCP保活：{(keepAlive ? "已启用 1s/1s" : "系统默认")}）");
                }
                else
                {
                    IsConnected = false;
                    LogConnectFailed(connect.Message);
                    // 同 VmModbusTcp：首次连接失败也必须启动看门狗，否则
                    // DisConnectAll() 停掉线程后没人再重试，设备永久停在「断开」。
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
        /// 连接失败日志限流：自动重连每 2 秒一次，不限流会刷爆日志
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
            // 先打「手动断开」标记，看门狗才不会自动连回来
            base.DisConnect();
            try { _client?.ConnectClose(); } catch { }
            _client = null;
            _watchedSocket = null;
        }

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
        /// 链路探测（看门狗每秒调用）
        /// </summary>
        protected override bool ProbeLinkAlive()
        {
            if (_client == null) return false;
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

                return !SocketKeepAlive.IsPeerClosed(sock);
            }
            catch
            {
                return false;
            }
        }

        private void OnCommFailed(string msg)
        {
            bool wasConnected = IsConnected;
            IsConnected = false;

            if (!wasConnected && (DateTime.Now - _lastFailLogTime).TotalSeconds < 10) return;
            _lastFailLogTime = DateTime.Now;
            Logger.AddLog($"[{Key}] {msg}", eMsgType.Error);
        }

        /// <summary>
        /// 读取数据
        /// </summary>
        public override void Read(int address, List<VarType> VarLength, out List<object> varResult)
        {
            base.Read(address, VarLength, out varResult);
            if (!IsConnected) return;

            lock (SyncRoot)
            {
                try
                {
                    var client = _client;
                    if (client == null)
                    {
                        OnCommFailed("读取失败：通讯对象已关闭");
                        return;
                    }

                    int length = 0;
                    int start = 0;
                    foreach (var t in VarLength)
                    {
                        switch (t)
                        {
                            case VarType.Bit:
                                length += 1;
                                break;
                            case VarType.Int16:
                                length += 1;
                                break;
                            case VarType.Int32:
                                length += 2;
                                break;
                            case VarType.Int64:
                                length += 4;
                                break;
                            case VarType.Float:
                                length += 2;
                                break;
                            case VarType.Double:
                                length += 4;
                                break;
                            default:
                                break;
                        }
                    }

                    //读取数据
                    var read = client.Read("D" + address, (ushort)length);
                    if (!read.IsSuccess)
                    {
                        OnCommFailed("读取失败：" + read.Message);
                        return;
                    }

                    byte[] bytes = read.Content ?? new byte[0];
                    //清除数据
                    varResult.Clear();

                    if (bytes.Length == 0)
                    {
                        if (length > 0) OnCommFailed("读取失败：返回数据为空");
                        return;
                    }

                    IsConnected = true;

                    //获取数据长度
                    foreach (var t in VarLength)
                    {
                        switch (t)
                        {
                            case VarType.Bit: //bool数值的读取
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
                                int index4 = client.ByteTransform.TransInt16(bytes, start, 1)[0];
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
        /// 写入数据
        /// </summary>
        public override void Write(int address, List<object> writeVar, List<VarType> VarLength)
        {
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
                                writelist.AddRange(client.ByteTransform.TransByte(int.Parse(writeVar[i].ToString())));
                                break;
                            case VarType.Int64:
                                writelist.AddRange(client.ByteTransform.TransByte(long.Parse(writeVar[i].ToString())));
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
                    OperateResult write = client.Write("D" + address, values);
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

        /// <summary>
        /// 批量读取数据
        /// </summary>
        /// <param name="readWrite">通讯对象</param>
        /// <param name="addTextBox">起始地址</param>
        /// <param name="lengthTextBox">长度</param>
        /// <param name="resultTextBox">结果</param>
        public void BulkReadRenderResult(IReadWriteNet readWrite, string addTextBox,
            ushort lengthTextBox, out byte[] Result)
        {
            Result = new byte[] { };
            try
            {
                OperateResult<byte[]> read = readWrite.Read(addTextBox, lengthTextBox);
                if (read.IsSuccess)
                {
                    IsConnected = true;
                    Result = read.Content;
                }
                else
                {
                    OnCommFailed("读取失败：" + read.ToMessageShowString());
                }
            }
            catch (Exception ex)
            {
                OnCommFailed("读取异常：" + ex.Message);
            }
        }
    }
}
