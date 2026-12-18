using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;

namespace PCComm
{
    public static class SerialPortSettings
    {
        public static List<string> GetPortNames()
        {
            // Example: return a list of port names
            return SerialPort.GetPortNames().ToList();
        }

        public static List<int> GetBaudRates()
        {
            return new List<int>() { 4800, 9600, 19200, 38400, 115200 };
            // return new List<int> { 9600, 14400, 19200 };
        }

        public static List<string> GetParities()
        {
            return new List<string> { "None", "Odd", "Even","Mark","Space" };
        }

        public static List<int> GetDataBits()
        {
            return new List<int> { 7, 8 };
        }

        public static List<string> GetStopBits()
        {
            return new List<string> { "1", "1.5", "2" };
        }
    }
}