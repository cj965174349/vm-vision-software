using MahApps.Metro.Controls;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using VM.Start.PersistentData;
using VM.Start.ViewModels;
using VM.Start.ViewModels.SolutionList;

namespace VM.Start.Views
{
    /// <summary>
    /// SystemParamView.xaml 的交互逻辑
    /// </summary>
    public partial class SolutionListView : MetroWindow
    {
        #region Singleton
        private static readonly SolutionListView _instance = new SolutionListView();

        private SolutionListView()
        {
            InitializeComponent();
            this.DataContext = SolutionListViewModel.Ins;
            this.Loaded += SolutionListView_Loaded;
        }
        public static SolutionListView Ins => _instance;

        #endregion

        public bool IsClosed { get; set; } = true;
        public bool IsOpen { get; set; } = false;
        protected override void OnClosing(CancelEventArgs e)
        {
            e.Cancel = true;  // cancels the window close
            IsClosed = true;
            IsOpen = false;
            this.Hide();      // Programmatically hides the window
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void dg_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {

        }

        private void TextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {

        }

        private void SwitchSolutionView_Loaded(object sender, RoutedEventArgs e)
        {

        }

        #region 列宽保存与恢复

        /// <summary>列宽分隔符，列之间用 | 隔开，顺序与 DataGrid.Columns 一致</summary>
        private const char ColumnWidthSeparator = '|';

        private void SolutionListView_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyColumnWidths();
        }

        /// <summary>窗口加载时恢复上次保存的列宽</summary>
        private void ApplyColumnWidths()
        {
            try
            {
                string saved = SystemConfig.Ins?.SolutionListColumnWidths;
                if (string.IsNullOrWhiteSpace(saved)) return;

                string[] parts = saved.Split(ColumnWidthSeparator);
                if (parts.Length == 0) return;

                DataGridLengthConverter converter = new DataGridLengthConverter();
                int count = Math.Min(parts.Length, dg.Columns.Count);
                for (int i = 0; i < count; i++)
                {
                    string text = parts[i];
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    try
                    {
                        object value = converter.ConvertFromString(null, CultureInfo.InvariantCulture, text.Trim());
                        if (value is DataGridLength length)
                        {
                            dg.Columns[i].Width = length;
                        }
                    }
                    catch
                    {
                        // 单个列宽解析失败就保留 XAML 默认值，不影响其它列
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>把当前列宽写入 SystemConfig（SaveSystemConfig 由调用方决定）</summary>
        private void CaptureColumnWidths()
        {
            try
            {
                if (dg == null || dg.Columns.Count == 0) return;

                DataGridLengthConverter converter = new DataGridLengthConverter();
                StringBuilder sb = new StringBuilder();
                foreach (DataGridColumn column in dg.Columns)
                {
                    if (sb.Length > 0) sb.Append(ColumnWidthSeparator);

                    DataGridLength width = column.Width;
                    // ActualWidth 在用户拖动后才会反映真实像素值，Star/Auto 仍按原类型保存
                    if (width.UnitType == DataGridLengthUnitType.Star || width.UnitType == DataGridLengthUnitType.Auto)
                    {
                        sb.Append(converter.ConvertToString(null, CultureInfo.InvariantCulture, width));
                    }
                    else
                    {
                        double pixel = width.DisplayValue > 0 ? width.DisplayValue : column.ActualWidth;
                        if (double.IsNaN(pixel) || pixel <= 0) pixel = column.ActualWidth;
                        if (double.IsNaN(pixel) || pixel <= 0) continue;
                        sb.Append(Math.Round(pixel, 0).ToString(CultureInfo.InvariantCulture));
                    }
                }

                if (SystemConfig.Ins != null)
                {
                    SystemConfig.Ins.SolutionListColumnWidths = sb.ToString();
                }
            }
            catch
            {
            }
        }

        /// <summary>点【保存】时先记下列宽，随后 ConfirmCommand 会一并保存到配置文件</summary>
        private void btnConfirm_Click(object sender, RoutedEventArgs e)
        {
            CaptureColumnWidths();
            SystemConfig.Ins?.SaveSystemConfig();
        }

        #endregion
    }
}
