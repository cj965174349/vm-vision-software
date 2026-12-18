using System;

namespace DMSkin.Socket
{
    [Serializable]
    public class MsgTypeCell
    {
        public MsgTypeCell(MsgType msgType, byte[] buffer)
        {
            this._ImageSuffix = "";
            this.Msgtype = msgType;
            this.BufferBytes = buffer;
        }

        public MsgType Msgtype
        {
            get => this._Msgtype;
            set => this._Msgtype = value;
        }
        public string ImageSuffix
        {
            get => this._ImageSuffix;
            set => this._ImageSuffix = value;
        }
        public byte[] BufferBytes
        {
            get => this._BufferBytes;
            set => this._BufferBytes = value;
        }

        private MsgType _Msgtype;
        private string _ImageSuffix;
        private byte[] _BufferBytes;
    }
}
