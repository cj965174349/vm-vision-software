using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using Newtonsoft.Json;
using VM.Start.Common.Provide;
using VM.Start.Core;
using VM.Start.Services;

namespace VM.Start.Common.Helper
{
    public class SerializeHelp
    {
        public static T Deserialize<T>(string fileName,bool isLoadCopyFile = false)
        {
            T t = default(T);
            try
            {
                if (!File.Exists(fileName))
                {
                    File.Create(fileName).Close();
                }
                FileInfo fileInfo = new FileInfo(fileName);
                if (fileInfo.Length == 0 && isLoadCopyFile)//文件内容为空
                {
                    int startIndex = fileName.LastIndexOf(".");
                    string fileCopyName = fileName.Insert(startIndex, "_Copy");
                    if (File.Exists(fileCopyName))
                    {
                        File.Copy(fileCopyName, fileName,true);
                        return (T)JsonConvert.DeserializeObject<T>(File.ReadAllText(fileCopyName));
                    }
                    else
                    {
                        return t;
                    }
                }
                else
                {
                    return (T)JsonConvert.DeserializeObject<T>(File.ReadAllText(fileName));
                }
            }
            catch (Exception e)
            {
                return t;
            }
        }
        public static void SerializeAndSaveFile<T>(T obj, string fileName,bool isCreatCopyFile = false)
        {
            string tempFile = fileName + ".tmp"; // 临时文件
            string backupFile = fileName.Insert(fileName.LastIndexOf("."), "_Copy"); // 备份文件

            try
            {
                // 1. 如果是备份模式，且原文件存在，先备份【旧】文件
                if (isCreatCopyFile && File.Exists(fileName))
                {
                    File.Copy(fileName, backupFile, true);
                }

                // 2. 将新数据写入【临时文件】
                // 这一步即使断电，也只损坏 .tmp 文件，不影响原文件
                string jsonContent = JsonConvert.SerializeObject(obj);
                File.WriteAllText(tempFile, jsonContent);

                // 3. 【核心】用临时文件替换原文件
                // Move 操作比 Copy 快得多，且是原子性的，极大降低断电风险
                if (File.Exists(fileName))
                {
                    File.Delete(fileName); // 先删除旧文件，防止 Move 报错
                }

                File.Move(tempFile, fileName);
            }
            catch (Exception e)
            {
                Logger.GetExceptionMsg(e);

                // 清理可能残留的临时文件
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }
            //try
            //{
            //    //当项目比较大的时候保存耗时较长，这个时候如果异常断电，那么项目文件会全部丢失，为解决此问题：先序列化一个临时项目文件，序列化成功后再移动替换原文件
            //    if (isCreatCopyFile)
            //    {
            //        int startIndex = fileName.LastIndexOf(".");
            //        string fileCopyName = fileName.Insert(startIndex, "_Copy");
            //        File.WriteAllText(fileCopyName, JsonConvert.SerializeObject(obj));
            //        File.Copy(fileCopyName,fileName,true);
            //    }
            //    else
            //    {
            //        File.WriteAllText(fileName, JsonConvert.SerializeObject(obj));
            //    }
            //}
            //catch (Exception e)
            //{
            //    Logger.GetExceptionMsg(e);
            //}
        //}
        public static T Clone<T>(T obj)
        {
            return (T)JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(obj));
        }
        public static void BinSerializeAndSaveFile<T>(T obj, string fileName)
        {
            FileStream stream = null;
            try
            {
                stream = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                BinaryFormatter formatter = new BinaryFormatter();
                formatter.Serialize(stream, obj);
                stream.Flush();
            }
            catch (Exception e)
            {
                Logger.GetExceptionMsg(e);
            }
            finally
            {
                if (stream != null)
                {
                    stream.Close();
                }
            }
        }
        /// <summary>
        /// 跳过显示缓存里不可反序列化的 HALCON 轮廓对象。
        /// 旧保存逻辑会把模块执行后画在界面上的 HXLDCont（检测结果轮廓/十字/参考坐标）
        /// 随 HRoi 写进配方，而 HALCON 的 HXLDCont 没有反序列化构造函数，
        /// 直接读会在 BinaryFormatter 内抛 "The constructor to deserialize an object of
        /// type 'HalconDotNet.HXLDCont' was not found"，整份配方被判损坏。
        /// 这些对象本来就是显示缓存（加载时会被 ClearRoiAndText 清掉），跳过即可。
        /// </summary>
        private sealed class DisplayObjectSkipSurrogate : ISerializationSurrogate
        {
            public void GetObjectData(object obj, SerializationInfo info, StreamingContext context) { }

            public object SetObjectData(object obj, SerializationInfo info, StreamingContext context,
                ISurrogateSelector selector)
            {
                return obj;
            }
        }

        private sealed class HalconDisplaySurrogateSelector : SurrogateSelector
        {
            private static readonly ISerializationSurrogate _skip = new DisplayObjectSkipSurrogate();

            public static bool IsNonDeserializableHalconType(Type type)
            {
                if (type == null) return false;
                string n = type.FullName;
                return n == "HalconDotNet.HXLDCont" || n == "HalconDotNet.HXLDPoly" || n == "HalconDotNet.HXLD";
            }

            public override ISerializationSurrogate GetSurrogate(Type type, StreamingContext context,
                out ISurrogateSelector selector)
            {
                if (IsNonDeserializableHalconType(type))
                {
                    selector = this;
                    return _skip;
                }
                return base.GetSurrogate(type, context, out selector);
            }
        }

        /// <summary>读完后把跳过显示的轮廓条目从 mHRoi 里摘掉，避免未初始化的替代对象被界面拿去画。</summary>
        private static void StripDisplayContours(object obj)
        {
            var sol = obj as Solution;
            if (sol != null)
            {
                if (sol.ProjectList != null)
                {
                    foreach (var p in sol.ProjectList)
                    {
                        if (p != null) StripDisplayContours(p.ModuleList);
                    }
                }
                return;
            }
            var prj = obj as Project;
            if (prj != null)
            {
                StripDisplayContours(prj.ModuleList);
                return;
            }
            var mod = obj as ModuleBase;
            if (mod != null) StripDisplayContours(new[] { mod });
        }

        private static void StripDisplayContours(IEnumerable<ModuleBase> modules)
        {
            if (modules == null) return;
            foreach (var m in modules)
            {
                if (m == null || m.mHRoi == null) continue;
                for (int i = m.mHRoi.Count - 1; i >= 0; i--)
                {
                    var roi = m.mHRoi[i];
                    var h = roi != null ? roi.hobject : null;
                    if (h == null) continue;
                    bool broken;
                    try
                    {
                        broken = HalconDisplaySurrogateSelector.IsNonDeserializableHalconType(h.GetType());
                    }
                    catch
                    {
                        broken = true;
                    }
                    if (broken) m.mHRoi.RemoveAt(i);
                }
            }
        }

        public static T BinDeserialize<T>(string fileName)
        {
            T t = default(T);
            try
            {
                using (FileStream stream = new FileStream(fileName, FileMode.Open))
                {
                    var formatter = new BinaryFormatter();
                    formatter.SurrogateSelector = new HalconDisplaySurrogateSelector();
                    T result = (T)formatter.Deserialize(stream);
                    StripDisplayContours(result);
                    return result;
                }
            }
            catch (Exception e)
            {
                Logger.GetExceptionMsg(e);
                return t;
            }
        }

    }
}
