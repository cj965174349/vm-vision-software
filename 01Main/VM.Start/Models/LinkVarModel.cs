using System;
using VM.Start.Common.Helper;

namespace VM.Start.Models
{
    [Serializable]
    public class LinkVarModel : NotifyPropertyBase
    {
        public Action TextChanged;
        private string _Text = "";
        /// <summary>
        /// 显示文本
        /// </summary>
        public string Text
        {
            get => _Text;
            set
            {
                _Text = value;
                RaisePropertyChanged();
                if (_Text.StartsWith("&"))
                {
                    IsReadOnly = true;
                }
                else
                {
                    Value = _Text;
                    IsReadOnly = false;
                }
                TextChanged?.Invoke();
            }
        }
        private bool _IsReadOnly = false;
        /// <summary>
        /// 只读
        /// </summary>
        public bool IsReadOnly
        {
            get => _IsReadOnly;
            set
            {
                _IsReadOnly = value;
                RaisePropertyChanged();
            }
        }
        private object _Value;
        /// <summary>
        /// 值
        /// </summary>
        public object Value
        {
            get => _Value;
            set 
            {
                if (value==null || value.ToString().StartsWith("&")) return;
                _Value = value;
                RaisePropertyChanged();
            }
        }
    }

    //添加泛型LinkVarModel
    [Serializable]

    public class LinkVarModel<T> : LinkVarModel
    {
        public new T Value
        {
            get => (T)base.Value;
            set => base.Value = value;
        }
    } 

}
