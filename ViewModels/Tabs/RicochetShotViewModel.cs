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
    public class RicochetShotViewModel : ShotEditorViewModelBase
    {
        private readonly IRicochetShotComposer _composer;
        private readonly MainViewModel _mainVM;

        public List<string> ComponentOptions { get; } =
        ["Shot Ball", "Bounce Burst", "Electric Sparks"];

        private string _selectedComponentOption = "Shot Ball";
        public string SelectedComponentOption
        {
            get => _selectedComponentOption;
            set
            {
                if (SetProperty(ref _selectedComponentOption, value))
                {
                    UpdatePreview();
                }
            }
        }

        private RicochetShotComponent CurrentComponent =>
            _selectedComponentOption switch
            {
                "Bounce Burst" => RicochetShotComponent.Bounce,
                "Electric Sparks" => RicochetShotComponent.Sparks,
                _ => RicochetShotComponent.Main,
            };

        private int _previewGeneration;
        public ICommand SaveCommand { get; }
        public ICommand RestoreCommand { get; }

        public RicochetShotViewModel(IRicochetShotComposer composer, MainViewModel mainVM)
        {
            _composer = composer;
            _mainVM = mainVM;

            SaveCommand = new AsyncRelayCommand(
                _ => SaveRicochetEffectAsync(),
                _ => !_mainVM.IsLoading
            );
            RestoreCommand = new AsyncRelayCommand(
                _ => RestoreOriginalsAsync(),
                _ => !_mainVM.IsLoading
            );

            UpdatePreview();
        }

        protected override string TurretKey => "Ricochet";
        protected override void OnColorOptionsChanged() => UpdatePreview();

        public RicochetShotRenderOptions ToRenderOptions()
        {
            RicochetShotRenderOptions opts = new();
            PopulateColorOptions(opts);
            return opts;
        }

        private void UpdatePreview()
        {
            int currentGen = Interlocked.Increment(ref _previewGeneration);
            RicochetShotComponent component = CurrentComponent;
            RicochetShotRenderOptions options = ToRenderOptions();

            _ = Task.Run(() =>
            {
                BitmapSource preview = _composer.ComposeBallPreview(options, component);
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

        private async Task SaveRicochetEffectAsync()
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
                _mainVM.UpdateStatus = "Generating and applying custom Ricochet shot effect...";

                string customDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Ricochet",
                    "Custom"
                );
                _ = Directory.CreateDirectory(customDir);

                string mainFile = Path.Combine(customDir, Constants.RicochetMainBallTarget);
                string bounceFile = Path.Combine(customDir, Constants.RicochetBounceBallTarget);
                string sparksFile = Path.Combine(customDir, Constants.RicochetSparksTarget);
                string muzzleFlashImg = Path.Combine(customDir, Constants.RicochetMuzzleFlashImageTarget);
                string muzzleFlashAlpha = Path.Combine(customDir, Constants.RicochetMuzzleFlashAlphaTarget);
                string tailTrailImg = Path.Combine(customDir, Constants.RicochetTailTrailImageTarget);
                string tailTrailAlpha = Path.Combine(customDir, Constants.RicochetTailTrailAlphaTarget);

                RicochetShotRenderOptions options = ToRenderOptions();

                await Task.Run(() =>
                {
                    _composer.SaveBallTara(options, mainFile, RicochetShotComponent.Main);
                    _composer.SaveBallTara(options, bounceFile, RicochetShotComponent.Bounce);
                    _composer.SaveBallTara(options, sparksFile, RicochetShotComponent.Sparks);
                    _composer.SaveImageAndAlpha(
                        options,
                        muzzleFlashImg,
                        muzzleFlashAlpha,
                        RicochetShotComponent.MuzzleFlash
                    );
                    _composer.SaveImageAndAlpha(
                        options,
                        tailTrailImg,
                        tailTrailAlpha,
                        RicochetShotComponent.TailTrail
                    );
                });

                List<string> targets =
                [
                    Constants.RicochetMainBallTarget,
                    Constants.RicochetBounceBallTarget,
                ];

                if (
                    _mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.RicochetSparksTarget
                    )
                )
                {
                    targets.Add(Constants.RicochetSparksTarget);
                }

                if (
                    _mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.RicochetMuzzleFlashImageTarget
                    )
                )
                {
                    targets.Add(Constants.RicochetMuzzleFlashImageTarget);
                    targets.Add(Constants.RicochetMuzzleFlashAlphaTarget);
                }

                if (
                    _mainVM.SwapService.IsTargetCached(
                        _mainVM.CachePath,
                        Constants.RicochetTailTrailImageTarget
                    )
                )
                {
                    targets.Add(Constants.RicochetTailTrailImageTarget);
                    targets.Add(Constants.RicochetTailTrailAlphaTarget);
                }

                ShotEffectModel customEffect = new()
                {
                    Turret = "Ricochet",
                    Name = "Custom",
                    SourceFolder = "Textures/ShotEffects/Turrets/Ricochet/Custom",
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
                        "Custom Ricochet shot effect generated and applied successfully!";
                    notificationAppearance = ControlAppearance.Success;
                    _mainVM.BackupsTabVM.LoadBackups();
                }
                else if (result == "NotCached")
                {
                    notificationTitle = "Notice";
                    notificationMessage =
                        "The shot effect assets for Ricochet are not cached by the loader yet. Please launch the game with Ricochet equipped first.";
                    notificationAppearance = ControlAppearance.Caution;
                }
                else
                {
                    notificationTitle = "Error";
                    notificationMessage = $"Failed to apply custom Ricochet effect: {result}";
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
