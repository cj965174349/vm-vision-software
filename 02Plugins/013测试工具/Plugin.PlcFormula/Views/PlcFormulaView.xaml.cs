using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Plugin.PlcFormula.ViewModels;
using VM.Start.Core;

namespace Plugin.PlcFormula.Views
{

    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class PlcFormula : ModuleViewBase
    {
        public PlcFormula()
        {
            InitializeComponent();

            // 输入限制在这里统一挂到窗口上，靠路由事件覆盖窗口内所有 TextBox，
            // 不用在 XAML 里逐个改（本窗口有 47 个输入框）。
            PreviewTextInput += OnPreviewTextInput;      // 拦字符输入
            PreviewKeyDown += OnPreviewKeyDown;          // 拦空格键（部分输入法空格不走 TextInput）
            DataObject.AddPastingHandler(this, OnDataObjectPasting);   // 拦粘贴
        }

        #region 输入限制：数字字段不允许非法字符，所有字段不允许空格

        /// <summary>
        /// 数值类字段（绑定路径）。
        /// 这些字段在 ViewModel 里要被 ToDouble 解析后写进 PLC，只要混进一个空格、
        /// 一个汉字或者第二个小数点，配方存下来后下次打开就会 FormatException。
        /// 名单来源：ViewModel 里所有调用 ToDouble(属性名) 的位置。
        /// **新增数值字段时记得同步加到这里**，否则那个框不受输入限制。
        /// </summary>
        private static readonly HashSet<string> NumericFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "Angle", "Angle2", "Angle3", "Angle4",
            "ColumnSpacing", "RowSpacing",
            "Mark1X", "Mark1Y", "Mark2X", "Mark2Y",
            "PCBNumberText", "PCBcolumn", "StartAddress",
            "Tool1_First_X", "Tool1_First_Y",
            "Tool2_First_X", "Tool2_First_Y",
            "Tool3_First_X", "Tool3_First_Y",
            "Tool4_First_X", "Tool4_First_Y",
            "Tool5_First_X", "Tool5_First_Y",
            "WorkNumber", "WorkPiece1Text", "WorkPiece2Text",
            "Work1_Z1", "Work1_Z2", "Work1_Z3", "Work1_Z4", "Work1_Z5",
            "Work2_Z1", "Work2_Z2", "Work2_Z3", "Work2_Z4", "Work2_Z5",
            "Work3_Z1", "Work3_Z2", "Work3_Z3", "Work3_Z4", "Work3_Z5",
            "Work4_Z1", "Work4_Z2", "Work4_Z3", "Work4_Z4", "Work4_Z5",
        };

        /// <summary>代码正在回写 Text，避免 TextChanged 递归</summary>
        private bool _normalizing;

        /// <summary>取 TextBox 绑定的属性名，取不到返回 null</summary>
        private static string GetBoundPath(TextBox tb)
        {
            if (tb == null) return null;

            BindingExpression be = BindingOperations.GetBindingExpression(tb, TextBox.TextProperty);
            Binding b = be != null ? be.ParentBinding : BindingOperations.GetBinding(tb, TextBox.TextProperty);
            if (b == null || b.Path == null) return null;
            return b.Path.Path;
        }

        private static bool IsNumericField(TextBox tb)
        {
            string path = GetBoundPath(tb);
            return path != null && NumericFields.Contains(path);
        }

        /// <summary>
        /// 只保留数字、一个小数点、以及首位的负号。
        /// 用于粘贴与 TextChanged 兜底；正常键入由 PreviewTextInput 直接拦掉。
        /// </summary>
        private static string NormalizeNumeric(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            StringBuilder sb = new StringBuilder(text.Length);
            bool hasDot = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '0' && c <= '9')
                {
                    sb.Append(c);
                    continue;
                }
                if (c == '.' && !hasDot)
                {
                    hasDot = true;
                    sb.Append(c);
                    continue;
                }
                if (c == '-' && sb.Length == 0)
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        /// <summary>文本类字段只去掉空格与制表符（本模块没有需要空格的输入项）</summary>
        private static string NormalizeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace(" ", string.Empty).Replace("\t", string.Empty);
        }

        private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            TextBox tb = e.OriginalSource as TextBox;
            if (tb == null || string.IsNullOrEmpty(e.Text)) return;

            if (!IsNumericField(tb))
            {
                // 非数值字段：只禁空格
                if (e.Text.IndexOf(' ') >= 0 || e.Text.IndexOf('\t') >= 0) e.Handled = true;
                return;
            }

            foreach (char c in e.Text)
            {
                if (c >= '0' && c <= '9') continue;

                if (c == '.')
                {
                    // 同一个小数框里只允许一个小数点
                    if (tb.Text != null && tb.Text.IndexOf('.') >= 0)
                    {
                        e.Handled = true;
                        return;
                    }
                    continue;
                }

                if (c == '-')
                {
                    // 负号只能在最前面，且只能有一个
                    if (tb.SelectionStart != 0 || (tb.Text != null && tb.Text.IndexOf('-') >= 0))
                    {
                        e.Handled = true;
                        return;
                    }
                    continue;
                }

                // 其它一律不接收：空格、汉字、字母、全角数字等
                e.Handled = true;
                return;
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space) return;

            // 只拦输入框里的空格；按钮上用空格触发点击不受影响
            if (e.OriginalSource as TextBox != null) e.Handled = true;
        }

        private void OnDataObjectPasting(object sender, DataObjectPastingEventArgs e)
        {
            TextBox tb = sender as TextBox;
            if (tb == null) return;

            string text = e.SourceDataObject.GetData(DataFormats.UnicodeText, true) as string;
            if (text == null) text = e.SourceDataObject.GetData(DataFormats.Text, true) as string;
            if (string.IsNullOrEmpty(text)) return;

            string fixedText = IsNumericField(tb) ? NormalizeNumeric(text) : NormalizeText(text);
            if (fixedText == text) return;              // 内容是干净的，原样粘贴

            if (fixedText.Length == 0)
            {
                e.CancelCommand();                      // 全是非法字符，直接不粘
                return;
            }
            e.DataObject = new DataObject(DataFormats.UnicodeText, fixedText);
        }

        #endregion

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void ComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {

        }

        /// <summary>
        /// 最后一道兜底：任何途径（拖放文本、程序赋值）漏进来的空格与非法字符在这里清掉。
        /// 只在确实需要修改时才回写，避免打断输入法正常输入。
        /// </summary>
        private void TextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_normalizing) return;

            TextBox tb = sender as TextBox;
            if (tb == null) return;

            string current = tb.Text ?? string.Empty;
            string fixedText = IsNumericField(tb) ? NormalizeNumeric(current) : NormalizeText(current);
            if (fixedText == current) return;

            int caret = tb.CaretIndex;
            try
            {
                _normalizing = true;
                tb.Text = fixedText;
                tb.CaretIndex = Math.Min(caret, fixedText.Length);
            }
            finally
            {
                _normalizing = false;
            }
        }

        private void btnNewFile_Click(object sender, RoutedEventArgs e)
        {

        }

        private void btnSaveFile_Click(object sender, RoutedEventArgs e)
        {

        }

        private void ComboBox_SelectionChanged_1(object sender, SelectionChangedEventArgs e)
        {

        }
    }


}
