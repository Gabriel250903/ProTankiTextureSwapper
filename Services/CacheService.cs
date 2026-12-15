using System.IO;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Helpers.Utilities;

namespace TextureSwapper.Services
{
    public class CacheService : ICacheService
    {
        public bool IsGameRunning()
        {
            return FileHelper.IsGameRunning();
        }

        public bool IsCacheFileLocked(string cachePath)
        {
            return FileHelper.IsCacheFileLocked(cachePath);
        }

        public bool IsHtml5ClientDetected()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string roamingDir = Path.Combine(appData, Constants.Html5AppDataDir);
            string localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData
            );
            string installDir = Path.Combine(localAppData, Constants.Html5LocalInstallSubPath);
            return Directory.Exists(roamingDir) || Directory.Exists(installDir);
        }
    }
}
