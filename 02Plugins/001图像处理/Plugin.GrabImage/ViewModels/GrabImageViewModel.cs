using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using VM.Start.Core;
using VM.Start.Attributes;
using VM.Start.Common.Provide;
using VM.Start.Common.Helper;
using VM.Start.Common.Enums;
using HalconDotNet;
using Plugin.GrabImage.Views;
using System.Collections.ObjectModel;
using System.Drawing;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using Plugin.GrabImage.Model;
using System.IO;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Microsoft.WindowsAPICodePack.Dialogs;
using VM.Start.Views.Dock;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Models;
using VM.Start.ViewModels;
using VM.Start.Events;
using VM.Start.Common;
using EventMgrLib;

namespace Plugin.GrabImage.ViewModels
{
    #region enum
    public enum eLinkCommand
    {
        ExposureTime,
        Gain
    }
    public enum eOperation
    {
        //水平镜像
        HMirror = 0x0001,
        //旋转90°
        Rotate90 = 0x0002,
        //垂直镜像
        VMirror = 0x0004,
        //旋转-90°
        RotateNeg90 = 0x0008,
        //旋转180°
    }
   

    #endregion

    [Category("图像处理")]
    [DisplayName("采集图像")]
    [ModuleImageName("GrabImage")]
    [Serializable]
    public class GrabImageViewModel : ModuleBase
    {
        /// <summary>文件目录模式支持枚举的图像扩展名（大小写不敏感，含 JPEG 的 jpg/jpeg/jfif）</summary>
        private static readonly string[] SupportedImageExtensions =
        {
            ".bmp", ".jpg", ".jpeg", ".jfif", ".png", ".gif", ".tif", ".tiff", ".pcx", ".ico"
        };

        /// <summary>
        /// 从文件读取图像：优先走 Halcon 原生 read_image（原生支持 jpg/jpeg/bmp/png/tif）；
        /// 若 Halcon 读不出（编码特殊/损坏），再用 GDI+ 兜底并把像素格式统一成
        /// ImageTool.BitmapToHObject 支持的 24bpp/8bpp/32bppArgb，避免"列表里有 jpg 但读不出图"。
        /// </summary>
        private static HObject ReadImageFile(string path)
        {
            HObject hObject = null;
            try
            {
                HOperatorSet.ReadImage(out hObject, path);
                if (hObject != null && hObject.IsInitialized())
                {
                    return hObject;
                }
            }
            catch (HalconException)
            {
                hObject?.Dispose();
                hObject = null;
            }

            using (Bitmap bitmap = new Bitmap(path))
            {
                PixelFormat pf = bitmap.PixelFormat;
                if (pf == PixelFormat.Format24bppRgb ||
                    pf == PixelFormat.Format8bppIndexed ||
                    pf == PixelFormat.Format32bppArgb)
                {
                    ImageTool.BitmapToHObject(bitmap, out hObject);
                }
                else
                {
                    // JPEG 可能被解成 32bppRgb / 32bppPArgb / 16bpp 等，先转成受支持的格式
                    PixelFormat target = (pf == PixelFormat.Format32bppRgb || pf == PixelFormat.Format32bppPArgb)
                        ? PixelFormat.Format32bppArgb
                        : PixelFormat.Format24bppRgb;
                    using (Bitmap normalized = new Bitmap(bitmap.Width, bitmap.Height, target))
                    {
                        using (Graphics g = Graphics.FromImage(normalized))
                        {
                            g.DrawImage(bitmap, new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height));
                        }
                        ImageTool.BitmapToHObject(normalized, out hObject);
                    }
                }
            }

            if (hObject == null || !hObject.IsInitialized())
            {
                throw new InvalidOperationException("无法读取图像文件: " + path);
            }
            return hObject;
        }

        public override bool ExeModule()
        {
            Stopwatch.Restart();
            try
            {
                // 旧图由 DispImage setter 统一做安全释放（带全局引用检查），
                // 这里不再手动 Dispose，避免误伤仍被下游模块共享引用的图像。
                DispImage = new RImage(DispViewID);
                switch (ImageSource)
                {
                    case eImageSource.指定图像:
                        if (!File.Exists(ImagePath))
                        {
                            break;
                        }
                        DispImage = new RImage(ReadImageFile(ImagePath)) { DispViewID = DispImage.DispViewID };
                        break;
                    case eImageSource.文件目录:
                        if (ImageNameModels == null || ImageNameModels.Count == 0)
                        {
                            break;
                        }
                        if (IsCyclicRead)
                        {
                            SelectedIndex++;
                            SelectedIndex = SelectedIndex >= ImageNameModels.Count ? 0 : SelectedIndex;
                        }
                        if (File.Exists(ImageNameModels[SelectedIndex].ImagePath))
                        {
                            try
                            {
                                HObject hObject = ReadImageFile(ImageNameModels[SelectedIndex].ImagePath);
                                DispImage= new RImage(ImageOperation(hObject))
                                {
                                    DispViewID = DispViewID
                                };
                            }
                            catch (Exception ex)
                            {
                                Logger.AddLog($"图像读取失败: {ex.Message}", eMsgType.Error);
                            }  
                        }

                        break;
                    case eImageSource.相机采集:
                        if (SelectedCameraModel.Connected)
                        {
                            SelectedCameraModel.ExposeTime = int.Parse(ExposureTime.Value.ToString());
                            SelectedCameraModel.Gain = int.Parse(Gain.Value.ToString());
                            SelectedCameraModel.SetExposureTime(SelectedCameraModel.ExposeTime);
                            SelectedCameraModel.SetGain(SelectedCameraModel.Gain);
                            if (AcquisitionMode == eTrigMode.下降沿)
                            {
                                SelectedCameraModel.TrigMode = eTrigMode.下降沿;
                                SelectedCameraModel.SetTriggerMode(eTrigMode.下降沿);
                            }
                            else if (AcquisitionMode == eTrigMode.上升沿)
                            {
                                SelectedCameraModel.TrigMode = eTrigMode.上升沿;
                                SelectedCameraModel.SetTriggerMode(eTrigMode.上升沿);
                            }
                            else
                            {
                                SelectedCameraModel.TrigMode = eTrigMode.软触发;
                                SelectedCameraModel.SetTriggerMode(eTrigMode.软触发);
                            }
                            SelectedCameraModel.EventWait.Reset();
                            SelectedCameraModel.CaptureImage(false);
                            SelectedCameraModel.EventWait.WaitOne();

                            if (SelectedCameraModel.Image != null && SelectedCameraModel.Image.IsInitialized())
                            {
                                int viewId = DispImage.DispViewID;
                                
                                DispImage = new RImage(ImageOperation(SelectedCameraModel.Image));
                                DispImage.DispViewID = viewId;
                            }
                        }
                        else
                        {
                            Logger.AddLog(ModuleParam.ModuleName + ":" + SelectedCameraModel.CameraNo + "相机未连接!", eMsgType.Warn);
                            //ChangeModuleRunStatus(eRunStatus.NG);
                        }
                        break;
                    default:
                        break;
                }
                if (DispImage != null && DispImage.IsInitialized())
                {
                    // 统一走基类的窗口解析：模块窗口没开/已关闭时回落到主界面【视觉图像】。
                    // 原来这里只判断 ModuleView/IsClosed，窗口关掉后 mWindowH 已是 null，
                    // 导致「点开过采集图像后，运行流程主画面不刷新」。
                    VMHWindowControl mWindowH = ResolveDisplayWindow();
                    if (mWindowH != null)
                    {
                        // 采图是一次新的显示会话：先确保窗口不在「绘制模式」。
                        // 若窗口残留 DrawModel=true，滚轮和左键会被 HWndCtrl 直接丢弃，
                        // 现场表现就是「第一次采图后画面停在放大的一处、怎么滚都不动，
                        // 点适应图片才恢复」（适应图片会强制复位 DrawModel）。
                        try { mWindowH.DrawModel = false; } catch { }
                        // 采图是一次新的显示会话：这一次送图强制按「适应图片」显示
                        // （保持图像宽高比、居中留黑），不沿用上一次的缩放/平移视图，
                        // 也不受「刚滚过滚轮」的 300ms 交互冷却影响。
                        try { mWindowH.WindowH._hWndControl.RequestForceFit(); } catch { }
                        mWindowH.ClearWindow();
                        mWindowH.Image = new HImage(DispImage);
                    }

                    ChangeModuleRunStatus(eRunStatus.OK);
                    return true;
                }
                else
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

            }
            catch (Exception ex)
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                Logger.GetExceptionMsg(ex);
                return false;
            }
        }
        public override void AddOutputParams()
        {
            base.AddOutputParams();
            // 安全写法：必须用 CopyImage() 真正复制像素。
            // 实测 Halcon：new HImage(hobject) / new RImage(hobject) 会与源图像共享像素内存，
            // 采集模块下一帧覆盖缓冲区时，下游模块保存的图（模板图、防干涉裁切图）会跟着变。
            if (DispImage != null && DispImage.IsInitialized())
            {
                var safeCopy = new RImage(DispImage.CopyImage());
                // 2. 强制同步属性
                //    这一步至关重要，把原对象的 ViewID 赋给副本
                safeCopy.DispViewID = DispImage.DispViewID;
                AddOutputParam("图像", "HImage", safeCopy);
            }
            else
            {
                /////////////////////////////////////////////////////////////////////////////////////////
                AddOutputParam("图像", "HImage", DispImage);
            }
        }
        #region Prop
        // 是否在流程末尾刷新显示结果
        private bool _IsShowResult = true;
        public bool IsShowResult
        {
            get => _IsShowResult;
            set => Set(ref _IsShowResult, value);
        }
        
        
        /// <summary>图像索引</summary>
        public int _SelectedIndex = 0;
        public int SelectedIndex
        {
            get => _SelectedIndex;
            set => Set(ref _SelectedIndex, value);
        }

        private bool _IsCyclicRead = true;
        /// <summary>
        /// 循环读取
        /// </summary>
        public bool IsCyclicRead
        {
            get => _IsCyclicRead;
            set => Set(ref _IsCyclicRead, value);
        }
        private string _ImagePath;
        /// <summary>
        /// 图片路径
        /// </summary>
        public string ImagePath
        {
            get => _ImagePath;
            set { _ImagePath = value; RaisePropertyChanged(); }
        }
        private string _FilePath;
        /// <summary>
        /// 图片文件夹路径
        /// </summary>
        public string FilePath
        {
            get => _FilePath;
            set { _FilePath = value; RaisePropertyChanged(); }
        }
        public List<string> CanvasList
        {
            get => base.CanvasList;
            set { base.CanvasList = value; RaisePropertyChanged(); }
        }
        public int DispViewID
        {
            get => base.DispViewID;
            set { base.DispViewID = value; RaisePropertyChanged(); }
        }
        /// <summary>
        /// 采集魔术数据,用来显示列表数据源
        /// </summary>

        [field: NonSerialized]
        public Array AcquisitionModes
        {
            get => Enum.GetValues(typeof(eTrigMode));
            set {; }
        }
        /// <summary>
        /// 当前采集模式
        /// </summary>
        private eTrigMode _AcquisitionMode = eTrigMode.软触发;
        public eTrigMode AcquisitionMode
        {
            get => _AcquisitionMode;
            set
            {
                Set(ref _AcquisitionMode, value, new Action(() =>
                {
                }));
            }
        }
        /// <summary>
        /// 曝光时间
        /// </summary>
        private LinkVarModel _ExposureTime = new LinkVarModel() { Text = "10000" };
        public LinkVarModel ExposureTime
        {
            get => _ExposureTime;
            set { _ExposureTime = value; RaisePropertyChanged(); }
        }

        /// <summary>
        /// 增益
        /// </summary>
        private LinkVarModel _Gain = new LinkVarModel() { Text = "0" };

        public LinkVarModel Gain
        {
            get => _Gain;
            set { _Gain = value; RaisePropertyChanged(); }
        }


        private string _ContentHeader ="文件目录";
        /// <summary>
        /// 内容标题
        /// </summary>
        public string ContentHeader
        {
            get => _ContentHeader;
            set { _ContentHeader = value; RaisePropertyChanged(); }
        }

        private eImageSource _ImageSource = eImageSource.指定图像;
        /// <summary>
        /// 指定图像
        /// </summary>
        public eImageSource ImageSource
        {
            get => _ImageSource;
            set
            {
                Set(ref _ImageSource, value, new Action(() =>
                {
                    switch (_ImageSource)
                    {
                        case eImageSource.指定图像:
                            ContentHeader = "指定图像";
                            break;
                        case eImageSource.文件目录:
                            ContentHeader = "文件目录";
                            break;
                        case eImageSource.相机采集:
                            ContentHeader = "相机采集";
                            break;
                        default:
                            break;
                    }
                }));
            }
        }
        private bool _SpecifiedImage_SelectFile = true;
        /// <summary>
        /// 选择文件
        /// </summary>
        public bool SpecifiedImage_SelectFile
        {
            get => _SpecifiedImage_SelectFile;
            set => Set(ref _SpecifiedImage_SelectFile, value);
        }
        private bool _SpecifiedImage_LinkPath;
        /// <summary>
        /// 链接路径
        /// </summary>
        public bool SpecifiedImage_LinkPath
        {
            get => _SpecifiedImage_LinkPath;
            set => Set(ref _SpecifiedImage_LinkPath, value);
        }
        public ObservableCollection<ImageNameModel> ImageNameModels { get; set; }=new ObservableCollection<ImageNameModel>();
        /// <summary>相机列表</summary>
        [ShallowCopy]
        public ObservableCollection<CameraBase> CameraModels { get; set; } = CameraSetViewModel.Ins.CameraModels;
        [ShallowCopy]
        private CameraBase _SelectedCameraModel = new CameraBase();

        [ShallowCopy]
        public CameraBase SelectedCameraModel
        {
            get => _SelectedCameraModel;
            set { _SelectedCameraModel = value; RaisePropertyChanged(); }
        }

        #endregion

        #region Command
        public override void Loaded()
        {
            base.Loaded();
            var view = ModuleView as GrabImageView;
            view = ModuleView as GrabImageView;
            if (view == null) return;
            if (view.mWindowH == null)
            {
                view.mWindowH = new VMHWindowControl();
                view.winFormHost.Child = view.mWindowH;
            }
        }
        [NonSerialized]
        private CommandBase _ImagePathCommand;
        public CommandBase ImagePathCommand
        {
            get
            {
                return _ImagePathCommand ?? (_ImagePathCommand = new CommandBase((obj) =>
                {
                    Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog
                    {
                        Filter = "图像文件 (*.bmp;*.jpg;*.jpeg;*.jfif;*.png;*.gif;*.tif;*.tiff)|*.bmp;*.jpg;*.jpeg;*.jfif;*.png;*.gif;*.tif;*.tiff|所有文件 (*.*)|*.*"
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        ImagePath = dlg.FileName;
                        ExeModule();
                        if (DispImage == null || !DispImage.IsInitialized()) return;
                        var view = ModuleView as GrabImageView;
                        if (view == null) return;
                        // 换图后同样回到「适应图片」（保持宽高比），不沿用上一张的视图。
                        try { view.mWindowH.WindowH._hWndControl.RequestForceFit(); } catch { }
                        view.mWindowH.Image = DispImage;
                    }
                }));
            }
        }
        [NonSerialized]
        private CommandBase _FilePathCommand;
        public CommandBase FilePathCommand
        {
            get
            {
                return _FilePathCommand ?? (_FilePathCommand = new CommandBase((obj) =>
                {
                    CommonOpenFileDialog dialog = new CommonOpenFileDialog { IsFolderPicker = true };

                    if (dialog.ShowDialog() != CommonFileDialogResult.Ok) return;
                    FilePath = dialog.FileName;
                    // 扩展名大小写不敏感；明确包含 .jpg/.jpeg/.jfif，避免大写 .JPG 或 .jpeg 被漏掉
                    var files = Directory.GetFiles(FilePath, "*.*", SearchOption.AllDirectories)
                        .Where(s => SupportedImageExtensions.Any(ext =>
                            string.Equals(Path.GetExtension(s), ext, StringComparison.OrdinalIgnoreCase)));
                    if (files.Any())
                    {
                        var names = files.ToList();
                        ImageNameModels.Clear();
                        for (int i = 0; i < names.Count; i++)
                        {
                            ImageNameModels.Add(new ImageNameModel()
                            {
                                ID = i + 1, ImagePath = names[i], ImageName = Path.GetFileName(names[i]),
                                IsSelected = true
                            });
                        }

                        DispImage = new RImage(DispViewID);
                        if (ImageNameModels != null && ImageNameModels.Count > 0 &&
                            File.Exists(ImageNameModels[0].ImagePath))
                        {
                            SelectedIndex = 0;
                            DispImage = new RImage(ReadImageFile(ImageNameModels[0].ImagePath))
                            {
                                DispViewID = DispViewID
                            };
                            if (DispImage != null && DispImage.IsInitialized())
                            {
                                var view = ModuleView as GrabImageView;
                                if (view == null) return;
                                view.mWindowH.Image = DispImage;
                            }
                        }

                        if (DispImage != null && DispImage.IsInitialized())
                        {
                            var view = ModuleView as GrabImageView;
                            if (view == null || view.IsClosed)
                            {
                                ViewDic.GetView(DispViewID).Image = DispImage;
                            }

                            ChangeModuleRunStatus(eRunStatus.OK);
                        }
                        else
                        {
                            ChangeModuleRunStatus(eRunStatus.NG);
                        }
                    }
                }));
            }
        }

        [NonSerialized]
        private CommandBase _SpecifiedImage_LinkPathCommand;
        public CommandBase SpecifiedImage_LinkPathCommand
        {
            get
            {
                return _SpecifiedImage_LinkPathCommand ?? (_SpecifiedImage_LinkPathCommand = new CommandBase((obj) =>
                {
                }));
            }
        }
        [NonSerialized]
        private CommandBase _ExecuteCommand;
        public CommandBase ExecuteCommand
        {
            get
            {
                return _ExecuteCommand ?? (_ExecuteCommand = new CommandBase(async (obj) =>
                {
                    await Task.Run(() => ExeModule());
                    var view = ModuleView as GrabImageView;
                    if (view == null) return;
                    if (DispImage != null && DispImage.IsInitialized())
                    {
                        view.mWindowH.Image = DispImage;
                    }
                }));
            }
        }
        [NonSerialized]
        private CommandBase _ConfirmCommand;
        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase((obj) =>
                {
                    var view = this.ModuleView as GrabImageView;
                    if (view != null)
                    {
                        view.Close();
                    }
                }));
            }
        }
        [NonSerialized]
        private CommandBase _PreviewMouseDoubleClick_FilePath;
        public CommandBase PreviewMouseDoubleClick_FilePath
        {
            get
            {
                return _PreviewMouseDoubleClick_FilePath ?? (_PreviewMouseDoubleClick_FilePath = new CommandBase(
                    (obj) =>
                    {
                        DispImage = new RImage(DispViewID);
                        if (File.Exists(ImageNameModels[SelectedIndex].ImagePath))
                        {
                            DispImage = new RImage(ReadImageFile(ImageNameModels[SelectedIndex].ImagePath))
                            {
                                DispViewID = DispViewID
                            };
                            if (DispImage != null && DispImage.IsInitialized())
                            {
                                var view = ModuleView as GrabImageView;
                                if (view == null) return;
                                view.mWindowH.Image = DispImage;
                            }
                        }

                        if (DispImage != null && DispImage.IsInitialized())
                        {
                            var view = ModuleView as GrabImageView;
                            if (view == null || view.IsClosed)
                            {
                                ViewDic.GetView(DispViewID).Image = DispImage;
                            }

                            ChangeModuleRunStatus(eRunStatus.OK);
                        }
                        else
                        {
                            ChangeModuleRunStatus(eRunStatus.NG);
                        }
                    }));
            }
        }
        [NonSerialized]
        private CommandBase _LinkCommand;
        public CommandBase LinkCommand
        {
            get
            {
                if (_LinkCommand != null) return _LinkCommand;
                //以GUID+类名作为筛选器
                EventMgr.Ins.GetEvent<VarChangedEvent>().Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                _LinkCommand = new CommandBase((obj) =>
                {
                    eLinkCommand linkCommand = (eLinkCommand)obj;
                    switch (linkCommand)
                    {
                        case eLinkCommand.ExposureTime:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "int");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},ExposureTimeLink");
                            break;
                        case eLinkCommand.Gain:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "int");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},GainLink");
                            break;
                        default:
                            break;
                    }

                });
                return _LinkCommand;
            }
        }
        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "ExposureTimeLink":
                    ExposureTime.Text= obj.LinkName;
                    break;
                case "GainLink":
                    Gain.Text = obj.LinkName;
                    break;
                default:
                    break;
            }
        }

        private short OperationWord=0;
       

        [NonSerialized]
        private CommandBase _operationCommand;

        public CommandBase OperationCommand
        {
            get
            {
                return _operationCommand ?? (_operationCommand = new CommandBase((obj) =>
                { 
                    // 多OperationWord 进行叠加
                    var operation = (eOperation)obj;
                    // 对OperationWord flag 进行取反
                    OperationWord = (short)(OperationWord ^ (short)operation);
                }));
            }
        }

        private HObject ImageOperation(HObject transformedImage)
        {
            if ((OperationWord & (short)eOperation.HMirror) > 0)
            {
                HOperatorSet.MirrorImage(transformedImage, out transformedImage, "row");
            }
            if ((OperationWord & (short)eOperation.VMirror) > 0)
            {
                HOperatorSet.MirrorImage(transformedImage, out transformedImage, "column");
            }
            if ((OperationWord & (short)eOperation.Rotate90) > 0)
            {
                HOperatorSet.RotateImage(transformedImage, out transformedImage, 90, "nearest_neighbor");
            }
            if ((OperationWord & (short)eOperation.RotateNeg90) > 0)
            {
                HOperatorSet.RotateImage(transformedImage, out transformedImage, -90, "nearest_neighbor");
            }
            return transformedImage;
        }
        #endregion
        
        [OnDeserialized]
        public void OnDeserialized(StreamingContext context)
        {
            EventMgr.Ins.GetEvent<ProjDoneEvent>().Subscribe((o) =>
            {
                if (o.Equals(this.Prj.ProjectInfo))
                {
                    WindowH?.WindowH?._hWndControl?.Repaint();
                }
            });
        }


    }



}
