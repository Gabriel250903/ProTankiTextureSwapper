using Serilog;
using System.IO;

namespace TextureSwapper.Core.Models
{
    public class InGamePaintModel
    {
        public string Name { get; set; } = string.Empty;
        public string TargetUrl { get; set; } = string.Empty;
        public string PreviewImage { get; set; } = string.Empty;
        public long? PreviewResourceId { get; set; }
        public string PreviewTargetUrl { get; set; } = string.Empty;

        private bool _previewCacheValid;

        public Uri? FullPreviewPath
        {
            get
            {
                if (_previewCacheValid)
                {
                    return field;
                }

                field = ResolveFullPreviewPath();
                _previewCacheValid = true;
                return field;
            }
        }

        private Uri? ResolveFullPreviewPath()
        {
            if (string.IsNullOrEmpty(PreviewImage))
            {
                return null;
            }

            try
            {
                string fullPath = Path.GetFullPath(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, PreviewImage)
                );
                if (File.Exists(fullPath))
                {
                    return new Uri(fullPath);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, $"Failed to resolve full preview path for paint: {Name}");
            }
            return null;
        }

        public void NotifyPreviewChanged()
        {
            _previewCacheValid = false;
        }
    }
}
