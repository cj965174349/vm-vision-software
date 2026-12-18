using EventMgrLib;
using HalconDotNet;
using Plugin.DipTool.Views;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using VM.Halcon;
using VM.Start.Attributes;
using VM.Start.Common;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Events;
using VM.Start.Models;
using VM.Start.ViewModels;

namespace Plugin.DipTool.ViewModels
{
    #region enum

    public enum eLinkCommand
    {
        InputImageLink,
        OpenFile,
        JIA_ZHUA_HAOLINK,
        KW_JIAN_GELINK,
        JIA_ZHUA_SHULINK,
        CJPCLINK,
        FPXXLINK,
        X1DWLINK,
        YDDWLINK,
        M1CLINK,
        M2CLINK,
        M1LINK,
        M2LINK,
        LLDWLINK,
        ROTBOTCALXLINK,
        ROTBOTCALYLINK,
        CAL_CXLINK,
        CAL_CYLINK,
        FPWZXLINK,
        XLINK,
        YLINK,
        CLINK
    }

    #endregion

    #region  main
    [Category("测试工具")]
    [DisplayName("插件对位")]
    [ModuleImageName("TransPoints")]
    [Serializable]
    public class DipToolViewModel : ModuleBase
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
            Stopwatch.Restart();
            if (!LoadCalibTuple())
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }
            //if (System.Diagnostics.Debugger.IsAttached)
            //{
            //    System.Diagnostics.Debugger.Break(); //断点会在这里,前面可自行打断点
            //}
            GetDispImage(InputImageLinkText);
            if (DispImage == null || !DispImage.IsInitialized())
            {
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }
            try
            {
                // 飞牌时引脚1的位置   
                var jia_zhua_hao = int.Parse(GetLinkValue(JIA_ZHUA_HAOLINKText).ToString());// 孔位1的位置
                var kw_jian_ge = int.Parse(GetLinkValue(KW_JIAN_GELINKText).ToString());//元器件引脚数量
                var jia_zhua_shu = int.Parse(GetLinkValue(JIA_ZHUA_SHULINKText).ToString());//夹爪数量
                var cjpc = int.Parse(GetLinkValue(CJPCLINKText).ToString());//PLC发出第几轮的信息
                var skipNum = kw_jian_ge * (cjpc - 1) * jia_zhua_shu + kw_jian_ge * (jia_zhua_hao - 1);
                //插件序号=引脚数量*（轮次-1）*夹爪数+引脚数量*（夹爪号-1）=4*0*2+0
                Logger.AddLog("插件批次号:" + cjpc.ToString());                //日志打印
                Logger.AddLog("第一个引脚的点位索引:" + skipNum.ToString());    //日志打印

                // var cjpc=1;点位赋值到对应值中
                //var fpxx = SplitPoints(GetLinkValue(FPXXLINKText).ToString());//元器件引脚信息
                var x1dw = SplitPoints(GetLinkValue(X1DWLINKText).ToString());//X1相机对位
                var yddw = SplitPoints(GetLinkValue(YDDWLINKText).ToString());//移动相机对位

                var m1c = SplitPoints(GetLinkValue(M1CLINKText).ToString()); // 录入点位时的mark点位置---基准板
                var m2c = SplitPoints(GetLinkValue(M2CLINKText).ToString());
                var m1 = SplitPoints(GetLinkValue(M1LINKText).ToString());    //移印相机拍照时的mark点位置
                var m2 = SplitPoints(GetLinkValue(M2LINKText).ToString());
                var lldw = SplitPoints(GetLinkValue(LLDWLINKText).ToString());//元器件1的录入点位坐标


                // 标定旋转时的机械位置---手工输入
                var rotbotCalX = double.Parse(GetLinkValue(ROTBOTCALXLINKText).ToString());
                var rotbotCalY = double.Parse(GetLinkValue(ROTBOTCALYLINKText).ToString());

                //*****************************************************************************************************************************************************************
                //************提取下相机标定文件中的旋转中心与标定件中心位置计算出，夹爪的机械旋转中心centerY,centerX********************************************************************* 
                //*****************************************************************************************************************************************************************
                HTuple centerX, centerY, centerX1, centerY1, vec;//定义HTuple规格数据类型
                GetCenter(Hommat2DFilePath, out centerX1, out centerY1);//GetCenter方案调用，提取标定文件中的旋转中心X,Y
                double cal_cx = double.Parse(GetLinkValue(CAL_CXLINKText).ToString());   //标定件中心坐标X
                double cal_cy = double.Parse(GetLinkValue(CAL_CYLINKText).ToString());  //标定件中心坐标Y
                double cx = x1dw[0];//获得相机中心X
                double cy = x1dw[1];//获得相机中心Y
                Logger.AddLog(string.Format("中心对位坐标 {0},{1}", cx, cy));//日志
                HOperatorSet.VectorAngleToRigid(cal_cy, cal_cx, 0, cy, cx, 0, out vec);//Halcon中的刚性变换，输入标定件的中心、相机的中心求出矩阵关系
                HOperatorSet.AffineTransPoint2d(vec, centerY1, centerX1, out centerY, out centerX);//Halcon中的仿射性变换，根据刚性变换关系求出旋转中心



                //*****************************************************************************************************************************************************************
                // ******************根据拍摄到的mark点信息计算出孔位的世界坐标位置K1和引脚信息世界坐标位置yj1***************************************************************************
                //*****************************************************************************************************************************************************************
                HTuple xs, ys;
                GetBoardCoords(m1, m2, m1c, m2c, lldw, yddw, skipNum, kw_jian_ge, out ys, out xs);//GetBoardCoords方法调用，输出当前m1，m2下孔位坐标X,Y

                //LINQ语言集成查询
                //var yj1x = fpxx.Where((x, i) => i % 2 == 0).ToArray();//fpxx集合中的第偶数个数据（Where条件筛选）转化成数组（ToArray（））
                //var yj1y = fpxx.Where((x, i) => i % 2 != 0).ToArray();//fpxx集合中的第奇数个数据（Where条件筛选）转化成数组（ToArray（））
                double[] yj1x = new double[kw_jian_ge];
                double[] yj1y = new double[kw_jian_ge];
                for (int i = 0; i < kw_jian_ge; i++)
                {
                    List<double> mbppx = (List<double>)GetLinkValue(XLINKText);
                    List<double> mbppy = (List<double>)GetLinkValue(YLINKText);
                    List<double> mbppc = (List<double>)GetLinkValue(CLINKText);
                    Logger.AddLog(string.Format("引脚输入的X坐标： {0}", mbppx[i]));
                    Logger.AddLog(string.Format("引脚输入的Y坐标： {0}", mbppy[i]));

                    TransPoints(mbppx[i], mbppy[i], mbppc[i], cx, cy, out double yjx, out double yjy);
                    
                    yj1x[i] = yjx;
                    yj1y[i] = yjy;

                }

                var x1_jzzx_X = x1dw[0]; // 下相机夹爪中心
                var x1_jzzx_Y = x1dw[1];
                Logger.AddLog(string.Format("夹爪在视野中心位置 {0},{1}", x1_jzzx_X, x1_jzzx_Y));//日志
                Logger.AddLog(string.Format("引脚: {0},{1}", yj1x[0], yj1y[0]));//日志
                Logger.AddLog(string.Format("视野中心相对引脚的偏差:x: {0},y:{1}", x1_jzzx_X - yj1x[0], x1_jzzx_Y - yj1y[1]));//日志

                var k1x = xs.DArr.ToArray();//将xs中属性为DArr的数据提取出来转化成数组
                var k1y = ys.DArr.ToArray();
                //	Logger.AddLog(string.Format("孔位： {0},{1}",string.Join(",",k1x) k1x,k1y));
                Logger.AddLog(string.Format("引脚X： {0}", string.Join(",", yj1x)));
                Logger.AddLog(string.Format("引脚Y： {0}", string.Join(",", yj1y)));

                Logger.AddLog(string.Format("孔位X： {0}", string.Join(",", k1x)));
                Logger.AddLog(string.Format("孔位Y： {0}", string.Join(",", k1y)));




                //*****************************************************************************************************************************************************************
                // ***********************根据孔位和引脚的世界坐标信息k1，yj1求出旋转需要旋转的角度phi**********************************************************************************
                //*****************************************************************************************************************************************************************
                HTuple matYinjiaoKongwei;
                HOperatorSet.VectorToSimilarity(yj1y, yj1x, k1y, k1x, out matYinjiaoKongwei);
                //使用Halcon中的VectorToSimilarity方法，计算出引脚坐标和孔位坐标的相似性矩阵
                HTuple sx, sy, phi, tx, ty, theta;
                HOperatorSet.HomMat2dToAffinePar(matYinjiaoKongwei, out sx, out sy, out phi, out theta, out tx, out ty);
                //HOperatorSet.HomMat2dToAffinePar 函数的作用是将一个2D非线性变换矩阵转换为对应的仿射参数
                //矩阵信息包含sx（x方向的缩放因子），sy（y方向的缩放因子），phi（水平方向的旋转角度），theta（竖直方向的旋转角度这里无作用），tx（x方向平移量），ty（y方向平移量）

                // 使用string.Format进行格式化输出，将{N}中的文本内容替换成后面的第N个字符串
                var output = string.Format("引脚->孔位  缩放因子 sx: {0}, sy: {1}, 旋转角度 phi: {2}, theta: {3}, 平移量 tx: {4}, ty: {5}",
                    sx.D, sy.D, -phi.D * 180 / Math.PI, theta.D, tx.D, ty.D);
                Logger.AddLog(output);//日志


                //*****************************************************************************************************************************************************************
                // *******根据定拍中心、飞拍中心刚性变换关系，求出下相机旋转中心坐标在飞拍状态下的位置，既飞拍旋转中心，然后将引脚在该中心下做旋转变化得到旋转后的引脚位置yjRotate***************
                //*****************************************************************************************************************************************************************
                var fpwzX = SplitPoints(GetLinkValue(FPWZXLINKText).ToString())[0];//获取全局变量.飞拍位置的X
                var fpwzY = SplitPoints(GetLinkValue(FPWZXLINKText).ToString())[1];//获取全局变量.飞拍位置的Y
                Logger.AddLog(string.Format("飞拍位置：{0},{1}", fpwzX, fpwzY));//日志
                HTuple matCalib, centerY_t, centerX_t;
                HOperatorSet.VectorAngleToRigid(rotbotCalY, rotbotCalX, 0, fpwzY, fpwzX, 0, out matCalib);//求定拍机械中心和飞拍机械中心的刚性变换关系
                HOperatorSet.AffineTransPoint2d(matCalib, centerY, centerX, out centerY_t, out centerX_t);//根据定拍和飞拍的刚性矩阵，仿射性变换出飞拍状态下的旋转中心
                Logger.AddLog(string.Format("平移后的旋转中心：{0},{1}", centerX_t.D, centerY_t.D));//日志

                HTuple matRotate;
                HOperatorSet.VectorAngleToRigid(centerY_t, centerX_t, 0, centerY_t, centerX_t, phi, out matRotate);//刚性变换在飞拍旋转中心的坐标中加上角度偏移关系
                HTuple yjRotateX, yjRotateY, fpwzXR, fpwzYR, outx, outy, x1_jzzx_YR, x1_jzzx_XR;
                HOperatorSet.AffineTransPoint2d(matRotate, yj1y, yj1x, out yjRotateY, out yjRotateX);//通过偏移关系计算出引脚的在飞拍下的坐标位置

                HOperatorSet.AffineTransPoint2d(matRotate, x1_jzzx_Y, x1_jzzx_X, out x1_jzzx_YR, out x1_jzzx_XR);//无实际意义，后续未调用改坐标

                Logger.AddLog(string.Format("旋转后的引脚位置坐标X:{0}", string.Join(",", yjRotateX.DArr)));//日志
                Logger.AddLog(string.Format("旋转后的引脚位置坐标Y:{0}", string.Join(",", yjRotateY.DArr)));//日志


                //*****************************************************************************************************************************************************************
                // *******************根据引脚中心、孔位中心计算出要机头需要运动到的目标位置并将结果、目标X、目标Y、旋转角度C输出************************************************************
                //*****************************************************************************************************************************************************************
                HTuple matToCenterPlace, matToFPPlace, fpwzYRT, fpwzXRT, yjRotateYT, yjRotateXT;
                HTuple finalx, finaly;
                // 将需要对位的孔位平移到中心
                // 取中心
                double yjzx_x, yjzx_y, kwzx_x, kwzx_y;
                yjzx_x = yjRotateX.DArr.Average();//取4个引脚的X中心点（.Average（）计算平均值）
                yjzx_y = yjRotateY.DArr.Average();//取4个引脚的Y中心点
                kwzx_x = k1x.Average();//取4个孔位的X中心点
                kwzx_y = k1y.Average();//取4个孔位的Y中心点

                // 将引脚平移到孔位位置
                HOperatorSet.VectorAngleToRigid(yjzx_y, yjzx_x, 0, kwzx_y, kwzx_x, 0, out matToFPPlace);//求出引脚中心到孔位中心的刚性变换关系
                HOperatorSet.AffineTransPoint2d(matToFPPlace, fpwzY, fpwzX, out finaly, out finalx);//将机头拍摄机械位置偏移至需要插件的机械位置
                HOperatorSet.AffineTransPoint2d(matToFPPlace, yjRotateY, yjRotateX, out yjRotateYT, out yjRotateXT);//引脚的坐标平移到插件时的坐标位置
                                                                                                                    // 计算yjRotateYTT yjRotateXTT k1x k1y
                Logger.AddLog(string.Format("平移到孔位位置后的引脚位置坐标X:{0}", string.Join(",", yjRotateXT.DArr)));//日志
                Logger.AddLog(string.Format("平移到孔位位置后的引脚位置坐标Y:{0}", string.Join(",", yjRotateYT.DArr)));//日志

                // 计算平移后各个引脚坐标和孔位坐标的偏差
                var distance = MaxDistance(yjRotateXT.DArr, yjRotateYT.DArr, k1x, k1y);//引脚插件坐标与孔位目标坐标的偏移量
                Logger.AddLog(string.Format("平移后各个引脚坐标和孔位坐标的最大偏差：{0}", distance));//日志
                var result = distance < 0.3;//小于0.3，result=true，反之为false
                Logger.AddLog(string.Format("目标孔位位置：{0},{1}", k1x[0], k1y[0]));//日志
                Logger.AddLog(string.Format("引脚和孔位贴合时放料位置:{0},{1},{2}", finalx.D, finaly.D, (-phi.D * 180 / Math.PI + 360) % 360));//日志
                Logger.AddLog("结果:" + result);
                AddOutputParam("结果", "bool", result);//结果输出：结果、X、Y、C
                AddOutputParam("X", "double", finalx.D);
                AddOutputParam("Y", "double", finaly.D);
                AddOutputParam("C", "double", (-phi.D * 180 / Math.PI + 360) % 360);//弧度制换算成角度制
                ChangeModuleRunStatus(eRunStatus.OK);
                return true;
            }
            catch (Exception ex)
            {
                AddOutputParam("X", "double", 0);
                AddOutputParam("Y", "double", 0);
                AddOutputParam("C", "double", 0);
                Logger.AddLog(ex.Message + "\r\n" + ex.StackTrace, eMsgType.Error);
                ChangeModuleRunStatus(eRunStatus.NG);
                return false;
            }
        }


        //获取当前mark点坐标下，板子孔位的信息，输入想依次为mark点1坐标，mark点2坐标，基准板mark点1坐标，基准板mark点2坐标，移动相机中心坐标，目标插件号，引脚数量；输出孔位坐标
        private static void GetBoardCoords(double[] m1, double[] m2, double[] m1c, double[] m2c, double[] lldw, double[] yddw, int skipNum,
            int kw_jian_ge, out HTuple ys, out HTuple xs)
        {
            HTuple ys_c, xs_c;
            Logger.AddLog("mark1:" + string.Join(",", m1));//日志
            HTuple matBoard;
            if (m1.Length < 2 || m2.Length < 2)//确认mark点1、2坐标都有数据，没有则吧基准板坐标导入并在日志中记录错误信息
            {
                m1 = m1c;
                m2 = m2c;
                Logger.AddLog(string.Format("移动定位为空!代入预设值", eMsgType.Alarm));
            }

            HOperatorSet.VectorToSimilarity(new[] { m1c[1], m2c[1] }, new[] { m1c[0], m2c[0] }, new[] { m1[1], m2[1] },
                new double[] { m1[0], m2[0] }, out matBoard);//计算基准板mark点和当前输入的mark点的两个向量的相似变换
                                                             // 调用HomMat2dToAffinePar函数
            PrintMat(matBoard, "Record--Mat");//PrintMat方法调用，提取矩阵关系中的参数
                                              // 使用LINQ获取单数索引的x坐标和双数索引的y坐标
            var xCoords = lldw.Where((x, i) => i % 2 == 0).Skip(skipNum).Take(kw_jian_ge).ToArray();
            //lldw录入点位中的偶数项，并跳过前面插件孔位，取接下来4个引脚的数据，生成新的数组
            var yCoords = lldw.Where((x, i) => i % 2 != 0).Skip(skipNum).Take(kw_jian_ge).ToArray();
            //lldw录入点位中的奇数项，并跳过前面插件孔位，取接下来4个引脚的数据，生成新的数组

            Logger.AddLog("记录坐标X:" + string.Join(",", xCoords));//日志
            Logger.AddLog("记录坐标Y:" + string.Join(",", yCoords));//日志


            HOperatorSet.AffineTransPoint2d(matBoard, yCoords, xCoords, out ys_c, out xs_c);
            //根据仿射变换换算出基准孔位在当前输入的mark点时，孔位的实际坐标

            Logger.AddLog("板上坐标X:" + string.Join(",", xs_c.DArr));
            Logger.AddLog("板上坐标Y:" + string.Join(",", ys_c.DArr));

            HTuple matGrapperu;
            HOperatorSet.VectorAngleToRigid(yddw[3], yddw[2], 0, yddw[1], yddw[0], 0, out matGrapperu);
            //yddw[3]相机的中心坐标X,yddw[2]相机的中心坐标Y,yddw[1]夹爪的机械坐标,yddw[0]夹爪的机械坐标,计算出夹爪和移动相机的偏移关系


            PrintMat(matGrapperu, "");

            HOperatorSet.AffineTransPoint2d(matGrapperu, ys_c, xs_c, out ys, out xs);
            //将板上的坐标，增加夹爪信息，换算出夹爪1对应的孔位坐标

            Logger.AddLog("板上夹爪坐标X:" + string.Join(",", xs.DArr));
            Logger.AddLog("板上夹爪坐标Y:" + string.Join(",", ys.DArr));

        }


        //PrintMat方法 提取矩阵中的参数
        private static void PrintMat(HTuple mat, string name = "")
        {

            // 调用HomMat2dToAffinePar函数
            HTuple sx, sy, phi, theta, tx, ty;
            HOperatorSet.HomMat2dToAffinePar(mat, out sx, out sy, out phi, out theta, out tx, out ty);
            //HOperatorSet.HomMat2dToAffinePar 函数的作用是将一个2D非线性变换矩阵转换为对应的仿射参数
            //矩阵信息包含sx（x方向的缩放因子），sy（y方向的缩放因子），phi（水平方向的旋转角度），theta（竖直方向的旋转角度这里无作用），tx（x方向平移量），ty（y方向平移量）

            // 使用string.Format进行格式化输出
            string output = name + "	" + string.Format("缩放因子 sx: {0}, sy: {1}, 旋转角度 phi: {2}, theta: {3}, 平移量 tx: {4}, ty: {5}",
                sx.D, sy.D, phi.D, theta.D, tx.D, ty.D);
            Logger.AddLog(output);//日志
        }


        //获取标定文件中的X,Y的方法
        private static void GetCenter(string calibFileName, out HTuple centerX, out HTuple centerY)
        {
            Hommat2DReader reader = new Hommat2DReader();//新建Hommat2DReader()类
            reader.ReadHommat2DFromFile(calibFileName);//读取标定文件中的信息
            Logger.AddLog("标定文件:" + reader.GetVariablesString());//将读取的标定信息打印到日志中
            HOperatorSet.AffineTransPoint2d(reader.Hommat2DTrans, reader.CenterY, reader.CenterX, out centerY,
                out centerX);//用Halcon中的仿射变化求出标定旋转中心位置
            Logger.AddLog(string.Format("标定旋转中心位置:({0},{1})", centerX.D, centerY.D));//日志打印
        }

        public void Init(ModuleParam moduleParam)
        {
            ModuleParam = moduleParam;
        }


        //方法说明：将一个包含逗号或分号分隔的数值字符串转换为一个双精度浮点数数组。如果字符串中的某个部分不能被解析为双精度浮点数，则该部分会被视为0。
        public double[] SplitPoints(string s)
        {
            return s.Split(',', ';')
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x =>
                {
                    double v;
                    if (double.TryParse(x, out v))
                        return v;
                    return 0;
                }).ToArray();
            //s.Split(',', ';')：首先使用逗号（,）和分号（;）作为分隔符，将输入字符串s分割成子字符串数组。
            //Where(x => !string.IsNullOrWhiteSpace(x))：使用LINQ的Where方法过滤掉数组中所有空白字符串（包括空字符串、仅包含空格的字符串等），以确保只处理有效的数值字符串
            //Select(x => {...})：使用LINQ的Select方法遍历过滤后的子字符串数组。对于每个子字符串x，尝试将其转换为双精度浮点数
            //double.TryParse方法尝试将字符串x转换为双精度浮点数。如果转换成功，则返回该数值v；如果转换失败，则返回0。
            //ToArray()：最后将处理后的结果转换为一个双精度浮点数数组，并作为方法的返回值
        }
        public double MaxDistance(double[] AX, double[] AY, double[] BX, double[] BY)
        {
            // 判断各个数组长度是否相同
            if (AX.Length != AY.Length || AX.Length != BX.Length || BX.Length != BY.Length)
            {
                throw new Exception("数组长度不相等");//错误输出
            }

            double maxDistance = 0;
            for (int i = 0; i < AX.Length; i++)
            {
                double distance = Math.Sqrt(Math.Pow(AX[i] - BX[i], 2) + Math.Pow(AY[i] - BY[i], 2));//求孔位与插件点位的直线距离
                if (distance > maxDistance)//对比出最大值，并赋值给maxDistance
                {
                    maxDistance = distance;
                }
            }
            return maxDistance;//返回maxDistance
        }

        public double TransPoints(double x, double y, double c, double cx, double cy, out double fpx, out double fpy)
        {

            MathCoord.X = x;
            MathCoord.Y = y;
            MathCoord.Phi = c / 180 * Math.PI;
            HTuple hvRealXRef;
            HTuple hvRealYRef;
            HTuple hvRealFindXw;
            HTuple hvRealFindYw;
            HOperatorSet.AffineTransPoint2d(Hommat2DTrans,
                        ModeCoord.Y, ModeCoord.X,
                        out hvRealYRef, out hvRealXRef);
            HOperatorSet.AffineTransPoint2d(Hommat2DTrans,
                MathCoord.Y, MathCoord.X,
                out hvRealFindYw, out hvRealFindXw);
            OffsetX = -(hvRealXRef.D - hvRealFindXw.D);
            OffsetY = -(hvRealYRef.D - hvRealFindYw.D);
            OffsetR = -(ModeCoord.Phi - MathCoord.Phi);

            // 图像的中心点
            HOperatorSet.AreaCenter(DispImage, out var hvArea, out var hvRow, out var hvColumn);
            // 图像中心转换成机械坐标
            HOperatorSet.AffineTransPoint2d(Hommat2DTrans, hvRow, hvColumn, out hvRow, out hvColumn);

            ImageCenterX = hvColumn.D;
            ImageCenterY = hvRow.D;
            
            SelectionCordX = hvRealFindXw.D;
            SelectionCordY = hvRealFindYw.D;
            
            fpx = -ImageCenterX + SelectionCordX + cx;
            fpy = -ImageCenterY + SelectionCordY + cy;


            
            return 0;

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

        private LinkVarModel _JIA_ZHUA_HAOLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 夹爪号链接文本
        /// </summary>
        public LinkVarModel JIA_ZHUA_HAOLINKText
        {
            get => _JIA_ZHUA_HAOLINKText;
            set
            {
                Set(ref _JIA_ZHUA_HAOLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _KW_JIAN_GELINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 孔位间隔链接文本
        /// </summary>
        public LinkVarModel KW_JIAN_GELINKText
        {
            get => _KW_JIAN_GELINKText;
            set
            {
                Set(ref _KW_JIAN_GELINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _JIA_ZHUA_SHULINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 夹爪数链接文本
        /// </summary>
        public LinkVarModel JIA_ZHUA_SHULINKText
        {
            get => _JIA_ZHUA_SHULINKText;
            set
            {
                Set(ref _JIA_ZHUA_SHULINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _CJPCLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 插件批次链接文本
        /// </summary>
        public LinkVarModel CJPCLINKText
        {
            get => _CJPCLINKText;
            set
            {
                Set(ref _CJPCLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _FPXXLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 飞拍信息链接文本
        /// </summary>
        public LinkVarModel FPXXLINKText
        {
            get => _FPXXLINKText;
            set
            {
                Set(ref _FPXXLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _X1DWLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// X1相机对位链接文本
        /// </summary>
        public LinkVarModel X1DWLINKText
        {
            get => _X1DWLINKText;
            set
            {
                Set(ref _X1DWLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _YDDWLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 移动对位链接文本
        /// </summary>
        public LinkVarModel YDDWLINKText
        {
            get => _YDDWLINKText;
            set
            {
                Set(ref _YDDWLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _M1CLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 基准板mark1点坐标链接文本
        /// </summary>
        public LinkVarModel M1CLINKText
        {
            get => _M1CLINKText;
            set
            {
                Set(ref _M1CLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _M2CLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 基准板mark2点坐标链接文本
        /// </summary>
        public LinkVarModel M2CLINKText
        {
            get => _M2CLINKText;
            set
            {
                Set(ref _M2CLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _M1LINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 移动拍照mark点坐标X链接文本
        /// </summary>
        public LinkVarModel M1LINKText
        {
            get => _M1LINKText;
            set
            {
                Set(ref _M1LINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _M2LINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 移动拍照mark2点坐标链接文本
        /// </summary>
        public LinkVarModel M2LINKText
        {
            get => _M2LINKText;
            set
            {
                Set(ref _M2LINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _LLDWLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 基准板录入孔位坐标链接文本
        /// </summary>
        public LinkVarModel LLDWLINKText
        {
            get => _LLDWLINKText;
            set
            {
                Set(ref _LLDWLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _ROTBOTCALXLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 标定旋转时的机械坐标X链接文本
        /// </summary>
        public LinkVarModel ROTBOTCALXLINKText
        {
            get => _ROTBOTCALXLINKText;
            set
            {
                Set(ref _ROTBOTCALXLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _ROTBOTCALYLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 标定旋转时的机械坐标Y链接文本
        /// </summary>
        public LinkVarModel ROTBOTCALYLINKText
        {
            get => _ROTBOTCALYLINKText;
            set
            {
                Set(ref _ROTBOTCALYLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _CAL_CXLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 标定中心X链接文本
        /// </summary>
        public LinkVarModel CAL_CXLINKText
        {
            get => _CAL_CXLINKText;
            set
            {
                Set(ref _CAL_CXLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _CAL_CYLINKText = new LinkVarModel() { Value = 0 };

        /// <summary>
        /// 标定中心Y链接文本
        /// </summary>
        public LinkVarModel CAL_CYLINKText
        {
            get => _CAL_CYLINKText;
            set
            {
                Set(ref _CAL_CYLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _FPWZXLINKText = new LinkVarModel() { Value = 0 };
        /// <summary>
        /// 飞拍位置X链接文本
        /// </summary>
        public LinkVarModel FPWZXLINKText
        {
            get => _FPWZXLINKText;
            set
            {
                Set(ref _FPWZXLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _XLINKText = new LinkVarModel() { Value = 0 };
        /// <summary>
        /// 模板匹配X链接文本
        /// </summary>
        public LinkVarModel XLINKText
        {
            get => _XLINKText ?? (_XLINKText = new LinkVarModel() { Value = 0 });
            set
            {
                Set(ref _XLINKText, value);
                RaisePropertyChanged();
            }
        }



        private LinkVarModel _YLINKText = new LinkVarModel() { Value = 0 };
        /// <summary>
        /// 模板匹配Y链接文本
        /// </summary>
        public LinkVarModel YLINKText
        {
            get => _YLINKText ?? (_YLINKText = new LinkVarModel() { Value = 0 });
            set
            {
                Set(ref _YLINKText, value);
                RaisePropertyChanged();
            }
        }

        private LinkVarModel _CLINKText = new LinkVarModel() { Value = 0 };
        /// <summary>
        /// 模板匹配旋转链接文本
        /// </summary>
        public LinkVarModel CLINKText
        {
            get => _CLINKText ?? (_CLINKText = new LinkVarModel() { Value = 0 });
            set
            {
                Set(ref _CLINKText, value);
                RaisePropertyChanged();
            }
        }

        private string _Hommat2DFilePath = "数据链接";

        public string Hommat2DFilePath
        {
            get => _Hommat2DFilePath;
            set
            {
                Set(ref _Hommat2DFilePath, value);
                RaisePropertyChanged();
            }
        }

        private string _CoordinateFilePath = "";

        /// <summary>
        /// 坐标文件路径
        /// </summary>
        public string CoordinateFilePath
        {
            get => _CoordinateFilePath;
            set
            {
                Set(ref _CoordinateFilePath, value);
                RaisePropertyChanged();
            }
        }

        private HTuple _Hommat2DTrans = new HTuple();

        public HTuple Hommat2DTrans
        {
            get => _Hommat2DTrans;
            set => _Hommat2DTrans = value;
        }

        private double _CenterX = -999;

        public double CenterX
        {
            get => _CenterX;
            set => _CenterX = value;
        }

        private double _CenterY = -999;

        public double CenterY
        {
            get => _CenterY;
            set => _CenterY = value;
        }
        public double ImageCenterX { get; set; }
        public double ImageCenterY { get; set; }

        public double CurrentRotateCenterX { get; set; }
        public double CurrentRotateCenterY { get; set; }
        public double SelectionCordX { get; set; }
        public double SelectionCordY { get; set; }


        private bool _EnableRotateCenter = false;

        public bool EnableRotateCenter
        {
            get => _EnableRotateCenter;
            set => _EnableRotateCenter = value;
        }

        private double _OffsetX;

        public double OffsetX
        {
            get => _OffsetX;
            set => _OffsetX = value;
        }

        private double _OffsetY;

        public double OffsetY
        {
            get => _OffsetY;
            set => _OffsetY = value;
        }

        private double _OffsetR;

        public double OffsetR
        {
            get => _OffsetR;
            set => _OffsetR = value;
        }
        #endregion

        #region Command

        public override void Loaded()
        {
            base.Loaded();
            if (!(ModuleView is Views.DipTool view)) return;
            if (view.mWindowH == null)
            {
                view.mWindowH = new VMHWindowControl();
                view.winFormHost.Child = view.mWindowH;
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

        private void OnVarChanged(VarChangedEventParamModel obj)
        {
            switch (obj.SendName.Split(',')[1])
            {
                case "InputImageLink":
                    InputImageLinkText = obj.LinkName;
                    break;
                case "JIA_ZHUA_HAOLINK":
                    JIA_ZHUA_HAOLINKText.Text = obj.LinkName;
                    break;
                case "KW_JIAN_GELINK":
                    KW_JIAN_GELINKText.Text = obj.LinkName;
                    break;
                case "JIA_ZHUA_SHULINK":
                    JIA_ZHUA_SHULINKText.Text = obj.LinkName;
                    break;
                case "CJPCLINK":
                    CJPCLINKText.Text = obj.LinkName;
                    break;
                case "FPXXLINK":
                    FPXXLINKText.Text = obj.LinkName;
                    break;
                case "X1DWLINK":
                    X1DWLINKText.Text = obj.LinkName;
                    break;
                case "YDDWLINK":
                    YDDWLINKText.Text = obj.LinkName;
                    break;
                case "M1CLINK":
                    M1CLINKText.Text = obj.LinkName;
                    break;
                case "M2CLINK":
                    M2CLINKText.Text = obj.LinkName;
                    break;
                case "M1LINK":
                    M1LINKText.Text = obj.LinkName;
                    break;
                case "M2LINK":
                    M2LINKText.Text = obj.LinkName;
                    break;
                case "LLDWLINK":
                    LLDWLINKText.Text = obj.LinkName;
                    break;
                case "ROTBOTCALXLINK":
                    ROTBOTCALXLINKText.Text = obj.LinkName;
                    break;
                case "ROTBOTCALYLINK":
                    ROTBOTCALYLINKText.Text = obj.LinkName;
                    break;
                case "CAL_CXLINK":
                    CAL_CXLINKText.Text = obj.LinkName;
                    break;
                case "CAL_CYLINK":
                    CAL_CYLINKText.Text = obj.LinkName;
                    break;
                case "FPWZXLINK":
                    FPWZXLINKText.Text = obj.LinkName;
                    break;
                case "XLINK":
                    XLINKText.Text = obj.LinkName;
                    break;

                case "YLINK":
                    YLINKText.Text = obj.LinkName;
                    break;
                case "CLINK":
                    CLINKText.Text = obj.LinkName;
                    break;
                default:
                    break;
            }
        }

        [NonSerialized] private CommandBase _LinkCommand;

        public CommandBase LinkCommand
        {
            get
            {
                if (_LinkCommand != null) return _LinkCommand;
                //以GUID+类名作为筛选器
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
                        case eLinkCommand.JIA_ZHUA_HAOLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "int,int[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},JIA_ZHUA_HAOLINK");
                            break;
                        case eLinkCommand.KW_JIAN_GELINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "int,int[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},KW_JIAN_GELINK");
                            break;
                        case eLinkCommand.JIA_ZHUA_SHULINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "int,int[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},JIA_ZHUA_SHULINK");
                            break;
                        case eLinkCommand.CJPCLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "int,int[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CJPCLINK");
                            break;
                        case eLinkCommand.FPXXLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},FPXXLINK");
                            break;
                        case eLinkCommand.X1DWLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},X1DWLINK");
                            break;
                        case eLinkCommand.YDDWLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},YDDWLINK");
                            break;
                        case eLinkCommand.M1CLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},M1CLINK");
                            break;
                        case eLinkCommand.M2CLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},M2CLINK");
                            break;
                        case eLinkCommand.M1LINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},M1LINK");
                            break;
                        case eLinkCommand.M2LINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},M2LINK");
                            break;
                        case eLinkCommand.LLDWLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},LLDWLINK");
                            break;
                        case eLinkCommand.ROTBOTCALXLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "float,float[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},ROTBOTCALXLINK");
                            break;
                        case eLinkCommand.ROTBOTCALYLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "float,float[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},ROTBOTCALYLINK");
                            break;
                        case eLinkCommand.CAL_CXLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "float,float[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CAL_CXLINK");
                            break;
                        case eLinkCommand.CAL_CYLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "float,float[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CAL_CYLINK");
                            break;
                        case eLinkCommand.FPWZXLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "string,string[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},FPWZXLINK");
                            break;
                        case eLinkCommand.XLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},XLINK");
                            break;
                        case eLinkCommand.YLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},YLINK");
                            break;
                        case eLinkCommand.CLINK:
                            CommonMethods.GetModuleList(ModuleParam, VarLinkViewModel.Ins.Modules,
                                "double,double[]");
                            EventMgr.Ins.GetEvent<OpenVarLinkViewEvent>().Publish($"{ModuleGuid},CLINK");
                            break;
                        default:
                            break;
                    }
                });

                return _LinkCommand;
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

        [NonSerialized] private CommandBase _BrowseCoordinateFileCommand;

        /// <summary>
        /// 浏览坐标文件命令
        /// </summary>
        public CommandBase BrowseCoordinateFileCommand
        {
            get
            {
                return _BrowseCoordinateFileCommand ?? (_BrowseCoordinateFileCommand = new CommandBase((obj) =>
                {
                    var dialog = new SaveFileDialog();
                    dialog.Filter = "JSON文件(*.json)|*.json|所有文件(*.*)|*.*";
                    dialog.DefaultExt = "json";
                    dialog.AddExtension = true;
                    
                    if (!string.IsNullOrEmpty(CoordinateFilePath))
                    {
                        dialog.InitialDirectory = Path.GetDirectoryName(CoordinateFilePath);
                        dialog.FileName = Path.GetFileName(CoordinateFilePath);
                    }
                    else
                    {
                        dialog.FileName = "坐标数据.json";
                    }
                    
                    if (dialog.ShowDialog() == DialogResult.OK)
                    {
                        CoordinateFilePath = dialog.FileName;
                    }
                }));
            }
        }

        private bool LoadCalibTuple()
        {
            // 判断文件是否存在
            if (!File.Exists(Hommat2DFilePath))
            {
                Logger.AddLog($"标定结果文件{Hommat2DFilePath}不存在！");
                return false;
            }
            else
            {
                Logger.AddLog($"标定结果文件{Hommat2DFilePath})存在！");
            }
            HOperatorSet.ReadTuple(Hommat2DFilePath, out var hTuple);
            if ((hTuple == null) || (hTuple.Length < 1)) return false;
            if (hTuple.Length > 1)
            {
                if (hTuple.Length > 1)
                {
                    HOperatorSet.TupleSelectRange(hTuple, 0, 5, out var n);
                    Hommat2DTrans = n;
                    CenterX = hTuple[hTuple.Length - 2].D;
                    CenterY = hTuple[hTuple.Length - 1].D;
                }
            }
            else
            {
                Hommat2DTrans = hTuple[0];
            }
            return true;
        }

        #endregion

        #region Method

        /// <summary>
        /// 获取模板坐标
        /// </summary>
        private void GetModeCoord()
        {
            var index = Prj.ModuleList.IndexOf(this);
            for (var i = index - 1; i >= 0; i--)
            {
                if (!Prj.ModuleList[i].ModuleParam.ModuleName.StartsWith("模板匹配")) continue;
                ModeCoord = Prj.ModuleList[i].ModeCoord;
                return;
            }
        }

        #endregion
    }
}
public class Hommat2DReader//GetCenter方法中调用，读取标定文件中的信息
{
    public HTuple Hommat2DTrans { get; private set; }//定义Halcon矩阵，并给予属性
    public double CenterX { get; private set; }
    public double CenterY { get; private set; }
    public double TemplateRealX { get; private set; }
    public double TemplateRealY { get; private set; }

    public string GetVariablesString()//返回5个数值、变换矩阵关系、中心坐标X、Y
    {
        // Construct a string with the values of the internal variables
        return "Hommat2DTrans: " + Hommat2DTrans + "\n" +
               "CenterX: " + CenterX + "\n" +
               "CenterY: " + CenterY + "\n" +
               "TemplateRealX: " + TemplateRealX + "\n" +
               "TemplateRealY: " + TemplateRealY;
    }

    public bool ReadHommat2DFromFile(string fileName)//读取标定文件信息
    {
        // Initialize HTuple to null
        HTuple hTuple = null;

        // Read the tuple from the file
        HOperatorSet.ReadTuple(fileName, out hTuple);//确认标定文件中的数组

        // Check if the tuple is null or has less than 1 element
        if (hTuple == null || hTuple.Length < 1)
        {
            return false;
        }

        // Process the tuple based on its length
        if (hTuple.Length > 1)
        {
            // Select a range of elements from the tuple
            HTuple n;
            HOperatorSet.TupleSelectRange(hTuple, 0, 5, out n);//Halcon中的TupleSelectRange方法，读取hTuple，从第0到第5的内容存放到n中
            Hommat2DTrans = n;

            // Extract the specific values from the tuple
            TemplateRealX = hTuple[hTuple.Length - 4].D;//标定文件中的X关系
            TemplateRealY = hTuple[hTuple.Length - 3].D;//标定文件中的Y坐标
            CenterX = hTuple[hTuple.Length - 2].D;//标定文件中的旋转中心X坐标
            CenterY = hTuple[hTuple.Length - 1].D;//标定文件中的旋转中心Y坐标
        }
        else
        {
            // If the tuple has only one element, assign it to Hommat2DTrans
            Hommat2DTrans = hTuple[0];
        }

        return true; // Successfully read and processed the file
    }
}