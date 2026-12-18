using System;
using Newtonsoft.Json;
using ScintillaNET;
using VM.Start.Common.Helper;
using VM.Start.Script;

namespace Plugin.VarSet.Models
{
    [Serializable]
    public class VarSetModel : NotifyPropertyBase
    {
        private int _Index;

        private object _Value;

        private string _Link;

        private string _Expression = "NULL";

        [NonSerialized]
        private ExpressionScriptSupport _m_TempScriptSupport;

        private string _Note;

        public int Index
        {
            get => _Index;
            set
            {
                _Index = value;
                RaisePropertyChanged("Index");
            }
        }

        public string DataType { get; set; }

        public string Name { get; set; }

        public object Value
        {
            get => _Value;
            set
            {
                _Value = value;
                RaisePropertyChanged();
                RaisePropertyChanged("Text");
            }
        }

        public string Text => JsonConvert.SerializeObject(Value);
        

        public string Link
        {
            get => _Link;
            set
            {
                _Link = value;
                RaisePropertyChanged("Link");
            }
        }

        public string Expression
        {
            get => _Expression;
            set
            {
                _Expression = value;
                RaisePropertyChanged("Expression");
            }
        }

        public ExpressionScriptSupport m_TempScriptSupport
        {
            get { return _m_TempScriptSupport ?? (_m_TempScriptSupport = new ExpressionScriptSupport()); }
            set => _m_TempScriptSupport = value;
        }

        [field: NonSerialized]
        public bool IsCompileSuccess { get; set; }

        public string Note
        {
            get => _Note;
            set
            {
                _Note = value;
                RaisePropertyChanged("Note");
            }
        }
    }
}
