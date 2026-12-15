namespace TextureSwapper.Core.Models
{
    public enum ShotColorMode
    {
        Solid,
        Rainbow,
        DualTone,
    }

    public enum ShotEffectStyle
    {
        Standard,
        PlasmaCore,
        ElectricArc,
        NeonOutline,
        Pixelated,
        GalaxySparkle,
    }

    public interface IShotColorOptions
    {
        double Hue { get; set; }
        double Saturation { get; set; }
        double Brightness { get; set; }
        double Contrast { get; set; }
        bool Invert { get; set; }
        ShotColorMode ColorMode { get; set; }
        double SecondaryHue { get; set; }
        double SecondarySaturation { get; set; }
        double RainbowCycles { get; set; }
        double CoreGlow { get; set; }
        ShotEffectStyle EffectStyle { get; set; }
        double StyleIntensity { get; set; }
        string CustomEffectKey { get; set; }
    }

    public abstract class ShotColorOptionsBase : IShotColorOptions
    {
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
        public string CustomEffectKey { get; set; } = "Original";
    }
}
