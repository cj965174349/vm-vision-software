using System.Collections.Generic;
using System.Linq;
using HalconDotNet;
using VM.Halcon.Config;
using VM.Start.Services;

namespace VM.Start.Common
{
    /// <summary>综合函数</summary>
    public class Gen
    {
        /// <summary>
        /// 获取坐标中心箭头-长
        /// </summary>
        /// <param name="img"></param>
        /// <param name="coord"></param>
        /// <returns></returns>
        public static HXLDCont GetCoord(RImage img, Coord_Info coord)
        {
            img.GetImageSize(out int Width, out int Height);
            HTuple row1 = new HTuple(new double[] { 0, 0 });
            HTuple col1 = new HTuple(new double[] { 0, 0 });
            HTuple row2 = new HTuple(new double[] { 0, Width / 20 });
            HTuple col2 = new HTuple(new double[] { Height / 20, 0 });
            Gen.GenArrow(out HXLDCont CoordXLD, row1, col1, row2, col2, 5, 5);
            Aff.WorldPlane2Point(img, coord.X, coord.Y, out double row, out double col);
            HHomMat2D hom = new HHomMat2D();
            hom.VectorAngleToRigid(0, 0, 0, row, col, coord.Phi);
            return CoordXLD.AffineTransContourXld(hom);
        }

        /// <summary>
        /// 获取坐标中心箭头-短
        /// </summary>
        /// <param name="img"></param>
        /// <param name="coord"></param>
        /// <returns></returns>
        public static HXLDCont GetCoordShort(RImage img, Coord_Info coord)
        {
            int Width,
                Height;
            double row,
                col;
            img.GetImageSize(out Width, out Height);
            HTuple row1 = new HTuple(new double[] { 0, 0 });
            HTuple col1 = new HTuple(new double[] { 0, 0 });
            HTuple row2 = new HTuple(new double[] { 0, Height / 2 });
            HTuple col2 = new HTuple(new double[] { Width / 2, 0 });
            Gen.GenArrow(out HXLDCont CoordXLD, row1, col1, row2 / 30, col2 / 20, 4, 4);
            Aff.WorldPlane2Point(img, coord.X, coord.Y, out row, out col);
            HHomMat2D hom = new HHomMat2D();
            hom.VectorAngleToRigid(0, 0, 0, row, col, coord.Phi);
            CoordXLD = CoordXLD.AffineTransContourXld(hom);
            return CoordXLD;
        }

        /// <summary>
        /// 获取区域中心
        /// </summary>
        /// <param name="img">图像信息</param>
        /// <param name="inEllipse">输入椭圆</param>
        /// <returns>返回当前图像坐标系椭圆</returns>
        public static void GetAreaCenter(
            HRegion region,
            out double area,
            out double row,
            out double col
        )
        {
            HTuple _ROW = null,
                _COL = null,
                _Area = null;
            HOperatorSet.AreaCenter(region, out _Area, out _ROW, out _COL);
            row = _ROW;
            col = _COL;
            area = _Area;
        }

        /// <summary>创建点xld</summary>
        /// <param name="MeasCross"></param>
        /// <param name="RowList"></param>
        /// <param name="ColList"></param>
        /// <param name="size"></param>
        /// <param name="angle"></param>
        public static void GenCross(
            out HObject MeasCross,
            HTuple RowList,
            HTuple ColList,
            HTuple size,
            HTuple angle
        )
        {
            HOperatorSet.GenCrossContourXld(out MeasCross, RowList, ColList, size, angle);
        }

        /// <summary>创建结果xld-圆 </summary>
        /// <param name="ResultXLD"></param>
        /// <param name="CenterX"></param>
        /// <param name="CenterY"></param>
        /// <param name="Radius"></param>
        public static void GenCircle(
            out HObject ResultXLD,
            double CenterX,
            double CenterY,
            double Radius
        )
        {
            HOperatorSet.GenCircleContourXld(
                out ResultXLD,
                CenterY,
                CenterX,
                Radius,
                0,
                6.28318,
                "positive",
                1
            );
        }

        /// <summary>创建结果xld-线</summary>
        /// <param name="ResultXLD"></param>
        /// <param name="StartX"></param>
        /// <param name="StartY"></param>
        /// <param name="EndX"></param>
        /// <param name="EndY"></param>
        public static void GenContour(
            out HObject ResultXLD,
            double StartX,
            double StartY,
            double EndX,
            double EndY
        )
        {
            HOperatorSet.GenContourPolygonXld(
                out ResultXLD,
                new HTuple(StartX, StartY),
                new HTuple(EndX, EndY)
            );
        }

        /// <summary>创建箭头xld</summary>
        /// <param name="ho_Arrow">返回箭头轮廓</param>
        /// <param name="hv_Row1">起始点row</param>
        /// <param name="hv_Column1">起始点col</param>
        /// <param name="hv_Row2">终点row</param>
        /// <param name="hv_Column2">终点col</param>
        /// <param name="hv_HeadLength">箭头长度</param>
        /// <param name="hv_HeadWidth">箭头宽度</param>
        public static void GenArrow(
            out HXLDCont ho_Arrow,
            HTuple hv_Row1,
            HTuple hv_Column1,
            HTuple hv_Row2,
            HTuple hv_Column2,
            HTuple hv_HeadLength,
            HTuple hv_HeadWidth
        )
        {
            HTuple hv_Length = null,
                hv_ZeroLengthIndices = null;
            HTuple hv_DR = null,
                hv_DC = null,
                hv_HalfHeadWidth = null;
            HTuple hv_RowP1 = null,
                hv_ColP1 = null,
                hv_RowP2 = null;
            HTuple hv_ColP2 = null,
                hv_Index = null;
            // Initialize local and output iconic Vars
            ho_Arrow = new HXLDCont();
            HXLDCont ho_TempArrow = new HXLDCont();
            HOperatorSet.DistancePp(hv_Row1, hv_Column1, hv_Row2, hv_Column2, out hv_Length);
            //
            //Mark arrows with identical start and end point
            //(set Length to -1 to avoid division-by-zero exception)
            hv_ZeroLengthIndices = hv_Length.TupleFind(0);
            if ((int)(new HTuple(hv_ZeroLengthIndices.TupleNotEqual(-1))) != 0)
            {
                if (hv_Length == null)
                    hv_Length = new HTuple();
                hv_Length[hv_ZeroLengthIndices] = -1;
            }

            //
            //Calculate auxiliary Vars.
            hv_DR = (1.0 * (hv_Row2 - hv_Row1)) / hv_Length;
            hv_DC = (1.0 * (hv_Column2 - hv_Column1)) / hv_Length;
            hv_HalfHeadWidth = hv_HeadWidth / 2.0;
            //
            //Calculate end points of the arrow head.
            hv_RowP1 =
                (hv_Row1 + ((hv_Length - hv_HeadLength) * hv_DR)) + (hv_HalfHeadWidth * hv_DC);
            hv_ColP1 =
                (hv_Column1 + ((hv_Length - hv_HeadLength) * hv_DC)) - (hv_HalfHeadWidth * hv_DR);
            hv_RowP2 =
                (hv_Row1 + ((hv_Length - hv_HeadLength) * hv_DR)) - (hv_HalfHeadWidth * hv_DC);
            hv_ColP2 =
                (hv_Column1 + ((hv_Length - hv_HeadLength) * hv_DC)) + (hv_HalfHeadWidth * hv_DR);
            //
            //Finally create output XLD contour for each input point pair
            for (
                hv_Index = 0;
                (int)hv_Index <= (int)((new HTuple(hv_Length.TupleLength())) - 1);
                hv_Index = (int)hv_Index + 1
            )
            {
                if ((int)(new HTuple(((hv_Length.TupleSelect(hv_Index))).TupleEqual(-1))) != 0)
                {
                    //Create_ single points for arrows with identical start and end point
                    ho_TempArrow.Dispose();
                    ho_TempArrow.GenContourPolygonXld(
                        hv_Row1.TupleSelect(hv_Index),
                        hv_Column1.TupleSelect(hv_Index)
                    );
                }
                else
                {
                    //Create arrow contour
                    ho_TempArrow.Dispose();
                    ho_TempArrow.GenContourPolygonXld(
                        (
                            (
                                (
                                    (
                                        (
                                            (
                                                (
                                                    (
                                                        (
                                                            (hv_Row1.TupleSelect(hv_Index))
                                                        ).TupleConcat(hv_Row2.TupleSelect(hv_Index))
                                                    )
                                                ).TupleConcat(hv_RowP1.TupleSelect(hv_Index))
                                            )
                                        ).TupleConcat(hv_Row2.TupleSelect(hv_Index))
                                    )
                                ).TupleConcat(hv_RowP2.TupleSelect(hv_Index))
                            )
                        ).TupleConcat(hv_Row2.TupleSelect(hv_Index)),
                        (
                            (
                                (
                                    (
                                        (
                                            (
                                                (
                                                    (
                                                        (
                                                            (hv_Column1.TupleSelect(hv_Index))
                                                        ).TupleConcat(
                                                            hv_Column2.TupleSelect(hv_Index)
                                                        )
                                                    )
                                                ).TupleConcat(hv_ColP1.TupleSelect(hv_Index))
                                            )
                                        ).TupleConcat(hv_Column2.TupleSelect(hv_Index))
                                    )
                                ).TupleConcat(hv_ColP2.TupleSelect(hv_Index))
                            )
                        ).TupleConcat(hv_Column2.TupleSelect(hv_Index))
                    );
                }

                if (!ho_Arrow.IsInitialized())
                {
                    ho_Arrow = ho_TempArrow;
                }

                ho_Arrow = ho_Arrow.ConcatObj(ho_TempArrow);
            }

            ho_TempArrow.Dispose();
            return;
        }

        /// <summary>
        /// 点排序
        /// </summary>
        /// <param name="rows"></param>
        /// <param name="cols"></param>
        public static void SortPairs(ref List<double> rows, ref List<double> cols)
        {
            HTuple hv_T1 = new HTuple(rows.ToArray());
            HTuple hv_T2 = new HTuple(cols.ToArray());
            //相同的方法 直接使用htuple返回结果
            SortPairs(ref hv_T1, ref hv_T2);
            rows = hv_T1.ToDArr().ToList();
            cols = hv_T2.ToDArr().ToList();
            return;
        }

        /// <summary>
        /// 点排序
        /// </summary>
        /// <param name="hv_T1"></param>
        /// <param name="hv_T2"></param>
        public static void SortPairs(ref HTuple hv_T1, ref HTuple hv_T2)
        {
            HTuple hv_Sorted1 = new HTuple();
            HTuple hv_Sorted2 = new HTuple();
            HTuple hv_SortMode = new HTuple();
            HTuple hv_Indices1 = new HTuple(),
                hv_Indices2 = new HTuple();
            if (
                (hv_T1.TupleMax().D - hv_T1.TupleMin().D)
                > (hv_T2.TupleMax().D - hv_T2.TupleMin().D)
            )
                hv_SortMode = new HTuple("1");
            else
                hv_SortMode = new HTuple("2");
            if (
                (int)(
                    (new HTuple(hv_SortMode.TupleEqual("1"))).TupleOr(
                        new HTuple(hv_SortMode.TupleEqual(1))
                    )
                ) != 0
            )
            {
                HOperatorSet.TupleSortIndex(hv_T1, out hv_Indices1);
                hv_Sorted1 = hv_T1.TupleSelect(hv_Indices1);
                hv_Sorted2 = hv_T2.TupleSelect(hv_Indices1);
            }
            else if (
                (int)(
                    (
                        new HTuple(
                            (new HTuple(hv_SortMode.TupleEqual("column"))).TupleOr(
                                new HTuple(hv_SortMode.TupleEqual("2"))
                            )
                        )
                    ).TupleOr(new HTuple(hv_SortMode.TupleEqual(2)))
                ) != 0
            )
            {
                HOperatorSet.TupleSortIndex(hv_T2, out hv_Indices2);
                hv_Sorted1 = hv_T1.TupleSelect(hv_Indices2);
                hv_Sorted2 = hv_T2.TupleSelect(hv_Indices2);
            }

            hv_T1 = hv_Sorted1;
            hv_T2 = hv_Sorted2;
        }
    }
}