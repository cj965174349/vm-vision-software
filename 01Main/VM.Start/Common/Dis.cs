using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HalconDotNet;
using VM.Halcon.Model;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Services;

namespace VM.Start.Common
{
    /// <summary>距离计算</summary>
    public class Dis
    {
        /// <summary>
        /// 计算标准差
        /// </summary>
        /// <param name="array">标准差数组</param>
        /// <returns>返回标准差值</returns>
public static double StandardDev(double[] array)
{
    if (array.Length == 0) return 0;

    double avg = array.Average();
    double variance = array.Sum(x => (x - avg) * (x - avg)) / array.Length;
    return Math.Sqrt(variance);
}

        /// <summary>
        /// 计算rms误差
        /// </summary>
        /// <param name="hom2d"></param>
        /// <param name="x_Image"></param>
        /// <param name="y_Image"></param>
        /// <param name="x_Robot"></param>
        /// <param name="y_Robot"></param>
        /// <returns></returns>
        public static double CalRMS(
            HHomMat2D hom2d,
            HTuple x_Image,
            HTuple y_Image,
            HTuple x_Robot,
            HTuple y_Robot
        )
        {
            try
            {
                double count = 0;
                for (int i = 0; i < x_Image.Length; i++)
                {
                    double tempX,
                        tempY;
                    tempX = hom2d
                        .HomMat2dInvert()
                        .AffineTransPoint2d(x_Robot[i].D, y_Robot[i].D, out tempY);
                    double dis = HMisc.DistancePp(tempY, tempX, y_Image[i], x_Image[i]);
                    count = count + dis * dis;
                }

                double RMS = Math.Sqrt(count / x_Image.Length);
                return RMS;
            }
            catch (Exception ex)
            {
                return -1;
            }
        }

        /// <summary>点集合到线的距离</summary>
        public static void DisPL(
            List<double> rows,
            List<double> cols,
            ROILine Line1,
            out List<double> dis
        )
        {
            dis = new List<double>() { -999.999 };
            HTuple disT = HMisc.DistancePl(
                new HTuple(rows.ToArray()),
                new HTuple(cols.ToArray()),
                new HTuple(Line1.StartY),
                new HTuple(Line1.StartX),
                new HTuple(Line1.EndY),
                new HTuple(Line1.EndX)
            );
            dis = disT.ToDArr().ToList();
        }

        /// <summary>点集合到线的距离</summary>
        public static double DisPL(double X, double Y, ROILine line)
        {
            return HMisc.DistancePl(X, Y, line.StartX, line.StartY, line.EndX, line.EndY);
        }

        /// <summary>点集合到线的距离</summary>
        public static double[] DisPL(double[] X, double[] Y, ROILine line)
        {
            double[] DisList = new double[X.Length];
            for (int i = 0; i < X.Length; i++)
            {
                DisList[i] = HMisc.DistancePl(
                    X[i],
                    Y[i],
                    line.StartX,
                    line.StartY,
                    line.EndX,
                    line.EndY
                );
            }

            return DisList;
        }

        /// <summary>点集合到线的距离</summary>
        public static double DisPL(RPoint point, ROILine line, eValueMode mode)
        {
            try
            {
                double[] DisList = new double[point.X1.Length];
                for (int i = 0; i < point.X1.Length; i++)
                {
                    DisList[i] = HMisc.DistancePl(
                        point.X1[i],
                        point.Y1[i],
                        line.StartX,
                        line.StartY,
                        line.EndX,
                        line.EndY
                    );
                }

                switch (mode)
                {
                    case eValueMode.最大值:
                        return DisList.Max();
                    case eValueMode.最小值:
                        return DisList.Min();
                    case eValueMode.平均值:
                        return DisList.Average();
                }
            }
            catch
            {
            }

            return 0.0;
        }

        /// <summary>线线距离</summary>
        public static double DisLL(ROILine line1, ROILine line2, eValueMode mode)
        {
            HMisc.DistanceSl(
                line1.StartX,
                line1.StartY,
                line1.EndX,
                line1.EndY,
                line2.StartX,
                line2.StartY,
                line2.EndX,
                line2.EndY,
                out double Mindistance,
                out double Maxdistance
            );
            //HOperatorSet.DistanceCc(line1.GetXLD(), line2.GetXLD(), "point_to_point", out HTuple Mindistance, out HTuple Maxdistance);//point_to_segment
            switch (mode)
            {
                case eValueMode.最大值:
                    return Maxdistance;
                case eValueMode.最小值:
                    return Mindistance;
            }

            return 0;
        }

        /// <summary>计算两条直线的距离</summary>
        public static double DisLL(ROILine Line1, ROILine Line2)
        {
            ROILine line_C = new ROILine();
            //Line 向量夹角
            double L1 =
                (Line1.EndX - Line1.StartX) * (Line2.EndX - Line2.StartX)
                + (Line1.EndY - Line1.StartY) * (Line2.EndY - Line2.StartY);
            double L2 =
                Math.Sqrt(
                    Math.Pow(Line1.EndX - Line1.StartX, 2) + Math.Pow(Line1.EndY - Line1.StartY, 2)
                )
                * Math.Sqrt(
                    Math.Pow(Line2.EndX - Line2.StartX, 2) + Math.Pow(Line2.EndY - Line2.StartY, 2)
                );
            double cosT = L1 / L2;
            if (Math.Abs(Math.Acos(cosT)) > Math.PI / 2)
            {
                line_C.StartY = (Line1.StartY + Line2.EndY) / 2;
                line_C.StartX = (Line1.StartX + Line2.EndX) / 2;
                line_C.EndY = (Line1.EndY + Line2.StartY) / 2;
                line_C.EndX = (Line1.EndX + Line2.StartX) / 2;
            }
            else
            {
                line_C.StartY = (Line1.StartY + Line2.StartY) / 2;
                line_C.StartX = (Line1.StartX + Line2.StartX) / 2;
                line_C.EndY = (Line1.EndY + Line2.EndY) / 2;
                line_C.EndX = (Line1.EndX + Line2.EndX) / 2;
            }

            double Distance1 = HMisc.DistancePl(
                (Line1.StartY + Line1.EndY) / 2,
                (Line1.StartX + Line1.EndX) / 2,
                line_C.StartY,
                line_C.StartX,
                line_C.EndY,
                line_C.EndX
            );
            double Distance2 = HMisc.DistancePl(
                (Line2.StartY + Line2.EndY) / 2,
                (Line2.StartX + Line2.EndX) / 2,
                line_C.StartY,
                line_C.StartX,
                line_C.EndY,
                line_C.EndX
            );
            return Distance1 + Distance2;
        }

        /// <summary>点集合到点集合的距离</summary>
        public static void DisPP(
            List<double> rows1,
            List<double> cols1,
            List<double> rows2,
            List<double> cols2,
            out List<double> dis
        )
        {
            dis = new List<double>();
            try
            {
                List<int> MinLenght = new List<int>();
                MinLenght.Add(rows1.Count);
                MinLenght.Add(cols1.Count);
                MinLenght.Add(rows2.Count);
                MinLenght.Add(cols2.Count);
                int index = MinLenght.Min();
                while (index < rows1.Count)
                {
                    rows1.RemoveAt(rows1.Count - 1);
                }

                while (index < cols1.Count)
                {
                    cols1.RemoveAt(cols1.Count - 1);
                }

                while (index < rows2.Count)
                {
                    rows2.RemoveAt(rows2.Count - 1);
                }

                while (index < cols2.Count)
                {
                    cols2.RemoveAt(cols2.Count - 1);
                }

                HTuple disT = HMisc.DistancePp(
                    new HTuple(rows1.ToArray()),
                    new HTuple(cols1.ToArray()),
                    new HTuple(rows2.ToArray()),
                    new HTuple(cols2.ToArray())
                );
                dis = disT.ToDArr().ToList();
            }
            catch (Exception ex)
            {
            }
        }

        /// <summary>点到点的距离</summary>
        public static double DisPP(double rows1, double cols1, double rows2, double cols2)
        {
            return HMisc.DistancePp(rows1, cols1, rows2, cols2);
        }

        /// <summary>点点距离</summary>
        public static double DisPP(RPoint point1, RPoint point2)
        {
            return HMisc.DistancePp(point1.X, point1.Y, point2.X, point2.Y);
        }

        /// <summary>两条直线交点</summary>
        /// <param name="isParallel">平行1，不平行0</param>
        public static void IntersectionLl(
            ROILine line1,
            ROILine line2,
            out double row,
            out double col,
            out double deg,
            out int isParallel
        )
        {
            row = 0.0;
            col = 0.0;
            deg = 0.0;
            isParallel = 0;
            HMisc.IntersectionLl(
                line1.StartY,
                line1.StartX,
                line1.EndY,
                line1.EndX,
                line2.StartY,
                line2.StartX,
                line2.EndY,
                line2.EndX,
                out row,
                out col,
                out isParallel
            );
            deg = line1.Phi - line2.Phi;
        }

        /// <summary>两条直线交点</summary>
        /// <param name="isParallel">平行1，不平行0</param>
        public static void IntersectionLc(
            ROILine line,
            ROICircle circle,
            out double row,
            out double col
        )
        {
            //HOperatorSet.IntersectionLineCircle(HTuple lineRow1, HTuple lineColumn1, HTuple lineRow2, HTuple lineColumn2,
            //HTuple circleRow, HTuple circleColumn, HTuple circleRadius, HTuple circleStartPhi, HTuple circleEndPhi, HTuple circlePointOrder, out HTuple row, out HTuple column);
            HOperatorSet.IntersectionLineCircle(
                line.StartX,
                line.StartY,
                line.EndX,
                line.EndY,
                circle.CenterX,
                circle.CenterY,
                circle.Radius,
                circle.StartPhi,
                circle.EndPhi,
                "positive",
                out HTuple mRow,
                out HTuple mCol
            );
            row = mRow;
            col = mCol;
        }

        /// <summary>
        /// 求已知直线的垂线
        /// </summary>
        /// <param name="srcLine"></param>
        /// <returns>结果垂线</returns>
        public static ROILine VerticalLine(ROILine srcLine)
        {
            ROILine outLine = new ROILine();
            double rawx1 = srcLine.StartY;
            double rawy1 = srcLine.StartX;
            double rawx2 = srcLine.EndY;
            double rawy2 = srcLine.EndX;
            double k = 0;
            double minusy = rawy2 - rawy1;
            double minusx = rawx2 - rawx1;
            k = -1.0 / (minusy / minusx);
            double y1 = (rawy2 + rawy1) / 2.0;
            double x1 = (rawx2 + rawx1) / 2.0;
            double x2 = Math.Min(rawx1, rawx2) + Math.Abs(rawx1 - rawx2) / 4.0;
            double y2 = k * (x2 - x1) + y1;
            outLine.StartY = x1;
            outLine.StartX = y1;
            outLine.EndY = x2;
            outLine.EndX = y2;
            return outLine;
        }

        /// <summary>
        /// 计算两直线夹角
        /// </summary>
        /// <param name="Line1"></param>
        /// <param name="Line2"></param>
        /// <returns>返回弧度值</returns>
        public static double LLAngle(ROILine Line1, ROILine Line2)
        {
            HTuple angle = new HTuple();
            HOperatorSet.AngleLl(
                new HTuple(Line1.StartY),
                new HTuple(Line1.StartX),
                new HTuple(Line1.EndY),
                new HTuple(Line1.EndX),
                new HTuple(Line2.StartY),
                new HTuple(Line2.StartX),
                new HTuple(Line2.EndY),
                new HTuple(Line2.EndX),
                out angle
            );
            return angle[0].D;
        }

        /// <summary>求点到线的垂足</summary>
        /// <param name="inRow">点inRow，即y</param>
        /// <param name="inCol">点inCol，即x</param>
        /// <param name="srcLine">直线line</param>
        /// <param name="outY">垂足outY，即y</param>
        /// <param name="outX">垂足outX，即x</param>
        public static void PLPedal(
            double X,
            double Y,
            ROILine line,
            out double outY,
            out double outX,
            out double Dis
        )
        {
            HMisc.ProjectionPl(
                X,
                Y,
                line.StartX,
                line.StartY,
                line.EndX,
                line.EndY,
                out outX,
                out outY
            );
            Dis = HMisc.DistancePl(X, Y, line.StartX, line.StartY, line.EndX, line.EndY);
        }

        /// <summary>计算弧度</summary>
        public static double GenAngle(RPoint point1, RPoint point2)
        {
            return HMisc.AngleLx(point1.Y, point1.X, point2.Y, point2.X);
            ////两点的x、y值
            //double x = x1 - x2;
            //double y = y1 - y2;
            ////斜边长度
            //double hypotenuse = Math.Sqrt(Math.Pow(x, 2f) + Math.Pow(y, 2f));
            ////求出弧度
            //double cos = x / hypotenuse;
            //double Phi = Math.Acos(cos);
            //if (y < 0)
            //{
            //    Phi = -Phi;
            //}
            //else if ((y == 0) && (x < 0))
            //{
            //    Phi = Math.PI;
            //}
            //return Phi;
        }

        /// <summary>
        /// 通过RectList来计算平面度
        /// </summary>
        /// <param name="rectList">矩阵列表</param>
        /// <param name="type">计算方法 List-所有点参与计算 min-区域最小值参与计算 max-区域最大值参与计算 avg-区域平均值参与计算 med-区域中值参与计算 </param>
        /// <returns></returns>
        public static Plane_Info CalPlaneByRectList(List<RectRoiInfo> rectList, string type)
        {
            Plane_Info Plane = new Plane_Info();
            try
            {
                type = type.Trim().ToUpper();
                List<double> xList = new List<double>();
                List<double> yList = new List<double>();
                List<double> zList = new List<double>();
                if (type == "LIST")
                {
                    foreach (RectRoiInfo rect in rectList)
                    {
                        xList = xList.Concat(rect.X_List).ToList();
                        yList = yList.Concat(rect.Y_List).ToList();
                        zList = zList.Concat(rect.Value_List).ToList();
                    }
                }
                else
                {
                    foreach (RectRoiInfo rect in rectList)
                    {
                        xList.Add(rect.X);
                        yList.Add(rect.Y);
                        if (type == "MAX")
                            zList.Add(rect.Value_Max);
                        else if (type == "MIN")
                            zList.Add(rect.Value_Min);
                        else if (type == "AVG")
                            zList.Add(rect.Value_Avg);
                        else if (type == "MED")
                            zList.Add(rect.Value_Median);
                    }
                }

                Plane = Fit.FitPlane(xList, yList, zList);
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
            }

            return Plane;
        }

        /// <summary>
        ///  求两向量之间的夹角
        /// </summary>
        /// <param name="v1">  tagVector</param>
        /// <param name="v2">tagVector</param>
        /// <param name="LinePlane"></param>
        /// <returns> 0:表示两直线之间的夹角,其它值:表示如线与平面之间,平面与平面之间的夹角(0~90)</returns>
        public static double Intersect(TagVector v1, TagVector v2, long LinePlane = 0)
        {
            //LinePlane 0 :line -line ,1:line --Plane
            double tmp,
                tmpSqr1,
                tmpSqr2;
            tmp = (v1.a * v2.a + v1.b * v2.b + v1.c * v2.c);
            //'MsgBox tm
            tmpSqr1 = Math.Sqrt(v1.a * v1.a + v1.b * v1.b + v1.c * v1.c);
            tmpSqr2 = Math.Sqrt(v2.a * v2.a + v2.b * v2.b + v2.c * v2.c);
            if (tmpSqr1 != 0)
            {
                if (tmpSqr2 != 0)
                {
                    tmp = tmp / tmpSqr1 / tmpSqr2;
                }
                else
                {
                    tmp = tmp / tmpSqr1;
                }
            }
            else
            {
                if (tmpSqr2 != 0)
                    tmp = tmp / tmpSqr2;
                else
                    tmp = 0;
            }

            if (LinePlane != 0)
            {
                tmp = Math.Abs(tmp);
            }

            if (-tmp * tmp + 1 != 0)
            {
                tmp = Math.Atan(-tmp / Math.Sqrt(-tmp * tmp + 1)) + 2 * Math.Atan(1.0);
                tmp = tmp / Math.PI * 180;
            }
            else
            {
                tmp = 90;
            }

            return tmp;
        }

        /// <summary>
        /// 求点到平面的距离
        /// </summary>
        /// <param name="x"></param>
        /// <param name="y"></param>
        /// <param name="z"></param>
        /// <param name="Plane"></param>
        /// <returns>距离值</returns>
        public static double PointToPlane(double x, double y, double z, Plane_Info Plane)
        {
            double tmp =
                (Plane.ax * x + Plane.by * y + Plane.cz * z + Plane.d)
                / Math.Sqrt(Plane.ax * Plane.ax + Plane.by * Plane.by + Plane.cz * Plane.cz);
            return tmp;
        }

        /// <summary>
        /// 求两条边的中心基准线
        /// </summary>
        /// <param name="line1">输入直线1</param>
        /// <param name="line2">输入直线2</param>
        /// <returns>结果基准线</returns>
        public static ROILine middleLine(ROILine line1, ROILine line2)
        {
            try
            {
                double phi1 = HMisc.AngleLx(line1.StartY, line1.StartX, line1.EndY, line1.EndX);
                double phi2 = HMisc.AngleLx(line2.StartY, line2.StartX, line2.EndY, line2.EndX);
                double angle = Math.Abs(phi1 - phi1) * 180 / Math.PI;
                if (angle < 90 || angle > 270)
                {
                    double StartY = (line1.StartY + line2.StartY) / 2;
                    double StartX = (line1.StartX + line2.StartX) / 2;
                    double EndY = (line1.EndY + line2.EndY) / 2;
                    double EndX = (line1.EndX + line2.EndX) / 2;
                    ROILine outLine = new ROILine(StartY, StartX, EndY, EndX);
                    return outLine;
                }
                else
                {
                    double StartY = (line1.StartY + line2.EndY) / 2;
                    double StartX = (line1.StartX + line2.EndX) / 2;
                    double EndY = (line1.EndY + line2.StartY) / 2;
                    double EndX = (line1.EndX + line2.StartX) / 2;
                    ROILine outLine = new ROILine(StartY, StartX, EndY, EndX);
                    return outLine;
                }
            }
            catch (Exception ex)
            {
                return line1;
            }
        }
    }
}