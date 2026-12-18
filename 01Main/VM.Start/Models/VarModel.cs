using System;
using System.Collections.Generic;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Script;

namespace VM.Start.Models
{
    [Serializable]
    public class VarModel : NotifyPropertyBase
    {
        public ModuleParam ModuleParam { get; set; } = new ModuleParam();
        private int _Index;

        public int Index
        {
            get => _Index;
            set
            {
                _Index = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>
        /// 变量类型
        /// </summary>
        public string DataType { get; set; }

        /// <summary>
        /// 变量名称
        /// </summary>
        public string Name { get; set; }
        private object _Value;

        /// <summary>
        /// 变量值
        /// </summary>
        public object Value
        {
            get => this._Value;
            set
            {
                this._Value = value;
                if (this._Value != null)
                {
                    base.RaisePropertyChanged("Value");
                    string text = "";
                    string dataType = this.DataType;
                    string text2 = dataType;
                    if (text2 != null)
                    {
                        switch (text2.Length)
                        {
                            case 3:
                                if (text2 == "int")
                                {
                                    this.Text = this._Value.ToString();
                                }
                                break;
                            case 4:
                                if (text2 == "bool")
                                {
                                    this.Text = this._Value.ToString();
                                }
                                break;
                            case 5:
                            {
                                char c = text2[0];
                                if (c != 'i')
                                {
                                    if (c == 's')
                                    {
                                        if (text2 == "short")
                                        {
                                            this.Text = this._Value.ToString();
                                        }
                                    }
                                }
                                else if (text2 == "int[]")
                                {
                                    List<int> list = (List<int>)this.Value;
                                    if (list != null)
                                    {
                                        text = string.Format("count={0} value=(", list.Count);
                                        for (int i = 0; i < list.Count; i++)
                                        {
                                            text += list[i].ToString();
                                            if (i < list.Count - 1)
                                            {
                                                text += ",";
                                            }
                                        }
                                        text += ")";
                                    }
                                    this.Text = text;
                                }
                                break;
                            }
                            case 6:
                            {
                                char c = text2[0];
                                if (c <= 'b')
                                {
                                    if (c != 'R')
                                    {
                                        if (c == 'b')
                                        {
                                            if (text2 == "bool[]")
                                            {
                                                List<bool> list2 = (List<bool>)this.Value;
                                                if (list2 != null)
                                                {
                                                    text = string.Format(
                                                        "count={0} value=(",
                                                        list2.Count
                                                    );
                                                    for (int j = 0; j < list2.Count; j++)
                                                    {
                                                        text += list2[j].ToString();
                                                        if (j < list2.Count - 1)
                                                        {
                                                            text += ",";
                                                        }
                                                    }
                                                    text += ")";
                                                }
                                                this.Text = text;
                                            }
                                        }
                                    }
                                    else if (text2 == "Region")
                                    {
                                        this.Text = "";
                                    }
                                }
                                else if (c != 'd')
                                {
                                    if (c == 's')
                                    {
                                        if (text2 == "string")
                                        {
                                            this.Text = this._Value.ToString();
                                        }
                                    }
                                }
                                else if (text2 == "double")
                                {
                                    this.Text = this._Value.ToString();
                                }
                                break;
                            }
                            case 7:
                                if (text2 == "short[]")
                                {
                                    List<short> list3 = (List<short>)this.Value;
                                    if (list3 != null)
                                    {
                                        text = string.Format("count={0} value=(", list3.Count);
                                        for (int k = 0; k < list3.Count; k++)
                                        {
                                            text += list3[k].ToString();
                                            if (k < list3.Count - 1)
                                            {
                                                text += ",";
                                            }
                                        }
                                        text += ")";
                                    }
                                    this.Text = text;
                                }
                                break;
                            case 8:
                            {
                                char c = text2[0];
                                if (c != 'd')
                                {
                                    if (c == 's')
                                    {
                                        if (text2 == "string[]")
                                        {
                                            List<string> list4 = (List<string>)this.Value;
                                            if (list4 != null)
                                            {
                                                text = string.Format(
                                                    "count={0} value=(",
                                                    list4.Count
                                                );
                                                for (int l = 0; l < list4.Count; l++)
                                                {
                                                    text += list4[l].ToString();
                                                    if (l < list4.Count - 1)
                                                    {
                                                        text += ",";
                                                    }
                                                }
                                                text += ")";
                                            }
                                            this.Text = text;
                                        }
                                    }
                                }
                                else if (text2 == "double[]")
                                {
                                        List<double> list5 = (List<double>)this.Value;
                                        if (list5 != null)
                                    {
                                        text = string.Format("count={0} value=(", list5.Count);
                                        for (int m = 0; m < list5.Count; m++)
                                        {
                                            text += list5[m].ToString();
                                            if (m < list5.Count - 1)
                                            {
                                                text += ",";
                                            }
                                        }
                                        text += ")";
                                    }
                                    this.Text = text;
                                }
                                break;
                            }
                        }
                    }
                }
            }
        }

        private string _Text;
        public string Text
        {
            get => this._Text;
            set
            {
                this._Text = value;
                base.RaisePropertyChanged("Text");
                string dataType = this.DataType;
                string a = dataType;
                string txt = "";
                switch (a)
                {
                    case "short":
                       short.TryParse(this._Text, out short num1);
                        this._Value = num1;
                        break;
                    case "int":
                        int.TryParse(this._Text, out int num2);
                        this._Value =num2;
                        break;
                    case "double":
                        double.TryParse(this._Text, out double num3);
                        this._Value = num3;
                        break;
                    case "string":
                        this._Value = this._Text;
                        break;
                    case "bool":
                        bool num4 = ParseBool(this._Text);
                        this._Value = num4;
                        // 原文不是标准布尔写法（典型：Modbus 读线圈返回 int 1/0，
                        // 插件按 "bool" 类型输出后 Text 是 "1"）时回写成 True/False，
                        // 否则界面上"值"列显示 1 而实际值是 True，两边对不上。
                        if (!string.Equals(this._Text, num4.ToString(), StringComparison.Ordinal))
                        {
                            this._Text = num4.ToString();
                            base.RaisePropertyChanged("Text");
                        }
                        break;
                    //case "bool[]":
                    //    List<bool> list2 = (List<bool>)this.Value;
                    //    if (list2 != null)
                    //    {
                    //        txt = string.Format("count={0} value=(", list2.Count);
                    //        for (int j = 0; j < list2.Count; j++)
                    //        {
                    //            _Text += list2[j].ToString();
                    //            if (j < list2.Count - 1)
                    //            {
                    //                _Text += ",";
                    //            }
                    //        }
                    //        txt += ")";
                    //    }
                    //    this.Text = txt;
                    //    break;
                    //case "int[]":

                    //    List<int> list = (List<int>)this.Value;
                    //    if (list != null)
                    //    {
                    //        txt = $"count={list.Count} value=(";
                    //        for (int i = 0; i < list.Count; i++)
                    //        {
                    //            _Text += list[i].ToString();
                    //            if (i < list.Count - 1)
                    //            {
                    //                txt += ",";
                    //            }
                    //        }
                    //        txt += ")";
                    //    }
                    //    this.Text = txt;
                    //    break;
                    //case "short[]":
                    //    List<short> list3 = (List<short>)this.Value;
                    //    if (list3 != null)
                    //    {
                    //        txt = string.Format("count={0} value=(", list3.Count);
                    //        for (int k = 0; k < list3.Count; k++)
                    //        {
                    //            txt += list3[k].ToString();
                    //            if (k < list3.Count - 1)
                    //            {
                    //                txt += ",";
                    //            }
                    //        }
                    //        txt += ")";
                    //    }
                    //    this.Text = txt;
                    //    break;
                    //case "string[]":
                    //    List<string> list4 = (List<string>)this.Value;
                    //    if (list4 != null)
                    //    {
                    //        txt = string.Format("count={0} value=(", list4.Count);
                    //        for (int l = 0; l < list4.Count; l++)
                    //        {
                    //            _Text += list4[l].ToString();
                    //            if (l < list4.Count - 1)
                    //            {
                    //                _Text += ",";
                    //            }
                    //        }
                    //        txt += ")";
                    //    }
                    //    this.Text = txt;
                    //    break;
                    //case "double[]":
                    //    List<double> list5 = (List<double>)this.Value;
                    //    if (list5 != null)
                    //    {
                    //        _Text = string.Format("count={0} value=(", list5.Count);
                    //        for (int m = 0; m < list5.Count; m++)
                    //        {
                    //            _Text += list5[m].ToString();
                    //            if (m < list5.Count - 1)
                    //            {
                    //                _Text += ",";
                    //            }
                    //        }
                    //        _Text += ")";
                    //    }
                    //    this.Text = _Text;
                    //    break;

                    default:
                        break;
                }
            }
        }

        /// <summary>
        /// bool 类型的宽松解析。
        ///
        /// 原来是 <c>bool.TryParse</c>，"1" 这种写法解析失败会静默得到 false。
        /// 而 Modbus 读线圈/离散输入在通讯层返回的是 **int 1/0**，插件以 "bool" 类型
        /// 输出来后 Text 就是 "1" → 变量永远是 false，下游【检测值变更】【如果】
        /// 条件永不成立（现场："PLC 表格显示 1，变量链接窗口显示 False"）。
        ///
        /// 现在依次尝试：标准布尔文本（True/False，忽略大小写与首尾空格）→ 数字
        /// （非 0 视为 true）→ ON/OFF、YES/NO。全都不是就按 false 处理（保持原行为）。
        /// </summary>
        private static bool ParseBool(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;

            string s = text.Trim();
            if (s.Length == 0) return false;

            bool result;
            if (bool.TryParse(s, out result)) return result;

            double number;
            if (double.TryParse(s, out number)) return number != 0;

            if (string.Equals(s, "ON", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "OFF", StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(s, "YES", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "NO", StringComparison.OrdinalIgnoreCase)) return false;

            return false;
        }

        /// <summary>
        /// 表达式
        /// </summary>
        private string _Expression = "NULL";
        public string Expression
        {
            get => _Expression;
            set
            {
                Set(
                    ref _Expression,
                    value,
                    new Action(() =>
                    {
                        IsCompileSuccess = false;
                    })
                );
            }
        }

        [NonSerialized]
        private ExpressionScriptSupport _m_TempScriptSupport;
        public ExpressionScriptSupport m_TempScriptSupport
        {
            get
            {
                if (_m_TempScriptSupport == null)
                {
                    _m_TempScriptSupport = new ExpressionScriptSupport();
                }
                return _m_TempScriptSupport;
            }
            set => _m_TempScriptSupport = value;
        }

        /// <summary>
        /// 编译成功
        /// </summary>
        [field: NonSerialized]
        public bool IsCompileSuccess { get; set; }

        ///// <summary>
        ///// 变量值,存储HImage，HRegion，HXLD
        ///// </summary>
        //public HObject Value_HObject { get; set; }

        /// <summary>
        /// 注释
        /// </summary>
        public string Note { set; get; }
    }

    [Serializable]
    public class ProjectRunModeVarModel
    {
        /// <summary>
        /// 名称
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// 运行模式
        /// </summary>
        public eProjectAutoRunMode RunMode { get; set; }

        /// <summary>
        /// 刷新界面
        /// </summary>
        public bool IsRefreshUi { get; set; }
    }
}
