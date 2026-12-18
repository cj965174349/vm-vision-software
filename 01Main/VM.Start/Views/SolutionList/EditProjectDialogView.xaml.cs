using System.Windows;
using Masuit.Tools;
using Mono.CSharp;
using VM.Start.Common.Helper;
using VM.Start.ViewModels;
using VM.Start.ViewModels.SolutionList;

namespace VM.Start.Views.SolutionList
{
    public partial class EditProjectDialogView : MahApps.Metro.Controls.MetroWindow
    {
        public ProjectModel projectModel;
        public EditProjectDialogView(ProjectModel projectModel)
        {
            this.projectModel = projectModel;
            InitializeComponent();
            this.DataContext = CloneObject.DeepCopy(projectModel);

        }


        private void ConfirmButton_OnClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is ProjectModel model)
            {
                projectModel.Name = model.Name;
                projectModel.Remarks = model.Remarks;
                projectModel.Path =model.Path;
                projectModel.ID = model.ID;
                this.DialogResult = true;
            }

            this.Close();
        }

        private void CancelButton_OnClick(object sender, RoutedEventArgs e)
        {
           this.Close();
        }
    }
}