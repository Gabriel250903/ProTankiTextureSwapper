using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TextureSwapper.Services.Composers
{
    public sealed record PaintPreviewPair(
        byte[] ImageJpgBytes,
        byte[] AlphaJpgBytes,
        int Width,
        int Height
    );

    public static class PaintPreviewComposer
    {
        public const int DefaultWidth = 166;
        public const int DefaultHeight = 106;
        public const int DefaultJpegQuality = 92;

        private const float NeutralTemplateShade = 200f;

        private static readonly string DefaultTemplatePath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            "Assets",
            "Paints",
            "card_template.png"
        );

        public static PaintPreviewPair BuildStaticPreviewPair(
            byte[] sourceImageBytes,
            byte[]? targetAlphaJpgBytes = null,
            byte[]? templatePngBytes = null,
            int jpegQuality = DefaultJpegQuality
        )
        {
            if (sourceImageBytes == null || sourceImageBytes.Length == 0)
            {
                throw new ArgumentException(
                    "Source preview image cannot be empty.",
                    nameof(sourceImageBytes)
                );
            }

            BitmapSource sourceBitmap = DecodeToBgra32Bitmap(sourceImageBytes);
            int srcW = sourceBitmap.PixelWidth;
            int srcH = sourceBitmap.PixelHeight;
            byte[] srcBgra = CopyBgra32Pixels(sourceBitmap);

            byte[]? targetAlphaMask = null;
            int targetW = DefaultWidth;
            int targetH = DefaultHeight;

            if (targetAlphaJpgBytes is { Length: > 0 })
            {
                BitmapSource targetAlphaBitmap = DecodeToBgra32Bitmap(targetAlphaJpgBytes);
                targetW = targetAlphaBitmap.PixelWidth;
                targetH = targetAlphaBitmap.PixelHeight;
                byte[] alphaBgra = CopyBgra32Pixels(targetAlphaBitmap);
                targetAlphaMask = ExtractGrayChannel(alphaBgra, targetW, targetH);
            }

            byte[]? templateBgra = null;
            byte[]? resolvedTemplateBytes = templatePngBytes ?? TryLoadBundledTemplateBytes();
            if (resolvedTemplateBytes is { Length: > 0 })
            {
                BitmapSource templateBitmap = DecodeToBgra32Bitmap(resolvedTemplateBytes);
                if (targetAlphaMask == null)
                {
                    targetW = templateBitmap.PixelWidth;
                    targetH = templateBitmap.PixelHeight;
                }

                if (templateBitmap.PixelWidth != targetW || templateBitmap.PixelHeight != targetH)
                {
                    templateBitmap = ResizeBgra32(templateBitmap, targetW, targetH);
                }

                templateBgra = CopyBgra32Pixels(templateBitmap);
            }

            int pixelCount = targetW * targetH;
            byte[] bgr24 = new byte[pixelCount * 3];
            byte[] alpha8 = new byte[pixelCount];

            if (HasCardTransparency(srcBgra, srcW, srcH))
            {
                BitmapSource resizedSource =
                    (srcW == targetW && srcH == targetH)
                        ? sourceBitmap
                        : ResizeBgra32(sourceBitmap, targetW, targetH);
                byte[] resizedBgra =
                    (srcW == targetW && srcH == targetH)
                        ? srcBgra
                        : CopyBgra32Pixels(resizedSource);

                for (int i = 0; i < pixelCount; i++)
                {
                    int srcIdx = i * 4;
                    int dstIdx = i * 3;
                    byte a = resizedBgra[srcIdx + 3];
                    alpha8[i] = a;

                    if (a == 0)
                    {
                        continue;
                    }

                    bgr24[dstIdx + 0] = (byte)((resizedBgra[srcIdx + 0] * a) / 255);
                    bgr24[dstIdx + 1] = (byte)((resizedBgra[srcIdx + 1] * a) / 255);
                    bgr24[dstIdx + 2] = (byte)((resizedBgra[srcIdx + 2] * a) / 255);
                }
            }
            else
            {
                BitmapSource filledBitmap = AspectFillToBgra32(sourceBitmap, targetW, targetH);
                byte[] filledBgra = CopyBgra32Pixels(filledBitmap);

                for (int y = 0; y < targetH; y++)
                {
                    for (int x = 0; x < targetW; x++)
                    {
                        int i = (y * targetW) + x;
                        int srcIdx = i * 4;
                        int dstIdx = i * 3;

                        byte a =
                            targetAlphaMask != null
                                ? targetAlphaMask[i]
                                : (
                                    templateBgra != null
                                        ? templateBgra[srcIdx + 3]
                                        : ComputeFallbackTiltedCardAlpha(x, y, targetW, targetH)
                                );

                        alpha8[i] = a;
                        if (a == 0)
                        {
                            continue;
                        }

                        float shade = 1.0f;
                        if (templateBgra != null && templateBgra[srcIdx + 3] > 0)
                        {
                            shade = Math.Clamp(
                                templateBgra[srcIdx + 2] / NeutralTemplateShade,
                                0.55f,
                                1.35f
                            );
                        }

                        float alphaFactor = a / 255f;
                        bgr24[dstIdx + 0] = (byte)
                            Math.Clamp(
                                (int)MathF.Round(filledBgra[srcIdx + 0] * shade * alphaFactor),
                                0,
                                255
                            );
                        bgr24[dstIdx + 1] = (byte)
                            Math.Clamp(
                                (int)MathF.Round(filledBgra[srcIdx + 1] * shade * alphaFactor),
                                0,
                                255
                            );
                        bgr24[dstIdx + 2] = (byte)
                            Math.Clamp(
                                (int)MathF.Round(filledBgra[srcIdx + 2] * shade * alphaFactor),
                                0,
                                255
                            );
                    }
                }
            }

            byte[] imageJpgBytes = EncodeJpeg(
                BitmapSource.Create(
                    targetW,
                    targetH,
                    96,
                    96,
                    PixelFormats.Bgr24,
                    null,
                    bgr24,
                    targetW * 3
                ),
                jpegQuality
            );
            byte[] alphaJpgBytes = EncodeJpeg(
                BitmapSource.Create(
                    targetW,
                    targetH,
                    96,
                    96,
                    PixelFormats.Gray8,
                    null,
                    alpha8,
                    targetW
                ),
                jpegQuality
            );

            return new PaintPreviewPair(imageJpgBytes, alphaJpgBytes, targetW, targetH);
        }

        private static byte[]? TryLoadBundledTemplateBytes()
        {
            if (File.Exists(DefaultTemplatePath))
            {
                return File.ReadAllBytes(DefaultTemplatePath);
            }

            string repoFallback = Path.Combine(
                AppContext.BaseDirectory,
                "Assets",
                "Paints",
                "card_template.png"
            );
            return File.Exists(repoFallback) ? File.ReadAllBytes(repoFallback) : null;
        }

        private static BitmapSource DecodeToBgra32Bitmap(byte[] bytes)
        {
            using MemoryStream ms = new(bytes, writable: false);
            BitmapDecoder decoder = BitmapDecoder.Create(
                ms,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad
            );
            BitmapSource frame = decoder.Frames[0];
            if (frame.Format == PixelFormats.Bgra32)
            {
                frame.Freeze();
                return frame;
            }

            FormatConvertedBitmap converted = new(frame, PixelFormats.Bgra32, null, 0);
            converted.Freeze();
            return converted;
        }

        private static FormatConvertedBitmap ResizeBgra32(
            BitmapSource source,
            int targetW,
            int targetH
        )
        {
            DrawingVisual dv = new();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.Fant);
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawImage(source, new Rect(0, 0, targetW, targetH));
            }

            RenderTargetBitmap rtb = new(targetW, targetH, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            FormatConvertedBitmap converted = new(rtb, PixelFormats.Bgra32, null, 0);
            converted.Freeze();
            return converted;
        }

        private static FormatConvertedBitmap AspectFillToBgra32(
            BitmapSource source,
            int targetW,
            int targetH
        )
        {
            double scale = Math.Max(
                (double)targetW / source.PixelWidth,
                (double)targetH / source.PixelHeight
            );
            double drawW = source.PixelWidth * scale;
            double drawH = source.PixelHeight * scale;
            double offsetX = (targetW - drawW) / 2.0;
            double offsetY = (targetH - drawH) / 2.0;

            DrawingVisual dv = new();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.Fant);
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawImage(source, new Rect(offsetX, offsetY, drawW, drawH));
            }

            RenderTargetBitmap rtb = new(targetW, targetH, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            FormatConvertedBitmap converted = new(rtb, PixelFormats.Bgra32, null, 0);
            converted.Freeze();
            return converted;
        }

        private static byte[] CopyBgra32Pixels(BitmapSource bitmap)
        {
            int stride = bitmap.PixelWidth * 4;
            byte[] pixels = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, stride, 0);
            return pixels;
        }

        private static byte[] ExtractGrayChannel(byte[] bgra, int width, int height)
        {
            int count = width * height;
            byte[] gray = new byte[count];
            for (int i = 0; i < count; i++)
            {
                int idx = i * 4;
                gray[i] = (byte)(
                    ((bgra[idx + 2] * 299) + (bgra[idx + 1] * 587) + (bgra[idx + 0] * 114) + 500)
                    / 1000
                );
            }

            return gray;
        }

        private static bool HasCardTransparency(byte[] bgra, int width, int height)
        {
            if (width <= 1 || height <= 1)
            {
                return false;
            }

            int[] cornerIndices =
            [
                3,
                ((width - 1) * 4) + 3,
                ((height - 1) * width * 4) + 3,
                (((height * width) - 1) * 4) + 3,
            ];

            int transparentCorners = 0;
            foreach (int cornerIdx in cornerIndices)
            {
                if (bgra[cornerIdx] < 200)
                {
                    transparentCorners++;
                }
            }

            if (transparentCorners >= 2)
            {
                return true;
            }

            int total = width * height;
            int nonOpaque = 0;
            for (int i = 0; i < total; i++)
            {
                if (bgra[(i * 4) + 3] < 245)
                {
                    nonOpaque++;
                }
            }

            return nonOpaque >= Math.Max(1, total / 30);
        }

        private static byte ComputeFallbackTiltedCardAlpha(int x, int y, int width, int height)
        {
            float nx = ((x + 0.5f) / width) - 0.5f;
            float ny = ((y + 0.5f) / height) - 0.5f;
            const float cosA = 0.9945f;
            const float sinA = -0.1045f;
            float rx = (nx * cosA) - (ny * sinA);
            float ry = (nx * sinA) + (ny * cosA);
            return (MathF.Abs(rx) <= 0.44f && MathF.Abs(ry) <= 0.42f) ? (byte)255 : (byte)0;
        }

        private static byte[] EncodeJpeg(BitmapSource bitmap, int quality)
        {
            JpegBitmapEncoder encoder = new() { QualityLevel = Math.Clamp(quality, 1, 100) };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using MemoryStream ms = new();
            encoder.Save(ms);
            return ms.ToArray();
        }
    }
}
