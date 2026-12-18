namespace TextureSwapper.Services.Composers
{
    public sealed class CustomShotEffectInfo
    {
        public string Key { get; init; } = "Original";
        public string Name { get; init; } = "Original Template";
        public string Description { get; init; } = "Uses the default game shot texture.";
        public double SignatureHue { get; init; }
        public double SignatureSaturation { get; init; } = 100.0;
        public double SignatureBrightness { get; init; } = 0.0;
        public double SignatureContrast { get; init; } = 1.0;
    }

    public static class CustomShotTextureGenerator
    {
        public const string OriginalKey = "Original";
        public const string SignatureKey = "Signature";

        public static IReadOnlyList<CustomShotEffectInfo> GetEffectsForTurret(string turret)
        {
            CustomShotEffectInfo original = new()
            {
                Key = OriginalKey,
                Name = "Original Template",
                Description = "Standard game sprite & alpha mask.",
            };

            CustomShotEffectInfo? sig = turret.ToLowerInvariant() switch
            {
                "twins" => new()
                {
                    Key = SignatureKey,
                    Name = "Matrix Blaster",
                    Description = "Green LED rays & falling digital code trails.",
                    SignatureHue = 135,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.2,
                },
                "ricochet" => new()
                {
                    Key = SignatureKey,
                    Name = "Cyber Shuriken",
                    Description = "Spinning 6-blade energy discs & hex bounce rings.",
                    SignatureHue = 185,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.2,
                },
                "railgun" => new()
                {
                    Key = SignatureKey,
                    Name = "Quantum Helix",
                    Description = "Twin-rail quantum core with double-helix strands.",
                    SignatureHue = 275,
                    SignatureSaturation = 100,
                    SignatureBrightness = 15,
                    SignatureContrast = 1.2,
                },
                "vulcan" => new()
                {
                    Key = SignatureKey,
                    Name = "Hyper-LED Tracers",
                    Description = "Segmented cyber-laser bolts & geometric muzzle flare.",
                    SignatureHue = 140,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.2,
                },
                "isida" => new()
                {
                    Key = SignatureKey,
                    Name = "Nano-Circuit Stream",
                    Description = "Flowing digital data-nodes & hex pulse rings.",
                    SignatureHue = 325,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.15,
                },
                "shaft" => new()
                {
                    Key = SignatureKey,
                    Name = "Orbital Rangefinder",
                    Description = "Twin-rail sniper trail with tick marks & crosshair dot.",
                    SignatureHue = 0,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.2,
                },
                "firebird" => new()
                {
                    Key = SignatureKey,
                    Name = "Plasma Grid",
                    Description = "Hexagonal plasma cells & digital ember clusters.",
                    SignatureHue = 25,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.2,
                },
                "freeze" => new()
                {
                    Key = SignatureKey,
                    Name = "Cryo-Crystal",
                    Description = "Sharp 6-pointed ice crystals & fractal frost shards.",
                    SignatureHue = 195,
                    SignatureSaturation = 95,
                    SignatureBrightness = 15,
                    SignatureContrast = 1.2,
                },
                "hammer" => new()
                {
                    Key = SignatureKey,
                    Name = "Laser Flechette",
                    Description = "Needle-sharp energy flechettes & geometric fan blast.",
                    SignatureHue = 45,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.2,
                },
                "smoky" => new()
                {
                    Key = SignatureKey,
                    Name = "Shock-Slug",
                    Description = "Concentric kinetic shock-rings & 4-point star crits.",
                    SignatureHue = 32,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.2,
                },
                "thunder" => new()
                {
                    Key = SignatureKey,
                    Name = "EMP Nova",
                    Description = "Expanding EMP hex-rings & electric arc bursts.",
                    SignatureHue = 210,
                    SignatureSaturation = 100,
                    SignatureBrightness = 10,
                    SignatureContrast = 1.2,
                },
                "dust" or "other effects" => new()
                {
                    Key = SignatureKey,
                    Name = "Cyber Grid Dust",
                    Description = "Digital pixel-dissipating dust & neon ripples.",
                    SignatureHue = 175,
                    SignatureSaturation = 100,
                    SignatureBrightness = 5,
                    SignatureContrast = 1.15,
                },
                _ => null,
            };

            return sig == null ? [original] : [original, sig];
        }

        public static (
            BaseShotEffectComposer.CachedTextureData Gray,
            BaseShotEffectComposer.CachedTextureData Alpha
        ) Generate(string turret, string componentKey, int width, int height)
        {
            double[] grayBuf = new double[width * height];
            double[] alphaBuf = new double[width * height];

            string t = turret.ToLowerInvariant();
            string c = componentKey.ToLowerInvariant();

            switch (t)
            {
                case "twins":
                    if (c.Contains("end"))
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 4, 16, (g, a, cw, ch, ox, oy, f) =>
                            DrawMatrixBurstCell(g, a, width, cw, ch, ox, oy, f / 15.0));
                    }
                    else
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 4, 10, (g, a, cw, ch, ox, oy, f) =>
                            DrawMatrixBoltCell(g, a, width, cw, ch, ox, oy, f));
                    }
                    break;

                case "ricochet":
                    if (c.Contains("spark"))
                    {
                        DrawSegmentedStrips(grayBuf, alphaBuf, width, height, 2, 16);
                    }
                    else if (c.Contains("bounce"))
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 4, 16, (g, a, cw, ch, ox, oy, f) =>
                            DrawHexRingCell(g, a, width, cw, ch, ox, oy, f / 15.0, 6));
                    }
                    else
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 4, 10, (g, a, cw, ch, ox, oy, f) =>
                            DrawShurikenCell(g, a, width, cw, ch, ox, oy, f * 0.45));
                    }
                    break;

                case "railgun":
                    if (c.Contains("spiral"))
                    {
                        DrawDoubleHelixBeam(grayBuf, alphaBuf, width, height, 3.0);
                    }
                    else if (c.Contains("core"))
                    {
                        DrawTwinRailBeam(grayBuf, alphaBuf, width, height, addTicks: true);
                    }
                    else
                    {
                        DrawDiamondOrb(grayBuf, alphaBuf, width, height, c.Contains("2") ? 0.78 : 0.0);
                    }
                    break;

                case "vulcan":
                    if (c.Contains("tracer"))
                    {
                        DrawLedTracerStrips(grayBuf, alphaBuf, width, height, 5);
                    }
                    else if (c.Contains("overheat") || c.Contains("smoke"))
                    {
                        DrawCyberSparks(grayBuf, alphaBuf, width, height);
                    }
                    else
                    {
                        DrawStarBurst(grayBuf, alphaBuf, width, height, 8, 0.0);
                    }
                    break;

                case "isida":
                    if (c.Contains("beam") || c.Contains("shaft"))
                    {
                        DrawCircuitStream(grayBuf, alphaBuf, width, height);
                    }
                    else if (c.Contains("flare"))
                    {
                        DrawTwinRailBeam(grayBuf, alphaBuf, width, height, addTicks: false);
                    }
                    else
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 2, 8, (g, a, cw, ch, ox, oy, f) =>
                            DrawHexRingCell(g, a, width, cw, ch, ox, oy, f / 7.0, 6));
                    }
                    break;

                case "shaft":
                    if (c.Contains("trail"))
                    {
                        DrawTwinRailBeam(grayBuf, alphaBuf, width, height, addTicks: true);
                    }
                    else if (c.Contains("laser"))
                    {
                        DrawCrosshairDot(grayBuf, alphaBuf, width, height);
                    }
                    else
                    {
                        DrawStarBurst(grayBuf, alphaBuf, width, height, 6, 0.25);
                    }
                    break;

                case "firebird":
                    if (c.Contains("muzzle"))
                    {
                        DrawSegmentedStrips(grayBuf, alphaBuf, width, height, 1, 10);
                    }
                    else
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 4, 16, (g, a, cw, ch, ox, oy, f) =>
                            DrawPlasmaHexCell(g, a, width, cw, ch, ox, oy, f));
                    }
                    break;

                case "freeze":
                    if (c.Contains("end"))
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 2, 8, (g, a, cw, ch, ox, oy, f) =>
                            DrawCryoCrystalCell(g, a, width, cw, ch, ox, oy, f * 0.2, 0.35 + (f / 12.0)));
                    }
                    else
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 4, 16, (g, a, cw, ch, ox, oy, f) =>
                            DrawCryoCrystalCell(g, a, width, cw, ch, ox, oy, f * 0.15, 0.7));
                    }
                    break;

                case "hammer":
                    if (c.Contains("trail"))
                    {
                        DrawTwinRailBeam(grayBuf, alphaBuf, width, height, addTicks: false);
                    }
                    else if (c.Contains("sparkle"))
                    {
                        DrawCrosshairDot(grayBuf, alphaBuf, width, height);
                    }
                    else if (c.Contains("smoke"))
                    {
                        DrawHexRingCell(grayBuf, alphaBuf, width, width, height, 0, 0, 0.45, 6);
                    }
                    else
                    {
                        DrawFlechetteFan(grayBuf, alphaBuf, width, height);
                    }
                    break;

                case "smoky":
                    if (c.Contains("crit"))
                    {
                        DrawStarBurst(grayBuf, alphaBuf, width, height, 4, 0.0);
                        DrawHexRingCell(grayBuf, alphaBuf, width, width, height, 0, 0, 0.55, 16);
                    }
                    else
                    {
                        DrawStarBurst(grayBuf, alphaBuf, width, height, 6, 0.0);
                    }
                    break;

                case "thunder":
                    if (c.Contains("head") || c.Contains("flash"))
                    {
                        DrawDiamondOrb(grayBuf, alphaBuf, width, height, 0.0);
                    }
                    else if (c.Contains("shaft"))
                    {
                        DrawTwinRailBeam(grayBuf, alphaBuf, width, height, addTicks: true);
                    }
                    else if (c.Contains("ring") || c.Contains("shockwave"))
                    {
                        DrawHexRingCell(grayBuf, alphaBuf, width, width, height, 0, 0, 0.55, 8);
                    }
                    else if (width >= 1024 && height >= 1024)
                    {
                        RenderGrid(grayBuf, alphaBuf, width, height, 4, 4, 16, (g, a, cw, ch, ox, oy, f) =>
                            DrawHexRingCell(g, a, width, cw, ch, ox, oy, f / 15.0, 8));
                    }
                    else
                    {
                        DrawCyberSparks(grayBuf, alphaBuf, width, height);
                    }
                    break;

                default:
                    if (width > height * 2)
                    {
                        DrawLedTracerStrips(grayBuf, alphaBuf, width, height, 1);
                    }
                    else
                    {
                        DrawCyberSparks(grayBuf, alphaBuf, width, height);
                    }
                    break;
            }

            return (ToCachedData(grayBuf, width, height), ToCachedData(alphaBuf, width, height));
        }

        private static BaseShotEffectComposer.CachedTextureData ToCachedData(
            double[] buf,
            int width,
            int height
        )
        {
            byte[] pixels = new byte[width * height * 4];
            for (int i = 0; i < buf.Length; i++)
            {
                byte v = (byte)Math.Clamp(buf[i] * 255.0, 0, 255);
                int o = i * 4;
                pixels[o] = v;
                pixels[o + 1] = v;
                pixels[o + 2] = v;
                pixels[o + 3] = 255;
            }
            return new BaseShotEffectComposer.CachedTextureData
            {
                Width = width,
                Height = height,
                Pixels = pixels,
            };
        }

        private static void RenderGrid(
            double[] g,
            double[] a,
            int totalW,
            int totalH,
            int cols,
            int rows,
            int frameCount,
            Action<double[], double[], int, int, int, int, int> drawCell
        )
        {
            int cw = totalW / cols;
            int ch = totalH / rows;
            for (int f = 0; f < frameCount; f++)
            {
                int col = f % cols;
                int row = f / cols;
                drawCell(g, a, cw, ch, col * cw, row * ch, f);
            }
        }

        private static void Plot(double[] g, double[] a, int stride, int x, int y, double gray, double alpha)
        {
            if (x < 0 || y < 0 || (y * stride) + x >= g.Length || x >= stride)
            {
                return;
            }
            int idx = (y * stride) + x;
            if (gray > g[idx])
            {
                g[idx] = Math.Min(1.0, gray);
            }

            if (alpha > a[idx])
            {
                a[idx] = Math.Min(1.0, alpha);
            }
        }

        private static void DrawMatrixBoltCell(
            double[] g,
            double[] a,
            int stride,
            int cw,
            int ch,
            int ox,
            int oy,
            int frame
        )
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            double phase = frame * 0.7;

            for (int y = 8; y < ch - 8; y++)
            {
                for (int x = 8; x < cw - 8; x++)
                {
                    double dx = (x - cx) / (cw * 0.42);
                    double dy = (y - cy) / (ch * 0.42);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    if (r > 1.0)
                    {
                        continue;
                    }

                    double rayH = Math.Exp(-Math.Pow(Math.Abs(dy) * 7.5, 2)) * (1.0 - Math.Abs(dx));
                    double rayV = Math.Exp(-Math.Pow(Math.Abs(dx) * 9.0, 2)) * (1.0 - Math.Abs(dy));
                    double core = Math.Exp(-r * r * 14.0);

                    int colIdx = x / 10;
                    int rowIdx = (y + (frame * 14) + (colIdx * 23)) / 10;
                    uint h = Hash((uint)colIdx, (uint)rowIdx);
                    double rain = (h & 0xFF) > 175 && Math.Abs(dx) < 0.75 && Math.Abs(dy) < 0.75
                        ? (0.55 + (0.45 * ((h >> 8) & 0xFF) / 255.0)) * (1.0 - (r * 0.6))
                        : 0.0;

                    double pulse = 0.85 + (0.15 * Math.Sin(phase + (r * 6.0)));
                    double val = Math.Clamp((core + (rayH * 0.95) + (rayV * 0.75) + (rain * 0.85)) * pulse, 0.0, 1.0);
                    double alp = Math.Clamp(Math.Max(core, Math.Max(rayH, Math.Max(rayV, rain))) * 1.15, 0.0, 1.0);
                    Plot(g, a, stride, ox + x, oy + y, val, alp);
                }
            }
        }

        private static void DrawMatrixBurstCell(
            double[] g,
            double[] a,
            int stride,
            int cw,
            int ch,
            int ox,
            int oy,
            double t
        )
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            double radius = 0.18 + (t * 0.75);
            double fade = 1.0 - (t * 0.75);

            for (int y = 4; y < ch - 4; y++)
            {
                for (int x = 4; x < cw - 4; x++)
                {
                    double dx = (x - cx) / (cw * 0.45);
                    double dy = (y - cy) / (ch * 0.45);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    if (r > 1.0)
                    {
                        continue;
                    }

                    double ring = Math.Exp(-Math.Pow((r - radius) * 10.0, 2));
                    int bx = x / 6;
                    int by = y / 6;
                    double pixelMask = (Hash((uint)bx, (uint)by) & 1) == 0 ? 1.0 : 0.45;
                    double rays = Math.Exp(-Math.Pow(Math.Min(Math.Abs(dx), Math.Abs(dy)) * 11.0, 2)) * (1.0 - r);
                    double val = Math.Clamp(((ring * pixelMask) + rays) * fade, 0.0, 1.0);
                    Plot(g, a, stride, ox + x, oy + y, val, Math.Min(1.0, val * 1.2));
                }
            }
        }

        private static void DrawShurikenCell(
            double[] g,
            double[] a,
            int stride,
            int cw,
            int ch,
            int ox,
            int oy,
            double angleOffset
        )
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;

            for (int y = 4; y < ch - 4; y++)
            {
                for (int x = 4; x < cw - 4; x++)
                {
                    double dx = (x - cx) / (cw * 0.45);
                    double dy = (y - cy) / (ch * 0.45);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    if (r > 1.0)
                    {
                        continue;
                    }

                    double ang = Math.Atan2(dy, dx) + angleOffset;
                    double blades = Math.Pow(Math.Max(0.0, Math.Cos(ang * 6.0)), 3.0) * Math.Exp(-r * 1.8);
                    double outerRing = Math.Exp(-Math.Pow((r - 0.72) * 14.0, 2));
                    double core = Math.Exp(-r * r * 18.0);
                    double val = Math.Clamp(core + (blades * 0.95) + (outerRing * 0.8), 0.0, 1.0);
                    Plot(g, a, stride, ox + x, oy + y, val, Math.Min(1.0, val * 1.25));
                }
            }
        }

        private static void DrawHexRingCell(
            double[] g,
            double[] a,
            int stride,
            int cw,
            int ch,
            int ox,
            int oy,
            double t,
            int sides
        )
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            double targetR = 0.20 + (t * 0.68);
            double fade = 1.0 - (t * 0.45);

            for (int y = 2; y < ch - 2; y++)
            {
                for (int x = 2; x < cw - 2; x++)
                {
                    double dx = (x - cx) / (cw * 0.46);
                    double dy = (y - cy) / (ch * 0.46);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    if (r > 1.0)
                    {
                        continue;
                    }

                    double ang = Math.Atan2(dy, dx);
                    double sector = 2.0 * Math.PI / sides;
                    double polyR = r * Math.Cos((((ang % sector) + sector) % sector) - (sector * 0.5));
                    double ring1 = Math.Exp(-Math.Pow((polyR - targetR) * 15.0, 2));
                    double ring2 = Math.Exp(-Math.Pow((polyR - (targetR * 0.55)) * 18.0, 2)) * 0.6;
                    double val = Math.Clamp((ring1 + ring2) * fade, 0.0, 1.0);
                    Plot(g, a, stride, ox + x, oy + y, val, Math.Min(1.0, val * 1.3));
                }
            }
        }

        private static void DrawDoubleHelixBeam(double[] g, double[] a, int w, int h, double cycles)
        {
            for (int y = 0; y < h; y++)
            {
                double v = (double)y / Math.Max(1, h - 1);
                double s1 = 0.5 + (0.28 * Math.Sin(v * Math.PI * 2.0 * cycles));
                double s2 = 0.5 - (0.28 * Math.Sin(v * Math.PI * 2.0 * cycles));

                for (int x = 0; x < w; x++)
                {
                    double u = (double)x / Math.Max(1, w - 1);
                    double d1 = Math.Exp(-Math.Pow((u - s1) * 14.0, 2));
                    double d2 = Math.Exp(-Math.Pow((u - s2) * 14.0, 2));
                    double center = Math.Exp(-Math.Pow((u - 0.5) * 10.0, 2)) * 0.65;
                    double val = Math.Clamp(d1 + d2 + center, 0.0, 1.0);
                    Plot(g, a, w, x, y, val, val);
                }
            }
        }

        private static void DrawTwinRailBeam(double[] g, double[] a, int w, int h, bool addTicks)
        {
            bool horizontal = w > h;
            int len = horizontal ? w : h;
            int thick = horizontal ? h : w;

            for (int l = 0; l < len; l++)
            {
                _ = (double)l / Math.Max(1, len - 1);
                bool isTick = addTicks && (l % 24 < 4);
                for (int k = 0; k < thick; k++)
                {
                    double u = (double)k / Math.Max(1, thick - 1);
                    double rail1 = Math.Exp(-Math.Pow((u - 0.32) * 14.0, 2));
                    double rail2 = Math.Exp(-Math.Pow((u - 0.68) * 14.0, 2));
                    double core = Math.Exp(-Math.Pow((u - 0.5) * 8.0, 2)) * 0.8;
                    double tickGlow = isTick ? Math.Exp(-Math.Pow((u - 0.5) * 4.5, 2)) * 0.7 : 0.0;
                    double val = Math.Clamp(rail1 + rail2 + core + tickGlow, 0.0, 1.0);
                    if (horizontal)
                    {
                        Plot(g, a, w, l, k, val, val);
                    }
                    else
                    {
                        Plot(g, a, w, k, l, val, val);
                    }
                }
            }
        }

        private static void DrawLedTracerStrips(double[] g, double[] a, int w, int h, int strips)
        {
            int sh = Math.Max(1, h / strips);
            for (int s = 0; s < strips; s++)
            {
                int oy = s * sh;
                for (int y = 0; y < sh; y++)
                {
                    double v = ((double)y / sh) - 0.5;
                    double beamY = Math.Exp(-v * v * 28.0);
                    for (int x = 0; x < w; x++)
                    {
                        double u = (double)x / Math.Max(1, w - 1);
                        double seg = ((x + (s * 13)) % 28) < 18 ? 1.0 : 0.25;
                        double head = Math.Exp(-Math.Pow((u - 0.85) * 8.0, 2));
                        double taper = Math.Clamp(u * 1.4, 0.0, 1.0);
                        double val = Math.Clamp(beamY * ((seg * taper * 0.85) + head), 0.0, 1.0);
                        Plot(g, a, w, x, oy + y, val, Math.Min(1.0, val * 1.2));
                    }
                }
            }
        }

        private static void DrawSegmentedStrips(double[] g, double[] a, int w, int h, int rows, int segments)
        {
            int cellW = Math.Max(1, w / segments);
            int cellH = Math.Max(1, h / rows);
            for (int r = 0; r < rows; r++)
            {
                for (int s = 0; s < segments; s++)
                {
                    DrawMatrixBoltCell(g, a, w, cellW, cellH, s * cellW, r * cellH, r + s);
                }
            }
        }

        private static void DrawCircuitStream(double[] g, double[] a, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                double v = (double)y / Math.Max(1, h - 1);
                for (int x = 0; x < w; x++)
                {
                    double u = ((double)x / Math.Max(1, w - 1)) - 0.5;
                    double core = Math.Exp(-u * u * 30.0);
                    double node = Math.Exp(-Math.Pow((v * 8.0 % 1.0) - 0.5, 2) * 20.0) * Math.Exp(-u * u * 12.0);
                    double sideRails = Math.Exp(-Math.Pow((Math.Abs(u) - 0.26) * 16.0, 2)) * 0.7;
                    double val = Math.Clamp(core + (node * 0.9) + sideRails, 0.0, 1.0);
                    Plot(g, a, w, x, y, val, Math.Min(1.0, val * 1.15));
                }
            }
        }

        private static void DrawDiamondOrb(double[] g, double[] a, int w, int h, double rot)
        {
            double cx = w * 0.5;
            double cy = h * 0.5;
            double cos = Math.Cos(rot);
            double sin = Math.Sin(rot);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    double dx = (x - cx) / (w * 0.45);
                    double dy = (y - cy) / (h * 0.45);
                    double rx = (dx * cos) - (dy * sin);
                    double ry = (dx * sin) + (dy * cos);
                    double manhattan = Math.Abs(rx) + Math.Abs(ry);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    double diamond = Math.Exp(-Math.Pow((manhattan - 0.75) * 12.0, 2));
                    double core = Math.Exp(-r * r * 14.0);
                    double val = Math.Clamp(core + diamond, 0.0, 1.0);
                    Plot(g, a, w, x, y, val, Math.Min(1.0, val * 1.2));
                }
            }
        }

        private static void DrawStarBurst(double[] g, double[] a, int w, int h, int points, double rot)
        {
            double cx = w * 0.5;
            double cy = h * 0.5;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    double dx = (x - cx) / (w * 0.46);
                    double dy = (y - cy) / (h * 0.46);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    if (r > 1.0)
                    {
                        continue;
                    }

                    double ang = Math.Atan2(dy, dx) + rot;
                    double rays = Math.Pow(Math.Abs(Math.Cos(ang * (points * 0.5))), 6.0) * (1.0 - r);
                    double core = Math.Exp(-r * r * 16.0);
                    double val = Math.Clamp(core + rays, 0.0, 1.0);
                    Plot(g, a, w, x, y, val, Math.Min(1.0, val * 1.2));
                }
            }
        }

        private static void DrawCrosshairDot(double[] g, double[] a, int w, int h)
        {
            double cx = w * 0.5;
            double cy = h * 0.5;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    double dx = (x - cx) / (w * 0.45);
                    double dy = (y - cy) / (h * 0.45);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    double ring = Math.Exp(-Math.Pow((r - 0.65) * 12.0, 2));
                    double cross = (Math.Exp(-dx * dx * 35.0) + Math.Exp(-dy * dy * 35.0)) * (1.0 - r);
                    double core = Math.Exp(-r * r * 20.0);
                    double val = Math.Clamp(core + ring + (cross * 0.7), 0.0, 1.0);
                    Plot(g, a, w, x, y, val, Math.Min(1.0, val * 1.3));
                }
            }
        }

        private static void DrawPlasmaHexCell(
            double[] g,
            double[] a,
            int stride,
            int cw,
            int ch,
            int ox,
            int oy,
            int frame
        )
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            for (int y = 4; y < ch - 4; y++)
            {
                for (int x = 4; x < cw - 4; x++)
                {
                    double dx = (x - cx) / (cw * 0.44);
                    double dy = (y - cy) / (ch * 0.44);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    if (r > 1.0)
                    {
                        continue;
                    }

                    double hexPattern = 0.5 + (0.5 * Math.Sin((x * 0.25) + frame) * Math.Cos((y * 0.25) - frame));
                    double core = Math.Exp(-r * r * 6.0);
                    double val = Math.Clamp(core * (0.45 + (0.55 * hexPattern)), 0.0, 1.0);
                    Plot(g, a, stride, ox + x, oy + y, val, Math.Min(1.0, val * 1.25));
                }
            }
        }

        private static void DrawCryoCrystalCell(
            double[] g,
            double[] a,
            int stride,
            int cw,
            int ch,
            int ox,
            int oy,
            double rot,
            double scale
        )
        {
            double cx = cw * 0.5;
            double cy = ch * 0.5;
            for (int y = 4; y < ch - 4; y++)
            {
                for (int x = 4; x < cw - 4; x++)
                {
                    double dx = (x - cx) / (cw * 0.45 * scale);
                    double dy = (y - cy) / (ch * 0.45 * scale);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    if (r > 1.0)
                    {
                        continue;
                    }

                    double ang = Math.Atan2(dy, dx) + rot;
                    double arms = Math.Pow(Math.Abs(Math.Cos(ang * 3.0)), 8.0) * (1.0 - (r * 0.7));
                    double branches = Math.Abs(Math.Sin(r * 16.0)) * Math.Pow(Math.Abs(Math.Cos(ang * 3.0)), 4.0) * (1.0 - r);
                    double core = Math.Exp(-r * r * 14.0);
                    double val = Math.Clamp(core + (arms * 0.9) + (branches * 0.6), 0.0, 1.0);
                    Plot(g, a, stride, ox + x, oy + y, val, Math.Min(1.0, val * 1.25));
                }
            }
        }

        private static void DrawFlechetteFan(double[] g, double[] a, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                double v = (double)y / Math.Max(1, h - 1);
                for (int x = 0; x < w; x++)
                {
                    double u = ((double)x / Math.Max(1, w - 1)) - 0.5;
                    double fan = Math.Abs(u) / Math.Max(0.08, v);
                    double needles = Math.Pow(Math.Abs(Math.Cos(u * 26.0)), 6.0) * (1.0 - v);
                    double mask = fan < 0.7 ? 1.0 - (fan / 0.7) : 0.0;
                    double val = Math.Clamp(mask * (0.4 + (0.6 * needles)), 0.0, 1.0);
                    Plot(g, a, w, x, y, val, Math.Min(1.0, val * 1.25));
                }
            }
        }

        private static void DrawCyberSparks(double[] g, double[] a, int w, int h)
        {
            double cx = w * 0.5;
            double cy = h * 0.5;
            int cell = Math.Max(4, Math.Min(w, h) / 32);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    double dx = (x - cx) / (w * 0.45);
                    double dy = (y - cy) / (h * 0.45);
                    double r = Math.Sqrt((dx * dx) + (dy * dy));
                    if (r > 1.0)
                    {
                        continue;
                    }

                    uint hv = Hash((uint)(x / cell), (uint)(y / cell));
                    double spark = (hv & 0xFF) > 155 ? ((hv >> 8) & 0xFF) / 255.0 : 0.15;
                    double val = Math.Clamp(spark * (1.0 - r), 0.0, 1.0);
                    Plot(g, a, w, x, y, val, Math.Min(1.0, val * 1.3));
                }
            }
        }

        private static uint Hash(uint x, uint y)
        {
            uint h = (x * 374761393u) ^ (y * 668265263u);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }
}
