using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Commands;
using TextureSwapper.Helpers.Utilities;
using TextureSwapper.ViewModels.Base;
using Wpf.Ui.Controls;

namespace TextureSwapper.ViewModels.Tabs
{
    public class RailgunShotViewModel : ShotEditorViewModelBase
    {
        private readonly IRailgunShotComposer _composer;
        private readonly MainViewModel _mainVM;
        private int _previewGeneration;

        private double _chargeSize = 1.6;
        public double ChargeSize
        {
            get => _chargeSize;
            set
            {
                if (SetProperty(ref _chargeSize, value))
                {
                    UpdatePreview();
                }
            }
        }

        public ICommand SaveCommand { get; }
        public ICommand RestoreCommand { get; }
        public ICommand ApplyClassicCommand { get; }

        public RailgunShotViewModel(IRailgunShotComposer composer, MainViewModel mainVM)
        {
            _composer = composer;
            _mainVM = mainVM;

            SaveCommand = new AsyncRelayCommand(
                _ => SaveRailgunEffectAsync(),
                _ => !_mainVM.IsLoading
            );
            RestoreCommand = new AsyncRelayCommand(
                _ => RestoreOriginalsAsync(),
                _ => !_mainVM.IsLoading
            );
            ApplyClassicCommand = new AsyncRelayCommand(
                _ => ApplyClassic2010Async(),
                _ => !_mainVM.IsLoading
            );

            UpdatePreview();
        }

        protected override string TurretKey => "Railgun";

        protected override void OnColorOptionsChanged()
        {
            UpdatePreview();
        }

        private async Task ApplyClassic2010Async()
        {
            if (!await _mainVM.EnsureSafeToOperate())
            {
                return;
            }

            if (!_mainVM.PremiumService.IsPremiumUnlocked)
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
                _mainVM.UpdateStatus = "Applying Classic 2010 Railgun shot effect...";

                List<string> targetList =
                [
                    Constants.RailgunCharge1Target,
                    Constants.RailgunCharge1AlphaTarget,
                    Constants.RailgunCharge2Target,
                    Constants.RailgunCharge2AlphaTarget,
                    Constants.RailgunChargeSphereTarget,
                    Constants.RailgunChargeSphereAlphaTarget,
                    Constants.RailgunBeamCoreTarget,
                    Constants.RailgunBeamCoreAlphaTarget,
                    Constants.RailgunBeamSpiralTarget,
                    Constants.RailgunBeamSpiralAlphaTarget,
                ];

                if (
                    _mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.RailgunLegacyCharge1Target
                    )
                    && !_mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.RailgunCharge1Target
                    )
                )
                {
                    targetList =
                    [
                        Constants.RailgunLegacyCharge1Target,
                        Constants.RailgunLegacyCharge2Target,
                        Constants.RailgunLegacyChargeSphereTarget,
                        Constants.RailgunLegacyBeamCoreTarget,
                        Constants.RailgunLegacyBeamSpiralTarget,
                    ];
                }

                ShotEffectModel classicEffect = new()
                {
                    Turret = "Railgun",
                    Name = "Classic 2010",
                    SourceFolder = "Textures/ShotEffects/Turrets/Railgun/Classic_2010",
                    PreviewImage = "Textures/ShotEffects/Turrets/Railgun/Classic_2010/preview.jpg",
                    Targets = targetList,
                };

                string? result = await Task.Run(() =>
                    _mainVM.SwapService.SwapShotEffect(_mainVM.CachePath, classicEffect)
                );

                await Task.Delay(1000);

                if (result == null)
                {
                    notificationTitle = "Success";
                    notificationMessage = "Classic 2010 Railgun shot effect applied successfully!";
                    notificationAppearance = ControlAppearance.Success;
                    _mainVM.BackupsTabVM.LoadBackups();
                }
                else if (result == "NotCached")
                {
                    notificationTitle = "Notice";
                    notificationMessage =
                        "The shot effect assets for Railgun are not cached by the loader yet. Please launch the game with Railgun equipped first.";
                    notificationAppearance = ControlAppearance.Caution;
                }
                else
                {
                    notificationTitle = "Error";
                    notificationMessage = $"Failed to apply Classic 2010 Railgun effect: {result}";
                    notificationAppearance = ControlAppearance.Danger;
                }
            }
            catch (Exception ex)
            {
                notificationTitle = "Error";
                notificationMessage = $"Error: {ex.Message}";
                notificationAppearance = ControlAppearance.Danger;
            }
            finally
            {
                _mainVM.IsLoading = false;
                await _mainVM.NotificationService.ShowAsync(
                    notificationTitle,
                    notificationMessage,
                    notificationAppearance
                );
            }
        }

        public RailgunShotRenderOptions ToRenderOptions()
        {
            RailgunShotRenderOptions opts = new() { ChargeSize = ChargeSize };
            PopulateColorOptions(opts);
            return opts;
        }

        private void UpdatePreview()
        {
            int currentGen = Interlocked.Increment(ref _previewGeneration);
            RailgunShotRenderOptions options = ToRenderOptions();

            _ = Task.Run(() =>
            {
                BitmapSource preview = _composer.ComposePreview(options);
                if (currentGen == _previewGeneration)
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        if (currentGen == _previewGeneration)
                        {
                            PreviewImage = preview;
                        }
                    });
                }
            });
        }

        private async Task SaveRailgunEffectAsync()
        {
            if (!await _mainVM.EnsureSafeToOperate())
            {
                return;
            }

            string notificationTitle = string.Empty;
            string notificationMessage = string.Empty;
            ControlAppearance notificationAppearance = ControlAppearance.Info;

            try
            {
                _mainVM.IsLoading = true;
                _mainVM.UpdateStatus = "Generating and applying custom Railgun shot effect...";

                string customDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Railgun",
                    "Custom"
                );
                _ = Directory.CreateDirectory(customDir);

                RailgunShotRenderOptions options = ToRenderOptions();

                await Task.Run(() =>
                {
                    _composer.SaveRailgunTextures(options, customDir);
                });

                List<string> targetList =
                [
                    Constants.RailgunCharge1Target,
                    Constants.RailgunCharge1AlphaTarget,
                    Constants.RailgunCharge2Target,
                    Constants.RailgunCharge2AlphaTarget,
                    Constants.RailgunChargeSphereTarget,
                    Constants.RailgunChargeSphereAlphaTarget,
                    Constants.RailgunBeamCoreTarget,
                    Constants.RailgunBeamCoreAlphaTarget,
                    Constants.RailgunBeamSpiralTarget,
                    Constants.RailgunBeamSpiralAlphaTarget,
                ];

                if (
                    _mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.RailgunPowTarget
                    )
                )
                {
                    targetList.Add(Constants.RailgunPowTarget);
                }

                if (
                    _mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.RailgunLegacyCharge1Target
                    )
                    && !_mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.RailgunCharge1Target
                    )
                )
                {
                    targetList =
                    [
                        Constants.RailgunLegacyCharge1Target,
                        Constants.RailgunLegacyCharge2Target,
                        Constants.RailgunLegacyChargeSphereTarget,
                        Constants.RailgunLegacyBeamCoreTarget,
                        Constants.RailgunLegacyBeamSpiralTarget,
                    ];
                }

                ShotEffectModel customEffect = new()
                {
                    Turret = "Railgun",
                    Name = "Custom",
                    SourceFolder = "Textures/ShotEffects/Turrets/Railgun/Custom",
                    PreviewImage = "",
                    Targets = targetList,
                };
                ShotLightingColorHelper.ApplyOptionsToModel(customEffect, options);

                string? result = await Task.Run(() =>
                    _mainVM.SwapService.SwapShotEffect(_mainVM.CachePath, customEffect)
                );

                await Task.Delay(1000);

                if (result == null)
                {
                    notificationTitle = "Success";
                    notificationMessage =
                        "Custom Railgun shot effect generated and applied successfully!";
                    notificationAppearance = ControlAppearance.Success;
                    _mainVM.BackupsTabVM.LoadBackups();
                }
                else if (result == "NotCached")
                {
                    notificationTitle = "Notice";
                    notificationMessage =
                        "The shot effect assets for Railgun are not cached by the loader yet. Please launch the game with Railgun equipped first.";
                    notificationAppearance = ControlAppearance.Caution;
                }
                else
                {
                    notificationTitle = "Error";
                    notificationMessage = $"Failed to apply custom Railgun effect: {result}";
                    notificationAppearance = ControlAppearance.Danger;
                }
            }
            catch (Exception ex)
            {
                notificationTitle = "Error";
                notificationMessage = $"Error: {ex.Message}";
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

        private async Task RestoreOriginalsAsync()
        {
            if (!await _mainVM.EnsureSafeToOperate())
            {
                return;
            }

            try
            {
                await _mainVM.NotificationService.ShowAsync(
                    "Backups",
                    "Please use the 'Backups' tab to restore vanilla textures.",
                    ControlAppearance.Info
                );
            }
            catch (Exception ex)
            {
                await _mainVM.NotificationService.ShowAsync(
                    "Error",
                    $"Error restoring: {ex.Message}",
                    ControlAppearance.Danger
                );
            }
        }
    }
}
