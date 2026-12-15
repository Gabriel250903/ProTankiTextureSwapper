using System.Buffers;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;

namespace TextureSwapper.Services.Composers
{
    public class SmokyShotComposer : BaseShotEffectComposer, ISmokyShotComposer
    {
        private static CachedTextureData? _flashGrayTemplate;
        private static CachedTextureData? _flashAlphaTemplate;

        private static CachedTextureData? _crit1GrayTemplate;
        private static CachedTextureData? _crit1AlphaTemplate;

        private static CachedTextureData? _crit2GrayTemplate;
        private static CachedTextureData? _crit2AlphaTemplate;

        private static CachedTextureData? _crit3GrayTemplate;
        private static CachedTextureData? _crit3AlphaTemplate;

        private static CachedTextureData? _bulletGrayTemplate;
        private static CachedTextureData? _bulletAlphaTemplate;

        private static CachedTextureData? _glowGrayTemplate;
        private static CachedTextureData? _glowAlphaTemplate;

        public BitmapSource ComposeColorBitmap(
            SmokyShotRenderOptions options,
            SmokyShotComponent component
        )
        {
            EnsureTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, _) = GetTemplates(component);
            (CachedTextureData? grayTemplate, _) = ResolveTemplates(
                "Smoky",
                component.ToString(),
                stockGray,
                stockAlpha,
                options
            );
            return grayTemplate == null
                ? CreateDefaultEmptyBitmap(256, 256)
                : ColorizeRgb(grayTemplate, options);
        }

        public BitmapSource ComposePreview(
            SmokyShotRenderOptions options,
            SmokyShotComponent component
        )
        {
            EnsureTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, _) = GetTemplates(component);
            (CachedTextureData? grayTemplate, CachedTextureData? alphaTemplate) = ResolveTemplates(
                "Smoky",
                component.ToString(),
                stockGray,
                stockAlpha,
                options
            );
            return grayTemplate == null || alphaTemplate == null
                ? CreateDefaultEmptyBitmap(256, 256)
                : ColorizePreview(grayTemplate, alphaTemplate, options);
        }

        public void SaveTara(
            SmokyShotRenderOptions options,
            string outputPath,
            SmokyShotComponent component
        )
        {
            EnsureTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, string alphaFileName) = GetTemplates(component);

            string alphaPath = Path.Combine(GetTexturesDirectory(), alphaFileName);
            if (!File.Exists(alphaPath))
            {
                throw new FileNotFoundException(
                    $"Smoky {component} alpha mask not found.",
                    alphaPath
                );
            }

            (CachedTextureData? grayTemplate, CachedTextureData? alphaTemplate) = ResolveTemplates(
                "Smoky",
                component.ToString(),
                stockGray,
                stockAlpha,
                options
            );
            if (grayTemplate == null)
            {
                return;
            }

            SaveTaraWithOptionalCustomAlpha(outputPath, grayTemplate, alphaTemplate, alphaPath, options);
        }

        public void SaveImage(
            SmokyShotRenderOptions options,
            string outputPath,
            SmokyShotComponent component
        )
        {
            BitmapSource colorBmp = ComposeColorBitmap(options, component);
            SaveImageFile(colorBmp, outputPath);
        }

        private static (
            CachedTextureData? gray,
            CachedTextureData? alpha,
            string alphaFileName
        ) GetTemplates(SmokyShotComponent component)
        {
            return component switch
            {
                SmokyShotComponent.MuzzleFlash => (
                    _flashGrayTemplate,
                    _flashAlphaTemplate,
                    "smoky_flash_alpha.jpg"
                ),
                SmokyShotComponent.CriticalHit1 => (
                    _crit1GrayTemplate,
                    _crit1AlphaTemplate,
                    "smoky_crit1_alpha.jpg"
                ),
                SmokyShotComponent.CriticalHit2 => (
                    _crit2GrayTemplate,
                    _crit2AlphaTemplate,
                    "smoky_crit2_alpha.jpg"
                ),
                SmokyShotComponent.CriticalHit3 => (
                    _crit3GrayTemplate,
                    _crit3AlphaTemplate,
                    "smoky_crit3_alpha.jpg"
                ),
                SmokyShotComponent.Bullet => (
                    _bulletGrayTemplate,
                    _bulletAlphaTemplate,
                    "smoky_bullet_alpha.jpg"
                ),
                SmokyShotComponent.Glow => (
                    _glowGrayTemplate,
                    _glowAlphaTemplate,
                    "smoky_glow_alpha.jpg"
                ),
                _ => (_flashGrayTemplate, _flashAlphaTemplate, "smoky_flash_alpha.jpg"),
            };
        }

        private static void EnsureTemplatesLoaded()
        {
            if (_flashGrayTemplate != null)
            {
                return;
            }

            string baseDir = GetTexturesDirectory();

            _flashGrayTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_flash_gray.png"));
            _flashAlphaTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_flash_alpha.jpg"));

            _crit1GrayTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_crit1_gray.png"));
            _crit1AlphaTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_crit1_alpha.jpg"));

            _crit2GrayTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_crit2_gray.png"));
            _crit2AlphaTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_crit2_alpha.jpg"));

            _crit3GrayTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_crit3_gray.png"));
            _crit3AlphaTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_crit3_alpha.jpg"));

            _bulletGrayTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_bullet_gray.png"));
            _bulletAlphaTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_bullet_alpha.jpg"));

            _glowGrayTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_glow_gray.png"));
            _glowAlphaTemplate = LoadTextureData(Path.Combine(baseDir, "smoky_glow_alpha.jpg"));
        }

        private static string GetTexturesDirectory()
        {
            string path = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Smoky"
            );
            if (!Directory.Exists(path))
            {
                string alt = Path.Combine(
                    AppContext.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Smoky"
                );
                if (Directory.Exists(alt))
                {
                    return alt;
                }

                string asmDir = Path.GetDirectoryName(typeof(SmokyShotComposer).Assembly.Location)
                    ?? "";
                string asmPath = Path.Combine(
                    asmDir,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Smoky"
                );
                if (Directory.Exists(asmPath))
                {
                    return asmPath;
                }

                string cwdPath = Path.Combine(
                    Directory.GetCurrentDirectory(),
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Smoky"
                );
                if (Directory.Exists(cwdPath))
                {
                    return cwdPath;
                }
            }

            return path;
        }
    }
}
