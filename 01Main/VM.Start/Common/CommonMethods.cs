using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VM.Start.Dialogs.Views;
using VM.Start.Localization;
using System.Windows.Forms;
using VM.Start.Models;
using System.Windows.Media.Imaging;
using Microsoft.VisualBasic.Logging;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Services;
using VM.Start.Core;
using VM.Start.ViewModels;

namespace VM.Start.Common
{
    public class CommonMethods
    {
        #region Prop

        /// <summary>
        /// 机器控制和状态类
        /// </summary>
        public static MachineModel Mach = new MachineModel();

        public static bool[,] Input = new bool[8, 16];
        public static bool[,] Output = new bool[8, 16];
        public static short[] AI = new short[32];
        public static short[] AO = new short[32];

        //输出强制
        public static bool ForceOutput = false;

        #endregion

        #region 软件退出

        /// <summary>
        /// 软件退出
        /// </summary>
        public static void Exit(bool isDispCloseView = true)
        {
            if (isDispCloseView)
            {
                LoadingView.Ins.LoadingShow(Resource.SoftwareIsExiting);
            }

            Task.Run(async () =>
            {
                if (CameraSetViewModel.Ins.CameraModels != null)
                {
                    foreach (CameraBase mCameras in CameraSetViewModel.Ins.CameraModels)
                    {
                        mCameras.DisConnectDev();
                    }
                }

                await Task.Delay(3000);
                NLog.LogManager.Shutdown();
                Environment.Exit(0);
            });
        }

        #endregion

        #region 获取指定目录下的所有文件名

        /// <summary>
        /// 获取指定目录下的所有文件名
        /// </summary>
        /// <param name="path"></param>
        /// <param name="extension"></param>
        /// <returns></returns>
        public static ObservableCollection<string> GetFilesName(
            string path,
            string extension = "*.rep"
        )
        {
            ObservableCollection<string> FilesName = new ObservableCollection<string>();
            DirectoryInfo folder = new DirectoryInfo(path);

            foreach (FileInfo file in folder.GetFiles("*.rep"))
            {
                FilesName.Add(file.Name);
            }

            return FilesName;
        }

        #endregion

        #region RGB转int

        /// <summary>
        /// RGB转int
        /// </summary>
        /// <param name="color"></param>
        /// <returns></returns>
        public static int RgbToInt(System.Windows.Media.Color color)
        {
            return (int)(((int)color.B << 16) | (ushort)(((ushort)color.G << 8) | color.R));
        }

        /// <summary>
        /// int转RGB
        /// </summary>
        /// <param name="color"></param>
        /// <returns></returns>
        public static System.Windows.Media.Color IntToRGB(int color)
        {
            int r = 0xFF & color;
            int g = 0xFF00 & color;
            g >>= 8;
            int b = 0xFF0000 & color;
            b >>= 16;
            return System.Windows.Media.Color.FromRgb((byte)r, (byte)g, (byte)b);
        }

        #endregion

        #region 用户登陆

        /// <summary>
        /// 用户登陆
        /// </summary>
        public static bool UserLogin()
        {
            LoginView.Ins.ShowDialog();
            if (LoginView.Ins.DialogResult != true)
            {
                if (LoginView.LoginFlag == false)
                {
                    Exit(false);
                    return false;
                }
            }

            return true;
        }

        #endregion

        #region 全屏截图

        static Bitmap image = new Bitmap(
            Screen.PrimaryScreen.Bounds.Width,
            Screen.PrimaryScreen.Bounds.Height
        );

        public static Image ScreenCapture()
        {
            //Bitmap image = new Bitmap(DispViewID.PrimaryScreen.Bounds.Width, DispViewID.PrimaryScreen.Bounds.Height);
            Graphics imgGraphics = Graphics.FromImage(image);
            //设置截屏区域
            imgGraphics.CopyFromScreen(
                0,
                0,
                0,
                0,
                new System.Drawing.Size(
                    Screen.PrimaryScreen.Bounds.Width,
                    Screen.PrimaryScreen.Bounds.Height
                )
            );
            return image;
        }

        #endregion

        #region 模拟量数值转化

        public static double AnalogInputTranslate(
            int analogMaxValue,
            int analogMinValue,
            uint analogPV,
            double outMaxValue,
            double outMinValue
        )
        {
            double outValue = 0;
            if (analogPV <= analogMinValue)
            {
                analogPV = (uint)analogMinValue;
            }
            else if (analogPV >= analogMaxValue)
            {
                analogPV = (uint)analogMaxValue;
            }

            outValue =
                outMinValue
                + (analogPV - analogMinValue)
                * (outMaxValue - outMinValue)
                / (analogMaxValue - analogMinValue);
            return outValue;
        }

        public static short AnalogOutputTranslate(
            short analogMaxValue,
            short analogMinValue,
            double inMaxValue,
            double inMinValue,
            double analogSV
        )
        {
            short outValue = 0;
            if (analogSV > inMaxValue)
            {
                analogSV = inMaxValue;
            }

            if (analogSV < inMinValue)
            {
                analogSV = inMinValue;
            }

            if (analogSV <= inMinValue)
            {
                analogSV = inMinValue;
            }
            else if (analogSV >= inMaxValue)
            {
                analogSV = inMaxValue;
            }

            outValue = (short)(
                (short)inMinValue
                + (short)(
                    (analogSV - inMinValue)
                    * (analogMaxValue - analogMinValue)
                    / (inMaxValue - inMinValue)
                )
            );
            return outValue;
        }

        #endregion

        #region 设置/读取 字节某一位的值

        /// <summary>
        /// 设置字节某一位的值(将该位设置成0或1)
        /// </summary>
        /// <param name="data">要设置的字节byte</param>
        /// <param name="index">要设置的位， 值从低到高为 1-8</param>
        /// <param name="flag">要设置的值 true(1) / false(0)</param>
        /// <returns></returns>
        public static byte SetBitValue(byte data, int index, bool flag)
        {
            if (index > 8 || index < 1)
                throw new ArgumentOutOfRangeException();
            int v = index < 2 ? index : (2 << (index - 2));
            return flag ? (byte)(data | v) : (byte)(data & ~v);
        }

        public static ushort SetBitValue(ushort data, int index, bool flag)
        {
            if (index > 16 || index < 1)
                throw new ArgumentOutOfRangeException();
            int v = index < 2 ? index : (2 << (index - 2));
            return flag ? (ushort)(data | v) : (ushort)(data & ~v);
        }

        /// <summary>
        /// 读取字节某一位的值
        /// </summary>
        /// <param name="data">要读取的字节byte</param>
        /// <param name="index">要读取的位， 值从低到高为 1-8</param>
        /// <returns></returns>
        public static bool GetBitValue(byte data, int index)
        {
            if (index > 8 || index < 1)
                throw new ArgumentOutOfRangeException();
            int v = index == 1 ? 1 : 2 << (index - 2);
            return ((data & v) != 0);
        }

        public static bool GetBitValue(ushort data, int index)
        {
            if (index > 16 || index < 1)
                throw new ArgumentOutOfRangeException();
            int v = index == 1 ? 1 : 2 << (index - 2);
            return ((data & v) != 0);
        }

         static object _glocker = new object();

        public static object GetObject(string linkName, int decimalPlaces = 3)
        {
            if (string.IsNullOrEmpty(linkName))
            {
                return null;
            }

            lock (_glocker)
            {
                VarModel varModel = null;
                var strAry = linkName.Split('.');
                if (strAry.Length != 3) return null;

                if (strAry[1] == "全局变量")
                    varModel = Solution.Ins.SysVar.FirstOrDefault(o => o.Name == strAry[2]);
                else
                {
                  var dic=  Solution.Ins.ProjectList
                        .FirstOrDefault(o => o.ProjectInfo.ProcessName == strAry[0].Replace("&", ""))
                        ?.OutputMap;
                    if (dic== null)
                    { Logger.AddLog(strAry[0] + "变量不存在", eMsgType.Error); }
                    if(dic.ContainsKey(strAry[1])==false)
                    { Logger.AddLog(strAry[1] + "变量不存在", eMsgType.Error); }
                    if (dic!=null&& dic.ContainsKey(strAry[1]))
                      {
                          varModel = dic[strAry[1]].Values.FirstOrDefault(o => o.Name == strAry[2]);
                        if (varModel == null)
                        { Logger.AddLog(strAry[2] + "变量不存在", eMsgType.Error); }
                    }
                     
                }

                if (varModel == null)
                {
                    Logger.AddLog(linkName + "变量不存在",eMsgType.Error);
                    return null;
                }
            

                Type type = varModel.Value.GetType();
                if (type == typeof(double)|| type == typeof(float))
                {
                    return Math.Round(Convert.ToDouble(varModel.Value), decimalPlaces);
                }

                if (type == typeof(short) || type == typeof(int) || type == typeof(string))
                {
                    return varModel.Value;
                }

                return varModel.Value;
            }
        }

        public static void SetObject(string linkName, string value)
        {
            if (string.IsNullOrEmpty(linkName)) return;

            string[] strAry = linkName.Split('.');
            if (strAry.Length != 3) return;

            VarModel varModel = strAry[1] == "全局变量"
                ? Solution.Ins.SysVar.FirstOrDefault(o => o.Name == strAry[2])
                : Solution.Ins.ProjectList
                    .FirstOrDefault(o => o.ProjectInfo.ProcessName == strAry[0])
                    ?.OutputMap[strAry[1]].Values.FirstOrDefault(o => o.Name == strAry[2]);

            if (varModel == null) return;

            Type type = varModel.Value.GetType();
            switch (type.Name)
            {
                case "Double":
                    varModel.Value = Convert.ToDouble(value);
                    break;
                case "Short":
                    varModel.Value = Convert.ToInt16(value);
                    break;
                case "Int32":
                    varModel.Value = Convert.ToInt32(value);
                    break;
                case "String":
                    varModel.Value = value;
                    break;
                default:
                    varModel.Value = value;
                    break;
            }
        }

        public static void SetBool(string linkName, bool value)
        {
            if (!string.IsNullOrEmpty(linkName))
            {
                string[] strAry = linkName.Split(new char[] { '.' });
                if (strAry.Length == 3)
                {
                    if (strAry[1] == "全局变量")
                    {
                        VarModel varModel = (
                            from o in Solution.Ins.SysVar
                            where o.Name == strAry[2]
                            select o
                        ).FirstOrDefault<VarModel>();
                        if (varModel != null)
                        {
                            varModel.Value = value;
                        }
                    }
                    else
                    {
                        Project project = (
                            from o in Solution.Ins.ProjectList
                            where o.ProjectInfo.ProcessName == strAry[0]
                            select o
                        ).FirstOrDefault<Project>();
                        if (project != null && project.OutputMap.ContainsKey(strAry[1]))
                        {
                            VarModel varModel2 = (
                                from o in project.OutputMap[strAry[1]].Values
                                where o.Name == strAry[2]
                                select o
                            ).FirstOrDefault<VarModel>();
                            if (varModel2 != null)
                            {
                                varModel2.Value = value;
                            }
                        }
                    }
                }
            }
        }

        public static bool GetBool(string linkName)
        {
            if (string.IsNullOrEmpty(linkName)) return false;

            var strAry = linkName.Split('.');
            if (strAry.Length != 3) return false;

            VarModel varModel = strAry[1] == "全局变量"
                ? Solution.Ins.SysVar.FirstOrDefault(o => o.Name == strAry[2])
                : Solution.Ins.ProjectList
                    .FirstOrDefault(o => o.ProjectInfo.ProcessName == strAry[0])
                    ?.OutputMap[strAry[1]].Values.FirstOrDefault(o => o.Name == strAry[2]);

            return varModel != null && (bool)varModel.Value;
        }

        #endregion

        #region 显示模块列表

        public static string GetNewVarName(string typeName, ObservableCollection<VarModel> vars)
        {
            int num = 0;
            string newName;

            do
            {
                newName = typeName + num;
                num++;
            } while (vars.Any(v => v.Name == newName));

            return newName;
        }

        public static void GetModuleList(
            ModuleParam moduleParam,
            ObservableCollection<ModuleList> Modules,
            string dataType = ""
        )
        {
            if (Modules == null)
                Modules = new ObservableCollection<ModuleList>();
            string[] types = dataType.Split(',');
            List<VarModel> sysVar = new List<VarModel>();
            var pro = Solution.Ins.GetProjectById(moduleParam.ProjectID);
            int index = pro.GetModuleIndexByName(moduleParam.ModuleName);
            List<VarModel>[] moduleVars = new List<VarModel>[index];
            for (int i = 0; i < index; i++)
            {
                moduleVars[i] = new List<VarModel>();
            }

            Modules.Clear();

            if (dataType == "")
            {
                sysVar = Solution.Ins.SysVar
                    .Select(
                        o =>
                            new VarModel()
                            {
                                ModuleParam = o.ModuleParam,
                                Name = o.Name,
                                DataType = o.DataType,
                                Text = o.Text,
                                Value = o.Value,
                                Note = o.Note
                            }
                    )
                    .ToList();
                for (int j = 0; j < index; j++)
                {
                    if (pro.OutputMap.ContainsKey(pro.ModuleList[j].ModuleParam.ModuleName))
                    {
                        moduleVars[j].AddRange(
                            pro.OutputMap[pro.ModuleList[j].ModuleParam.ModuleName].Values
                                .Select(
                                    o =>
                                        new VarModel()
                                        {
                                            ModuleParam = o.ModuleParam,
                                            Name = o.Name,
                                            DataType = o.DataType,
                                            Value = o.Value,
                                            Note = o.Note,
                                            Text = o.Text
                                        }
                                )
                                .ToList()
                        );
                    }
                }
            }
            else
            {
                foreach (var t in types)
                {
                    sysVar.AddRange(
                        Solution.Ins.SysVar
                            .Where(o => o.DataType == t)
                            .Select(
                                o =>
                                    new VarModel()
                                    {
                                        Name = o.Name,
                                        DataType = o.DataType,
                                        Value = o.Value,
                                        Note = o.Note
                                    }
                            )
                            .ToList()
                    );
                    for (int j = 0; j < index; j++)
                    {
                        if (pro.OutputMap.ContainsKey(pro.ModuleList[j].ModuleParam.ModuleName))
                        {
                            moduleVars[j].AddRange(
                                pro.OutputMap[pro.ModuleList[j].ModuleParam.ModuleName].Values
                                    .Where(o => string.Equals(o.DataType, t,
                                        StringComparison.CurrentCultureIgnoreCase))
                                    .Select(
                                        o =>
                                            new VarModel()
                                            {
                                                ModuleParam = o.ModuleParam,
                                                Name = o.Name,
                                                DataType = o.DataType,
                                                Value = o.Value,
                                                Note = o.Note
                                            }
                                    )
                                    .ToList()
                            );
                        }
                    }
                }
            }

            if (sysVar.Count > 0)
            {
                Modules.Add(
                    new ModuleList()
                    {
                        VarModels = sysVar,
                        ModuleNo = 0,
                        DisplayName = "全局变量",
                        IconImage = new BitmapImage(
                            new Uri(
                                $"/VM.Start;component/Assets/Images/Tool/GlobalVar.png",
                                UriKind.Relative
                            )
                        ),
                        Remarks = "全局变量"
                    }
                );
            }

            foreach (var t in moduleVars)
            {
                if (t.Count > 0)
                {
                    ModuleBase moduleObj = Solution.Ins.CurrentProject.GetModuleByName(
                        t[0].ModuleParam.ModuleName
                    );
                    if (moduleObj == null)
                        return;

                    //屏蔽掉“否则”模块和“结束”模块
                    if (
                        (
                            !moduleObj.ModuleParam.ModuleName.Contains("否则")
                            && !moduleObj.ModuleParam.ModuleName.Contains("结束")
                        ) || moduleObj.ModuleParam.ModuleName.Contains("否则如果")
                    )
                    {
                        Modules.Add(
                            new ModuleList()
                            {
                                VarModels = t,
                                ModuleNo = Modules.Count,
                                DisplayName = t[0].ModuleParam.ModuleName,
                                IconImage = ModuleNode.GetImageByName(t[0].ModuleParam),
                                Remarks = moduleObj.ModuleParam.Remarks
                            }
                        );
                    }
                }
            }
        }

        public static void GetAllModuleList(
            out Dictionary<string, ObservableCollection<ModuleList>> dic,
            string dataType = ""
        )
        {
            dic = new Dictionary<string, ObservableCollection<ModuleList>>();
            for (int i = 0; i < Solution.Ins.ProjectList.Count; i++)
            {
                ObservableCollection<ModuleList> observableCollection =
                    new ObservableCollection<ModuleList>();
                string[] types = dataType.Split(new char[] { ',' });
                List<VarModel> list = new List<VarModel>();
                Project project = Solution.Ins.ProjectList[i];
                List<string> list2 = new List<string>();
                foreach (ModuleBase moduleBase in project.ModuleList)
                {
                    list2.Add(moduleBase.ModuleParam.ModuleName);
                }

                List<VarModel>[] array = new List<VarModel>[list2.Count];
                for (int j = 0; j < list2.Count; j++)
                {
                    array[j] = new List<VarModel>();
                }

                if (dataType == "")
                {
                    list = (
                        from o in Solution.Ins.SysVar
                        select new VarModel
                        {
                            ModuleParam = o.ModuleParam,
                            Name = o.Name,
                            DataType = o.DataType,
                            Value = o.Value,
                            Text = o.Text,
                            Note = o.Note
                        }
                    ).ToList<VarModel>();
                    for (int k = 0; k < list2.Count; k++)
                    {
                        if (project.OutputMap.ContainsKey(list2[k]))
                        {
                            Dictionary<string, VarModel> dictionary = project.OutputMap[list2[k]];
                            array[k].AddRange(
                                from o in dictionary.Values
                                select new VarModel
                                {
                                    ModuleParam = o.ModuleParam,
                                    Name = o.Name,
                                    DataType = o.DataType,
                                    Value = o.Value,
                                    Text = o.Text,
                                    Note = o.Note
                                }
                            );
                        }
                    }
                }
                else
                {
                    int m2;
                    int m;

                    for (m = 0; m < types.Length; m = m2 + 1)
                    {
                        list.AddRange(
                            (
                                from o in Solution.Ins.SysVar
                                where o.DataType == types[m]
                                select new VarModel
                                {
                                    Name = o.Name,
                                    DataType = o.DataType,
                                    Value = o.Value,
                                    Note = o.Note
                                }
                            ).ToList<VarModel>()
                        );
                        for (int l = 0; l < list2.Count; l++)
                        {
                            if (project.OutputMap.ContainsKey(list2[l]))
                            {
                                Dictionary<string, VarModel> dictionary2 = project.OutputMap[
                                    list2[l]
                                ];
                                List<VarModel> list3 = array[l];
                                IEnumerable<VarModel> values = dictionary2.Values;
                                Func<VarModel, bool> predicate;

                                list3.AddRange(
                                    from o in values.Where(o => o.DataType == types[i])
                                    select new VarModel
                                    {
                                        ModuleParam = o.ModuleParam,
                                        Name = o.Name,
                                        DataType = o.DataType,
                                        Value = o.Value,
                                        Text = o.Text,
                                        Note = o.Note
                                    }
                                );
                            }
                        }

                        m2 = m;
                    }
                }

                if (list.Count > 0)
                {
                    observableCollection.Add(
                        new ModuleList
                        {
                            VarModels = list,
                            ModuleNo = 0,
                            DisplayName = "全局变量",
                            IconImage = new BitmapImage(
                                new Uri(
                                    "/VM.Start;component/Assets/Images/Tool/GlobalVar.png",
                                    UriKind.Relative
                                )
                            ),
                            Remarks = "全局变量"
                        }
                    );
                }

                for (int n = 0; n < array.Length; n++)
                {
                    if (array[n].Count > 0)
                    {
                        ModuleBase moduleByName = Solution.Ins.CurrentProject.GetModuleByName(
                            array[n][0].ModuleParam.ModuleName
                        );
                        if (
                            moduleByName != null
                            && (
                                (
                                    !moduleByName.ModuleParam.ModuleName.StartsWith("否则")
                                    && !moduleByName.ModuleParam.ModuleName.StartsWith("结束")
                                )
                                || moduleByName.ModuleParam.ModuleName.StartsWith("坐标补正结束")
                                || moduleByName.ModuleParam.ModuleName.StartsWith("文件夹")
                                || moduleByName.ModuleParam.ModuleName.StartsWith("点云补正结束")
                                || moduleByName.ModuleParam.ModuleName.StartsWith("循环结束")
                            )
                        )
                        {
                            observableCollection.Add(
                                new ModuleList
                                {
                                    VarModels = array[n],
                                    ModuleNo = observableCollection.Count,
                                    DisplayName = array[n][0].ModuleParam.ModuleName,
                                    IconImage = ModuleNode.GetImageByName(array[n][0].ModuleParam),
                                    Remarks = moduleByName.ModuleParam.Remarks
                                }
                            );
                        }
                    }
                }

                dic.Add(Solution.Ins.ProjectList[i].ProjectInfo.ProcessName, observableCollection);
            }
        }

        public static bool SameNameJudge(ObservableCollection<VarModel> vars, out string sameName)
        {
            sameName = "";
            bool result;
            if (vars == null || vars.Count == 0)
            {
                result = false;
            }
            else
            {
                for (int i = 0; i < vars.Count - 1; i++)
                {
                    for (int j = i + 1; j < vars.Count - 1; j++)
                    {
                        if (vars[i].Name == vars[j].Name)
                        {
                            sameName = vars[i].Name;
                            return true;
                        }
                    }
                }

                result = false;
            }

            return result;
        }

        #endregion

        #region UI线程操作

        /// <summary>
        /// UI同步操作
        /// </summary>
        /// <param name="action"></param>
        public static void UISync(Action action)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() => action?.Invoke());
        }

        /// <summary>
        /// UI异步操作
        /// </summary>
        /// <param name="action"></param>
        public static void UIAsync(Action action)
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(action);
        }

        #endregion
    }
}