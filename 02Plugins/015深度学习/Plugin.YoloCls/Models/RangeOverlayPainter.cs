using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using YoloOnnx;

namespace Plugin.YoloCls.Models
{
    /// <summary>
    /// 在结果图上叠加「P1/P2/P3 坐标范围」：范围框、位名、命中圆圈、输出序号。
    ///
    /// 为什么单独成类：本模块的结果图是 GDI 位图（WPF Image 显示），叠加层是纯像素运算，
    /// 抽出来就能脱离界面渲染成 PNG 直接核对坐标，行列写反这类问题一眼能看出来
    /// （这个工程的历史上 HALCON 的 HText 就把行列参数反着传过）。
    /// </summary>
    public static class RangeOverlayPainter
    {
        /// <summary>P1/P2/P3 的固定配色（按位序取用）：没执行过也要能一眼分清哪块是哪一组</summary>
        public static readonly string[] SlotColors = { "yellow", "cyan", "magenta", "orange", "green", "blue" };

        /// <summary>
        /// 画叠加层。canvas 必须是可绘制的格式（32bpp/24bpp）—— 灰度图像是
        /// Format8bppIndexed，Graphics.FromImage 会直接抛异常，调用方先转格式。
        /// </summary>
        /// <param name="ranges">P1/P2/P3 范围（未配置的组自动跳过，与输出位序一致）</param>
        /// <param name="orderedBoxes">排好序的检测框（组头在前）</param>
        /// <param name="slotMap">每个输出位命中的框下标，-1 = 空位</param>
        /// <param name="slotHit">每个输出位是否命中（执行过才有值，null = 还没执行）</param>
        public static void Paint(Bitmap canvas,
            IList<OutputRangeModel> ranges,
            IList<Boxes> orderedBoxes,
            IList<int> slotMap,
            IList<bool> slotHit)
        {
            if (canvas == null || ranges == null) return;

            int w = canvas.Width, h = canvas.Height;
            if (w < 4 || h < 4) return;

            double shortSide = Math.Min(w, h);
            int fontPx = (int)Math.Round(Math.Max(20, Math.Min(shortSide * 0.024, 64)));
            // 线宽跟着图像尺寸走：固定 3px 在 5472 宽的图上缩到窗口只剩不到半个像素，
            // 现场根本看不见框。0.4% 短边 ≈ 大图 14px、小图 2px。
            float penW = Math.Max(2f, (float)(shortSide * 0.004));

            using (var g = Graphics.FromImage(canvas))
            using (var font = new Font("Arial", fontPx, FontStyle.Bold))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;

                int slot = 0;
                foreach (var range in ranges)
                {
                    if (range == null || !range.IsEnabled) continue;

                    // X = 列、Y = 行；没限定的方向铺满整幅图，越界部分裁掉
                    double row1, col1, row2, col2;
                    if (!range.TryGetDisplayRect(w, h, out row1, out col1, out row2, out col2))
                    {
                        slot++;
                        continue;
                    }

                    // 没执行过时 slotHit 为空，按"已填范围"画常规色；执行过且该位无目标才标红
                    bool hasRun = slotHit != null && slot < slotHit.Count;
                    bool miss = hasRun && !slotHit[slot];
                    Color color = ToGdiColor(miss ? "red" : SlotColors[slot % SlotColors.Length]);

                    using (var pen = new Pen(color, penW))
                    {
                        // 1) 范围框
                        g.DrawRectangle(pen, (float)col1, (float)row1,
                            (float)(col2 - col1), (float)(row2 - row1));

                        // 2) 命中目标套同色圆圈：这一位到底取了哪个框，直接看出来
                        if (!miss && slotMap != null && orderedBoxes != null && slot < slotMap.Count)
                        {
                            int itemIndex = slotMap[slot];
                            if (itemIndex >= 0 && itemIndex < orderedBoxes.Count)
                            {
                                var hit = orderedBoxes[itemIndex];
                                if (hit != null)
                                {
                                    double radius = Math.Max(14, Math.Min(shortSide * 0.016, 70));
                                    g.DrawEllipse(pen,
                                        (float)(BoxSorter.CenterX(hit) - radius),
                                        (float)(BoxSorter.CenterY(hit) - radius),
                                        (float)(radius * 2), (float)(radius * 2));
                                }
                            }
                        }
                    }

                    // 3) 位名写在框外上方，避免盖住框里的目标；顶到图像上沿时退回框内左上角
                    string label = miss ? "[" + range.Name + " 空→0]" : "[" + range.Name + "]";
                    float lx = (float)col1;
                    float ly = (float)(row1 - fontPx * 1.25);
                    if (ly < fontPx * 0.15) ly = (float)(row1 + fontPx * 0.15);
                    DrawText(g, label, lx, ly, font, color);

                    slot++;
                }
            }
        }

        /// <summary>
        /// 在框上方写 #序号（与输出数组下标一致）。字号要跟检测框标签一致，
        /// 所以由调用方给字体高度：boxLabelFontPx = 库里画标签用的像素高度。
        /// </summary>
        public static void PaintOutputIndexes(Bitmap canvas, IList<Boxes> orderedBoxes,
            int[] boxOutputIndex, int boxLabelFontPx)
        {
            if (canvas == null || orderedBoxes == null || boxOutputIndex == null) return;
            if (boxLabelFontPx <= 0) return;

            using (var g = Graphics.FromImage(canvas))
            using (var font = new Font("Arial", boxLabelFontPx, FontStyle.Bold))
            {
                float lineH = font.GetHeight(g);
                for (int i = 0; i < orderedBoxes.Count && i < boxOutputIndex.Length; i++)
                {
                    var b = orderedBoxes[i];
                    if (b == null) continue;

                    float x = (float)BoxSorter.Left(b);
                    // 库里的标签占框上方一行，序号再往上抬一行，互不遮挡
                    float y = (float)BoxSorter.Top(b) - lineH * 2f - 2f;
                    if (y < 0) y = 0;
                    DrawText(g, "#" + (boxOutputIndex[i] + 1), x, y, font, Color.White);
                }
            }
        }

        /// <summary>带半透明黑底的字，保证在亮背景图像上也看得清。</summary>
        private static void DrawText(Graphics g, string text, float x, float y, Font font, Color color)
        {
            var size = g.MeasureString(text, font);
            using (var back = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
            using (var fore = new SolidBrush(color))
            {
                g.FillRectangle(back, x, y, size.Width, size.Height);
                g.DrawString(text, font, fore, x, y);
            }
        }

        /// <summary>Halcon 色名 → GDI 颜色，与 Halcon 窗口里的显示尽量接近。</summary>
        public static Color ToGdiColor(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "yellow": return Color.Yellow;
                case "cyan": return Color.Cyan;
                case "magenta": return Color.Magenta;
                case "orange": return Color.Orange;
                case "green": return Color.Lime;
                case "blue": return Color.DodgerBlue;
                case "red": return Color.Red;
                case "white": return Color.White;
                default:
                    try { return ColorTranslator.FromHtml(name); }
                    catch { return Color.Lime; }
            }
        }
    }
}
