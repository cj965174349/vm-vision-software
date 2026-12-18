using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HalconDotNet;
using VM.Halcon.Config;
using VM.Halcon.Model;
using VM.Start.Common.Enums;
using VM.Start.Dialogs.Views;
using VM.Start.Services;

namespace VM.Start.Common
{
    /// <summary>查找模板</summary>
    public class Find
    {
        /// <summary>
        /// 创建模板-金字塔等级,数值越大,细节越少,匹配时间越短,反之亦然
        /// </summary>
        /// <param name="type">模板类型</param>
        /// <param name="image">图像</param>
        /// <param name="temp">模板区域</param>
        /// <param name="thresholdLow">边缘低阈值</param>
        /// <param name="levers">金字塔等级</param>
        /// <param name="angleStep">角度步距 0：auto</param>
        /// <param name="minScale">最小比例</param>
        /// <param name="maxScale">最大比例</param>
        /// <param name="scaleStep">缩放步距 0:auto</param>
        /// <param name="polar">对比极性</param>
        /// <param name="starPhi">最小角度</param>
        /// <param name="endPhi">最大角度</param>
        /// <param name="optimization">精细程度</param>
        /// <param name="minContrast"></param>
        /// <param name="TempHandle">模板句柄</param>
        /// <param name="thresholdHigh">边缘低阈值</param>
        public static void CreateModel(
            eModelType type,
            HImage image,
            CreateModelParams param,
            ref HHandle TempHandle
        )
        {
            try
            {
                switch (type)
                {
                    case eModelType.形状模板:
                        HTuple opt = REnum.EnumToStr(param.Optimization);
                        HTuple pol = REnum.EnumToStr(param.Polar);
                        HTuple angleStep = param.AngleStep == 0 ? new HTuple( "auto") : new HTuple( param.AngleStep);
                        HTuple scaleStep = param.ScaleStep == 0 ?new HTuple( "auto") : new HTuple( param.ScaleStep);
                        HTuple numLevels= param.NumLevels == 0 ?new HTuple( "auto") : new HTuple( param.NumLevels);
                        ((HShapeModel)TempHandle).CreateScaledShapeModelXld(
                            image.EdgesSubPix("canny", 1, param.ThresholdLow, param.ThresholdHigh), //边缘运算符,滤波器,低阈值，高阈值
                            numLevels, //金字塔的层数，可设为“auto”或0—10的整数  5
                            Math.Round(param.StarPhi * Math.PI / 180, 3), //模板旋转的起始角度     HTuple(-45).Rad()
                            Math.Round((param.EndPhi - param.StarPhi) * Math.PI / 180, 3), //模板旋转角度范围, >=0     HTuple(360).Rad()
                            angleStep, //旋转角度的步长， >=0 and <=pi/16   auto
                            param.MinScale, //模板最小比例 0.9
                            param.MaxScale, //模板最大比例   1.1
                            scaleStep, //模板比例的步长  "auto"
                            opt, //设置模板优化和模板创建方法  none
                            pol, //匹配方法设置: ignore_color_polarity"忽略颜色极性  "ignore_global_polarity"忽视全部极性  "ignore_local_polarity"无视局部极性 "use_polarity"使用极性
                            param.MinContrast
                        );
                        break;
                    case eModelType.灰度模板:
                        ((HNCCModel)TempHandle).CreateNccModel(
                            image,
                            param.NumLevels,
                            Math.Round(param.StarPhi * Math.PI / 180, 3),
                            Math.Round((param.EndPhi - param.StarPhi) * Math.PI / 180, 3),
                            param.AngleStep,
                            REnum.EnumToStr(param.Polar)
                        );
                        break;
                }
            }
            catch (Exception ex)
            {
                MessageView.Ins.MessageBoxShow("图像对比度太低，无法创建模版!", eMsgType.Error);
                //MessageBox.Show(ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }
        }

        /// <summary>
        /// 用现成的 XLD 边缘直接建形状模板（自己已经算过 EdgesSubPix 时用，避免重复提边）。
        /// 建模板的"模型原点"就是这批 XLD 的外接框中心，调用方拿 edges 的 bbox 中心
        /// 就能把模板轮廓准确画回它在图像里的位置（不依赖匹配结果）。
        /// 灰度模板不能用 XLD 建，调用方请走 <see cref="CreateModel"/>。
        /// </summary>
        public static void CreateModelFromXld(
            HXLDCont edges,
            CreateModelParams param,
            ref HHandle TempHandle
        )
        {
            try
            {
                HTuple opt = REnum.EnumToStr(param.Optimization);
                HTuple pol = REnum.EnumToStr(param.Polar);
                HTuple angleStep = param.AngleStep == 0 ? new HTuple("auto") : new HTuple(param.AngleStep);
                HTuple scaleStep = param.ScaleStep == 0 ? new HTuple("auto") : new HTuple(param.ScaleStep);
                HTuple numLevels = param.NumLevels == 0 ? new HTuple("auto") : new HTuple(param.NumLevels);
                ((HShapeModel)TempHandle).CreateScaledShapeModelXld(
                    edges,
                    numLevels,
                    Math.Round(param.StarPhi * Math.PI / 180, 3),
                    Math.Round((param.EndPhi - param.StarPhi) * Math.PI / 180, 3),
                    angleStep,
                    param.MinScale,
                    param.MaxScale,
                    scaleStep,
                    opt,
                    pol,
                    param.MinContrast
                );
            }
            catch (Exception)
            {
                MessageView.Ins.MessageBoxShow("图像对比度太低，无法创建模版!", eMsgType.Error);
            }
        }

        // /// <summary>
        // /// 创建模板-金字塔等级,数值越大,细节越少,匹配时间越短,反之亦然
        // /// </summary>
        // /// <param name="type">模板类型</param>
        // /// <param name="image">图像</param>
        // /// <param name="temp">模板区域</param>
        // /// <param name="threshold">边缘阈值</param>
        // /// <param name="levers">金字塔等级</param>
        // /// <param name="minScale">最小比例</param>
        // /// <param name="maxScale">最大比例</param>
        // /// <param name="polar">对比极性</param>
        // /// <param name="starPhi">最小角度</param>
        // /// <param name="endPhi">最大角度</param>
        // /// <param name="TempHandle">模板句柄</param>
        // public static void CreateModel(
        //     eModelType type,
        //     HImage image,
        //     HObject temp,
        //     int threshold,
        //     int levers,
        //     double starPhi,
        //     double endPhi,
        //     double minScale,
        //     double maxScale,
        //     eCompType polar,
        //     eOptimization optimization,
        //     ref HHandle TempHandle
        // )
        // {
        //     try
        //     {
        //         HImage Reduceimage = new HImage();
        //         if (temp != null && temp.IsInitialized())
        //         {
        //             HRegion region = new HRegion(temp);
        //             HRegion ReduceRegion = image.GetDomain().Difference(region);
        //             Reduceimage = image.ReduceDomain(ReduceRegion);
        //         }
        //         else
        //         {
        //             Reduceimage = new HImage(image);
        //         }
        //
        //         switch (type)
        //         {
        //             case eModelType.形状模板:
        //                 ((HShapeModel)TempHandle).CreateScaledShapeModelXld(
        //                     Reduceimage.EdgesSubPix("canny", 1, 20, threshold), //边缘运算符,滤波器,低阈值，高阈值
        //                     "auto", //金字塔的层数，可设为“auto”或0—10的整数  5
        //                     Math.Round(starPhi * Math.PI / 180, 3), //模板旋转的起始角度     HTuple(-45).Rad()
        //                     Math.Round((endPhi - starPhi) * Math.PI / 180, 3), //模板旋转角度范围, >=0     HTuple(360).Rad()
        //                     "auto", //旋转角度的步长， >=0 and <=pi/16   auto
        //                     minScale, //模板最小比例 0.9
        //                     maxScale, //模板最大比例   1.1
        //                     "auto", //模板比例的步长  "auto"
        //                     REnum.EnumToStr(optimization), //设置模板优化和模板创建方法  none
        //                     REnum.EnumToStr(
        //                         polar), //匹配方法设置: ignore_color_polarity"忽略颜色极性  "ignore_global_polarity"忽视全部极性  "ignore_local_polarity"无视局部极性 "use_polarity"使用极性
        //                     5
        //                 );
        //                 break;
        //             case eModelType.灰度模板:
        //                 ((HNCCModel)TempHandle).CreateNccModel(
        //                     image,
        //                     "auto",
        //                     Math.Round(starPhi * Math.PI / 180, 3),
        //                     Math.Round((endPhi - starPhi) * Math.PI / 180, 3),
        //                     "auto",
        //                     "use_polarity"
        //                 );
        //                 break;
        //         }
        //     }
        //     catch (Exception ex)
        //     {
        //         MessageView.Ins.MessageBoxShow("图像对比度太低，无法创建模版!", eMsgType.Error);
        //         //MessageBox.Show(ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Hand);
        //     }
        // }


        /// <summary>
        /// 查找最佳模板
        /// </summary>
        /// <param name="_Type">模板类型</param>
        /// <param name="_Model">模式</param>
        /// <param name="image">图片</param>
        /// <param name="_region">寻找区域</param>
        /// <param name="outCoord">输出坐标</param>
        public static int FindModel(
            eModelType type,
            HImage image,
            HHandle model,
            FindModelParams param,
            out Coord_Info outCoord
        )
        {
            outCoord = new Coord_Info();
            try
            {
                HTuple row,
                    col,
                    phi,
                    scale,
                    score;
                if (image.IsInitialized())
                {
                    if (type == eModelType.形状模板)
                    {
                        ((HShapeModel)model).FindScaledShapeModel(
                            image,
                            Math.Round(param.StarPhi * Math.PI / 180, 3), //模板旋转的起始角度     HTuple(-45).Rad()
                            Math.Round((param.OverPhi - param.StarPhi) * Math.PI / 180,
                                3), //模板旋转角度范围, >=0     HTuple(360).Rad()
                            param.MinScale, //模板最小比例 0.9
                            param.MaxScale, //模板最大比例   1.0
                            param.MinScore, //最小分数
                            1, //匹配数量
                            param.MaxOverlap, //最大重叠
                            "least_squares", //亚像素模式
                            param.NumLevels, //金字塔级别
                            param.GreedDegree, //贪心算法
                            out row, //结果行
                            out col, //结果列
                            out phi, //结果角度
                            out scale, //相关性
                            out score
                        ); //匹配分数
                        if (score.Length <= 0) return score.Length;
                        outCoord.Y = Math.Round(row[0].D, 4);
                        outCoord.X = Math.Round(col[0].D, 4);
                        outCoord.Phi = Math.Round(phi[0].D, 4);
                        outCoord.Score = Math.Round(score[0].D, 4);
                        // 缩放也要带回去：只按 row/col/phi 画轮廓，模型一旦以 0.9/1.1 命中，
                        // 轮廓就和实物差一圈（模板越小越明显），现场看到的就是"轮廓和实物不重叠"。
                        outCoord.Scale = Math.Round(scale.Length > 0 ? scale[0].D : 1.0, 4);

                        return score.Length;
                    }
                    else if (type == eModelType.灰度模板)
                    {
                        HOperatorSet.FindNccModel(
                            image,
                            model,
                            Math.Round(param.StarPhi * Math.PI / 180, 3),
                            Math.Round((param.OverPhi - param.StarPhi) * Math.PI / 180, 3),
                            param.MinScore,
                            1,
                            param.MaxOverlap,
                            "true",
                            param.NumLevels,
                            out row,
                            out col,
                            out phi,
                            out score
                        );
                        if (score.Length > 0)
                        {
                            outCoord.Y = row[0].D;
                            outCoord.X = col[0].D;
                            outCoord.Phi = phi[0].D;
                        }

                        return score.Length;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageView.Ins.MessageBoxShow("搜索区域内未找到模版!", eMsgType.Error);
                //MessageBox.Show(ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }

            return 0;
        }

        /// <summary>
        /// 查找模板多个
        /// </summary>
        /// <param name="type">模板类型</param>
        /// <param name="image">图片</param>
        /// <param name="model">模板句柄</param>
        /// <param name="minScore">最小分数</param>
        /// <param name="number">匹配数量</param>
        /// <param name="maxOverl">最大重叠</param>
        /// <param name="greedDeg">贪心算法</param>
        /// <param name="FStarPhi">最小角度</param>
        /// <param name="FOverPhi">最大角度</param>
        /// <param name="FMinScale">最小比例</param>
        /// <param name="FMaxScale">最大比例</param>
        /// <param name="FLevers">金字塔等级</param>
        /// <param name="outCoord">输出坐标</param>
        public static int FindModels(
            eModelType type,
            HImage image,
            HHandle model,
            FindModelParams param,
            out List<Coord_Info> outCoord
        )
        {
            outCoord = new List<Coord_Info>();
            try
            {
                HTuple row,
                    col,
                    phi,
                    scale,
                    score;
                if (image.IsInitialized())
                {
                    if (type == eModelType.形状模板)
                    {
                        ((HShapeModel)model).FindScaledShapeModel(
                            image,
                            Math.Round(param.StarPhi * Math.PI / 180, 3), //模板旋转的起始角度     HTuple(-45).Rad()
                            Math.Round((param.OverPhi - param.StarPhi) * Math.PI / 180,
                                3), //模板旋转角度范围, >=0     HTuple(360).Rad()
                            param.MinScale, //模板最小比例 0.9
                            param.MaxScale, //模板最大比例   1.0（原先误写成 MinScale，导致缩小/放大范围被压成 0，匹配恒按 0.9 缩放）
                            param.MinScore, //最小分数
                            param.NumberMatch, //匹配数量
                            param.MaxOverlap, //最大重叠
                            "least_squares", //亚像素模式
                            param.NumLevels, //金字塔级别
                            param.GreedDegree, //贪心算法
                            out row, //结果行
                            out col, //结果列
                            out phi, //结果角度
                            out scale, //相关性
                            out score
                        ); //匹配分数
                        if (score.Length > 0)
                        {
                            for (int i = 0; i < score.Length; i++)
                            {
                                outCoord.Add(
                                    new Coord_Info()
                                    {
                                        X = col[i].D,
                                        Y = row[i].D,
                                        Phi = phi[i].D,
                                        Score = score[i].D,
                                        Scale = scale.Length > i ? scale[i].D : 1.0
                                    }
                                );
                            }
                        }

                        return score.Length;
                    }

                    if (type == eModelType.灰度模板)
                    {
                        HOperatorSet.FindNccModel(
                            image,
                            model,
                            Math.Round(param.StarPhi * Math.PI / 180, 3),
                            Math.Round((param.OverPhi - param.StarPhi) * Math.PI / 180, 3),
                            param.MinScore,
                            param.NumberMatch,
                            param.MaxOverlap,
                            "true",
                            param.NumLevels,
                            out row,
                            out col,
                            out phi,
                            out score
                        );
                        if (score.Length > 0)
                        {
                            for (int i = 0; i < score.Length; i++)
                            {
                                outCoord.Add(
                                    new Coord_Info()
                                    {
                                        X = col[i].D,
                                        Y = row[i].D,
                                        Phi = phi[i].D,
                                        Score = score[i].D
                                    }
                                );
                            }
                        }

                        return score.Length;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageView.Ins.MessageBoxShow("搜索区域内未找到模版!", eMsgType.Error);
                //MessageBox.Show(ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }

            return 0;
        }


        public static void FindBarCorde(
            HImage img,
            HObject _SymbolXLDs,
            HTuple _DataCodeHandle,
            int _CordeNum,
            HTuple _CodeType,
            out HXLDCont _Corde2DXLD,
            out string _DecodedDataStrings
        )
        {
            string m_BarCorde = "Error";
            HObject m_SymbolXLDs = new HObject();
            HTuple m_DecodedDataStrings = new HTuple();
            m_DecodedDataStrings = "";
            HOperatorSet.FindBarCode(
                img,
                out m_SymbolXLDs,
                _DataCodeHandle,
                _CodeType,
                out m_DecodedDataStrings
            );
            _Corde2DXLD = new HRegion(m_SymbolXLDs);
            m_SymbolXLDs.Dispose(); // 结果已拷入输出对象，释放算子中间句柄
            for (int i = 0; i < m_DecodedDataStrings.Length; ++i)
            {
                m_BarCorde += m_DecodedDataStrings[i] + "\r\n";
            }

            _DecodedDataStrings = m_BarCorde;
        }

        /// <summary>
        /// 二维码读取
        /// </summary>
        /// <param name="img">输入图像</param>
        /// <param name="_SymbolXLDs">轮廓</param>
        /// <param name="_DataCodeHandle">句柄</param>
        /// <param name="_Corde2DXLD">输出轮廓</param>
        /// <param name="_DecodedDataStrings">条码内容</param>
        /// <returns></returns>
        ///ToDo:二维码读取
        public static void FindCorde2D(
            HImage img,
            HObject _SymbolXLDs,
            HTuple _DataCodeHandle,
            int _CordeNum,
            HTuple _ResultHandles,
            out HXLDCont _Corde2DXLD,
            out string _DecodedDataStrings
        )
        {
            string m_Corde2D = "";
            HObject m_SymbolXLDs = new HObject();
            HTuple m_ResultHandles = new HTuple();
            HTuple m_DecodedDataStrings = new HTuple();
            HOperatorSet.FindDataCode2d(
                img,
                out m_SymbolXLDs,
                _DataCodeHandle,
                "stop_after_result_num",
                _CordeNum,
                out m_ResultHandles,
                out m_DecodedDataStrings
            );
            //HOperatorSet.FindDataCode2d(img, out m_SymbolXLDs, _DataCodeHandle, new HTuple(), new HTuple(6), out m_ResultHandles, out m_DecodedDataStrings);
            _Corde2DXLD = new HXLDCont(m_SymbolXLDs);
            m_SymbolXLDs.Dispose(); // 结果已拷入输出对象，释放算子中间句柄
            for (int i = 0; i < m_DecodedDataStrings.Length; ++i)
            {
                m_Corde2D += m_DecodedDataStrings[i] + "\r\n";
            }

            _DecodedDataStrings = m_Corde2D;
        }

        /// <summary>
        /// 计算面积灰度
        /// </summary>
        /// <param name="MaxImage">搜索区域</param>
        /// <param name="MinImage">灰度图像</param>
        /// <param name="MinVPT">最小阈值</param>
        /// <param name="MaxVPT">最大阈值</param>
        /// <param name="Area">面积</param>
        /// <param name="Mean">平均灰度</param>
        /// <param name="Min">最小灰度</param>
        /// <param name="Max">最大灰度</param>
        /// <param name="Range">灰度范围</param>
        public static void FindLumaCheck(
            HImage MaxImage,
            HImage MinImage,
            double MinVPT,
            double MaxVPT,
            out double Area,
            out double Mean,
            out double Min,
            out double Max,
            out double Range,
            out HXLDCont hrange
        )
        {
            HOperatorSet.Intensity(MaxImage, MinImage, out HTuple mean, out HTuple deviation);
            HOperatorSet.MinMaxGray(
                MinImage,
                MaxImage,
                0,
                out HTuple min,
                out HTuple max,
                out HTuple range
            );
            HOperatorSet.ReduceDomain(MinImage, MaxImage, out HObject IMagereduce);
            HOperatorSet.Threshold(IMagereduce, out HObject region, MinVPT, MaxVPT);
            HOperatorSet.AreaCenter(region, out HTuple area_max, out HTuple row, out HTuple column);
            region.Dispose();
            IMagereduce.Dispose();

            hrange = new HXLDCont();
            Area = (double)area_max; //面积
            Mean = (double)mean; //平均灰度
            Min = (double)min; //最小灰度
            Max = (double)max; //最大灰度
            Range = (double)range; //灰度范围
        }

        /// <summary>
        /// 根据坐标重定位矩阵的位置
        /// </summary>
        /// <param name="inRectangleList">输入原始矩阵</param>
        /// <param name="inCoordInfo">坐标系</param>
        /// <param name="outRectangleList">输出像素矩阵</param>
        public static void RectPosition(
            RImage img,
            List<Rect2_Info> inRectangleList,
            Coord_Info inCoordInfo,
            out List<Rect2_Info> outRectangleList
        )
        {
            try
            {
                outRectangleList = new List<Rect2_Info>();
                HHomMat2D homMat2D = new HHomMat2D();
                homMat2D = homMat2D.HomMat2dRotateLocal(inCoordInfo.Phi);
                homMat2D = homMat2D.HomMat2dTranslate(inCoordInfo.X, inCoordInfo.Y);
                foreach (Rect2_Info r in inRectangleList)
                {
                    double x,
                        y,
                        row,
                        col;
                    x = homMat2D.AffineTransPoint2d(r.CenterX, r.CenterY, out y);
                    Aff.WorldPlane2Point(img, x, y, out row, out col);
                    Rect2_Info temp_R = new Rect2_Info();
                    temp_R.CenterY = row;
                    temp_R.CenterX = col;
                    temp_R.Phi = r.Phi + inCoordInfo.Phi;
                    //temp_R.Length1 = r.Length1 / (img.ScaleX + img.ScaleY) / 2;
                    //temp_R.Length2 = r.Length2 / (img.ScaleX + img.ScaleY) / 2;
                    //此处错误  应该是行列的比例整体除以2  yoga 20180827
                    temp_R.Length1 = r.Length1 / ((img.ScaleX + img.ScaleY) / 2);
                    temp_R.Length2 = r.Length2 / ((img.ScaleX + img.ScaleY) / 2);
                    outRectangleList.Add(temp_R);
                }
            }
            catch (Exception ex)
            {
                outRectangleList = new List<Rect2_Info>();
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 获取矩形框的值
        /// </summary>
        /// <param name="image">输入图像</param>
        /// <param name="inRectangleList">矩形阵列</param>
        /// <param name="inPreTreatMent">预处理</param>
        /// <param name="outRectInfo">返回Rect_Info列表</param>
        public static void QueryRectInfo(
            RImage image,
            List<Rect2_Info> inRectangleList,
            eFilterMode inPreTreatMent,
            out List<RectRoiInfo> outRectInfo
        )
        {
            try
            {
                outRectInfo = new List<RectRoiInfo>();
                HRegion m_Region = new HRegion();
                var rowList = from datacell in inRectangleList select datacell.CenterY;
                var colList = from datacell in inRectangleList select datacell.CenterX;
                var phiList = from datacell in inRectangleList select datacell.Phi;
                var length1List = from datacell in inRectangleList select datacell.Length1;
                var length2List = from datacell in inRectangleList select datacell.Length2;
                m_Region.GenRectangle2(
                    new HTuple(rowList.ToArray()),
                    new HTuple(colList.ToArray()),
                    new HTuple(phiList.ToArray()),
                    new HTuple(length1List.ToArray()),
                    new HTuple(length2List.ToArray())
                );
                int count = m_Region.CountObj();
                if (inPreTreatMent == eFilterMode.无)
                {
                }
                else if (inPreTreatMent == eFilterMode.均值滤波)
                {
                    image = RImage.ToRImage(image.MeanImage(3, 3));
                }
                else if (inPreTreatMent == eFilterMode.中值滤波)
                {
                    image = RImage.ToRImage(image.MedianImage("circle", 1, "mirrored"));
                }
                else if (inPreTreatMent == eFilterMode.高斯滤波)
                {
                    image = RImage.ToRImage(image.GaussFilter(3));
                }
                else if (inPreTreatMent == eFilterMode.平滑滤波)
                {
                    image = RImage.ToRImage(image.SmoothImage("deriche2", 0.5));
                }

                for (int i = 0; i < count; i++)
                {
                    RectRoiInfo _RectInfo = new RectRoiInfo();
                    m_Region[i + 1].GetRegionPoints(out HTuple rows, out HTuple cols);
                    HTuple temp_values = image.GetGrayval(rows, cols);
                    _RectInfo.X = inRectangleList[i].CenterX * image.ScaleX;
                    _RectInfo.Y = inRectangleList[i].CenterY * image.ScaleY;
                    _RectInfo.Value_Avg = temp_values.TupleMean().D;
                    _RectInfo.Value_Median = temp_values.TupleMedian().D;
                    _RectInfo.Value_Max = temp_values.TupleMax().D;
                    _RectInfo.Value_Min = temp_values.TupleMin().D;
                    _RectInfo.X_List = cols.TupleMult(image.ScaleX).ToDArr().ToList();
                    _RectInfo.Y_List = rows.TupleMult(image.ScaleY).ToDArr().ToList();
                    _RectInfo.Value_List = temp_values.ToDArr().ToList();
                    outRectInfo.Add(_RectInfo);
                }

                m_Region.Dispose();
            }
            catch (Exception ex)
            {
                outRectInfo = new List<RectRoiInfo>();
                Debug.Write(ex.Message);
            }
        }

        /// <summary>
        /// 返回筛选后的数据列表，升序排列
        /// </summary>
        /// <param name="list">原始数据列表</param>
        /// <param name="type">筛选类型 max，mid，min</param>
        /// <param name="percent">百分比 0~1</param>
        /// <returns>返回筛选后的数据，升序排列 eg （list，“max”，0.8）排序后选出最大的80%数据</returns>
        public static List<double> QueryList(List<double> list, string type, double percent)
        {
            list.Sort();
            int per = (int)(list.Count * percent);
            per = per > 0 ? per : 1;
            if (type == "max")
                list = list.Skip((int)(list.Count * (1 - percent))).ToList();
            else if (type == "mid")
                //list = list.Skip((int)(list.Count * (1 - percent / 2))).Take((int)(list.Count * percent)).ToList();
                list = list.Skip(
                        (int)Math.Round(list.Count * ((1 - percent) / 2), MidpointRounding.ToEven)
                    )
                    .Take(per)
                    .ToList(); // magical 20171016原来的算法错误!,返回错误
            else if (type == "min")
                list = list.Take(per).ToList();
            return list;
        }

        /// <summary>
        /// 首次筛选异常点排除
        /// </summary>
        /// <param name="list">点集合</param>
        /// <returns>排除异常值-21474836的点</returns>
        public static List<double> DelList(List<double> list)
        {
            int i;
            List<double> templist = list.ToList();
            for (i = 0; i <= templist.Count - 1; i++)
            {
                if (templist[i] == -21474836)
                {
                    templist.RemoveAt(i);
                    i = i - 1;
                }
            }

            return templist;
        }
    }

    public class FindModelParams
    {
        public double MinScore { get; set; } = 0.5;
        public double MaxOverlap { get; set; } = 0.5;
        public double GreedDegree { get; set; } = 0.9;
        public double StarPhi { get; set; } = 0;
        public double OverPhi { get; set; } = 360;
        public double MinScale { get; set; } = 0.9;
        public double MaxScale { get; set; } = 1.1;
        public int NumLevels { get; set; } = 0;

        public int NumberMatch { get; set; } = 0;
    }

    /// <summary>
    /// 创建模板所需的参数对象
    /// </summary>
    public class CreateModelParams
    {
        /// <summary>
        /// 边缘高阈值
        /// </summary>
        public int ThresholdHigh { get; set; }= 30;

        /// <summary>
        /// 边缘低阈值
        /// </summary>
        public int ThresholdLow { get; set; } = 20;

        /// <summary>
        /// 金字塔等级
        /// </summary>
        public int NumLevels { get; set; } = 0;

        /// <summary>
        /// 最小角度
        /// </summary>
        public double StarPhi { get; set; } = 0;

        /// <summary>
        /// 最大角度
        /// </summary>
        public double EndPhi { get; set; } = 360;

        public double AngleStep { get; set; } = 0;


        /// <summary>
        /// 最小比例
        /// </summary>
        public double MinScale { get; set; } = 1;

        /// <summary>
        /// 最大比例
        /// </summary>
        public double MaxScale { get; set; } = 1;

        public double ScaleStep { get; set; } = 0;

        /// <summary>
        /// 对比极性
        /// </summary>
        public eCompType Polar { get; set; } = eCompType.黑白对比局部不一致;

        /// <summary>
        /// 优化选项
        /// </summary>
        public eOptimization Optimization { get; set; } = eOptimization.自动;

        /// <summary>
        /// 对比度
        /// </summary>
        public int MinContrast { get; set; } = 0;
    }
}