using System;
using System.Windows.Input;
using Microsoft.Win32;
using Newtonsoft.Json;
using VM.Start.Common.Helper;

namespace VM.Start.ViewModels.SolutionList
{
    [Serializable]
    public class ProjectModel : NotifyPropertyBase
    {
        private long _id;
        private string _name;
        private string _remarks;
        private string _path;

        public long ID
        {
            get => _id;
            set
            {
                _id = value;
                RaisePropertyChanged();
            }
        }

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                RaisePropertyChanged();
            }
        }

        public string Remarks
        {
            get => _remarks;
            set
            {
                _remarks = value;
                RaisePropertyChanged();
            }
        }

        public string Path
        {
            get => _path;
            set
            {
                _path = value;
                RaisePropertyChanged();
            }
        }

        [JsonIgnore]
        public ICommand OpenPathCommand => new CommandBase(o =>
        {
            var openFileDialog = new OpenFileDialog
            {
                Filter = "Text Files (*.vm)|*.vm|All Files (*.*)|*.*"
            };
        
            if (openFileDialog.ShowDialog() == true)
                this.Path = openFileDialog.FileName;
        });
    }
}