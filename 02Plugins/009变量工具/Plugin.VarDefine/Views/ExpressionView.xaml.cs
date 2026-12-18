using ICSharpCode.CodeCompletion;
using MahApps.Metro.Controls;
using Plugin.VarDefine.ViewModels;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VM.Start.Common.Enums;
using VM.Start.Dialogs.Views;
using VM.Start.Models;
using VM.Start.Script;

namespace Plugin.VarDefine.Views
{
    /// <summary>
    /// GrabImageModuleView.xaml 的交互逻辑
    /// </summary>
    public partial class ExpressionView : MetroWindow
    {
        public ExpressionViewModel viewModel = null;
        public ExpressionView()
        {
            InitializeComponent();
            // 无边框窗口：系统命中测试默认全部返回 HTCLIENT，鼠标移到边角既不变指针
            // 也拖不动。这里补上边缘命中，还原为普通状态后可拖拽角点缩放。
            VM.Start.Common.Helper.WindowResizeHelper.EnableEdgeResize(this);
            if (viewModel == null)
            {
                viewModel = new ExpressionViewModel();
            }
            this.DataContext = viewModel;
            winFormHost.Child = viewModel.MyEditer;
            string str = "\r\n\r\n'int表达式 参考格式:\r\nGetInt(\"模块名1.变量名1\") + 123\r\nGetInt(\"模块名1.变量名1\") + GetInt(\"模块名2.变量名2\")\r\n\")\r\n";
            tip.IsReadOnly = true;
            tip.FontFamily = new FontFamily("Consolas");
            tip.FontSize = 12;
            tip.Completion = new CSharpCompletion(new ScriptProvider(), ScriptProvider.GetRelativeAssemblies()); ;
            tip.SetCsharpText(str);
        }
        private VarModel _Var;

        public VarModel Var
        {
            get
            {
                if (_Var == null)
                {
                    _Var = new VarModel();
                }
                return _Var;
            }
            set => _Var = value;
        }

        public bool IsClosed { get; set; } = true;

        protected override void OnClosing(CancelEventArgs e)
        {
            e.Cancel = true;  // cancels the window close
            IsClosed = true;
            this.Hide();      // Programmatically hides the window
        }

        private void dg_PreviewMouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            DataGrid dg = sender as DataGrid;
            if (dg.SelectedItem == null) return;

            var selectModel = tcModuleList.SelectedItem as ModuleList;  //获取到模块名称
            var selectedRow = dg.SelectedItem as VarModel; //获取到变量名称
            string tempStr = "";

            switch (selectedRow.DataType)
            {
                case "bool":
                    tempStr = "GetBool(\"" + "&" + selectModel.DisplayName + "." + selectedRow.Name + "\")";
                    break;
                case "string":
                    tempStr = "GetString(\"" + "&" + selectModel.DisplayName + "." + selectedRow.Name + "\")";
                    break;
                case "double":
                    tempStr = "GetDouble(\"" + "&" + selectModel.DisplayName + "." + selectedRow.Name + "\")";
                    break;
                case "int":
                    tempStr = "GetInt(\"" + "&" + selectModel.DisplayName + "." + selectedRow.Name + "\")";
                    break;
                case "double[]":
                case "int[]":
                case "string[]":
                case "bool[]":
                    tempStr = "GetObject(\"" + "&" + selectModel.DisplayName + "." + selectedRow.Name + "\")(0)";
                    break;
                default:
                    break;
            }
            viewModel.MyEditer.InsertText(viewModel.MyEditer.CurrentPosition, tempStr);
            viewModel.MyEditer.CurrentPosition = viewModel.MyEditer.CurrentPosition + tempStr.Length;
        }

        private void btnCheck_Click(object sender, RoutedEventArgs e)
        {
            CheckCompile();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Var.IsCompileSuccess = false;
            this.Close();
        }

        private void btnConfirm_Click(object sender, RoutedEventArgs e)
        {
            CheckCompile();
            if (Var.IsCompileSuccess == false) return;
            this.Close();
        }
        private void CheckCompile()
        {
            Var.m_TempScriptSupport.Source = ExpressionScriptTemplate.GetScriptCode(
                viewModel.m_Param.ProjectID,
                viewModel.m_Param.ModuleName,
                viewModel.MyEditer.Text);
            if (!Var.m_TempScriptSupport.Compile())
            {
                Var.IsCompileSuccess = false;
                MessageView.Ins.MessageBoxShow("编译失败！错误信息：" + Var.m_TempScriptSupport.ErrorText, eMsgType.Error);
            }
            else
            {
                Var.IsCompileSuccess = true;
                Object b = Var.m_TempScriptSupport.CodeRun();
                MessageView.Ins.MessageBoxShow(b.ToString());
            }
        }
    }
}
