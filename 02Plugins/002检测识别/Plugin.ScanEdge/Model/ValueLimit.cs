using System;
using VM.Start.Common.Helper;

namespace Plugin.ScanEdge.Model
{
    [Serializable]
    public class ValueLimit
    {
        public string Name { get; set; }
        public double Max { get; set; }
        public double Min { get; set; }
    }
    
    [Serializable]
    // 筛选条件
    public class SortModel : NotifyPropertyBase
    {
        // 注意：字段名不要改。该类随方案一起序列化（BinaryFormatter 按字段名匹配），
        // 改字段名会让现场已有配方里的排序参数读不回来。
        // 界面刷新不走属性通知，而是由 ScanEdgeViewModel 直接替换 SortModels 的元素。
        public string Property { get; set; } = "X";
        // 排序方式 1:升序 ASC 2:降序 DESC  默认升序
        public string SortMode { get; set; } = "DESC";

        private double tolerance = 1;
        // 容差
        public double Tolerance
        {
            get
            {
                if (tolerance > 0) return tolerance;
                return 1;
            }
            set
            {
                if (value > 0)
                    tolerance = value;
                else
                    tolerance = 1;
            }
        }
    }
}