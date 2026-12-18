using EventMgrLib;
using Plugin.SaveImage.Views;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Helper;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.ViewModels;
using Microsoft.WindowsAPICodePack.Dialogs;
using VM.Start.Models;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using System.IO;
using HalconDotNet;
using VM.Halcon;
using VM.Start.PersistentData;
using VM.Start.Views.Dock;
using VM.Start.Services;

namespace Plugin.SaveImage.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        InputImageLink,
        PictureName
    }

    public enum eSaveShape
    {
        原图,
        截图,
        全部
    }

    #endregion

    [Category("图像处理")]
    [DisplayName("存储图像")]
    [ModuleImageName("SaveImage")]
    [Serializable]
    public class SaveImageViewModel : ModuleBase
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
            try
            {
                if (string.IsNullOrEmpty(InputImageLinkText))
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                GetDispImage(InputImageLinkText);

                if (DispImage == null || !DispImage.IsInitialized() || string.IsNullOrEmpty(FilePath))
                {
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                // IsInitialized() 只判断 Halcon 对象句柄非空，装的是 region / XLD 也能通过。
                // 那种对象没有灰度值，后面 get_image_type 会抛 HALCON error #9003
                // 「Undefined gray values」，现场表现为弹「程序异常」。这里提前识别并写清原因。
                if (!IsRealImage(DispImage, out string objClass, out int objCount))
                {
                    Logger.AddLog(
                        $"保存图片失败：输入不是有效图像。链接[{InputImageLinkText}] 实际对象数={objCount}，对象类型={objClass}。" +
                        "请确认该链接指向的是图像输出（而不是区域/轮廓变量），或上游模块本帧是否执行失败。",
                        eMsgType.Warn
                    );
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                EnsureDirectoryExists(FilePath);
                string imageDir = CreateImageDirectory();
                string imageName = GenerateImageName(imageDir);

                imageName = SanitizePath(imageName);

                if (!IsValidPath(imageName))
                {
                    Logger.AddLog($"图片保存路径不合规: {imageName}", eMsgType.Warn);
                    ChangeModuleRunStatus(eRunStatus.NG);
                    return false;
                }

                SaveImage(imageName);

                //********************************************************************
                if (!string.IsNullOrEmpty(SaveDay.ToString()))
                {
                    RemovImage(FilePath, SaveDay);
                }
                //********************************************************************

                ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }
            catch (Exception ex)
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                Logger.GetExceptionMsg(ex);
                return false;
            }
        }

        /// <summary>
        /// 判断 Halcon 对象是不是"真有灰度值"的图像。
        /// HObject.IsInitialized() 只看句柄是否为空，region / XLD 同样返回 true，
        /// 但它们没有灰度值，get_image_type / write_image 都会失败（#9003）。
        /// </summary>
        private static bool IsRealImage(HObject obj, out string objClass, out int objCount)
        {
            objClass = "未知";
            objCount = 0;
            if (obj == null) return false;
            try
            {
                HTuple count;
                HOperatorSet.CountObj(obj, out count);
                if (count.Length > 0) objCount = count[0].I;

                HTuple cls;
                HOperatorSet.GetObjClass(obj, out cls);
                if (cls.Length > 0) objClass = cls[0].S;

                return objCount == 1 && objClass == "image";
            }
            catch
            {
                return false;
            }
        }

        private string SanitizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return path;

            // 分离目录和文件名
            string dirPath = Path.GetDirectoryName(path);
            string fileName = Path.GetFileName(path);

            // 替换文件名中的非法字符为下划线
            char[] invalidFileChars = Path.GetInvalidFileNameChars();
            foreach (char c in invalidFileChars)
            {
                fileName = fileName.Replace(c, '_');
            }

            // 如果目录路径不为空，组合返回
            if (!string.IsNullOrEmpty(dirPath))
            {
                return Path.Combine(dirPath, fileName);
            }

            return fileName;
        }

        private bool IsValidPath(string path)
        {
            try
            {
                // 检查路径是否为空
                if (string.IsNullOrWhiteSpace(path))
                    return false;

                // 检查路径长度（Windows 最大路径长度 260）
                if (path.Length > 260)
                    return false;

                // 检查文件名是否包含非法字符
                string fileName = Path.GetFileName(path);
                char[] invalidChars = Path.GetInvalidFileNameChars();
                if (fileName.IndexOfAny(invalidChars) >= 0)
                    return false;

                // 检查目录路径是否包含非法字符
                string dirPath = Path.GetDirectoryName(path);
                char[] invalidPathChars = Path.GetInvalidPathChars();
                if (!string.IsNullOrEmpty(dirPath) && dirPath.IndexOfAny(invalidPathChars) >= 0)
                    return false;

                return true;
            }
            catch
            {
                return false;
            }
        }

        private void EnsureDirectoryExists(string path)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        }

        private string CreateImageDirectory()
        {
            string dir = FilePath + "\\" + DateTime.Now.ToString("yyyyMMdd");
            EnsureDirectoryExists(dir);
            return dir;
        }

        private string GenerateImageName(string imageDir)
        {
            // 获取解决方案文件名（不含扩展名）
            string solutionName = Path.GetFileNameWithoutExtension(SystemConfig.Ins.SolutionPathText);
            EnsureDirectoryExists(Path.Combine(imageDir, solutionName));
            if (ImageNameTime)
            {
                return Path.Combine(imageDir, solutionName, $"{DateTime.Now:HHmmss}.{ImageStytleList[SelectedIndex]}");
            }
            // 获取文件名 不包含后缀 和 文件夹
            string linkName = GetLinkValue(PicName)?.ToString() ?? "1";
            return Path.Combine(imageDir, solutionName, $"{linkName}.{ImageStytleList[SelectedIndex]}");
        }

        private void SaveImage(string imageName)
        {
            string ext = ImageStytleList[SelectedIndex];
            // jpg 只是文件扩展名，Halcon 写入必须用 jpeg 格式名
            string halconFormat = GetHalconFormat(ext);

            // JPEG 只支持 byte 图像；相机若为 uint2/int4 等类型先转成 byte，避免写入报错
            HObject imageToWrite = DispImage;
            if (halconFormat == "jpeg")
            {
                // 即使前面做过校验，这里也不让算子异常直接冒出去（多线程下图像可能刚好被替换）：
                // get_image_type 对 region/空对象抛 #9003 / #4056，包一层转成可读错误。
                HTuple imgType;
                try
                {
                    HOperatorSet.GetImageType(DispImage, out imgType);
                }
                catch (HalconException ex)
                {
                    throw new InvalidOperationException(
                        $"读取图像类型失败（链接={InputImageLinkText}）：{ex.GetErrorMessage()}。该对象可能不是图像（区域/轮廓），或已被上游模块释放。", ex);
                }
                if (imgType.ToString() != "byte")
                {
                    HOperatorSet.ConvertImageType(DispImage, out imageToWrite, "byte");
                }
            }

            switch (SelectedSaveType)
            {
                case eSaveShape.原图:
                    HOperatorSet.WriteImage(imageToWrite, halconFormat, 0, imageName);
                    break;
                case eSaveShape.截图:
                    imageName = imageName.Replace("." + ext, "_dump." + ext);
                    DumpWindow(imageName);
                    break;
                case eSaveShape.全部:
                    var dumpImage = imageName.Replace("." + ext, "_dump." + ext);
                    DumpWindow(dumpImage);
                    HOperatorSet.WriteImage(imageToWrite, halconFormat, 0, imageName);
                    break;
            }

            if (!object.ReferenceEquals(imageToWrite, DispImage))
            {
                imageToWrite.Dispose();
            }
        }

        private void DumpWindow(string imageName)
        {
            VMHWindowControl window = ViewDic.GetView(DispImage.DispViewID);
            HWindow hWindow = new HWindow();
            DispImage.GetImagePointer1(out string type, out int width, out int height);
            hWindow.OpenWindow(0, 0, width, height, 0, "transparent", "");
            hWindow.SetPart(0, 0, height - 1, width - 1);
            window.WindowH._hWndControl.Repaint(hWindow);
            HOperatorSet.DumpWindow(hWindow, GetHalconFormat(ImageStytleList[SelectedIndex]), imageName);
            hWindow.CloseWindow();
            hWindow.Dispose();
        }

        public override void AddOutputParams()
        {
        }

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

        private eSaveShape _SelectedSaveType = eSaveShape.原图;

        /// <summary>
        /// 保存类型
        /// </summary>
        public eSaveShape SelectedSaveType
        {
            get => _SelectedSaveType;
            set { Set(ref _SelectedSaveType, value, new Action(() => { })); }
        }

        private string _FilePath = @"D:\保存图片";

        /// <summary>
        /// 图片文件夹路径
        /// </summary>
        public string FilePath
        {
            get => _FilePath;
            set
            {
                _FilePath = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>
        /// 界面可选的保存格式（同时作为文件扩展名）。在末尾追加 jpg，保证老方案里已保存的 SelectedIndex 不变。
        /// </summary>
        public List<string> ImageStytleList { get; set; } = new List<string>() { "bmp", "jpeg", "png", "tiff", "jpg" };

        /// <summary>
        /// Halcon 的 write_image / dump_window 不认 "jpg" 格式名，只认 "jpeg"；
        /// 所以扩展名用 .jpg，写入时格式名映射为 jpeg。
        /// </summary>
        private static string GetHalconFormat(string ext)
        {
            if (string.Equals(ext, "jpg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, "jpeg", StringComparison.OrdinalIgnoreCase))
            {
                return "jpeg";
            }
            return ext;
        }

        /// <summary>图像类型索引</summary>
        public int SelectedIndex { get; set; }

        public int _SaveDay = 3;
        //******************************************************************************
        public int SaveDay
        {
            get => _SaveDay;
            set => Set(ref _SaveDay, value);
        }
        //******************************************************************************

        private LinkVarModel _PicName = new LinkVarModel() { Text = "1" };

        /// <summary>
        /// 图片名称
        /// </summary>
        public LinkVarModel PicName
        {
            get => _PicName;
            set
            {
                _PicName = value;
                RaisePropertyChanged();
            }
        }

        private bool _ImageNameTime = true;

        /// <summary>
        /// 以当前时间命名
        /// </summary>
        public bool ImageNameTime
        {
            get => _ImageNameTime;
            set => Set(ref _ImageNameTime, value);
        }

        [NonSerialized]
        private DateTime _LastCleanupDate = DateTime.MinValue;

        private DateTime LastCleanupDate
        {
            get => _LastCleanupDate;
            set => _LastCleanupDate = value;
        }

        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            var view = ModuleView as SaveImageView;
            if (view != null)
            {
                ClosedView = true;
                if (string.IsNullOrEmpty(InputImageLinkText))
                    SetDefaultLink();
            }
        }

        [NonSerialized] private CommandBase _ExecuteCommand;

        public CommandBase ExecuteCommand
        {
            get { return _ExecuteCommand ?? (_ExecuteCommand = new CommandBase((obj) => { ExeModule(); })); }
        }

        [NonSerialized] private CommandBase _ConfirmCommand;

        public CommandBase ConfirmCommand
        {
            get
            {
                return _ConfirmCommand ?? (_ConfirmCommand = new CommandBase((obj) =>
                {
                    var view = ModuleView as SaveImageView;
                    if (view != null)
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
                case "PictureName":
                    PicName.Text = obj.LinkName;
                    break;
            }
        }

        [NonSerialized] private CommandBase _LinkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_LinkCommand == null)
                {
                    EventMgr.Ins.GetEvent<VarChangedEvent>()
                        .Subscribe(OnVarChanged, o => o.SendName.StartsWith($"{ModuleGuid}"));
                    _LinkCommand = new CommandBase((obj) =>
                    {
                        eLinkCommand linkCommand = (eLinkCommand)obj;
                        switch (linkCommand)
                        {
                            case eLinkCommand.InputImageLink:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "HImage");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},InputImageLink");
                                break;
                            case eLinkCommand.PictureName:
                                CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules, "string");
                                EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},PictureName");
                                break;
                        }
                    });
                }
                return _LinkCommand;
            }
        }

        [NonSerialized] private CommandBase _FilePathCommand;

        public CommandBase FilePathCommand
        {
            get
            {
                if (_FilePathCommand == null)
                {
                    _FilePathCommand = new CommandBase((obj) =>
                    {
                        CommonOpenFileDialog dialog = new CommonOpenFileDialog { IsFolderPicker = true };
                        if (dialog.ShowDialog() == CommonFileDialogResult.Ok)
                        {
                            FilePath = dialog.FileName;
                        }
                    });
                }
                return _FilePathCommand;
            }
        }

        #endregion

        #region Method

        /// <summary>
        /// 删除过期图片，每天执行一次
        /// </summary>
        public void RemovImage(string dir, int saveDays)
        {
            Task.Run(() =>
            {
                try
                {
                    if (string.IsNullOrEmpty(dir) || dir.Length <= 5)
                        return;

                    if (!Directory.Exists(dir) || saveDays < 1)
                        return;

                    var today = DateTime.Now.Date;

                    if (LastCleanupDate.Date >= today)
                        return;

                    LastCleanupDate = today;

                    Logger.AddLog(
                        $"流程[{Solution.Ins.GetProjectById(ModuleParam.ProjectID).ProjectInfo.ProcessName}]执行[{ModuleParam.ModuleName}]模块删除过期图片开始",
                        eMsgType.Info);

                    int deletedCount = 0;
                    var cutoffDate = today.AddDays(-saveDays);

                    foreach (var entry in Directory.GetFileSystemEntries(dir))
                    {
                        try
                        {
                            var creationTime = File.GetCreationTime(entry);
                            if (creationTime.Date < cutoffDate)
                            {
                                var fileInfo = new FileInfo(entry);
                                if (fileInfo.Exists)
                                {
                                    fileInfo.Attributes = FileAttributes.Normal;
                                }

                                if (Directory.Exists(entry))
                                {
                                    Directory.Delete(entry, true);
                                }
                                else if (File.Exists(entry))
                                {
                                    File.Delete(entry);
                                }
                                deletedCount++;
                            }
                        }

                        catch (Exception ex)
                        {
                            Logger.AddLog($"删除文件失败: {entry}, 错误: {ex.Message}", eMsgType.Warn);
                        }
                    }

                    Logger.AddLog(
                        $"流程[{Solution.Ins.GetProjectById(ModuleParam.ProjectID).ProjectInfo.ProcessName}]执行[{ModuleParam.ModuleName}]模块删除过期图片完成，删除{deletedCount}项",
                        eMsgType.Success);
                }
                catch (Exception ex)
                {
                    Logger.AddLog(
                        $"流程[{Solution.Ins.GetProjectById(ModuleParam.ProjectID).ProjectInfo.ProcessName}]执行[{ModuleParam.ModuleName}]模块删除图片失败: {ex.Message}",
                        eMsgType.Warn);
                }
            });
        }

        #endregion
    }
}