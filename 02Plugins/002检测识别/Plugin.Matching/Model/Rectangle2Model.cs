using VM.Start.Common.Helper;
using VM.Start.Models;

namespace Plugin.Matching.Model
{
    public class Rectangle2Model : NotifyPropertyBase
    {
        private LinkVarModel<double> x = new LinkVarModel<double>();
        public LinkVarModel<double> X
        {
            get => x ?? (x = new LinkVarModel<double>());
            set => Set(ref x, value);
        }

        private LinkVarModel<double> y = new LinkVarModel<double>();
        public LinkVarModel<double> Y
        {
            get
            {
                if (y == null) y = new LinkVarModel<double>();
                return y;
            }
            set => Set(ref y, value);
        }

        private LinkVarModel<double> width = new LinkVarModel<double>();
        public LinkVarModel<double> Width
        {
            get
            {
                if (width == null) width = new LinkVarModel<double>();
                return width;
            }
            set => Set(ref width, value);
        }

        private LinkVarModel<double> height = new LinkVarModel<double>();
        public LinkVarModel<double> Height
        {
            get
            {
                if (height == null) height = new LinkVarModel<double>();
                return height;
            }
            set => Set(ref height, value);
        }

        private LinkVarModel<double> phi = new LinkVarModel<double>();

        public LinkVarModel<double> Phi
        {
            get
            {
                if (phi == null) phi = new LinkVarModel<double>();
                return phi;
            }
            set => Set(ref phi, value);
        }

      

        public Rectangle2Model()
        {
            X = new LinkVarModel<double>();
            Y = new LinkVarModel<double>();
            Width = new LinkVarModel<double>();
            Height = new LinkVarModel<double>();
            X.Value = 0;
            Y.Value = 0;
        }
    }

}
