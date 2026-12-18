using VM.Start.Common.Helper;

namespace VM.Start.Models
{
    public class InterpolateDataModel : NotifyPropertyBase
    {
        public InterpolateDataModel()
        {

        }
        private PointModel _Point = new PointModel();
        /// <summary>
        /// 点
        /// </summary>
        public PointModel Point
        {
            get => _Point;
            set => Set(ref _Point, value);
        }

        private PointModel _CircleCenter = new PointModel();
        /// <summary>
        /// 圆心
        /// </summary>
        public PointModel CircleCenter
        {
            get => _CircleCenter;
            set => Set(ref _CircleCenter, value);
        }
        private PointModel _CircleStartPoint = new PointModel();
        /// <summary>
        /// 圆起始点
        /// </summary>
        public PointModel CircleStartPoint
        {
            get => _CircleStartPoint;
            set => Set(ref _CircleStartPoint, value);
        }
        private PointModel _CircleEndPoint = new PointModel();
        /// <summary>
        /// 圆终止点
        /// </summary>
        public PointModel CircleEndPoint
        {
            get => _CircleEndPoint;
            set => Set(ref _CircleEndPoint, value);
        }
        private float _RadiusX;
        public float RadiusX
        {
            get => _RadiusX;
            set { _RadiusX = value; RaisePropertyChanged(); }
        }

        private PointModel _LineStartPoint = new PointModel();
        /// <summary>
        /// 起始点
        /// </summary>
        public PointModel LineStartPoint
        {
            get => _LineStartPoint;
            set => Set(ref _LineStartPoint, value);
        }
        private PointModel _LineEndPoint = new PointModel();
        /// <summary>
        /// 终止点
        /// </summary>
        public PointModel LineEndPoint
        {
            get => _LineEndPoint;
            set => Set(ref _LineEndPoint, value);
        }
        private float _Velocity1 = 80;
        /// <summary>
        /// XYZ插补速度
        /// </summary>
        public float Velocity1
        {
            get => _Velocity1;
            set => Set(ref _Velocity1, value);
        }
        private float _Velocity2 = 80;
        /// <summary>
        /// XYZ插补速度
        /// </summary>
        public float Velocity2
        {
            get => _Velocity2;
            set => Set(ref _Velocity2, value);
        }

        private int _DelayTime;
        /// <summary>
        /// 延时时间ms
        /// </summary>
        public int DelayTime
        {
            get => _DelayTime;
            set { _DelayTime = value; RaisePropertyChanged(); }
        }
        private ushort _IoIndex = 1;
        /// <summary>
        /// IO序号
        /// </summary>
        public ushort IoIndex
        {
            get => _IoIndex;
            set { _IoIndex = value; RaisePropertyChanged(); }
        }
        private bool _IoState;

        public bool IoState
        {
            get => _IoState;
            set { _IoState = value; RaisePropertyChanged(); }
        }

    }
}
