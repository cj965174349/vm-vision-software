using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Xaml.Behaviors;
using VM.Start.Common.Models;

namespace VM.Start.Common.Behaviors
{
    /// <summary>
    /// 为DataGrid动态生成列的行为 - 用于显示EditableCellItem集合
    /// </summary>
    public class DynamicDataGridColumnsBehavior : Behavior<DataGrid>
    {
        protected override void OnAttached()
        {
            base.OnAttached();
            AssociatedObject.Loaded += OnLoaded;
        }

        protected override void OnDetaching()
        {
            base.OnDetaching();
            AssociatedObject.Loaded -= OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (AssociatedObject.ItemsSource is ObservableCollection<EditableCellItem> items && items.Count > 0)
            {
                // 清空现有列
                AssociatedObject.Columns.Clear();

                // 为每个单元格创建一列
                for (int i = 0; i < items.Count; i++)
                {
                    int columnIndex = i;
                    
                    var column = new DataGridTemplateColumn
                    {
                        Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                        CellTemplate = CreateCellTemplate(columnIndex),
                        CellEditingTemplate = CreateEditingTemplate(columnIndex)
                    };
                    
                    AssociatedObject.Columns.Add(column);
                }
            }
        }

        private DataTemplate CreateCellTemplate(int columnIndex)
        {
            var factory = new FrameworkElementFactory(typeof(TextBlock));
            
            // 直接绑定到当前项（因为ItemsSource是单行数据）
            if (columnIndex == 0)
            {
                factory.SetBinding(TextBlock.TextProperty, new Binding("Value"));
            }
            else
            {
                // 对于多列，需要从父级获取
                factory.SetBinding(TextBlock.TextProperty, new Binding($"Value"));
            }
            
            factory.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
            factory.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);

            var template = new DataTemplate { VisualTree = factory };
            return template;
        }

        private DataTemplate CreateEditingTemplate(int columnIndex)
        {
            var factory = new FrameworkElementFactory(typeof(TextBox));
            
            factory.SetBinding(TextBox.TextProperty, new Binding("Value")
            {
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            
            factory.SetValue(TextBox.TextAlignmentProperty, TextAlignment.Center);
            factory.SetValue(TextBox.VerticalAlignmentProperty, VerticalAlignment.Center);
            factory.SetValue(TextBox.BorderThicknessProperty, new Thickness(0));
            factory.SetValue(TextBox.BackgroundProperty, System.Windows.Media.Brushes.Transparent);

            var template = new DataTemplate { VisualTree = factory };
            return template;
        }
    }
}
