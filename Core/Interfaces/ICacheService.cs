namespace TextureSwapper.Core.Interfaces
{
    public interface ICacheService
    {
        bool IsGameRunning();
        bool IsCacheFileLocked(string cachePath);
        bool IsHtml5ClientDetected();
    }
}
