using System;
using System.Net.Sockets;

namespace DMSkin.Socket
{
    /// <summary>
    /// TCP 套接字保活与超时设置。
    ///
    /// 现场问题：网线被拔掉（物理链路断开）时，对端不会发 FIN/RST，
    /// 阻塞在 socket.Receive 上的收发线程永远不会返回，连接状态就一直是“已连接”，
    /// 界面怎么刷都不会变。Windows 默认 keepalive 空闲 2 小时才探测，等于没有。
    ///
    /// 这里用 SIO_KEEPALIVE_VALS 把探测周期压到秒级：
    ///   空闲 1 秒 → 开始探测，每 1 秒重发，系统默认重试 5 次，
    ///   链路真断时约 5~6 秒内 Receive 会以异常返回，收发线程即可感知并回写状态。
    ///
    /// 另外设置 SendTimeout，避免对端不可达时 Send 长时间阻塞（曾导致界面“未响应”）。
    /// </summary>
    internal static class SocketKeepAlive
    {
        /// <summary>连接空闲多少毫秒后开始保活探测</summary>
        public const int IdleMilliseconds = 1000;

        /// <summary>探测报文重发间隔（毫秒）</summary>
        public const int IntervalMilliseconds = 1000;

        /// <summary>发送超时（毫秒），超时即抛异常，不会无限阻塞</summary>
        public const int SendTimeoutMilliseconds = 1500;

        /// <summary>
        /// 给已建立连接的套接字应用保活与超时设置。
        /// 必须在 Connect / Accept 成功之后调用，未连接的套接字会抛异常（已忽略）。
        /// </summary>
        /// <returns>秒级保活参数是否设置成功；false 表示退化为系统默认保活</returns>
        public static bool Apply(System.Net.Sockets.Socket socket)
        {
            if (socket == null) return false;

            try { socket.NoDelay = true; } catch { }
            try { socket.SendTimeout = SendTimeoutMilliseconds; } catch { }
            try { socket.ReceiveTimeout = 0; } catch { } // 0 = 无限等待，保持原有阻塞收包模型

            try
            {
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            }
            catch { }

            try
            {
                // SIO_KEEPALIVE_VALS 结构：onoff(4) + keepalivetime(4) + keepaliveinterval(4)
                byte[] inValue = new byte[12];
                BitConverter.GetBytes(1).CopyTo(inValue, 0);
                BitConverter.GetBytes(IdleMilliseconds).CopyTo(inValue, 4);
                BitConverter.GetBytes(IntervalMilliseconds).CopyTo(inValue, 8);

                byte[] outValue = new byte[12];
                socket.IOControl(IOControlCode.KeepAliveValues, inValue, outValue);
                return true;
            }
            catch
            {
                // 个别系统/驱动不支持该 IOControl，退化为系统默认保活（仍比完全不开强）
                return false;
            }
        }

        /// <summary>
        /// 判断套接字是否已经被对端关闭或已失效。
        /// Poll(0, SelectRead) 且 Available == 0 表示收到了 FIN（正常关闭）；
        /// Connected 为 false 或调用抛异常表示句柄已失效。
        /// 注意：拔网线这种“静默断链”只能靠 keepalive 或网络可用性判断，本方法无法单独发现。
        /// </summary>
        public static bool IsPeerClosed(System.Net.Sockets.Socket socket)
        {
            if (socket == null) return true;
            try
            {
                if (!socket.Connected) return true;
                return socket.Poll(0, System.Net.Sockets.SelectMode.SelectRead) && socket.Available == 0;
            }
            catch
            {
                return true;
            }
        }
    }
}
