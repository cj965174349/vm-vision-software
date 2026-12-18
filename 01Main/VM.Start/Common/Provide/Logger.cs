using System;
using System.Collections.Concurrent;
using System.Text;
using System.Windows.Media;
using HandyControl.Controls;
using NLog;
using VM.Start.Common.Enums;
using VM.Start.Dialogs.Views;
using VM.Start.Models;
using VM.Start.Services;

namespace VM.Start.Common.Provide
{
    public class Logger
    {
        #region Prop

        public static ConcurrentQueue<LogModel> LogInfos = new ConcurrentQueue<LogModel>();
        private static NLog.Logger InfoLogger = LogManager.GetLogger("infofile");
        private static NLog.Logger ErrorLogger = LogManager.GetLogger("errorfile");

        #endregion

        #region Method

        /// <summary>
        /// 添加日志
        /// </summary>
        /// <param name="message"></param>
        /// <param name="msgType"></param>
        public static void AddLog2(string message, eMsgType msgType = eMsgType.Info, string AlmNote = "", bool isDispGrowl = false)
        {
            InfoLogger.Info(message);
            if (isDispGrowl)
            {
                Growl.Info(message);
            }

            AddDisplayLog(message, msgType);
        }

        public static void AddLog(
            string message,
            eMsgType msgType = eMsgType.Info,
            string AlmNote = "",
            bool isDispGrowl = false
        )
        {
            if (string.IsNullOrEmpty(message))
                return;

            switch (msgType)
            {
                case eMsgType.Success:
                    InfoLogger.Info(message);
                    if (isDispGrowl)
                    {
                        Growl.Success(message);
                    }

                    if (Solution.Ins.QuickMode == true)
                        return;
                    AddDisplayLog(message, msgType);
                    break;
                case eMsgType.Info:
                    InfoLogger.Info(message);
                    if (isDispGrowl)
                    {
                        Growl.Info(message);
                    }

                    if (Solution.Ins.QuickMode == true)
                        return;
                    AddDisplayLog(message, msgType);
                    break;
                case eMsgType.Warn:
                    InfoLogger.Warn(message);
                    if (isDispGrowl)
                    {
                        Growl.Clear(message);
                        Growl.Warning(message);
                    }

                    if (Solution.Ins.QuickMode == true)
                        return;
                    AddDisplayLog(message, msgType);
                    break;
                case eMsgType.Error:
                    InfoLogger.Error(message);
                    if (isDispGrowl)
                    {
                        Growl.Clear(message);
                        Growl.Error(message);
                    }

                    if (Solution.Ins.QuickMode == true)
                        return;
                    AddDisplayLog(message, msgType);
                    break;
                case eMsgType.Alarm:
                    InfoLogger.Error(message);
                    if (isDispGrowl)
                    {
                        Growl.Clear(message);
                        Growl.Error(message);
                    }

                    if (Solution.Ins.QuickMode == true)
                        return;
                    AddDisplayLog(message, msgType);
                    break;
            }
        }

        private static void AddDisplayLog(string message, eMsgType msgType = eMsgType.Info)
        {
            LogModel logModel = new LogModel()
            {
                Content = message,
                LogColor = Brushes.Lime,
                CreateTime = DateTime.Now,
                LogType = msgType
            };
            LogInfos.Enqueue(logModel);
        }

        /// <summary>
        /// 生成自定义异常消息并打印日志和弹窗警告
        /// </summary>
        /// <param name="ex">异常对象</param>
        /// <param name="backStr">备用异常消息：当ex为null时有效</param>
        public static void GetExceptionMsg(
            Exception ex,
            string backStr = "",
            bool ShowDialog = true
        )
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("*************程序异常！请截图保存并反馈至软件工程师*************");
            sb.AppendLine("【出现时间】：" + DateTime.Now.ToString());
            if (ex != null)
            {
                sb.AppendLine("【异常类型】：" + ex.GetType().Name);
                sb.AppendLine("【异常信息】：" + ex.Message);
                sb.AppendLine("【堆栈调用】：" + ex.StackTrace);
                sb.AppendLine("【异常源  】：" + ex.Source);
                // 递归展开内部异常。AggregateException 的 Message 只是一句固定说明
                // （"未通过等待任务或访问任务的 Exception 属性观察到任务的异常…"），
                // 真实的异常类型 / 消息 / 堆栈全在 InnerExceptions 里。只打外层，
                // 日志就等于什么都没记 —— 现场只能看到"程序异常"，查不出是哪个 Task、
                // 什么原因（2026-12-11 未能定位单次采集异常就是这个原因）。
                AppendInnerExceptions(sb, ex);
                if (ex.GetType().Name == "Win32Exception")
                {
                    sb.AppendLine(
                        "***************************************************************"
                    );
                    ErrorLogger.Fatal(sb.ToString());
                    return; //排除掉Win32Exception的异常报错（传递给系统调用的数据区域太小）
                }
                //************************UI弹窗异常处理不显示弹窗********************************
                if (ex.GetType().Name == "TargetInvocationException")
                {
                    sb.AppendLine("***************************************************************");
                    ErrorLogger.Fatal(sb.ToString());
                    ShowDialog = false; // 设置为false以避免显示弹窗
                    return; // 排除掉TargetInvocationException的异常报错
                }
                //************************UI弹窗异常处理不显示弹窗********************************
            }
            else
            {
                sb.AppendLine("【未处理异常】：" + backStr);
            }

            sb.AppendLine("****************************************************************");
            ErrorLogger.Fatal(sb.ToString());
            if (ShowDialog)
            {
                CommonMethods.UISync(() =>
                {
                    Growl.Clear();
                    Growl.WarningGlobal(sb.ToString());
                    //     Notification.Show(sb.ToString());
                    //    MessageView.Ins.MessageBoxShow(sb.ToString(), eMsgType.Error);
                });
            }
        }

        /// <summary>
        /// 递归展开内部异常，逐层写进日志。
        /// TaskScheduler.UnobservedTaskException 传进来的永远是 AggregateException，
        /// 外层 Message 是固定文案、StackTrace / Source 均为空，真实原因只在
        /// InnerExceptions 里（可能有多个，例如 Task.WaitAll）。不展开等于没记录。
        /// </summary>
        private static void AppendInnerExceptions(StringBuilder sb, Exception ex, int depth = 1)
        {
            if (ex == null || depth > 8) return;

            AggregateException agg = ex as AggregateException;
            if (agg != null && agg.InnerExceptions != null && agg.InnerExceptions.Count > 0)
            {
                for (int i = 0; i < agg.InnerExceptions.Count; i++)
                {
                    Exception ie = agg.InnerExceptions[i];
                    if (ie == null) continue;
                    AppendOne(sb, ie, "【内部异常 " + depth + "." + (i + 1) + "】");
                    AppendInnerExceptions(sb, ie, depth + 1);
                }
                return;
            }

            if (ex.InnerException != null)
            {
                AppendOne(sb, ex.InnerException, "【内部异常 " + depth + "】");
                AppendInnerExceptions(sb, ex.InnerException, depth + 1);
            }
        }

        private static void AppendOne(StringBuilder sb, Exception ex, string title)
        {
            sb.AppendLine(title + ex.GetType().FullName);
            sb.AppendLine("    " + ex.Message);
            if (!string.IsNullOrEmpty(ex.Source))
            {
                sb.AppendLine("    源  ：" + ex.Source);
            }
            if (!string.IsNullOrEmpty(ex.StackTrace))
            {
                sb.AppendLine("    堆栈：" + ex.StackTrace);
            }
        }

        #endregion
    }
}