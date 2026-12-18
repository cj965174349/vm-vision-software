using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Plugin.ScanEdge.Converters
{
    public class IndexConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var item = value as FrameworkElement;
            if (item != null)
            {
                var listBox = ItemsControl.ItemsControlFromItemContainer(item) ;
                if (listBox != null)
                {
                    int index = listBox.ItemContainerGenerator.IndexFromContainer(item);
                    return (index + 1).ToString();
                }
            }
            return "0";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

}
