using VM.Start.Common.Helper;

namespace Plugin.Matching.Model
{
    /// <summary>
    /// 模板列表的界面项（只在运行时使用，不进配方）。
    /// 参数本体存在 TplParamSet 里，这里只做展示与勾选/选中的转发壳。
    /// </summary>
    [System.Serializable]
    public class TplItemModel : NotifyPropertyBase
    {
        private int _Id;
        public int Id
        {
            get => _Id;
            set => Set(ref _Id, value);
        }

        private string _Name = string.Empty;
        public string Name
        {
            get => _Name;
            set => Set(ref _Name, value);
        }

        private bool _Enabled;
        public bool Enabled
        {
            get => _Enabled;
            set => Set(ref _Enabled, value);
        }

        /// <summary>
        /// 强制通知界面重读 Enabled。勾选被拒绝（未学习就启用）时调用，
        /// 否则 CheckBox 的视觉状态会停在"已勾选"，与真实值不一致。
        /// </summary>
        public void RefreshEnabled() => RaisePropertyChanged(nameof(Enabled));

        private bool _Learned;
        public bool Learned
        {
            get => _Learned;
            set => Set(ref _Learned, value);
        }

        private bool _IsCurrent;
        public bool IsCurrent
        {
            get => _IsCurrent;
            set => Set(ref _IsCurrent, value);
        }

        private string _TypeText = string.Empty;
        public string TypeText
        {
            get => _TypeText;
            set => Set(ref _TypeText, value);
        }

        private double _MinScore;
        public double MinScore
        {
            get => _MinScore;
            set => Set(ref _MinScore, value);
        }
    }
}
