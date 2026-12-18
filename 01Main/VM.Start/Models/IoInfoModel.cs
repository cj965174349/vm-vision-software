namespace VM.Start.Models
{
    public class IoInfoModel
    {
        #region Prop
        private string[] _InputsInfo = new string[16];

        public string[] InputsInfo
        {
            get => _InputsInfo;
            set => _InputsInfo = value;
        }
        private string[] _OutputsInfo = new string[16];

        public string[] OutputsInfo
        {
            get => _OutputsInfo;
            set => _OutputsInfo = value;
        }

        #endregion

    }
}
