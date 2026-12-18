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
    public class HammerShotViewModel : ShotEditorViewModelBase
    {
        private readonly IHammerShotComposer _composer;
        private readonly MainViewModel _mainVM;
        private int _previewGeneration;

        public ICommand SaveCommand { get; }
        public ICommand RestoreCommand { get; }

        public HammerShotViewModel(IHammerShotComposer composer, MainViewModel mainVM)
        {
            _composer = composer;
            _mainVM = mainVM;

            SaveCommand = new AsyncRelayCommand(
                _ => SaveHammerEffectAsync(),
                _ => !_mainVM.IsLoading
            );
            RestoreCommand = new AsyncRelayCommand(
                _ => RestoreOriginalsAsync(),
                _ => !_mainVM.IsLoading
            );

            UpdatePreview();
        }

        protected override string TurretKey => "Hammer";
        protected override void OnColorOptionsChanged()
        {
            UpdatePreview();
        }

        public HammerShotRenderOptions ToRenderOptions()
        {
            HammerShotRenderOptions opts = new();
            PopulateColorOptions(opts);
            return opts;
        }

        private void UpdatePreview()
        {
            int currentGen = Interlocked.Increment(ref _previewGeneration);
            HammerShotRenderOptions options = ToRenderOptions();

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

        private async Task SaveHammerEffectAsync()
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
                _mainVM.UpdateStatus = "Generating and applying custom Hammer shot effect...";

                string customDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Hammer",
                    "Custom"
                );
                _ = Directory.CreateDirectory(customDir);

                string acrossFile = Path.Combine(customDir, Constants.HammerShotAcrossTarget);
                string acrossRev2File = Path.Combine(
                    customDir,
                    Constants.HammerShotAcrossRev2Target
                );
                string alongFile = Path.Combine(customDir, Constants.HammerShotAlongTarget);
                string alongRev2File = Path.Combine(
                    customDir,
                    Constants.HammerShotAlongRev2Target
                );
                string smokeFile = Path.Combine(customDir, Constants.HammerSmokeTarget);

                string pelletImgFile = Path.Combine(
                    customDir,
                    Constants.HammerPelletTrailImageTarget
                );
                string pelletImgRev2File = Path.Combine(
                    customDir,
                    Constants.HammerPelletTrailImageRev2Target
                );
                string sparkleFile = Path.Combine(customDir, Constants.HammerSparkleTarget);
                string sparkleRev2File = Path.Combine(customDir, Constants.HammerSparkleRev2Target);

                HammerShotRenderOptions options = ToRenderOptions();

                await Task.Run(() =>
                {
                    _composer.SaveShotTara(options, acrossFile, HammerShotComponent.ShotAcross);
                    _composer.SaveShotTara(options, acrossRev2File, HammerShotComponent.ShotAcross);
                    _composer.SaveShotTara(options, alongFile, HammerShotComponent.ShotAlong);
                    _composer.SaveShotTara(options, alongRev2File, HammerShotComponent.ShotAlong);
                    _composer.SaveShotTara(options, smokeFile, HammerShotComponent.Smoke);

                    _composer.SaveShotImage(
                        options,
                        pelletImgFile,
                        HammerShotComponent.PelletTrail
                    );
                    _composer.SaveShotImage(
                        options,
                        pelletImgRev2File,
                        HammerShotComponent.PelletTrail
                    );
                    _composer.SaveShotImage(options, sparkleFile, HammerShotComponent.Sparkle);
                    _composer.SaveShotImage(options, sparkleRev2File, HammerShotComponent.Sparkle);
                });

                ShotEffectModel customEffect = new()
                {
                    Turret = "Hammer",
                    Name = "Custom",
                    SourceFolder = "Textures/ShotEffects/Turrets/Hammer/Custom",
                    PreviewImage = "",
                    Targets =
                    [
                        Constants.HammerShotAcrossTarget,
                        Constants.HammerShotAcrossRev2Target,
                        Constants.HammerShotAlongTarget,
                        Constants.HammerShotAlongRev2Target,
                        Constants.HammerSmokeTarget,
                        Constants.HammerPelletTrailImageTarget,
                        Constants.HammerPelletTrailImageRev2Target,
                        Constants.HammerSparkleTarget,
                        Constants.HammerSparkleRev2Target,
                    ],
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
                        "Custom Hammer shot effect generated and applied successfully!";
                    notificationAppearance = ControlAppearance.Success;
                    _mainVM.BackupsTabVM.LoadBackups();
                }
                else if (result == "NotCached")
                {
                    notificationTitle = "Notice";
                    notificationMessage =
                        "The shot effect assets for Hammer are not cached by the loader yet. Please launch the game with Hammer equipped first.";
                    notificationAppearance = ControlAppearance.Caution;
                }
                else
                {
                    notificationTitle = "Error";
                    notificationMessage = $"Failed to apply custom Hammer effect: {result}";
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
