using System;
using System.Xml.Serialization;
namespace VM.Halcon.Config
{
    [Serializable]
    public class CircularArc
    {
        private double _row;
        private double _column;
        private double _radius;
        private double _startPhi;
        private double _extentPhi;
      
        //private string _direct;
        [XmlElement(ElementName = "Row")]
        public double Row
        {
            get => this._row;
            set => this._row = value;
        }

        [XmlElement(ElementName = "Column")]
        public double Column
        {
            get => this._column;
            set => this._column = value;
        }
        [XmlElement(ElementName = "Radius")]
        public double Radius
        {
            get => this._radius;
            set => this._radius = value;
        }

        [XmlElement(ElementName = "startPhi")]
        public double StartPhi
        {
            get => this._startPhi;
            set => this._startPhi = value;
        }

        [XmlElement(ElementName = "ExtentPhi")]
        public double ExtentPhi
        {
            get => this._extentPhi;
            set => this._extentPhi = value;
        }

        private string color = "yellow";
        [XmlElement(ElementName = "Color")]
        public string Color
        {
            get => this.color;
            set => this.color = value;
        }

        private string _direct = "positive";
        [XmlElement(ElementName = "Direct")]
        public string Direct
        {
            get => this._direct;
            set => this._direct = value;
        }
     
        public CircularArc()
        {

        }

        public CircularArc(double row, double column, double radius, double startPhi, double extentPhi)
        {
            this._row = row;
            this._column = column;
            this._radius = radius;
            this._startPhi = startPhi;
            this._extentPhi = extentPhi;
        }
        public CircularArc(double row, double column, double radius, double startPhi, double extentPhi, string direct)
        {
            this._row = row;
            this._column = column;
            this._radius = radius;
            this._startPhi = startPhi;
            this._extentPhi = extentPhi;
            this._direct = direct;
        }
    }
}
