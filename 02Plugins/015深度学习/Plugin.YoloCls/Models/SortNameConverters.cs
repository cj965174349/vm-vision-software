using System;
using System.Globalization;
using System.Windows.Data;

namespace Plugin.YoloCls.Models
{
    /// <summary>
    /// 排序属性名 → 界面显示名（CX → 中心X）。
    ///
    /// 方案文件里存的必须是英文属性名（<see cref="YoloSortProps"/> 的常量），
    /// 只在下拉框里换成中文给人看。ConvertBack 返回 DoNothing：
    /// 显示名不参与回写，避免把"中心X"存进配方。
    /// </summary>
    public class SortPropNameConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return YoloSortProps.ToDisplayName(value as string);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return Binding.DoNothing;
        }
    }

    /// <summary>排序方向 ASC/DESC → 升序/降序。同样只影响显示。</summary>
    public class SortDirectionNameConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string mode = value as string;
            return string.Equals(mode, YoloSortProps.Desc, StringComparison.OrdinalIgnoreCase)
                ? "降序"
                : "升序";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return Binding.DoNothing;
        }
    }
}
