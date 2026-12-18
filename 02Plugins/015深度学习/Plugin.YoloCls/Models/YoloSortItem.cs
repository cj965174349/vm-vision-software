using System;
using VM.Start.Common.Helper;

namespace Plugin.YoloCls.Models
{
    /// <summary>
    /// 一条输出优先级：按哪个属性、升序还是降序、多大容差算同一档。
    /// 与模板匹配模块的 <c>SortModel</c> 同构（从界面到算法都保持一致），
    /// 只是属性集合换成了检测框的（X/Y/CX/CY/Left/Top/Width/Height/Confidence/Angle/LabelId）。
    ///
    /// **序列化注意**：本类随方案文件走 BinaryFormatter，按**字段名**匹配。
    /// 下面三个字段名（property / sortMode / tolerance）一旦发布就不能再改，
    /// 否则现场已保存的配方读回来会全部变成默认值。
    /// </summary>
    [Serializable]
    public class YoloSortItem : NotifyPropertyBase
    {
        private string property = YoloSortProps.CenterY;

        /// <summary>排序属性名，取值见 <see cref="YoloSortProps"/>。</summary>
        public string Property
        {
            get { return property; }
            set
            {
                string next = string.IsNullOrEmpty(value) ? YoloSortProps.CenterY : value;
                if (property == next) return;
                property = next;
                RaisePropertyChanged();
                // 换属性等于换了整套排序规则，容差的"自动"值也要跟着重算（X 看宽、Y 看高）
                RaisePropertyChanged(nameof(DisplayText));
            }
        }

        private string sortMode = YoloSortProps.Asc;

        /// <summary>"ASC" 升序 / "DESC" 降序。与模板匹配一致，用字符串存，方便现场手改 json。</summary>
        public string SortMode
        {
            get { return sortMode; }
            set
            {
                string next = string.Equals(value, YoloSortProps.Desc, StringComparison.OrdinalIgnoreCase)
                    ? YoloSortProps.Desc
                    : YoloSortProps.Asc;
                if (sortMode == next) return;
                sortMode = next;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(DisplayText));
            }
        }

        private double tolerance;

        /// <summary>
        /// 本级的容差（像素）：相邻两个值之差不超过它就算"同一档"，交给下一级优先级再细分。
        ///
        /// **语义与模板匹配的 <c>SortModel.Tolerance</c> 完全一致：填 0（或留空）按 1px 处理，
        /// 也就是"精确比较"**——两个值差 1px 以上就分档。这里不再按框尺寸自动推算：
        /// 同一份排序规则在两个模块里填同样的数字应该得到同样的效果，否则现场要记两套口径。
        ///
        /// 老配方（只有下拉框 + 行列容差、且容差填 0 表示"自动"）靠 <see cref="AutoTolerance"/>
        /// 标记保住原来的行为，见 <c>YoloPrioritySorter.FromLegacyMode</c>。
        /// </summary>
        public double Tolerance
        {
            get { return tolerance; }
            set
            {
                double next = value < 0 ? 0 : value;
                if (Math.Abs(tolerance - next) < 1e-9) return;
                tolerance = next;
                // 任何实际的数值改动都退出老配方的"自动"，改成 0 也退出（0 = 精确比较）。
                // 注意靠「值变了」判断而不是「值 > 0」：界面绑定在加载时会回写同一个 0，
                // 那种写回不能把老配方的自动语义抹掉。
                autoTolerance = false;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(AutoTolerance));
                RaisePropertyChanged(nameof(ToleranceText));
                RaisePropertyChanged(nameof(DisplayText));
            }
        }

        private bool autoTolerance;

        /// <summary>
        /// 这一级用"按框尺寸自动推算"的容差。**只有老配方迁移出来时才会是 true**：
        /// 升级前容差填 0 的含义就是"自动"，直接改成 1px 会让现场老配方的顺序全变。
        /// 界面上新建/手改过的优先级一律是 false，走"0 = 精确比较"。
        /// 新增字段（bool）对老方案文件是安全的：读不到就是 false，不会 Cannot find type。
        /// </summary>
        public bool AutoTolerance
        {
            get { return autoTolerance; }
            set
            {
                if (autoTolerance == value) return;
                autoTolerance = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(ToleranceText));
                RaisePropertyChanged(nameof(DisplayText));
            }
        }

        private string indexText = string.Empty;

        /// <summary>"优先级 1" 之类的序号文字。纯界面用，由 ViewModel 在集合变化时刷新。</summary>
        public string IndexText
        {
            get { return indexText; }
            set
            {
                if (indexText == value) return;
                indexText = value;
                RaisePropertyChanged();
            }
        }

        /// <summary>界面上容差框的提示文字（只读）。</summary>
        public string ToleranceText
        {
            get
            {
                if (autoTolerance && tolerance <= 0) return "自动";
                return tolerance > 0 ? tolerance.ToString("0.##") : "精确";
            }
        }

        /// <summary>一行摘要，例如「Y 升序 自动」。</summary>
        public string DisplayText
        {
            get
            {
                string dir = string.Equals(sortMode, YoloSortProps.Desc, StringComparison.OrdinalIgnoreCase)
                    ? "降序" : "升序";
                return $"{YoloSortProps.ToDisplayName(property)} {dir} {ToleranceText}";
            }
        }

        public override string ToString()
        {
            return DisplayText;
        }
    }

    /// <summary>
    /// 可排序属性的名字与显示名。
    ///
    /// 属性名同时是存进方案文件的字符串，**不要改名**；显示名只用于界面。
    /// 顺序即界面下拉框顺序，把最常用的 X/Y 放在最前面。
    /// </summary>
    public static class YoloSortProps
    {
        public const string Asc = "ASC";
        public const string Desc = "DESC";

        /// <summary>框中心 X（OBB 取四角均值）。</summary>
        public const string CenterX = "CX";

        /// <summary>框中心 Y。</summary>
        public const string CenterY = "CY";

        /// <summary>外接框左边界。</summary>
        public const string Left = "Left";

        /// <summary>外接框上边界。</summary>
        public const string Top = "Top";

        public const string Width = "Width";
        public const string Height = "Height";
        public const string Confidence = "Confidence";

        /// <summary>旋转角（度）。detect 模型恒 0，OBB 才有意义。</summary>
        public const string Angle = "Angle";

        public const string LabelId = "LabelId";

        /// <summary>界面下拉框选项（属性名）。</summary>
        public static readonly string[] All =
        {
            CenterX, CenterY, Left, Top, Width, Height, Confidence, Angle, LabelId
        };

        /// <summary>排序方向选项，与模板匹配的写法一致（ASC/DESC）。</summary>
        public static readonly string[] AllModes = { Asc, Desc };

        /// <summary>
        /// 是不是位置类属性（像素距离）。只有这类属性谈得上"按行/列分组容差"，
        /// 置信度/角度/类别不是像素量，给它们算一个几百的容差会把所有框并成一档。
        /// </summary>
        public static bool IsPosition(string property)
        {
            return property == CenterX || property == CenterY
                || property == Left || property == Top;
        }

        public static string ToDisplayName(string property)
        {
            // X/Y 是现场最常用的两项，直接在名字里带上口径（YOLO 的 X/Y 是**中心点**，
            // 与老模式「X升序」按左边界不同），避免选错后顺序对不上还找不到原因。
            switch (property)
            {
                case CenterX: return "X（中心）";
                case CenterY: return "Y（中心）";
                case Left: return "左边界";
                case Top: return "上边界";
                case Width: return "宽度";
                case Height: return "高度";
                case Confidence: return "置信度";
                case Angle: return "角度";
                case LabelId: return "类别";
                default: return property ?? "";
            }
        }
    }
}
