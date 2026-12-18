using System;
using System.IO;
using System.Runtime.Serialization.Formatters.Binary;

namespace VM.Start.Common.Helper
{
    /// <summary>
    /// 对象深拷贝
    /// </summary>
    public static class CloneObject
    {
        /// <summary>
        /// 对象深拷贝
        /// </summary>
        /// <typeparam name="T">对象类型</typeparam>
        /// <param name="obj">对象</param>
        /// <returns>内存地址不同，数据相同的对象</returns>
        public static T DeepCopy<T>(T obj)
        {
            if (!typeof(T).IsSerializable)
                return default;

            if (obj == null)
                return default;

            object retval;
            using (MemoryStream ms = new MemoryStream())
            {
                BinaryFormatter bf = new BinaryFormatter();
                bf.Serialize(ms, obj);
                ms.Seek(0, SeekOrigin.Begin);
                retval = bf.Deserialize(ms);
            }

            return (T)retval;
        }
    }
    
    
}

