using HalconDotNet;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using VM.Halcon;
using VM.Halcon.Config;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Models;
using VM.Start.ViewModels;

using Newtonsoft.Json;
using VM.Start.Dialogs.Views;
//using VM.Start.Services;
//using System.Security.Cryptography;

namespace Plugin.DipTool.ViewModels
{
    #region main

    [Category("测试工具")]
    [DisplayName("插件对位")]
    [ModuleImageName("TransPoints")]
    [Serializable]
    public partial class DipToolViewModel : ModuleBase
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
            var index = Prj.ModuleList.IndexOf(this);
            for (int i = index - 1; i >= 0; i--)
            {
                if (!Prj.ModuleList[i].ModuleParam.ModuleName.StartsWith("模板匹配")) continue;
                HomMat2D = Prj.ModuleList[i].HomMat2D;

                return;
            }
        }

        public override bool ExeModule()
        {
            mHRoi.Clear();
            CommonMethods.UIAsync(() =>
            {
                Logs.Clear();
            });
         
            Stopwatch.Restart();
            // 加载标定文件，若失败则返回NG状态
            if (!LoadCalibTuple())
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }

            
            // 获取输入图像
            GetDispImage(InputImageLinkText);

            // 检查图像是否有效，无效则记录日志
            if (DispImage == null || !DispImage.IsInitialized())
            {
                //   Logger.AddLog("没有获取到图像", eMsgType.Error);
                AddLog("没有获取到图像");
                //  ChangeModuleRunStatus(eRunStatus.NG);
            }
            else
            {
                //  HOperatorSet.AreaCenter(DispImage,);   
                HOperatorSet.AreaCenter(DispImage, out _, out var row, out var column);
                CAL_CXLINKText.Text = column.ToString();
                CAL_CYLINKText.Text = row.ToString();
                if (Convert.ToDouble(GetLinkValue(CAL_CXLINKText.Text)) > 1000 )
                {
                    string warning = $"警告: 插件对位链接图像失败，请人工确认！！！！";
                    AddLog(warning);
                    MessageView.Ins.MessageBoxShow(warning, eMsgType.Warn);
                    return false;
                }
                
            }

            try
            {
                // 飞拍时引脚1的位置   
                var jia_zhua_hao = int.Parse(GetLinkValue(JIA_ZHUA_HAOLINKText).ToString()); // 孔位1的位置
                var kw_jian_ge = int.Parse(GetLinkValue(KW_JIAN_GELINKText).ToString()); //元器件引脚数量
                var jia_zhua_shu = int.Parse(GetLinkValue(JIA_ZHUA_SHULINKText).ToString()); //夹爪数量
                var cjpc = int.Parse(GetLinkValue(CJPCLINKText).ToString()); //PLC发出第几轮的信息
                var skipNum = kw_jian_ge * (cjpc - 1) * jia_zhua_shu + kw_jian_ge * (jia_zhua_hao - 1);
                AddLog("插件批次号:" + cjpc); 
                AddLog("第一个引脚的点位索引:" + skipNum); 

                // 获取各关键坐标参数（均从链接参数解析）
                var x1dw = SplitPoints(GetLinkValue(X1DWLINKText).ToString()); // X1相机对位坐标
                var yddw = SplitPoints(GetLinkValue(YDDWLINKText).ToString()); // 移动相机对位坐标
                var m1c = SplitPoints(GetLinkValue(M1CLINKText).ToString());   // 基准板Mark点1坐标
                var m2c = SplitPoints(GetLinkValue(M2CLINKText).ToString());   // 基准板Mark点2坐标
                var m1 = SplitPoints(GetLinkValue(M1LINKText).ToString());     // 当前Mark点1坐标（移印相机拍摄）
                var m2 = SplitPoints(GetLinkValue(M2LINKText).ToString());     // 当前Mark点2坐标（移印相机拍摄）
                var lldw = SplitPoints(GetLinkValue(LLDWLINKText).ToString()); // 元器件录入点位坐标
                if (TextTest)
                {
                    Logger.AddLog2($"基准板mark1坐标： {string.Join(",", m1c)}");
                    Logger.AddLog2($"基准板mark2坐标： {string.Join(",", m2c)}");
                    Logger.AddLog2($"当前mark1坐标： {string.Join(",", m1c)}");
                    Logger.AddLog2($"当前mark2坐标： {string.Join(",", m2c)}");
                }
                // 读取标定文件，获取旋转中心的机械坐标
                Hommat2DReader reader = new Hommat2DReader(); 
                reader.ReadHommat2DFromFile(Hommat2DFilePath);
                var rotbotCalX = reader.TemplateRealX; // 标定件X坐标（机械坐标系）
                var rotbotCalY = reader.TemplateRealY; // 标定件Y坐标（机械坐标系）

                // 获取相机中心坐标（x1dw[0]为X，x1dw[1]为Y）
                double cx = x1dw[0]; 
                double cy = x1dw[1]; 
                // 计算旋转中心在当前坐标系下的位置
                GetCenter(reader.Hommat2DTrans, cx, cy, reader.CenterRealX, reader.CenterRealY, out var centerX,
                    out var centerY);
                
                // 核心算法：根据Mark点坐标计算孔位世界坐标
                // 输入：当前Mark点、基准Mark点、录入点位、移动相机坐标、起始索引、引脚数量
                // 输出：孔位坐标数组（ys为Y坐标集合，xs为X坐标集合）
                GetBoardCoords(m1, m2, m1c, m2c, lldw, yddw, skipNum, kw_jian_ge, out var ys,
                    out var xs,out var markresult); 
                
                // 初始化引脚坐标数组（长度=引脚数量）
                double[] yj1x = new double[kw_jian_ge];
                double[] yj1y = new double[kw_jian_ge];
                // 获取引脚输入坐标（从链接参数获取X、Y列表）
                List<double> mbppx = (List<double>)GetLinkValue(XLINKText);
                List<double> mbppy = (List<double>)GetLinkValue(YLINKText);

                // 遍历引脚，计算每个引脚的世界坐标并添加显示文本
                // 引脚很多时逐条 AddLog 会往界面线程投递上千次刷新，这里攒够一批再一次性投递
                var pinLogBuffer = new List<string>();
                for (int i = 0; i < kw_jian_ge; i++)
                {
                    pinLogBuffer.Add($"引脚输入的X坐标： {mbppx[i]}");
                    pinLogBuffer.Add($"引脚输入的Y坐标： {mbppy[i]}");
                    // 转换引脚坐标到世界坐标系
                    TransPoints(mbppx[i], mbppy[i], cx, cy, out double yjx, out double yjy);
                    yj1x[i] = yjx;
                    yj1y[i] = yjy;
                    ShowText((i + 1).ToString(), mbppx[i], mbppy[i]); // 在图像上标记引脚序号
                    if (pinLogBuffer.Count >= 200)
                    {
                        AddLogBatch(pinLogBuffer);
                        pinLogBuffer = new List<string>();
                    }
                }
                AddLogBatch(pinLogBuffer);

                var x1_jzzx_X = x1dw[0]; // 下相机夹爪中心
                var x1_jzzx_Y = x1dw[1];
               AddLog($"夹爪在视野中心位置 {x1_jzzx_X},{x1_jzzx_Y}"); //日志
               AddLog($"引脚: {yj1x[0]},{yj1y[0]}"); //日志
               AddLog($"视野中心相对引脚的偏差:x: {x1_jzzx_X - yj1x[0]},y:{x1_jzzx_Y - yj1y[1]}"); //日志

                var k1x = xs.DArr.ToArray(); //将xs中属性为DArr的数据提取出来转化成数组
                var k1y = ys.DArr.ToArray();
                //	Logger.AddLog(string.Format("孔位： {0},{1}",string.Join(",",k1x) k1x,k1y));
               AddLog($"引脚X： {string.Join(",", yj1x)}");
               AddLog($"引脚Y： {string.Join(",", yj1y)}");

               AddLog($"孔位X： {string.Join(",", k1x)}");
               AddLog($"孔位Y： {string.Join(",", k1y)}");

                if (IsMatchPoints)
                {
                    if (TextTest)
                    {
                        Logger.AddLog2("重排引脚和孔位配对功能启动！！！！！！！！！！！！，排列前的坐标：");
                        Logger.AddLog2($"引脚X： {string.Join(",", yj1x)}");
                        Logger.AddLog2($"引脚Y： {string.Join(",", yj1y)}");
                        Logger.AddLog2($"孔位X： {string.Join(",", k1x)}");
                        Logger.AddLog2($"孔位Y： {string.Join(",", k1y)}");
                    }
                    // 使用 Enumerable.Zip 方法将 k1x 和 k1y、yj1x 和 yj1y 配对
                    // 配对放到后台线程并加超时保护：引脚很多时算法耗时不可控，
                    // 直接在界面线程执行会导致整个软件"未响应"卡死
                    var holePoints = k1x.Zip(k1y, (x, y) => (x, y)).ToList();
                    var pinPoints = yj1x.Zip(yj1y, (x, y) => (x, y)).ToList();
                    var matchResult = MatchPointsSafely(holePoints, pinPoints);

                    if (!string.IsNullOrEmpty(matchResult.Message))
                    {
                        AddLog(matchResult.Message);
                    }

                    if (matchResult.Valid)
                    {
                        var perm = matchResult.Assignment;
                        var newK1x = new double[perm.Length];
                        var newK1y = new double[perm.Length];
                        var newYj1x = new double[perm.Length];
                        var newYj1y = new double[perm.Length];
                        for (int i = 0; i < perm.Length; i++)
                        {
                            int j = perm[i];
                            newK1x[i] = holePoints[i].x;
                            newK1y[i] = holePoints[i].y;
                            newYj1x[i] = pinPoints[j].x;
                            newYj1y[i] = pinPoints[j].y;
                        }
                        k1x = newK1x;
                        k1y = newK1y;
                        yj1x = newYj1x;
                        yj1y = newYj1y;
                        AddLog(
                            $"重排配对完成：算法={matchResult.Method} 耗时={matchResult.ElapsedMs}ms 平均残差={matchResult.AverageResidual:F4}{(matchResult.TimedOut ? " (已超时，采用当前最优)" : "")}");
                    }
                    else
                    {
                        AddLog("重排配对未执行，保持原始顺序配对");
                    }
                    // 对点位进行排序
                    //AddLog("点位根据形状重新配对后：");
                    //AddLog($"引脚X： {string.Join(",", yj1x)}");
                    //AddLog($"引脚Y： {string.Join(",", yj1y)}");

                    //AddLog($"孔位X： {string.Join(",", k1x)}");
                    //AddLog($"孔位Y： {string.Join(",", k1y)}");
                    if (TextTest)
                    {
                        Logger.AddLog2("点位根据形状重新配对后：");
                        Logger.AddLog2($"引脚X： {string.Join(",", yj1x)}");
                        Logger.AddLog2($"引脚Y： {string.Join(",", yj1y)}");
                        Logger.AddLog2($"孔位X： {string.Join(",", k1x)}");
                        Logger.AddLog2($"孔位Y： {string.Join(",", k1y)}");
                    }
                }


                //*****************************************************************************************************************************************************************
                // ***********************根据孔位和引脚的世界坐标信息k1，yj1求出旋转需要旋转的角度phi**********************************************************************************
                //*****************************************************************************************************************************************************************
                HOperatorSet.VectorToSimilarity(yj1y, yj1x, k1y, k1x, out var matYinjiaoKongwei);
                //使用Halcon中的VectorToSimilarity方法，计算出引脚坐标和孔位坐标的相似性矩阵
                HOperatorSet.HomMat2dToAffinePar(matYinjiaoKongwei, out HTuple sx, out HTuple sy, out HTuple phi,
                    out HTuple theta, out HTuple tx, out HTuple ty);
                //HOperatorSet.HomMat2dToAffinePar 函数的作用是将一个2D非线性变换矩阵转换为对应的仿射参数
                //矩阵信息包含sx（x方向的缩放因子），sy（y方向的缩放因子），phi（水平方向的旋转角度），theta（竖直方向的旋转角度这里无作用），tx（x方向平移量），ty（y方向平移量）

                // 使用string.Format进行格式化输出，将{N}中的文本内容替换成后面的第N个字符串
                var output =
                    $"引脚->孔位  缩放因子 sx: {sx.D}, sy: {sy.D}, 旋转角度 phi: {-phi.D * 180 / Math.PI}, theta: {theta.D}, 平移量 tx: {tx.D}, ty: {ty.D}";
               AddLog(output); //日志


                //*****************************************************************************************************************************************************************
                // *******根据定拍中心、飞拍中心刚性变换关系，求出下相机旋转中心坐标在飞拍状态下的位置，既飞拍旋转中心，然后将引脚在该中心下做旋转变化得到旋转后的引脚位置yjRotate***************
                //*****************************************************************************************************************************************************************
                var fpwzX = SplitPoints(GetLinkValue(FPWZXLINKText).ToString())[0]; //获取全局变量.飞拍位置的X
                var fpwzY = SplitPoints(GetLinkValue(FPWZXLINKText).ToString())[1]; //获取全局变量.飞拍位置的Y
               AddLog($"飞拍位置：{fpwzX},{fpwzY}"); //日志
                HOperatorSet.VectorAngleToRigid(rotbotCalY, rotbotCalX, 0, fpwzY, fpwzX, 0,
                    out var matCalib); //求定拍机械中心和飞拍机械中心的刚性变换关系
                HOperatorSet.AffineTransPoint2d(matCalib, centerY, centerX, out var centerY_t,
                    out var centerX_t); //根据定拍和飞拍的刚性矩阵，仿射性变换出飞拍状态下的旋转中心
               AddLog($"平移后的旋转中心：{centerX_t.D},{centerY_t.D}"); //日志

                HOperatorSet.VectorAngleToRigid(centerY_t, centerX_t, 0, centerY_t, centerX_t, phi,
                    out var matRotate); //刚性变换在飞拍旋转中心的坐标中加上角度偏移关系
                HOperatorSet.AffineTransPoint2d(matRotate, yj1y, yj1x, out var yjRotateY,
                    out var yjRotateX); //通过偏移关系计算出引脚的在飞拍下的坐标位置


               AddLog($"旋转后的引脚位置坐标X:{string.Join(",", yjRotateX.DArr)}"); //日志
               AddLog($"旋转后的引脚位置坐标Y:{string.Join(",", yjRotateY.DArr)}"); //日志


                //*****************************************************************************************************************************************************************
                // *******************根据引脚中心、孔位中心计算出要机头需要运动到的目标位置并将结果、目标X、目标Y、旋转角度C输出************************************************************
                //*****************************************************************************************************************************************************************
                // 将需要对位的孔位平移到中心
                // 取中心
                var yjzx_x = yjRotateX.DArr.Average(); //取4个引脚的X中心点（.Average（）计算平均值）
                var yjzx_y = yjRotateY.DArr.Average(); //取4个引脚的Y中心点
                var kwzx_x = k1x.Average(); //取4个孔位的X中心点
                var kwzx_y = k1y.Average(); //取4个孔位的Y中心点

                // 将引脚平移到孔位位置
                HOperatorSet.VectorAngleToRigid(yjzx_y, yjzx_x, 0, kwzx_y, kwzx_x, 0,
                    out var matToFPPlace); //求出引脚中心到孔位中心的刚性变换关系
                HOperatorSet.AffineTransPoint2d(matToFPPlace, fpwzY, fpwzX, out var finaly,
                    out var finalx); //将机头拍摄机械位置偏移至需要插件的机械位置
                HOperatorSet.AffineTransPoint2d(matToFPPlace, yjRotateY, yjRotateX, out var yjRotateYT,
                    out var yjRotateXT); //引脚的坐标平移到插件时的坐标位置
                // 计算yjRotateYTT yjRotateXTT k1x k1y
               AddLog($"平移到孔位位置后的引脚位置坐标X:{string.Join(",", yjRotateXT.DArr)}"); //日志
               AddLog($"平移到孔位位置后的引脚位置坐标Y:{string.Join(",", yjRotateYT.DArr)}"); //日志

                double.TryParse(GetLinkValue(MaxOffsetTextLink)?.ToString(), out var maxOffset);
                double.TryParse(GetLinkValue(XOffsetLinkOffsetText)?.ToString(), out var xOffset);
                double.TryParse(GetLinkValue(YOffsetLinkOffsetText)?.ToString(), out var yOffset);


                // 计算平移后各个引脚坐标和孔位坐标的偏差
                var distance = MaxDistance(yjRotateXT.DArr, yjRotateYT.DArr, k1x, k1y); //引脚插件坐标与孔位目标坐标的偏移量
                AddLog($"平移后各个引脚坐标和孔位坐标的最大偏差：{distance}"); //日志
                var result = distance < (maxOffset == 0 ? 0.3 : maxOffset); //小于0.3，result=true，反之为false
                AddLog($"目标孔位位置：{k1x[0]},{k1y[0]}"); //日志
                AddLog(
                    $"引脚和孔位贴合时放料位置:{finalx.D + xOffset},{finaly.D + yOffset},{(-phi.D * 180 / Math.PI + 360) % 360}"); //日志
                AddLog("结果:" + result);
                AddOutputParam("结果", "int", result); //结果输出：结果、X、Y、C
                AddOutputParam("X", "double", finalx.D + xOffset);
                AddOutputParam("Y", "double", finaly.D + yOffset);
                AddOutputParam("C", "double", (-phi.D * 180 / Math.PI + 360) % 360); //弧度制换算成角度制
                AddOutputParam("引脚最大偏差", "double", distance);
                AddOutputParam("mark结果", "int", markresult);
                ShowText($"结果: {(result ? "OK" : "NG")}\n引脚最大偏差：{distance:F4}", 0, 0, result ? "green" : "red");
                ShowHRoi();
                ChangeModuleRunStatus(result ? eRunStatus.OK : eRunStatus.NG);
                return result;
            }
            catch (Exception ex)
            {
                AddOutputParam("X", "double", 0);
                AddOutputParam("Y", "double", 0);
                AddOutputParam("C", "double", 0);
                AddLog(ex.Message + "\r\n" + ex.StackTrace);
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }
        }

        private void ShowText(string text, double x, double y, string drawColor = "green", int size = 10)
        {
            var hText = new HText(ModuleParam.ModuleEncode, ModuleParam.ModuleName, "", HRoiType.文字显示, drawColor, text,
                x, y,
                size)
            {
                fors = true
            };
            ShowHRoi(hText);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="Hommat2DTrans">图像转实际坐标举证</param>
        /// <param name="cx">中心对位X</param>
        /// <param name="cy">中心对位Y</param>
        /// <param name="centerX1">下中心对位X</param>
        /// <param name="centerY1">下中心对位Y</param>
        /// <param name="centerX">标定中心X</param>
        /// <param name="centerY">标定中心Y</param>
        private void GetCenter(HTuple Hommat2DTrans, double cx, double cy, double centerX1, double centerY1,
            out HTuple centerX, out HTuple centerY)
        {
            var row = Convert.ToDouble(GetLinkValue(CAL_CYLINKText.Text));
            var column = Convert.ToDouble(GetLinkValue(CAL_CXLINKText.Text));
            // HOperatorSet.AreaCenter(DispImage, out _, out var row, out var column);
            HOperatorSet.AffineTransPoint2d(Hommat2DTrans, row, column, out var cal_cy,
                out var cal_cx); //Halcon中的仿射性变换，根据刚性变换关系求出旋转中心
            AddLog($"中心对位坐标 {cx},{cy}"); //日
            AddLog(($"图像中心坐标 {cal_cx},{cal_cy}"));
            AddLog(($"旋转中心在9点坐标系中的位置： {centerX1},{centerY1}"));
            HOperatorSet.VectorAngleToRigid(cal_cy, cal_cx, 0, cy, cx, 0,
                out var vec); //Halcon中的刚性变换，输入标定件的中心、相机的中心求出矩阵关系
            HOperatorSet.AffineTransPoint2d(vec, centerY1, centerX1, out centerY,
                out centerX); //Halcon中的仿射性变换，根据刚性变换关系求出旋转中心
            AddLog(($"旋转中心在中心对位坐标系中的坐标： {centerX1},{centerY1}"));
        }


        //获取当前mark点坐标下，板子孔位的信息，输入想依次为mark点1坐标，mark点2坐标，基准板mark点1坐标，基准板mark点2坐标，移动相机中心坐标，目标插件号，引脚数量；输出孔位坐标
        private void GetBoardCoords(double[] m1, double[] m2, double[] m1c, double[] m2c, double[] lldw,
            double[] yddw, int skipNum,
            int kw_jian_ge, out HTuple ys, out HTuple xs,out int markresult)
        {
            AddLog("mark1:" + string.Join(",", m1)); //日志
            if (m1.Length < 2 || m2.Length < 2) //确认mark点1、2坐标都有数据，没有则吧基准板坐标导入并在日志中记录错误信息
            {
                m1 = m1c;
                m2 = m2c;
                AddLog(string.Format("移动定位为空!代入预设值", eMsgType.Alarm));
            }

            HOperatorSet.VectorToSimilarity(new[] { m1c[1], m2c[1] }, new[] { m1c[0], m2c[0] }, new[] { m1[1], m2[1] },
                new[] { m1[0], m2[0] }, out var matBoard); //计算基准板mark点和当前输入的mark点的两个向量的相似变换

            // 检查缩放问题
            HOperatorSet.HomMat2dToAffinePar(matBoard, out HTuple sx, out HTuple sy, out _, out _, out _, out _);
            double scaleX = sx.D;
            double scaleY = sy.D;
            const double scaleThreshold = 0.03; // 1%的缩放阈值
            
                if (Math.Abs(scaleX - 1.0) > scaleThreshold || Math.Abs(scaleY - 1.0) > scaleThreshold)
                {
                    if (IsMatchPoints1 == true)
                    {
                        string warning = $"警告: 检测到Mark点坐标缩放异常，请确认PCB板位置并重新拍照";
                        AddLog(warning);
                        MessageView.Ins.MessageBoxShow(warning, eMsgType.Warn);
                    }
                    markresult = 2;
                    HOperatorSet.VectorToRigid(new[] { m1c[1], m2c[1] }, new[] { m1c[0], m2c[0] }, new[] { m1[1], m2[1] },
                        new[] { m1[0], m2[0] }, out matBoard); //计算基准板mark点和当前输入的mark点的两个向量的相似变换
                }
                else { markresult = 1; }
            
            // 调用HomMat2dToAffinePar函数
            PrintMat(matBoard, "Record--Mat"); //PrintMat方法调用，提取矩阵关系中的参数
            // 使用LINQ获取单数索引的x坐标和双数索引的y坐标
            var xCoords = lldw.Where((x, i) => i % 2 == 0).Skip(skipNum).Take(kw_jian_ge).ToArray();
            //lldw录入点位中的偶数项，并跳过前面插件孔位，取接下来4个引脚的数据，生成新的数组
            var yCoords = lldw.Where((x, i) => i % 2 != 0).Skip(skipNum).Take(kw_jian_ge).ToArray();
            //lldw录入点位中的奇数项，并跳过前面插件孔位，取接下来4个引脚的数据，生成新的数组

           AddLog("记录坐标X:" + string.Join(",", xCoords)); //日志
           AddLog("记录坐标Y:" + string.Join(",", yCoords)); //日志


            HOperatorSet.AffineTransPoint2d(matBoard, yCoords, xCoords, out var ys_c, out var xs_c);
            //根据仿射变换换算出基准孔位在当前输入的mark点时，孔位的实际坐标

           AddLog("板上坐标X:" + string.Join(",", xs_c.DArr));
            AddLog("板上坐标Y:" + string.Join(",", ys_c.DArr));

            HOperatorSet.VectorAngleToRigid(yddw[3], yddw[2], 0, yddw[1], yddw[0], 0, out var matGrapperu);
            //yddw[3]相机的中心坐标X,yddw[2]相机的中心坐标Y,yddw[1]夹爪的机械坐标,yddw[0]夹爪的机械坐标,计算出夹爪和移动相机的偏移关系


            PrintMat(matGrapperu, "板上坐标->夹爪坐标");

            HOperatorSet.AffineTransPoint2d(matGrapperu, ys_c, xs_c, out ys, out xs);
            //将板上的坐标，增加夹爪信息，换算出夹爪1对应的孔位坐标

            AddLog("板上夹爪坐标X:" + string.Join(",", xs.DArr));
            AddLog("板上夹爪坐标Y:" + string.Join(",", ys.DArr));
        }


        //PrintMat方法 提取矩阵中的参数
        private void PrintMat(HTuple mat, string name = "")
        {
            // 调用HomMat2dToAffinePar函数
            HOperatorSet.HomMat2dToAffinePar(mat, out var sx, out var sy, out var phi, out var theta, out var tx,
                out var ty);
            //HOperatorSet.HomMat2dToAffinePar 函数的作用是将一个2D非线性变换矩阵转换为对应的仿射参数
            //矩阵信息包含sx（x方向的缩放因子），sy（y方向的缩放因子），phi（水平方向的旋转角度），theta（竖直方向的旋转角度这里无作用），tx（x方向平移量），ty（y方向平移量）

            string output =
                $"{name}\t缩放因子 sx: {sx.D}, sy: {sy.D}, 旋转角度 phi: {phi.D}, theta: {theta.D}, 平移量 tx: {tx.D}, ty: {ty.D}";
            AddLog(output); //日志
           AddLog(output); //日志
        }


        //获取标定文件中的X,Y的方法
        private void GetCenter(string calibFileName, out HTuple centerX, out HTuple centerY)
        {
            Hommat2DReader reader = new Hommat2DReader(); //新建Hommat2DReader()类
            reader.ReadHommat2DFromFile(calibFileName); //读取标定文件中的信息
            AddLog("标定文件:" + reader.GetVariablesString()); //将读取的标定信息打印到日志中
            HOperatorSet.AffineTransPoint2d(reader.Hommat2DTrans, reader.CenterY, reader.CenterX, out centerY,
                out centerX); //用Halcon中的仿射变化求出标定旋转中心位置
            AddLog($"标定旋转中心位置:({centerX.D},{centerY.D})"); //日志打印
        }

        public void Init(ModuleParam moduleParam)
        {
            ModuleParam = moduleParam;
        }

        public void AddLog(string msg)
        {
            CommonMethods.UIAsync((() => Logs.Add(msg)));
           // Logs.Add(msg);
            Logger.AddLog(msg);
        }

        /// <summary>
        /// 批量写日志：内容与逐条 AddLog 完全一致，只是把界面刷新合并成一次投递，
        /// 避免引脚很多时往界面线程投递上千次刷新导致界面卡顿。
        /// </summary>
        public void AddLogBatch(List<string> msgs)
        {
            if (msgs == null || msgs.Count == 0) return;
            var copy = msgs.ToArray();
            CommonMethods.UIAsync(() =>
            {
                for (int i = 0; i < copy.Length; i++)
                {
                    Logs.Add(copy[i]);
                }
            });
            for (int i = 0; i < copy.Length; i++)
            {
                Logger.AddLog(copy[i]);
            }
        }

        /// <summary>
        /// 执行引脚/孔位配对（重排）。
        /// 放到后台线程执行，并设置硬性等待上限：即使算法出现异常耗时，
        /// 界面线程也只会被阻塞有限时间，不会再出现"未响应"卡死。
        /// </summary>
        private PointMapperByDistance.MatchResult MatchPointsSafely(
            List<(double x, double y)> holePoints,
            List<(double x, double y)> pinPoints)
        {
            // 算法内部时间预算，以及界面线程的等待上限
            const int algorithmBudgetMs = 1200;
            const int waitTimeoutMs = 2500;

            try
            {
                var task = Task.Run(() =>
                    PointMapperByDistance.Match(holePoints, pinPoints, algorithmBudgetMs));

                if (task.Wait(waitTimeoutMs))
                {
                    return task.Result;
                }

                // 超时：放弃本次重排，保持原始顺序
                return new PointMapperByDistance.MatchResult
                {
                    Message = $"重排配对超过 {waitTimeoutMs}ms 未完成（参与配对的点数 {holePoints.Count}），已跳过重排以避免界面卡死"
                };
            }
            catch (AggregateException ex)
            {
                var inner = ex.InnerException;
                return new PointMapperByDistance.MatchResult
                {
                    Message = "重排配对异常：" + (inner?.Message ?? ex.Message)
                };
            }
            catch (Exception ex)
            {
                return new PointMapperByDistance.MatchResult { Message = "重排配对异常：" + ex.Message };
            }
        }

        //方法说明：将一个包含逗号或分号分隔的数值字符串转换为一个双精度浮点数数组。如果字符串中的某个部分不能被解析为双精度浮点数，则该部分会被视为0。
        public double[] SplitPoints(string s)
        {
            return s.Split(',', ';')
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x =>
                {
                    if (double.TryParse(x, out var v))
                        return v;
                    return 0;
                }).ToArray();
        }

        public double MaxDistance(double[] AX, double[] AY, double[] BX, double[] BY)
        {
            // 判断各个数组长度是否相同
            if (AX.Length != AY.Length || AX.Length != BX.Length || BX.Length != BY.Length)
            {
                throw new Exception("数组长度不相等"); //错误输出
            }

            return AX.Select((t, i) => Math.Sqrt(Math.Pow(t - BX[i], 2) + Math.Pow(AY[i] - BY[i], 2))).Prepend(0).Max();
        }

        public double TransPoints(double x, double y, double cx, double cy, out double fpx, out double fpy)
        {
            HOperatorSet.AffineTransPoint2d(Hommat2DTrans,
                y, x,
                out var hvRealFindYw, out var hvRealFindXw);
            // 图像的中心点
            // HOperatorSet.AreaCenter(DispImage, out var hvArea, out var hvRow, out var hvColumn);
            var row = Convert.ToDouble(GetLinkValue(CAL_CYLINKText.Text));
            var column = Convert.ToDouble(GetLinkValue(CAL_CXLINKText.Text));
            // 图像中心转换成机械坐标
            HOperatorSet.AffineTransPoint2d(Hommat2DTrans, row, column, out var hvRow, out var hvColumn);

            ImageCenterX = hvColumn.D;
            ImageCenterY = hvRow.D;
            fpx = -ImageCenterX + hvRealFindXw.D + cx;
            fpy = -ImageCenterY + hvRealFindYw.D + cy;
            return 0;
        }
        [NonSerialized]
        ObservableCollection<String> _mLogs = new ObservableCollection<string>();

        #endregion


        #region Command

        public override void Loaded()
        {
            base.Loaded();
            if (!(ModuleView is Views.DipTool view)) return;
            if (view.mWindowH == null)
            {
                view.mWindowH = new VMHWindowControl();
                view.WinFormHost.Child = view.mWindowH;
            }

            SetDefaultLink();
            GetDispImage(InputImageLinkText);
            if (DispImage != null && DispImage.IsInitialized())
            {
                view.mWindowH.Image = DispImage;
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
                    if (this.ModuleView is Views.DipTool view)
                    {
                        view.Close();
                    }
                }));
            }
        }
        [NonSerialized] private CommandBase _centerreadCommand;
        public CommandBase CenterReadCommand
        {
            get
            {
                return _centerreadCommand ?? (_centerreadCommand = new CommandBase(
                (obj) =>
                {
                    //// 获取输入图像
                    //GetDispImage(InputImageLinkText);

                    //// 检查图像是否有效，无效则记录日志
                    //if (DispImage == null || !DispImage.IsInitialized())
                    //{
                    //    //   Logger.AddLog("没有获取到图像", eMsgType.Error);
                    //    string warning = $"警告: 没有获取到图像";
                    //    AddLog(warning);
                    //    MessageView.Ins.MessageBoxShow(warning, eMsgType.Warn);
                    //    //  ChangeModuleRunStatus(eRunStatus.NG);
                    //}
                    //else
                    //{
                    //    //  HOperatorSet.AreaCenter(DispImage,);   
                    //    HOperatorSet.AreaCenter(DispImage, out _, out var row, out var column);
                    //    CAL_CXLINKText.Text = column.ToString();
                    //    CAL_CYLINKText.Text = row.ToString();
                    //}

                }
                ));
            }
        }

        [NonSerialized] private CommandBase _OpenFileCommand;

        public CommandBase OpenFileCommand
        {
            get
            {
                return _OpenFileCommand ?? (_OpenFileCommand = new CommandBase((obj) =>
                {
                    var op = new OpenFileDialog();
                    op.Filter = "标定结果文件(*.tup)|*.tup";
                    if (op.ShowDialog() != DialogResult.OK) return;
                    Hommat2DFilePath = op.FileName;
                    LoadCalibTuple();
                }));
            }
        }

        [NonSerialized] private CommandBase _SaveCoordinatesCommand;

        public CommandBase SaveCoordinatesCommand
        {
            get
            {
                return _SaveCoordinatesCommand ?? (_SaveCoordinatesCommand = new CommandBase((obj) =>
                {
                    SaveCoordinatesToFile();
                }));
            }
        }

        [NonSerialized] private CommandBase _LoadCoordinatesCommand;

        public CommandBase LoadCoordinatesCommand
        {
            get
            {
                return _LoadCoordinatesCommand ?? (_LoadCoordinatesCommand = new CommandBase((obj) =>
                {
                    LoadCoordinatesFromFile();
                }));
            }
        }

        public ObservableCollection<string> Logs
        {
            get => _mLogs?? (_mLogs = new ObservableCollection<string>());
            set => _mLogs = value;
        }

        private bool LoadCalibTuple()
        {
            // 判断文件是否存在
            if (!File.Exists(Hommat2DFilePath))
            {
                AddLog($"标定结果文件{Hommat2DFilePath}不存在！");
                return false;
            }

            AddLog($"标定结果文件{Hommat2DFilePath})存在！");
            Hommat2DReader reader = new Hommat2DReader();
            reader.ReadHommat2DFromFile(Hommat2DFilePath);
            Hommat2DTrans = reader.Hommat2DTrans;
            return true;
        }

        /// <summary>
        /// 保存坐标数据到文件
        /// </summary>
        private void SaveCoordinatesToFile()
        {
            try
            {
                // 始终弹出保存文件对话框
                var filePath = "";
                using (var saveFileDialog = new SaveFileDialog())
                {
                    saveFileDialog.Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*";
                    saveFileDialog.DefaultExt = "json";
                    saveFileDialog.Title = "保存坐标数据";
                    

                    if (saveFileDialog.ShowDialog() == DialogResult.OK)
                    {
                        filePath = saveFileDialog.FileName; // 更新文件路径
                    }
                    else
                    {
                        AddLog("用户取消了保存操作");
                        return;
                    }
                }

                var coordinateData = new CoordinateData
                {
                    飞拍位置 = GetLinkValue(FPWZXLINKText).ToString(),
                    移动中心对位 = GetLinkValue(YDDWLINKText).ToString(),
                    下相机中心对位 = GetLinkValue(X1DWLINKText).ToString(),
                    保存时间 = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                };

                var json = JsonConvert.SerializeObject(coordinateData, Formatting.Indented);
                
                // 确保目录存在
                var directory = Path.GetDirectoryName(CoordinateFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                CoordinateFilePath=filePath;
                File.WriteAllText(CoordinateFilePath, json, System.Text.Encoding.UTF8);
                AddLog($"坐标数据已保存到: {CoordinateFilePath}");
            }
            catch (Exception ex)
            {
                AddLog($"保存坐标数据失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 从文件加载坐标数据
        /// </summary>
        private void LoadCoordinatesFromFile()
        {
            try
            {
                // 始终弹出打开文件对话框
                using (var openFileDialog = new OpenFileDialog())
                {
                    openFileDialog.Filter = "JSON Files (*.json)|*.json|All Files (*.*)|*.*";
                    openFileDialog.Title = "加载坐标数据";
                    
                    // 如果有预设路径，使用其目录作为初始目录
                    if (!string.IsNullOrEmpty(CoordinateFilePath) && File.Exists(CoordinateFilePath))
                    {
                        openFileDialog.InitialDirectory = Path.GetDirectoryName(CoordinateFilePath);
                        openFileDialog.FileName = Path.GetFileName(CoordinateFilePath);
                    }
                    else
                    {
                        openFileDialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    }

                    if (openFileDialog.ShowDialog() == DialogResult.OK)
                    {
                        CoordinateFilePath = openFileDialog.FileName; // 更新文件路径
                    }
                    else
                    {
                        AddLog("用户取消了加载操作");
                        return;
                    }
                }

                var json = File.ReadAllText(CoordinateFilePath, System.Text.Encoding.UTF8);
                var coordinateData = JsonConvert.DeserializeObject<CoordinateData>(json);

                if (coordinateData != null)
                {
                    FPWZXLINKText.Text = coordinateData.飞拍位置;
                    YDDWLINKText.Text = coordinateData.移动中心对位;
                    X1DWLINKText.Text = coordinateData.下相机中心对位;
                    
                    AddLog($"坐标数据已从文件加载: {CoordinateFilePath}");
                    AddLog($"数据保存时间: {coordinateData.保存时间}");
                }
                else
                {
                    AddLog("坐标数据格式错误，无法解析");
                }
            }
            catch (Exception ex)
            {
                AddLog($"加载坐标数据失败: {ex.Message}");
            }
        }

        #endregion
    }

    /// <summary>
    /// 坐标数据结构
    /// </summary>
    public class CoordinateData
    {
        public string 飞拍位置 { get; set; } = string.Empty;
        public string 移动中心对位 { get; set; } = string.Empty;
        public string 下相机中心对位 { get; set; } = string.Empty;
        public string 保存时间 { get; set; } = string.Empty;
    }



}