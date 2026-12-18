using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using HalconDotNet;
using MahApps.Metro.Controls.Dialogs;
using Microsoft.Win32;
using Plugin.GerberImage.Views;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Attributes;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Core;
using VM.Start.Views.Dock;

namespace Plugin.GerberImage.ViewModels
{
    [Category("文件通讯")]
    [DisplayName("Gerber图像")]
    [ModuleImageName("GerberImage")]
    [Serializable]
    public class GerberImageViewModel : ModuleBase
    {
        private ObservableCollection<string> _fileList = new ObservableCollection<string>();

        public ObservableCollection<string> FileList
        {
            get => _fileList ?? (_fileList = new ObservableCollection<string>());
            set => _fileList = value;
        }
        // 是否单文件渲染

        public bool _isSingleFileRender = true;

        public bool IsSingleFileRender
        {
            get => _isSingleFileRender;
            set => Set(ref _isSingleFileRender, value);
        }


        private bool _isTop = false;

        public bool IsTop
        {
            get => _isTop;
            set => Set(ref _isTop, value);
        }

        private int dpi = 254;

        public int Dpi
        {
            get => dpi==0?254:dpi;
            set => Set(ref dpi, value);
        }

        private string selectedFile = "";

        public string SelectedFile
        {
            get => selectedFile;
            set => Set(ref selectedFile, value, () =>
            {
                var gti = new GerberToImage
                {
                    Dpi = Dpi,
                    RestList = new List<string>() { value }
                };

                var filename = gti.Process(IsTop);
                Bitmap bmp = new Bitmap(filename);
                ImageTool.BitmapToHObject(bmp,out var image);
                HOperatorSet.Rgb1ToGray(image,out var grayImage);
                DispImage = new RImage(grayImage)
                {
                    DispViewID = DispViewID
                };
                DisplayImage(DispImage);
            });
        }


        public override bool ExeModule()
        {
            Stopwatch.Restart();
            if (FileList.Count == 0)
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }
            
            var gti = new GerberToImage
            {    Dpi = Dpi,
                RestList = FileList.ToList()
            };
            if (IsSingleFileRender&&!string.IsNullOrWhiteSpace( SelectedFile))
            {
                gti.RestList = new List<string>() { SelectedFile };
            }
            var filename = gti.Process(IsTop);
            Bitmap bmp = new Bitmap(filename);
            ImageTool.BitmapToHObject(bmp,out var image);
            HOperatorSet.Rgb1ToGray(image,out var grayImage);
            DispImage = new RImage(grayImage)
            {
                DispViewID = DispViewID
            };
            bool res = DisplayImage(DispImage);
            ChangeModuleRunStatus(res ? eRunStatus.OK : eRunStatus.NG);
            AddOutputParam("图像","RImage",DispImage);
            return res;
        }

        private bool DisplayImage(RImage dispImage)
        {
            if (dispImage == null || !dispImage.IsInitialized()) return false;
            VMHWindowControl mWindowH;
            if (ModuleView == null || ModuleView.IsClosed)
            {
                mWindowH = ViewDic.GetView(dispImage.DispViewID);
            }
            else
            {
                mWindowH = ModuleView.mWindowH;
            }
            mWindowH?.HobjectToHimage(DispImage);
            return true;

        }

        #region Commands

        public ICommand AddFileCommand => new CommandBase(o =>
        {
            var ofd = new OpenFileDialog
            {
                Multiselect = true, // 允许多选
                Filter = "Gerber Files (*.drl; *.gko;*.gtl; *.gbo; *.gts)|*.drl;*.gko;*.gtl; *.gbo; *.gts|" +
                         "All Files (*.*)|*.*"
            };

            if (ofd.ShowDialog() == true)
            {
                foreach (string fileName in ofd.FileNames)
                {
                    FileList.Add(fileName);
                }
            }
        });

        public ICommand RemoveFileCommand => new CommandBase(o =>
        {
            if (o == null)
                return;
            if (FileList.Contains(o))
            {
                FileList.Remove(o.ToString());
            }
        });

        public CommandBase ConfirmCommand => new CommandBase((obj) =>
        {
            if (this.ModuleView is GerberImageView view)
            {
                view.Close();
            }
        });

        [NonSerialized] private CommandBase _executeCommand;

        public CommandBase ExecuteCommand
        {
            get { return _executeCommand ?? (_executeCommand = new CommandBase( (obj) =>
            {

                 ExeModule();
          
            })); }
        }

        #endregion
    }
}