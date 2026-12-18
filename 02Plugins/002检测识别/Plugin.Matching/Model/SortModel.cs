using System;
using VM.Start.Common.Helper;

namespace Plugin.Matching.Model
{
    [Serializable]
    // 筛选条件
    public class SortModel : NotifyPropertyBase
    {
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


