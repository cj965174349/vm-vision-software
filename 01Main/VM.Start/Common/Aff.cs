using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using HalconDotNet;
using VM.Halcon.Config;
using VM.Halcon.Model;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Dialogs.Views;
using VM.Start.Services;

namespace VM.Start.Common
{
    /// <summary>仿射变换</summary>
    public class Aff
    {
        /// <summary>图片缩放</summary>
        public static HHomMat2D GetHomImg(double ScaleX, double ScaleY)
        {
            HHomMat2D hom = new HHomMat2D();
            hom = hom.HomMat2dScaleLocal(ScaleX, ScaleY);
            return hom;
        }

        /// <summary> 获取校正相机夹角和校正轴矩阵</summary>
        public static HHomMat2D GetAngle(double angle)
        {
            HHomMat2D homA = new HHomMat2D();
            homA = homA.HomMat2dRotateLocal(angle); //校正相机和轴夹角
            //homA = homA.HomMat2dSlantLocal(Y * Math.Sin(PhiY), "x");//校正XY轴夹角
            return homA;
        }

        /// <summary>
        /// 设置原点
        /// </summary>
        /// <param name="x">x坐标</param>
        /// <param name="y">y坐标</param>
        /// <param name="Phi">跟现有坐标弧度角</param>
        /// <returns></returns>
        public static HHomMat2D RstHomMat2D(double x, double y, double Phi)
        {
            HHomMat2D hom = new HHomMat2D();
            //本地代码验证通过------20180827 yoga
            try
            {
                hom = hom.HomMat2dRotateLocal(-Phi);
                hom = hom.HomMat2dTranslateLocal(-x, -y);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }

            //HTuple homTmp;
            //Wrapper.Fun.setOrig(x, y, Phi, out homTmp);
            //hom = new HHomMat2D(homTmp);
            return hom;
        }

        /// <summary>
        /// 转换坐标点(世界坐标)
        /// </summary>
        /// <param name="hom">变换矩阵</param>
        /// <param name="lstX">输入Xlist</param>
        /// <param name="lstY">输入Ylist</param>
        /// <param name="outX">输出XList</param>
        /// <param name="outY">输出YList</param>
        public static void HomAffineTransPoints(
            HHomMat2D hom,
            List<double> lstX,
            List<double> lstY,
            out List<double> outX,
            out List<double> outY
        )
        {
            outX = new List<double>();
            outY = new List<double>();
            try
            {
                HTuple x = new HTuple();
                HTuple y = new HTuple();
                x = hom.AffineTransPoint2d(
                    new HTuple(lstX.ToArray()),
                    new HTuple(lstY.ToArray()),
                    out y
                );
                outX = x.ToDArr().ToList();
                outY = y.ToDArr().ToList();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }
        }

        /// <summary>
        /// 像素坐标转换为机械坐标和角度
        /// </summary>
        /// <param name="X">像素坐标x</param>
        /// <param name="Y">像素坐标y</param>
        /// <param name="Phi">像素坐标角度</param>
        /// <param name="hom9Calib">九点标定矩阵</param>
        /// <param name="homRoteCalib">选择中心标定矩阵</param>
        /// <param name="outX">输出机械坐标X</param>
        /// <param name="outY">输出机械坐标Y</param>
        /// <param name="outPhi">输出机械坐标角度</param>
        public static void Pixel2MachineCoord(
            double X,
            double Y,
            double Phi,
            HHomMat2D hom9Calib,
            HHomMat2D homRoteCalib,
            out double outX,
            out double outY,
            out double outPhi
        )
        {
            outX = 0f;
            outY = 0f;
            outPhi = 0f;
            try
            {
                //本地代码验证通过------20180827 yoga
                //原始托管代码
                double tmpX,
                    tmpY,
                    tmpPhi;
                tmpX = hom9Calib.AffineTransPoint2d(X, Y, out tmpY); //图像坐标转换为世界坐标
                HHomMat2D hom = homRoteCalib.HomMat2dInvert(); //反转变成世界坐标到机械坐标的转换
                outX = hom.AffineTransPoint2d(tmpX, tmpY, out outY); //世界坐标系到机械坐标系转换
                var sx = hom9Calib.HomMat2dToAffinePar(out var sy, out var angle, out var theta, out var tx, out var ty);
                outPhi = angle + Phi;
            }
            catch (Exception ex)
            {
            }
        }

        /// <summary>
        /// 像素坐标转换为世界坐标和角度
        /// </summary>
        /// <param name="X">像素坐标x</param>
        /// <param name="Y">像素坐标y</param>
        /// <param name="Phi">像素坐标角度</param>
        /// <param name="hom9Calib">九点标定矩阵</param>
        /// <param name="outX">输出机械坐标X</param>
        /// <param name="outY">输出机械坐标Y</param>
        /// <param name="outPhi">输出机械坐标角度</param>
        public static void Pixel2WorldCoord(
            double X,
            double Y,
            double Phi,
            HHomMat2D hom9Calib,
            out double outX,
            out double outY,
            out double outPhi
        )
        {
            outX = 0f;
            outY = 0f;
            outPhi = 0f;
            try
            {
                //本地代码验证通过------20180827 yoga
                //原始托管代码
                outX = hom9Calib.AffineTransPoint2d(X, Y, out outY); //图像坐标转换为世界坐标
                double sx,
                    sy,
                    angle,
                    theta,
                    tx,
                    ty;
                sx = hom9Calib.HomMat2dToAffinePar(out sy, out angle, out theta, out tx, out ty);
                outPhi = angle + Phi;
            }
            catch (Exception ex)
            {
            }
        }

        /// <summary>
        /// 从当前像素坐标到目标像素坐标需要的转换
        /// </summary>
        /// <param name="fromX">当前世界坐标x</param>
        /// <param name="fromY">当前世界坐标y</param>
        /// <param name="fromPhi">当前世界坐标Phi</param>
        /// <param name="RoteCenterX">世界坐标旋转中心X</param>
        /// <param name="RoteCenterY">世界坐标旋转中心Y</param>
        /// <param name="aimX">目标世界坐标x</param>
        /// <param name="aimY">目标世界坐标y</param>
        /// <param name="aimPhi">目标世界坐标phi</param>
        /// <param name="offsetX">纠偏机械坐标offsetX</param>
        /// <param name="offsetY">纠偏机械坐标offsetY</param>
        /// <param name="offsetPhi">纠偏机械坐标offsetPhi</param>
        public static void CalCorrectionOffset(
            double fromX,
            double fromY,
            double fromPhi,
            double RoteCenterX,
            double RoteCenterY,
            double aimX,
            double aimY,
            double aimPhi,
            out double offsetX,
            out double offsetY,
            out double offsetPhi
        )
        {
            offsetX = 0f;
            offsetY = 0f;
            offsetPhi = 0f;
            try
            {
                //角度差
                offsetPhi = aimPhi - fromPhi; //弧度
                //根据旋转中心 旋转
                HHomMat2D hom_旋转中心旋转 = new HHomMat2D();
                hom_旋转中心旋转 = hom_旋转中心旋转.HomMat2dRotate(offsetPhi, RoteCenterX, RoteCenterY);
                double new_x;
                double new_y;
                new_x = hom_旋转中心旋转.AffineTransPoint2d(fromX, fromY, out new_y);
                //计算xy最终偏移
                offsetX = aimX - new_x;
                offsetY = aimY - new_y;
            }
            catch (Exception ex)
            {
            }
        }

        /// <summary>
        /// 建立仿射-对点应用任意加法2D变换使用
        /// </summary>
        public static HHomMat2D AffHomMat2D(
            double mFormX,
            double mFormY,
            double mFormPhi,
            double mToX,
            double mToY,
            double mToPhi
        )
        {
            HHomMat2D tempMat2D = new HHomMat2D();
            tempMat2D.VectorAngleToRigid(mFormX, mFormY, 0, mToX, mToY, 0);
            return tempMat2D;
        }

        /// <summary>
        /// 对点应用任意加法 2D 变换
        /// </summary>
        public static void Affine2d(
            HTuple HomMat2D,
            double x0,
            double y0,
            out double X0,
            out double Y0
        )
        {
            HHomMat2D TempHomMat2D = new HHomMat2D(HomMat2D);
            Y0 = TempHomMat2D.AffineTransPoint2d(y0, x0, out X0);
        }

        /// <summary>
        /// 对点应用任意加法 2D 变换
        /// </summary>
        public static void Affine2d(
            HTuple HomMat2D,
            double x0,
            double y0,
            double x1,
            double y1,
            out double X0,
            out double Y0,
            out double X1,
            out double Y1
        )
        {
            HHomMat2D TempHomMat2D = new HHomMat2D(HomMat2D);
            Y0 = TempHomMat2D.AffineTransPoint2d(y0, x0, out X0);
            Y1 = TempHomMat2D.AffineTransPoint2d(y1, x1, out X1);
        }

        /// <summary>
        /// 对点应用任意加法 2D 变换 直线
        /// </summary>
        public static void Affine2d(HTuple HomMat2D, ROILine intLine, ROILine tranLine)
        {
            HHomMat2D TempHomMat2D = new HHomMat2D(HomMat2D);
            if (TempHomMat2D.RawData.Length == 0)
            {
                MessageView.Ins.MessageBoxShow("仿射矩阵为空，请检查！", eMsgType.Error);
                return;
            }

            HTuple X0 = new HTuple();
            HTuple X1 = new HTuple();
            tranLine.StartY = TempHomMat2D.AffineTransPoint2d(
                intLine.StartY,
                intLine.StartX,
                out X0
            );
            tranLine.StartX = X0;
            tranLine.EndY = TempHomMat2D.AffineTransPoint2d(intLine.EndY, intLine.EndX, out X1);
            tranLine.EndX = X1;
        }

        /// <summary>
        /// 对点应用任意加法 2D 变换 圆
        /// </summary>
        public static void Affine2d(HTuple HomMat2D, ROICircle intCircle, ROICircle tranCircle)
        {
            HHomMat2D TempHomMat2D = new HHomMat2D(HomMat2D);
            HTuple X0 = new HTuple();
            HTuple X1 = new HTuple();
            tranCircle.CenterY = TempHomMat2D.AffineTransPoint2d(
                intCircle.CenterY,
                intCircle.CenterX,
                out X0
            );
            tranCircle.CenterX = X0;
            tranCircle.Radius = intCircle.Radius;
        }

        /// <summary>
        /// 对点应用任意加法 2D 变换 矩形2
        /// </summary>
        public static void Affine2d(HTuple HomMat2D, ROIRectangle2 intRect, ROIRectangle2 tranRect)
        {
            HHomMat2D TempHomMat2D = new HHomMat2D(HomMat2D);
            tranRect.Length1 = intRect.Length1;
            tranRect.Length2 = intRect.Length2;
            HTuple X0 = new HTuple();
            double _Phi1,
                _Phi2,
                _Phi3,
                _Phi;
            tranRect.MidR = TempHomMat2D.AffineTransPoint2d(intRect.MidC, intRect.MidR, out X0);
            tranRect.MidC = X0;
            _Phi1 = ((HTuple)TempHomMat2D[0]).TupleAcos().D;
            _Phi2 = ((HTuple)TempHomMat2D[1]).TupleAsin().D;
            _Phi3 = ((HTuple)TempHomMat2D[4]).TupleAcos().D;
            _Phi = _Phi2 <= 0 ? _Phi1 : -_Phi3;
            tranRect._Phi = intRect.Phi - _Phi;
        }

        /// <summary>
        /// 图像旋转变换
        /// </summary>
        /// <param name="img"></param>
        /// <param name="ImgAdjustMode"></param>
        /// <returns></returns>
        public static HImage AffineImage(HImage img, eImageAdjust ImgAdjustMode)
        {
            HImage tempImg = new HImage();
            switch (ImgAdjustMode)
            {
                case eImageAdjust.None:
                    tempImg = img.Clone();
                    break;
                case eImageAdjust.垂直镜像:
                    tempImg = img.MirrorImage("row");
                    break;
                case eImageAdjust.水平镜像:
                    tempImg = img.MirrorImage("column");
                    break;
                case eImageAdjust.顺时针90度:
                    tempImg = img.RotateImage(270.0, "nearest_neighbor");
                    break;
                case eImageAdjust.逆时针90度:
                    tempImg = img.RotateImage(90.0, "nearest_neighbor");
                    break;
                case eImageAdjust.旋转180度:
                    tempImg = img.RotateImage(180.0, "nearest_neighbor");
                    break;
            }

            return tempImg;
        }

        /// <summary>
        /// 根据位置变换直线坐标
        /// </summary>
        /// <param name="homMat">变换关系</param>
        /// <param name="line">直线</param>
        public static ROILine AffineLine(HHomMat2D homMat, ROILine line)
        {
            ROILine outLine = new ROILine();
            var row = homMat.AffineTransPoint2d(line.StartY, line.StartX, out var col);
            outLine.StartY = row;
            outLine.StartX = col;
            row = homMat.AffineTransPoint2d(line.EndY, line.EndX, out col);
            outLine.EndY = row;
            outLine.EndX = col;
            return outLine;
        }

        /// <summary>
        /// 根据位置变换圆
        /// </summary>
        /// <param name="homMat">变换关系</param>
        /// <param name="circle">圆</param>
        /// <returns>结果圆</returns>
        public static Circle_Info AffineCircle(HHomMat2D homMat, Circle_Info circle)
        {
            Circle_Info outCircle = new Circle_Info();
            double row,
                col,
                Phi;
            row = homMat.AffineTransPoint2d(circle.CenterY, circle.CenterX, out col);
            Phi = ((HTuple)homMat[0]).TupleAcos().D;
            outCircle.Radius = circle.Radius;
            outCircle.CenterY = row;
            outCircle.CenterX = col;
            outCircle.StartPhi = circle.StartPhi + Phi;
            outCircle.EndPhi = circle.EndPhi + Phi;
            return outCircle;
        }

        /// <summary>
        /// 根据位置变换椭圆
        /// </summary>
        /// <param name="homMat">变换关系</param>
        /// <param name="ellipse">椭圆</param>
        /// <returns>结果椭圆</returns>
        public static Ellipse_Info AffineEllipse(HHomMat2D homMat, Ellipse_Info ellipse)
        {
            Ellipse_Info outEllipse = new Ellipse_Info();
            double row,col,Phi;
            row = homMat.AffineTransPoint2d(ellipse.CenterY, ellipse.CenterX, out col);
            Phi = ((HTuple)homMat[0]).TupleAcos().D;
            outEllipse.Radius1 = ellipse.Radius1;
            outEllipse.Radius2 = ellipse.Radius2; //修复bug magical20170821 原来都是Radius1
            outEllipse.CenterY = row;
            outEllipse.CenterX = col;
            outEllipse.Phi = ellipse.Phi + Phi;
            return outEllipse;
        }

        /// <summary>
        /// 根据位置变换矩形
        /// </summary>
        /// <param name="homMat">变换关系</param>
        /// <param name="rect">矩阵</param>
        public static Rect2_Info AffineRectangle2(HHomMat2D homMat, Rect2_Info rect)
        {
            Rect2_Info outRect = new Rect2_Info();
            double row,
                col,
                Phi;
            row = homMat.AffineTransPoint2d(rect.CenterY, rect.CenterX, out col);
            Phi = ((HTuple)homMat[0]).TupleAcos().D;
            outRect.Length1 = rect.Length1;
            outRect.Length2 = rect.Length2;
            outRect.CenterY = row;
            outRect.CenterX = col;
            outRect.Phi = rect.Phi + Phi;
            return outRect;
        }

        /// <summary>
        /// 转换直线，与图像边缘交点
        /// </summary>
        /// <param name="Width">图像宽度</param>
        /// <param name="Height">图像高度</param>
        /// <param name="line">输入直线</param>
        /// <param name="moveRow">平移行坐标</param>
        /// <param name="moveCol">平移列坐标</param>
        /// <param name="outLine">输出直线</param>
        public static void TransLine(
            int Width,
            int Height,
            ROILine line,
            double moveRow,
            double moveCol,
            out ROILine outLine
        )
        {
            outLine = line;
            try
            {
                double[] row = { 0, Height, Height, 0, 0 };
                double[] col = { 0, 0, Width, Width, 0 };
                HTuple outY = new HTuple();
                HTuple outX = new HTuple();
                HTuple IsOverlapping = new HTuple();
                //平移
                line.StartY += moveRow;
                line.StartX += moveCol;
                line.EndY += moveRow;
                line.EndX += moveCol;
                using (HXLDCont xld = new HXLDCont())
                {
                    xld.GenContourPolygonXld(new HTuple(row), new HTuple(col));
                    HOperatorSet.IntersectionLineContourXld(
                        xld,
                        line.StartY,
                        line.StartX,
                        line.EndY,
                        line.EndX,
                        out outY,
                        out outX,
                        out IsOverlapping
                    );
                    if (outY.Length > 0)
                    {
                        outLine = new ROILine(outY[0].D, outX[0].D, outY[1].D, outX[1].D);
                    }
                }
            }
            catch (Exception ex)
            {
            }
        }

        /// <summary>
        /// 点转换为世界坐标
        /// </summary>
        /// <param name="Calib">相机标定参数</param>
        /// <param name="rows">行序列</param>
        /// <param name="cols">列序列</param>
        /// <param name="X">输出 X</param>
        /// <param name="Y">输出 Y</param>
        public static void ConvPix2World(
            List<double> Calib,
            List<double> rows,
            List<double> cols,
            out List<double> X,
            out List<double> Y
        )
        {
            X = new List<double>();
            Y = new List<double>();
            HTuple _x = new HTuple();
            HTuple _y = new HTuple();
            try
            {
                HTuple CamPar = new HTuple(Calib.Take(8).ToArray());
                HTuple CamPose = new HTuple();
                for (int i = 8; i < Calib.Count; i++)
                {
                    CamPose.Append(new HTuple(Calib[i]));
                }

                //18此函数取消
                //HMisc.ImagePointsToWorldPlane(CamPar, new HPose(CamPose), new HTuple(rows.ToArray()), new HTuple(cols.ToArray()), "mm", out _x, out _y);
                HOperatorSet.ImagePointsToWorldPlane(
                    CamPar,
                    new HPose(CamPose),
                    new HTuple(rows.ToArray()),
                    new HTuple(cols.ToArray()),
                    "mm",
                    out _x,
                    out _y
                );
                X = _x.DArr.ToList();
                Y = _y.DArr.ToList();
            }
            catch (Exception ex)
            {
            }
        }

        /// <summary>
        /// 图像坐标点转换为世界坐标点
        /// </summary>
        /// <param name="img">坐标信息图像</param>
        /// <param name="rows">输入坐标行</param>
        /// <param name="cols">输入坐标列</param>
        /// <param name="wX">输出世界坐标行</param>
        /// <param name="wY">输出世界坐标列</param>
        public static void Points2WorldPlane(
            RImage img,
            List<double> rows,
            List<double> cols,
            out List<double> wX,
            out List<double> wY
        )
        {
            wX = new List<double>();
            wY = new List<double>();
            try
            {
                HTuple xImg,
                    yImg;
                double xAxis,
                    yAxis;
                //相机缩放比率校正
                //xImg = img.getHomImg().AffineTransPoint2d(new HTuple(cols.ToArray()), new HTuple(rows.ToArray()), out yImg);
                Pixel2WorldPlane(img, rows, cols, out xImg, out yImg);
                xAxis = img.GetAngle().AffineTransPoint2d(img.X, img.Y, out yAxis);
                wX = xImg.TupleAdd(xAxis).ToDArr().ToList();
                wY = yImg.TupleAdd(yAxis).ToDArr().ToList();
            }
            catch (Exception ex)
            {
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 图像坐标点转换为世界坐标点
        /// </summary>
        /// <param name="img">坐标信息图像</param>
        /// <param name="row">输入坐标行</param>
        /// <param name="col">输入坐标列</param>
        /// <param name="wX">输出世界坐标行</param>
        /// <param name="wY">输出世界坐标列</param>
        public static void Points2WorldPlane(
            RImage img,
            double row,
            double col,
            out double wX,
            out double wY
        )
        {
            wX = 0f;
            wY = 0f;
            try
            {
                double xImg,
                    yImg;
                double xAxis,
                    yAxis;
                //相机缩放比率校正
                //xImg = img.getHomImg().AffineTransPoint2d(new HTuple(cols.ToArray()), new HTuple(rows.ToArray()), out yImg);
                Pixel2WorldPlane(img, row, col, out xImg, out yImg);
                xAxis = img.GetAngle().AffineTransPoint2d(img.X, img.Y, out yAxis);
                wX = xImg + xAxis;
                wY = yImg + yAxis;
            }
            catch (Exception ex)
            {
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 直线转换世界坐标系
        /// </summary>
        /// <param name="img">图片信息</param>
        /// <param name="line">输入直线</param>
        /// <returns>返回世界坐标系直线</returns>
        public static ROILine Line2WorldPlane(RImage img, ROILine line)
        {
            ROILine outLine = new ROILine();
            try
            {
                Points2WorldPlane(
                    img,
                    line.StartY,
                    line.StartX,
                    out outLine._StartX,
                    out outLine._StartY
                );
                Points2WorldPlane(img, line.EndY, line.EndX, out outLine._EndX, out outLine._EndY);
                outLine = new ROILine(outLine.StartY, outLine.StartX, outLine.EndY, outLine.EndX);
                return outLine;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outLine;
            }
        }

        /// <summary>
        /// 矩形转换成世界坐标系
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="inRectangle2">输入矩形</param>
        /// <returns>返回世界坐标系矩形</returns>
        public static ROIRectangle2 Rectangle2WorldPlane(RImage img, ROIRectangle2 inRectangle2)
        {
            ROIRectangle2 outRectangle2 = new ROIRectangle2();
            try
            {
                Points2WorldPlane(
                    img,
                    inRectangle2.MidR,
                    inRectangle2.MidC,
                    out inRectangle2._MidR,
                    out inRectangle2._MidC
                );
                outRectangle2.Phi = inRectangle2.Phi * (img.ScaleY + img.ScaleX) / 2;
                return outRectangle2;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outRectangle2;
            }
        }

        /// <summary>
        /// 圆转换成世界坐标系
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="circel">输入圆</param>
        /// <returns>返回世界坐标系圆</returns>
        public static Circle_Info Circle2WorldPlane(RImage img, Circle_Info circel)
        {
            Circle_Info outCircle = new Circle_Info();
            try
            {
                Points2WorldPlane(
                    img,
                    circel.CenterY,
                    circel.CenterX,
                    out outCircle.CenterX,
                    out outCircle.CenterY
                );
                outCircle.Radius = circel.Radius * (img.ScaleY + img.ScaleX) / 2;
                return outCircle;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outCircle;
            }
        }

        /// <summary>
        /// 圆转换成世界坐标系
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="circel">输入圆</param>
        /// <returns>返回世界坐标系圆</returns>
        public static ROICircle Circle2WorldPlane(RImage img, ROICircle circel)
        {
            ROICircle outCircle = new ROICircle();
            try
            {
                Points2WorldPlane(
                    img,
                    circel.CenterY,
                    circel.CenterX,
                    out outCircle._CenterX,
                    out outCircle._CenterY
                );
                outCircle.Radius = circel.Radius * (img.ScaleY + img.ScaleX) / 2;
                return outCircle;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outCircle;
            }
        }

        /// <summary>
        /// 椭圆转换成世界坐标系
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="circel">输入椭圆</param>
        /// <returns>返回世界坐标系椭圆</returns>
        public static Ellipse_Info Ellipse2WorldPlane(RImage img, Ellipse_Info inEllipse)
        {
            Ellipse_Info outEllipse = new Ellipse_Info();
            try
            {
                Points2WorldPlane(
                    img,
                    inEllipse.CenterY,
                    inEllipse.CenterX,
                    out outEllipse.CenterX,
                    out outEllipse.CenterY
                );
                outEllipse.Radius1 = inEllipse.Radius1 * (img.ScaleY + img.ScaleX) / 2;
                outEllipse.Radius2 = inEllipse.Radius2 * (img.ScaleY + img.ScaleX) / 2;
                return outEllipse;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outEllipse;
            }
        }

        /// <summary>
        /// 图像坐标点转换为mm坐标点，使用区域标定的方法
        /// </summary>
        /// <param name="img">坐标信息图像</param>
        /// <param name="rows">输入坐标行</param>
        /// <param name="cols">输入坐标列</param>
        /// <param name="X">输出mm坐标行</param>
        /// <param name="Y">输出mm坐标列</param>
        public static void Pixel2WorldPlane(
            RImage img,
            List<double> rows,
            List<double> cols,
            out HTuple X,
            out HTuple Y
        )
        {
            X = new HTuple();
            Y = new HTuple();
            try
            {
                double xImg,
                    yImg;
                //缩放校正
                for (int i = 0; i < rows.Count; i++)
                {
                    if (img.IsCal)
                    {
                        HTuple row = HTuple.TupleGenConst(img.BoardRow.Length, rows[i]);
                        HTuple col = HTuple.TupleGenConst(img.BoardRow.Length, cols[i]);
                        HTuple distance = HMisc.DistancePp(row, col, img.BoardRow, img.BoardCol);
                        int index = distance.TupleFindFirst(distance.TupleMin()).I;
                        xImg = img.BoardX[index].D + (cols[i] - img.BoardCol[index].D) * img.ScaleX;
                        yImg = img.BoardY[index].D + (rows[i] - img.BoardRow[index].D) * img.ScaleY;
                    }
                    else
                    {
                        xImg = cols[i] * img.ScaleX;
                        yImg = rows[i] * img.ScaleY;
                    }

                    X = X.TupleConcat(xImg);
                    Y = Y.TupleConcat(yImg);
                }
            }
            catch (Exception ex)
            {
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 图像坐标点转换为mm坐标
        /// </summary>
        /// <param name="img">坐标信息图像</param>
        /// <param name="row">输入坐标行</param>
        /// <param name="col">输入坐标列</param>
        /// <param name="wX">输出mm坐标行</param>
        /// <param name="wY">输出mm坐标列</param>
        public static void Pixel2WorldPlane(
            RImage img,
            double row,
            double col,
            out double X,
            out double Y
        )
        {
            X = 0f;
            Y = 0f;
            try
            {
                if (img.IsCal)
                {
                    //缩放校正
                    HTuple rows = HTuple.TupleGenConst(img.BoardRow.Length, row);
                    HTuple cols = HTuple.TupleGenConst(img.BoardRow.Length, col);
                    HTuple distance = HMisc.DistancePp(rows, cols, img.BoardRow, img.BoardCol);
                    int index = distance.TupleFindFirst(distance.TupleMin()).I;
                    X = img.BoardX[index].D + (col - img.BoardCol[index].D) * img.ScaleX;
                    Y = img.BoardY[index].D + (row - img.BoardRow[index].D) * img.ScaleY;
                }
                else
                {
                    X = col * img.ScaleX;
                    Y = row * img.ScaleY;
                }
            }
            catch (Exception ex)
            {
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// mm坐标转换为图像坐标
        /// </summary>
        /// <param name="img">坐标信息图像</param>
        /// <param name="X">当前图像mm坐标X</param>
        /// <param name="Y">当前图像mm坐标Y</param>
        /// <param name="row">图像坐标row</param>
        /// <param name="col">图像坐标col</param>
        public static void ImagePlane2Pixel(
            RImage img,
            double X,
            double Y,
            out double row,
            out double col
        )
        {
            row = 0f;
            col = 0f;
            try
            {
                if (img.IsCal)
                {
                    //缩放校正
                    HTuple Xs = HTuple.TupleGenConst(img.BoardRow.Length, X);
                    HTuple Ys = HTuple.TupleGenConst(img.BoardRow.Length, Y);
                    HTuple distance = HMisc.DistancePp(Xs, Ys, img.BoardX, img.BoardY);
                    int index = distance.TupleFindFirst(distance.TupleMin()).I;
                    col = img.BoardCol[index].D + (X - img.BoardX[index].D) / img.ScaleX;
                    row = img.BoardRow[index].D + (Y - img.BoardY[index].D) / img.ScaleY;
                }
                else
                {
                    col = X / img.ScaleX;
                    row = Y / img.ScaleY;
                }
            }
            catch (Exception ex)
            {
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 世界坐标转换为当前图像的像素坐标
        /// </summary>
        /// <param name="img">坐标信息图像</param>
        /// <param name="wX">世界坐标X</param>
        /// <param name="wY">世界坐标Y</param>
        /// <param name="row">图像坐标row</param>
        /// <param name="col">图像坐标col</param>
        public static void WorldPlane2Point(
            RImage img,
            double wX,
            double wY,
            out double row,
            out double col
        )
        {
            row = 0f;
            col = 0f;
            double xImg,
                yImg;
            try
            {
                var xAxis = img.GetAngle().AffineTransPoint2d(img.X, img.Y, out var yAxis);
                xImg = wX - xAxis;
                yImg = wY - yAxis;
                ImagePlane2Pixel(img, xImg, yImg, out row, out col);
            }
            catch (Exception ex)
            {
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 直线转换世界坐标系
        /// </summary>
        /// <param name="img">图片信息</param>
        /// <param name="line">输入世界坐标直线</param>
        /// <returns>返回图像坐标系直线</returns>
        public static ROILine Line2PixelPlane(RImage img, ROILine line)
        {
            ROILine outLine = new ROILine();
            try
            {
                WorldPlane2Point(
                    img,
                    line.StartX,
                    line.StartY,
                    out outLine._StartY,
                    out outLine._StartX
                );
                WorldPlane2Point(img, line.EndX, line.EndY, out outLine._EndY, out outLine._EndX);
                outLine = new ROILine(outLine.StartY, outLine.StartX, outLine.EndY, outLine.EndX);
                return outLine;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outLine;
            }
        }

        /// <summary>
        /// 世界坐标矩形转换成当前图像坐标系
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="inRectangle2">输入矩形</param>
        /// <returns>返回当前图像坐标系矩形</returns>
        public static Rect2_Info Rectangle2PixelPlane(RImage img, Rect2_Info inRectangle2)
        {
            Rect2_Info outRectangle2 = new Rect2_Info();
            try
            {
                WorldPlane2Point(
                    img,
                    inRectangle2.CenterX,
                    inRectangle2.CenterY,
                    out outRectangle2.CenterY,
                    out outRectangle2.CenterX
                );
                outRectangle2.Phi = inRectangle2.Phi * 2 / (img.ScaleY + img.ScaleX);
                return outRectangle2;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outRectangle2;
            }
        }

        /// <summary>
        /// 世界坐标圆转换成当前图像坐标系
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="circel">输入圆</param>
        /// <returns>返回当前图像坐标系圆</returns>
        public static Circle_Info Circle2PixelPlane(RImage img, Circle_Info circel)
        {
            Circle_Info outCircle = new Circle_Info();
            try
            {
                WorldPlane2Point(
                    img,
                    circel.CenterX,
                    circel.CenterY,
                    out outCircle.CenterY,
                    out outCircle.CenterX
                );
                outCircle.Radius = circel.Radius * 2 / (img.ScaleY + img.ScaleX);
                return outCircle;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outCircle;
            }
        }

        /// <summary>
        /// 世界坐标圆转换成当前图像坐标系
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="circel">输入圆</param>
        /// <returns>返回当前图像坐标系圆</returns>
        public static ROICircle Circle2PixelPlane(RImage img, ROICircle circel)
        {
            ROICircle outCircle = new ROICircle();
            try
            {
                WorldPlane2Point(
                    img,
                    circel.CenterX,
                    circel.CenterY,
                    out outCircle._CenterY,
                    out outCircle._CenterX
                );
                outCircle.Radius = circel.Radius * 2 / (img.ScaleY + img.ScaleX);
                return outCircle;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outCircle;
            }
        }

        /// <summary>
        /// 世界坐标系椭圆转换成图像坐标系
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="inEllipse">输入椭圆</param>
        /// <returns>返回当前图像坐标系椭圆</returns>
        public static Ellipse_Info Ellipse2PixelPlane(RImage img, Ellipse_Info inEllipse)
        {
            Ellipse_Info outEllipse = new Ellipse_Info();
            try
            {
                WorldPlane2Point(
                    img,
                    inEllipse.CenterX,
                    inEllipse.CenterY,
                    out outEllipse.CenterY,
                    out outEllipse.CenterX
                );
                outEllipse.Radius1 = inEllipse.Radius1 * 2 / (img.ScaleY + img.ScaleX);
                outEllipse.Radius2 = inEllipse.Radius2 * 2 / (img.ScaleY + img.ScaleX);
                return outEllipse;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return outEllipse;
            }
        }
    }
}