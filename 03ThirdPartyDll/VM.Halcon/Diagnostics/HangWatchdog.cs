using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace VM.Halcon.Diagnostics
{
    /// <summary>
    /// UI 线程卡死看门狗（2026-12-02 第十一轮）。
    ///
    /// 现场问题：主界面拖拽调整窗口/面板大小时，软件“未响应”，且只在现场电脑上出现、
    /// 开发机复现不了。这种情况下靠猜改代码风险很大，所以先让软件自己留下证据：
    ///
    /// 原理：
    ///   1. UI 线程挂一个 400ms 的 DispatcherTimer，每次滴答刷新心跳时间戳；
    ///   2. 后台线程每 500ms 检查一次心跳，超过 4s 没动就判定“UI 线程被卡住”；
    ///   3. 卡住时把**每个线程当前停在哪个阶段**（见 Phase）连同线程状态一起写进
    ///      00Exe\Log\HangDiag_yyyyMMdd.log，20s 内只写一次，避免刷爆磁盘。
    ///
    /// 有了这份日志，「卡在哪一把锁、是 UI 线程还是流程线程、卡了多久」一目了然，
    /// 不必再依赖现场复现。
    /// </summary>
    public static class HangWatchdog
    {
        /// <summary>UI 心跳超过这个时长没刷新就判定卡死（要明显大于正常布局尖峰）</summary>
        private const int StallThresholdMs = 4000;

        /// <summary>两次落盘的最小间隔，防止持续卡死时把日志写爆</summary>
        private const int DumpCooldownMs = 20000;

        private sealed class Slot
        {
            public readonly string[] Names = new string[16];
            public int Depth;
            public long EnterMs;
        }

        [ThreadStatic]
        private static Slot _slot;

        private static readonly ConcurrentDictionary<int, Slot> _slots =
            new ConcurrentDictionary<int, Slot>();

        private static readonly Stopwatch _clock = Stopwatch.StartNew();
        private static readonly object _fileLock = new object();

        private static long _lastBeatMs;
        private static long _lastDumpMs = -DumpCooldownMs;
        private static long _startMs;
        private static int _beatCount;
        private static int _uiThreadId;
        private static int _started;
        private static string _logDir;

        /// <summary>
        /// 启动看门狗。**必须在 UI 线程调用一次**（在 App 启动、主窗口显示之后）。
        /// 重复调用无副作用。
        ///
        /// 注意：本类刻意不引用 WPF（VM.Halcon 是 WinForms 库），所以心跳要由宿主
        /// 定时调用 <see cref="Beat"/>。VM.Start 里已经挂了一个 400ms 的 DispatcherTimer。
        /// 如果宿主一直没调 Beat，这里会判定「没有心跳源」并自动停摆，不会误报卡死。
        /// </summary>
        public static void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) == 1) return;

            _uiThreadId = Thread.CurrentThread.ManagedThreadId;
            _logDir = ResolveLogDir();
            _startMs = _clock.ElapsedMilliseconds;

            var worker = new Thread(Worker)
            {
                IsBackground = true,
                Name = "HangWatchdog"
            };
            worker.Start();
        }

        /// <summary>UI 线程心跳（由宿主的定时器调用）</summary>
        public static void Beat()
        {
            Interlocked.Exchange(ref _lastBeatMs, _clock.ElapsedMilliseconds);
            Interlocked.Exchange(ref _beatCount, 1);
        }

        /// <summary>
        /// 标记“当前线程正在做某事”。卡死时日志里会显示出每个线程停在哪一层，
        /// 用 <c>using (HangWatchdog.Phase("Halcon.Repaint")) { ... }</c> 包住可疑调用即可。
        /// 开销极小（只写线程本地数组），可以放在每帧都会走的路径上。
        /// </summary>
        public static PhaseScope Phase(string name)
        {
            return new PhaseScope(name);
        }

        /// <summary>阶段作用域（struct，不产生堆分配）</summary>
        public struct PhaseScope : IDisposable
        {
            private bool _entered;

            internal PhaseScope(string name)
            {
                _entered = EnterPhase(name);
            }

            public void Dispose()
            {
                if (!_entered) return;
                _entered = false;
                ExitPhase();
            }
        }

        private static bool EnterPhase(string name)
        {
            if (name == null) return false;
            try
            {
                Slot slot = _slot;
                if (slot == null)
                {
                    slot = new Slot();
                    _slot = slot;
                    _slots[Thread.CurrentThread.ManagedThreadId] = slot;
                }
                if (slot.Depth >= slot.Names.Length) return false;
                slot.Names[slot.Depth] = name;
                slot.Depth++;
                if (slot.Depth == 1) slot.EnterMs = _clock.ElapsedMilliseconds;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void ExitPhase()
        {
            try
            {
                Slot slot = _slot;
                if (slot == null || slot.Depth <= 0) return;
                slot.Depth--;
                slot.Names[slot.Depth] = null;
            }
            catch
            {
            }
        }

        private static string ResolveLogDir()
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Log");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
            catch
            {
                return null;
            }
        }

        private static void Worker()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(500);

                    // 宿主没挂心跳（例如单元测试、别的宿主程序）：不判断，避免误报
                    if (Interlocked.CompareExchange(ref _beatCount, 0, 0) == 0)
                    {
                        if (_clock.ElapsedMilliseconds - _startMs > 15000)
                        {
                            Interlocked.Exchange(ref _started, 0);   // 标记未启用，保持沉默
                            return;
                        }
                        continue;
                    }

                    long now = _clock.ElapsedMilliseconds;
                    long beat = Interlocked.Read(ref _lastBeatMs);
                    long stall = now - beat;

                    if (stall < StallThresholdMs) continue;
                    if (now - _lastDumpMs < DumpCooldownMs) continue;

                    _lastDumpMs = now;
                    Dump(stall);
                }
                catch
                {
                    // 看门狗自身绝不能把进程带崩
                }
            }
        }

        private static void Dump(long stallMs)
        {
            if (string.IsNullOrEmpty(_logDir)) return;

            var sb = new StringBuilder();
            try
            {
                sb.AppendLine("================================================================");
                sb.AppendLine(string.Format(
                    "UI 线程已 {0:F1}s 未响应    时间 {1:yyyy-MM-dd HH:mm:ss.fff}",
                    stallMs / 1000.0, DateTime.Now));

                try
                {
                    Process p = Process.GetCurrentProcess();
                    sb.AppendLine(string.Format(
                        "进程 {0}  PID={1}  工作集={2}MB  线程={3}  托管堆={4}MB",
                        p.ProcessName, p.Id,
                        p.WorkingSet64 / 1048576,
                        p.Threads.Count,
                        GC.GetTotalMemory(false) / 1048576));
                }
                catch
                {
                }

                sb.AppendLine("----------------------------------------------------------------");
                sb.AppendLine("线程所处阶段（栈底 > 栈顶；最后一项就是它卡住的那次调用）：");

                bool any = false;
                long now = _clock.ElapsedMilliseconds;
                foreach (var kv in _slots)
                {
                    Slot slot = kv.Value;
                    if (slot == null) continue;

                    int depth = slot.Depth;
                    if (depth <= 0) continue;

                    var names = new string[depth];
                    for (int i = 0; i < depth && i < slot.Names.Length; i++) names[i] = slot.Names[i];

                    any = true;
                    sb.AppendLine(string.Format(
                        "  [{0}{1}] {2}    （最深一层已停留 {3}ms）",
                        kv.Key,
                        kv.Key == _uiThreadId ? " UI" : "",
                        string.Join(" > ", names),
                        now - slot.EnterMs));
                }
                if (!any)
                {
                    sb.AppendLine("  （无）UI 线程卡在未登记阶段：可能是 WPF 布局/绘制内部，");
                    sb.AppendLine("        或 HALCON 窗口内部等待（此时代码里没有可登记的调用栈）。");
                }

                sb.AppendLine("----------------------------------------------------------------");
                sb.AppendLine("系统线程状态：");
                AppendProcessThreads(sb);

                sb.AppendLine("----------------------------------------------------------------");
                sb.AppendLine("排查提示：");
                sb.AppendLine("  · UI 线程停在 Halcon.* ，流程线程也停在 Halcon.* → 视图锁/HALCON 窗口互等；");
                sb.AppendLine("  · UI 线程停在 DockLayout/WPF 布局 → AvalonDock 布局重入；");
                sb.AppendLine("  · UI 线程（无）且 CPU 占用高 → 布局或绘制死循环；CPU 为 0 → 等锁/等消息。");
                sb.AppendLine();
            }
            catch (Exception ex)
            {
                sb.AppendLine("dump 组装失败: " + ex.Message);
            }

            try
            {
                string file = Path.Combine(_logDir,
                    "HangDiag_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                lock (_fileLock)
                {
                    File.AppendAllText(file, sb.ToString(), Encoding.UTF8);
                }
            }
            catch
            {
            }
        }

        private static void AppendProcessThreads(StringBuilder sb)
        {
            try
            {
                Process p = Process.GetCurrentProcess();
                foreach (ProcessThread t in p.Threads)
                {
                    try
                    {
                        sb.AppendLine(string.Format(
                            "  tid={0,-6} 状态={1,-12} 等待原因={2}  CPU={3}ms",
                            t.Id, t.ThreadState, t.WaitReason, t.TotalProcessorTime.TotalMilliseconds));
                    }
                    catch
                    {
                        // 个别线程读不到状态，忽略
                    }
                }
            }
            catch
            {
            }
        }
    }
}
