using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Commands;
using TextureSwapper.Helpers.Utilities;
using TextureSwapper.Services;
using TextureSwapper.Services.Composers;

namespace TextureSwapper.ViewModels.Base
{
    public abstract class ShotEditorViewModelBase : ViewModelBase
    {
        private static event Action? CustomPresetsChanged;

        private bool _suppressHexSync;
        private bool _suppressPreview;

        public double Hue
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, 0.0, 360.0)))
                {
                    SyncHexFromBsch();
                    TriggerPreviewUpdate();
                }
            }
        }

        public double Saturation
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, 0.0, 200.0)))
                {
                    SyncHexFromBsch();
                    TriggerPreviewUpdate();
                }
            }
        } = 100.0;

        public double Brightness
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, -100.0, 100.0)))
                {
                    SyncHexFromBsch();
                    TriggerPreviewUpdate();
                }
            }
        } = 0.0;

        public double Contrast
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, 0.0, 3.0)))
                {
                    OnPropertyChanged(nameof(DynamicLightHex));
                    TriggerPreviewUpdate();
                }
            }
        } = 1.0;

        public bool Invert
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    OnPropertyChanged(nameof(DynamicLightHex));
                    TriggerPreviewUpdate();
                }
            }
        }

        public ShotColorMode ColorMode
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    OnPropertyChanged(nameof(IsRainbowMode));
                    OnPropertyChanged(nameof(IsDualToneMode));
                    TriggerPreviewUpdate();
                }
            }
        } = ShotColorMode.Solid;

        public bool IsRainbowMode => ColorMode == ShotColorMode.Rainbow;
        public bool IsDualToneMode => ColorMode == ShotColorMode.DualTone;

        public double SecondaryHue
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, 0.0, 360.0)))
                {
                    OnPropertyChanged(nameof(SecondarySwatchBrush));
                    TriggerPreviewUpdate();
                }
            }
        } = 240.0;

        public double SecondarySaturation
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, 0.0, 200.0)))
                {
                    OnPropertyChanged(nameof(SecondarySwatchBrush));
                    TriggerPreviewUpdate();
                }
            }
        } = 100.0;

        public double RainbowCycles
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, 0.25, 6.0)))
                {
                    TriggerPreviewUpdate();
                }
            }
        } = 1.5;

        public double CoreGlow
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, 0.0, 100.0)))
                {
                    TriggerPreviewUpdate();
                }
            }
        } = 50.0;

        public ShotEffectStyle EffectStyle
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    OnPropertyChanged(nameof(HasCustomEffectStyle));
                    TriggerPreviewUpdate();
                }
            }
        } = ShotEffectStyle.Standard;

        public bool HasCustomEffectStyle => EffectStyle != ShotEffectStyle.Standard;

        public double StyleIntensity
        {
            get;
            set
            {
                if (SetProperty(ref field, Math.Clamp(value, 0.0, 100.0)))
                {
                    TriggerPreviewUpdate();
                }
            }
        } = 50.0;

        private string _customEffectKey = CustomShotTextureGenerator.OriginalKey;
        public string CustomEffectKey
        {
            get => _customEffectKey;
            set
            {
                if (SetProperty(ref _customEffectKey, value))
                {
                    TriggerPreviewUpdate();
                }
            }
        }

        private CustomShotEffectInfo? _selectedCustomEffect;
        public CustomShotEffectInfo? SelectedCustomEffect
        {
            get => _selectedCustomEffect;
            set
            {
                if (SetProperty(ref _selectedCustomEffect, value) && value != null)
                {
                    _suppressPreview = true;
                    try
                    {
                        _customEffectKey = value.Key;
                        OnPropertyChanged(nameof(CustomEffectKey));
                        if (value.Key != CustomShotTextureGenerator.OriginalKey)
                        {
                            Hue = value.SignatureHue;
                            Saturation = value.SignatureSaturation;
                            Brightness = value.SignatureBrightness;
                            Contrast = value.SignatureContrast;
                            Invert = false;
                        }
                    }
                    finally
                    {
                        _suppressPreview = false;
                    }

                    SyncHexFromBsch();
                    OnColorOptionsChanged();
                }
            }
        }

        protected virtual string TurretKey => string.Empty;

        public IReadOnlyList<CustomShotEffectInfo> AvailableCustomEffects =>
            CustomShotTextureGenerator.GetEffectsForTurret(TurretKey);

        public bool HasCustomEffects => AvailableCustomEffects.Count > 1;

        public string HexColor
        {
            get;
            set
            {
                if (SetProperty(ref field, value) && !_suppressHexSync)
                {
                    TryApplyHexColor(value);
                }
            }
        } = "#FF0000";

        public Brush PrimarySwatchBrush => CreateBrushFromHsb(Hue, Saturation, Brightness);
        public Brush SecondarySwatchBrush => CreateBrushFromHsb(SecondaryHue, SecondarySaturation, 0.0);

        public string DynamicLightHex
        {
            get
            {
                ShotColorOptionsSnapshot snap = new();
                PopulateColorOptions(snap);
                (string hex, bool isDark) = ShotLightingColorHelper.ComputeFromOptions(snap);
                return isDark ? "#000000 (Dark)" : hex;
            }
        }

        public string PreviewBackdrop
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    OnPropertyChanged(nameof(IsDarkBackdrop));
                    OnPropertyChanged(nameof(IsCheckerBackdrop));
                    OnPropertyChanged(nameof(IsArenaBackdrop));
                }
            }
        } = "Dark";

        public bool IsDarkBackdrop => PreviewBackdrop == "Dark";
        public bool IsCheckerBackdrop => PreviewBackdrop == "Checker";
        public bool IsArenaBackdrop => PreviewBackdrop == "Arena";

        public BitmapSource? PreviewImage
        {
            get;
            set => SetProperty(ref field, value);
        }
        public string NewPresetName
        {
            get;
            set => SetProperty(ref field, value);
        } = string.Empty;

        public IReadOnlyList<ShotColorMode> ColorModes { get; } =
            Enum.GetValues<ShotColorMode>();

        public IReadOnlyList<ShotEffectStyle> EffectStyles { get; } =
            Enum.GetValues<ShotEffectStyle>();

        public IReadOnlyList<ShotEffectPreset> BuiltInPresets { get; } =
            ShotEffectPresetService.GetBuiltInPresets();

        public ObservableCollection<ShotEffectPreset> CustomPresets { get; } = [];

        public ICommand ApplyPresetCommand { get; }
        public ICommand SaveCustomPresetCommand { get; }
        public ICommand DeleteCustomPresetCommand { get; }
        public ICommand ResetBschCommand { get; }
        public ICommand RandomizeBschCommand { get; }
        public ICommand SetBackdropCommand { get; }

        protected ShotEditorViewModelBase()
        {
            ApplyPresetCommand = new RelayCommand(p =>
            {
                if (p is ShotEffectPreset preset)
                {
                    ApplyPreset(preset);
                }
            });
            SaveCustomPresetCommand = new RelayCommand(_ => SaveCurrentAsCustomPreset());
            DeleteCustomPresetCommand = new RelayCommand(p =>
            {
                if (p is ShotEffectPreset preset)
                {
                    DeleteCustomPreset(preset);
                }
            });
            ResetBschCommand = new RelayCommand(_ => ResetBsch());
            RandomizeBschCommand = new RelayCommand(_ => RandomizeBsch());
            SetBackdropCommand = new RelayCommand(p =>
            {
                if (p is string mode && !string.IsNullOrWhiteSpace(mode))
                {
                    PreviewBackdrop = mode;
                }
            });

            ReloadCustomPresets();
            CustomPresetsChanged += ReloadCustomPresets;
            _selectedCustomEffect = AvailableCustomEffects.FirstOrDefault();
            SyncHexFromBsch();
        }

        protected void PopulateColorOptions(IShotColorOptions target)
        {
            target.Hue = Hue;
            target.Saturation = Saturation;
            target.Brightness = Brightness;
            target.Contrast = Contrast;
            target.Invert = Invert;
            target.ColorMode = ColorMode;
            target.SecondaryHue = SecondaryHue;
            target.SecondarySaturation = SecondarySaturation;
            target.RainbowCycles = RainbowCycles;
            target.CoreGlow = CoreGlow;
            target.EffectStyle = EffectStyle;
            target.StyleIntensity = StyleIntensity;
            target.CustomEffectKey = CustomEffectKey;
        }

        protected abstract void OnColorOptionsChanged();

        private void TriggerPreviewUpdate()
        {
            if (_suppressPreview)
            {
                return;
            }

            OnColorOptionsChanged();
        }

        private void ApplyPreset(ShotEffectPreset preset)
        {
            _suppressPreview = true;
            try
            {
                Hue = preset.Hue;
                Saturation = preset.Saturation;
                Brightness = preset.Brightness;
                Contrast = preset.Contrast;
                Invert = preset.Invert;
                ColorMode = preset.ColorMode;
                SecondaryHue = preset.SecondaryHue;
                SecondarySaturation = preset.SecondarySaturation;
                RainbowCycles = preset.RainbowCycles;
                CoreGlow = preset.CoreGlow;
                EffectStyle = preset.EffectStyle;
                StyleIntensity = preset.StyleIntensity;
            }
            finally
            {
                _suppressPreview = false;
            }

            SyncHexFromBsch();
            OnColorOptionsChanged();
        }

        private void ResetBsch()
        {
            _suppressPreview = true;
            try
            {
                Hue = 0.0;
                Saturation = 100.0;
                Brightness = 0.0;
                Contrast = 1.0;
                Invert = false;
                ColorMode = ShotColorMode.Solid;
                SecondaryHue = 240.0;
                SecondarySaturation = 100.0;
                RainbowCycles = 1.5;
                CoreGlow = 50.0;
                EffectStyle = ShotEffectStyle.Standard;
                StyleIntensity = 50.0;
            }
            finally
            {
                _suppressPreview = false;
            }

            SyncHexFromBsch();
            OnColorOptionsChanged();
        }

        private void RandomizeBsch()
        {
            _suppressPreview = true;
            try
            {
                Hue = Random.Shared.Next(0, 360);
                Saturation = Random.Shared.Next(65, 130);
                Brightness = Random.Shared.Next(-10, 25);
                Contrast = Math.Round(0.9 + (Random.Shared.NextDouble() * 0.6), 1);
                Invert = false;
                SecondaryHue = (Hue + Random.Shared.Next(90, 220)) % 360;
            }
            finally
            {
                _suppressPreview = false;
            }

            SyncHexFromBsch();
            OnColorOptionsChanged();
        }

        private void SaveCurrentAsCustomPreset()
        {
            string name = string.IsNullOrWhiteSpace(NewPresetName)
                ? $"Preset {CustomPresets.Count + 1}"
                : NewPresetName.Trim();

            List<ShotEffectPreset> list = ShotEffectPresetService.LoadCustomPresets();
            _ = list.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            list.Add(
                new ShotEffectPreset
                {
                    Name = name,
                    ColorHex = HexColor,
                    Hue = Hue,
                    Saturation = Saturation,
                    Brightness = Brightness,
                    Contrast = Contrast,
                    Invert = Invert,
                    ColorMode = ColorMode,
                    SecondaryHue = SecondaryHue,
                    SecondarySaturation = SecondarySaturation,
                    RainbowCycles = RainbowCycles,
                    CoreGlow = CoreGlow,
                    EffectStyle = EffectStyle,
                    StyleIntensity = StyleIntensity,
                    IsCustom = true,
                }
            );
            ShotEffectPresetService.SaveCustomPresets(list);
            NewPresetName = string.Empty;
            CustomPresetsChanged?.Invoke();
        }

        private static void DeleteCustomPreset(ShotEffectPreset preset)
        {
            if (!preset.IsCustom)
            {
                return;
            }

            List<ShotEffectPreset> list = ShotEffectPresetService.LoadCustomPresets();
            _ = list.RemoveAll(p => p.Name.Equals(preset.Name, StringComparison.OrdinalIgnoreCase));
            ShotEffectPresetService.SaveCustomPresets(list);
            CustomPresetsChanged?.Invoke();
        }

        private void ReloadCustomPresets()
        {
            CustomPresets.Clear();
            foreach (ShotEffectPreset p in ShotEffectPresetService.LoadCustomPresets())
            {
                CustomPresets.Add(p);
            }
        }

        private void SyncHexFromBsch()
        {
            _suppressHexSync = true;
            try
            {
                ShotColorOptionsSnapshot snap = new();
                PopulateColorOptions(snap);
                (string hex, _) = ShotLightingColorHelper.ComputeFromOptions(snap);
                HexColor = hex;
                OnPropertyChanged(nameof(PrimarySwatchBrush));
                OnPropertyChanged(nameof(DynamicLightHex));
            }
            finally
            {
                _suppressHexSync = false;
            }
        }

        private void TryApplyHexColor(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return;
            }

            string clean = hex.Trim().TrimStart('#');
            if (clean.Length != 6 || !uint.TryParse(clean, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
            {
                return;
            }

            double r = ((rgb >> 16) & 0xFF) / 255.0;
            double g = ((rgb >> 8) & 0xFF) / 255.0;
            double b = (rgb & 0xFF) / 255.0;

            ColorHelper.RgbToHsl(r, g, b, out double h, out double s, out double l);
            _suppressPreview = true;
            _suppressHexSync = true;
            try
            {
                Hue = Math.Round(h * 360.0);
                Saturation = Math.Round(s * 100.0);
                Brightness = Math.Round((l - 0.5) * 100.0);
                OnPropertyChanged(nameof(PrimarySwatchBrush));
                OnPropertyChanged(nameof(DynamicLightHex));
            }
            finally
            {
                _suppressHexSync = false;
                _suppressPreview = false;
            }

            OnColorOptionsChanged();
        }

        private static Brush CreateBrushFromHsb(double hue, double sat, double bri)
        {
            ShotColorOptionsSnapshot snap = new()
            {
                Hue = hue,
                Saturation = sat,
                Brightness = bri,
                Contrast = 1.0,
            };
            (string hex, _) = ShotLightingColorHelper.ComputeFromOptions(snap);
            try
            {
                Color c = (Color)ColorConverter.ConvertFromString(hex);
                SolidColorBrush brush = new(c);
                brush.Freeze();
                return brush;
            }
            catch
            {
                return Brushes.Red;
            }
        }

        private sealed class ShotColorOptionsSnapshot : ShotColorOptionsBase
        {
        }
    }
}
