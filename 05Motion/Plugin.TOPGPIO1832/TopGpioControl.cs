using System;
using System.ComponentModel;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using EventMgrLib;
using VM.Start.Common.Enums;
using VM.Start.Common.Helper;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Events;

namespace Plugin.TOPGPIO1832
{
    [Category("轴卡")]
    [DisplayName("TOP-GPIO")]
    [Serializable]
    public class TopGpioControl : MotionBase
    {
        #region const

        int AxisNum = 0;
        int DINum = 8;
        int DONum = 8;

        #endregion

        [OnDeserialized()]
        internal void OnDeserializedMethod(StreamingContext context)
        {
            Init();
        }

        public override void Init()
        {
            uint pinCount = 0;
            int err = CTOPGPIO.TOPGPIO1808.TOPGPIO1808_Init (ref pinCount);
            if (err != 0)
            {
                Logger.AddLog($"[报错]初始化TOP-GPIO-1808出错，出错码({err})", eMsgType.Error);
                MessageView.Ins.MessageBoxShow($"[报错]初始化TOP-GPIO-1808出错，出错码({err})", eMsgType.Error);
                return;
            }

            EventMgr.Ins.GetEvent<SoftwareExitEvent>().Subscribe(Close);
            EventMgr.Ins.GetEvent<MotionConnectEvent>().Publish(true);
            EventMgr.Ins.GetEvent<HardwareChangedEvent>().Publish();

            if (DI?.Count == 0)
            {
                for (int i = 0; i < DINum; i++)
                {
                    DI.Add(new IOIn { CardID = 0, InputID = (short)i });
                }
            }

            if (DO?.Count == 0)
            {
                for (int i = 0; i < DONum; i++)
                {
                    DO.Add(new Gpio1808IoOut { CardID = 0, OutputID = (short)i });
                }
            }
            Connected = true;
            // 刷新状态
            Task.Factory.StartNew(UpdateData, TaskCreationOptions.LongRunning);
        }

        public override void Close()
        {
            int err = CTOPGPIO.TOPGPIO1808.TOPGPIO1808_Deinit();
            Connected = false;
            if (err == 0) return;
            Logger.AddLog($"[报错]释放TOP-GPIO-1808出错，出错码({err})", eMsgType.Error);
        }
        
        public override void UpdateData()
        {
            int err = 0;
            while (true)
            {
                Thread.Sleep(5);
                try
                {
                    //输入数据更新
                    for (int i = 0; i < DO.Count; i++)
                    {
                        uint level = 0;
                        err = CTOPGPIO.TOPGPIO1808.TOPGPIO1808_ReadPin((uint)i, ref level);
                        if (err == 0)
                        {
                            DO[i].State = (level == 1);
                        }
                        else
                        {
                            Logger.AddLog($"[报错]读取输出{i}出错，出错码({err})", eMsgType.Error);
                        }               
                    }
                    for (int i = 8; i < 16; i++)
                    {
                        uint level = 0;
                        err = CTOPGPIO.TOPGPIO1808.TOPGPIO1808_ReadPin((uint)i, ref level);
                        var index=i-8;
                        if (err == 0)
                        {
                            DI[index].State = level == 1;
                        }
                        else
                        {
                            Logger.AddLog($"[报错]读取输入{index}出错，出错码({err})", eMsgType.Error);
                        }
                    }
                }
                catch (Exception ex)
                {
                }
            }
        }
    }
}