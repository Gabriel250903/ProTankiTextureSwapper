using System.IO;
using System.Windows.Media.Imaging;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services.Composers
{
    public class RicochetShotComposer : BaseShotEffectComposer, IRicochetShotComposer
    {
        private static CachedTextureData? _ballGrayTemplateData;
        private static CachedTextureData? _ballAlphaTemplateData;
        private static CachedTextureData? _bounceGrayTemplateData;
        private static CachedTextureData? _bounceAlphaTemplateData;
        private static CachedTextureData? _sparksGrayTemplateData;
        private static CachedTextureData? _sparksAlphaTemplateData;
        private static CachedTextureData? _muzzleFlashGrayTemplateData;
        private static CachedTextureData? _muzzleFlashAlphaTemplateData;
        private static CachedTextureData? _tailTrailGrayTemplateData;
        private static CachedTextureData? _tailTrailAlphaTemplateData;

        public BitmapSource ComposeBall(
            RicochetShotRenderOptions options,
            RicochetShotComponent component = RicochetShotComponent.Main
        )
        {
            EnsureBallTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, _) = GetTemplates(component);
            (CachedTextureData? grayTemplate, _) = ResolveTemplates(
                "Ricochet",
                component.ToString(),
                stockGray,
                stockAlpha,
                options
            );
            return grayTemplate == null
                ? CreateDefaultEmptyBitmap(256, 128)
                : ColorizeRgb(grayTemplate, options);
        }

        public BitmapSource ComposeBallPreview(
            RicochetShotRenderOptions options,
            RicochetShotComponent component = RicochetShotComponent.Main
        )
        {
            EnsureBallTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, _) = GetTemplates(component);
            (CachedTextureData? grayTemplate, CachedTextureData? alphaTemplate) = ResolveTemplates(
                "Ricochet",
                component.ToString(),
                stockGray,
                stockAlpha,
                options
            );
            return grayTemplate == null || alphaTemplate == null
                ? CreateDefaultEmptyBitmap(256, 128)
                : ColorizePreview(grayTemplate, alphaTemplate, options);
        }

        public void SaveBallTara(
            RicochetShotRenderOptions options,
            string outputPath,
            RicochetShotComponent component = RicochetShotComponent.Main
        )
        {
            EnsureBallTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, string alphaFileName) = GetTemplates(component);

            string alphaPath = Path.Combine(GetTexturesDirectory(), alphaFileName);

            if (!File.Exists(alphaPath))
            {
                throw new FileNotFoundException(
                    $"Ricochet {component} alpha mask not found.",
                    alphaPath
                );
            }

            (CachedTextureData? grayTemplate, CachedTextureData? alphaTemplate) = ResolveTemplates(
                "Ricochet",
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

        public void SaveImageAndAlpha(
            RicochetShotRenderOptions options,
            string imagePath,
            string alphaPath,
            RicochetShotComponent component
        )
        {
            EnsureBallTemplatesLoaded();
            (CachedTextureData? stockGray, CachedTextureData? stockAlpha, string alphaFileName) =
                GetTemplates(component);

            int fallbackW = component == RicochetShotComponent.TailTrail ? 512 : 128;
            int fallbackH = component == RicochetShotComponent.TailTrail ? 32 : 128;

            (CachedTextureData? grayTemplate, CachedTextureData? alphaTemplate) = ResolveTemplates(
                "Ricochet",
                component.ToString(),
                stockGray,
                stockAlpha,
                options,
                fallbackW,
                fallbackH
            );

            if (grayTemplate == null)
            {
                return;
            }

            BitmapSource tinted = ColorizeRgb(grayTemplate, options);
            SaveImageFile(tinted, imagePath, asPng: false, quality: 92);

            string stockAlphaPath = Path.Combine(GetTexturesDirectory(), alphaFileName);
            if (options.CustomEffectKey != "Original" && alphaTemplate != null)
            {
                File.WriteAllBytes(alphaPath, EncodeAlphaJpeg(alphaTemplate));
            }
            else if (File.Exists(stockAlphaPath))
            {
                File.Copy(stockAlphaPath, alphaPath, true);
            }
            else if (alphaTemplate != null)
            {
                File.WriteAllBytes(alphaPath, EncodeAlphaJpeg(alphaTemplate));
            }
        }

        private static (
            CachedTextureData? Gray,
            CachedTextureData? Alpha,
            string AlphaFileName
        ) GetTemplates(RicochetShotComponent component)
        {
            return component switch
            {
                RicochetShotComponent.Bounce => (
                    _bounceGrayTemplateData,
                    _bounceAlphaTemplateData,
                    "ricochet_bounce_alpha.jpg"
                ),
                RicochetShotComponent.Sparks => (
                    _sparksGrayTemplateData,
                    _sparksAlphaTemplateData,
                    "ricochet_sparks_alpha.jpg"
                ),
                RicochetShotComponent.MuzzleFlash => (
                    _muzzleFlashGrayTemplateData,
                    _muzzleFlashAlphaTemplateData,
                    "ricochet_muzzle_flash_alpha.jpg"
                ),
                RicochetShotComponent.TailTrail => (
                    _tailTrailGrayTemplateData,
                    _tailTrailAlphaTemplateData,
                    "ricochet_tail_trail_alpha.jpg"
                ),
                _ => (_ballGrayTemplateData, _ballAlphaTemplateData, "ricochet_ball_alpha.jpg"),
            };
        }

        private static void EnsureBallTemplatesLoaded()
        {
            if (
                _ballGrayTemplateData != null
                && _ballAlphaTemplateData != null
                && _bounceGrayTemplateData != null
                && _bounceAlphaTemplateData != null
                && _sparksGrayTemplateData != null
                && _sparksAlphaTemplateData != null
                && _muzzleFlashGrayTemplateData != null
                && _muzzleFlashAlphaTemplateData != null
                && _tailTrailGrayTemplateData != null
                && _tailTrailAlphaTemplateData != null
            )
            {
                return;
            }

            string dir = GetTexturesDirectory();

            string ballGrayPath = Path.Combine(dir, "ricochet_ball_gray.png");
            string ballAlphaPath = Path.Combine(dir, "ricochet_ball_alpha.jpg");
            string bounceGrayPath = Path.Combine(dir, "ricochet_bounce_gray.png");
            string bounceAlphaPath = Path.Combine(dir, "ricochet_bounce_alpha.jpg");
            string sparksGrayPath = Path.Combine(dir, "ricochet_sparks_gray.png");
            string sparksAlphaPath = Path.Combine(dir, "ricochet_sparks_alpha.jpg");
            string muzzleFlashGrayPath = Path.Combine(dir, "ricochet_muzzle_flash_gray.png");
            string muzzleFlashAlphaPath = Path.Combine(dir, "ricochet_muzzle_flash_alpha.jpg");
            string tailTrailGrayPath = Path.Combine(dir, "ricochet_tail_trail_gray.png");
            string tailTrailAlphaPath = Path.Combine(dir, "ricochet_tail_trail_alpha.jpg");

            if (File.Exists(ballGrayPath) && _ballGrayTemplateData == null)
            {
                _ballGrayTemplateData = LoadTextureData(ballGrayPath);
            }

            if (File.Exists(ballAlphaPath) && _ballAlphaTemplateData == null)
            {
                _ballAlphaTemplateData = LoadTextureData(ballAlphaPath);
            }

            if (File.Exists(bounceGrayPath) && _bounceGrayTemplateData == null)
            {
                _bounceGrayTemplateData = LoadTextureData(bounceGrayPath);
            }

            if (File.Exists(bounceAlphaPath) && _bounceAlphaTemplateData == null)
            {
                _bounceAlphaTemplateData = LoadTextureData(bounceAlphaPath);
            }

            if (File.Exists(sparksGrayPath) && _sparksGrayTemplateData == null)
            {
                _sparksGrayTemplateData = LoadTextureData(sparksGrayPath);
            }

            if (File.Exists(sparksAlphaPath) && _sparksAlphaTemplateData == null)
            {
                _sparksAlphaTemplateData = LoadTextureData(sparksAlphaPath);
            }

            if (File.Exists(muzzleFlashGrayPath) && _muzzleFlashGrayTemplateData == null)
            {
                _muzzleFlashGrayTemplateData = LoadTextureData(muzzleFlashGrayPath);
            }

            if (File.Exists(muzzleFlashAlphaPath) && _muzzleFlashAlphaTemplateData == null)
            {
                _muzzleFlashAlphaTemplateData = LoadTextureData(muzzleFlashAlphaPath);
            }

            if (File.Exists(tailTrailGrayPath) && _tailTrailGrayTemplateData == null)
            {
                _tailTrailGrayTemplateData = LoadTextureData(tailTrailGrayPath);
            }

            if (File.Exists(tailTrailAlphaPath) && _tailTrailAlphaTemplateData == null)
            {
                _tailTrailAlphaTemplateData = LoadTextureData(tailTrailAlphaPath);
            }
        }

        private static string GetTexturesDirectory()
        {
            string path = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Ricochet"
            );
            if (!Directory.Exists(path))
            {
                string alt = Path.Combine(
                    AppContext.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Ricochet"
                );
                if (Directory.Exists(alt))
                {
                    return alt;
                }

                string asmDir = Path.GetDirectoryName(
                    typeof(RicochetShotComposer).Assembly.Location
                ) ?? "";
                string asmPath = Path.Combine(
                    asmDir,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Ricochet"
                );
                if (Directory.Exists(asmPath))
                {
                    return asmPath;
                }
            }

            return path;
        }
    }
}
