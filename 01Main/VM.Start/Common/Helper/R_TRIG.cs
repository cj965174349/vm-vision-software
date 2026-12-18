namespace VM.Start.Common.Helper
{
    public class R_TRIG
    {
        public bool Input;
        public bool Q;
        private bool flag = false;
        public void Update(bool input)
        {
            Input = input;
            if (Input == false)
            {
                Q = false;
                flag = false;
            }
            else
            {
                Q = flag == false;
                flag = true;
            }
        }
    }
}
