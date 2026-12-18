using System;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Core;

namespace Plugin.TOPGPIO1832
{
    [Serializable]
    public class Gpio1808IoOut : IOOut
    {
        public Gpio1808IoOut()
        {
        }
        public override bool SetValue(bool setValue)
        {
            int err = 0;
            uint value = setValue ? 1: (uint)0;
            err += CTOPGPIO.TOPGPIO1808.TOPGPIO1808_WritePin((uint)OutputID, value);
            if (err == 0) return true;
            Logger.AddLog($"[报错]设置输出{OutputID}出错，出错码({err})", eMsgType.Error);
            return false;
        }
    }
}