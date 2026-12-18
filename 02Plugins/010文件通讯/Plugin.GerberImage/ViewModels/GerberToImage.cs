using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using GerberLibrary;
using GerberLibrary.Core;

namespace Plugin.GerberImage.ViewModels
{
    public class GerberToImage
    {
        public List<string> RestList { get; set; } = new List<string>();

        public bool Xray { get; set; } = false;

        public bool Normal { get; set; } = true;

        public string PcbColor { get; set; } = "green";

        public string SilkColor { get; set; } = "white";

        public string TraceColor { get; set; } = "auto";

        public string CopperColor { get; set; } = "gold";
        
        

        public int Dpi
        {
            get => _dpi;
            set => _dpi = value;
        }

        int _dpi = 254;

        public string Process(bool isTop)
        {
            Gerber.SaveIntermediateImages = false;
            Gerber.ShowProgress = true;

            if (RestList.Count() == 1 && File.Exists(RestList[0]) && Path.GetExtension(RestList[0]).ToLower() != ".zip")
            {
                //  Gerber.WriteSanitized = true;
                Gerber.ExtremelyVerbose = false;
                //Gerber.Verbose = true;
                Gerber.ThrowExceptions = true;
                Gerber.WaitForKey = true;
                Gerber.ShowProgress = true;
                CreateImageForSingleFile(new StandardConsoleLog(), RestList[0], Color.Black, Color.White, Dpi);
                return RestList[0] + "_render.png";
            }

            GerberImageCreator GIC = new GerberImageCreator();
            string targetFileBaseName = "";
            if (RestList.Any()) targetFileBaseName = RestList[0];

            List<String> FileList = new List<string>();

            foreach (var a in RestList)
            {
                if (Directory.Exists(a))
                {
                    FileList.AddRange(Directory.GetFiles(a, "*.*"));
                }
                else
                {
                    if (File.Exists(a))
                    {
                        FileList.Add(a);
                    }
                }
            }

            for (var i = 0; i < FileList.Count; i++)
            {
                if (FileList[i][FileList[i].Count() - 1] == '\\')
                {
                    FileList[i] = Path.GetDirectoryName(FileList[i]);
                }
            }

            GIC.AddBoardsToSet(FileList, new StandardConsoleLog(), true);
            BoardRenderColorSet colors = new BoardRenderColorSet();

            if (PcbColor == "") PcbColor = "black";
            colors.SetupColors(PcbColor, SilkColor, TraceColor, CopperColor);
            GIC.SetColors(colors);
            switch (isTop)
            {
                case true:
                    GIC. DrawToFile(targetFileBaseName, BoardSide.Top, Dpi, false, new StandardConsoleLog());
                    return targetFileBaseName + "_Combined_Top.png";
                default:
                    GIC. DrawToFile(targetFileBaseName, BoardSide.Bottom, Dpi, false, new StandardConsoleLog());
                    // GIC.WriteImageFiles(TargetFileBaseName, Dpi, false, Xray, Normal, );
                    return targetFileBaseName + "_Combined_Bottom.png";
            }
            

        }

        private void CreateImageForSingleFile(ProgressLog log, string arg, Color Foreground, Color Background,
            float dpi = 1000)
        {
            if (arg.ToLower().EndsWith(".png") == true) return;
            GerberImageCreator.AA = false;
            //Gerber.Verbose = true;
            if (Gerber.ThrowExceptions)
            {
                Gerber.SaveGerberFileToImageUnsafe(log, arg, arg + "_render.png", dpi, Foreground, Background);
            }
            else
            {
                Gerber.SaveGerberFileToImage(log, arg, arg + "_render.png", dpi, Foreground, Background);
            }

            if (Gerber.SaveDebugImageOutput)
            {
                Gerber.SaveDebugImage(arg, arg + "_debugviz.png", dpi, Foreground, Background,
                    new StandardConsoleLog());
            }
        }
    }
}