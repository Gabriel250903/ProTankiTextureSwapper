using Serilog;
using System.Buffers;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;

namespace TextureSwapper.Services.Composers
{
    public class RailgunShotComposer : BaseShotEffectComposer, IRailgunShotComposer
    {
        private static CachedTextureData? _charge1Template;
        private static CachedTextureData? _charge2Template;
        private static CachedTextureData? _chargeSphereTemplate;
        private static CachedTextureData? _beamCoreTemplate;
        private static CachedTextureData? _beamSpiralTemplate;
        private static CachedTextureData? _powGrayTemplate;
        private static CachedTextureData? _powAlphaTemplate;
        private static readonly object _lock = new();

        public BitmapSource ComposePreview(RailgunShotRenderOptions options)
        {
            EnsureTemplatesLoaded();

            const int previewWidth = 600;
            const int previewHeight = 280;
            int stride = previewWidth * 4;
            byte[] previewPixels = ArrayPool<byte>.Shared.Rent(previewHeight * stride);

            try
            {
                bool isDark = ShotLightingColorHelper.ComputeFromOptions(options).IsDark;
                Array.Clear(previewPixels, 0, previewHeight * stride);

                BaseShotEffectComposer.ComputeTintColor(
                    options.Hue,
                    options.Saturation,
                    out double tintR,
                    out double tintG,
                    out double tintB
                );
                byte pureR = (byte)Math.Clamp(tintR * 255.0, 0, 255);
                byte pureG = (byte)Math.Clamp(tintG * 255.0, 0, 255);
                byte pureB = (byte)Math.Clamp(tintB * 255.0, 0, 255);

                double auraLum = Math.Clamp(
                    (
                        ((options.Invert ? 0.30 : 0.50) + (options.Brightness / 100.0) - 0.5)
                        * options.Contrast
                    ) + 0.5,
                    0.0,
                    1.0
                );
                double darkTintR = pureR * auraLum;
                double darkTintG = pureG * auraLum;
                double darkTintB = pureB * auraLum;

                int centerY = previewHeight / 2;
                int startX = 65;
                int endX = previewWidth - 25;
                int beamLength = endX - startX;

                int auraRadius = 42;
                for (int x = startX; x <= endX; x++)
                {
                    double u = (double)(x - startX) / beamLength;
                    double fade = 1.0;
                    if (u > 0.85)
                    {
                        fade = (1.0 - u) / 0.15;
                    }

                    if (u < 0.05)
                    {
                        fade = u / 0.05;
                    }

                    for (int dy = -auraRadius; dy <= auraRadius; dy++)
                    {
                        int y = centerY + dy;
                        if (y is < 0 or >= previewHeight)
                        {
                            continue;
                        }

                        double d = Math.Abs(dy) / (double)auraRadius;
                        double intensity = Math.Pow(1.0 - d, 2.2) * 0.40 * fade;

                        int dstOffset = ((y * previewWidth) + x) * 4;
                        if (isDark)
                        {
                            BlendOver(
                                previewPixels,
                                dstOffset,
                                darkTintR,
                                darkTintG,
                                darkTintB,
                                intensity
                            );
                        }
                        else
                        {
                            previewPixels[dstOffset] = (byte)
                                Math.Min(255, previewPixels[dstOffset] + (pureB * intensity));
                            previewPixels[dstOffset + 1] = (byte)
                                Math.Min(255, previewPixels[dstOffset + 1] + (pureG * intensity));
                            previewPixels[dstOffset + 2] = (byte)
                                Math.Min(255, previewPixels[dstOffset + 2] + (pureR * intensity));
                            previewPixels[dstOffset + 3] = (byte)
                                Math.Min(255, previewPixels[dstOffset + 3] + (255 * intensity));
                        }
                    }
                }

                (CachedTextureData? spiralTemplate, _) = ResolveTemplates(
                    "Railgun",
                    "BeamSpiral",
                    _beamSpiralTemplate,
                    null,
                    options,
                    128,
                    512
                );
                if (spiralTemplate != null)
                {
                    byte[] recoloredSpiral = RecolorPixels(spiralTemplate, options);
                    byte[] origSpiral = spiralTemplate.Pixels;
                    try
                    {
                        int spiralW = spiralTemplate.Width;
                        int spiralH = spiralTemplate.Height;
                        int spiralRadius = 26;

                        for (int x = startX; x <= endX; x++)
                        {
                            double u = (double)(x - startX) / beamLength;
                            double fade = 1.0;
                            if (u > 0.85)
                            {
                                fade = (1.0 - u) / 0.15;
                            }

                            int texY = (int)(u * 2.5 * spiralH) % spiralH;

                            for (int dy = -spiralRadius; dy <= spiralRadius; dy++)
                            {
                                int y = centerY + dy;
                                if (y is < 0 or >= previewHeight)
                                {
                                    continue;
                                }

                                double v = (dy + spiralRadius) / (double)(spiralRadius * 2);
                                int texX = Math.Clamp((int)(v * spiralW), 0, spiralW - 1);

                                int srcOffset = ((texY * spiralW) + texX) * 4;
                                byte spB = recoloredSpiral[srcOffset];
                                byte spG = recoloredSpiral[srcOffset + 1];
                                byte spR = recoloredSpiral[srcOffset + 2];

                                double lum = isDark
                                    ? Math.Max(
                                        origSpiral[srcOffset],
                                        Math.Max(
                                            origSpiral[srcOffset + 1],
                                            origSpiral[srcOffset + 2]
                                        )
                                    ) / 255.0
                                    : ((0.299 * spR) + (0.587 * spG) + (0.114 * spB)) / 255.0;
                                if (lum > 0.03)
                                {
                                    double vFalloff = Math.Sin(v * Math.PI);
                                    double factor = Math.Clamp(
                                        lum * 1.1 * fade * vFalloff,
                                        0.0,
                                        1.0
                                    );

                                    int dstOffset = ((y * previewWidth) + x) * 4;
                                    if (isDark)
                                    {
                                        BlendOver(previewPixels, dstOffset, spR, spG, spB, factor);
                                    }
                                    else
                                    {
                                        previewPixels[dstOffset] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset] + (pureB * factor)
                                            );
                                        previewPixels[dstOffset + 1] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 1] + (pureG * factor)
                                            );
                                        previewPixels[dstOffset + 2] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 2] + (pureR * factor)
                                            );
                                        previewPixels[dstOffset + 3] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 3] + (255 * factor)
                                            );
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(recoloredSpiral);
                    }
                }

                (CachedTextureData? coreTemplate, _) = ResolveTemplates(
                    "Railgun",
                    "BeamCore",
                    _beamCoreTemplate,
                    null,
                    options,
                    128,
                    512
                );
                if (coreTemplate != null)
                {
                    byte[] recoloredCore = RecolorPixels(coreTemplate, options);
                    byte[] origCore = coreTemplate.Pixels;
                    try
                    {
                        int coreW = coreTemplate.Width;
                        int coreH = coreTemplate.Height;
                        int coreRadius = 8;

                        for (int x = startX; x <= endX; x++)
                        {
                            double u = (double)(x - startX) / beamLength;
                            double fade = 1.0;
                            if (u > 0.90)
                            {
                                fade = (1.0 - u) / 0.10;
                            }

                            int texY = (int)(u * coreH) % coreH;

                            for (int dy = -coreRadius; dy <= coreRadius; dy++)
                            {
                                int y = centerY + dy;
                                if (y is < 0 or >= previewHeight)
                                {
                                    continue;
                                }

                                double v = (dy + coreRadius) / (double)(coreRadius * 2);
                                int texX = Math.Clamp((int)(v * coreW), 0, coreW - 1);

                                int srcOffset = ((texY * coreW) + texX) * 4;
                                byte cB = recoloredCore[srcOffset];
                                byte cG = recoloredCore[srcOffset + 1];
                                byte cR = recoloredCore[srcOffset + 2];

                                double lum = isDark
                                    ? Math.Max(
                                        origCore[srcOffset],
                                        Math.Max(origCore[srcOffset + 1], origCore[srcOffset + 2])
                                    ) / 255.0
                                    : ((0.299 * cR) + (0.587 * cG) + (0.114 * cB)) / 255.0;
                                if (lum > 0.02)
                                {
                                    double factor = Math.Clamp(lum * fade, 0.0, 1.0);
                                    int dstOffset = ((y * previewWidth) + x) * 4;
                                    if (isDark)
                                    {
                                        BlendOver(previewPixels, dstOffset, cR, cG, cB, factor);
                                    }
                                    else
                                    {
                                        double coreWhite =
                                            Math.Pow(
                                                Math.Max(
                                                    0.0,
                                                    1.0 - (Math.Abs(dy) / (double)coreRadius)
                                                ),
                                                2.0
                                            )
                                            * lum
                                            * fade
                                            * 0.90;

                                        previewPixels[dstOffset] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset]
                                                    + (pureB * factor)
                                                    + (255 * coreWhite)
                                            );
                                        previewPixels[dstOffset + 1] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 1]
                                                    + (pureG * factor)
                                                    + (255 * coreWhite)
                                            );
                                        previewPixels[dstOffset + 2] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 2]
                                                    + (pureR * factor)
                                                    + (255 * coreWhite)
                                            );
                                        previewPixels[dstOffset + 3] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 3]
                                                    + (255 * Math.Max(factor, coreWhite))
                                            );
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(recoloredCore);
                    }
                }

                (CachedTextureData? flareTemplate, _) = ResolveTemplates(
                    "Railgun",
                    "Charge1",
                    _charge1Template ?? _chargeSphereTemplate,
                    null,
                    options,
                    256,
                    256
                );
                if (flareTemplate != null)
                {
                    byte[] recoloredFlare = RecolorPixels(flareTemplate, options);
                    byte[] origFlare = flareTemplate.Pixels;
                    try
                    {
                        int flareW = flareTemplate.Width;
                        int flareH = flareTemplate.Height;
                        int flareRadius = (int)
                            Math.Round(45 * Math.Clamp(options.ChargeSize, 0.5, 2.5));

                        for (int dy = -flareRadius; dy <= flareRadius; dy++)
                        {
                            int y = centerY + dy;
                            if (y is < 0 or >= previewHeight)
                            {
                                continue;
                            }

                            for (int dx = -flareRadius; dx <= flareRadius; dx++)
                            {
                                int x = startX + dx;
                                if (x is < 0 or >= previewWidth)
                                {
                                    continue;
                                }

                                double u = (dx + flareRadius) / (double)(flareRadius * 2);
                                double v = (dy + flareRadius) / (double)(flareRadius * 2);
                                int texX = Math.Clamp((int)(u * flareW), 0, flareW - 1);
                                int texY = Math.Clamp((int)(v * flareH), 0, flareH - 1);

                                int srcOffset = ((texY * flareW) + texX) * 4;
                                byte flB = recoloredFlare[srcOffset];
                                byte flG = recoloredFlare[srcOffset + 1];
                                byte flR = recoloredFlare[srcOffset + 2];

                                double lum = isDark
                                    ? Math.Max(
                                        origFlare[srcOffset],
                                        Math.Max(origFlare[srcOffset + 1], origFlare[srcOffset + 2])
                                    ) / 255.0
                                    : ((0.299 * flR) + (0.587 * flG) + (0.114 * flB)) / 255.0;
                                if (lum > 0.03)
                                {
                                    int dstOffset = ((y * previewWidth) + x) * 4;
                                    if (isDark)
                                    {
                                        double factor = Math.Clamp(lum, 0.0, 1.0);
                                        BlendOver(previewPixels, dstOffset, flR, flG, flB, factor);
                                    }
                                    else
                                    {
                                        double coreWhite = Math.Pow(lum, 3.0) * 0.75;

                                        previewPixels[dstOffset] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset] + flB + (255 * coreWhite)
                                            );
                                        previewPixels[dstOffset + 1] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 1]
                                                    + flG
                                                    + (255 * coreWhite)
                                            );
                                        previewPixels[dstOffset + 2] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 2]
                                                    + flR
                                                    + (255 * coreWhite)
                                            );
                                        previewPixels[dstOffset + 3] = (byte)
                                            Math.Min(
                                                255,
                                                previewPixels[dstOffset + 3]
                                                    + (255 * Math.Max(lum, coreWhite))
                                            );
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(recoloredFlare);
                    }
                }

                BitmapSource preview = BitmapSource.Create(
                    previewWidth,
                    previewHeight,
                    96,
                    96,
                    isDark ? PixelFormats.Bgra32 : PixelFormats.Pbgra32,
                    null,
                    previewPixels,
                    stride
                );
                preview.Freeze();
                return preview;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(previewPixels);
            }
        }

        public void SaveRailgunTextures(RailgunShotRenderOptions options, string outputDirectory)
        {
            EnsureTemplatesLoaded();

            if (!Directory.Exists(outputDirectory))
            {
                _ = Directory.CreateDirectory(outputDirectory);
            }

            (
                CachedTextureData? template,
                string primaryTarget,
                string alphaTarget,
                string legacyTarget,
                bool isCharge
            )[] texturesToRecolor =
            [
                (
                    _charge1Template,
                    Constants.RailgunCharge1Target,
                    Constants.RailgunCharge1AlphaTarget,
                    Constants.RailgunLegacyCharge1Target,
                    true
                ),
                (
                    _charge2Template,
                    Constants.RailgunCharge2Target,
                    Constants.RailgunCharge2AlphaTarget,
                    Constants.RailgunLegacyCharge2Target,
                    true
                ),
                (
                    _chargeSphereTemplate,
                    Constants.RailgunChargeSphereTarget,
                    Constants.RailgunChargeSphereAlphaTarget,
                    Constants.RailgunLegacyChargeSphereTarget,
                    true
                ),
                (
                    _beamCoreTemplate,
                    Constants.RailgunBeamCoreTarget,
                    Constants.RailgunBeamCoreAlphaTarget,
                    Constants.RailgunLegacyBeamCoreTarget,
                    false
                ),
                (
                    _beamSpiralTemplate,
                    Constants.RailgunBeamSpiralTarget,
                    Constants.RailgunBeamSpiralAlphaTarget,
                    Constants.RailgunLegacyBeamSpiralTarget,
                    false
                ),
            ];

            int savedCount = 0;
            foreach (
                (
                    CachedTextureData? stockTemplate,
                    string primaryTarget,
                    string alphaTarget,
                    string legacyTarget,
                    bool isCharge
                ) in texturesToRecolor
            )
            {
                (CachedTextureData? template, _) = ResolveTemplates(
                    "Railgun",
                    primaryTarget.Contains("BeamCore") ? "BeamCore"
                        : primaryTarget.Contains("BeamSpiral") ? "BeamSpiral"
                        : primaryTarget.Contains("Sphere") ? "ChargeSphere"
                        : "Charge1",
                    stockTemplate,
                    null,
                    options
                );
                if (template == null)
                {
                    continue;
                }

                CachedTextureData sourceTemplate =
                    isCharge && Math.Abs(options.ChargeSize - 1.0) > 0.001
                        ? ScaleCentered(template, options.ChargeSize)
                        : template;

                byte[] recoloredPixels = RecolorPixels(
                    sourceTemplate,
                    options,
                    isGameTexture: true
                );
                byte[] alphaPixels = BuildAlphaPixels(
                    sourceTemplate.Pixels,
                    sourceTemplate.Width * sourceTemplate.Height
                );
                try
                {
                    BitmapSource bmp = BitmapSource.Create(
                        sourceTemplate.Width,
                        sourceTemplate.Height,
                        96,
                        96,
                        PixelFormats.Bgr32,
                        null,
                        recoloredPixels,
                        sourceTemplate.Width * 4
                    );

                    byte[] jpegBytes = EncodeToJpeg(bmp, 95);

                    BitmapSource alphaBmp = BitmapSource.Create(
                        sourceTemplate.Width,
                        sourceTemplate.Height,
                        96,
                        96,
                        PixelFormats.Bgr32,
                        null,
                        alphaPixels,
                        sourceTemplate.Width * 4
                    );
                    byte[] alphaJpegBytes = EncodeToJpeg(alphaBmp, 95);

                    File.WriteAllBytes(Path.Combine(outputDirectory, primaryTarget), jpegBytes);
                    File.WriteAllBytes(Path.Combine(outputDirectory, alphaTarget), alphaJpegBytes);
                    File.WriteAllBytes(Path.Combine(outputDirectory, legacyTarget), jpegBytes);
                    savedCount++;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(recoloredPixels);
                    ArrayPool<byte>.Shared.Return(alphaPixels);
                }
            }

            string powAlphaFile = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "ShotEffects",
                "Turrets",
                "Railgun",
                "Templates",
                "railgun_pow_alpha.jpg"
            );
            (CachedTextureData? powGray, CachedTextureData? powAlpha) = ResolveTemplates(
                "Railgun",
                "Pow",
                _powGrayTemplate,
                _powAlphaTemplate,
                options,
                1408,
                128
            );
            if (powGray != null && (powAlpha != null || File.Exists(powAlphaFile)))
            {
                SaveTaraWithOptionalCustomAlpha(
                    Path.Combine(outputDirectory, Constants.RailgunPowTarget),
                    powGray,
                    powAlpha,
                    powAlphaFile,
                    options
                );
                savedCount++;
            }

            if (savedCount == 0)
            {
                Log.Error("Failed to save custom Railgun textures: no templates could be loaded.");
                throw new InvalidOperationException(
                    "Failed to generate custom Railgun textures: shot effect templates could not be loaded."
                );
            }

            Log.Information(
                $"Successfully saved custom Railgun textures ({savedCount} files) to {outputDirectory}"
            );
        }

        private static byte[] RecolorPixels(
            CachedTextureData template,
            RailgunShotRenderOptions options,
            bool isGameTexture = false
        )
        {
            return RecolorTemplatePixels(template, options);
        }

        private static void BlendOver(
            byte[] dst,
            int offset,
            double srcR,
            double srcG,
            double srcB,
            double srcAlpha
        )
        {
            double sa = Math.Clamp(srcAlpha, 0.0, 1.0);
            if (sa <= 0.0)
            {
                return;
            }

            double da = dst[offset + 3] / 255.0;
            double outA = sa + (da * (1.0 - sa));
            if (outA <= 0.0)
            {
                return;
            }

            double invSa = 1.0 - sa;
            dst[offset] = (byte)
                Math.Clamp(((srcB * sa) + (dst[offset] * da * invSa)) / outA, 0, 255);
            dst[offset + 1] = (byte)
                Math.Clamp(((srcG * sa) + (dst[offset + 1] * da * invSa)) / outA, 0, 255);
            dst[offset + 2] = (byte)
                Math.Clamp(((srcR * sa) + (dst[offset + 2] * da * invSa)) / outA, 0, 255);
            dst[offset + 3] = (byte)Math.Clamp(outA * 255.0, 0, 255);
        }

        private static byte[] BuildAlphaPixels(byte[] templateBgra32, int totalPixels)
        {
            byte[] alpha = ArrayPool<byte>.Shared.Rent(totalPixels * 4);
            for (int i = 0; i < totalPixels; i++)
            {
                int offset = i * 4;
                byte peak = Math.Max(
                    templateBgra32[offset],
                    Math.Max(templateBgra32[offset + 1], templateBgra32[offset + 2])
                );
                byte a = peak < 4 ? (byte)0 : peak;
                alpha[offset] = a;
                alpha[offset + 1] = a;
                alpha[offset + 2] = a;
                alpha[offset + 3] = 255;
            }
            return alpha;
        }

        private static CachedTextureData ScaleCentered(CachedTextureData template, double scale)
        {
            double clampedScale = Math.Clamp(scale, 0.5, 3.0);
            int width = template.Width;
            int height = template.Height;
            byte[] src = template.Pixels;
            byte[] dst = new byte[width * height * 4];

            double cx = (width - 1) * 0.5;
            double cy = (height - 1) * 0.5;
            double invScale = 1.0 / clampedScale;

            for (int y = 0; y < height; y++)
            {
                double sy = ((y - cy) * invScale) + cy;
                if (sy < 0 || sy > height - 1)
                {
                    for (int x = 0; x < width; x++)
                    {
                        dst[(((y * width) + x) * 4) + 3] = 255;
                    }
                    continue;
                }

                int y0 = (int)Math.Floor(sy);
                int y1 = Math.Min(y0 + 1, height - 1);
                double fy = sy - y0;

                for (int x = 0; x < width; x++)
                {
                    int dstOffset = ((y * width) + x) * 4;
                    double sx = ((x - cx) * invScale) + cx;
                    if (sx < 0 || sx > width - 1)
                    {
                        dst[dstOffset + 3] = 255;
                        continue;
                    }

                    int x0 = (int)Math.Floor(sx);
                    int x1 = Math.Min(x0 + 1, width - 1);
                    double fx = sx - x0;

                    int i00 = ((y0 * width) + x0) * 4;
                    int i10 = ((y0 * width) + x1) * 4;
                    int i01 = ((y1 * width) + x0) * 4;
                    int i11 = ((y1 * width) + x1) * 4;

                    for (int c = 0; c < 3; c++)
                    {
                        double top = src[i00 + c] + ((src[i10 + c] - src[i00 + c]) * fx);
                        double bot = src[i01 + c] + ((src[i11 + c] - src[i01 + c]) * fx);
                        double val = top + ((bot - top) * fy);
                        double dx = (x - cx) / cx;
                        double dy = (y - cy) / cy;
                        double r = Math.Sqrt((dx * dx) + (dy * dy));
                        if (r > 0.72)
                        {
                            double fade = Math.Clamp((0.98 - r) / (0.98 - 0.72), 0.0, 1.0);
                            val *= fade * fade;
                        }
                        dst[dstOffset + c] = (byte)Math.Clamp(val, 0.0, 255.0);
                    }
                    dst[dstOffset + 3] = 255;
                }
            }

            return new CachedTextureData
            {
                Width = width,
                Height = height,
                Pixels = dst,
            };
        }

        private static void EnsureTemplatesLoaded()
        {
            if (
                _charge1Template != null
                && _charge2Template != null
                && _chargeSphereTemplate != null
                && _beamCoreTemplate != null
                && _beamSpiralTemplate != null
                && _powGrayTemplate != null
                && _powAlphaTemplate != null
            )
            {
                return;
            }

            lock (_lock)
            {
                if (
                    _charge1Template != null
                    && _charge2Template != null
                    && _chargeSphereTemplate != null
                    && _beamCoreTemplate != null
                    && _beamSpiralTemplate != null
                    && _powGrayTemplate != null
                    && _powAlphaTemplate != null
                )
                {
                    return;
                }

                string baseDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Railgun",
                    "Templates"
                );

                if (!Directory.Exists(baseDir))
                {
                    string currentDirCandidate = Path.Combine(
                        Directory.GetCurrentDirectory(),
                        "Textures",
                        "ShotEffects",
                        "Turrets",
                        "Railgun",
                        "Templates"
                    );
                    if (Directory.Exists(currentDirCandidate))
                    {
                        baseDir = currentDirCandidate;
                    }
                }

                _charge1Template = LoadTextureData(
                    Path.Combine(baseDir, Constants.RailgunCharge1Target)
                );
                _charge2Template = LoadTextureData(
                    Path.Combine(baseDir, Constants.RailgunCharge2Target)
                );
                _chargeSphereTemplate = LoadTextureData(
                    Path.Combine(baseDir, Constants.RailgunChargeSphereTarget)
                );
                _beamCoreTemplate = LoadTextureData(
                    Path.Combine(baseDir, Constants.RailgunBeamCoreTarget)
                );
                _beamSpiralTemplate = LoadTextureData(
                    Path.Combine(baseDir, Constants.RailgunBeamSpiralTarget)
                );
                string powGrayPath = Path.Combine(baseDir, "railgun_pow_gray.png");
                if (File.Exists(powGrayPath))
                {
                    _powGrayTemplate = LoadTextureData(powGrayPath);
                }

                string powAlphaPath = Path.Combine(baseDir, "railgun_pow_alpha.jpg");
                if (File.Exists(powAlphaPath))
                {
                    _powAlphaTemplate = LoadTextureData(powAlphaPath);
                }
            }
        }
    }
}
