using System.IO;
using Mono.CSharp;

namespace VM.Start.Common.Helper
{
    public static class FilePaths
    {
        private static readonly string ConfigDirectory = Directory.GetCurrentDirectory() + "\\ConfigFile\\";
        private static readonly string RecipeDirectory = Directory.GetCurrentDirectory() + "\\Recipe\\";
        private static readonly string HelpDirectory = Directory.GetCurrentDirectory() + "\\Help\\";

        public static string ConfigFilePath =>EnsureDirectoryExists(ConfigDirectory);
        
        public static string RecipePath=> EnsureDirectoryExists(RecipeDirectory);

        public static string HelpDecomentPath => EnsureDirectoryExists(HelpDirectory);

        private static string GetConfigFilePath(string fileName) => Path.Combine(ConfigDirectory, fileName);

        public static string SystemConfig => EnsureFileExists(GetConfigFilePath("SystemConfig.json"));

        public static string UserConfig => EnsureFileExists(GetConfigFilePath("UserConfig.xml"));

        public static string MotionConfig => EnsureFileExists(GetConfigFilePath("MotionConfig.conf"));

        public static string DefultSoftwareIcon => GetConfigFilePath("Logo.png");

        public static string Regions => EnsureFileExists(GetConfigFilePath("Regions.xml"));

        public static string DockLayout => EnsureFileExists(GetConfigFilePath("DockLayout.config"));

        public static string DefaultDockLayout => EnsureFileExists(GetConfigFilePath("DefaultDockLayout.config"));

        public static string UIDesignTemplateFilePath => EnsureFileExists(GetConfigFilePath("UIDesignTemplate.xaml"));

        public static string UIDesignHomeFilePath => EnsureFileExists(GetConfigFilePath("UIDesignMainView.xaml"));

        private static string EnsureDirectoryExists(string path)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }

            return path;
        }

        private static string EnsureFileExists(string filePath)
        {
            if (!File.Exists(filePath))
            {
                File.Create(filePath).Close();
            }
            return filePath;
        }
    }
}