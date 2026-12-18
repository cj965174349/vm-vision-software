using System;
using VM.Start.Common.Helper;

namespace Plugin.CreatePoints.Model
{
    
    [Serializable]
    public class PointsParamModel:NotifyPropertyBase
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
        private double _PointX = 10;
        /// <summary>
        /// X坐标
        /// </summary>
        public double PointX
        {
            get => _PointX;
            set => Set(ref _PointX, value);
        }
        private double _PointY = 20;
        /// <summary>
        /// Y坐标
        /// </summary>
        public double PointY
        {
            get => _PointY;
            set => Set(ref _PointY, value);
        }


    }
}
