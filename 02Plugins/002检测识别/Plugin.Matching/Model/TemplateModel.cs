using System;
using VM.Start.Common.Helper;

namespace Plugin.Matching.Model
{
    [Serializable]
    public class MathTemplateModel : NotifyPropertyBase
    {
        private int _ID;
        /// <summary>
        /// ID
        /// </summary>
        public int ID
        {
            get => _ID;
            set => Set(ref _ID, value);
        }

        private int _tplId;
        /// <summary>
        /// 该结果由第几个模板匹配到（1 起）。0 表示空输出位。
        /// </summary>
        public int TplId
        {
            get => _tplId;
            set => Set(ref _tplId, value);
        }
        private double _Score;
        /// <summary>
        /// 匹配分数
        /// </summary>
        public double Score
        {
            get => _Score;
            set => Set(ref _Score, value);
        }
        private double _X;
        /// <summary>
        /// X坐标
        /// </summary>
        public double X
        {
            get => _X;
            set => Set(ref _X, value);
        }
        private double _Y;
        /// <summary>
        /// Y坐标
        /// </summary>
        public double Y
        {
            get => _Y;
            set => Set(ref _Y, value);
        }
        private double _Deg;
        /// <summary>
        /// 角度
        /// </summary>
        public double Deg
        {
            get => _Deg;
            set => Set(ref _Deg, value);
        }

        private string _SlotName;
        /// <summary>
        /// 该行对应的指定输出位名称（P1 / P2 / P3）。
        /// 为空表示这一行不是 P 点占用的位置，只是排在后面的其余匹配点。
        /// </summary>
        public string SlotName
        {
            get => _SlotName;
            set
            {
                if (_SlotName == value) return;
                Set(ref _SlotName, value);
                RaisePropertyChanged(nameof(IndexText));
                RaisePropertyChanged(nameof(HasSlot));
            }
        }

        /// <summary>该行是否属于 P1/P2/P3 指定输出位（界面用来加粗、分色）</summary>
        public bool HasSlot => !string.IsNullOrEmpty(_SlotName);

        private bool _IsEmptySlot;
        /// <summary>
        /// 该输出位本次没有匹配到结果，这一行的数值全是 0（对应输出数组里的 0）。
        /// </summary>
        public bool IsEmptySlot
        {
            get => _IsEmptySlot;
            set => Set(ref _IsEmptySlot, value);
        }

        /// <summary>
        /// 表格「索引」列显示内容：P1/P2/P3 位直接显示位名，其余显示序号。
        /// 这样表格行号与输出数组下标一一对应，现场核对时不用再心算。
        /// </summary>
        public string IndexText => string.IsNullOrEmpty(_SlotName) ? _ID.ToString() : _SlotName;

    }
}
