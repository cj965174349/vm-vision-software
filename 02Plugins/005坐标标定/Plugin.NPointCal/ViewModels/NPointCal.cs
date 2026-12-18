using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;
using EventMgrLib;
using HalconDotNet;
using MiniExcelLibs;
using Plugin.NPointCal.Views;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.Services;
using VM.Start.ViewModels;

namespace Plugin.NPointCal.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        DispContentLink,
        StatusLink,
        InputImageLink,
        InputImageX,
        InputImageY,
        InputRealX,
        InputRealY,
        InputStr,
        CurrentIndex
    }

    public enum eInputType
    {
        小数,
        字符
    }

    #endregion

    [Category("坐标标定")]
    [DisplayName("九点标定")]
    [ModuleImageName("NPointCal")]
    [Serializable]
    public class NPointCal : ModuleBase
    {
        public override void SetDefaultLink()
        {
            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
            var moduls = VarLinkViewModel.Ins.Modules.LastOrDefault();
            if (moduls == null || moduls.VarModels.Count == 0)
            {
                return;
            }

            InputImageLinkText = $"&{moduls.DisplayName}.{moduls.VarModels[0].Name}";
        }

        public override bool ExeModule()
        {
            Stopwatch.Restart();

            #region 新

            try
            {
                var index = Convert.ToInt32(GetLinkValue(CurrentIndexLinkText)) - 1;
                index = index < 0 ? 0 : index;
                int calLength = 0;
                switch (MPointType)
                {
                    case PointType.Three:
                    {
                        calLength = 3;
                        break;
                    }
                    case PointType.Nine:
                    {
                        calLength = 9;
                        break;
                    }
                    case PointType.Fourteen:
                    {
                        calLength = 14;
                        break;
                    }
                }

                //大于  计算放射变换矩阵  小于则继续收集点为
                if (NPointCalParams == null)
                {
                    NPointCalParams = new ObservableCollection<NPointCalParam>();
                }

                if (NPointCalParams.Count < calLength)
                {
                    // 补足

                    CommonMethods.UIAsync(() =>
                    {
                        while (NPointCalParams.Count < calLength)
                        {
                            NPointCalParams.Add(new NPointCalParam { ID = NPointCalParams.Count + 1 });
                        }
                    });
                }

                if (index < calLength )
                {
                    if (InputType == eInputType.字符)
                    {
                        string s = GetString(InputStrXYLinkText);
                        string[] strArray = s.Split(',');
                        double realX = Convert.ToDouble(strArray[0]);
                        double realY = Convert.ToDouble(strArray[1]);
                        double pxielX = GetDouble(InputPixelXLinkText);
                        double pxielY = GetDouble(InputPixelYLinkText);

                        CommonMethods.UIAsync(() =>
                        {
                            NPointCalParams[index] = new NPointCalParam { ID = index, ImageX = pxielX, ImageY = pxielY, RealX = realX, RealY = realY };
                        });

                        Logger.AddLog("Imagex:" + pxielX + "ImageY:" + pxielY + "RealX:" + realX + "RealY:" + realY);
                    }
                    else
                    {
                        CommonMethods.UIAsync(() =>
                        {
                            NPointCalParams[index] = new NPointCalParam
                            {
                                ID = index, ImageX = GetDouble(InputPixelXLinkText),
                                ImageY = GetDouble(InputPixelYLinkText),
                                RealX = GetDouble(InputRealXLinkText),
                                RealY = GetDouble(InputRealYLintText)
                            };
                        });
                    }
                }
                
                if (ModuleView is NPointCalView view && !view.IsClosed)
                {
                    Calibarate();
                }

                ChangeModuleRunStatus(eRunStatus.OK);

                return true;
            }
            catch (Exception ex)
            {
                Logger.AddLog(ex.Message, eMsgType.Error);
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }

            #endregion
        }

        private void Calibarate()
        {
            Circle_Info 拟合圆 = new Circle_Info();
            int calLength = 0;
            switch (MPointType)
            {
                case PointType.Three:
                {
                    calLength = 3;
                    break;
                }
                case PointType.Nine:
                {
                    calLength = 9;
                    break;
                }
                case PointType.Fourteen:
                {
                    calLength = 14;
                    break;
                }
            }

            if (calLength <= 9)
            {
                List<double> lImageX = new List<double>();
                List<double> lImageY = new List<double>();
                List<double> lRealX = new List<double>();
                List<double> lRealY = new List<double>();
                foreach (var t in NPointCalParams)
                {
                    lImageX.Add(t.ImageX);
                    lImageY.Add(t.ImageY);
                    lRealX.Add(t.RealX);
                    lRealY.Add(t.RealY);
                }

                HOperatorSet.VectorToHomMat2d(new HTuple(lImageY.ToArray()), new HTuple(lImageX.ToArray()),
                    new HTuple(lRealY.ToArray()), new HTuple(lRealX.ToArray()), out mHomMat2DTransl); //平移矩阵
            }
            else
            {
                List<double> lImageX = new List<double>();
                List<double> lImageY = new List<double>();
                List<double> lRealX = new List<double>();
                List<double> lRealY = new List<double>();
                List<double> xfitCir = new List<double>();
                List<double> yfitCir = new List<double>();
                for (int i = 0; i < NPointCalParams.Count; i++)
                {
                    if (i <= 8)
                    {
                        lImageX.Add(NPointCalParams[i].ImageX);
                        lImageY.Add(NPointCalParams[i].ImageY);
                        lRealX.Add(NPointCalParams[i].RealX);
                        lRealY.Add(NPointCalParams[i].RealY);
                    }
                    else
                    {
                        xfitCir.Add(NPointCalParams[i].ImageX);
                        yfitCir.Add(NPointCalParams[i].ImageY);
                    }
                }

                HOperatorSet.VectorToHomMat2d(new HTuple(lImageY.ToArray()), new HTuple(lImageX.ToArray()),
                    new HTuple(lRealY.ToArray()), new HTuple(lRealX.ToArray()), out mHomMat2DTransl);


                Fit.FitCircle(yfitCir.ToArray(), xfitCir.ToArray(), out 拟合圆);
                RotateCenterX = 拟合圆.CenterX.ToFixed();
                RotateCenterY = 拟合圆.CenterY.ToFixed();
            }

            var imageX = NPointCalParams.Take(9).Select(x => x.ImageX).ToArray();
            var imageY = NPointCalParams.Take(9).Select(x => x.ImageY).ToArray();
            var realX = NPointCalParams.Take(9).Select(x => x.RealX).ToArray();
            var realY = NPointCalParams.Take(9).Select(x => x.RealY).ToArray();
            var rms = CalculateRMS(new HHomMat2D(mHomMat2DTransl), imageY, imageX, realY, realX);
            HOperatorSet.HomMat2dToAffinePar(mHomMat2DTransl,
                out var sx, out var sy,
                out var phi, out var theta,
                out var tx, out var ty);
            CalibrateResult = new CalibrateResult
            {
                //像素当量X
                Pixel_X = sx.D.ToFixed(),
                //像素当量Y
                Pixel_Y = sy.D.ToFixed(),
                //旋转角度
                RotationAngle = ((180 / Math.PI) * phi.D).ToFixed(),
                DipAngle = ((180 / Math.PI) * theta.D).ToFixed(), // 偏移角度 (通常为零)
                Tran_X = tx.D.ToFixed(), // X 方向的平移
                Tran_Y = ty.D.ToFixed(), // Y 方向的平移
                RmsError = rms.ToFixed()
            };
            if (ModuleView is NPointCalView view)
            {
                HImage image = new HImage("byte", 3200, 2300);
                view.mWindowH.HobjectToHimage(image);
                image.Dispose(); // 窗口已用拷贝构造持有背景图
                view.mWindowH.ClearWindow();
                Gen.GenCross(out var measCross, NPointCalParams.Take(9).Select(x => x.ImageY).ToArray(),
                    NPointCalParams.Select(x => x.ImageX).Take(9).ToArray(), 10, 45 / (180 / Math.PI));
                view.mWindowH.DispObj(measCross,"red");
                if (MPointType == PointType.Fourteen)
                {
                    Gen.GenCross(out var circleCross, NPointCalParams.Skip(9).Select(x => x.ImageY).Append(RotateCenterX).ToArray(),
                        NPointCalParams.Skip(9).Select(x => x.ImageX).Append(RotateCenterY).ToArray(), 10, 45 / (180 / Math.PI));
                    view.mWindowH.DispObj(circleCross,"green");
                    Gen.GenCircle(out var circleXld, RotateCenterX, RotateCenterY, 拟合圆.Radius);
                    view.mWindowH.DispObj(circleXld,"green");
                }
            }
        }

        #region 抄过来

        /// <summary>点类型：3/9/14</summary>
        private PointType mPointType = PointType.Nine;

        /// <summary>点类型：3/9/14</summary>
        public PointType MPointType
        {
            get => mPointType;
            set => mPointType = value;
        }

        /// <summary>标定:手动/自动 </summary>
        /// <summary>相机:固定/变化 </summary>
        private bool mCamerFix;

        /// <summary>相机:固定/变化 </summary>
        public bool MCamerFix
        {
            get => mCamerFix;
            set => mCamerFix = value;
        }

        /// <summary>输入X</summary>
        private string _InputPixelXLinkText = "数据链接";

        /// <summary>输入X</summary>
        public string InputPixelXLinkText
        {
            get => _InputPixelXLinkText;
            set
            {
                _InputPixelXLinkText = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>输入Y</summary>
        private string _InputPixelYLinkText = "数据链接";

        /// <summary>输入Y</summary>
        public string InputPixelYLinkText
        {
            get => _InputPixelYLinkText;
            set
            {
                _InputPixelYLinkText = value;
                RaisePropertyChanged();
            }
        }

        private string _CurrentIndexLinkText = "数据链接";

        /// <summary>输入X</summary>
        public string CurrentIndexLinkText
        {
            get => _CurrentIndexLinkText;
            set
            {
                _CurrentIndexLinkText = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>输入X</summary>
        private string _InputRealXLinkText = "数据链接";

        /// <summary>输入X</summary>
        public string InputRealXLinkText
        {
            get => _InputRealXLinkText;
            set
            {
                _InputRealXLinkText = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>输入Y</summary>
        private string _InputRealYLintText = "数据链接";

        /// <summary>输入Y</summary>
        public string InputRealYLintText
        {
            get => _InputRealYLintText;
            set
            {
                _InputRealYLintText = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>基准角度</summary>
        private double mBaseAngle;

        /// <summary>基准角度</summary>
        public double MBaseAngle
        {
            get => mBaseAngle;
            set => mBaseAngle = value;
        }

        private bool mAngleNot;

        /// <summary>角度取反</summary>
        public bool MAngleNot
        {
            get => mAngleNot;
            set => mAngleNot = value;
        }

        /// <summary>是否启用旋转中心标定</summary>
        private bool mRotateCentre = true;

        /// <summary>MarkX</summary>
        private double mMarkX = 0.0;

        /// <summary>MarkY</summary>
        private double mMarkY = 0.0;

        /// <summary>旋转角度</summary>
        private double mRotateAngle = 0.0;

        /// <summary>是否自动清空</summary>
        private bool mAutoCleare = false;

        /// <summary>检查标定结果</summary>
        private bool mCheckCalResult = false;

        /// <summary>旋转中心X</summary>
        private double mRotateCenterX;

        public double RotateCenterX
        {
            get => mRotateCenterX;
            set => Set(ref mRotateCenterX, value);
        }


        /// <summary>旋转中心Y</summary>
        private double mRotateCenterY;

        public double RotateCenterY
        {
            get => mRotateCenterY;
            set => Set(ref mRotateCenterY, value);
        }

        ///<summary>相机和X轴的夹角 </summary>
        private double mPhiSingle = 0.0;

        ///<summary>标定RMS</summary>
        private double mCalibRms = 0.0;

        /// <summary>平移矩阵</summary>
        private HTuple mHomMat2DTransl = new HTuple();

        /// <summary>旋转矩阵</summary>
        private HHomMat2D mHomMat2DRotate = new HHomMat2D();

        //坐标集合-序列话也无所谓*****************************************
        /// <summary>像素坐标X</summary>
        public double[] ImageX_S = new double[14];

        /// <summary>像素坐标Y</summary>
        public double[] ImageY_S = new double[14];

        /// <summary>机械坐标X</summary>
        public double[] RobotX_S = new double[14];

        /// <summary>机械坐标Y</summary>
        public double[] RobotY_S = new double[14];

        /// <summary>自动标定计数</summary>
        public int mAutoCalCounter = 0;

        /// <summary>标定自动清零</summary>
        public bool mAutoClear = false;

        /// <summary>标定点信息</summary>
        public List<NPoint> mNPoint = new List<NPoint>();

        private int _CurrentRow;

        public int CurrentRow
        {
            get => _CurrentRow;
            set => _CurrentRow = value;
        }

        private double _testImagex;

        public double testImagex
        {
            get => _testImagex;
            set
            {
                _testImagex = value;
                RaisePropertyChanged();
            }
        }

        private double _testImagey;

        public double testImagey
        {
            get => _testImagey;
            set
            {
                _testImagey = value;
                RaisePropertyChanged();
            }
        }

        private double _testrealx;

        public double testrealx
        {
            get => _testrealx;
            set
            {
                _testrealx = value;
                RaisePropertyChanged();
            }
        }

        private double _testrealy;

        public double testrealy
        {
            get => _testrealy;
            set
            {
                _testrealy = value;
                RaisePropertyChanged();
            }
        }

        private eInputType _InputType = eInputType.字符;

        /// <summary>
        /// 搜索区域源
        /// </summary>
        public eInputType InputType
        {
            get => _InputType;
            set
            {
                _InputType = value;
                RaisePropertyChanged();
            }
        }

        private string _InputStrXYLinkText = "数据连接";

        public string InputStrXYLinkText
        {
            get => _InputStrXYLinkText;
            set
            {
                _InputStrXYLinkText = value;
                RaisePropertyChanged();
            }
        }

        #endregion

        #region Prop

        private string _InputImageLinkText;

        /// <summary>
        /// 输入图像链接文本
        /// </summary>
        public string InputImageLinkText
        {
            get => _InputImageLinkText;
            set => Set(ref _InputImageLinkText, value);
        }

        private ObservableCollection<NPointCalParam> _nPointCalParams = new ObservableCollection<NPointCalParam>();

        public ObservableCollection<NPointCalParam> NPointCalParams
        {
            get => _nPointCalParams ?? (_nPointCalParams = new ObservableCollection<NPointCalParam>());
            set
            {
                _nPointCalParams = value;
                RaisePropertyChanged();
            }
        }

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            if (!(ModuleView is NPointCalView view)) return;
            SetDefaultLink();
            GetDispImage(InputImageLinkText);
            if (DispImage != null && DispImage.IsInitialized())
            {
                // view.mWindowH.Image = DispImage;
            }
        }

        [NonSerialized] private CommandBase _executeCommand;

        public CommandBase ExecuteCommand
        {
            get { return _executeCommand ?? (_executeCommand = new CommandBase(obj => { ExeModule(); })); }
        }

        [NonSerialized] private CommandBase _confirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _confirmCommand ?? (_confirmCommand = new CommandBase(obj =>
                {
                    if (ModuleView is NPointCalView view)
                    {
                        view.Close();
                    }
                }));
            }
        }

        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "InputImageLink":
                    InputImageLinkText = obj.LinkName;
                    break;
                case "ImageX":
                    InputPixelXLinkText = obj.LinkName;
                    break;
                case "ImageY":
                    InputPixelYLinkText = obj.LinkName;
                    break;
                case "RealX":
                    InputRealXLinkText = obj.LinkName;
                    break;
                case "RealY":
                    InputRealYLintText = obj.LinkName;
                    break;
                case "StrRealXY":
                    InputStrXYLinkText = obj.LinkName;
                    break;
                case "CurrentIndex":
                    CurrentIndexLinkText = obj.LinkName;
                    break;
            }
        }

        [NonSerialized] private CommandBase _linkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_linkCommand != null) return _linkCommand;
                //以GUID+类名作为筛选器
                EventMgr.Ins.GetEvent<VarChangedEvent>()
                    .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                _linkCommand = new CommandBase(obj =>
                {
                    eLinkCommand linkCommand = (eLinkCommand)obj;
                    switch (linkCommand)
                    {
                        case eLinkCommand.DispContentLink:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "bool,string,double,int");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},DispContent");
                            break;
                        case eLinkCommand.StatusLink:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "bool");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},StatusLink");
                            break;
                        case eLinkCommand.InputImageLink:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},InputImageLink");
                            break;
                        case eLinkCommand.InputImageX:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},ImageX");
                            break;
                        case eLinkCommand.InputImageY:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},ImageY");
                            break;
                        case eLinkCommand.InputRealX:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},RealX");
                            break;
                        case eLinkCommand.InputRealY:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},RealY");
                            break;
                        case eLinkCommand.InputStr:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "string");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},StrRealXY");
                            break;
                        case eLinkCommand.CurrentIndex:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "int");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CurrentIndex");
                            break;
                    }
                });
                return _linkCommand;
            }
        }

        [NonSerialized] private CommandBase _dataOperateCommand;


        public CommandBase DataOperateCommand
        {
            get
            {
                return _dataOperateCommand ?? (_dataOperateCommand = new CommandBase(obj =>
                {
                    switch (obj)
                    {
                        case "AddRow":
                            NPointCalParams.Add(new NPointCalParam { ID = NPointCalParams.Count + 1 });
                            break;
                        case "DeleteRow":
                            if ((CurrentRow < 0) || (NPointCalParams.Count <= 0)) return;

                            NPointCalParams.RemoveAt(CurrentRow);
                            break;
                        case "WriteToFile":
                        {
                            SaveFileDialog sa = new SaveFileDialog();
                            sa.Filter = "excel文件(*.xlsx)|*.xlsx";
                            if (sa.ShowDialog() == DialogResult.OK)
                            {
                                // 保存成json
                                MiniExcel.SaveAsAsync(sa.FileName, NPointCalParams);
                            }
                        }
                            break;
                        case "LoadFromFile":
                        {
                            OpenFileDialog op = new OpenFileDialog();
                            op.Filter = "xlsx文件(*.xlsx)|*.xlsx";
                            if (op.ShowDialog() == DialogResult.OK)
                            {
                                NPointCalParams =
                                    new ObservableCollection<NPointCalParam>(
                                        MiniExcel.Query<NPointCalParam>(op.FileName));
                            }
                        }
                            break;
                        case "WriteReaultToFile":
                        {
                            SaveFileDialog sa = new SaveFileDialog();
                            sa.Filter = "tup文件|*.tup";
                            if (sa.ShowDialog() == DialogResult.OK)
                            {
                                Calibarate();
                                HTuple hTuple = new HTuple();
                                HOperatorSet.TupleConcat(hTuple, MHomMat2DTransl, out hTuple);
                                HOperatorSet.TupleConcat(hTuple, NPointCalParams[0].RealX, out hTuple);
                                HOperatorSet.TupleConcat(hTuple, NPointCalParams[0].RealY, out hTuple);
                                HOperatorSet.TupleConcat(hTuple, mRotateCenterX, out hTuple);
                                HOperatorSet.TupleConcat(hTuple, mRotateCenterY, out hTuple);

                                HOperatorSet.WriteTuple(hTuple, sa.FileName);
                            }
                        }
                            break;
                        case "Test":
                            Calibarate();
                            HOperatorSet.AffineTransPoint2d(MHomMat2DTransl, testImagey, testImagex, out var Y,
                                out var X);
                            testrealx = X.D;
                            testrealy = Y.D;
                            break;
                        case "Calibrate":
                            Calibarate();
                            break;
                    }
                }));
            }
        }

        public override void AddOutputParams()
        {
            base.AddOutputParams();
            AddOutputParam("MHomMat2DTransl", "Htuple", MHomMat2DTransl);
            AddOutputParam("mRotateCenterX", "double", mRotateCenterX);
            AddOutputParam("mRotateCenterY", "double", mRotateCenterY);
        }

        /// <summary>平移矩阵</summary>
        public HTuple MHomMat2DTransl
        {
            get => mHomMat2DTransl;
            set => mHomMat2DTransl = value;
        }

        [NonSerialized] private CalibrateResult _mCalibrateResult;

        public CalibrateResult CalibrateResult
        {
            get => _mCalibrateResult;
            set => Set(ref _mCalibrateResult, value);
        }


        //计算rms误差
        public static double CalculateRMS(HHomMat2D hom2d, HTuple x_Image, HTuple y_Image, HTuple x_Robot,
            HTuple y_Robot)
        {
            try
            {
                double count = 0;
                for (int i = 0; i < x_Image.Length; i++)
                {
                    double tempX, tempY;
                    tempX = hom2d.HomMat2dInvert().AffineTransPoint2d(x_Robot[i].D, y_Robot[i].D, out tempY);
                    double dis = HMisc.DistancePp(tempY, tempX, y_Image[i], x_Image[i]);
                    count = count + dis * dis;
                }

                double RMS = Math.Sqrt(count / x_Image.Length);
                return RMS;
            }
            catch (Exception ex)
            {
                //  Log.Error(ex.ToString());
                Logger.GetExceptionMsg(ex);
                return -1;
            }
        }

        #endregion
    }

    [Serializable]
    public class NPointCalParam
    {
        public int ID { get; set; }
        public double ImageX { get; set; }
        public double ImageY { get; set; }
        public double RealX { get; set; }
        public double RealY { get; set; }
    }

    public class CalibrateResult : INotifyPropertyChanged
    {
        private double _tranX;

        public double Tran_X
        {
            get => _tranX;
            set
            {
                _tranX = value;
                OnPropertyChanged(nameof(Tran_X));
            }
        }

        private double _tranY;

        public double Tran_Y
        {
            get => _tranY;
            set
            {
                _tranY = value;
                OnPropertyChanged(nameof(Tran_Y));
            }
        }

        private double _rotationAngle;

        public double RotationAngle
        {
            get => _rotationAngle;
            set
            {
                _rotationAngle = value;
                OnPropertyChanged(nameof(RotationAngle));
            }
        }

        private double _pixelX;

        public double Pixel_X
        {
            get => _pixelX;
            set
            {
                _pixelX = value;
                OnPropertyChanged(nameof(Pixel_X));
            }
        }

        private double _pixelY;

        public double Pixel_Y
        {
            get => _pixelY;
            set
            {
                _pixelY = value;
                OnPropertyChanged(nameof(Pixel_Y));
            }
        }

        private double _dipAngle;

        public double DipAngle
        {
            get => _dipAngle;
            set
            {
                _dipAngle = value;
                OnPropertyChanged(nameof(DipAngle));
            }
        }

        private double _rmsError;

        public double RmsError
        {
            get => _rmsError;
            set
            {
                _rmsError = value;
                OnPropertyChanged(nameof(RmsError));
            }
        }

        // private double _rotationCenterX;
        //
        // public double RotationCenterX
        // {
        //     get => _rotationCenterX;
        //     set
        //     {
        //         _rotationCenterX = value;
        //         OnPropertyChanged(nameof(RotationCenterX));
        //     }
        // }
        //
        // private double _rotationCenterY;
        //
        // public double RotationCenterY
        // {
        //     get => _rotationCenterY;
        //     set
        //     {
        //         _rotationCenterY = value;
        //         OnPropertyChanged(nameof(RotationCenterY));
        //     }
        // }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public static class DoubleExtensions
    {
        public static double ToFixed(this double value, int digits = 3)
        {
            return Math.Round(value, digits);
        }
    }
}