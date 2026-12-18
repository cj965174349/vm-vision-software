using System;
using VM.Start.Common.Helper;

namespace VM.Start.Models
{
    [Serializable]
    public class PointModel : NotifyPropertyBase
    {
        private float _X;
        /// <summary>
        /// X
        /// </summary>
        public float X
        {
            get => _X;
            set { _X = value; RaisePropertyChanged(); }
        }
        private float _Y;
        /// <summary>
        /// Y
        /// </summary>
        public float Y
        {
            get => _Y;
            set { _Y = value; RaisePropertyChanged(); }
        }
        private float _Z;
        /// <summary>
        /// Z
        /// </summary>
        public float Z
        {
            get => _Z;
            set { _Z = value; RaisePropertyChanged(); }
        }
        private float _U;
        /// <summary>
        /// U
        /// </summary>
        public float U
        {
            get => _U;
            set { _U = value; RaisePropertyChanged(); }
        }
        private float _W;
        /// <summary>
        /// W
        /// </summary>
        public float W
        {
            get => _W;
            set { _W = value; RaisePropertyChanged(); }
        }

    }
}
