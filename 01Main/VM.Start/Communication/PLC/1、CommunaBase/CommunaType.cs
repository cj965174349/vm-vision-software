using System;

namespace Communination.PLC
{
    /// <summary>
    /// 通讯类型
    /// </summary>
    [Serializable]
    public enum CommunaType
    {
        None,
        ModbusRtu,
        ModbusTcp,
    }

    /// <summary>
    /// 数据格式
    /// </summary>
    [Serializable]
    public enum DataFormat
    {
        ABCD,
        BADC,
        CDAB,
        DCBA
    }

    /// <summary>
    /// 变量数据类型
    /// </summary>
    [Serializable]
    public enum VarType
    {
        Bit,
        Int16,
        Int32,
        Int64,
        Float,
        Double,
    }

    /// <summary>
    /// Modbus 寄存器区域。数值刻意与功能码一致，方便直接下发；
    /// 0 表示「未设置」——老配方没有这个字段，读进来是 0，运行时要按 3x 保持寄存器处理，
    /// 否则升级后所有老配方都会莫名其妙跑去读线圈区。
    /// </summary>
    [Serializable]
    public enum PlcRegisterArea
    {
        /// <summary>0x 线圈区（读 01 / 写 05、15）</summary>
        Coil = 1,

        /// <summary>1x 离散输入区（读 02，只读）</summary>
        DiscreteInput = 2,

        /// <summary>3x 保持寄存器区（读 03 / 写 06、16），默认</summary>
        HoldingRegister = 3,

        /// <summary>4x 输入寄存器区（读 04，只读）</summary>
        InputRegister = 4,
    }
}
