using System.Buffers;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;

namespace TextureSwapper.Services.Composers
{
    public class IsidaShotComposer : BaseShotEffectComposer, IIsidaShotComposer
    {
        private static CachedTextureData? _beamGrayTemplate;
        private static CachedTextureData? _damageBeamAlphaTemplate;
        private static CachedTextureData? _healBeamAlphaTemplate;

        private static CachedTextureData? _ballGrayTemplate;
        private static CachedTextureData? _ballAlphaTemplate;

        private static CachedTextureData? _impactGrayTemplate;
        private static CachedTextureData? _impactAlphaTemplate;

        private static CachedTextureData? _flareGrayTemplate;
        private static CachedTextureData? _flareAlphaTemplate;

        private static CachedTextureData? _healShaftGrayTemplate;
        private static CachedTextureData? _healShaftAlphaTemplate;

        public BitmapSource ComposeColorBitmap(
            IsidaShotRenderOptions options,
            IsidaShotComponent component
        )
        {
            EnsureTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, _) = GetTemplates(component);
            (CachedTextureData? grayTemplate, _) = ResolveTemplates(
                "Isida",
                component.ToString(),
                stockGray,
                stockAlpha,
                options
            );
            return grayTemplate == null
                ? CreateDefaultEmptyBitmap(256, 128)
                : ColorizeRgb(grayTemplate, options);
        }

        public BitmapSource ComposePreview(
            IsidaShotRenderOptions options,
            IsidaShotComponent component
        )
        {
            EnsureTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, _) = GetTemplates(component);
            (CachedTextureData? grayTemplate, CachedTextureData? alphaTemplate) = ResolveTemplates(
                "Isida",
                component.ToString(),
                stockGray,
                stockAlpha,
                options
            );
            return grayTemplate == null || alphaTemplate == null
                ? CreateDefaultEmptyBitmap(256, 128)
                : ColorizePreview(grayTemplate, alphaTemplate, options);
        }

        public void SaveTara(
            IsidaShotRenderOptions options,
            string outputPath,
            IsidaShotComponent component
        )
        {
            EnsureTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, string alphaFileName) = GetTemplates(component);

            string alphaPath = Path.Combine(GetTexturesDirectory(), alphaFileName);
            if (!File.Exists(alphaPath))
            {
                throw new FileNotFoundException(
                    $"Isida {component} alpha mask not found.",
                    alphaPath
                );
            }

            (CachedTextureData? grayTemplate, CachedTextureData? alphaTemplate) = ResolveTemplates(
                "Isida",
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
            IsidaShotRenderOptions options,
            string outputPath,
            IsidaShotComponent component
        )
        {
            BitmapSource colorBmp = ComposeColorBitmap(options, component);
            SaveImageFile(colorBmp, outputPath);
        }

        private static (
            CachedTextureData? gray,
            CachedTextureData? alpha,
            string alphaFileName
        ) GetTemplates(IsidaShotComponent component)
        {
            return component switch
            {
                IsidaShotComponent.DamageBeam => (
                    _beamGrayTemplate,
                    _damageBeamAlphaTemplate,
                    "isida_damage_beam_alpha.jpg"
                ),
                IsidaShotComponent.DamageBall => (
                    _ballGrayTemplate,
                    _ballAlphaTemplate,
                    "isida_ball_alpha.jpg"
                ),
                IsidaShotComponent.DamageImpact => (
                    _impactGrayTemplate,
                    _impactAlphaTemplate,
                    "isida_impact_alpha.jpg"
                ),
                IsidaShotComponent.DamageFlare => (
                    _flareGrayTemplate,
                    _flareAlphaTemplate,
                    "isida_flare_alpha.jpg"
                ),
                IsidaShotComponent.HealBeam => (
                    _beamGrayTemplate,
                    _healBeamAlphaTemplate,
                    "isida_heal_beam_alpha.jpg"
                ),
                IsidaShotComponent.HealBall => (
                    _ballGrayTemplate,
                    _ballAlphaTemplate,
                    "isida_ball_alpha.jpg"
                ),
                IsidaShotComponent.HealShaft => (
                    _healShaftGrayTemplate,
                    _healShaftAlphaTemplate,
                    "isida_heal_shaft_alpha.jpg"
                ),
                _ => (_beamGrayTemplate, _damageBeamAlphaTemplate, "isida_damage_beam_alpha.jpg"),
            };
        }

        private static void EnsureTemplatesLoaded()
        {
            if (_beamGrayTemplate != null)
            {
                return;
            }

            string baseDir = GetTexturesDirectory();

            _beamGrayTemplate = LoadTextureData(Path.Combine(baseDir, "isida_gray.png"));
            _damageBeamAlphaTemplate = LoadTextureData(
                Path.Combine(baseDir, "isida_damage_beam_alpha.jpg")
            );
            _healBeamAlphaTemplate = LoadTextureData(
                Path.Combine(baseDir, "isida_heal_beam_alpha.jpg")
            );

            _ballGrayTemplate = LoadTextureData(Path.Combine(baseDir, "isida_ball_gray.png"));
            _ballAlphaTemplate = LoadTextureData(Path.Combine(baseDir, "isida_ball_alpha.jpg"));

            _impactGrayTemplate = LoadTextureData(Path.Combine(baseDir, "isida_impact_gray.png"));
            _impactAlphaTemplate = LoadTextureData(Path.Combine(baseDir, "isida_impact_alpha.jpg"));

            _flareGrayTemplate = LoadTextureData(Path.Combine(baseDir, "isida_flare_gray.png"));
            _flareAlphaTemplate = LoadTextureData(Path.Combine(baseDir, "isida_flare_alpha.jpg"));

            _healShaftGrayTemplate = LoadTextureData(
                Path.Combine(baseDir, "isida_heal_shaft_gray.png")
            );
            _healShaftAlphaTemplate = LoadTextureData(
                Path.Combine(baseDir, "isida_heal_shaft_alpha.jpg")
            );
        }

        private static string GetTexturesDirectory()
        {
            string path = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Isida"
            );
            if (!Directory.Exists(path))
            {
                string alt = Path.Combine(
                    AppContext.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Isida"
                );
                if (Directory.Exists(alt))
                {
                    return alt;
                }

                string asmDir = Path.GetDirectoryName(typeof(IsidaShotComposer).Assembly.Location)
                    ?? "";
                string asmPath = Path.Combine(
                    asmDir,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Isida"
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
                    "Isida"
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
