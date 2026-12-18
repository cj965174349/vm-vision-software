using System;
using System.Windows;
using VM.Start.Core;

namespace Plugin.PLCRead.Views
{
    /// <summary>
    /// SaveImageView.xaml 的交互逻辑
    /// </summary>
    public partial class PLCReadView : ModuleViewBase
    {
        public PLCReadView()
        {
            InitializeComponent();
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            ModuleBase?.Loaded();
        }
    }
}
