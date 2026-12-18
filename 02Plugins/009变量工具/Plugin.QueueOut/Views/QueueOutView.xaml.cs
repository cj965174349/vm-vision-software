using System.Windows;
using VM.Start.Core;

namespace Plugin.QueueOut.Views
{
	// Token: 0x02000002 RID: 2
	public partial class QueueOutView : ModuleViewBase
	{
		// Token: 0x06000001 RID: 1 RVA: 0x00002050 File Offset: 0x00000250
		public QueueOutView()
		{
			this.InitializeComponent();
		}

		// Token: 0x06000002 RID: 2 RVA: 0x00002061 File Offset: 0x00000261
		private void btnCancel_Click(object sender, RoutedEventArgs e)
		{
			base.Close();
		}
	}
}
