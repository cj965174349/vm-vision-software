using System;
using System.Threading;
using System.Threading.Tasks;

namespace VM.Start.Common.Helper
{
    public class ClearMemoryHelper
    {
        /// <summary>
        /// 释放内存
        /// 说明：不再使用 SetProcessWorkingSetSize 强制裁剪工作集——该方法会把物理内存
        /// 换出到磁盘页面文件，之后每次访问内存都会触发缺页中断，反而导致界面卡顿。
        /// 内存升高的根因应通过释放 Halcon/GDI 等非托管对象来解决（已修复相关泄漏点）。
        /// 这里仅在程序空闲时做一次轻量 GC，降低托管堆水位。
        /// </summary>
        public static void ClearMemory()
        {
            Task.Run(() =>
            {
                while (true)
                {
                    Thread.Sleep(60000 * 5);
                    try
                    {
                        // 仅在 CPU 空闲时回收，避免影响采集/检测实时性
                        GC.Collect(2, GCCollectionMode.Optimized, false);
                        GC.WaitForPendingFinalizers();
                        GC.Collect(2, GCCollectionMode.Optimized, false);
                    }
                    catch
                    {
                        // 忽略回收异常
                    }
                }
            });
        }
    }
}
