using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HalconDotNet;
using VM.Halcon.Model;
using VM.Start.Models;
using VM.Start.Services;

namespace VM.Start.Common
{
    /// <summary>测量函数</summary>
    public class Meas
    {
        /// <summary>
        /// 检测直线 增加屏蔽区域 magical20171028
        /// </summary>
        /// <param name="image">检测图像</param>
        /// <param name="line">输入检测直线区域</param>
        /// <param name="meas">形态参数</param>
        /// <param name="outLine">输出直线</param>
        /// <param name="outR">输出行点</param>
        /// <param name="outC">输出列点</param>
        /// <param name="outXld">输出检测轮廓</param>
        /// <param name="disableRegion">屏蔽区域 可选</param>
        /// <param name="isPaint">对屏蔽区域进行喷绘 可选</param>
        public static void MeasLine(
            HImage image,
            ROILine line,
            MeasInfoModel meas,
            ROILine outLine,
            out HTuple outR,
            out HTuple outC,
            out HXLDCont outXld,
            HRegion disableRegion = null
        )
        {
            HMetrologyModel MetroModel = new HMetrologyModel();
            try
            {
                HTuple lineResult = new HTuple();
                HTuple lineInfo = (
                    new HTuple(new double[] { line.StartY, line.StartX, line.EndY, line.EndX })
                );
                //最强边的计算
                if (meas.ParamValue[1] == "strongest")
                {
                    MeasLine1D(
                        image,
                        line,
                        meas,
                        out outLine,
                        out outR,
                        out outC,
                        out outXld,
                        disableRegion
                    );
                    return;
                }

                //降低直线拟合的最低得分
                MetroModel.AddMetrologyObjectGeneric(
                    new HTuple("line"),
                    lineInfo,
                    new HTuple(meas.Length1),
                    new HTuple(meas.Length2),
                    new HTuple(1), //滤波
                    new HTuple(meas.Threshold),
                    meas.ParamName,
                    meas.ParamValue
                );
                MetroModel.SetMetrologyObjectParam(0, "min_score", 0.1);
                /// 分数阈值
                if (disableRegion != null)
                {
                    MetroModel.ApplyMetrologyModel(image);
                    //单个测量区域 刚好 有一大半在屏蔽区域,一小部分在有效区域,这时候也会测出一个点这个点在屏蔽区域内,导致精度损失约为1个像素左右.需要喷绘之后,再进行点是否在屏蔽区域判断
                    outXld = MetroModel.GetMetrologyObjectMeasures(
                        "all",
                        "all",
                        out outR,
                        out outC
                    );
                    List<double> tempOutR = new List<double>(),
                        tempOutC = new List<double>();
                    for (int i = 0; i < outR.DArr.Length - 1; i++)
                    {
                        //0 表示没有包含
                        if (disableRegion.TestRegionPoint(outR[i].D, outC[i].D) == 0)
                        {
                            tempOutR.Add(outR[i].D);
                            tempOutC.Add(outC[i].D);
                        }
                    }

                    outR = new HTuple(tempOutR.ToArray());
                    outC = new HTuple(tempOutC.ToArray());
                }
                else
                {
                    MetroModel.ApplyMetrologyModel(image);
                    outXld = MetroModel.GetMetrologyObjectMeasures(
                        "all",
                        "all",
                        out outR,
                        out outC
                    );
                }

                lineResult = MetroModel.GetMetrologyObjectResult(
                    new HTuple("all"),
                    new HTuple("all"),
                    new HTuple("result_type"),
                    new HTuple("all_param")
                );
                if (lineResult.TupleLength() >= 4)
                {
                    outLine.StartY = Math.Round(lineResult[0].D, 4);
                    outLine.StartX = Math.Round(lineResult[1].D, 4);
                    outLine.EndY = Math.Round(lineResult[2].D, 4);
                    outLine.EndX = Math.Round(lineResult[3].D, 4);
                    outLine.MidX = (outLine.StartX + outLine.EndX) / 2;
                    outLine.MidY = (outLine.StartY + outLine.EndY) / 2;
                    outLine.Phi = Math.Round(
                        HMisc.AngleLx(outLine.StartY, outLine.StartX, outLine.EndY, outLine.EndX),
                        4
                    );
                    outLine.Dist = Math.Round(
                        HMisc.DistancePp(
                            outLine.StartX,
                            outLine.StartY,
                            outLine.EndX,
                            outLine.EndY
                        ),
                        4
                    );
                    outLine.Y = outR;
                    outLine.X = outC;
                    outLine.Nx = outLine.EndX - outLine.StartX;
                    outLine.Ny = outLine.StartY - outLine.EndY;
                }
                else
                {
                    if (Fit.FitLine(outR.ToDArr().ToList(), outC.ToDArr().ToList(), out outLine))
                        outLine = line;
                }

                MetroModel.Dispose();
            }
            catch (Exception ex)
            {
                outLine = line;
                outR = new HTuple();
                outC = new HTuple();
                outXld = new HXLDCont();
                MetroModel.Dispose();
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 一维测量算子,检测直线.再利用halcon的拟合直线算法拟合直线 主要用于最强边缘的测量
        /// </summary>
        /// <param name="image"></param>
        /// <param name="line"></param>
        /// <param name="meas"></param>
        /// <param name="outLine"></param>
        /// <param name="outR"></param>
        /// <param name="outC"></param>
        /// <param name="outXld"></param>
        /// <param name="disableRegion"></param>
        /// <param name="isPaint"></param>
        public static void MeasLine1D(
            HImage image,
            ROILine line,
            MeasInfoModel meas,
            out ROILine outLine,
            out HTuple outR,
            out HTuple outC,
            out HXLDCont outXld,
            HRegion disableRegion = null,
            bool isPaint = true
        )
        {
            //outLine = line;
            outR = new HTuple();
            outC = new HTuple();
            outXld = new HXLDCont();
            HMeasure mea = new HMeasure();
            List<double> outRList = new List<double>();
            List<double> outCList = new List<double>();
            // 只有 PaintRegion 新建的对象才归本方法释放；disableRegion==null 时 tempImage 直接引用入参 image，禁止释放。
            HImage ownedTemp = null;
            HImage tempImage =
                disableRegion != null
                    ? (ownedTemp = disableRegion.PaintRegion(image, 0d, "fill"))
                    : image; //将屏蔽区域喷绘为0
            double angle = HMisc.AngleLx(line.StartY, line.StartX, line.EndY, line.EndX); //注意下这里的角度
            double points =
            (
                (
                    HMisc.DistancePp(line.StartY, line.StartX, line.EndY, line.EndX)
                    - 2 * meas.Length2
                ) / meas.MeasDis
            ) + 1;
            double measDis =
            (
                HMisc.DistancePp(line.StartY, line.StartX, line.EndY, line.EndX)
                - 2 * meas.Length2
            ) / points;
            for (int i = 0; i <= points; i++)
            {
                double rectRowC = line.StartY + (meas.Length2 - i * measDis) * Math.Sin(angle);
                double rectColC = line.StartX + (meas.Length2 + i * measDis) * Math.Cos(angle);
                outXld.GenRectangle2ContourXld(
                    rectRowC,
                    rectColC,
                    angle - Math.PI / 2,
                    meas.Length1,
                    meas.Length2
                );
                image.GetImageSize(out int width, out int height);
                mea.GenMeasureRectangle2(
                    rectRowC,
                    rectColC,
                    angle - Math.PI / 2,
                    meas.Length1,
                    meas.Length2,
                    width,
                    height,
                    "nearest_neighbor"
                );
                mea.MeasurePos(
                    tempImage,
                    1,
                    meas.Threshold,
                    meas.ParamValue[0],
                    "all",
                    out HTuple rowEdge,
                    out HTuple columnEdge,
                    out HTuple amplitude,
                    out HTuple distance
                );
                mea.Dispose();
                if (amplitude != null & amplitude.Length > 0)
                {
                    // amplitude.TupleSort();
                    HTuple HIndex = amplitude.TupleAbs().TupleSortIndex();
                    outRList.Add(rowEdge[HIndex[HIndex.Length - 1].I]);
                    outCList.Add(columnEdge[HIndex[HIndex.Length - 1].I]);
                }
            }

            outR = new HTuple(outRList.ToArray());
            outC = new HTuple(outCList.ToArray());
            if (disableRegion != null)
            {
                List<double> tempOutR = new List<double>(),
                    tempOutC = new List<double>();
                for (int i = 0; i < outR.DArr.Length - 1; i++)
                {
                    if (disableRegion.TestRegionPoint(outR[i].D, outC[i].D) == 0) //0 表示没有包含
                    {
                        tempOutR.Add(outR[i].D);
                        tempOutC.Add(outC[i].D);
                    }
                }

                outR = new HTuple(tempOutR.ToArray());
                outC = new HTuple(tempOutC.ToArray());
            }

            if (outR.Length > 0)
            {
                Fit.FitLine(outRList, outCList, out outLine);
            }
            else
            {
                outLine = line;
            }
            ownedTemp?.Dispose();
        }

        /// <summary>
        /// 检测圆
        /// </summary>
        /// <param name="image">输入图像</param>
        /// <param name="circel">输入圆</param>
        /// <param name="meas">输入形态学</param>
        /// <param name="outCircle">输出圆</param>
        /// <param name="outR">输出行坐标</param>
        /// <param name="outC">输出列坐标</param>
        /// <param name="outXld">输出检测轮廓</param>
        public static void MeasCircle(
            HImage image,
            ROICircle circel,
            MeasInfoModel meas,
            HRegion disableRegion,
            ROICircle outCircle,
            out HTuple outR,
            out HTuple outC,
            out HXLDCont outXld
        )
        {
            HMetrologyModel MetroModel = new HMetrologyModel();
            try
            {
                HTuple CircleResult = new HTuple();
                HTuple Circle_Info = new HTuple();
                Circle_Info.Append(
                    new HTuple(new double[] { circel.CenterY, circel.CenterX, circel.Radius })
                );
                MetroModel.AddMetrologyObjectGeneric(
                    new HTuple("circle"),
                    Circle_Info,
                    new HTuple(meas.Length1),
                    new HTuple(meas.Length2),
                    new HTuple(meas.PointsOrder + 1),
                    new HTuple(meas.Threshold),
                    meas.ParamName,
                    meas.ParamValue
                );
                MetroModel.ApplyMetrologyModel(image);
                outXld = MetroModel.GetMetrologyObjectMeasures("all", "all", out outR, out outC);
                if (
                    disableRegion != null
                    && disableRegion.IsInitialized()
                    && disableRegion.Area > 0
                    && outR.Length > 0
                )
                {
                    List<double> tempOutR = new List<double>(),
                        tempOutC = new List<double>();
                    for (int i = 0; i < outR.DArr.Length - 1; i++)
                    {
                        //0 表示没有包含
                        if (disableRegion.TestRegionPoint(outR[i].D, outC[i].D) == 0)
                        {
                            tempOutR.Add(outR[i].D);
                            tempOutC.Add(outC[i].D);
                        }
                    }

                    outR = new HTuple(tempOutR.ToArray());
                    outC = new HTuple(tempOutC.ToArray());
                    Fit.FitCircle1(outR.ToDArr().ToList(), outC.ToDArr().ToList(), outCircle);
                    //outXld = outCircle.genXLD();
                }
                else
                {
                    CircleResult = MetroModel.GetMetrologyObjectResult(
                        new HTuple("all"),
                        new HTuple("all"),
                        new HTuple("result_type"),
                        new HTuple("all_param")
                    );
                    if (CircleResult.TupleLength() >= 3)
                    {
                        outCircle.CenterY = Math.Round(CircleResult[0].D, 4);
                        outCircle.CenterX = Math.Round(CircleResult[1].D, 4);
                        outCircle.Radius = Math.Round(CircleResult[2].D, 4);
                    }
                    else
                    {
                        Fit.FitCircle1(outR.ToDArr().ToList(), outC.ToDArr().ToList(), outCircle);
                    }
                }

                MetroModel.Dispose();
            }
            catch (Exception ex)
            {
                outCircle = circel;
                outR = new HTuple();
                outC = new HTuple();
                outXld = new HXLDCont();
                MetroModel.Dispose();
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 检测椭圆
        /// </summary>
        /// <param name="image">输入图像</param>
        /// <param name="inEllipse">输入椭圆</param>
        /// <param name="meas">输入形态学</param>
        /// <param name="outEllipse">输出椭圆</param>
        /// <param name="outR">输出行坐标</param>
        /// <param name="outC">输出列坐标</param>
        /// <param name="outXld">输出检测轮廓</param>
        public static void MeasEllipse(
            HImage image,
            Ellipse_Info inEllipse,
            Meas_Info meas,
            out Ellipse_Info outEllipse,
            out HTuple outR,
            out HTuple outC,
            out HXLDCont outXld
        )
        {
            HMetrologyModel MetroModel = new HMetrologyModel();
            try
            {
                outEllipse = new Ellipse_Info();
                HTuple EllipseResult = new HTuple();
                HTuple Ellipse_Info = new HTuple();
                Ellipse_Info.Append(
                    new HTuple(
                        new double[]
                        {
                            inEllipse.CenterY,
                            inEllipse.CenterX,
                            inEllipse.Phi,
                            inEllipse.Radius1,
                            inEllipse.Radius2
                        }
                    )
                );
                //MetroModel.AddMetrologyObjectGeneric(new HTuple("ellipse"), Ellipse_Info, new HTuple(meas.Length1),
                //    new HTuple(meas.Length2), new HTuple(1), new HTuple(meas.Threshold)
                //    , meas.ParamName, meas.ParamValue);
                MetroModel.AddMetrologyObjectEllipseMeasure(
                    new HTuple(inEllipse.CenterY),
                    new HTuple(inEllipse.CenterX),
                    new HTuple(inEllipse.Phi),
                    new HTuple(inEllipse.Radius1),
                    new HTuple(inEllipse.Radius2),
                    new HTuple(meas.Length1),
                    new HTuple(meas.Length2),
                    new HTuple(1),
                    new HTuple(meas.Threshold),
                    meas.ParamName,
                    meas.ParamValue
                );
                MetroModel.SetMetrologyObjectParam("all", "max_num_iterations", 70);
                MetroModel.ApplyMetrologyModel(image);
                outXld = MetroModel.GetMetrologyObjectMeasures("all", "all", out outR, out outC);
                EllipseResult = MetroModel.GetMetrologyObjectResult(
                    new HTuple("all"),
                    new HTuple("all"),
                    new HTuple("result_type"),
                    new HTuple("all_param")
                );
                if (EllipseResult.TupleLength() >= 4)
                {
                    outEllipse.CenterY = EllipseResult[0].D;
                    outEllipse.CenterX = EllipseResult[1].D;
                    outEllipse.Phi = EllipseResult[2].D;
                    outEllipse.Radius1 = EllipseResult[3].D;
                    outEllipse.Radius2 = EllipseResult[4].D;
                }

                MetroModel.Dispose();
            }
            catch (Exception ex)
            {
                outEllipse = inEllipse;
                outR = new HTuple();
                outC = new HTuple();
                outXld = new HXLDCont();
                MetroModel.Dispose();
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 边缘对检测
        /// </summary>
        /// <param name="image">输入图像</param>
        /// <param name="inCross">输入矩形框中心</param>
        /// <param name="meas">形态学参数</param>
        /// <param name="lstLine">返回直线列表</param>
        /// <param name="lstWidth">直线长度</param>
        /// <param name="lstDistance">直线间隔</param>
        /// <param name="outXld">直线轮廓</param>
        public static void MeasPairs(
            HImage image,
            ROIRectangle2 inRectangle2,
            Meas_Info meas,
            out List<ROILine> lstLine,
            out List<double> lstWidth,
            out List<double> lstDistance,
            out HXLDCont outXld
        )
        {
            HMeasure hMeas = new HMeasure();
            image.GetImageSize(out int width, out int height);
            lstLine = new List<ROILine>();
            lstWidth = new List<double>();
            lstDistance = new List<double>();
            outXld = new HXLDCont();
            outXld.GenEmptyObj();
            try
            {
                string tempStr1 = meas.ParamValue[0].S == "negative" ? "all" : "negative_strongest";
                string tempStr2 =
                    meas.ParamValue[1].S == "strongest" ? "all" : meas.ParamValue[1].S;
                hMeas.GenMeasureRectangle2(
                    inRectangle2.MidR,
                    inRectangle2.MidC,
                    inRectangle2.Phi,
                    inRectangle2.Length1,
                    inRectangle2.Length2,
                    width,
                    height,
                    "nearest_neighbor"
                );
                //产生测量对象句柄
                HOperatorSet.GenMeasureRectangle2(
                    inRectangle2.MidR,
                    inRectangle2.MidC,
                    inRectangle2.Phi,
                    inRectangle2.Length1,
                    inRectangle2.Length2,
                    width,
                    height,
                    "nearest_neighbor",
                    out HTuple _Measure
                );
                HOperatorSet.MeasurePairs(
                    image,
                    _Measure,
                    1,
                    30,
                    tempStr1,
                    tempStr2,
                    out HTuple rowEdgeFirst, //第1条边中心的行坐标
                    out HTuple columnEdgeFirst, //第1条边中心的列坐标
                    out HTuple amplitudeFirst, //第1条边的边缘振幅（带符号）
                    out HTuple rowEdgeSecond, //第2条边中心的行坐标
                    out HTuple columnEdgeSecond, //第2条边中心的列坐标
                    out HTuple amplitudeSecond, //第2条边的边幅值(带符号)
                    out HTuple intraDistance, //边对的边之间的距离
                    out HTuple interDistance
                ); //连续边对之间的距离

                //hMeas.MeasurePos(image,    //测量图像
                //1,                            //高斯平滑0-100
                //meas.Threshold,        //最小边振幅
                //tempStr1,                     //边对的灰色值过渡类型 "all""all_strongest""negative""negative_strongest""positive""positive_strongest"
                //tempStr2,                     //选择边对 "all""first""last"
                ////out HTuple rowEdgeFirst,      //第1条边中心的行坐标
                ////out HTuple columnEdgeFirst,   //第1条边中心的列坐标
                ////out HTuple amplitudeFirst,    //第1条边的边缘振幅（带符号）
                ////out HTuple rowEdgeSecond,     //第2条边中心的行坐标
                //out HTuple columnEdgeSecond,  //第2条边中心的列坐标
                //out HTuple amplitudeSecond,   //第2条边的边幅值(带符号)
                //out HTuple intraDistance,     //边对的边之间的距离
                //out HTuple interDistance);    //连续边对之间的距离
                //hMeas.MeasurePairs(image,    //测量图像
                //    1,                            //高斯平滑0-100
                //    meas.Threshold,        //最小边振幅
                //    tempStr1,                     //边对的灰色值过渡类型 "all""all_strongest""negative""negative_strongest""positive""positive_strongest"
                //    tempStr2,                     //选择边对 "all""first""last"
                //    out HTuple rowEdgeFirst,      //第1条边中心的行坐标
                //    out HTuple columnEdgeFirst,   //第1条边中心的列坐标
                //    out HTuple amplitudeFirst,    //第1条边的边缘振幅（带符号）
                //    out HTuple rowEdgeSecond,     //第2条边中心的行坐标
                //    out HTuple columnEdgeSecond,  //第2条边中心的列坐标
                //    out HTuple amplitudeSecond,   //第2条边的边幅值(带符号)
                //    out HTuple intraDistance,     //边对的边之间的距离
                //    out HTuple interDistance);    //连续边对之间的距离
                if (rowEdgeFirst.Length > 0)
                {
                    for (int i = 0; i < rowEdgeFirst.Length; i++)
                    {
                        ROILine temp = new ROILine(
                            rowEdgeFirst[i].D,
                            columnEdgeFirst[i].D,
                            rowEdgeSecond[i].D,
                            columnEdgeSecond[i].D
                        );
                        lstLine.Add(temp);
                        using (HXLDCont xld = new HXLDCont())
                        {
                            HTuple row = (new HTuple(rowEdgeFirst[i].D)).TupleConcat(
                                rowEdgeSecond[i].D
                            );
                            HTuple col = (new HTuple(columnEdgeFirst[i].D)).TupleConcat(
                                columnEdgeSecond[i].D
                            );
                            xld.GenContourPolygonXld(row, col);
                            outXld = outXld.ConcatObj(xld);
                        }
                    }

                    lstWidth = intraDistance.ToDArr().ToList();
                    lstDistance = interDistance.ToDArr().ToList();
                }
            }
            catch (Exception ex)
            {
                Debug.Write(ex.Message);
            }
            finally
            {
                hMeas.Dispose();
            }
        }

        public static void MeasRect2(
            HObject ho_Image,
            out HXLDCont ho_Arrow,
            out HObject ho_Rectangle2Contour,
            out HObject ho_ruleContours,
            HTuple hv_Row,
            HTuple hv_Column,
            HTuple hv_Phi,
            HTuple hv_Length1,
            HTuple hv_Length2,
            HTuple hv_MeasureCliperNum,
            HTuple hv_MeasureLength1,
            HTuple hv_MeasureLength2,
            HTuple hv_MeasureSigma,
            HTuple hv_MeasureThreshold,
            HTuple hv_MeasureTransition,
            HTuple hv_MeasureSelect,
            out HTuple hv_RectRow,
            out HTuple hv_RectCol,
            out HTuple hv_RectPhi,
            out HTuple hv_Len1,
            out HTuple hv_Len2,
            out HTuple hv_Rows,
            out HTuple hv_Columns
        )
        {
            try
            {
                HTuple hv_RowEx = null,
                    hv_ColEx = null,
                    hv_beginRow = null;
                HTuple hv_beginCol = null,
                    hv_EndRow = null,
                    hv_EndCol = null;
                HTuple hv_MetrologyHandle = null,
                    hv_Width = null,
                    hv_Height = null;
                HTuple hv_Index = null,
                    hv_Rectangle2Parameter = null;
                // Initialize local and output iconic variables
                //HOperatorSet.GenEmptyObj(out ho_Arrow);
                HOperatorSet.GenEmptyObj(out ho_Rectangle2Contour);
                HOperatorSet.GenEmptyObj(out ho_ruleContours);
                hv_RectRow = new HTuple();
                hv_RectCol = new HTuple();
                hv_RectPhi = new HTuple();
                hv_Len1 = new HTuple();
                hv_Len2 = new HTuple();
                hv_RowEx = hv_Row - ((hv_Phi.TupleSin()) * hv_Length1);
                hv_ColEx = hv_Column + ((hv_Phi.TupleCos()) * hv_Length1);

                hv_beginRow = hv_RowEx + ((hv_Phi.TupleSin()) * hv_MeasureLength1);
                hv_beginCol = hv_ColEx - ((hv_Phi.TupleCos()) * hv_MeasureLength1);
                hv_EndRow = hv_RowEx - ((hv_Phi.TupleSin()) * hv_MeasureLength1);
                hv_EndCol = hv_ColEx + ((hv_Phi.TupleCos()) * hv_MeasureLength1);
                //ho_Arrow.Dispose();
                Gen.GenArrow(
                    out ho_Arrow,
                    hv_beginRow,
                    hv_beginCol,
                    hv_EndRow,
                    hv_EndCol,
                    hv_MeasureLength2 * 2,
                    hv_MeasureLength2 * 2
                );
                //创建2维测量
                HOperatorSet.CreateMetrologyModel(out hv_MetrologyHandle);
                HOperatorSet.GetImageSize(ho_Image, out hv_Width, out hv_Height);
                HOperatorSet.SetMetrologyModelImageSize(hv_MetrologyHandle, hv_Width, hv_Height);
                //加载方向矩形2维测量
                HOperatorSet.AddMetrologyObjectRectangle2Measure(
                    hv_MetrologyHandle,
                    hv_Row,
                    hv_Column,
                    hv_Phi,
                    hv_Length1,
                    hv_Length2,
                    hv_MeasureLength1,
                    hv_MeasureLength2,
                    hv_MeasureSigma,
                    hv_MeasureThreshold,
                    new HTuple(),
                    new HTuple(),
                    out hv_Index
                );
                //卡尺搜索模式 positive：白到黑   negative：黑到白
                HOperatorSet.SetMetrologyObjectParam(
                    hv_MetrologyHandle,
                    "all",
                    "measure_transition",
                    hv_MeasureTransition
                );
                //卡尺选择边缘点
                HOperatorSet.SetMetrologyObjectParam(
                    hv_MetrologyHandle,
                    "all",
                    "measure_select",
                    hv_MeasureSelect
                );
                //卡尺间隔
                HOperatorSet.SetMetrologyObjectParam(
                    hv_MetrologyHandle,
                    "all",
                    "measure_distance",
                    hv_MeasureCliperNum
                );
                //图像加载到2维测量中
                HOperatorSet.ApplyMetrologyModel(ho_Image, hv_MetrologyHandle);
                //拟合线结果
                HOperatorSet.GetMetrologyObjectResult(
                    hv_MetrologyHandle,
                    "all",
                    "all",
                    "result_type",
                    "all_param",
                    out hv_Rectangle2Parameter
                );
                if ((int)(new HTuple(hv_Rectangle2Parameter.TupleGreater(5))) != 0)
                {
                    hv_RectRow = hv_Rectangle2Parameter[0];
                    hv_RectCol = hv_Rectangle2Parameter[1];
                    hv_RectPhi = hv_Rectangle2Parameter[2];
                    hv_Len1 = hv_Rectangle2Parameter[3];
                    hv_Len2 = hv_Rectangle2Parameter[4];
                }

                //拟合方向矩形图形
                ho_Rectangle2Contour.Dispose();
                HOperatorSet.GetMetrologyObjectResultContour(
                    out ho_Rectangle2Contour,
                    hv_MetrologyHandle,
                    "all",
                    "all",
                    1.5
                );
                //卡尺方向矩形图形
                ho_ruleContours.Dispose();
                HOperatorSet.GetMetrologyObjectMeasures(
                    out ho_ruleContours,
                    hv_MetrologyHandle,
                    "all",
                    "all",
                    out hv_Rows,
                    out hv_Columns
                );
                HOperatorSet.ClearMetrologyModel(hv_MetrologyHandle);
                return;
            }
            catch (Exception ex)
            {
                ho_Arrow = new HXLDCont();
                ho_Rectangle2Contour = new HObject();
                ho_ruleContours = new HObject();
                hv_RectRow = 0;
                hv_RectCol = 0;
                hv_RectPhi = 0;
                hv_Len1 = 0;
                hv_Len2 = 0;
                hv_Rows = 0;
                hv_Columns = 0;
                Debug.Write(ex.Message);
            }
        }
    }
}