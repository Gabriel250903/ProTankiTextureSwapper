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
    public class SmokyShotViewModel : ShotEditorViewModelBase
    {
        private readonly ISmokyShotComposer _composer;
        private readonly MainViewModel _mainVM;

        public List<string> ComponentOptions { get; } =
        [
            "Muzzle Flash",
            "Critical Hit 1 (Fireball)",
            "Critical Hit 2 (Blast Wave)",
            "Critical Hit 3 (Fiery Burst)",
            "Bullet Tracer",
            "Muzzle Glow",
        ];

        private string _selectedComponentOption = "Critical Hit 1 (Fireball)";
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

        private SmokyShotComponent CurrentComponent =>
            _selectedComponentOption switch
            {
                "Muzzle Flash" => SmokyShotComponent.MuzzleFlash,
                "Critical Hit 2 (Blast Wave)" => SmokyShotComponent.CriticalHit2,
                "Critical Hit 3 (Fiery Burst)" => SmokyShotComponent.CriticalHit3,
                "Bullet Tracer" => SmokyShotComponent.Bullet,
                "Muzzle Glow" => SmokyShotComponent.Glow,
                _ => SmokyShotComponent.CriticalHit1,
            };

        private int _previewGeneration;

        public ICommand SaveCommand { get; }
        public ICommand RestoreCommand { get; }

        public SmokyShotViewModel(ISmokyShotComposer composer, MainViewModel mainVM)
        {
            _composer = composer;
            _mainVM = mainVM;

            SaveCommand = new AsyncRelayCommand(
                _ => SaveSmokyEffectAsync(),
                _ => !_mainVM.IsLoading
            );
            RestoreCommand = new AsyncRelayCommand(
                _ => RestoreOriginalsAsync(),
                _ => !_mainVM.IsLoading
            );

            UpdatePreview();
        }

        protected override string TurretKey => "Smoky";
        protected override void OnColorOptionsChanged() => UpdatePreview();

        public SmokyShotRenderOptions ToRenderOptions()
        {
            SmokyShotRenderOptions opts = new();
            PopulateColorOptions(opts);
            return opts;
        }

        private void UpdatePreview()
        {
            int currentGen = Interlocked.Increment(ref _previewGeneration);
            SmokyShotComponent component = CurrentComponent;
            SmokyShotRenderOptions options = ToRenderOptions();

            _ = Task.Run(() =>
            {
                BitmapSource preview = _composer.ComposePreview(options, component);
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

        private async Task SaveSmokyEffectAsync()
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
                _mainVM.UpdateStatus = "Generating and applying custom Smoky shot effect...";

                string customDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Smoky",
                    "Custom"
                );
                _ = Directory.CreateDirectory(customDir);

                string templateDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Textures",
                    "ShotEffects",
                    "Turrets",
                    "Smoky"
                );
                if (!Directory.Exists(templateDir))
                {
                    string alt = Path.Combine(
                        AppContext.BaseDirectory,
                        "Textures",
                        "ShotEffects",
                        "Turrets",
                        "Smoky"
                    );
                    if (Directory.Exists(alt))
                    {
                        templateDir = alt;
                    }
                    else
                    {
                        string cwd = Path.Combine(
                            Directory.GetCurrentDirectory(),
                            "Textures",
                            "ShotEffects",
                            "Turrets",
                            "Smoky"
                        );
                        if (Directory.Exists(cwd))
                        {
                            templateDir = cwd;
                        }
                    }
                }

                SmokyShotRenderOptions options = ToRenderOptions();

                await Task.Run(() =>
                {
                    _composer.SaveTara(
                        options,
                        Path.Combine(customDir, Constants.SmokyMuzzleFlashTarget),
                        SmokyShotComponent.MuzzleFlash
                    );
                    _composer.SaveTara(
                        options,
                        Path.Combine(customDir, Constants.SmokyCriticalHit1Target),
                        SmokyShotComponent.CriticalHit1
                    );
                    _composer.SaveTara(
                        options,
                        Path.Combine(customDir, Constants.SmokyCriticalHit2Target),
                        SmokyShotComponent.CriticalHit2
                    );
                    _composer.SaveTara(
                        options,
                        Path.Combine(customDir, Constants.SmokyCriticalHit3Target),
                        SmokyShotComponent.CriticalHit3
                    );
                });

                List<string> potentialTargets =
                [
                    Constants.SmokyMuzzleFlashTarget,
                    Constants.SmokyCriticalHit1Target,
                    Constants.SmokyCriticalHit2Target,
                    Constants.SmokyCriticalHit3Target,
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

                ShotEffectModel customEffect = new()
                {
                    Turret = "Smoky",
                    Name = "Custom",
                    SourceFolder = "Textures/ShotEffects/Turrets/Smoky/Custom",
                    PreviewImage = "",
                    Targets = activeTargets,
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
                        "Custom Smoky shot effect generated and applied successfully!";
                    notificationAppearance = ControlAppearance.Success;
                    _mainVM.BackupsTabVM.LoadBackups();
                }
                else if (result == "NotCached")
                {
                    notificationTitle = "Notice";
                    notificationMessage =
                        "The shot effect assets for Smoky are not cached by the loader yet. Please launch the game with Smoky equipped first.";
                    notificationAppearance = ControlAppearance.Caution;
                }
                else
                {
                    notificationTitle = "Error";
                    notificationMessage = $"Failed to apply custom Smoky effect: {result}";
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
