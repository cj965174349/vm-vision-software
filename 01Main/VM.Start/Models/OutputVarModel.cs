using System;
using VM.Halcon.Helper;
using VM.Start.Common.Enums;

namespace VM.Start.Models
{
    [Serializable]
    public class OutputVarModel : NotifyPropertyBase
    {
        private string _Name;

        public string Name
        {
            get => _Name;
            set { _Name = value; RaisePropertyChanged(); }
        }
        private eTypes _Type;

        public eTypes Type
        {
            get => _Type;
            set { _Type = value; RaisePropertyChanged(); }
        }
        private object _Value ;

        public object Value
        {
            get => _Value;
            set { _Value = value; RaisePropertyChanged(); }
        }

    }
}
