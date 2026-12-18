using Serilog;
using System.Buffers;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TextureSwapper.Core;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;

namespace TextureSwapper.Services.Composers
{
    public abstract class BaseShotEffectComposer
    {
        private static readonly HttpClient _templateHttpClient = new(
            new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                ConnectTimeout = TimeSpan.FromSeconds(10),
            }
        )
        {
            Timeout = TimeSpan.FromSeconds(15),
        };

        static BaseShotEffectComposer()
        {
            _templateHttpClient.DefaultRequestHeaders.Add("User-Agent", "TextureSwapper/2.0");
        }

        public class CachedTextureData
        {
            public int Width { get; init; }
            public int Height { get; init; }
            public byte[] Pixels { get; init; } = [];
        }

        private static bool TryDownloadTemplate(string fullPath)
        {
            try
            {
                string normalized = fullPath.Replace('\\', '/');
                int texIndex = normalized.IndexOf("/Textures/", StringComparison.OrdinalIgnoreCase);
                string relativePath;
                if (texIndex >= 0)
                {
                    relativePath = normalized[(texIndex + 1)..];
                }
                else if (normalized.StartsWith("Textures/", StringComparison.OrdinalIgnoreCase))
                {
                    relativePath = normalized;
                }
                else
                {
                    return false;
                }

                string url = $"{Constants.GitHubRawUrl}/{relativePath}";

                Log.Information(
                    "Attempting to auto-download missing shot effect template: {Url}",
                    url
                );

                using HttpResponseMessage response = _templateHttpClient
                    .GetAsync(url)
                    .GetAwaiter()
                    .GetResult();
                if (!response.IsSuccessStatusCode)
                {
                    Log.Warning(
                        "Failed to download template ({StatusCode}): {Url}",
                        response.StatusCode,
                        url
                    );
                    return false;
                }

                byte[] data = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                if (data.Length == 0)
                {
                    return false;
                }

                string? dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    _ = Directory.CreateDirectory(dir);
                }

                File.WriteAllBytes(fullPath, data);
                Log.Information("Successfully downloaded template: {Path}", fullPath);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to auto-download template for {Path}", fullPath);
                return false;
            }
        }

        private static readonly ConcurrentDictionary<
            string,
            WeakReference<CachedTextureData>?
        > _textureCache = new();

        public static void ClearTextureCache()
        {
            _textureCache.Clear();
        }

        protected static CachedTextureData? LoadTextureData(string path)
        {
            try
            {
                string fullPath = Path.IsPathRooted(path)
                    ? path
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);

                if (
                    _textureCache.TryGetValue(fullPath, out WeakReference<CachedTextureData>? weakRef)
                )
                {
                    if (weakRef == null)
                    {
                        return null;
                    }
                    if (weakRef.TryGetTarget(out CachedTextureData? cached))
                    {
                        return cached;
                    }
                }

                if (!File.Exists(fullPath))
                {
                    if (!TryDownloadTemplate(fullPath))
                    {
                        Log.Debug("Template file not found: {Path}", fullPath);
                        _textureCache[fullPath] = null;
                        return null;
                    }
                }

                BitmapImage bitmap = new();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(fullPath, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();

                FormatConvertedBitmap formatted = new(bitmap, PixelFormats.Bgra32, null, 0);
                int width = formatted.PixelWidth;
                int height = formatted.PixelHeight;
                int stride = width * 4;
                byte[] pixels = new byte[height * stride];
                formatted.CopyPixels(pixels, stride, 0);

                CachedTextureData result = new()
                {
                    Width = width,
                    Height = height,
                    Pixels = pixels,
                };
                _textureCache[fullPath] = new WeakReference<CachedTextureData>(result);
                return result;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to load texture data from {Path}", path);
                return null;
            }
        }

        protected static void ComputeTintColor(
            double hueDeg,
            double saturationPct,
            out double tintR,
            out double tintG,
            out double tintB
        )
        {
            double normalizedHue = ((hueDeg % 360.0) + 360.0) % 360.0 / 360.0;
            ColorHelper.HslToRgb(
                normalizedHue,
                1.0,
                0.5,
                out byte baseRed,
                out byte baseGreen,
                out byte baseBlue
            );

            double hueR = baseRed / 255.0;
            double hueG = baseGreen / 255.0;
            double hueB = baseBlue / 255.0;

            double sat = Math.Clamp(saturationPct / 100.0, 0.0, 2.0);
            if (sat <= 1.0)
            {
                tintR = 1.0 + ((hueR - 1.0) * sat);
                tintG = 1.0 + ((hueG - 1.0) * sat);
                tintB = 1.0 + ((hueB - 1.0) * sat);
            }
            else
            {
                double gamma = 1.0 + ((sat - 1.0) * 1.25);
                tintR = Math.Pow(hueR, gamma);
                tintG = Math.Pow(hueG, gamma);
                tintB = Math.Pow(hueB, gamma);
            }
        }

        protected static void ComputeRecoloredRgb(
            byte gray,
            double pureR,
            double pureG,
            double pureB,
            double brightnessOffset,
            double contrast,
            bool invert,
            out byte r,
            out byte g,
            out byte b,
            double coreGlow = 50.0
        )
        {
            double rawLum = gray / 255.0;
            double luminance = invert ? 1.0 - rawLum : rawLum;

            if (!invert && gray == 0 && brightnessOffset <= 0.0)
            {
                r = 0;
                g = 0;
                b = 0;
                return;
            }

            double lum =
                brightnessOffset < 0.0
                    ? luminance * (1.0 + brightnessOffset)
                    : luminance * (1.0 + (brightnessOffset * 2.0));

            lum = ((lum - 0.5) * contrast) + 0.5;
            if (!invert && luminance <= 0.001)
            {
                lum = 0.0;
            }
            lum = Math.Clamp(lum, 0.0, 1.0);

            double baseR = pureR;
            double baseG = pureG;
            double baseB = pureB;
            if (brightnessOffset > 0.0)
            {
                double whiteMix = brightnessOffset * lum;
                baseR += (1.0 - baseR) * whiteMix;
                baseG += (1.0 - baseG) * whiteMix;
                baseB += (1.0 - baseB) * whiteMix;
            }

            double outR = baseR * lum;
            double outG = baseG * lum;
            double outB = baseB * lum;

            double coreFactor = Math.Clamp(coreGlow / 100.0, 0.0, 1.0);
            if (lum > 0.85 && coreFactor > 0.0)
            {
                double core = (lum - 0.85) / 0.15;
                core = core * core * coreFactor;
                outR += (1.0 - outR) * core;
                outG += (1.0 - outG) * core;
                outB += (1.0 - outB) * core;
            }

            r = (byte)Math.Clamp(outR * 255.0, 0, 255);
            g = (byte)Math.Clamp(outG * 255.0, 0, 255);
            b = (byte)Math.Clamp(outB * 255.0, 0, 255);
        }

        private static double ComputeAxisProgress(int x, int y, int width, int height)
        {
            if (width <= 1 && height <= 1)
            {
                return 0.0;
            }

            if (width > height * 1.35)
            {
                return (double)x / Math.Max(1, width - 1);
            }

            if (height > width * 1.35)
            {
                return (double)y / Math.Max(1, height - 1);
            }

            double nx = (double)x / Math.Max(1, width - 1);
            double ny = (double)y / Math.Max(1, height - 1);
            return Math.Clamp((nx * 0.6) + (ny * 0.4), 0.0, 1.0);
        }

        private static void ResolvePixelTint(
            IShotColorOptions options,
            double axisT,
            double solidR,
            double solidG,
            double solidB,
            out double tintR,
            out double tintG,
            out double tintB
        )
        {
            switch (options.ColorMode)
            {
                case ShotColorMode.Rainbow:
                    {
                        double cycles = Math.Clamp(options.RainbowCycles, 0.25, 6.0);
                        double localHue = options.Hue + (axisT * 360.0 * cycles);
                        ComputeTintColor(localHue, options.Saturation, out tintR, out tintG, out tintB);
                        return;
                    }
                case ShotColorMode.DualTone:
                    {
                        double h1 = ((options.Hue % 360.0) + 360.0) % 360.0;
                        double h2 = ((options.SecondaryHue % 360.0) + 360.0) % 360.0;
                        double diff = ((h2 - h1 + 540.0) % 360.0) - 180.0;
                        double blendedHue = h1 + (diff * axisT);
                        double blendedSat =
                            options.Saturation + ((options.SecondarySaturation - options.Saturation) * axisT);
                        ComputeTintColor(blendedHue, blendedSat, out tintR, out tintG, out tintB);
                        return;
                    }
                default:
                    tintR = solidR;
                    tintG = solidG;
                    tintB = solidB;
                    return;
            }
        }

        private static byte SampleStyledGray(
            byte[] pixels,
            int width,
            int height,
            int x,
            int y,
            IShotColorOptions options
        )
        {
            double intensity = Math.Clamp(options.StyleIntensity / 100.0, 0.0, 1.0);
            int srcX = x;
            int srcY = y;

            if (options.EffectStyle == ShotEffectStyle.Pixelated)
            {
                int block = Math.Max(2, (int)Math.Round(2 + (intensity * 10)));
                srcX = Math.Clamp((x / block * block) + (block / 2), 0, width - 1);
                srcY = Math.Clamp((y / block * block) + (block / 2), 0, height - 1);
            }

            byte gray = pixels[(((srcY * width) + srcX) * 4) + 2];

            switch (options.EffectStyle)
            {
                case ShotEffectStyle.PlasmaCore:
                    {
                        double g = gray / 255.0;
                        double power = 1.1 + (intensity * 1.1);
                        double boosted = Math.Min(1.0, Math.Pow(g, power) * (1.2 + (intensity * 0.6)));
                        return (byte)Math.Clamp(boosted * 255.0, 0, 255);
                    }
                case ShotEffectStyle.NeonOutline:
                    {
                        int xm = Math.Max(0, x - 1);
                        int xp = Math.Min(width - 1, x + 1);
                        int ym = Math.Max(0, y - 1);
                        int yp = Math.Min(height - 1, y + 1);
                        int gx =
                            Math.Abs(
                                pixels[(((y * width) + xp) * 4) + 2]
                                    - pixels[(((y * width) + xm) * 4) + 2]
                            );
                        int gy =
                            Math.Abs(
                                pixels[(((yp * width) + x) * 4) + 2]
                                    - pixels[(((ym * width) + x) * 4) + 2]
                            );
                        double edge = Math.Min(255.0, Math.Sqrt((gx * gx) + (gy * gy)) * (1.5 + (intensity * 2.5)));
                        double hollow = gray * (0.25 * (1.0 - intensity));
                        return (byte)Math.Clamp(Math.Max(edge, hollow), 0, 255);
                    }
                case ShotEffectStyle.ElectricArc:
                    {
                        if (gray < 12)
                        {
                            return gray;
                        }

                        double u = (double)x / Math.Max(1, width - 1);
                        double v = (double)y / Math.Max(1, height - 1);
                        double arcCenter1 = 0.5 + (0.22 * Math.Sin((u * 18.0) + Math.Cos(u * 43.0)));
                        double arcCenter2 = 0.5 + (0.18 * Math.Cos((u * 27.0) - Math.Sin(u * 31.0)));
                        double d1 = Math.Abs(v - arcCenter1);
                        double d2 = Math.Abs(v - arcCenter2);
                        double dMin = Math.Min(d1, d2);
                        double arcBoost = dMin < 0.045 ? (1.0 - (dMin / 0.045)) * (120.0 + (intensity * 135.0)) : 0.0;
                        return (byte)Math.Clamp(gray + arcBoost, 0, 255);
                    }
                case ShotEffectStyle.GalaxySparkle:
                    {
                        if (gray < 15)
                        {
                            return gray;
                        }

                        uint h = (uint)((x * 374761393) ^ (y * 668265263));
                        h = (h ^ (h >> 13)) * 1274126177;
                        h ^= h >> 16;
                        double threshold = 0.985 - (intensity * 0.025);
                        return (h & 0xFFFF) / 65535.0 > threshold ? (byte)255 : gray;
                    }
                default:
                    return gray;
            }
        }

        protected static byte[] RecolorTemplatePixels(
            CachedTextureData grayData,
            IShotColorOptions options
        )
        {
            int width = grayData.Width;
            int height = grayData.Height;
            int stride = width * 4;
            byte[] outputPixels = ArrayPool<byte>.Shared.Rent(height * stride);
            byte[] templatePixels = grayData.Pixels;

            double brightnessOffset = options.Brightness / 100.0;
            double contrast = options.Contrast;

            ComputeTintColor(
                options.Hue,
                options.Saturation,
                out double solidR,
                out double solidG,
                out double solidB
            );

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int pixelOffset = ((y * width) + x) * 4;
                    byte gray = SampleStyledGray(templatePixels, width, height, x, y, options);

                    double axisT = ComputeAxisProgress(x, y, width, height);
                    ResolvePixelTint(
                        options,
                        axisT,
                        solidR,
                        solidG,
                        solidB,
                        out double tintR,
                        out double tintG,
                        out double tintB
                    );

                    ComputeRecoloredRgb(
                        gray,
                        tintR,
                        tintG,
                        tintB,
                        brightnessOffset,
                        contrast,
                        options.Invert,
                        out byte r,
                        out byte g,
                        out byte b,
                        options.CoreGlow
                    );

                    outputPixels[pixelOffset] = b;
                    outputPixels[pixelOffset + 1] = g;
                    outputPixels[pixelOffset + 2] = r;
                    outputPixels[pixelOffset + 3] = 255;
                }
            }

            return outputPixels;
        }

        protected static BitmapSource ColorizePreview(
            CachedTextureData grayData,
            CachedTextureData? alphaData,
            IShotColorOptions options
        )
        {
            int sheetWidth = grayData.Width;
            int sheetHeight = grayData.Height;
            int previewStride = sheetWidth * 4;
            byte[] previewPixels = RecolorTemplatePixels(grayData, options);
            byte[]? alphaPixels = alphaData?.Pixels;

            try
            {
                for (int y = 0; y < sheetHeight; y++)
                {
                    for (int x = 0; x < sheetWidth; x++)
                    {
                        int sheetOffset = ((y * sheetWidth) + x) * 4;
                        byte alpha = alphaPixels != null ? alphaPixels[sheetOffset + 2] : (byte)255;
                        previewPixels[sheetOffset + 3] = alpha;
                    }
                }

                BitmapSource previewBmp = BitmapSource.Create(
                    sheetWidth,
                    sheetHeight,
                    96,
                    96,
                    PixelFormats.Bgra32,
                    null,
                    previewPixels,
                    previewStride
                );
                previewBmp.Freeze();
                return previewBmp;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(previewPixels);
            }
        }

        protected static BitmapSource ColorizeRgb(
            CachedTextureData grayData,
            IShotColorOptions options
        )
        {
            int width = grayData.Width;
            int height = grayData.Height;
            int stride = width * 4;
            byte[] outputPixels = RecolorTemplatePixels(grayData, options);

            try
            {
                BitmapSource source = BitmapSource.Create(
                    width,
                    height,
                    96,
                    96,
                    PixelFormats.Bgr32,
                    null,
                    outputPixels,
                    stride
                );
                source.Freeze();
                return source;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(outputPixels);
            }
        }

        protected static byte[] EncodeToJpeg(BitmapSource bitmap, int quality = 90)
        {
            using MemoryStream ms = new();
            JpegBitmapEncoder encoder = new() { QualityLevel = quality };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(ms);
            return ms.ToArray();
        }

        protected static byte[] EncodeToPng(BitmapSource bitmap)
        {
            using MemoryStream ms = new();
            PngBitmapEncoder encoder = new();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(ms);
            return ms.ToArray();
        }

        protected static (CachedTextureData? Gray, CachedTextureData? Alpha) ResolveTemplates(
            string turret,
            string componentKey,
            CachedTextureData? stockGray,
            CachedTextureData? stockAlpha,
            IShotColorOptions options,
            int fallbackWidth = 256,
            int fallbackHeight = 256
        )
        {
            if (
                !string.IsNullOrWhiteSpace(options.CustomEffectKey)
                && !options.CustomEffectKey.Equals(
                    CustomShotTextureGenerator.OriginalKey,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                int w = stockGray?.Width ?? fallbackWidth;
                int h = stockGray?.Height ?? fallbackHeight;
                return CustomShotTextureGenerator.Generate(turret, componentKey, w, h);
            }

            return (stockGray, stockAlpha);
        }

        protected static byte[] EncodeAlphaJpeg(CachedTextureData alphaData, int quality = 90)
        {
            int stride = alphaData.Width * 4;
            BitmapSource bmp = BitmapSource.Create(
                alphaData.Width,
                alphaData.Height,
                96,
                96,
                PixelFormats.Bgr32,
                null,
                alphaData.Pixels,
                stride
            );
            bmp.Freeze();
            return EncodeToJpeg(bmp, quality);
        }

        protected static void SaveTaraWithOptionalCustomAlpha(
            string outputPath,
            CachedTextureData grayData,
            CachedTextureData? customAlphaData,
            string stockAlphaPath,
            IShotColorOptions options
        )
        {
            BitmapSource colorBmp = ColorizeRgb(grayData, options);
            byte[] colorJpegBytes = EncodeToJpeg(colorBmp);
            byte[] alphaJpegBytes =
                customAlphaData != null
                && !string.Equals(
                    options.CustomEffectKey,
                    CustomShotTextureGenerator.OriginalKey,
                    StringComparison.OrdinalIgnoreCase
                )
                    ? EncodeAlphaJpeg(customAlphaData)
                    : File.ReadAllBytes(stockAlphaPath);

            SaveTara(outputPath, colorJpegBytes, alphaJpegBytes);
        }

        protected static void SaveTara(
            string outputPath,
            byte[] colorJpegBytes,
            byte[] alphaJpegBytes
        )
        {
            string? dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir))
            {
                _ = Directory.CreateDirectory(dir);
            }

            using FileStream fs = new(outputPath, FileMode.Create, FileAccess.Write);
            using BinaryWriter bw = new(fs);
            bw.Write([0, 0, 0, 2]);

            bw.Write([0, 1]);
            bw.Write((byte)'i');
            byte[] colorLenBytes = BitConverter.GetBytes((uint)colorJpegBytes.Length);
            if (BitConverter.IsLittleEndian)
            {
                Array.Reverse(colorLenBytes);
            }
            bw.Write(colorLenBytes);

            bw.Write([0, 1]);
            bw.Write((byte)'a');
            byte[] alphaLenBytes = BitConverter.GetBytes((uint)alphaJpegBytes.Length);
            if (BitConverter.IsLittleEndian)
            {
                Array.Reverse(alphaLenBytes);
            }
            bw.Write(alphaLenBytes);

            bw.Write(colorJpegBytes);
            bw.Write(alphaJpegBytes);
        }

        protected static void SaveImageFile(
            BitmapSource bitmap,
            string outputPath,
            bool asPng = false,
            int quality = 90
        )
        {
            string? dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir))
            {
                _ = Directory.CreateDirectory(dir);
            }

            using FileStream fs = new(outputPath, FileMode.Create, FileAccess.Write);
            BitmapEncoder encoder = asPng
                ? new PngBitmapEncoder()
                : new JpegBitmapEncoder { QualityLevel = quality };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(fs);
        }

        protected static BitmapSource CreateDefaultEmptyBitmap(int width = 256, int height = 128)
        {
            int stride = width * 4;
            byte[] pixels = new byte[height * stride];
            Array.Fill(pixels, (byte)255);
            BitmapSource bmp = BitmapSource.Create(
                width,
                height,
                96,
                96,
                PixelFormats.Bgr32,
                null,
                pixels,
                stride
            );
            bmp.Freeze();
            return bmp;
        }
    }
}
