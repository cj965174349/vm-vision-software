using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using Communination.PLC;
using VM.Start.Common.Enums;
using VM.Start.Common.Provide;
using VM.Start.Communication.PLC.Impl;

namespace VM.Start.Communacation
{
    [Serializable]
    public class EPlcManager
    {
        private Dictionary<string, CommunaBase> _ePlcDic = new Dictionary<string, CommunaBase>();


        //  public static readonly EPlcManager Ins = new EPlcManager();

        public List<CommunaBase> GetList()
        {
            return _ePlcDic.Values.ToList();
        }

        public CommunaBase Get(string key)
        {
            return _ePlcDic.TryGetValue(key, out var value) ? value : null;
        }

        public string GetRemarks(string key)
        {
            return "";
        }

        public void SetList(Dictionary<string, CommunaBase> dic)
        {
            // 断开原有连接
            foreach (var plc in _ePlcDic)
            {
                plc.Value.StopHealthWatch();
                plc.Value.DisConnect();
            }

            foreach (var plc in dic.Values)
            {
                plc.DisConnect();
            }

            _ePlcDic = dic;

            // 连接放到后台：PLC 不在线时每次 Connect 要等超时，
            // 打开方案/切换方案是同步调用，放界面上会直接卡住。
            System.Threading.Tasks.Task.Run(() =>
            {
                foreach (var plc in dic.Values)
                {
                    try { plc.Connect(); }
                    catch (Exception ex) { Logger.AddLog($"连接 {plc.Key} 失败：{ex.Message}"); }
                }
            });
        }

        public CommunaBase Create(PLCType plcType, string ip, int port)
        {
            CommunaBase communaBase;
            switch (plcType)
            {
                case PLCType.MelsecMcNet:
                    communaBase = new VmMcNet(ip, port);
                    break;
                case PLCType.ModbusTCP:
                    communaBase = new VmModbusTcp(ip, port);
                    break;
                default:
                    communaBase = null;
                    break;
            }

            if (communaBase == null)
                return null;
            var plcKey = Enumerable.Range(1, Int32.MaxValue)
                .Select(x => plcType + x.ToString())
                .First(newKey => _ePlcDic.Keys.All(key => key != newKey));
            communaBase.Key = plcKey;
            _ePlcDic.Add(plcKey, communaBase);
            return communaBase;
        }

        public void Delete(string key)
        {
            if (!_ePlcDic.ContainsKey(key)) return;
            _ePlcDic[key]?.StopHealthWatch();
            _ePlcDic[key]?.DisConnect();
            _ePlcDic.Remove(key);
        }

        public void Delete(CommunaBase communaBase)
        {
            if(communaBase == null) return;
            if (!_ePlcDic.ContainsValue(communaBase)) return;
            communaBase.StopHealthWatch();
            communaBase.DisConnect();
            // 删除
            var key =_ePlcDic.FirstOrDefault(x => 
                x.Value == communaBase).Key;
            _ePlcDic.Remove(key);
        }

        public bool Connect(string key)
        {
            if (!_ePlcDic.ContainsKey(key)) return false;
            _ePlcDic[key].Connect();
            return true;
        }

        public void DisConnect(string key)
        {
            if (_ePlcDic.ContainsKey(key))
            {
                _ePlcDic[key].DisConnect();
            }
        }

        public void DisConnectAll()
        {
            foreach (var plc in _ePlcDic.Values)
            {
                plc.StopHealthWatch();
                plc.DisConnect();
            }
        }
        
        
        
        [OnDeserialized()]
        internal void OnDeSerializedMethod(StreamingContext context)
        {
            //   new SimpleHybirdLock();
            // VarLength = new List<VarType>();
            // varResult = new List<object>();
        }
        
    }
}