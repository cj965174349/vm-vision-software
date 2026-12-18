using System;
using System.Linq;
using System.Reflection;
using Apps.Communication.Core.Address;

class ModbusAreaTest
{
    static int failed = 0;

    static void Check(string name, object actual, object expect)
    {
        bool ok = object.Equals(actual, expect);
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  -> " + actual + (ok ? "" : " (expect " + expect + ")"));
        if (!ok) failed++;
    }

    static void Main()
    {
        // 1. 地址富格式解析：x=4; 前缀必须把功能码改成 04（输入寄存器）
        var plain = new ModbusAddress("25000", 1, 3);
        Check("普通地址 25000 默认功能码=03", plain.Function, 3);

        var inputReg = new ModbusAddress("x=4;25000", 1, 3);
        Check("x=4;25000 功能码=04", inputReg.Function, 4);
        Check("x=4;25000 地址仍是 25000", (int)inputReg.Address, 25000);
        Check("地址字段是 ushort，25000 在范围内", ushort.MaxValue >= 25000, true);

        var coil = new ModbusAddress("x=1;100", 1, 15);
        Check("x=1;100 功能码=01", coil.Function, 1);

        var discrete = new ModbusAddress("x=2;100", 1, 2);
        Check("x=2;100 功能码=02", discrete.Function, 2);

        // 2. 站点隔离：x= 前缀不应把站号改掉
        var withStation = new ModbusAddress("s=2;x=4;25000", 1, 3);
        Check("s=2;x=4;25000 站号=2", withStation.Station, 2);
        Check("s=2;x=4;25000 功能码=04", withStation.Function, 4);

        // 3. 反射检查 VmModbusTcp 上是否真的有 4 参重载（插件调用的就是它）
        var asm = Assembly.LoadFrom(AppDomain.CurrentDomain.BaseDirectory + "VM.Start.exe");
        var t = asm.GetType("VM.Start.Communication.PLC.Impl.VmModbusTcp");
        if (t == null)
        {
            Console.WriteLine("FAIL 找不到 VmModbusTcp");
            failed++;
        }
        else
        {
            var areaType = asm.GetType("Communination.PLC.PlcRegisterArea");
            Check("PlcRegisterArea 枚举已导出", areaType != null, true);
            if (areaType != null)
            {
                Check("Coil=1", (int)Enum.Parse(areaType, "Coil"), 1);
                Check("DiscreteInput=2", (int)Enum.Parse(areaType, "DiscreteInput"), 2);
                Check("HoldingRegister=3", (int)Enum.Parse(areaType, "HoldingRegister"), 3);
                Check("InputRegister=4", (int)Enum.Parse(areaType, "InputRegister"), 4);
            }

            var r4 = t.GetMethods().Where(m => m.Name == "Read" && m.GetParameters().Length == 4).ToList();
            var w4 = t.GetMethods().Where(m => m.Name == "Write" && m.GetParameters().Length == 4).ToList();
            var r3 = t.GetMethods().Where(m => m.Name == "Read" && m.GetParameters().Length == 3).ToList();
            Check("VmModbusTcp.Read 有 4 参重载", r4.Count, 1);
            Check("VmModbusTcp.Write 有 4 参重载", w4.Count, 1);
            Check("旧 3 参 Read 仍保留（老配方兼容）", r3.Count, 1);
            if (r4.Count == 1)
            {
                var ps = r4[0].GetParameters();
                Check("Read 第4参类型 = PlcRegisterArea", ps[3].ParameterType.Name, "PlcRegisterArea");
            }
            if (w4.Count == 1)
            {
                var ps = w4[0].GetParameters();
                Check("Write 第4参类型 = PlcRegisterArea", ps[3].ParameterType.Name, "PlcRegisterArea");
            }
        }

        Console.WriteLine();
        Console.WriteLine(failed == 0 ? "ALL PASS" : (failed + " FAILED"));
    }
}
