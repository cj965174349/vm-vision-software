using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using HalconDotNet;
using VM.Start.Common.Helper;
using VM.Start.Common;
using VM.Start.Dialogs.Views;
using VM.Start.PersistentData;
using VM.Start.Views;
using WPFLocalizeExtension.Engine;
using VM.Start.Common.Provide;
using VM.Start.Dialogs.SplashScreen;
using VM.Start.Services;
using System.Windows.Forms;

namespace VM.Start
{
    /// <summary>
    /// App.xaml 的交互逻辑
    /// </summary>
    public partial class App : System.Windows.Application
    {
        public static SplashScreenWindow splashScreen;

        /// <summary>启动界面是否已关闭（避免重复 Close）</summary>
        private static bool _splashClosed;

        /// <summary>启动看门狗</summary>
        private static System.Threading.Timer _watchdog;
        private static bool _watchdogStarted;

        /// <summary>启动超时（毫秒）。超过该时间仍没完成启动，就记录卡住的阶段并强制关闭启动界面。</summary>
        public static int StartupTimeoutMs = 30000;

        protected override void OnStartup(StartupEventArgs e)
        {
            //【0】把工作目录固定为 exe 所在目录
            // 开机自启动（计划任务 / 手工建的快捷方式 / 服务拉起）时，进程的当前目录可能是
            // C:\Windows\System32 或用户目录，而 FilePaths 全部基于 Directory.GetCurrentDirectory()：
            // 轻则读不到 ConfigFile（配置全丢、配方不显示），重则在 System32 下建目录/写文件失败抛异常，
            // 表现就是"一直停在启动界面"。这里先固定目录，从根上避免。
            try
            {
                string exeDir = System.IO.Path.GetDirectoryName(typeof(App).Assembly.Location);
                if (!string.IsNullOrEmpty(exeDir)
                    && !string.Equals(System.IO.Directory.GetCurrentDirectory(), exeDir, StringComparison.OrdinalIgnoreCase))
                {
                    System.IO.Directory.SetCurrentDirectory(exeDir);
                }
            }
            catch { }

            StartupTrace.Begin();

            try
            {
                StartupTrace.Mark("检查同名进程");
                Process currentProcess = Process.GetCurrentProcess();
                Process[] myProcess = Process.GetProcessesByName(currentProcess.ProcessName);
                // 如果发现有其他同名进程
                if (myProcess.Length > 1)
                {
                    foreach (Process process in myProcess)
                    {
                        // 跳过当前进程
                        if (process.Id != currentProcess.Id)
                        {
                            // 弹出消息框询问用户是否要关闭进程
                            DialogResult result = System.Windows.Forms.MessageBox.Show("是否要关闭同名进程？", "确认关闭", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

                            if (result == DialogResult.Yes)
                            {
                                // 用户确认要关闭进程
                                try
                                {
                                    process.Kill();
                                    process.WaitForExit();
                                    System.Windows.Forms.MessageBox.Show("进程已关闭。", "信息", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                }
                                catch (Exception ex)
                                {
                                    System.Windows.Forms.MessageBox.Show("关闭进程时出错: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                }
                            }
                            else
                            {
                                // 用户取消关闭进程，关闭当前软件
                                System.Windows.Forms.MessageBox.Show("取消关闭进程，当前软件将退出。", "信息", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                CommonMethods.Exit();
                            }
                        }
                    }
                        currentProcess = Process.GetCurrentProcess();
                        myProcess = Process.GetProcessesByName(currentProcess.ProcessName);
                }
                if (myProcess.Length <= 1)
                {
                    //【1】全局异常捕获
                    this.DispatcherUnhandledException += App_DispatcherUnhandledException;
                    System.Windows.Application.Current.DispatcherUnhandledException +=
                        Current_DispatcherUnhandledException;
                    AppDomain.CurrentDomain.UnhandledException +=
                        new UnhandledExceptionEventHandler(CurrentDoShell_UnhandledException);
                    this.Dispatcher.UnhandledException += Dispatcher_UnhandledException;
                    TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
                    //【2】SplashScreen
                    StartupTrace.Mark("显示启动界面");
                    splashScreen = new SplashScreenWindow();
                    splashScreen.Show();
                    // 启动看门狗：万一后面某步卡住（相机SDK/PLC无响应/模态框被遮住），
                    // 30 秒后把卡住的阶段写进日志；UI 线程若空闲则强制关闭启动界面并提示。
                    StartWatchdog();
                    SetSplashStatus("正在加载系统配置 . . .");
                    //【3】加载系统配置文件
                    StartupTrace.Mark("加载系统配置");
                    SystemConfig.Ins.LoadSystemConfig();
                    // 应用系统参数里的 ROI 手柄大小（老配置无该字段时用默认 12）
                    VM.Halcon.Model.ROI.SetHandleHalfSize(SystemConfig.Ins.RoiHandleHalfSize);
                    //【3】初始化语言
                    SetSplashStatus("正在初始化语言 . . .");
                    StartupTrace.Mark("初始化语言");
                    InitializeCulture();
                    //【5】加载插件
                    SetSplashStatus("正在加载插件 . . .");
                    StartupTrace.Mark("加载插件");
                    PluginService.InitPlugin();
                    //【7】软件授权
                    string str = MD5Provider.GetMD5String("000A0653E6BCA4B1");
                    str = DesEncrypt.Encrypt("000A0653E6BCA4B10040");
//#if !DEBUG        
                    SetSplashStatus("正在校验软件授权 . . .");
                    StartupTrace.Mark("校验软件授权");
                    if (!EncryptionView.Ins.ConfirmLicense())
                    {
                        // 授权窗口是模态的，必须先把启动界面压到后面，否则现场会以为"卡在启动界面"
                        SetSplashStatus("等待输入注册码 . . .");
                        StartupTrace.Mark("等待输入注册码");
                        bool? dialogResult = EncryptionView.Ins.ShowDialog();
                        if (EncryptionView.RegisterSuccess != true)
                        {
                            StartupTrace.Mark("未注册，退出程序");
                            CommonMethods.Exit();
                        }
                    }
                    else
//#endif
                    {
                        EncryptionView.Ins.ProbationTime();
                        
                    }
                    //【8】定期清理内存
                    SetSplashStatus("正在清理内存 . . .");
                    StartupTrace.Mark("清理内存");
                    ClearMemoryHelper.ClearMemory();
                    
                    //【19】用户登陆
                    StartupTrace.Mark("创建主界面");
                    base.OnStartup(e);
                    _ = MainView.Ins;
                  //  splashScreen.Close();
                  //  if (CommonMethods.UserLogin())
                    {
                        //【10】MainView启动
                        SetSplashStatus("正在打开主界面 . . .");
                        StartupTrace.Mark("显示主界面");
                        Current.Dispatcher.Invoke(() =>
                        {
                            MainView.Ins.Show();
                        });

                        //【20】UI 卡死看门狗：现场再出现「拖拽/操作时未响应」时，
                        //      它会自动把每个线程当前停在哪个阶段写进 00Exe\Log\HangDiag_*.log，
                        //      不用再依赖现场复现。正常运行时它什么都不写。
                        VM.Halcon.Diagnostics.HangWatchdog.Start();
                        StartHangWatchdogHeartbeat();
                    }
                }
            }
            catch (Exception ex)
            {
                // 启动失败时把完整异常链（含 InnerException）落盘。
                // Logger.GetExceptionMsg 只记录外层的 TypeInitializationException，
                // 真正的原因都在里层，不写全就永远查不出根因。
                try
                {
                    string dumpPath = System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(typeof(App).Assembly.Location),
                        "startup_error.txt");
                    System.Text.StringBuilder detail = new System.Text.StringBuilder();
                    detail.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                    detail.AppendLine("卡住阶段：" + StartupTrace.Stage);
                    detail.AppendLine("===== 完整异常链（ToString）=====");
                    detail.AppendLine(ex.ToString());
                    detail.AppendLine();
                    detail.AppendLine("===== 逐层展开 =====");
                    Exception inner = ex.InnerException;
                    int depth = 1;
                    while (inner != null && depth <= 10)
                    {
                        detail.AppendLine($"[第{depth}层] {inner.GetType().FullName}");
                        detail.AppendLine("  消息：" + inner.Message);
                        detail.AppendLine("  源：" + inner.Source);
                        detail.AppendLine("  堆栈：" + inner.StackTrace);
                        detail.AppendLine();
                        inner = inner.InnerException;
                        depth++;
                    }
                    System.IO.File.WriteAllText(dumpPath, detail.ToString(), System.Text.Encoding.UTF8);
                }
                catch
                {
                    // 写诊断文件本身失败时不能影响原有异常处理流程
                }
                Logger.GetExceptionMsg(ex);
                // 启动阶段出异常必须把启动界面关掉，否则会永久停在"程序加载中"
                StartupTrace.MarkError("启动失败", ex);
                CloseSplash();
                StartupTrace.Completed = true;
            }
        }

        /// <summary>
        /// 关闭启动界面（幂等，可跨线程调用）
        /// </summary>
        public static void CloseSplash()
        {
            var w = splashScreen;
            if (w == null || _splashClosed) return;
            _splashClosed = true;
            try
            {
                if (!w.Dispatcher.CheckAccess())
                {
                    w.Dispatcher.BeginInvoke(new Action(() => { try { w.Close(); } catch { } }));
                    return;
                }
                w.Close();
            }
            catch { }
        }

        /// <summary>
        /// 更新启动界面上的阶段文字（让现场能看出卡在哪一步）
        /// </summary>
        public static void SetSplashStatus(string text)
        {
            try
            {
                if (splashScreen != null) splashScreen.SetStatus(text);
            }
            catch { }
        }

        /// <summary>
        /// 启动看门狗：超时未完成启动 → 把当前阶段写入日志；UI 线程空闲时强制关闭启动界面并提示
        /// </summary>
        private static void StartWatchdog()
        {
            if (_watchdogStarted) return;
            _watchdogStarted = true;
            try
            {
                int timeout = StartupTimeoutMs > 0 ? StartupTimeoutMs : 30000;
                _watchdog = new System.Threading.Timer(_ =>
                {
                    if (StartupTrace.Completed) return;
                    string stage = StartupTrace.Stage;
                    // 这一行不依赖 UI 线程，即使界面卡死也一定会写进日志
                    StartupTrace.Mark("【看门狗】启动超过 " + (timeout / 1000) + " 秒仍未完成，当前停在阶段：" + stage);
                    try
                    {
                        var app = System.Windows.Application.Current;
                        if (app == null) return;
                        // UI 线程若还活着，就把启动界面关掉并给出可见提示，绝不让现场只看到一张静止图
                        app.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (StartupTrace.Completed) return;
                            CloseSplash();
                            try
                            {
                                System.Windows.MessageBox.Show(
                                    "软件启动未完成，停留在「" + stage + "」阶段。\n\n" +
                                    "启动诊断日志：\n" + StartupTrace.FilePath + "\n\n" +
                                    "请把该日志发给开发人员。若要继续使用，可先结束本程序后重新打开。",
                                    "启动超时",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Warning);
                            }
                            catch { }
                        }));
                    }
                    catch { }
                }, null, timeout, System.Threading.Timeout.Infinite);
            }
            catch { }
        }

        /// <summary>
        /// 卡死看门狗的心跳。
        ///
        /// 用 Input 优先级：只要 UI 线程还能处理输入消息，就一定会先跑到这里，
        /// 所以「心跳停了」就等于「用户点什么都没反应」，判据和现场感受一致。
        /// 心跳停了 4s 以上时，看门狗会把各线程所处阶段写进 00Exe\Log\HangDiag_*.log。
        /// </summary>
        private void StartHangWatchdogHeartbeat()
        {
            try
            {
                var timer = new System.Windows.Threading.DispatcherTimer(
                    System.Windows.Threading.DispatcherPriority.Input);
                timer.Interval = TimeSpan.FromMilliseconds(400);
                timer.Tick += (s, e) => VM.Halcon.Diagnostics.HangWatchdog.Beat();
                timer.Start();
            }
            catch (Exception)
            {
                // 心跳装不上不影响软件本身，只是没有卡死日志
            }
        }

        /// <summary>
        /// 初始化语言
        /// </summary>
        private void InitializeCulture()
        {
            // 切换语言
            CultureInfo cultureInfo = new CultureInfo(SystemConfig.Ins.CurrentCultureName);
            LocalizeDictionary.Instance.Culture = cultureInfo;
        }

        /// <summary>
        /// 显示未捕获的App异常
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void App_DispatcherUnhandledException(
            object sender,
            System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e
        )
        {
            try
            {
                if (e != null && e.Exception != null)
                {
                    Logger.GetExceptionMsg(e.Exception);
                    // 启动未完成就出了未捕获异常：先关启动界面，否则界面会永久停在"程序加载中"
                    if (!StartupTrace.Completed)
                    {
                        StartupTrace.MarkError("启动期未捕获异常（已强制关闭启动界面）", e.Exception);
                        CloseSplash();
                    }
                }
                e.Handled = true;
            }
            catch { }
        }

        /// <summary>
        /// 显示未捕获的Current异常
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void Current_DispatcherUnhandledException(
            object sender,
            System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e
        )
        {
            try
            {
                if (e != null && e.Exception != null)
                {
                    Logger.GetExceptionMsg(e.Exception);
                    if (!StartupTrace.Completed)
                    {
                        StartupTrace.MarkError("启动期未捕获异常（已强制关闭启动界面）", e.Exception);
                        CloseSplash();
                    }
                }
                e.Handled = true;
            }
            catch { }
        }

        /// <summary>
        /// 显示未捕获的CurrentDoShell异常
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void CurrentDoShell_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                //记录dump文件
                MiniDump.TryDump($"dumps\\VM_{DateTime.Now.ToString("HH-mm-ss-ms")}.dmp");
                Exception ex = null;
                if (e != null)
                    ex = e.ExceptionObject as Exception;
                if (ex != null)
                {
                    Logger.GetExceptionMsg(ex);
                    if (!StartupTrace.Completed) StartupTrace.MarkError("启动期未捕获异常（AppDomain）", ex);
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 显示未捕获的异常
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void Dispatcher_UnhandledException(
            object sender,
            System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e
        )
        {
            try
            {
                Exception ex = null;
                if (e != null)
                    ex = e.Exception;

                if (ex != null)
                {
                    Logger.GetExceptionMsg(ex);
                    if (!StartupTrace.Completed)
                    {
                        StartupTrace.MarkError("启动期未捕获异常（已强制关闭启动界面）", ex);
                        CloseSplash();
                    }
                }
                e.Handled = true;
            }
            catch { }
        }

        /// <summary>
        /// Task线程内未捕获异常处理事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void TaskScheduler_UnobservedTaskException(
            object sender,
            UnobservedTaskExceptionEventArgs e
        )
        {
            try
            {
                if (e != null && e.Exception != null)
                {
                    // ShowDialog = false：只写日志，不弹提示。
                    // 未观察的 Task 异常本身就是"抛了没人接"的后台小错误，
                    // 弹窗时机取决于 GC、与操作员当前动作没有因果，只会吓人。
                    // Logger.GetExceptionMsg 已递归展开 InnerExceptions，
                    // 真实异常的类型 / 消息 / 堆栈会完整落在 Error 日志里。
                    Logger.GetExceptionMsg(e.Exception, "", false);
                }
            }
            catch { }
            finally
            {
                // 必须标记为「已观察」。不标记的话，这个异常会继续升级到
                // AppDomain.UnhandledException，最终弹「程序异常！请截图保存并反馈」——
                // 现场看到的就是一个后台任务的小错误（某次采图/某次通讯失败）
                // 把整个界面弹成软件崩溃，而且弹窗时机与触发操作没有稳定因果
                // （要等 GC 回收那个 Task 才由终结器线程抛出）。
                // 真实错误已经完整写进日志，界面不必再打断操作员。
                e?.SetObserved();
            }
        }
    }

    /// <summary>
    /// 启动阶段跟踪。
    /// 现场"卡在启动界面"时，直接看 00Exe\Log\startup_trace_yyyyMMdd.log 的最后一行就知道停在哪一步。
    /// 日志按行即时写入（不依赖 NLog 配置、不依赖 UI 线程），写日志本身出错也不影响启动。
    /// </summary>
    internal static class StartupTrace
    {
        private static readonly object _lock = new object();
        private static string _path;
        private static DateTime _begin = DateTime.Now;

        /// <summary>启动是否已经走完（主界面初始化结束）</summary>
        public static volatile bool Completed;

        /// <summary>当前阶段（给看门狗用）</summary>
        public static volatile string Stage = "未开始";

        /// <summary>日志文件路径</summary>
        public static string FilePath
        {
            get
            {
                try
                {
                    EnsurePath();
                }
                catch { }
                return _path ?? "";
            }
        }

        private static void EnsurePath()
        {
            if (!string.IsNullOrEmpty(_path)) return;
            string exeDir = System.IO.Path.GetDirectoryName(typeof(App).Assembly.Location);
            if (string.IsNullOrEmpty(exeDir)) exeDir = System.IO.Directory.GetCurrentDirectory();
            string logDir = System.IO.Path.Combine(exeDir, "Log");
            if (!System.IO.Directory.Exists(logDir)) System.IO.Directory.CreateDirectory(logDir);
            _path = System.IO.Path.Combine(logDir, "startup_trace_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
        }

        /// <summary>启动开始：重置状态并写分隔行</summary>
        public static void Begin()
        {
            _begin = DateTime.Now;
            Completed = false;
            Stage = "未开始";
            try
            {
                EnsurePath();
                lock (_lock)
                {
                    System.IO.File.AppendAllText(_path,
                        Environment.NewLine +
                        "================ " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                        " 程序启动（" + System.Environment.UserName + " / PID " +
                        System.Diagnostics.Process.GetCurrentProcess().Id + "） ================" +
                        Environment.NewLine,
                        System.Text.Encoding.UTF8);
                }
            }
            catch { }
        }

        /// <summary>记录一个启动阶段</summary>
        public static void Mark(string stage)
        {
            if (string.IsNullOrEmpty(stage)) return;
            Stage = stage;
            try
            {
                EnsurePath();
                lock (_lock)
                {
                    System.IO.File.AppendAllText(_path,
                        DateTime.Now.ToString("HH:mm:ss.fff") + "  +" +
                        (long)(DateTime.Now - _begin).TotalMilliseconds + "ms  " + stage + Environment.NewLine,
                        System.Text.Encoding.UTF8);
                }
            }
            catch { }
            try { Logger.AddLog("[启动] " + stage); } catch { }
        }

        /// <summary>记录异常：阶段 + 完整异常链</summary>
        public static void MarkError(string what, Exception ex)
        {
            try
            {
                EnsurePath();
                string msg = "【异常】" + what + (ex == null ? "" :
                    " : " + ex.GetType().FullName + " -> " + ex.Message);
                lock (_lock)
                {
                    System.IO.File.AppendAllText(_path,
                        DateTime.Now.ToString("HH:mm:ss.fff") + "  +" +
                        (long)(DateTime.Now - _begin).TotalMilliseconds + "ms  " + msg + Environment.NewLine +
                        (ex == null ? "" : ex.ToString() + Environment.NewLine),
                        System.Text.Encoding.UTF8);
                }
            }
            catch { }
            try { Logger.GetExceptionMsg(ex); } catch { }
        }
    }
}
