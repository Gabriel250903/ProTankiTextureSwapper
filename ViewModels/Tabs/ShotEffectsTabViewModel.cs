using Serilog;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Commands;
using TextureSwapper.ViewModels.Base;
using Wpf.Ui.Controls;

namespace TextureSwapper.ViewModels.Tabs
{
    public class ShotEffectsTabViewModel : ViewModelBase
    {
        private readonly MainViewModel _mainVM;
        private List<ShotEffectModel> _allShotEffects = [];
        private RicochetShotViewModel? _ricochetShot;
        private FreezeShotViewModel? _freezeShot;
        private TwinsShotViewModel? _twinsShot;
        private FirebirdShotViewModel? _firebirdShot;
        private RailgunShotViewModel? _railgunShot;
        private HammerShotViewModel? _hammerShot;
        private IsidaShotViewModel? _isidaShot;
        private ShaftShotViewModel? _shaftShot;
        private VulcanShotViewModel? _vulcanShot;
        private ThunderShotViewModel? _thunderShot;
        private DustEffectViewModel? _dustEffect;
        private SmokyShotViewModel? _smokyShot;

        public RicochetShotViewModel RicochetShot =>
            _ricochetShot ??= new RicochetShotViewModel(_mainVM.RicochetShotComposer, _mainVM);
        public FreezeShotViewModel FreezeShot =>
            _freezeShot ??= new FreezeShotViewModel(_mainVM.FreezeShotComposer, _mainVM);
        public TwinsShotViewModel TwinsShot =>
            _twinsShot ??= new TwinsShotViewModel(_mainVM.TwinsShotComposer, _mainVM);
        public FirebirdShotViewModel FirebirdShot =>
            _firebirdShot ??= new FirebirdShotViewModel(_mainVM.FirebirdShotComposer, _mainVM);
        public RailgunShotViewModel RailgunShot =>
            _railgunShot ??= new RailgunShotViewModel(_mainVM.RailgunShotComposer, _mainVM);
        public HammerShotViewModel HammerShot =>
            _hammerShot ??= new HammerShotViewModel(_mainVM.HammerShotComposer, _mainVM);
        public IsidaShotViewModel IsidaShot =>
            _isidaShot ??= new IsidaShotViewModel(_mainVM.IsidaShotComposer, _mainVM);
        public ShaftShotViewModel ShaftShot =>
            _shaftShot ??= new ShaftShotViewModel(_mainVM.ShaftShotComposer, _mainVM);
        public VulcanShotViewModel VulcanShot =>
            _vulcanShot ??= new VulcanShotViewModel(_mainVM.VulcanShotComposer, _mainVM);
        public ThunderShotViewModel ThunderShot =>
            _thunderShot ??= new ThunderShotViewModel(_mainVM.ThunderShotComposer, _mainVM);
        public DustEffectViewModel DustEffect =>
            _dustEffect ??= new DustEffectViewModel(_mainVM.DustEffectComposer, _mainVM);
        public SmokyShotViewModel SmokyShot =>
            _smokyShot ??= new SmokyShotViewModel(_mainVM.SmokyShotComposer, _mainVM);
        public ObservableCollection<string> ShotEffectTurrets { get; } = [];
        public ObservableCollection<ShotEffectModel> FilteredShotEffects { get; } = [];
        public ObservableCollection<string> BlendModes { get; } =
        ["Normal", "Multiply", "Screen", "Overlay", "Additive"];

        public string SelectedShotEffectTurret
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    FilterShotEffects();
                    OnPropertyChanged(nameof(IsCustomRicochetSelected));
                    OnPropertyChanged(nameof(IsCustomFreezeSelected));
                    OnPropertyChanged(nameof(IsCustomTwinsSelected));
                    OnPropertyChanged(nameof(IsCustomFirebirdSelected));
                    OnPropertyChanged(nameof(IsCustomRailgunSelected));
                    OnPropertyChanged(nameof(IsCustomHammerSelected));
                    OnPropertyChanged(nameof(IsCustomIsidaSelected));
                    OnPropertyChanged(nameof(IsCustomShaftSelected));
                    OnPropertyChanged(nameof(IsCustomVulcanSelected));
                    OnPropertyChanged(nameof(IsCustomThunderSelected));
                    OnPropertyChanged(nameof(IsCustomDustSelected));
                    OnPropertyChanged(nameof(IsCustomOtherEffectsSelected));
                    OnPropertyChanged(nameof(IsCustomSmokySelected));
                    OnPropertyChanged(nameof(IsPremiumLockedForCurrentTurret));
                }
            }
        } = string.Empty;

        public ShotEffectModel? SelectedShotEffect
        {
            get;
            set => SetProperty(ref field, value);
        }

        public bool IsCustomRicochetSelected =>
            SelectedShotEffectTurret.Equals("Ricochet", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomFreezeSelected =>
            SelectedShotEffectTurret.Equals("Freeze", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomTwinsSelected =>
            SelectedShotEffectTurret.Equals("Twins", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomFirebirdSelected =>
            SelectedShotEffectTurret.Equals("Firebird", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomRailgunSelected =>
            SelectedShotEffectTurret.Equals("Railgun", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomHammerSelected =>
            SelectedShotEffectTurret.Equals("Hammer", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomIsidaSelected =>
            SelectedShotEffectTurret.Equals("Isida", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomShaftSelected =>
            SelectedShotEffectTurret.Equals("Shaft", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomVulcanSelected =>
            SelectedShotEffectTurret.Equals("Vulcan", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomThunderSelected =>
            SelectedShotEffectTurret.Equals("Thunder", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomOtherEffectsSelected =>
            SelectedShotEffectTurret.Equals("Other effects", StringComparison.OrdinalIgnoreCase)
            || SelectedShotEffectTurret.Equals("Dust Effect", StringComparison.OrdinalIgnoreCase);
        public bool IsCustomDustSelected => IsCustomOtherEffectsSelected;
        public bool IsCustomSmokySelected =>
            SelectedShotEffectTurret.Equals("Smoky", StringComparison.OrdinalIgnoreCase);

        public bool IsPremiumUnlocked => _mainVM.PremiumService.IsPremiumUnlocked;
        public bool IsPremiumLocked => !IsPremiumUnlocked;
        public bool IsPremiumLockedForCurrentTurret => false;

        public void NotifyPremiumChanged()
        {
            OnPropertyChanged(nameof(IsPremiumUnlocked));
            OnPropertyChanged(nameof(IsPremiumLocked));
            OnPropertyChanged(nameof(IsPremiumLockedForCurrentTurret));
        }

        public ICommand BuyPremiumCommand { get; }
        public ICommand OpenSettingsCommand { get; }

        public ICommand SwapShotEffectCommand { get; }
        public ICommand ToggleShotEffectSelectionCommand { get; }
        public ICommand SelectTurretCommand { get; }

        public ShotEffectsTabViewModel(MainViewModel mainVM)
        {
            _mainVM = mainVM;

            BuyPremiumCommand = new RelayCommand(_ =>
            {
                try
                {
                    _ = Process.Start(
                        new ProcessStartInfo
                        {
                            FileName = TextureSwapper.Core.Constants.PayhipBuyUrl,
                            UseShellExecute = true,
                        }
                    );
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Failed to open premium link.");
                }
            });

            OpenSettingsCommand = new RelayCommand(_ =>
            {
                _mainVM.OpenSettingsCommand.Execute(null);
            });

            _mainVM.PremiumService.PremiumStatusChanged += (_, _) =>
            {
                Application.Current?.Dispatcher.Invoke(NotifyPremiumChanged);
            };

            SwapShotEffectCommand = new AsyncRelayCommand(ExecuteSwapShotEffect, _ =>
                !_mainVM.IsLoading && _allShotEffects.Any(e => e.IsSelected)
            );
            ToggleShotEffectSelectionCommand = new RelayCommand(ExecuteToggleShotEffectSelection);
            SelectTurretCommand = new RelayCommand(t =>
            {
                if (t is string turret && !string.IsNullOrWhiteSpace(turret))
                {
                    SelectedShotEffectTurret = turret;
                }
            });
        }

        public async Task LoadShotEffectsAsync()
        {
            bool manageLoading = !_mainVM.IsLoading;
            try
            {
                if (manageLoading)
                {
                    _mainVM.IsLoading = true;
                }
                List<ShotEffectModel> effects =
                    await _mainVM.SkinSyncService.SyncAndLoadShotEffectsAsync();
                _allShotEffects = effects;

                IOrderedEnumerable<string> turrets = _allShotEffects
                    .Select(e => e.Turret)
                    .Concat([
                        "Ricochet",
                        "Freeze",
                        "Twins",
                        "Firebird",
                        "Railgun",
                        "Hammer",
                        "Isida",
                        "Shaft",
                        "Vulcan",
                        "Thunder",
                        "Other effects",
                        "Smoky",
                    ])
                    .Distinct()
                    .OrderBy(t => t);

                Application.Current?.Dispatcher.Invoke(() =>
                {
                    ShotEffectTurrets.Clear();
                    foreach (string turret in turrets)
                    {
                        ShotEffectTurrets.Add(turret);
                    }

                    SelectedShotEffectTurret = ShotEffectTurrets.FirstOrDefault(t =>
                        t.Equals("Railgun", StringComparison.OrdinalIgnoreCase)
                    )
                        ?? ShotEffectTurrets.FirstOrDefault()
                        ?? string.Empty;
                    FilterShotEffects();
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to load shot effects.");
            }
            finally
            {
                if (manageLoading)
                {
                    _mainVM.IsLoading = false;
                }
            }
        }

        private void FilterShotEffects()
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                FilteredShotEffects.Clear();
                IEnumerable<ShotEffectModel> filtered = _allShotEffects.Where(e =>
                    e.Turret.Equals(SelectedShotEffectTurret, StringComparison.OrdinalIgnoreCase)
                );
                foreach (ShotEffectModel effect in filtered)
                {
                    FilteredShotEffects.Add(effect);
                }
            });
        }

        private void ExecuteToggleShotEffectSelection(object? parameter)
        {
            if (parameter is ShotEffectModel effect)
            {
                effect.IsSelected = !effect.IsSelected;
                Log.Information(
                    $"Toggled selection for shot effect: {effect.Name}. New state: {effect.IsSelected}"
                );

                if (effect.IsSelected)
                {
                    foreach (ShotEffectModel otherEffect in _allShotEffects)
                    {
                        if (
                            otherEffect != effect
                            && otherEffect.Turret == effect.Turret
                            && otherEffect.IsSelected
                        )
                        {
                            otherEffect.IsSelected = false;
                            Log.Information(
                                $"Deselected conflicting shot effect {otherEffect.Name} because {effect.Name} was selected."
                            );
                        }
                    }
                }

                CommandManager.InvalidateRequerySuggested();
            }
        }

        private async Task ExecuteSwapShotEffect(object? parameter)
        {
            if (!await _mainVM.EnsureSafeToOperate())
            {
                return;
            }

            ShotEffectModel? selectedEffect = _allShotEffects.FirstOrDefault(e => e.IsSelected);
            if (selectedEffect == null)
            {
                await _mainVM.NotificationService.ShowAsync(
                    _mainVM.LocalizationService.GetString("Loc_Msg_Error"),
                    _mainVM.LocalizationService.GetString("Loc_Msg_SelectShotEffectWarning"),
                    ControlAppearance.Danger
                );
                return;
            }

            if (
                (
                    selectedEffect.IsPremium
                    || !selectedEffect.Turret.Equals("Railgun", StringComparison.OrdinalIgnoreCase)
                ) && !_mainVM.PremiumService.IsPremiumUnlocked
            )
            {
                await _mainVM.NotificationService.ShowAsync(
                    _mainVM.LocalizationService.GetString("Loc_Msg_PremiumRequired"),
                    _mainVM.LocalizationService.GetString("Loc_Msg_PremiumRequiredDesc"),
                    ControlAppearance.Danger
                );
                return;
            }

            string notificationTitle = string.Empty;
            string notificationMessage = string.Empty;
            ControlAppearance notificationAppearance = ControlAppearance.Info;

            try
            {
                _mainVM.IsLoading = true;
                _mainVM.UpdateStatus =
                    $"Applying shot effect: {selectedEffect.Turret} {selectedEffect.Name}...";

                string? result = await Task.Run(() =>
                    _mainVM.SwapService.SwapShotEffect(_mainVM.CachePath, selectedEffect)
                );
                await Task.Delay(2000);
                if (result == null)
                {
                    notificationTitle = _mainVM.LocalizationService.GetString("Loc_Msg_Success");
                    notificationMessage = _mainVM.LocalizationService.GetString(
                        "Loc_Msg_ShotEffectAppliedSuccess"
                    );
                    notificationAppearance = ControlAppearance.Success;
                    if (_mainVM.IsSeasonalThemeActive)
                    {
                        _mainVM.SeasonalAudioService.PlayApplySuccess();
                    }
                    _mainVM.BackupsTabVM.LoadBackups();
                }
                else if (result == "NotCached")
                {
                    notificationTitle = _mainVM.LocalizationService.GetString("Loc_Msg_Warning");
                    notificationMessage =
                        $"The shot effect assets for {selectedEffect.Turret} are not cached by the loader yet. Please launch the game with this turret equipped first.";
                    notificationAppearance = ControlAppearance.Caution;
                }
                else
                {
                    notificationTitle = _mainVM.LocalizationService.GetString("Loc_Msg_Error");
                    notificationMessage = $"Failed to apply shot effect: {result}";
                    notificationAppearance = ControlAppearance.Danger;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to swap shot effect.");
                notificationTitle = _mainVM.LocalizationService.GetString("Loc_Msg_Error");
                notificationMessage = $"Swap error: {ex.Message}";
                notificationAppearance = ControlAppearance.Danger;
            }
            finally
            {
                _mainVM.IsLoading = false;
                _mainVM.UpdateStatus = string.Empty;
            }

            if (!string.IsNullOrEmpty(notificationTitle))
            {
                await _mainVM.NotificationService.ShowAsync(
                    notificationTitle,
                    notificationMessage,
                    notificationAppearance
                );
            }
        }
    }
}
