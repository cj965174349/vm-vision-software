using System;
using cszmcaux;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Core;

namespace Plugin.ZMotion
{
    [Serializable]
    public class ZMotionIOOut : IOOut
    {
        public ZMotionIOOut(IntPtr handle)
        {
            ZMotion_Handle = handle;
        }
        public override bool SetValue(bool setValue)
        {
            int err = 0;
            uint value = setValue ? 1: (uint)0;
            err += zmcaux.ZAux_Direct_SetOp(ZMotion_Handle, OutputID, value);
            if (err == 0) return true;
            Logger.AddLog($"[报错]设置输出{OutputID}出错，出错码({err})", eMsgType.Error);
            return false;
        }
    }
}