using HalconDotNet;
using MvCamCtrl.NET;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Threading;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Dialogs.Views;
using VM.Start.Models;

namespace Plugin.CameraHikVision
{
    [Category("相机")]
    [DisplayName("海康相机")]
    [Serializable]
    public class CameraHikVision : CameraBase
    {
        #region 原有字段
        [NonSerialized]
        private MyCamera MyCamera = new MyCamera();
        [NonSerialized]
        public MyCamera.MV_CC_DEVICE_INFO CurDevice;
        [NonSerialized]
        private MyCamera.cbOutputExdelegate ImageCallback;
        //public object ExtInfo
        //{
        //    set { CurDevice = (MyCamera.MV_CC_DEVICE_INFO)value; }
        //    get { return CurDevice; }
        //}
        // ch:用于保存图像的缓存 | en:Buffer for saving image
        private UInt32 m_nBufSizeForSaveImage = 0;
        // 转换缓冲按实际帧尺寸按需分配，不再固定占用 78MB（Mono8 直通时用不到）
        [NonSerialized]
        private byte[] m_pBufForSaveImage = null;

        // ch:图像对象池 | en:Image object pool
        // 固定数量的 HImage 槽位轮转复用（GenImage1 覆盖写入），不再每帧 new HImage 拷贝 20MB 像素：
        // 槽位在首次用到时创建，之后只覆写像素；帧按 0,1,2,3,0... 轮转，当前 Image 及最近 3 帧
        // 内的同槽位对象不会被立刻覆盖，内存恒定在 ImagePoolCount 帧以内。
        private const int ImagePoolCount = 4;
        [NonSerialized]
        private HImage[] _imagePool;
        [NonSerialized]
        private int _imagePoolNext;

        public CameraHikVision() : base() { }
        #endregion

        #region 掉线自动重连配置
        // 说明：以下配置使用可空类型的私有字段作为后端存储。
        //      工程采用序列化保存相机对象（反序列化时字段初始值不会被赋值），
        //      使用 null 表示"旧工程/未设置"，从而在 getter 中返回安全默认值（默认开启重连），
        //      避免升级后老工程反序列化得到 false 而无法自动重连。

        /// <summary>是否启用掉线自动重连（默认 true）</summary>
        [Category("重连"), DisplayName("自动重连"), Description("相机以太网掉线后是否自动重连，默认开启")]
        public bool AutoReconnect
        {
            get { return _autoReconnect ?? true; }
            set { _autoReconnect = value; }
        }
        private bool? _autoReconnect;

        /// <summary>重连重试间隔(ms)，默认 3000ms</summary>
        [Category("重连"), DisplayName("重连间隔(ms)"), Description("两次重连尝试之间的等待时间，最小 500ms，默认 3000ms")]
        public int ReconnectInterval
        {
            get { return _reconnectInterval ?? 3000; }
            set { _reconnectInterval = value < 500 ? 500 : value; }
        }
        private int? _reconnectInterval;

        /// <summary>最大重连次数，0 表示不限次数，默认 0</summary>
        [Category("重连"), DisplayName("最大重连次数"), Description("重连失败后的最大尝试次数，0 表示无限重试，默认 0")]
        public int ReconnectMaxCount
        {
            get { return _reconnectMaxCount ?? 0; }
            set { _reconnectMaxCount = value < 0 ? 0 : value; }
        }
        private int? _reconnectMaxCount;

        /// <summary>连接状态检测周期(ms)，默认 1000ms</summary>
        [Category("重连"), DisplayName("检测周期(ms)"), Description("后台线程轮询相机连接状态的时间间隔，最小 200ms，默认 1000ms")]
        public int CheckInterval
        {
            get { return _checkInterval ?? 1000; }
            set { _checkInterval = value < 200 ? 200 : value; }
        }
        private int? _checkInterval;

        /// <summary>GigE 心跳超时(ms)，默认 3000ms，0 表示不修改 SDK 默认值</summary>
        [Category("重连"), DisplayName("心跳超时(ms)"), Description("心跳超时决定 SDK 判定掉线的快慢，网络拥塞时可适当调大；默认 3000ms，填 0 表示不设置")]
        public int HeartBeatTimeout
        {
            get { return _heartBeatTimeout ?? 3000; }
            set { _heartBeatTimeout = (value != 0 && value < 500) ? 500 : value; }
        }
        private int? _heartBeatTimeout;

        /// <summary>重连时是否强制抢占设备控制权（默认 false）</summary>
        [Category("重连"), DisplayName("强制抢占设备"), Description("提示设备被占用(MV_E_ACCESS_DENIED)时才需要开启，会以 ExclusiveWithSwitch 方式强制接管；默认关闭")]
        public bool ForceTakeover
        {
            get { return _forceTakeover ?? false; }
            set { _forceTakeover = value; }
        }
        private bool? _forceTakeover;

        /// <summary>当前是否正在执行自动重连</summary>
        [NonSerialized]
        private volatile bool _reconnecting = false;
        /// <summary>用户是否主动断开/软件退出（此时不触发自动重连）</summary>
        [NonSerialized]
        private volatile bool _userDisconnected = false;
        /// <summary>是否已因达到最大重连次数而放弃（防止限量语义被兜底逻辑破坏）</summary>
        [NonSerialized]
        private volatile bool _reconnectAborted = false;
        /// <summary>后台线程(监控/重连)统一退出标志</summary>
        [NonSerialized]
        private volatile bool _runtimeExit = false;
        /// <summary>连接状态监控线程</summary>
        [NonSerialized]
        private Thread _monitorThread = null;
        /// <summary>自动重连线程</summary>
        [NonSerialized]
        private Thread _reconnectThread = null;
        /// <summary>异常回调委托(必须保存引用，否则会被 GC 回收后回调崩溃)</summary>
        [NonSerialized]
        private MyCamera.cbExceptiondelegate ExceptionCallback = null;
        /// <summary>设备操作互斥锁(反序列化时不会执行字段初始化，故此处惰性创建)</summary>
        [NonSerialized]
        private object _lockObj = null;

        /// <summary>设备操作锁：保证 打开/关闭 SDK 句柄 与 图像回调 互斥</summary>
        private object LockObj
        {
            get
            {
                if (_lockObj == null)
                {
                    Interlocked.CompareExchange(ref _lockObj, new object(), null);
                }
                return _lockObj;
            }
        }
        #endregion

        #region 方案C：按序列号仲裁SDK句柄（连接前释放旧句柄 + 同步界面状态）
        // 背景：工程启动时 Solution 会被多次反序列化，每次都产生全新的相机对象并在
        // [OnDeserialized] 中自动 ConnectDev。若不仲裁，第一套对象占住 SDK 句柄，
        // 后续所有对象 OpenDevice 都返回 80000203(No permission)；而界面最终绑定的是
        // 最后一次反序列化的对象，于是显示红点、需手动重连。
        // 处理：以相机序列号为主键维护"当前句柄持有者"（弱引用，不阻止回收）。
        //       新对象在 OpenDevice 前强制释放旧对象句柄并停掉其后台线程，
        //       Connected 的 setter 自带 HardwareChangedEvent 发布，界面随之刷新。

        /// <summary>序列号 -> 当前持有 SDK 设备句柄的相机实例（弱引用）</summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.WeakReference<CameraHikVision>> HandleOwners
            = new System.Collections.Concurrent.ConcurrentDictionary<string, System.WeakReference<CameraHikVision>>();

        /// <summary>连接前：释放同序列号旧实例占用的 SDK 句柄，避免 No permission</summary>
        private void ReleaseStaleOwnerBySN()
        {
            if (string.IsNullOrEmpty(SerialNo)) return;
            System.WeakReference<CameraHikVision> weak;
            if (!HandleOwners.TryGetValue(SerialNo, out weak)) return;
            CameraHikVision old = null;
            if (weak != null) weak.TryGetTarget(out old);
            if (old == null || ReferenceEquals(old, this)) return;

            old.ForceCloseDeviceForTakeover();
        }

        /// <summary>被新实例接管时调用：停后台线程、让出 SDK 句柄，但保持 Connected=true。
        /// 同 SN 的旧对象只是把句柄让给同一台物理相机，设备仍在线；
        /// 若此处置 Connected=false，方案内被让位的影子对象就会显示红点（且已禁止其重连，红点固化）。</summary>
        internal void ForceCloseDeviceForTakeover()
        {
            _userDisconnected = true;   // 禁止旧实例重连，防止孤儿对象回来抢句柄
            _runtimeExit = true;        // 通知监控/重连线程退出
            bool lockTaken = false;
            try
            {
                // 旧实例的重连线程可能正持有 LockObj，用超时尝试避免死锁
                Monitor.TryEnter(LockObj, 1000, ref lockTaken);
                if (lockTaken)
                {
                    // 只让出 SDK 句柄，不改 Connected（保持绿灯，代表物理相机在线）
                    ReleaseDeviceHandleOnly();
                }
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:ForceCloseDeviceForTakeover " + ex.Message, eMsgType.Error);
            }
            finally
            {
                if (lockTaken) Monitor.Exit(LockObj);
            }
        }

        /// <summary>仅释放 SDK 设备句柄，不改变 Connected 状态（用于同 SN 让位场景）</summary>
        private void ReleaseDeviceHandleOnly()
        {
            try
            {
                var cam = MyCamera;
                if (cam == null) return;
                cam.MV_CC_StopGrabbing_NET();
                UnregisterCallbacks();
                cam.MV_CC_CloseDevice_NET();
                cam.MV_CC_DestroyDevice_NET();
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:ReleaseDeviceHandleOnly " + ex.Message, eMsgType.Error);
            }
        }

        /// <summary>连接成功后登记本实例为当前句柄持有者</summary>
        private void RegisterHandleOwner()
        {
            if (string.IsNullOrEmpty(SerialNo)) return;
            HandleOwners[SerialNo] = new System.WeakReference<CameraHikVision>(this);
        }
        #endregion

        /// <summary>搜索相机</summary>
        public override List<CameraInfoModel> SearchCameras()
        {
            List<CameraInfoModel> mCamInfoList = new List<CameraInfoModel>();
            MyCamera.MV_CC_DEVICE_INFO_LIST mDeviceList = new MyCamera.MV_CC_DEVICE_INFO_LIST();
            if (MyCamera.MV_CC_EnumDevices_NET(MyCamera.MV_GIGE_DEVICE | MyCamera.MV_USB_DEVICE, ref mDeviceList) != 0)
            {
                MessageView.Ins.MessageBoxShow("查找设备失败", eMsgType.Warn);
                return mCamInfoList;
            }
            // ch:在窗体列表中显示设备名 | en:Display device name in the form list
            for (int i = 0; i < mDeviceList.nDeviceNum; i++)
            {
                CameraInfoModel _camInfo = new CameraInfoModel();
                MyCamera.MV_CC_DEVICE_INFO device = (MyCamera.MV_CC_DEVICE_INFO)Marshal.PtrToStructure(mDeviceList.pDeviceInfo[i], typeof(MyCamera.MV_CC_DEVICE_INFO));
                if (device.nTLayerType == MyCamera.MV_GIGE_DEVICE)
                {
                    IntPtr buffer = Marshal.UnsafeAddrOfPinnedArrayElement(device.SpecialInfo.stGigEInfo, 0);
                    MyCamera.MV_GIGE_DEVICE_INFO gigeInfo = (MyCamera.MV_GIGE_DEVICE_INFO)Marshal.PtrToStructure(buffer, typeof(MyCamera.MV_GIGE_DEVICE_INFO));
                    if (gigeInfo.chUserDefinedName != "")
                    {
                        _camInfo.CamName = "HikVision: " + gigeInfo.chUserDefinedName + " (" + gigeInfo.chSerialNumber + ")";
                    }
                    else
                    {
                        _camInfo.CamName = "HikVision: " + gigeInfo.chManufacturerName + " " + gigeInfo.chModelName + " (" + gigeInfo.chSerialNumber + ")";
                    }
                    _camInfo.SerialNO = gigeInfo.chSerialNumber;
                    _camInfo.MaskName = gigeInfo.chSerialNumber;
                    _camInfo.ExtInfo = device;
                    ExtInfo = device;
                }
                else if (device.nTLayerType == MyCamera.MV_USB_DEVICE)
                {
                    IntPtr buffer = Marshal.UnsafeAddrOfPinnedArrayElement(device.SpecialInfo.stUsb3VInfo, 0);
                    MyCamera.MV_USB3_DEVICE_INFO usbInfo = (MyCamera.MV_USB3_DEVICE_INFO)Marshal.PtrToStructure(buffer, typeof(MyCamera.MV_USB3_DEVICE_INFO));
                    if (usbInfo.chUserDefinedName != "")
                    {
                        _camInfo.CamName = "HikVision: " + usbInfo.chUserDefinedName + " (" + usbInfo.chSerialNumber + ")";
                    }
                    else
                    {
                        _camInfo.CamName = ("HikVision: " + usbInfo.chManufacturerName + " " + usbInfo.chModelName + " (" + usbInfo.chSerialNumber + ")");
                    }

                    _camInfo.SerialNO = usbInfo.chSerialNumber;
                    _camInfo.MaskName = usbInfo.chSerialNumber;
                    _camInfo.ExtInfo = device;
                    ExtInfo = device;
                }

                mCamInfoList.Add(_camInfo);
            }
            return mCamInfoList;
        }

        /// <summary>连接相机</summary>
        public override void ConnectDev()
        {
            try
            {
                lock (LockObj)
                {
                    // ch:每次手动连接前先清理旧的后台线程，避免与本次操作竞争
                    StopRuntimeThreads();

                    // 如果设备已经连接先断开
                    DisConnectDev();
                    // ch:DisConnectDev 内部会置"用户已断开"标记，此处按主动连接意图复位
                    _userDisconnected = false;
                    _reconnectAborted = false;

                    int nRet = -1;
                    // ch:打开设备 | en:Open device
                    if (MyCamera == null)// 如果相机实例为空，则创建新的相机实例
                    {
                        MyCamera = new MyCamera();
                        if (null == MyCamera)// 检查相机实例是否成功创建，如果失败则直接返回
                        {
                            return;
                        }
                    }
                    if (null == ExtInfo)
                    {
                        return;
                    }// 如果扩展信息为空，则直接返回
                    // 方案C：打开设备前先释放"同序列号旧实例"占用的 SDK 句柄。
                    // 启动时 Solution 被多次反序列化，旧实例的句柄未释放会导致本次 OpenDevice
                    // 返回 80000203 No permission，最终界面绑定到失败对象而显示红点。
                    ReleaseStaleOwnerBySN();

                    var curDevice = (MyCamera.MV_CC_DEVICE_INFO)ExtInfo; // 将扩展信息转换为设备信息结构
                    nRet = MyCamera.MV_CC_CreateDevice_NET(ref curDevice);// 创建设备
                    if (MyCamera.MV_OK != nRet)// 检查设备创建是否成功，如果不成功则显示错误信息并返回
                    {
                        ShowErrorMsg("Device open fail!", nRet);
                        return;
                    }
                    nRet = MyCamera.MV_CC_OpenDevice_NET();// 打开设备
                    if (MyCamera.MV_OK != nRet && ForceTakeover)// 设备被占用时，按配置尝试强制接管
                    {
                        nRet = MyCamera.MV_CC_OpenDevice_NET(MyCamera.MV_ACCESS_ExclusiveWithSwitch, 0);
                    }
                    if (MyCamera.MV_OK != nRet)// 检查设备打开是否成功，如果不成功则销毁设备，显示错误信息，并记录日志
                    {
                        MyCamera.MV_CC_DestroyDevice_NET();
                        ShowErrorMsg("Device open fail!", nRet);
                        Logger.AddLog("Device open fail!" + nRet.ToString(), eMsgType.Error);
                        return;
                    }
                    ApplyHeartBeatTimeout();// ch:设置心跳时间，决定掉线被判定的快慢 | en:Heartbeat determines how fast a disconnect is detected
                    SetSetting();// 设置相机参数
                    RegisterCallbacks();// ch:注册图像回调 + 异常回调 | en:Register image & exception callback
                    // ch:开启抓图 || en: start grab image
                    nRet = MyCamera.MV_CC_StartGrabbing_NET();// 开始抓取图像
                    if (MyCamera.MV_OK != nRet)// 检查抓取图像是否成功，如果不成功则输出错误信息
                    {
                        Logger.AddLog("HikVision:Start grabbing failed:" + nRet.ToString("X8"), eMsgType.Error);
                    }
                    Connected = true;// 标记设备已连接
                    RegisterHandleOwner();  // 方案C：登记本实例为当前句柄持有者
                }
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:ConnectDev " + ex.Message, eMsgType.Error);
                Connected = false;
            }
            base.ConnectDev();
            // ch:连接成功后启动掉线监控；若本次连接失败但开启了自动重连，则交给后台重连线程持续重试
            if (Connected)
            {
                StartMonitorThread();
            }
            else if (AutoReconnect && !string.IsNullOrEmpty(SerialNo))
            {
                TryStartReconnect();
            }
        }
        /// <summary>断开相机</summary>
        public override void DisConnectDev()
        {
            _userDisconnected = true;  // ch:标记为用户主动断开，之后不再自动连接
            _runtimeExit = true;       // ch:通知监控/重连线程退出 | en:Notify background threads to exit
            lock (LockObj)
            {
                if (Connected)
                {
                    try
                    {
                        MyCamera.MV_CC_StopGrabbing_NET();
                        // ch:先注销回调，再关闭设备，避免在句柄释放后仍收到回调 | en:Unregister callbacks before closing
                        UnregisterCallbacks();
                        int nRet = MyCamera.MV_CC_CloseDevice_NET();
                        // ch:原逻辑在关闭失败时直接 return，句柄不会被释放，导致后续重连必然失败；
                        //    此处忽略返回值继续执行销毁，保证资源彻底释放。
                        nRet = MyCamera.MV_CC_DestroyDevice_NET();
                    }
                    catch (Exception ex)
                    {
                        Logger.AddLog("HikVision:DisConnectDev " + ex.Message, eMsgType.Error);
                    }
                    ImageGrab = null;
                    HImage curImage = Image;
                    Image = null;
                    bool curInPool = false;
                    if (curImage != null && _imagePool != null)
                    {
                        for (int i = 0; i < _imagePool.Length; i++)
                        {
                            if (ReferenceEquals(_imagePool[i], curImage))
                            {
                                curInPool = true;
                                break;
                            }
                        }
                    }
                    DisposeImagePool();
                    if (curImage != null && !curInPool)
                    {
                        try
                        {
                            if (curImage.IsInitialized())
                            {
                                curImage.Dispose();
                            }
                        }
                        catch { }
                    }
                    m_pBufForSaveImage = null;
                    m_nBufSizeForSaveImage = 0;
                    Connected = false;
                }
            }
            base.DisConnectDev();
        }
        /// <summary>采集图像,是否手动采图</summary>
        public override bool CaptureImage(bool byHand)
        {
            try
            {
                int nRet = 0;
                if (byHand)
                {
                    //获取触发模式和触发源
                    //MyCamera.MVCC_ENUMVALUE stTriggerMode = new MyCamera.MVCC_ENUMVALUE();
                    //MyCamera.MVCC_ENUMVALUE stTriggerSource = new MyCamera.MVCC_ENUMVALUE();
                    //nRet = MyCamera.MV_CC_GetTriggerMode_NET(ref stTriggerMode);
                    //nRet = MyCamera.MV_CC_GetTriggerSource_NET(ref stTriggerSource);
                    eTrigMode temp = TrigMode;
                    //设置内触发
                    SetTriggerMode(eTrigMode.软触发);
                    nRet = MyCamera.MV_CC_SetCommandValue_NET("TriggerSoftware");
                    //恢复旧模式
                    SetTriggerMode(temp);

                }
                else
                {
                    if (TrigMode == eTrigMode.软触发)
                    {
                        //SignalWait.Reset();
                        //SignalWait.WaitOne();
                        nRet = MyCamera.MV_CC_SetCommandValue_NET("TriggerSoftware");
                    }
                }

                if (nRet != MyCamera.MV_OK)
                {
                    ShowErrorMsg("Set CaptureImage Time Fail!", nRet);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.GetExceptionMsg(ex);
                return false;
            }
        }
        public override bool SetOutPut(int lineIndex, int time)
        {
            ////Strobe输出
            //nRet = MV_CC_SetEnumValue(handle, "LineSelector", 1);
            ////0:Line0 1:Line1 2:Line2 
            //nRet = MV_CC_SetEnumValue(handle, "LineMode", 8);//仅LineSelector为line2时需要特意设置，其他输出不需要
            //                                                 //0:Input 1:Output 8:Strobe 
            //int DurationValue = 0, DelayValue = 0, PreDelayValue = 0;//us
            //nRet = MV_CC_SetIntValue(handle, "StrobeLineDuration", DurationValue);
            ////strobe持续时间，设置为0，持续时间就是曝光时间，设置其他值，就是其他值时间
            //nRet = MV_CC_SetIntValue(handle, "StrobeLineDelay", DelayValue);//strobe延时，从曝光开始，延时多久输出
            //nRet = MV_CC_SetIntValue(handle, "StrobeLinePreDelay", PreDelayValue);//strobe提前输出，曝光延后开始
            //                                                                      //--------------------------------------------------------------------------------------------------
            //nRet = MV_CC_SetBoolValue(handle, "StrobeEnable", TRUE);/
            int nRet = 0;
            if (lineIndex != 1 && lineIndex != 2)
                return false;
            nRet += MyCamera.MV_CC_SetEnumValue_NET("LineSelector", (uint)lineIndex);//1:Line1 2:Line2 
            //if (lineIndex == 2)
            //    nRet += MyCamera.MV_CC_SetEnumValue_NET("LineMode", 8);//0:Input 1:Output 8:Strobe //仅LineSelector为line2时需要特意设置，其他输出不需要
            nRet += MyCamera.MV_CC_SetIntValue_NET("StrobeLineDuration", (uint)time); //strobe持续时间，设置为0，持续时间就是曝光时间，设置其他值，就是其他值时间
            //nRet += MyCamera.MV_CC_SetBoolValue_NET("StrobeEnable", true); //Strobe使能
            nRet += MyCamera.MV_CC_SetCommandValue_NET("LineTriggerSoftware");//触发输出
            if (nRet != MyCamera.MV_OK)
            {
                //ShowErrorMsg("Set CaptureImage Time Fail!", nRet);
                return false;
            }
            return true;
        }
        /// <summary>未使用</summary>
        public override void LoadSetting(string filePath)
        {
            if (File.Exists(filePath))
                MyCamera.MV_CC_FeatureLoad_NET(filePath);
        }
        /// <summary>未使用</summary>
        public override void SaveSetting(string filePath)
        {
            MyCamera.MV_CC_FeatureSave_NET(filePath);
        }
        /// <summary> 相机设置</summary>
        public override void SetSetting()
        {
            try
            {
                //设置采集模式
                SetTriggerMode(TrigMode);
                //设置曝光时间
                SetExposureTime(ExposeTime);
                //nRet = MyCamera.MV_CC_SetFloatValue_NET("ExposureTime", ExposeTime);
                SetGain((long)Gain);
                //置帧率
                float framerate;
                // ch:原逻辑 float.Parse 可能抛异常；此处容错处理，保证重连流程不被中断
                if (float.TryParse(Framerate, out framerate))
                {
                    MyCamera.MV_CC_SetFloatValue_NET("AcquisitionFrameRate", framerate);
                }
                //设置ip
                //apiReturn = myApi.Gige_Camera_setIPAddress(m_Handle, uint.Parse(_UniqueLabel), uint.Parse(_DevDirExt));
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:SetSetting " + ex.Message, eMsgType.Error);
            }
        }
        public void GetSetting()
        {
            int nRet = 0;
            MyCamera.MVCC_ENUMVALUE stTriggerMode = new MyCamera.MVCC_ENUMVALUE();
            MyCamera.MVCC_ENUMVALUE stTriggerSource = new MyCamera.MVCC_ENUMVALUE();
            MyCamera.MVCC_ENUMVALUE stTriggerActivation = new MyCamera.MVCC_ENUMVALUE();
            nRet = MyCamera.MV_CC_GetTriggerMode_NET(ref stTriggerMode);
            nRet = MyCamera.MV_CC_GetTriggerSource_NET(ref stTriggerSource);
            switch (stTriggerMode.nCurValue)
            {
                case (uint)eTrigMode.内触发:
                    TrigMode = eTrigMode.内触发;
                    break;
                default:
                    switch (stTriggerSource.nCurValue)
                    {
                        //软触发
                        case 7:
                            TrigMode = eTrigMode.软触发;
                            break;
                        //Line0 触发
                        case 0:
                            nRet += MyCamera.MV_CC_GetEnumValue_NET("TriggerActivation", ref stTriggerActivation);
                            TrigMode = stTriggerActivation.nCurValue == 0 ? eTrigMode.上升沿 : eTrigMode.下降沿;
                            break;
                    }

                    break;
            }

            MyCamera.MVCC_FLOATVALUE stParam = new MyCamera.MVCC_FLOATVALUE();
            nRet = MyCamera.MV_CC_GetFloatValue_NET("ExposureTime", ref stParam);
            ExposeTime = stParam.fCurValue;
            MyCamera.MV_CC_GetFloatValue_NET("ResultingFrameRate", ref stParam);
            Framerate = stParam.fCurValue.ToString();
            //base.GetSetting();
        }

        public override void CameraChanged(ChangType changTyp)
        {
            try
            {
                switch (changTyp)
                {
                    case ChangType.增益:
                        SetGain((long)Gain);
                        break;
                    case ChangType.曝光:
                        SetExposureTime((long)ExposeTime);
                        break;
                    case ChangType.宽度:
                        SetWidth();
                        break;
                    case ChangType.高度:
                        SetHeight();
                        break;
                    case ChangType.触发:
                        SetTriggerMode(TrigMode);
                        break;
                }
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:" + ex.Message, eMsgType.Error);
            }
        }
        /// <summary>设置宽度</summary>
        public void SetWidth()
        {
            if (Width > 100 & Width <= WidthMax)
            {

            }
        }
        /// <summary>设置高度</summary>
        public void SetHeight()
        {
            if (Height > 100 & Height <= HeightMax)
            {

            }
        }
        /// <summary>设置增益 </summary>
        public override void SetGain(float value)
        {
            try
            {
                Gain = value;
                int nRet = MyCamera.MV_CC_SetFloatValue_NET("Gain", value);
                if (nRet != MyCamera.MV_OK)
                {
                    Logger.AddLog("HikVision:" + "Gain Err", eMsgType.Error);
                }
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:" + ex.Message, eMsgType.Error);
            }
        }
        /// <summary>设置曝光</summary>
        public override void SetExposureTime(float value)
        {
            try
            {
                ExposeTime = value;
                int nRet = MyCamera.MV_CC_SetFloatValue_NET("ExposureTime", value);
                if (nRet != MyCamera.MV_OK)
                {
                    Logger.AddLog("HikVision:" + "ExposureTime Err", eMsgType.Error);
                }
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:" + ex.Message, eMsgType.Error);
            }
        }
        /// <summary>设置触发</summary>
        public override bool SetTriggerMode(eTrigMode mode)
        {
            try
            {
                int nRet = 0;
                if (mode == eTrigMode.内触发)
                    nRet += MyCamera.MV_CC_SetEnumValue_NET("TriggerMode", 1); //之前是这个设置，不知道內触发是什么玩意，暂且设置为软触发nRet += MyCamera.MV_CC_SetEnumValue_NET("TriggerMode", 0);
                else
                    nRet += MyCamera.MV_CC_SetEnumValue_NET("TriggerMode", 1);
                // ch:触发源选择:0 - Line0; | en:Trigger source select:0 - Line0;
                //           1 - Line1;
                //           2 - Line2;
                //           3 - Line3;
                //           4 - Counter;
                //           7 - Software;
                switch (mode)
                {
                    case eTrigMode.内触发:   // no acquisition                    
                        break;
                    case eTrigMode.软触发:   // freerunning
                        {
                            nRet += MyCamera.MV_CC_SetEnumValue_NET("TriggerSource", 7);
                            break;
                        }
                    case eTrigMode.上升沿:   // Software trigger
                        {
                            nRet += MyCamera.MV_CC_SetEnumValue_NET("TriggerSource", 0);
                            nRet += MyCamera.MV_CC_SetEnumValue_NET("TriggerActivation", 0);
                            break;
                        }
                    case eTrigMode.下降沿:   // Software trigger
                        {
                            nRet += MyCamera.MV_CC_SetEnumValue_NET("TriggerSource", 0);
                            nRet += MyCamera.MV_CC_SetEnumValue_NET("TriggerActivation", 1);
                            break;
                        }
                }
                return nRet == MyCamera.MV_OK;
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:SetTriggerMode " + ex.Message, eMsgType.Error);
                return false;
            }
        }

        #region 掉线检测与自动重连
        /// <summary>
        /// ch:注册图像回调 + 异常回调 | en:Register image callback and exception callback
        /// </summary>
        private void RegisterCallbacks()
        {
            // ch:图像回调 | en:Image callback
            ImageCallback = new MyCamera.cbOutputExdelegate(ImageCallbackFunc);
            int nRet = MyCamera.MV_CC_RegisterImageCallBackEx_NET(ImageCallback, IntPtr.Zero);
            if (MyCamera.MV_OK != nRet)
            {
                Logger.AddLog("HikVision:Register image callback failed!Err=" + nRet.ToString("X8"), eMsgType.Error);
            }
            // ch:异常回调(掉线/版本不匹配)，必须保存委托引用防止被 GC 回收 | en:Exception callback, keep the reference alive
            ExceptionCallback = new MyCamera.cbExceptiondelegate(ExceptionCallbackFunc);
            nRet = MyCamera.MV_CC_RegisterExceptionCallBack_NET(ExceptionCallback, IntPtr.Zero);
            if (MyCamera.MV_OK != nRet)
            {
                Logger.AddLog("HikVision:Register exception callback failed!Err=" + nRet.ToString("X8"), eMsgType.Warn);
            }
        }

        /// <summary>
        /// ch:注销回调 | en:Unregister callbacks
        /// </summary>
        private void UnregisterCallbacks()
        {
            try
            {
                if (MyCamera == null) return;
                MyCamera.MV_CC_RegisterImageCallBackEx_NET(null, IntPtr.Zero);
                MyCamera.MV_CC_RegisterExceptionCallBack_NET(null, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:UnregisterCallbacks " + ex.Message, eMsgType.Error);
            }
            finally
            {
                ImageCallback = null;
                ExceptionCallback = null;
            }
        }

        /// <summary>
        /// ch:设置 GigE 心跳超时 | en:Set heartbeat timeout
        /// </summary>
        private void ApplyHeartBeatTimeout()
        {
            try
            {
                if (MyCamera == null) return;
                int timeout = HeartBeatTimeout;
                if (timeout <= 0) return;// ch:0 表示沿用 SDK 默认值 | en:0 means keep SDK default
                MyCamera.MV_CC_SetHeartBeatTimeout_NET((uint)timeout);
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:SetHeartBeat " + ex.Message, eMsgType.Error);
            }
        }

        /// <summary>
        /// ch:SDK 异常回调——设备掉线时会第一时间收到(0x8001) | en:Exception callback, fires instantly on disconnect
        /// </summary>
        private void ExceptionCallbackFunc(uint nMsgType, IntPtr pUser)
        {
            try
            {
                if (nMsgType == MyCamera.MV_EXCEPTION_DEV_DISCONNECT)
                {
                    Logger.AddLog("HikVision:相机[" + CameraNo + "]连接断开，开始自动重连", eMsgType.Warn);
                    TryHandleLost(true);
                }
                else if (nMsgType == MyCamera.MV_EXCEPTION_VERSION_CHECK)
                {
                    Logger.AddLog("HikVision:相机[" + CameraNo + "]SDK版本不匹配", eMsgType.Warn);
                }
                else
                {
                    Logger.AddLog("HikVision:相机[" + CameraNo + "]异常 MsgType=" + nMsgType.ToString("X8"), eMsgType.Warn);
                }
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:ExceptionCallbackFunc " + ex.Message, eMsgType.Error);
            }
        }

        /// <summary>
        /// ch:统一处理"连接已丢失" | en:Handle connection lost
        /// </summary>
        /// <param name="releaseWait">是否释放图像等待信号，避免上层卡死在 WaitOne</param>
        private void TryHandleLost(bool releaseWait)
        {
            Connected = false;
            if (releaseWait)
            {
                try { EventWait.Set(); } catch { }
            }
            TryStartReconnect();
        }

        /// <summary>
        /// ch:启动自动重连线程(幂等，已在重连则忽略) | en:Start the auto-reconnect worker
        /// </summary>
        private void TryStartReconnect()
        {
            if (!AutoReconnect) return;
            if (_userDisconnected) return;
            if (_reconnectAborted) return;
            if (string.IsNullOrEmpty(SerialNo)) return;
            if (_reconnecting) return;
            if (_reconnectThread != null && _reconnectThread.IsAlive) return;
            // ch:原子占位，保证同一时刻只有一个重连线程
            if (Interlocked.CompareExchange(ref _reconnectGuard, 1, 0) != 0) return;

            _runtimeExit = false;   // ch:后台线程需要继续工作(否则新线程会被退出标志立刻终止)
            _reconnectCount = 0;
            _reconnectThread = new Thread(ReconnectProc);
            _reconnectThread.IsBackground = true;
            _reconnectThread.Name = "HikVisionReconnect_" + CameraNo;
            _reconnectThread.Start();
        }

        /// <summary>自动重连次数计数</summary>
        [NonSerialized]
        private int _reconnectCount = 0;
        /// <summary>重连线程占位锁(0:空闲 1:占用)</summary>
        [NonSerialized]
        private int _reconnectGuard = 0;

        /// <summary>
        /// ch:重连主流程(后台线程) | en:Auto reconnect loop
        /// </summary>
        private void ReconnectProc()
        {
            _reconnecting = true;
            try
            {
                while (!_runtimeExit && AutoReconnect)
                {
                    if (ReconnectMaxCount > 0 && _reconnectCount >= ReconnectMaxCount)
                    {
                        _reconnectAborted = true;
                        Logger.AddLog("HikVision:相机[" + CameraNo + "]重连已达最大次数(" + ReconnectMaxCount + ")，停止重连", eMsgType.Error);
                        return;
                    }
                    _reconnectCount++;
                    try
                    {
                        lock (LockObj)
                        {
                            if (TryReopenOnce())
                            {
                                // ch:与手动连接保持一致：按配置文件再次下发参数，并重启掉线监控
                                base.ConnectDev();
                                StartMonitorThread();
                                Logger.AddLog("HikVision:相机[" + CameraNo + "]自动重连成功", eMsgType.Success);
                                return;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.AddLog("HikVision:重连过程异常 " + ex.Message, eMsgType.Error);
                    }
                    finally
                    {
                        // ch:重连期间也同样释放图像等待信号 | en:Release waiters while retrying
                        try { EventWait.Set(); } catch { }
                    }
                    // ch:每 10 次输出一次，便于现场排查又不刷屏
                    if (_reconnectCount % 10 == 0)
                    {
                        Logger.AddLog("HikVision:相机[" + CameraNo + "]重连第 " + _reconnectCount + " 次仍未成功，请检查网线/供电/网口IP", eMsgType.Warn);
                    }

                    int slept = 0;
                    int wait = ReconnectInterval;
                    while (slept < wait && !_runtimeExit)
                    {
                        Thread.Sleep(100);
                        slept += 100;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:ReconnectProc " + ex.Message, eMsgType.Error);
            }
            finally
            {
                _reconnecting = false;
                Interlocked.Exchange(ref _reconnectGuard, 0);
            }
        }

        /// <summary>
        /// ch:单次重连尝试——释放残留句柄 → 重新枚举设备 → 打开 → 恢复参数 → 开启采集
        /// </summary>
        private bool TryReopenOnce()
        {
            try
            {
                // 1.清理掉线残留的 SDK 句柄(不清空 ImageGrab 订阅，避免上层取图链路失效)
                CloseDeviceInternal();

                // 方案C：重连打开设备前同样释放同序列号旧实例句柄，避免孤儿对象抢占导致 No permission
                ReleaseStaleOwnerBySN();

                if (string.IsNullOrEmpty(SerialNo)) return false;

                // 2.掉线/上电后设备信息(IP等)可能变化，必须按序列号重新枚举，不能用旧的 ExtInfo
                if (!RefreshDeviceBySN())
                {
                    return false;
                }

                // 3.使用全新的相机实例，避免复用处于异常状态(access denied)的旧句柄
                MyCamera = new MyCamera();
                var curDevice = (MyCamera.MV_CC_DEVICE_INFO)ExtInfo;
                int nRet = MyCamera.MV_CC_CreateDevice_NET(ref curDevice);
                if (MyCamera.MV_OK != nRet)
                {
                    MyCamera.MV_CC_DestroyDevice_NET();
                    return false;
                }
                nRet = MyCamera.MV_CC_OpenDevice_NET();
                if (MyCamera.MV_OK != nRet && ForceTakeover)
                {
                    nRet = MyCamera.MV_CC_OpenDevice_NET(MyCamera.MV_ACCESS_ExclusiveWithSwitch, 0);
                }
                if (MyCamera.MV_OK != nRet)
                {
                    MyCamera.MV_CC_DestroyDevice_NET();
                    return false;
                }

                // 4.恢复心跳、相机参数、回调并开始采集
                ApplyHeartBeatTimeout();
                SetSetting();
                RegisterCallbacks();
                nRet = MyCamera.MV_CC_StartGrabbing_NET();
                if (MyCamera.MV_OK != nRet)
                {
                    CloseDeviceInternal();
                    return false;
                }

                // ch:若用户在重连过程中手动断开了相机，则放弃本次重连结果
                if (_runtimeExit)
                {
                    CloseDeviceInternal();
                    return false;
                }

                Connected = true;
                RegisterHandleOwner();  // 方案C：重连成功后同样接管句柄登记
                _reconnectCount = 0;
                return true;
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:TryReopenOnce " + ex.Message, eMsgType.Error);
                return false;
            }
        }

        /// <summary>
        /// ch:释放设备句柄(内部用)，所有返回值忽略，保证踩到脏句柄也能继续往下清理
        /// </summary>
        private void CloseDeviceInternal()
        {
            try
            {
                var cam = MyCamera;
                if (cam == null) return;
                cam.MV_CC_StopGrabbing_NET();
                // ch:先注销回调再关句柄 | en:Unregister callbacks before destroying
                UnregisterCallbacks();
                cam.MV_CC_CloseDevice_NET();
                cam.MV_CC_DestroyDevice_NET();
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:CloseDeviceInternal " + ex.Message, eMsgType.Error);
            }
            finally
            {
                Connected = false;
            }
        }

        /// <summary>
        /// ch:按序列号重新枚举设备并刷新 ExtInfo(静默版，不弹窗，可在后台线程反复调用)
        /// </summary>
        private bool RefreshDeviceBySN()
        {
            try
            {
                MyCamera.MV_CC_DEVICE_INFO_LIST mDeviceList = new MyCamera.MV_CC_DEVICE_INFO_LIST();
                int nRet = MyCamera.MV_CC_EnumDevices_NET(MyCamera.MV_GIGE_DEVICE | MyCamera.MV_USB_DEVICE, ref mDeviceList);
                if (MyCamera.MV_OK != nRet || mDeviceList.nDeviceNum <= 0)
                {
                    return false;
                }
                for (int i = 0; i < mDeviceList.nDeviceNum; i++)
                {
                    MyCamera.MV_CC_DEVICE_INFO device = (MyCamera.MV_CC_DEVICE_INFO)Marshal.PtrToStructure(mDeviceList.pDeviceInfo[i], typeof(MyCamera.MV_CC_DEVICE_INFO));
                    if (device.nTLayerType == MyCamera.MV_GIGE_DEVICE)
                    {
                        IntPtr buffer = Marshal.UnsafeAddrOfPinnedArrayElement(device.SpecialInfo.stGigEInfo, 0);
                        MyCamera.MV_GIGE_DEVICE_INFO gigeInfo = (MyCamera.MV_GIGE_DEVICE_INFO)Marshal.PtrToStructure(buffer, typeof(MyCamera.MV_GIGE_DEVICE_INFO));
                        if (SerialNo == gigeInfo.chSerialNumber)
                        {
                            CurDevice = device;
                            ExtInfo = device;
                            return true;
                        }
                    }
                    else if (device.nTLayerType == MyCamera.MV_USB_DEVICE)
                    {
                        IntPtr buffer = Marshal.UnsafeAddrOfPinnedArrayElement(device.SpecialInfo.stUsb3VInfo, 0);
                        MyCamera.MV_USB3_DEVICE_INFO usbInfo = (MyCamera.MV_USB3_DEVICE_INFO)Marshal.PtrToStructure(buffer, typeof(MyCamera.MV_USB3_DEVICE_INFO));
                        if (SerialNo == usbInfo.chSerialNumber)
                        {
                            CurDevice = device;
                            ExtInfo = device;
                            return true;
                        }
                    }
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.AddLog("HikVision:RefreshDeviceBySN " + ex.Message, eMsgType.Error);
                return false;
            }
        }

        /// <summary>
        /// ch:启动连接状态监控线程(异常回调之外的一道保险) | en:Watchdog thread
        /// </summary>
        private void StartMonitorThread()
        {
            _runtimeExit = false;
            if (_monitorThread != null && _monitorThread.IsAlive) return;
            _monitorThread = new Thread(MonitorProc);
            _monitorThread.IsBackground = true;
            _monitorThread.Name = "HikVisionMonitor_" + CameraNo;
            _monitorThread.Start();
        }

        /// <summary>
        /// ch:停止监控/重连线程 | en:Stop background threads
        /// </summary>
        private void StopRuntimeThreads()
        {
            _runtimeExit = true;
        }

        /// <summary>
        /// ch:连接状态轮询 | en:Connection watchdog
        /// </summary>
        private void MonitorProc()
        {
            int lostCount = 0;
            while (!_runtimeExit)
            {
                // ch:分片 sleep，保证软件退出/手动断开后线程能及时响应
                int slept = 0, wait = CheckInterval;
                while (slept < wait && !_runtimeExit)
                {
                    Thread.Sleep(100);
                    slept += 100;
                }
                if (_runtimeExit) break;
                if (_userDisconnected) break;  // ch:用户主动断开，本线程使命结束
                if (_reconnecting) continue;   // ch:正在重连时不做干扰

                if (!Connected)
                {
                    // ch:掉线后若重连线程已寿终正寝(达到上限/异常退出)，此处兜底重新拉起，
                    //    避免 Connected 长期停在 false 而相机其实已恢复在线
                    if (AutoReconnect && !_reconnectAborted
                        && (_reconnectThread == null || !_reconnectThread.IsAlive))
                    {
                        TryStartReconnect();
                    }
                    continue;
                }

                bool lockTaken = false;
                try
                {
                    // ch:正在打开/关闭句柄时跳过本次检测 | en:Skip while device handle is being rebuilt
                    if (!Monitor.TryEnter(LockObj))
                    {
                        continue;
                    }
                    lockTaken = true;

                    var cam = MyCamera;
                    if (cam == null) continue;
                    bool alive = cam.MV_CC_IsDeviceConnected_NET();
                    if (alive)
                    {
                        lostCount = 0;
                    }
                    else
                    {
                        // ch:连续两次检测失败才判定掉线，防止网络抖动误判 | en:Debounce against network jitter
                        lostCount++;
                        if (lostCount >= 2)
                        {
                            lostCount = 0;
                            Logger.AddLog("HikVision:检测到相机[" + CameraNo + "]已断开，开始自动重连", eMsgType.Warn);
                            TryHandleLost(true);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.AddLog("HikVision:MonitorProc " + ex.Message, eMsgType.Error);
                }
                finally
                {
                    if (lockTaken)
                    {
                        Monitor.Exit(LockObj);
                    }
                }
            }
        }
        #endregion

        #region 相机事件
        /// <summary>采集回调</summary>
        private void ImageCallbackFunc(IntPtr pData, ref MyCamera.MV_FRAME_OUT_INFO_EX pFrameInfo, IntPtr pUser)
        {
            bool lockTaken = false;
            try
            {
                // ch:与打开/关闭句柄互斥，避免在句柄释放后访问 SDK 资源导致崩溃
                //    取不到锁(正在重连)时直接丢弃该帧
                Monitor.TryEnter(LockObj, 50, ref lockTaken);
                if (!lockTaken)
                {
                    return;
                }

                var camera = MyCamera;
                MyCamera.MvGvspPixelType enDstPixelType;
                if (IsMonoData(pFrameInfo.enPixelType))
                {
                    enDstPixelType = MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono8;
                }
                else if (IsColorData(pFrameInfo.enPixelType))
                {
                    enDstPixelType = MyCamera.MvGvspPixelType.PixelType_Gvsp_RGB8_Packed;
                }
                else
                {
                    Trace.TraceError("{0} GrabImage Fail!ex: No such pixel type!");
                    return;
                }
                HImage hImage = null;
                if (pFrameInfo.enPixelType == MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono8)
                {
                    //************************Mono8 内存池直通 HImage*******************************
                    // 从对象池取一个槽位，用 GenImage1 覆盖写入（HALCON 内部会拷一份到自己的图像内存），
                    // 不再每帧 new HImage("byte", w, h, pData) 分配 20MB 像素缓冲，回调返回后
                    // SDK 复用源缓冲也不影响。
                    try
                    {
                        hImage = AcquirePooledImage();
                        hImage.GenImage1("byte", pFrameInfo.nWidth, pFrameInfo.nHeight, pData);
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceError("{0} GrabImage Mono8 direct Fail!ex:{1}", ex);
                        hImage = null;
                    }
                }
                else
                {
                    // 非 Mono8 源（Mono10/12 等灰度或彩色）：仍走 SDK 转换。
                    // 转换缓冲按实际帧尺寸按需分配。
                    int bytesPerPixel = (enDstPixelType == MyCamera.MvGvspPixelType.PixelType_Gvsp_RGB8_Packed) ? 3 : 1;
                    int needSize = pFrameInfo.nWidth * pFrameInfo.nHeight * bytesPerPixel + 2048;
                    if (m_pBufForSaveImage == null || m_pBufForSaveImage.Length < needSize)
                    {
                        m_pBufForSaveImage = new byte[needSize];
                    }
                    m_nBufSizeForSaveImage = (uint)m_pBufForSaveImage.Length;
                    IntPtr pImage = Marshal.UnsafeAddrOfPinnedArrayElement(m_pBufForSaveImage, 0);

                    MyCamera.MV_PIXEL_CONVERT_PARAM stConverPixelParam = new MyCamera.MV_PIXEL_CONVERT_PARAM();
                    stConverPixelParam.nWidth = pFrameInfo.nWidth;
                    stConverPixelParam.nHeight = pFrameInfo.nHeight;
                    stConverPixelParam.pSrcData = pData;
                    stConverPixelParam.nSrcDataLen = pFrameInfo.nFrameLen;
                    stConverPixelParam.enSrcPixelType = pFrameInfo.enPixelType;
                    stConverPixelParam.enDstPixelType = enDstPixelType;
                    stConverPixelParam.pDstBuffer = pImage;
                    stConverPixelParam.nDstBufferSize = m_nBufSizeForSaveImage;
                    int nRet = camera.MV_CC_ConvertPixelType_NET(ref stConverPixelParam);
                    if (MyCamera.MV_OK != nRet)
                    {
                        return;
                    }

                    try
                    {
                        hImage = AcquirePooledImage();
                        if (enDstPixelType == MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono8)
                        {
                            hImage.GenImage1("byte", pFrameInfo.nWidth, pFrameInfo.nHeight, pImage);
                        }
                        else
                        {
                            hImage.GenImageInterleaved(pImage, "rgb", pFrameInfo.nWidth, pFrameInfo.nHeight, -1, "byte", 0, 0, 0, 0, -1, 0);
                        }
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceError("{0} GrabImage Fail!ex:{1}", ex);
                        hImage = null;
                    }
                }

                if (hImage == null || !hImage.IsInitialized())
                {
                    // 槽位不销毁，留在池中供后续帧复用（下次 Acquire 轮转到时覆盖写）
                    // 保持原语义：本帧不可用也要唤醒等待者，避免取图流程线程一直阻塞
                    EventWait.Set();
                    return;
                }

                Image = hImage;
                EventWait.Set();
                ImageGrab?.Invoke(Image);
            }
            catch (Exception ex)
            {
                // ch:原逻辑此处仅释放等待信号，为避免回调高频刷日志保持静默
                EventWait.Set();
            }
            finally
            {
                if (lockTaken)
                {
                    Monitor.Exit(LockObj);
                }
            }
        }
        /// <summary>
        /// 从对象池按轮转顺序取一个 HImage 槽位（首次使用时创建）。
        /// 池大小为 4，当前帧 Image 及最近 3 帧持有的槽位不会被立刻覆盖。
        /// </summary>
        private HImage AcquirePooledImage()
        {
            if (_imagePool == null)
            {
                _imagePool = new HImage[ImagePoolCount];
                _imagePoolNext = 0;
            }
            if (_imagePoolNext < 0 || _imagePoolNext >= _imagePool.Length)
            {
                _imagePoolNext = 0;
            }
            int idx = _imagePoolNext;
            _imagePoolNext = (_imagePoolNext + 1) % _imagePool.Length;
            HImage img = _imagePool[idx];
            if (img == null)
            {
                img = new HImage();
                _imagePool[idx] = img;
            }
            return img;
        }

        /// <summary>释放对象池内全部 HImage（断线/销毁时调用）</summary>
        private void DisposeImagePool()
        {
            HImage[] pool = _imagePool;
            _imagePool = null;
            _imagePoolNext = 0;
            if (pool == null)
            {
                return;
            }
            for (int i = 0; i < pool.Length; i++)
            {
                HImage img = pool[i];
                pool[i] = null;
                if (img == null)
                {
                    continue;
                }
                try
                {
                    if (img.IsInitialized())
                    {
                        img.Dispose();
                    }
                }
                catch { }
            }
        }
        private Boolean IsMonoData(MyCamera.MvGvspPixelType enGvspPixelType)
        {
            switch (enGvspPixelType)
            {
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono10:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono10_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono12:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_Mono12_Packed:
                    return true;

                default:
                    return false;
            }
        }

        private Boolean IsColorData(MyCamera.MvGvspPixelType enGvspPixelType)
        {
            switch (enGvspPixelType)
            {
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGR8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerRG8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGB8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerBG8:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGR10:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerRG10:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGB10:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerBG10:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGR12:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerRG12:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGB12:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerBG12:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGR10_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerRG10_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGB10_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerBG10_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGR12_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerRG12_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerGB12_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_BayerBG12_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_RGB8_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_YUV422_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_YUV422_YUYV_Packed:
                case MyCamera.MvGvspPixelType.PixelType_Gvsp_YCBCR411_8_CBYYCRYY:
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>断开连接时触发</summary>
        private void OnConnectionLost(object sender, EventArgs e)
        {
            // Close the MyCamera object.
            DisConnectDev();
        }
        #endregion
        public void FindCBySN(string Ctemp)
        {
            MyCamera.MV_CC_DEVICE_INFO_LIST m_pDeviceList = new MyCamera.MV_CC_DEVICE_INFO_LIST();
            int nRet;
            // ch:创建设备列表 en:Create Device List
            System.GC.Collect();
            nRet = MyCamera.MV_CC_EnumDevices_NET(MyCamera.MV_GIGE_DEVICE | MyCamera.MV_USB_DEVICE, ref m_pDeviceList);
            if (0 != nRet)
            {
                MessageView.Ins.MessageBoxShow("没有找到任何设备,请确认相机是否连接好!", eMsgType.Warn);
                return;
            }

            // ch:在窗体列表中显示设备名 | en:Display device name in the form list
            for (int i = 0; i < m_pDeviceList.nDeviceNum; i++)
            {
                MyCamera.MV_CC_DEVICE_INFO device = (MyCamera.MV_CC_DEVICE_INFO)Marshal.PtrToStructure(m_pDeviceList.pDeviceInfo[i], typeof(MyCamera.MV_CC_DEVICE_INFO));
                switch (device.nTLayerType)
                {
                    case MyCamera.MV_GIGE_DEVICE:
                    {
                        IntPtr buffer = Marshal.UnsafeAddrOfPinnedArrayElement(device.SpecialInfo.stGigEInfo, 0);
                        MyCamera.MV_GIGE_DEVICE_INFO gigeInfo = (MyCamera.MV_GIGE_DEVICE_INFO)Marshal.PtrToStructure(buffer, typeof(MyCamera.MV_GIGE_DEVICE_INFO));
                        if (Ctemp == gigeInfo.chSerialNumber)//判断是否等于指定相机序号
                        {
                            CurDevice = device;
                            ExtInfo = device;
                            return;
                        }

                        break;
                    }
                    case MyCamera.MV_USB_DEVICE:
                    {
                        IntPtr buffer = Marshal.UnsafeAddrOfPinnedArrayElement(device.SpecialInfo.stUsb3VInfo, 0);
                        MyCamera.MV_USB3_DEVICE_INFO usbInfo = (MyCamera.MV_USB3_DEVICE_INFO)Marshal.PtrToStructure(buffer, typeof(MyCamera.MV_USB3_DEVICE_INFO));
                        if (Ctemp != usbInfo.chSerialNumber) continue; //判断是否等于指定相机序号
                        CurDevice = device;
                        ExtInfo = device;
                        return;
                    }
                }
            }
            MessageView.Ins.MessageBoxShow("没有找到当前设备,请确认相机是否连接好!", eMsgType.Warn);
            return;
        }
        //[OnSerializing()] 序列化之前
        //[OnSerialized()] 序列化之后
        //[OnDeserializing()] 反序列化之前
        [OnDeserialized()] //反序列化之后

        internal void OnDeserializedMethod(StreamingContext context)
        {
            MyCamera = new MyCamera();
            // 运行时缓冲/对象池不序列化，反序列化后按需重建
            _imagePool = null;
            _imagePoolNext = 0;
            if (m_nBufSizeForSaveImage == 0)
            {
                m_nBufSizeForSaveImage = 5120 * 5120 * 3 + 2048;
            }
            if (string.IsNullOrEmpty(SerialNo))
            {
                return;
            }
            m_pBufForSaveImage = null;
            FindCBySN(SerialNo);
            ConnectDev();
            // ch:工程加载时相机未上电/未联网的情况下，交给后台线程持续等待设备上线
            if (!Connected && AutoReconnect)
            {
                TryStartReconnect();
            }
        }
        private void ShowErrorMsg(string csMessage, int nErrorNum)
        {
            string errorMsg;
            if (nErrorNum == 0)
            {
                errorMsg = csMessage;
            }
            else
            {
                errorMsg = csMessage + ": Error =" + String.Format("{0:X}", nErrorNum);
            }

            switch (nErrorNum)
            {
                case MyCamera.MV_E_HANDLE: errorMsg += " Error or invalid handle "; break;
                case MyCamera.MV_E_SUPPORT: errorMsg += " Not supported function "; break;
                case MyCamera.MV_E_BUFOVER: errorMsg += " Cache is full "; break;
                case MyCamera.MV_E_CALLORDER: errorMsg += " Function calling order error "; break;
                case MyCamera.MV_E_PARAMETER: errorMsg += " Incorrect parameter "; break;
                case MyCamera.MV_E_RESOURCE: errorMsg += " Applying resource failed "; break;
                case MyCamera.MV_E_NODATA: errorMsg += " No data "; break;
                case MyCamera.MV_E_PRECONDITION: errorMsg += " Precondition error, or running environment changed "; break;
                case MyCamera.MV_E_VERSION: errorMsg += " Version mismatches "; break;
                case MyCamera.MV_E_NOENOUGH_BUF: errorMsg += " Insufficient memory "; break;
                case MyCamera.MV_E_UNKNOW: errorMsg += " Unknown error "; break;
                case MyCamera.MV_E_GC_GENERIC: errorMsg += " General error "; break;
                case MyCamera.MV_E_GC_ACCESS: errorMsg += " Node accessing condition error "; break;
                case MyCamera.MV_E_ACCESS_DENIED: errorMsg += " No permission "; break;
                case MyCamera.MV_E_BUSY: errorMsg += " Device is busy, or network disconnected "; break;
                case MyCamera.MV_E_NETER: errorMsg += " Network error "; break;
            }
            Logger.AddLog("HikVision:" + errorMsg, eMsgType.Error);
        }
    }
}
