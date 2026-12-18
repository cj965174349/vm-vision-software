using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace YoloOnnx
{
    public class Boxes
    {
        /// <summary>
        /// 置信度
        /// </summary>
        public float Confidence { get; set; }

        /// <summary>
        /// 原图边界框X坐标
        /// </summary>
        public float X { get; set; }

        /// <summary>
        /// 原图边界框Y坐标
        /// </summary>
        public float Y { get; set; }

        /// <summary>
        /// 原图边界框宽
        /// </summary>
        public float Width { get; set; }

        /// <summary>
        /// 原图边界框高
        /// </summary>
        public float Height { get; set; }

        /// <summary>
        /// 原图边界框角度(弧度)
        /// </summary>
        public float Angle { get; set; }

        /// <summary>
        /// 分类索引ID
        /// </summary>
        public int LabelId { get; set; }

        public int BoxIndex { get; set; }

        /// <summary>
        /// 所属分类名称
        /// </summary>
        public string LabelName { get; set; }

        /// <summary>
        /// 分割掩码
        /// </summary>
        public float[,] Mask { get; set; }

        /// <summary>
        /// 四个角点，格式 [x1,y1, x2,y2, x3,y3, x4,y4]（原图像素坐标）。
        ///
        /// 只对 OBB（旋转框）有意义；detect/segment 为 null。
        /// 有它就能直接画旋转矩形，不必在调用方重复实现角度换算——
        /// 角度定义（弧度、以 x 轴为基准、顺时针/逆时针）太容易搞反。
        /// </summary>
        public float[] Corners { get; set; }

        /// <summary>逆时针旋转角（度），由 Angle 换算，便于界面直接显示。</summary>
        public float AngleDegrees
        {
            get { return (float)(Angle * 180.0 / Math.PI); }
        }
    }
}
