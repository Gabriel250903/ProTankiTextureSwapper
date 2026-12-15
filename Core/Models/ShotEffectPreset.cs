namespace TextureSwapper.Core.Models
{
    public class ShotEffectPreset
    {
        public string Name { get; set; } = string.Empty;
        public string ColorHex { get; set; } = "#FF0000";
        public double Hue { get; set; }
        public double Saturation { get; set; } = 100.0;
        public double Brightness { get; set; } = 0.0;
        public double Contrast { get; set; } = 1.0;
        public bool Invert { get; set; }
        public ShotColorMode ColorMode { get; set; } = ShotColorMode.Solid;
        public double SecondaryHue { get; set; } = 240.0;
        public double SecondarySaturation { get; set; } = 100.0;
        public double RainbowCycles { get; set; } = 1.5;
        public double CoreGlow { get; set; } = 50.0;
        public ShotEffectStyle EffectStyle { get; set; } = ShotEffectStyle.Standard;
        public double StyleIntensity { get; set; } = 50.0;
        public bool IsCustom { get; set; }
    }
}
