using System.IO;
using System.Windows.Media.Imaging;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services.Composers
{
    public class TwinsShotComposer : BaseShotEffectComposer, ITwinsShotComposer
    {
        private static CachedTextureData? _mainGrayTemplateData;
        private static CachedTextureData? _mainAlphaTemplateData;
        private static CachedTextureData? _endGrayTemplateData;
        private static CachedTextureData? _endAlphaTemplateData;

        public BitmapSource ComposeBallPreview(TwinsShotRenderOptions options, bool isMain)
        {
            EnsureTemplatesLoaded();

            (CachedTextureData? grayData, CachedTextureData? alphaData) = ResolveTemplates(
                "Twins",
                isMain ? "Main" : "End",
                isMain ? _mainGrayTemplateData : _endGrayTemplateData,
                isMain ? _mainAlphaTemplateData : _endAlphaTemplateData,
                options,
                isMain ? 1024 : 512,
                isMain ? 1024 : 512
            );

            return grayData == null || alphaData == null
                ? CreateDefaultEmptyBitmap(256, 128)
                : ColorizePreview(grayData, alphaData, options);
        }

        public void SaveBallTara(TwinsShotRenderOptions options, string outputPath, bool isMain)
        {
            EnsureTemplatesLoaded();
            string alphaName = isMain ? "twins_main_alpha.jpg" : "twins_end_alpha.jpg";
            string alphaPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Twins",
                alphaName
            );

            if (!File.Exists(alphaPath))
            {
                throw new FileNotFoundException("Twins ball alpha mask not found.", alphaPath);
            }

            (CachedTextureData? grayData, CachedTextureData? alphaData) = ResolveTemplates(
                "Twins",
                isMain ? "Main" : "End",
                isMain ? _mainGrayTemplateData : _endGrayTemplateData,
                isMain ? _mainAlphaTemplateData : _endAlphaTemplateData,
                options,
                isMain ? 1024 : 512,
                isMain ? 1024 : 512
            );

            if (grayData == null)
            {
                return;
            }

            SaveTaraWithOptionalCustomAlpha(outputPath, grayData, alphaData, alphaPath, options);
        }

        private static void EnsureTemplatesLoaded()
        {
            if (
                _mainGrayTemplateData != null
                && _mainAlphaTemplateData != null
                && _endGrayTemplateData != null
                && _endAlphaTemplateData != null
            )
            {
                return;
            }

            string dir = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Twins"
            );

            string mainGray = Path.Combine(dir, "twins_main_gray.png");
            string mainAlpha = Path.Combine(dir, "twins_main_alpha.jpg");
            string endGray = Path.Combine(dir, "twins_end_gray.png");
            string endAlpha = Path.Combine(dir, "twins_end_alpha.jpg");
            string muzzleGray = Path.Combine(dir, "twins_muzzle_flash_gray.png");
            string muzzleAlpha = Path.Combine(dir, "twins_muzzle_flash_alpha.jpg");

            if (File.Exists(mainGray) && _mainGrayTemplateData == null)
            {
                _mainGrayTemplateData = LoadTextureData(mainGray);
            }

            if (File.Exists(mainAlpha) && _mainAlphaTemplateData == null)
            {
                _mainAlphaTemplateData = LoadTextureData(mainAlpha);
            }

            if (File.Exists(endGray) && _endGrayTemplateData == null)
            {
                _endGrayTemplateData = LoadTextureData(endGray);
            }

            if (File.Exists(endAlpha) && _endAlphaTemplateData == null)
            {
                _endAlphaTemplateData = LoadTextureData(endAlpha);
            }

            if (File.Exists(muzzleGray) && _muzzleGrayTemplateData == null)
            {
                _muzzleGrayTemplateData = LoadTextureData(muzzleGray);
            }

            if (File.Exists(muzzleAlpha) && _muzzleAlphaTemplateData == null)
            {
                _muzzleAlphaTemplateData = LoadTextureData(muzzleAlpha);
            }
        }

        private static CachedTextureData? _muzzleGrayTemplateData;
        private static CachedTextureData? _muzzleAlphaTemplateData;

        public void SaveMuzzleFlash(
            TwinsShotRenderOptions options,
            string imagePath,
            string alphaPath
        )
        {
            EnsureTemplatesLoaded();

            (CachedTextureData? grayTemplate, CachedTextureData? alphaTemplate) = ResolveTemplates(
                "Twins",
                "MuzzleFlash",
                _muzzleGrayTemplateData,
                _muzzleAlphaTemplateData,
                options,
                128,
                128
            );

            if (grayTemplate == null)
            {
                return;
            }

            BitmapSource tinted = ColorizeRgb(grayTemplate, options);
            SaveImageFile(tinted, imagePath, asPng: false, quality: 92);

            string stockAlphaPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Twins",
                "twins_muzzle_flash_alpha.jpg"
            );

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
    }
}
