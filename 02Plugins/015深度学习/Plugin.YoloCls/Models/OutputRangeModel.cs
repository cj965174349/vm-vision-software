using System;
using VM.Start.Common.Helper;

namespace Plugin.YoloCls.Models
{
    /// <summary>
    /// 输出分组坐标范围：检测框中心落在这个矩形里，整组就排到指定次序。
    /// 坐标为图像坐标，X = 列（水平），Y = 行（垂直），与模板匹配模块的同一套模型保持一致。
    /// X 起止相等或倒置表示不限 X，Y 同理；两个方向都不限表示本组未启用。
    /// </summary>
    [Serializable]
    public class OutputRangeModel : NotifyPropertyBase
    {
        /// <summary>组名，界面显示用（P1 / P2 / P3）</summary>
        public string Name { get; set; } = "P1";

        /// <summary>X 方向起点（较小的列坐标）</summary>
        public double XStart { get; set; }

        /// <summary>X 方向终点（较大的列坐标）</summary>
        public double XEnd { get; set; }

        /// <summary>Y 方向起点（较小的行坐标）</summary>
        public double YStart { get; set; }

        /// <summary>Y 方向终点（较大的行坐标）</summary>
        public double YEnd { get; set; }

        /// <summary>X 方向是否参与限定</summary>
        public bool HasX => XEnd > XStart;

        /// <summary>Y 方向是否参与限定</summary>
        public bool HasY => YEnd > YStart;

        /// <summary>本组是否已配置（任一方向有范围即视为启用）</summary>
        public bool IsEnabled => HasX || HasY;

        /// <summary>判定点是否落在本组范围内</summary>
        public bool Contains(double x, double y)
        {
            if (!IsEnabled) return false;
            if (HasX && (x < XStart || x > XEnd)) return false;
            if (HasY && (y < YStart || y > YEnd)) return false;
            return true;
        }

        /// <summary>
        /// 算出画在图像上的矩形（HALCON / 图像坐标系的行列，返回 row1/col1/row2/col2）。
        /// 没限定的方向铺满整幅图 —— 只填了 X 的组画成一条竖带，一眼能看出"没限 Y"。
        /// 越界部分裁到图像内，裁完没有面积就返回 false（不画）。
        /// </summary>
        /// <param name="imageWidth">图像宽度（列数）</param>
        /// <param name="imageHeight">图像高度（行数）</param>
        public bool TryGetDisplayRect(double imageWidth, double imageHeight,
            out double row1, out double col1, out double row2, out double col2)
        {
            row1 = col1 = row2 = col2 = 0;
            if (!IsEnabled) return false;

            double maxCol = imageWidth - 1;
            double maxRow = imageHeight - 1;
            if (maxCol <= 1 || maxRow <= 1) return false;

            // 坐标为图像坐标：X = 列、Y = 行
            col1 = HasX ? XStart : 0;
            col2 = HasX ? XEnd : maxCol;
            row1 = HasY ? YStart : 0;
            row2 = HasY ? YEnd : maxRow;

            col1 = Math.Max(0, Math.Min(col1, maxCol));
            col2 = Math.Max(0, Math.Min(col2, maxCol));
            row1 = Math.Max(0, Math.Min(row1, maxRow));
            row2 = Math.Max(0, Math.Min(row2, maxRow));

            return col2 - col1 >= 1 && row2 - row1 >= 1;
        }
    }
}
