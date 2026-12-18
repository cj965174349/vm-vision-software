using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using HalconDotNet;
using VM.Halcon.Model;
using VM.Start.Common.Provide;
using VM.Start.Services;

namespace VM.Start.Common
{
    /// <summary>拟合构建</summary>
    public class Fit
    {
        /// <summary>
        /// 用最小二乘法拟合平面
        /// </summary>
        /// <param name="lstX">x坐标序列点</param>
        /// <param name="lstY">y坐标序列点</param>
        /// <param name="lstZ">z坐标序列点</param>
        /// <returns>结果平面</returns>
        public static Plane_Info FitPlane(List<double> lstX, List<double> lstY, List<double> lstZ)
        {
            Plane_Info Plane = new Plane_Info();
            try
            {
                if (lstX.Count != lstY.Count && lstY.Count != lstZ.Count && lstZ.Count < 3)
                    return Plane;
                int n = lstZ.Count;
                double x,
                    y,
                    z,
                    XY,
                    XZ,
                    YZ;
                double X2,
                    Y2;
                double a,
                    b,
                    c,
                    d;
                double a1,
                    b1,
                    z1;
                double a2,
                    b2,
                    z2;
                TagVector n1; //{.ax,by,1}  s1
                TagVector n2; //{0,0,N} XY plane  s2
                TagVector n3; //line Projed plane
                TagVector xLine,
                    yLine,
                    zLine,
                    SLine;
                TagVector VectorPlane;
                xLine.a = 1;
                xLine.b = 0;
                xLine.c = 0;
                yLine.a = 0;
                yLine.b = 1;
                yLine.c = 0;
                zLine.a = 0;
                zLine.b = 0;
                zLine.c = 1;
                x = y = z = 0;
                XY = XZ = YZ = 0;
                X2 = Y2 = 0;
                for (int i = 0; i < n; i++)
                {
                    x += lstX[i];
                    y += lstY[i];
                    z += lstZ[i];
                    XY += lstX[i] * lstY[i];
                    XZ += lstX[i] * lstZ[i];
                    YZ += lstY[i] * lstZ[i];
                    X2 += lstX[i] * lstX[i];
                    Y2 += lstY[i] * lstY[i];
                }

                z1 = n * XZ - x * z; //              'e=z-Ax-By-C  z=Ax+By+D
                a1 = n * X2 - x * x; //
                b1 = n * XY - x * y;
                z2 = n * YZ - y * z;
                a2 = n * XY - x * y;
                b2 = n * Y2 - y * y;
                a = (z1 * b2 - z2 * b1) / (a1 * b2 - a2 * b1);
                b = (a1 * z2 - a2 * z1) / (a1 * b2 - a2 * b1);
                c = 1;
                d = (z - a * x - b * y) / n;
                Plane.x = x / n;
                Plane.y = y / n;
                Plane.z = z / n;
                //'sum(Mi *Ri)/sum(Mi) ,Mi is mass . here  Mi is seted to be 1 and .z is just the average of z
                Plane.ax = -a;
                Plane.by = -b;
                Plane.cz = 1;
                Plane.d = -d; //z=Ax+By+D-----Ax+By+Z+D=0
                VectorPlane.a = Plane.ax;
                VectorPlane.b = Plane.by;
                VectorPlane.c = 1;
                Plane.xAn = Dis.Intersect(VectorPlane, xLine);
                Plane.yAn = Dis.Intersect(VectorPlane, yLine);
                Plane.zAn = Dis.Intersect(VectorPlane, zLine);
                n1.a = Plane.ax;
                n1.b = Plane.by;
                n1.c = 1;
                SLine.a = Plane.ax;
                SLine.b = Plane.by;
                SLine.c = 0;
                Plane.Angle =
                    Dis.Intersect(xLine, SLine); // (xLine.A * SLine.A + xLine.A * SLine.B + xLine.C * SLine.C)
                //if (SLine.b < 0)
                {
                    Plane.Angle = 360 - Plane.Angle;
                    double MaxF = 0d,
                        MinF = 0d,
                        rDist = 0d;
                    double MinZ = 0d,
                        MaxZ = 0d;
                    for (int i = 0; i < n; i++)
                    {
                        rDist = Dis.PointToPlane(lstX[i], lstY[i], lstZ[i], Plane);
                        if (i == 0)
                        {
                            MaxF = MinF = rDist;
                            MaxZ = MinZ = lstZ[i];
                        }
                        else
                        {
                            if (MaxF < rDist)
                                MaxF = rDist;
                            if (MinF > rDist)
                                MinF = rDist;
                            if (MaxZ < lstZ[i])
                                MaxZ = lstZ[i];
                            if (MinZ > lstZ[i])
                                MinZ = lstZ[i];
                        }
                    }

                    Plane.MaxFlat = MaxF;
                    Plane.MinFlat = MinF;
                    Plane.Flat = MaxF - MinF;
                    Plane.MinZ = MinZ;
                    Plane.MaxZ = MaxZ;
                }
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
            }

            return Plane;
        }

        /// <summary>
        /// 通过最小二乘法拟合直线，计算斜率k和截距b,该算法当k趋近于1时，b！=0
        /// </summary>
        /// <remarks>y位基准值，x为测量值</remarks>
        public static void CalSlopeAndIntercept(double[] x, double[] y, out double K, out double b)
        {
            try
            {
                if (x.Length == y.Length && x.Length > 1)
                {
                    int nCount = x.Length;
                    double SumX = default(double);
                    double SumY = default(double);
                    double SumXY = default(double);
                    double SumX2 = default(double);
                    double Slope = default(double);
                    double Intercept = default(double);
                    SumX = 0;
                    SumX2 = 0;
                    for (int i = 0; i <= nCount - 1; i++)
                    {
                        SumX += System.Convert.ToDouble(x[i]); //横坐标的和
                        SumX2 += x[i] * x[i]; //横坐标的平方的和
                    }

                    SumY = 0;
                    for (int i = 0; i <= nCount - 1; i++)
                    {
                        SumY += System.Convert.ToDouble(y[i]); //纵坐标的和
                    }

                    SumXY = 0;
                    for (int i = 0; i <= nCount - 1; i++)
                    {
                        SumXY += x[i] * y[i]; //横坐标乘以纵坐标的积的和
                    }

                    Intercept = System.Convert.ToDouble(
                        (SumX2 * SumY - SumX * SumXY) / (nCount * SumX2 - SumX * SumX)
                    ); //截距
                    Slope = System.Convert.ToDouble(
                        (nCount * SumXY - SumX * SumY) / (nCount * SumX2 - SumX * SumX)
                    ); //斜率
                    K = Slope;
                    b = Intercept;
                }
                else
                {
                    K = 1;
                    b = 0;
                }
            }
            catch (Exception ex)
            {
                K = 1;
                b = 0;
                Debug.WriteLine(ex.Message);
            }
        }

        /// <summary>
        /// /使用halcon的拟合直线算法,比fitLine更准确,因为有其自己的剔除异常点算法
        /// </summary>
        /// <param name="rows"></param>
        /// <param name="cols"></param>
        /// <param name="line"></param>
        /// <returns>结果直线</returns>
        public static bool FitLine(List<double> rows, List<double> cols, out ROILine line)
        {
            line = new ROILine();
            try
            {
                Gen.SortPairs(ref rows, ref cols);
                using (HXLDCont lineXLD = new HXLDCont(
                    new HTuple(rows.ToArray()),
                    new HTuple(cols.ToArray())
                ))
                {
                    lineXLD.FitLineContourXld(
                        "tukey",
                        -1,
                        0,
                        5,
                        2,
                        out double rowBegin,
                        out double colBegin,
                        out double rowEnd,
                        out double colEnd,
                        out double nr,
                        out double nc,
                        out double dist
                    ); //tukey剔除算法为halcon推荐算法
                    line = new ROILine(
                        Math.Round(rowBegin, 4),
                        Math.Round(colBegin, 4),
                        Math.Round(rowEnd, 4),
                        Math.Round(colEnd, 4)
                    );
                }
                return true;
            }
            catch (Exception)
            {
                line.Status = false;
                return false;
            }
        }

        public static bool FitLine(double X1, double Y1, double X2, double Y2, out ROILine line)
        {
            List<double> rows = new List<double> { X1, X2 };
            List<double> cols = new List<double> { Y1, Y2 };
            line = new ROILine();
            try
            {
                Gen.SortPairs(ref rows, ref cols);
                using (HXLDCont lineXLD = new HXLDCont(
                    new HTuple(rows.ToArray()),
                    new HTuple(cols.ToArray())
                ))
                {
                    //tukey剔除算法为halcon推荐算法
                    lineXLD.FitLineContourXld(
                        "tukey",
                        -1,
                        0,
                        5,
                        2,
                        out double rowBegin,
                        out double colBegin,
                        out double rowEnd,
                        out double colEnd,
                        out double nr,
                        out double nc,
                        out double dist
                    );
                    line = new ROILine(rowBegin, colBegin, rowEnd, colEnd);
                    line.Phi = nc;
                    line.Dist = dist;
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 最小二乘法直线拟合
        /// </summary>
        /// <param name="xv">x点序列</param>
        /// <param name="zv">y点序列</param>
        /// <param name="num">个数</param>
        /// <param name="k">斜率</param>
        /// <param name="b">b</param>
        /// <returns></returns>
        public static bool FitLine(double[] xv, double[] zv, int num, out double k, out double b)
        {
            if (num < 3)
            {
                k = 0;
                b = 0;
                return false;
            }

            double A = 0.0;
            double B = 0.0;
            double C = 0.0;
            double D = 0.0;
            for (int i = 0; i < num; i++)
            {
                //ss.Format("i = %d,num = %d, %0.3f,%0.3f",i,num,xv[i],zv[i]);
                //AfxMessageBox(ss);
                A += (xv[i] * xv[i]);
                B += xv[i];
                C += (zv[i] * xv[i]);
                D += zv[i];
            }

            double tmp = 0;
            tmp = (A * num - B * B);
            if (Math.Abs(tmp) > 0.000001)
            {
                k = (C * num - B * D) / tmp;
                b = (A * D - C * B) / tmp;
            }
            else
            {
                k = 1;
                b = 0;
            }

            return true;
        }

        /// <summary>
        /// halcon圆拟合
        /// </summary>
        /// <param name="rows">点云 行坐标</param>
        /// <param name="cols">点云 列坐标</param>
        /// <param name="circle">返回圆</param>
        /// <returns>是否拟合成功</returns>
        public static bool FitCircle(double[] rows, double[] cols, out Circle_Info circle)
        {
            circle = new Circle_Info();

            using (HXLDCont xLdCont = new HXLDCont())
            {
                xLdCont.GenContourPolygonXld(rows, cols);

                xLdCont.FitCircleContourXld("algebraic", -1, 0, 0, 3, 2, out double outRow, out var outCol,
                    out var outRadius, out var outStartPhi, out var outEndPhi, out var outPointOrder);
                circle.CenterY = outRow;
                circle.CenterX = outCol;
                circle.Radius = outRadius;
                circle.StartPhi = outStartPhi;
                circle.EndPhi = outEndPhi;
                circle.Status = true;
            }
            return true;
        }

        // circle = new Circle_Info();
        // if (cols.Length < 3)
        // {
        //     return false;
        // }
        //
        // //本地代码验证通过------20180827 yoga
        // ////原始托管代码
        // double sum_x = 0.0f,
        //     sum_y = 0.0f;
        // double sum_x2 = 0.0f,
        //     sum_y2 = 0.0f;
        // double sum_x3 = 0.0f,
        //     sum_y3 = 0.0f;
        // double sum_xy = 0.0f,
        //     sum_x1y2 = 0.0f,
        //     sum_x2y1 = 0.0f;
        // int N = cols.Length;
        // for (int i = 0; i < N; i++)
        // {
        //     double x = rows[i];
        //     double y = cols[i];
        //     double x2 = x * x;
        //     double y2 = y * y;
        //     sum_x += x;
        //     sum_y += y;
        //     sum_x2 += x2;
        //     sum_y2 += y2;
        //     sum_x3 += x2 * x;
        //     sum_y3 += y2 * y;
        //     sum_xy += x * y;
        //     sum_x1y2 += x * y2;
        //     sum_x2y1 += x2 * y;
        // }
        //
        // double C,
        //     D,
        //     E,
        //     G,
        //     H;
        // double a,
        //     b,
        //     c;
        // C = N * sum_x2 - sum_x * sum_x;
        // D = N * sum_xy - sum_x * sum_y;
        // E = N * sum_x3 + N * sum_x1y2 - (sum_x2 + sum_y2) * sum_x;
        // G = N * sum_y2 - sum_y * sum_y;
        // H = N * sum_x2y1 + N * sum_y3 - (sum_x2 + sum_y2) * sum_y;
        // a = (H * D - E * G) / (C * G - D * D);
        // b = (H * C - E * D) / (D * D - G * C);
        // c = -(a * sum_x + b * sum_y + sum_x2 + sum_y2) / N;
        // circle.CenterY = Math.Round(a / (-2), 4);
        // circle.CenterX = Math.Round(b / (-2), 4);
        // circle.Radius = Math.Round(Math.Sqrt(a * a + b * b - 4 * c) / 2, 4);
        //     return true;
        // }

        /// <summary>
        /// 最小二乘法圆拟合
        /// </summary>
        /// <param name="rows">点云 行坐标</param>
        /// <param name="cols">点云 列坐标</param>
        /// <param name="circle">返回圆</param>
        /// <returns>是否拟合成功</returns>
        public static bool FitCircle1(List<double> rows, List<double> cols, ROICircle circle)
        {
            if (cols.Count < 3)
            {
                circle.Status = false;
                return false;
            }

            //本地代码验证通过------20180827 yoga
            ////原始托管代码
            double sum_x = 0.0f,
                sum_y = 0.0f;
            double sum_x2 = 0.0f,
                sum_y2 = 0.0f;
            double sum_x3 = 0.0f,
                sum_y3 = 0.0f;
            double sum_xy = 0.0f,
                sum_x1y2 = 0.0f,
                sum_x2y1 = 0.0f;
            int N = cols.Count;
            for (int i = 0; i < N; i++)
            {
                double x = rows[i];
                double y = cols[i];
                double x2 = x * x;
                double y2 = y * y;
                sum_x += x;
                sum_y += y;
                sum_x2 += x2;
                sum_y2 += y2;
                sum_x3 += x2 * x;
                sum_y3 += y2 * y;
                sum_xy += x * y;
                sum_x1y2 += x * y2;
                sum_x2y1 += x2 * y;
            }

            double C,
                D,
                E,
                G,
                H;
            double a,
                b,
                c;
            C = N * sum_x2 - sum_x * sum_x;
            D = N * sum_xy - sum_x * sum_y;
            E = N * sum_x3 + N * sum_x1y2 - (sum_x2 + sum_y2) * sum_x;
            G = N * sum_y2 - sum_y * sum_y;
            H = N * sum_x2y1 + N * sum_y3 - (sum_x2 + sum_y2) * sum_y;
            a = (H * D - E * G) / (C * G - D * D);
            b = (H * C - E * D) / (D * D - G * C);
            c = -(a * sum_x + b * sum_y + sum_x2 + sum_y2) / N;
            circle.CenterY = Math.Round(a / (-2), 4);
            circle.CenterX = Math.Round(b / (-2), 4);
            circle.Radius = Math.Round(Math.Sqrt(a * a + b * b - 4 * c) / 2, 4);
            return true;
        }

        /// <summary>
        /// refer: https://github.com/amlozano1/circle_fit/blob/master/circle_fit.py
        ///     # Run algorithm 1 in "Finding the circle that best fits a set of points" (2007) by L Maisonbobe, found at
        ///     # http://www.spaceroots.org/documents/circle/circle-fitting.pdf
        /// </summary>
        /// <param name="pts">A list of points</param>
        /// <param name="epsilon">A floating point value, if abs(delta) between a set of three points is less than this value, the set will
        /// be considered aligned and be omitted from the fit</param>
        /// <returns></returns>
        public static PointF FitCenter(List<PointF> pts, double epsilon = 0.1)
        {
            double totalX = 0,
                totalY = 0;
            int setCount = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                for (int j = 1; j < pts.Count; j++)
                {
                    for (int k = 2; k < pts.Count; k++)
                    {
                        double delta =
                            (pts[k].X - pts[j].X) * (pts[j].Y - pts[i].Y)
                            - (pts[j].X - pts[i].X) * (pts[k].Y - pts[j].Y);
                        if (Math.Abs(delta) > epsilon)
                        {
                            double ii = Math.Pow(pts[i].X, 2) + Math.Pow(pts[i].Y, 2);
                            double jj = Math.Pow(pts[j].X, 2) + Math.Pow(pts[j].Y, 2);
                            double kk = Math.Pow(pts[k].X, 2) + Math.Pow(pts[k].Y, 2);
                            double cx =
                            (
                                (pts[k].Y - pts[j].Y) * ii
                                + (pts[i].Y - pts[k].Y) * jj
                                + (pts[j].Y - pts[i].Y) * kk
                            ) / (2 * delta);
                            double cy =
                                -(
                                    (pts[k].X - pts[j].X) * ii
                                    + (pts[i].X - pts[k].X) * jj
                                    + (pts[j].X - pts[i].X) * kk
                                ) / (2 * delta);
                            totalX += cx;
                            totalY += cy;
                            setCount++;
                        }
                    }
                }
            }

            if (setCount == 0)
            {
                //failed
                return PointF.Empty;
            }

            return new PointF((float)totalX / setCount, (float)totalY / setCount);
        }
    }
}