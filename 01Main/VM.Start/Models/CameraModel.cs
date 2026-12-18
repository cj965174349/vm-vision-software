using System;
using VM.Start.Common.Helper;

namespace VM.Start.Models
{
    [Serializable]
    public class CameraModel : NotifyPropertyBase
    {
        private int _ID;
        /// <summary>
        /// ID
        /// </summary>
        public int ID
        {
            get => _ID;
            set => Set(ref _ID, value);
        }
        private bool _IsConnected;
        /// <summary>
        /// 连接状态
        /// </summary>
        public bool IsConnected
        {
            get => _IsConnected;
            set => Set(ref _IsConnected, value);
        }
        private string _Name;
        /// <summary>
        /// 名称
        /// </summary>
        public string Name
        {
            get => _Name;
            set => Set(ref _Name, value);
        }
        private string _Remarks;
        /// <summary>
        /// 备注
        /// </summary>
        public string Remarks
        {
            get => _Remarks;
            set => Set(ref _Remarks, value);
        }

    }
}
