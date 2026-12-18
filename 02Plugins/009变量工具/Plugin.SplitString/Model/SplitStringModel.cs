using System;
using VM.Start.Common.Helper;


namespace Plugin.SplitString.Model
{
    [Serializable]
    public class SplitStringModel : NotifyPropertyBase
    {
        private string _DataType;
        /// <summary>
        /// 数据类型
        /// </summary>
        public string DataType
        {
            get => _DataType;
            set => Set(ref _DataType, value);
        }
        private string _DataName;
        /// <summary>
        /// 数据名称
        /// </summary>
        public string DataName
        {
            get => _DataName;
            set => Set(ref _DataName, value);
        }
        private string _DataValue;
        /// <summary>
        /// 数据值
        /// </summary>
        public string DataValue
        {
            get => _DataValue;
            set => Set(ref _DataValue, value);
        }

        private string _Prefix;
        /// <summary>
        /// 前缀
        /// </summary>
        public string Prefix
        {
            get => _Prefix;
            set => Set(ref _Prefix, value);
        }
        private string _Suffix;
        /// <summary>
        /// 后缀
        /// </summary>
        public string Suffix
        {
            get => _Suffix;
            set => Set(ref _Suffix, value);
        }
    }
}
