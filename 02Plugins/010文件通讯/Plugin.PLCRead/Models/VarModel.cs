using System;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;

namespace Plugin.PLCRead.Models
{
    [Serializable]
    public class ReadVarModel:NotifyPropertyBase
    {
		private string _Addr;

		public string Addr
		{
			get => _Addr;
			set { _Addr = value; RaisePropertyChanged(); }
		}
		private eDataType _DataType;

		public eDataType DataType
        {
			get => _DataType;
			set { _DataType = value; RaisePropertyChanged(); }
		}
        private string _Name;

        public string Name
        {
            get => _Name;
            set { _Name = value; RaisePropertyChanged(); }
        }
        private string _Value;

        public string Value
        {
            get => _Value;
            set { _Value = value; RaisePropertyChanged(); }
        }
        private string _Remarks;

        public string Remarks
        {
            get => _Remarks;
            set { _Remarks = value; RaisePropertyChanged(); }
        }
    }
}
