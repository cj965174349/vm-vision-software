using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Net.Mail;

namespace YoloOnnx
{
    public class InferenceResult
    {
        /// <summary>
        /// 推理类型
        /// </summary>
        public ModelType ModelType { get; set; }
        /// <summary>
        /// 边界框
        /// </summary>
        public List<Boxes> Boxes { get; set; }

        /// <summary>
        /// 分类检测结果
        /// </summary>
        public ClassifyRes ClassifyRes { get; set; }

        /// <summary>
        /// 原图
        /// </summary>
        public Bitmap OriginalImage { get; set; }

        /// <summary>
        /// 模型信息
        /// </summary>
        public ModelInfo ModelInfo { get; set; }

        /// <summary>
        /// 预处理耗时(ms)
        /// </summary>
        public long PreprocessTime { get; set; }

        /// <summary>
        /// 推理耗时(ms)
        /// </summary>
        public long InferenceTime { get; set; }

        /// <summary>
        /// 后处理耗时(ms)
        /// </summary>
        public long PostprocessTime { get; set; }

        public Bitmap DrawReg(Color labelBoxColor, bool isShowLabel = true)
        {
            return DrawReg(labelBoxColor, isShowLabel, null, false);
        }

        /// <summary>
        /// 画结果图，可按外部给定的框顺序绘制并标注序号。
        ///
        /// 用途：模块把检测框按行/列重排后输出，画面上如果仍按内部顺序画，
        /// 操作员就无法用肉眼核对「X[0] 到底是哪一颗」。传 orderedBoxes 且
        /// showIndex=true 时，框旁会画出 #1 #2 ...，与输出数组下标一一对应。
        /// </summary>
        /// <param name="orderedBoxes">要绘制的框（null = 用 this.Boxes）</param>
        /// <param name="showIndex">是否在标签前画 #序号</param>
        public Bitmap DrawReg(Color labelBoxColor, bool isShowLabel, List<Boxes> orderedBoxes, bool showIndex,
            Func<int, Color> colorByLabel = null)
        {
            var boxes = orderedBoxes ?? Boxes;
            Bitmap img = null;
            switch (this.ModelType)
            {
                case ModelType.detect:
                case ModelType.obb:
                    img = DrawRects(OriginalImage, ModelInfo, boxes, labelBoxColor, isShowLabel, showIndex, colorByLabel);
                    break;
                case ModelType.classify:
                    img = DrawClassifyRes(OriginalImage, ModelInfo, ClassifyRes, labelBoxColor, isShowLabel);
                    break;
                case ModelType.segment:
                    img = DrawRectsAndMasks(OriginalImage, ModelInfo, boxes, labelBoxColor, isShowLabel);
                    break;
            }

            return img;
        }
        #region 绘制结果

        #region 绘制边界框
        private Bitmap DrawRects(Bitmap img, ModelInfo modelInfo, List<Boxes> boxes, Color color, bool showLabel = true, bool showIndex = false,
            Func<int, Color> colorByLabel = null)
        {
            Pen pen = new Pen(color, 2f);
            int resize = 640;
            if (modelInfo != null)
            {
                resize = Convert.ToInt16(modelInfo.Imgsz.Replace("[", "").Replace("]", "").Split(',')[0]);
            }
            // 字号跟着「图像尺寸 / 模型输入尺寸」缩放，但要夹住上下限：
            // 不夹的话 640 图配 320 模型会算出 30px 的大字，标签块比目标还大
            int fontSize = (int)Math.Round(Math.Max(img.Width, img.Height) / (double)resize * 8);
            fontSize = Math.Max(11, Math.Min(fontSize, 24));
            Font font = new Font("Arial", fontSize, FontStyle.Bold);

            Bitmap newImage = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(newImage))
            {
                // 不调 g.Clear：紧跟着的 DrawImage 铺满整幅，新建位图本来就是全 0，
                // 20MP 上这一句 Clear 白花 20~40ms（实测）。只有「不覆盖全图」的分支才需要它。
                g.DrawImage(img, 0, 0, img.Width, img.Height);

                // 文字直接画在透明背景上（无底色块），底下的图像内容原样透出。
                using (SolidBrush textBrush = new SolidBrush(color))
                {
                    for (int bi = 0; bi < boxes.Count; bi++)
                    {
                        var item = boxes[bi];

                        // 多标签分色：按类别 ID 取色（框与文字同色）；未启用时回退到统一色
                        Color boxColor = colorByLabel != null ? colorByLabel(item.LabelId) : color;
                        pen.Color = boxColor;
                        textBrush.Color = boxColor;

                        float tempDegress = (float)(item.Angle * 180 / Math.PI);
                        var s = g.Save();

                        // 将画布中心移动到矩形中心点
                        g.TranslateTransform(item.X, item.Y);
                        g.RotateTransform(tempDegress);

                        if (showLabel)
                        {
                            string text = "";
                            if (modelInfo != null)
                            {
                                text = $"{item.LabelName},{(item.Confidence * 100).ToString("f1")}%";
                            }
                            else
                            {
                                text = $"{item.LabelId},{(item.Confidence * 100).ToString("f1")}%";
                            }
                            if (showIndex)
                            {
                                // 序号与输出数组下标对齐（从 1 开始，和 X1..XN 的命名一致）
                                text = $"#{bi + 1} " + text;
                            }
                            float strX = -item.Width / 2;
                            float strY = -item.Height / 2;
                            // 测量文本的尺寸
                            SizeF textSize = g.MeasureString(text, font);
                            strY = strY - textSize.Height;
                            // 不填充任何背景色：文字标记背景保持透明，直接透视出底图
                            // （原半透明黑底 Color.FromArgb(200,0,0,0) 已移除）
                            g.DrawString(text, font, textBrush, strX, strY);
                        }

                        g.DrawRectangle(pen, -item.Width / 2, -item.Height / 2, item.Width, item.Height);
                        g.Restore(s);

                    }
                }
                img?.Dispose();
                return newImage;
            }

        }


        #endregion

        #region 分割绘制

        #region 绘制边界框和掩码
        private Bitmap DrawRectsAndMasks(Bitmap img, ModelInfo modelInfo, List<Boxes> boxes, Color color, bool showLabel = true)
        {
            Pen pen = new Pen(color, 2f);
            int resize = 640;
            if (modelInfo != null)
            {
                 resize = Convert.ToInt16(modelInfo.Imgsz.Replace("[", "").Replace("]", "").Split(',')[0]);
            }
            int fontSize = Math.Max(img.Width, img.Height) / resize * 15;
            fontSize = fontSize <= 15 ? 15 : fontSize;
            Font font = new Font("Arial", fontSize, FontStyle.Bold | FontStyle.Italic);
            Bitmap newImage = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
            SolidBrush solidBrush = new SolidBrush(Color.Blue);

            // 创建画布
            using (Graphics g = Graphics.FromImage(newImage))
            {
                g.Clear(Color.Transparent);
                g.DrawImage(img, 0, 0, img.Width, img.Height);  // 绘制原始图像
                foreach (var item in boxes)
                {
                    // 绘制分割掩码
                    if (item.Mask != null)
                    {
                        unsafe
                        {
                            BitmapData bitmapData = newImage.LockBits(
                                new Rectangle(0, 0, newImage.Width, newImage.Height),
                                ImageLockMode.ReadWrite,
                                PixelFormat.Format32bppArgb // 确保使用 32 位像素格式
                            );

                            int maskWidth = item.Mask.GetLength(1);
                            int maskHeight = item.Mask.GetLength(0);

                            byte* ptr = (byte*)bitmapData.Scan0; // 指向图像数据的指针
                            int stride = bitmapData.Stride;     // 每行的字节数（可能包含填充）

                            Parallel.For(0, maskHeight, y =>
                            {
                                for (int x = 0; x < maskWidth; x++)
                                {
                                    if (item.Mask[y, x] > 0.5) // 掩码值大于0表示前景区域
                                    {
                                        // 计算当前像素在图像数据中的位置
                                        byte* pixel = ptr + y * stride + x * 4;

                                        // 获取原始颜色
                                        byte originalB = pixel[0];
                                        byte originalG = pixel[1];
                                        byte originalR = pixel[2];
                                        byte originalA = pixel[3];

                                        // 半透明绿色遮罩
                                        byte maskA = 200;
                                        byte maskR = color.R;
                                        byte maskG = color.G;
                                        byte maskB = color.B;

                                        // 混合颜色
                                        pixel[0] = (byte)((maskB + originalB) / 2); // 蓝色通道
                                        pixel[1] = (byte)((maskG + originalG) / 2); // 绿色通道
                                        pixel[2] = (byte)((maskR + originalR) / 2); // 红色通道
                                        pixel[3] = (byte)((maskA + originalA) / 2); // Alpha 通道
                                    }
                                }
                            });

                            newImage.UnlockBits(bitmapData); // 解锁图像数据
                        }

                    }

                    // 绘制边界框
                    float tempDegress = (float)(item.Angle * 180 / Math.PI);
                    var s = g.Save();

                    // 将画布中心移动到矩形中心点
                    g.TranslateTransform(item.X, item.Y);

                    if (showLabel)
                    {
                        string text = "";
                        if (modelInfo != null)
                        {
                            text = $"{item.LabelName},{(item.Confidence * 100).ToString("f1")}%";
                        }
                        else
                        {
                            text = $"{item.LabelId},{(item.Confidence * 100).ToString("f1")}%";
                        }
                        float strX = -item.Width / 2;
                        float strY = -item.Height / 2;
                        // 测量文本的尺寸
                        SizeF textSize = g.MeasureString(text, font);
                        strY = strY - textSize.Height;
                        // 创建一个带有透明度的填充刷 (半透明黑色背景)
                        Color backgroundColor = Color.FromArgb(200, Color.LimeGreen); // Alpha 128 表示 50% 透明
                        using (Brush backgroundBrush = new SolidBrush(backgroundColor))
                        {
                            g.FillRectangle(backgroundBrush, strX, strY, textSize.Width, textSize.Height);
                        }
                        // 绘制文本
                        g.DrawString(text, font, solidBrush, strX, strY);
                    }

                    g.RotateTransform(tempDegress);
                    g.DrawRectangle(pen, -item.Width / 2, -item.Height / 2, item.Width, item.Height);
                    g.Restore(s);
                }
                img?.Dispose();
                return newImage;
            }

        }


        #endregion

        #endregion

        #region 显示分类结果
        private Bitmap DrawClassifyRes(Bitmap img, ModelInfo modelInfo, ClassifyRes classifyRes, Color color, bool showLabel = true)
        {
            Pen pen = new Pen(color, 2f);
            int resize = 640;
            if (modelInfo != null)
            {
                resize = Convert.ToInt16(modelInfo.Imgsz.Replace("[", "").Replace("]", "").Split(',')[0]);
            }
            int fontSize = Math.Max(img.Width, img.Height) / resize * 5;
            fontSize = fontSize <= 5 ? 5 : fontSize;
            Font font = new Font("Arial", fontSize);
            Bitmap newImage = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
            SolidBrush solidBrush = new SolidBrush(color);
            using (Graphics g = Graphics.FromImage(newImage))
            {
                g.Clear(Color.Transparent);
                g.DrawImage(img, 0, 0, img.Width, img.Height);

                // 将画布中心移动到矩形20,20
                g.TranslateTransform(20, 20);

                if (showLabel)
                {
                    if (classifyRes.AllClassifyResultIndex.Count() > 0)
                    {
                        string text = "";
                        if (modelInfo != null)
                        {
                            text = $"最大置信度:{classifyRes.MaxClassifyResultLabelName},{(classifyRes.MaxConfidence * 100).ToString("f1")}%\n";
                            for (int i = 0; i < classifyRes.AllClassifyResultIndex.Count(); i++)
                            {
                                text += $"{i + 1}: {classifyRes.AllClassifyResultLabelName[i]},{(classifyRes.AllConfidence[i] * 100).ToString("f1")}%\n";
                            }
                        }
                        else
                        {
                            text = $"最大置信度:{classifyRes.MaxClassifyResultIndex},{(classifyRes.MaxConfidence * 100).ToString("f1")}%\n";
                            for (int i = 0; i < classifyRes.AllClassifyResultIndex.Count(); i++)
                            {
                                text += $"{i + 1}: {classifyRes.AllClassifyResultIndex[i]},{(classifyRes.AllConfidence[i] * 100).ToString("f1")}%\n";
                            }
                        }
                        
                        float strX = 0;
                        float strY = 0;
                        // 测量文本的尺寸
                        SizeF textSize = g.MeasureString(text, font);
                        // 创建一个带有透明度的填充刷 (半透明黑色背景)
                        Color backgroundColor = Color.FromArgb(200, Color.LimeGreen); // Alpha 128 表示 50% 透明
                        using (Brush backgroundBrush = new SolidBrush(backgroundColor))
                        {
                            g.FillRectangle(backgroundBrush, strX, strY, textSize.Width, textSize.Height);
                        }
                        // 绘制文本
                        g.DrawString(text, font, solidBrush, strX, strY);
                    }
                }
                img?.Dispose();

                return newImage;
            }
        }
        #endregion 

        #endregion
    }

}
