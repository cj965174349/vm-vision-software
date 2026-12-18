using System;
using System.IO;
using System.Text;

namespace VM.Start.Common
{
    /// <summary>数据存储</summary>
    public class Csv
    {
        /// <summary>
        /// 保存CSV
        /// </summary>
        /// <param name="FullPath">路径</param>
        /// <param name="FileName">名称</param>
        /// <param name="date">时间</param>
        /// <param name="dataRow">标题行</param>
        /// <param name="dataCol">内容列</param>
        /// <returns></returns>
        public static bool Save(string FullPath, string FileName, string dataRow, string dataCol)
        {
            try
            {
                FileStream mFileStream;
                StreamWriter mStreamWriter;
                string date = DateTime.Now.ToString("yyyy-MM-d");
                if (!Directory.Exists(FullPath))
                {
                    Directory.CreateDirectory(FullPath); //在指定路径中创建所有目录。 ////DateTime.Now.ToString("yyyyMMddHHmmss");
                }

                string name = Path.GetFileNameWithoutExtension(FullPath + "\\" + FileName); //返回不具有扩展名的指定路径字符串的文件名。
                string path = FullPath + "\\" + date + " " + name + ".csv";
                if (!File.Exists(path))
                {
                    using (File.Create(path))
                    {
                    } //在指定路径中创建文件。

                    mFileStream = new FileStream(path, FileMode.Append);
                    mStreamWriter = new StreamWriter(mFileStream, Encoding.UTF8);
                    mStreamWriter.WriteLine(dataRow);
                    mStreamWriter.WriteLine(dataCol);
                    mStreamWriter.Flush();
                    mStreamWriter.Close();
                    mFileStream.Close();
                }
                else
                {
                    mFileStream = new FileStream(path, FileMode.Append);
                    mStreamWriter = new StreamWriter(mFileStream, Encoding.UTF8);
                    mStreamWriter.WriteLine(dataCol);
                    mStreamWriter.Flush();
                    mStreamWriter.Close();
                    mFileStream.Close();
                }
            }
            catch
            {
                return false;
            }

            return true;
        }
    }
}