using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HalconDotNet;
using Color = System.Drawing.Color;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using Point = System.Drawing.Point;

namespace VM.Start.Common.Helper
{
    public class ImageTool
    {
        public static Bitmap BitmapImageToBitmap(BitmapImage bitmapImage)
        {
            // BitmapImage bitmapImage = new BitmapImage(new Uri("../Images/test.png", UriKind.Relative));

            using (MemoryStream outStream = new MemoryStream())
            {
                BitmapEncoder enc = new BmpBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bitmapImage));
                enc.Save(outStream);
                Bitmap bitmap = new Bitmap(outStream);

                return new Bitmap(bitmap);
            }
        }


        // ImageSource --> Bitmap
        public static Bitmap ImageSourceToBitmap(ImageSource imageSource)
        {
            try
            {
                if (imageSource != null)
                {
                    BitmapSource m = (BitmapSource)imageSource;

                    Bitmap bmp = new Bitmap(m.PixelWidth, m.PixelHeight,
                        PixelFormat.Format32bppPArgb); // 坑点：选Format32bppRgb将不带透明度

                    BitmapData data = bmp.LockBits(
                        new Rectangle(Point.Empty, bmp.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);

                    m.CopyPixels(Int32Rect.Empty, data.Scan0, data.Height * data.Stride, data.Stride);
                    bmp.UnlockBits(data);

                    return bmp;
                }

                return new Bitmap(1, 1);
            }
            catch (Exception ex)
            {
                //  Log.Error("ImageSourceToBitmap 转换失败"  + ex.ToString());
                return new Bitmap(1, 1);
            }
        }

        private static void HObject2Bpp24(HObject ho_image, out Bitmap res24)
        {
            //HOperatorSet.WriteImage(ho_image, "bmp", 0, @"E:\Dick\CASE\Type C R1.3&0.9\data\20200520\NG原图\CCD1\ex\xiaok1.bmp");
            HTuple width0, height0, type, width, height;
            //获取图像尺寸
            HOperatorSet.GetImageSize(ho_image, out width0, out height0);
            HObject InterImage = null;
            try
            {
                HOperatorSet.InterleaveChannels(ho_image, out InterImage, "argb", "match",
                    255); //"rgb", 4 * width0, 0     "argb", "match", 255

                //获取交错格式图像指针
                HOperatorSet.GetImagePointer1(InterImage, out HTuple Pointer, out type, out width, out height);
                IntPtr ptr = Pointer;
                //构建新Bitmap图像
                Bitmap res32 =
                    new Bitmap(width / 4, height, width, PixelFormat.Format32bppArgb,
                        ptr); // Format32bppArgb     Format24bppRgb


                //32位Bitmap转24位
                res24 = new Bitmap(res32.Width, res32.Height, PixelFormat.Format24bppRgb);
                using (Graphics graphics = Graphics.FromImage(res24))
                {
                    graphics.DrawImage(res32, new Rectangle(0, 0, res32.Width, res32.Height));
                }

                res32.Dispose();
            }
            finally
            {
                InterImage?.Dispose();
            }
        }

        private static void HObject2Bpp8_(HObject image, out Bitmap res)
        {
            HTuple hpoint, type, width, height;

            const int Alpha = 255;

            HOperatorSet.GetImagePointer1(image, out hpoint, out type, out width, out height);

            res = new Bitmap(width, height, PixelFormat.Format8bppIndexed);
            ColorPalette pal = res.Palette;
            for (int i = 0; i <= 255; i++)
            {
                pal.Entries[i] = Color.FromArgb(Alpha, i, i, i);
            }

            res.Palette = pal;
            Rectangle rect = new Rectangle(0, 0, width, height);
            BitmapData bitmapData = res.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
            int PixelSize = Bitmap.GetPixelFormatSize(bitmapData.PixelFormat) / 8;

            IntPtr ptr1 = bitmapData.Scan0;
            IntPtr ptr2 = hpoint;
            int bytes = width * height;
            byte[] rgbvalues = new byte[bytes];
            System.Runtime.InteropServices.Marshal.Copy(ptr2, rgbvalues, 0, bytes);
            System.Runtime.InteropServices.Marshal.Copy(rgbvalues, 0, ptr1, bytes);
            res.UnlockBits(bitmapData);
        }

        public static void HImageToBitmap(HObject ho_image, out Bitmap result)
        {
            HTuple channels;
            HOperatorSet.CountChannels(ho_image, out channels);

            if (channels == 3) // RGB
            {
                HObject2Bpp24(ho_image, out result);
            }
            else if (channels == 1) // Grayscale
            {
                HObject2Bpp8_(ho_image, out result);
            }
            else
            {
                throw new Exception("Unsupported number of channels: " + channels);
            }
        }

        private static void Bitmap2HObjectBpp24(Bitmap bmp, out HObject image)
        {
            try
            {
                Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);

                BitmapData srcBmpData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                HOperatorSet.GenImageInterleaved(out image, srcBmpData.Scan0, "bgr", bmp.Width, bmp.Height, 0, "byte",
                    0, 0, 0, 0, -1, 0);
                bmp.UnlockBits(srcBmpData);
            }
            catch (Exception ex)
            {
                image = null;
            }
        }


        private static void Bitmap2HObjectBpp8(Bitmap bmp, out HObject image)
        {
            try
            {
                Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);

                BitmapData srcBmpData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format8bppIndexed);

                HOperatorSet.GenImage1(out image, "byte", bmp.Width, bmp.Height, srcBmpData.Scan0);
                bmp.UnlockBits(srcBmpData);
            }
            catch (Exception ex)
            {
                image = null;
            }
        }
        
        private static void Bitmap2HObjectBpp32(Bitmap bmp, out HObject image)
        {
            try
            {
                Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);

                //PixelFormat.Format24bppRgb
                BitmapData srcBmpData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                HOperatorSet.GenImageInterleaved(out image, srcBmpData.Scan0, "bgrx", bmp.Width, bmp.Height, 0, "byte", 0, 0, 0, 0, -1, 0);
                bmp.UnlockBits(srcBmpData);

            }
            catch (Exception ex)
            {
                image = null;
            }
        }


        public static void BitmapToHObject(Bitmap bmp, out HObject image)
        {
            image = null;
            if (bmp.PixelFormat == PixelFormat.Format24bppRgb)
            {
                Bitmap2HObjectBpp24(bmp, out image); // 处理24bpp
            }
            else if (bmp.PixelFormat == PixelFormat.Format8bppIndexed)
            {
                Bitmap2HObjectBpp8(bmp, out image); // 处理8bpp
            }
            else if (bmp.PixelFormat == PixelFormat.Format32bppArgb)
            {
                Bitmap2HObjectBpp32(bmp, out image); // 处理32bpp
            }
            else
            {
                throw new NotSupportedException($"Unsupported Bitmap format: {bmp.PixelFormat}");
            }
        }
    }
}