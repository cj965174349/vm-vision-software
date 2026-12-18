using System;
using System.Collections.Generic;
using System.Drawing;

namespace YoloOnnx
{
    /// <summary>
    /// YOLO 多标签分色调色板。
    ///
    /// 目标：不同类别（LabelId）的检测框与文字用不同颜色显示，且模块窗口结果图（GDI+）
    /// 与主界面 Halcon 显示用同一套颜色，肉眼对照一致。
    ///
    /// 两种配色模式：
    ///   1) 自动分色：按 LabelId 对色板长度取模分配，开箱即用、类别多也不会重色相邻；
    ///   2) 逐类别覆盖：外部传入 LabelId -&gt; 色名 的映射，指定了就用指定色，其余仍自动分配。
    ///
    /// 色名选用 Halcon 与 GDI 都能识别的通用色（red/green/cyan/...），
    /// 保证同一色名在两处渲染时颜色一致。
    /// </summary>
    public static class LabelColorPalette
    {
        /// <summary>自动分配用的高区分度色板（Halcon 标准色名）。</summary>
        private static readonly string[] Palette =
        {
            "red",      // 红
            "cyan",     // 青
            "yellow",   // 黄
            "magenta",  // 品红
            "green",    // 绿
            "orange",   // 橙
            "blue",     // 蓝
            "coral",    // 珊瑚
            "violet",   // 紫
            "brown",    // 棕
        };

        /// <summary>色板里的全部色名（供界面下拉选择用）。</summary>
        public static IReadOnlyList<string> Colors => Palette;

        /// <summary>色板容量（自动分色按此取模）。</summary>
        public static int Count => Palette.Length;

        /// <summary>按序号取色名（自动分色）。负数与超大值都能安全取到有效颜色。</summary>
        public static string GetName(int index)
        {
            if (Palette.Length == 0) return "green";
            int i = index % Palette.Length;
            if (i < 0) i += Palette.Length;
            return Palette[i];
        }

        /// <summary>色名转 GDI 颜色（透明文字背景方案下用于结果图画框/文字）。</summary>
        public static Color ToGdi(string colorName)
        {
            switch ((colorName ?? "").Trim().ToLowerInvariant())
            {
                case "red": return Color.Red;
                case "cyan": return Color.Cyan;
                case "yellow": return Color.Yellow;
                case "magenta": return Color.Magenta;
                case "green": return Color.Lime;   // Halcon green 接近亮绿，用 Lime 更接近
                case "orange": return Color.Orange;
                case "blue": return Color.Blue;
                case "coral": return Color.Coral;
                case "violet": return Color.Violet;
                case "brown": return Color.Brown;
                case "white": return Color.White;
                case "black": return Color.Black;
                default: return Color.LimeGreen;
            }
        }

        /// <summary>
        /// 按类别取色：优先用覆盖映射里指定的色名，否则按 LabelId 自动分配。
        /// </summary>
        /// <param name="labelId">类别索引</param>
        /// <param name="overrides">LabelId -&gt; 色名 的覆盖映射，可为 null</param>
        /// <returns>Halcon 标准色名</returns>
        public static string GetColorName(int labelId, IDictionary<int, string> overrides)
        {
            string name;
            if (overrides != null && overrides.TryGetValue(labelId, out name) && IsKnown(name))
                return name;
            return GetName(labelId);
        }

        /// <summary>色名是否在可选色板/基础色里。非法色名一律不采用，回退自动色。</summary>
        public static bool IsKnown(string colorName)
        {
            if (string.IsNullOrWhiteSpace(colorName)) return false;
            string n = colorName.Trim().ToLowerInvariant();
            for (int i = 0; i < Palette.Length; i++)
                if (Palette[i] == n) return true;
            return n == "white" || n == "black";
        }
    }
}
