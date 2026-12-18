using System;
using VM.Start.Common.Helper;

namespace VM.Start.Common.RightControl
{
    public class IsEnableControl : NotifyPropertyBase
    {
        #region 属性单例模式

        private static Lazy<IsEnableControl> Instance = new Lazy<IsEnableControl>(
            () => new IsEnableControl()
        );

        public IsEnableControl() { }

        public static IsEnableControl Ins { get; set; } = Instance.Value;

        #endregion
        #region Prop
        private bool _QuickMode = true;
        public bool QuickMode
        {
            get => _QuickMode;
            set
            {
                _QuickMode = value;
                this.RaisePropertyChanged();
            }
        }

        private bool _CommunicationSet = true;
        public bool CommunicationSet
        {
            get => _CommunicationSet;
            set
            {
                _CommunicationSet = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _HardwareConfig = true;
        public bool HardwareConfig
        {
            get => _HardwareConfig;
            set
            {
                _HardwareConfig = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _Camera = true;
        public bool Camera
        {
            get => _Camera;
            set
            {
                _Camera = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _Temperature = true;
        public bool Temperature
        {
            get => _Temperature;
            set
            {
                _Temperature = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _Barcode = true;
        public bool Barcode
        {
            get => _Barcode;
            set
            {
                _Barcode = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _HeightSensor = true;
        public bool HeightSensor
        {
            get => _HeightSensor;
            set
            {
                _HeightSensor = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _PressureSensor = true;
        public bool PressureSensor
        {
            get => _PressureSensor;
            set
            {
                _PressureSensor = value;
                this.RaisePropertyChanged();
            }
        }

        private bool _InputAndOutput = true;
        public bool InputAndOutput
        {
            get => _InputAndOutput;
            set
            {
                _InputAndOutput = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _open = true;
        public bool Open
        {
            get => _open;
            set
            {
                _open = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _edit = true;
        public bool Edit
        {
            get => _edit;
            set
            {
                _edit = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _save = true;
        public bool Save
        {
            get => _save;
            set
            {
                _save = value;
                this.RaisePropertyChanged();
            }
        }

        private bool _runOnce = true;
        public bool RunOnce
        {
            get => _runOnce;
            set
            {
                _runOnce = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _runCycle = true;
        public bool RunCycle
        {
            get => _runCycle;
            set
            {
                _runCycle = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _stop = true;
        public bool Stop
        {
            get => _stop;
            set
            {
                _stop = value;
                this.RaisePropertyChanged();
            }
        }

        private bool _OpenFile = true;
        public bool OpenFile
        {
            get => _OpenFile;
            set
            {
                _OpenFile = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _SaveFile = true;
        public bool SaveFile
        {
            get => _SaveFile;
            set
            {
                _SaveFile = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _systemConfig = true;
        public bool SystemConfig
        {
            get => _systemConfig;
            set
            {
                _systemConfig = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _OpenOrCloseCamera = true;
        public bool OpenOrCloseCamera
        {
            get => _OpenOrCloseCamera;
            set
            {
                _OpenOrCloseCamera = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _RedLight = true;
        public bool RedLight
        {
            get => _RedLight;
            set
            {
                _RedLight = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _DeviceParam = true;
        public bool DeviceParam
        {
            get => _DeviceParam;
            set
            {
                _DeviceParam = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _SystemParam = true;
        public bool SystemParam
        {
            get => _SystemParam;
            set
            {
                _SystemParam = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _View = true;
        public bool View
        {
            get => _View;
            set
            {
                _View = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _ManufactureParam = true;
        public bool ManufactureParam
        {
            get => _ManufactureParam;
            set
            {
                _ManufactureParam = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _TemplateLayout = true;
        public bool TemplateLayout
        {
            get => _TemplateLayout;
            set
            {
                _TemplateLayout = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _CameraSetting = true;
        public bool CameraSetting
        {
            get => _CameraSetting;
            set
            {
                _CameraSetting = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _ServoDebug = true;
        public bool ServoDebug
        {
            get => _ServoDebug;
            set
            {
                _ServoDebug = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _IODebug = true;
        public bool IODebug
        {
            get => _IODebug;
            set
            {
                _IODebug = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _Home = true;
        public bool Home
        {
            get => _Home;
            set
            {
                _Home = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _UIDesign = true;
        public bool UIDesign
        {
            get => _UIDesign;
            set
            {
                _UIDesign = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _PowerDebug = true;
        public bool PowerDebug
        {
            get => _PowerDebug;
            set
            {
                _PowerDebug = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _LaserDebug = true;
        public bool LaserDebug
        {
            get => _LaserDebug;
            set
            {
                _LaserDebug = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _newSolution = true;
        public bool NewSolution
        {
            get => _newSolution;
            set
            {
                _newSolution = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _SolutionList = true;
        public bool SolutionList
        {
            get => _SolutionList;
            set
            {
                _SolutionList = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _GlobalVar = true;
        public bool GlobalVar
        {
            get => _GlobalVar;
            set
            {
                _GlobalVar = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _CameraSet = true;
        public bool CameraSet
        {
            get => _CameraSet;
            set
            {
                _CameraSet = value;
                this.RaisePropertyChanged();
            }
        }
        private bool _LaserSet = true;
        public bool LaserSet
        {
            get => _LaserSet;
            set
            {
                _LaserSet = value;
                this.RaisePropertyChanged();
            }
        }
        #endregion
    }
}
