using HalconDotNet;

public class Hommat2DReader //GetCenter方法中调用，读取标定文件中的信息
{
    public HTuple Hommat2DTrans { get; private set; } //定义Halcon矩阵，并给予属性

    /// <summary>
    /// 标定模板的X像素坐标
    /// </summary>
    public double TemplateX { get; private set; }

    /// <summary>
    /// 标定模板的Y像素坐标
    /// </summary>

    public double TemplateY { get; private set; }

    /// <summary>
    /// 标定模板的X物理坐标
    /// </summary>
    public double TemplateRealX { get; private set; }

    /// <summary>
    /// 标定模板的Y物理坐标
    /// </summary>
    public double TemplateRealY { get; private set; }

    /// <summary>
    /// 旋转中心的X坐标
    /// </summary>
    public double CenterX { get; private set; }

    /// <summary>
    /// 旋转中心的Y坐标
    /// </summary>
    public double CenterY { get; private set; }

    /// <summary>
    /// 旋转中心的X物理坐标
    /// </summary>
    public double CenterRealX { get; private set; }

    /// <summary>
    /// 旋转中的Y物理坐标
    /// </summary>

    public double CenterRealY { get; private set; }

    public string GetVariablesString() //返回5个数值、变换矩阵关系、中心坐标X、Y
    {
        // Construct a string with the values of the internal variables
        return
            $"Hommat2DTrans: {Hommat2DTrans}\n" +
            $"CenterX: {CenterX}\n" +
            $"CenterY: {CenterY}\n" +
            $"TemplateRealX: {TemplateRealX}\n" +
            $"TemplateRealY: {TemplateRealY}";
    }

    public bool ReadHommat2DFromFile(string fileName) //读取标定文件信息
    {
        // Initialize HTuple to null
        HTuple hTuple = null;

        // Read the tuple from the file
        HOperatorSet.ReadTuple(fileName, out hTuple); //确认标定文件中的数组

        // Check if the tuple is null or has less than 1 element
        if (hTuple == null || hTuple.Length < 1)
        {
            return false;
        }

        // Process the tuple based on its length
        if (hTuple.Length > 1)
        {
            // Select a range of elements from the tuple
            HTuple n;
            HOperatorSet.TupleSelectRange(hTuple, 0, 5, out n); //Halcon中的TupleSelectRange方法，读取hTuple，从第0到第5的内容存放到n中
            Hommat2DTrans = n;

            // Extract the specific values from the tuple
            TemplateRealX = hTuple[hTuple.Length - 4].D; //标定文件中的X关系
            TemplateRealY = hTuple[hTuple.Length - 3].D; //标定文件中的Y坐标
            CenterX = hTuple[hTuple.Length - 2].D; //标定文件中的旋转中心X坐标
            CenterY = hTuple[hTuple.Length - 1].D; //标定文件中的旋转中心Y坐标

            HOperatorSet.AffineTransPoint2d(Hommat2DTrans, CenterY, CenterX, out var hCenterRealY,
                out var hCenterRealX);
            //旋转中心坐标
            CenterRealY = hCenterRealY.D;
            CenterRealX = hCenterRealX.D;
            HOperatorSet.HomMat2dInvert(Hommat2DTrans, out var hommat2DTransInvert);
            HOperatorSet.AffineTransPoint2d(hommat2DTransInvert, TemplateRealY, TemplateRealX, out var hTemplateY,
                out var hTemplateX);
            //模板坐标
            TemplateY = hTemplateY.D;
            TemplateX = hTemplateX.D;
        }
        else
        {
            // If the tuple has only one element, assign it to Hommat2DTrans
            Hommat2DTrans = hTuple[0];
        }

        return true; // Successfully read and processed the file
    }
}