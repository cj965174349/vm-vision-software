using System;
using VM.Start.Common.Helper;


namespace Plugin.CreateString.Model
{
    [Serializable]
    public class CreateStringModel : NotifyPropertyBase
    {
        private int _ID;
        /// <summary>
        /// 索引
        /// </summary>
        public int ID
        {
            get => _ID;
            set { Set(ref _ID, value);
                IDString = "Value" + ID.ToString();
            }
        }
        private string _IDString;
        /// <summary>
        /// 名称
        /// </summary>
        public string IDString
        {
            get => _IDString;
            set => Set(ref _IDString, value);
        }
        private string _DataLinkText;
        /// <summary>
        /// 数据链接
        /// </summary>
        public string DataLinkText
        {
            get => _DataLinkText;
            set => Set(ref _DataLinkText, value);
        }
        private string _DataLinkValue;
        /// <summary>
        /// 数据链接值
        /// </summary>
        public string DataLinkValue
        {
            get => _DataLinkValue;
            set => Set(ref _DataLinkValue, value);
        }

        private string _DataType;
        /// <summary>
        /// 数据类型
        /// </summary>
        public string DataType
        {
            get => _DataType;
            set => Set(ref _DataType, value);
        }

    }
}
