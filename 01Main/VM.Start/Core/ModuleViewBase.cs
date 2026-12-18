using MahApps.Metro.Controls;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using VM.Halcon;
using VM.Start.Common.Helper;
using VM.Start.Services;
using VM.Start.Views.Dock;

namespace VM.Start.Core
{
    public class ModuleViewBase: MetroWindow
    {
        public ModuleViewBase()
        {
            this.WindowStartupLocation= WindowStartupLocation.CenterScreen;
            this.WindowState=WindowState.Maximized;
            this.IsMinButtonEnabled= false;

            // 无边框窗口（WindowStyle=None）下系统命中测试全部返回 HTCLIENT，
            // 鼠标移到边角既不变指针也拖不动 —— 这里补上边缘命中，还原成 Normal
            // 状态后可拖拽角点缩放（最大化时禁止，先双击标题栏还原）。
            WindowResizeHelper.EnableEdgeResize(this);

            Loaded += OnLoaded;
            

        }
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ModuleBase == null) return;
            DataContext = ModuleBase;
            this.Title = ModuleBase.ModuleParam.ModuleName;
            ModuleBase.Loaded();
        }
        
        #region Prop
        /// <summary>
        /// ui对应的module
        /// </summary>
        public ModuleBase ModuleBase { get; set; }

        /// <summary>
        /// 备份 取消的时候还原
        /// </summary>
        private ModuleBase ModuleBaseBack;

        [NonSerialized]
        public VMHWindowControl mWindowH;



        #endregion

        #region Method
        
        private void Cancel()
        {
            Project prj = Solution.Ins.GetProjectById(ModuleBaseBack.ModuleParam.ProjectID);
            prj.RecoverModuleObj(ModuleBaseBack);//还原
            this.Close();
        }
        public bool IsClosed { get; set; } = true;

        protected override void OnClosing(CancelEventArgs e)
        {
            //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
            // 1. 新增：释放 VMHWindowControl 资源
            try
            {
                if (mWindowH != null)
                {
                    mWindowH.Dispose();

                    // 如果 mWindowH 本身包含其他非托管资源（如 ContextMenu），手动处理
                    // 根据代码，它内部有一个 hv_MenuStrip，但通常是 UserControl 自动管理
                    // 最后将其置空
                    mWindowH = null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"释放 mWindowH 时出错: {ex.Message}");
            }


            // 窗口关闭后必须复位 IsClosed。
            // 否则框架里所有显示入口（ModuleBase.WindowH / ShowHRoi / 各模块 ExeModule）
            // 依据 "ModuleView == null || ModuleView.IsClosed" 判断时，会误认为模块窗口仍然打开，
            // 于是取到上面已被 Dispose 成 null 的 mWindowH，主界面【视觉图像】从此不再刷新图像。
            IsClosed = true;

            // 1. 业务逻辑清理
            if (ModuleBase != null)
            {
                // 窗口连同 mWindowH 都已释放，不再保留僵尸引用；
                // ProcessView 每次双击模块都会新建窗口并重新赋值，无需复用旧实例。
                ModuleBase.ModuleView = null;
            }
           
            // 2. 清理 WPF 资源
            this.DataContext = null; // 断开数据上下文，防止内存泄漏         
            // 3. 调用基类方法（允许窗口继续关闭流程）
            base.OnClosing(e);

            // 此时窗口会正常执行 Close() 流程并销毁
        }
       
            //////////////////////////////////////////////////////////////////////////////////////////////////////////////////
            //if (ModuleBase != null && ModuleBase.ClosedView)
            //{
            //    ModuleBase.ModuleView = null;
            //    return;
            //}
            //e.Cancel = true;  // cancels the window close
            //IsClosed = true;
            //this.Hide();      // Programmatically hides the window
        
        protected override void OnActivated(EventArgs e)
        {
            IsClosed = false;
            base.OnActivated(e);
        }
        #endregion
    }
}
