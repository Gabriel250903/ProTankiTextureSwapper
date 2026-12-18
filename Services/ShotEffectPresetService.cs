using Serilog;
using System.IO;
using System.Text.Json;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services
{
    public static class ShotEffectPresetService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
        };

        private static string CustomPresetsPath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shot_effect_presets.json");

        public static IReadOnlyList<ShotEffectPreset> GetBuiltInPresets()
        {
            return [
                new() { Name = "Crimson", ColorHex = "#FF1E1E", Hue = 0, Saturation = 100, Brightness = 0, Contrast = 1.0 },
                new() { Name = "Solar", ColorHex = "#FF8C00", Hue = 33, Saturation = 100, Brightness = 5, Contrast = 1.1 },
                new() { Name = "Toxic", ColorHex = "#22FF44", Hue = 130, Saturation = 100, Brightness = 0, Contrast = 1.1 },
                new() { Name = "Plasma", ColorHex = "#00F0FF", Hue = 184, Saturation = 100, Brightness = 5, Contrast = 1.1 },
                new() { Name = "Cobalt", ColorHex = "#1E6BFF", Hue = 219, Saturation = 100, Brightness = 0, Contrast = 1.1 },
                new() { Name = "Amethyst", ColorHex = "#B026FF", Hue = 278, Saturation = 100, Brightness = 0, Contrast = 1.1 },
                new() { Name = "Sakura", ColorHex = "#FF4DB8", Hue = 324, Saturation = 95, Brightness = 10, Contrast = 1.0 },
                new() { Name = "White", ColorHex = "#FFFFFF", Hue = 0, Saturation = 0, Brightness = 25, Contrast = 1.2 },
                new() { Name = "Darkness", ColorHex = "#181818", Hue = 0, Saturation = 0, Brightness = -95, Contrast = 1.5 },
                new()
                {
                    Name = "Rainbow",
                    ColorHex = "#FF00FF",
                    Hue = 0,
                    Saturation = 100,
                    Brightness = 5,
                    Contrast = 1.1,
                    ColorMode = ShotColorMode.Rainbow,
                    RainbowCycles = 1.5,
                },
                new()
                {
                    Name = "Cyber Arc",
                    ColorHex = "#00FFFF",
                    Hue = 185,
                    Saturation = 100,
                    Brightness = 10,
                    Contrast = 1.2,
                    ColorMode = ShotColorMode.DualTone,
                    SecondaryHue = 305,
                    SecondarySaturation = 100,
                    EffectStyle = ShotEffectStyle.ElectricArc,
                    StyleIntensity = 75,
                },
            ];
        }

        public static List<ShotEffectPreset> LoadCustomPresets()
        {
            try
            {
                if (!File.Exists(CustomPresetsPath))
                {
                    return [];
                }

                string json = File.ReadAllText(CustomPresetsPath);
                List<ShotEffectPreset>? list = JsonSerializer.Deserialize<List<ShotEffectPreset>>(
                    json,
                    JsonOptions
                );
                if (list == null)
                {
                    return [];
                }

                foreach (ShotEffectPreset p in list)
                {
                    p.IsCustom = true;
                }
                return list;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to load custom shot effect presets.");
                return [];
            }
        }

        public static void SaveCustomPresets(IEnumerable<ShotEffectPreset> presets)
        {
            try
            {
                List<ShotEffectPreset> toSave = presets.Where(p => p.IsCustom).ToList();
                string json = JsonSerializer.Serialize(toSave, JsonOptions);
                File.WriteAllText(CustomPresetsPath, json);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to save custom shot effect presets.");
            }
        }
    }
}
