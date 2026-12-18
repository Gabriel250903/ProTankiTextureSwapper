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
    public class TwinsShotViewModel : ShotEditorViewModelBase
    {
        private readonly ITwinsShotComposer _composer;
        private readonly MainViewModel _mainVM;
        private int _previewGeneration;

        public ICommand SaveCommand { get; }
        public ICommand RestoreCommand { get; }
        public ICommand ApplyClassicCommand { get; }

        public TwinsShotViewModel(ITwinsShotComposer composer, MainViewModel mainVM)
        {
            _composer = composer;
            _mainVM = mainVM;

            SaveCommand = new AsyncRelayCommand(
                _ => SaveTwinsEffectAsync(),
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

        protected override string TurretKey => "Twins";
        protected override void OnColorOptionsChanged()
        {
            UpdatePreview();
        }

        public TwinsShotRenderOptions ToRenderOptions()
        {
            TwinsShotRenderOptions opts = new();
            PopulateColorOptions(opts);
            return opts;
        }

        private void UpdatePreview()
        {
            int currentGen = Interlocked.Increment(ref _previewGeneration);
            TwinsShotRenderOptions options = ToRenderOptions();

            _ = Task.Run(() =>
            {
                BitmapSource preview = _composer.ComposeBallPreview(options, true);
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

        private async Task SaveTwinsEffectAsync()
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
                _mainVM.UpdateStatus = "Generating and applying custom Twins shot effect...";

                string customDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Twins",
                    "Custom"
                );
                _ = Directory.CreateDirectory(customDir);

                string mainFile = Path.Combine(customDir, Constants.TwinsMainBallTarget);
                string endFile = Path.Combine(customDir, Constants.TwinsBounceBallTarget);
                string muzzleImg = Path.Combine(customDir, Constants.TwinsMuzzleFlashImageTarget);
                string muzzleAlpha = Path.Combine(customDir, Constants.TwinsMuzzleFlashAlphaTarget);

                TwinsShotRenderOptions options = ToRenderOptions();

                await Task.Run(() =>
                {
                    _composer.SaveBallTara(options, mainFile, true);
                    _composer.SaveBallTara(options, endFile, false);
                    _composer.SaveMuzzleFlash(options, muzzleImg, muzzleAlpha);
                });

                List<string> targets =
                [
                    Constants.TwinsMainBallTarget,
                    Constants.TwinsBounceBallTarget,
                ];
                if (
                    _mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.TwinsMuzzleFlashImageTarget
                    )
                )
                {
                    targets.Add(Constants.TwinsMuzzleFlashImageTarget);
                    targets.Add(Constants.TwinsMuzzleFlashAlphaTarget);
                }

                ShotEffectModel customEffect = new()
                {
                    Turret = "Twins",
                    Name = "Custom",
                    SourceFolder = "Textures/ShotEffects/Turrets/Twins/Custom",
                    PreviewImage = "",
                    Targets = targets,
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
                        "Custom Twins shot effect generated and applied successfully!";
                    notificationAppearance = ControlAppearance.Success;
                    _mainVM.BackupsTabVM.LoadBackups();
                }
                else if (result == "NotCached")
                {
                    notificationTitle = "Notice";
                    notificationMessage =
                        "The shot effect assets for Twins are not cached by the loader yet. Please launch the game with Twins equipped first.";
                    notificationAppearance = ControlAppearance.Caution;
                }
                else
                {
                    notificationTitle = "Error";
                    notificationMessage = $"Failed to apply custom Twins effect: {result}";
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
                _mainVM.UpdateStatus = "Applying Classic 2010 Twins shot effect...";

                List<string> potentialTargets =
                [
                    Constants.TwinsMainBallTarget,
                    Constants.TwinsBounceBallTarget,
                ];

                List<string> activeTargets = [];
                foreach (string target in potentialTargets)
                {
                    if (_mainVM.SwapService.IsTargetCached(_mainVM.CachePath, target))
                    {
                        activeTargets.Add(target);
                    }
                }

                if (activeTargets.Count == 0)
                {
                    activeTargets = potentialTargets;
                }

                ShotEffectModel classicEffect = new()
                {
                    Turret = "Twins",
                    Name = "Classic 2010",
                    SourceFolder = "Textures/ShotEffects/Turrets/Twins/Classic_2010",
                    PreviewImage = "Textures/ShotEffects/Turrets/Twins/Classic_2010/preview.jpg",
                    Targets = activeTargets,
                };

                string? result = await Task.Run(() =>
                    _mainVM.SwapService.SwapShotEffect(_mainVM.CachePath, classicEffect)
                );

                await Task.Delay(1000);

                if (result == null)
                {
                    notificationTitle = "Success";
                    notificationMessage = "Classic 2010 Twins shot effect applied successfully!";
                    notificationAppearance = ControlAppearance.Success;
                    _mainVM.BackupsTabVM.LoadBackups();
                }
                else if (result == "NotCached")
                {
                    notificationTitle = "Notice";
                    notificationMessage =
                        "The shot effect assets for Twins are not cached by the loader yet. Please launch the game with Twins equipped first.";
                    notificationAppearance = ControlAppearance.Caution;
                }
                else
                {
                    notificationTitle = "Error";
                    notificationMessage = $"Failed to apply Classic 2010 Twins effect: {result}";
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
