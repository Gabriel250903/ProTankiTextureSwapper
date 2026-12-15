using System.IO;
using System.Windows.Media.Imaging;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services.Composers
{
    public class HammerShotComposer : BaseShotEffectComposer, IHammerShotComposer
    {
        private static CachedTextureData? _acrossGrayTemplate;
        private static CachedTextureData? _acrossAlphaTemplate;
        private static CachedTextureData? _alongGrayTemplate;
        private static CachedTextureData? _alongAlphaTemplate;
        private static CachedTextureData? _smokeGrayTemplate;
        private static CachedTextureData? _smokeAlphaTemplate;
        private static CachedTextureData? _pelletGrayTemplate;
        private static CachedTextureData? _sparkleGrayTemplate;

        public BitmapSource ComposePreview(HammerShotRenderOptions options)
        {
            EnsureTemplatesLoaded();

            (CachedTextureData? grayData, CachedTextureData? alphaData) = ResolveTemplates(
                "Hammer",
                "ShotAcross",
                _acrossGrayTemplate,
                _acrossAlphaTemplate,
                options,
                512,
                256
            );

            return grayData == null || alphaData == null
                ? CreateDefaultEmptyBitmap(256, 128)
                : ColorizePreview(grayData, alphaData, options);
        }

        public void SaveShotTara(
            HammerShotRenderOptions options,
            string outputPath,
            HammerShotComponent component
        )
        {
            EnsureTemplatesLoaded();

            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, string alphaFileName) = component switch
            {
                HammerShotComponent.ShotAcross => (
                    _acrossGrayTemplate,
                    _acrossAlphaTemplate,
                    "hammer_shot_across_alpha.jpg"
                ),
                HammerShotComponent.ShotAlong => (
                    _alongGrayTemplate,
                    _alongAlphaTemplate,
                    "hammer_shot_along_alpha.jpg"
                ),
                HammerShotComponent.Smoke => (_smokeGrayTemplate, _smokeAlphaTemplate, "hammer_smoke_alpha.jpg"),
                _ => (_acrossGrayTemplate, _acrossAlphaTemplate, "hammer_shot_across_alpha.jpg"),
            };

            (CachedTextureData? grayData, CachedTextureData? alphaData) = ResolveTemplates(
                "Hammer",
                component.ToString(),
                stockGray,
                stockAlpha,
                options
            );

            if (grayData == null)
            {
                throw new InvalidOperationException(
                    $"Template data for {component} is not loaded."
                );
            }

            string alphaPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Hammer",
                alphaFileName
            );

            if (!File.Exists(alphaPath))
            {
                throw new FileNotFoundException(
                    $"Alpha mask not found for {component}: {alphaPath}"
                );
            }

            SaveTaraWithOptionalCustomAlpha(outputPath, grayData, alphaData, alphaPath, options);
        }

        public void SaveShotImage(
            HammerShotRenderOptions options,
            string outputPath,
            HammerShotComponent component
        )
        {
            EnsureTemplatesLoaded();

            CachedTextureData? stockGray = component switch
            {
                HammerShotComponent.PelletTrail => _pelletGrayTemplate,
                HammerShotComponent.Sparkle => _sparkleGrayTemplate,
                _ => null,
            };

            (CachedTextureData? grayData, _) = ResolveTemplates(
                "Hammer",
                component.ToString(),
                stockGray,
                null,
                options
            );

            if (grayData == null)
            {
                throw new InvalidOperationException(
                    $"Template data for {component} is not loaded."
                );
            }

            BitmapSource colorBmp = ColorizeRgb(grayData, options);
            SaveImageFile(colorBmp, outputPath);
        }

        private static void EnsureTemplatesLoaded()
        {
            if (
                _acrossGrayTemplate != null
                && _alongGrayTemplate != null
                && _smokeGrayTemplate != null
            )
            {
                return;
            }

            string baseDir = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Hammer"
            );

            _acrossGrayTemplate ??= LoadTextureData(
                Path.Combine(baseDir, "hammer_shot_across_gray.png")
            );
            _acrossAlphaTemplate ??= LoadTextureData(
                Path.Combine(baseDir, "hammer_shot_across_alpha.jpg")
            );

            _alongGrayTemplate ??= LoadTextureData(
                Path.Combine(baseDir, "hammer_shot_along_gray.png")
            );
            _alongAlphaTemplate ??= LoadTextureData(
                Path.Combine(baseDir, "hammer_shot_along_alpha.jpg")
            );

            _smokeGrayTemplate ??= LoadTextureData(Path.Combine(baseDir, "hammer_smoke_gray.png"));
            _smokeAlphaTemplate ??= LoadTextureData(
                Path.Combine(baseDir, "hammer_smoke_alpha.jpg")
            );

            _pelletGrayTemplate ??= LoadTextureData(
                Path.Combine(baseDir, "hammer_pellet_trail_gray.png")
            );
            _sparkleGrayTemplate ??= LoadTextureData(
                Path.Combine(baseDir, "hammer_sparkle_gray.png")
            );
        }
    }
}
