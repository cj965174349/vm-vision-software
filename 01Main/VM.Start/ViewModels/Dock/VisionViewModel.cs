namespace VM.Start.ViewModels.Dock
{
    public class VisionViewModel
    {
        #region Singleton
        private static readonly VisionViewModel _instance = new VisionViewModel();
        private VisionViewModel()
        {
        }
        public static VisionViewModel Ins => _instance;

        #endregion

    }
}
