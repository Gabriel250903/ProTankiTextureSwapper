using Serilog;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Commands;
using TextureSwapper.Helpers.Utilities;
using TextureSwapper.Seasonal;
using TextureSwapper.ViewModels.Base;
using TextureSwapper.ViewModels.Tabs;
using TextureSwapper.Views.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace TextureSwapper.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        public ISwapService SwapService { get; }
        public IUpdateService UpdateService { get; }
        public ITextureDownloadService TextureDownloadService { get; }
        public ISkinSyncService SkinSyncService { get; }
        public ISettingsService SettingsService { get; }
        public IWindowService WindowService { get; }
        public INotificationService NotificationService { get; }
        public ICacheService CacheService { get; }
        public IPremiumService PremiumService { get; }
        public IDeviceBanService DeviceBanService { get; }
        public ILocalizationService LocalizationService { get; }
        public IShotEffectComposerRegistry ShotEffectComposers { get; }
        public IFirebirdShotComposer FirebirdShotComposer => ShotEffectComposers.Firebird;
        public IFreezeShotComposer FreezeShotComposer => ShotEffectComposers.Freeze;
        public IRicochetShotComposer RicochetShotComposer => ShotEffectComposers.Ricochet;
        public ITwinsShotComposer TwinsShotComposer => ShotEffectComposers.Twins;
        public IRailgunShotComposer RailgunShotComposer => ShotEffectComposers.Railgun;
        public IHammerShotComposer HammerShotComposer => ShotEffectComposers.Hammer;
        public IIsidaShotComposer IsidaShotComposer => ShotEffectComposers.Isida;
        public IShaftShotComposer ShaftShotComposer => ShotEffectComposers.Shaft;
        public IVulcanShotComposer VulcanShotComposer => ShotEffectComposers.Vulcan;
        public IThunderShotComposer ThunderShotComposer => ShotEffectComposers.Thunder;
        public IDustEffectComposer DustEffectComposer => ShotEffectComposers.DustEffect;
        public ISmokyShotComposer SmokyShotComposer => ShotEffectComposers.Smoky;
        public IParachuteComposer ParachuteComposer { get; }
        public IPropComposer PropComposer { get; }
        public IHtml5CacheService Html5CacheService { get; }
        public IBntArchiveService BntArchiveService { get; }
        public IEquipmentTargetService EquipmentTargetService { get; }
        public SeasonalThemeService SeasonalThemeService { get; }
        public SeasonalAudioService SeasonalAudioService { get; }

        public bool IsSeasonalThemeActive => SeasonalThemeService.IsSeasonalActive;
        public bool IsSeasonalAtmosphereVisible =>
            IsSeasonalThemeActive
            && Settings.EnableSeasonalAtmosphereAnimation
            && !IsGlobalAuroraThemeVisible;
        public string AppLogoSource =>
            (IsSeasonalThemeActive && Settings.EnableSeasonalAppLogo)
                ? SeasonalThemeConfig.Current.AppLogoSource
                : "pack://application:,,,/Assets/logo.png";

        public string NavSkinsText => LocalizationService.GetString("Loc_Nav_Skins") ?? "Skins";
        public string NavPaintsText => LocalizationService.GetString("Loc_Nav_Paints") ?? "Paints";
        public string NavBackupsText =>
            LocalizationService.GetString("Loc_Nav_BackupHistory") ?? "Backup History";
        public string NavShotEffectsText =>
            LocalizationService.GetString("Loc_Nav_ShotEffects") ?? "Shot Effects";
        public string NavParachutesText =>
            LocalizationService.GetString("Loc_Nav_ParachuteEditor") ?? "Parachute Editor";
        public string NavPropsText =>
            LocalizationService.GetString("Loc_Nav_PropsEditor") ?? "Props Editor";
        public string NavAdminText =>
            LocalizationService.GetString("Loc_Nav_AdminPanel") ?? "Admin Panel";
        public string NavSettingsText =>
            LocalizationService.GetString("Loc_Nav_Settings") ?? "Settings";

        public string AppTitleText =>
            IsGlobalAuroraThemeVisible
                ? "❄️ ProTanki Texture Swapper"
                : (
                    (IsSeasonalThemeActive && Settings.EnableSeasonalAppLogo)
                        ? SeasonalThemeConfig.Current.AppTitle
                        : "ProTanki Texture Swapper"
                );

        public void NotifySeasonalVisualsChanged()
        {
            OnPropertyChanged(nameof(IsSeasonalAtmosphereVisible));
            OnPropertyChanged(nameof(AppLogoSource));
            OnPropertyChanged(nameof(AppTitleText));
        }

        private void NotifyLocalizedNavigationChanged()
        {
            OnPropertyChanged(nameof(NavSkinsText));
            OnPropertyChanged(nameof(NavPaintsText));
            OnPropertyChanged(nameof(NavBackupsText));
            OnPropertyChanged(nameof(NavShotEffectsText));
            OnPropertyChanged(nameof(NavParachutesText));
            OnPropertyChanged(nameof(NavPropsText));
            OnPropertyChanged(nameof(NavAdminText));
            OnPropertyChanged(nameof(NavSettingsText));
        }

        public string DeviceHwidDisplay
        {
            get;
            private set => SetProperty(ref field, value);
        } = string.Empty;

        private void LoadDeviceHwidAsync()
        {
            _ = Task.Run(() =>
            {
                try
                {
                    string hwid = DeviceBanService.GetDeviceHardwareId();
                    _ = Application.Current?.Dispatcher.InvokeAsync(() =>
                    {
                        DeviceHwidDisplay = hwid;
                    });
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to compute device HWID asynchronously.");
                }
            });
        }

        public bool IsDeviceBanned
        {
            get;
            set => SetProperty(ref field, value);
        }
        public bool IsDeviceTempBanned
        {
            get;
            set => SetProperty(ref field, value);
        }
        public string DeviceBanTagText
        {
            get;
            set => SetProperty(ref field, value);
        } = "SUSPENDED";
        public string DeviceBanHeading
        {
            get;
            set => SetProperty(ref field, value);
        } = "Device Access Restricted";
        public string DeviceBanExpiryDisplay
        {
            get;
            set => SetProperty(ref field, value);
        } = string.Empty;
        public string DeviceBanReason
        {
            get;
            set => SetProperty(ref field, value);
        } = string.Empty;

        public SkinsTabViewModel SkinsTabVM { get; }
        public PaintsTabViewModel PaintsTabVM { get; }
        public ShotEffectsTabViewModel ShotEffectsTabVM { get; }
        public BackupsTabViewModel BackupsTabVM { get; }
        public ChatTabViewModel ChatTabVM { get; }
        public IChatService ChatService { get; }
        public AdminViewModel AdminVM { get; }
        public AppSettings Settings { get; }
        public List<SkinModel> AllSkins { get; set; } = [];

        private readonly Task _christmasAccessCheckTask;
        private readonly SemaphoreSlim _html5ScriptSyncLock = new(1, 1);
        private int _activeBackgroundOps;
        private volatile bool _hasCompletedInitialScriptSync;

        public bool IsChristmasChatVisible
        {
            get;
            private set => _ = SetProperty(ref field, value);
        } = true;

        public bool IsGlobalAuroraThemeVisible => ChatTabVM.IsSpecialThemeActive;

        public bool IsLoading
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public string UpdateStatus
        {
            get;
            set => SetProperty(ref field, value);
        } = string.Empty;

        public string BackgroundStatus
        {
            get;
            set => SetProperty(ref field, value);
        } = string.Empty;

        private void SetActiveOrBackgroundStatus(string status, bool isBackground)
        {
            _ = Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (isBackground && !IsLoading)
                {
                    BackgroundStatus = status;
                }
                else
                {
                    UpdateStatus = status;
                }
            });
        }

        private void BeginBackgroundStatus(string status)
        {
            _ = Interlocked.Increment(ref _activeBackgroundOps);
            SetActiveOrBackgroundStatus(status, isBackground: !IsLoading);
        }

        private void EndBackgroundStatus()
        {
            if (Interlocked.Decrement(ref _activeBackgroundOps) <= 0)
            {
                _ = Interlocked.Exchange(ref _activeBackgroundOps, 0);
                SetActiveOrBackgroundStatus(string.Empty, isBackground: true);
            }
        }

        public string CachePath
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    StartOrUpdateCacheDataWatcher(value);
                }
            }
        } = string.Empty;

        public double UIScale
        {
            get => Settings.UIScale;
            set
            {
                if (Settings.UIScale != value)
                {
                    Settings.UIScale = value;
                    OnPropertyChanged();
                    SaveSettings();
                }
            }
        }

        public ICommand BrowseCommand { get; }
        public ICommand RestoreCommand { get; }
        public ICommand ClearCacheCommand { get; }
        public ICommand OpenSettingsCommand { get; }

        public MainViewModel(
            INotificationService notificationService,
            ISettingsService settingsService,
            ISwapService swapService,
            ISkinSyncService skinSyncService,
            IUpdateService updateService,
            ITextureDownloadService textureDownloadService,
            IWindowService windowService,
            ICacheService cacheService,
            IPremiumService premiumService,
            IDeviceBanService deviceBanService,
            ILocalizationService localizationService,
            IShotEffectComposerRegistry shotEffectComposers,
            IParachuteComposer parachuteComposer,
            IPropComposer propComposer,
            IHtml5CacheService html5CacheService,
            IBntArchiveService bntArchiveService,
            SeasonalThemeService seasonalThemeService,
            SeasonalAudioService seasonalAudioService,
            IChatService chatService,
            ChatTabViewModel chatTabViewModel,
            IEquipmentTargetService? equipmentTargetService = null
        )
        {
            NotificationService = notificationService;
            SettingsService = settingsService;
            SwapService = swapService;
            SkinSyncService = skinSyncService;
            UpdateService = updateService;
            TextureDownloadService = textureDownloadService;
            WindowService = windowService;
            CacheService = cacheService;
            PremiumService = premiumService;
            DeviceBanService = deviceBanService;
            LocalizationService = localizationService;
            ShotEffectComposers = shotEffectComposers;
            ParachuteComposer = parachuteComposer;
            PropComposer = propComposer;
            Html5CacheService = html5CacheService;
            BntArchiveService = bntArchiveService;
            EquipmentTargetService = equipmentTargetService
                ?? new Services.EquipmentTargetService();
            SeasonalThemeService = seasonalThemeService;
            SeasonalAudioService = seasonalAudioService;
            ChatService = chatService;
            ChatTabVM = chatTabViewModel;
            ChatTabVM.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ChatTabViewModel.IsSpecialThemeActive))
                {
                    OnPropertyChanged(nameof(IsGlobalAuroraThemeVisible));
                    OnPropertyChanged(nameof(IsSeasonalAtmosphereVisible));
                    OnPropertyChanged(nameof(AppTitleText));
                }
            };
            _christmasAccessCheckTask = Task.Run(CheckChristmasChatAccessAsync);
            LoadDeviceHwidAsync();
            SeasonalThemeService.SeasonalThemeChanged += (_, active) =>
            {
                if (active)
                {
                    SeasonalAudioService.PlaySpecialCue();
                    SeasonalAudioService.SetAmbientDrone(true);
                }
                else
                {
                    SeasonalAudioService.SetAmbientDrone(false);
                }
            };
            SeasonalThemeService.SeasonalThemeChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(IsSeasonalThemeActive));
                OnPropertyChanged(nameof(IsSeasonalAtmosphereVisible));
                OnPropertyChanged(nameof(AppLogoSource));
                OnPropertyChanged(nameof(AppTitleText));
                NotifyLocalizedNavigationChanged();
            };

            LocalizationService.LanguageChanged += (_, _) =>
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    NotifyLocalizedNavigationChanged();
                });
            };

            Settings = SettingsService.Load();
            SeasonalThemeService.CheckAndApply(notify: false);

            SkinsTabVM = new SkinsTabViewModel(this);
            PaintsTabVM = new PaintsTabViewModel(this);
            ShotEffectsTabVM = new ShotEffectsTabViewModel(this);
            BackupsTabVM = new BackupsTabViewModel(this);
            AdminVM = new AdminViewModel(this, notificationService);

            CachePath = ResolveActiveCachePath();

            BrowseCommand = new RelayCommand(ExecuteBrowse);
            RestoreCommand = new AsyncRelayCommand(ExecuteRestore, _ => !IsLoading);
            ClearCacheCommand = new AsyncRelayCommand(ExecuteClearCache, _ => !IsLoading);
            OpenSettingsCommand = new RelayCommand(_ => WindowService.ShowSettingsDialog());

            DeviceBanService.DeviceBanned += (_, res) =>
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    ApplyBanResult(res);
                    _ = SyncHtml5CacheScriptsIfNeededAsync();
                });
            };
            DeviceBanService.DeviceUnbanned += (_, _) =>
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    ApplyBanResult(new DeviceBanCheckResult { IsBanned = false });
                    _ = SyncHtml5CacheScriptsIfNeededAsync();
                });
            };

            PremiumService.PremiumStatusChanged += (_, isUnlocked) =>
            {
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    Settings.IsPremiumUnlocked = isUnlocked;
                    if (!isUnlocked || !string.IsNullOrEmpty(Settings.PremiumActivationSignature))
                    {
                        SettingsService.Save(Settings);
                    }
                    OnPropertyChanged(nameof(Settings));
                    ShotEffectsTabVM.NotifyPremiumChanged();
                    RefreshUnlockedChristmasSkins();
                    if (_hasCompletedInitialScriptSync)
                    {
                        _ = SyncHtml5CacheScriptsIfNeededAsync();
                    }
                });
            };

            PremiumService.UnlockedChristmasSkinsChanged += (_, _) =>
            {
                Application.Current?.Dispatcher.Invoke(RefreshUnlockedChristmasSkins);
            };

            _ = Task.Run(InitializeAsync)
                .ContinueWith(
                    t =>
                    {
                        if (t.IsFaulted && t.Exception != null)
                        {
                            Log.Fatal(t.Exception, "Critical initialization failure.");
                            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
                            {
                                IsLoading = false;
                                UpdateStatus = "Initialization failed.";
                            });
                        }
                    },
                    TaskScheduler.Default
                );
        }

        private void ApplyPersistedBanIfActive()
        {
            if (Settings == null || !Settings.LastKnownBanActive)
            {
                return;
            }
            if (
                Settings.LastKnownBanIsTemporary
                && DateTimeOffset.TryParse(
                    Settings.LastKnownBanExpiresAtUtc,
                    out DateTimeOffset exp
                )
                && exp <= DateTimeOffset.UtcNow
            )
            {
                Settings.LastKnownBanActive = false;
                Settings.LastKnownBanIsTemporary = false;
                Settings.LastKnownBanReason = string.Empty;
                Settings.LastKnownBanExpiresAtUtc = string.Empty;
                Settings.LastKnownBanScope = string.Empty;
                SettingsService.Save(Settings);
                return;
            }
            ApplyBanResult(
                new DeviceBanCheckResult
                {
                    IsBanned = true,
                    IsTemporary = Settings.LastKnownBanIsTemporary,
                    Reason = Settings.LastKnownBanReason,
                    ExpiresAt = Settings.LastKnownBanExpiresAtUtc,
                    Scope = Settings.LastKnownBanScope,
                },
                persist: false
            );
        }

        private void ApplyBanResult(DeviceBanCheckResult res, bool persist = true)
        {
            if (res.NetworkError && !res.IsBanned)
            {
                return;
            }
            if (res.IsBanned)
            {
                IsDeviceBanned = true;
                IsDeviceTempBanned = res.IsTemporary;
                DeviceBanReason = string.IsNullOrWhiteSpace(res.Reason)
                    ? "Violating Terms of Service"
                    : res.Reason;
                DeviceBanExpiryDisplay = res.ExpiresAt;
                DeviceBanTagText = res.IsTemporary ? "TEMPORARY BAN" : "PERMANENT BAN";
                DeviceBanHeading = res.IsTemporary
                    ? "Device Temporarily Suspended"
                    : "Device Permanently Suspended";
                if (persist && Settings != null)
                {
                    Settings.LastKnownBanActive = true;
                    Settings.LastKnownBanIsTemporary = res.IsTemporary;
                    Settings.LastKnownBanReason = DeviceBanReason;
                    Settings.LastKnownBanExpiresAtUtc = res.ExpiresAt ?? string.Empty;
                    Settings.LastKnownBanScope = res.Scope ?? string.Empty;
                    SettingsService.Save(Settings);
                }
            }
            else
            {
                IsDeviceBanned = false;
                IsDeviceTempBanned = false;
                if (persist && Settings != null && Settings.LastKnownBanActive)
                {
                    Settings.LastKnownBanActive = false;
                    Settings.LastKnownBanIsTemporary = false;
                    Settings.LastKnownBanReason = string.Empty;
                    Settings.LastKnownBanExpiresAtUtc = string.Empty;
                    Settings.LastKnownBanScope = string.Empty;
                    SettingsService.Save(Settings);
                }
            }
        }

        private async Task InitializeAsync()
        {
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                ApplyPersistedBanIfActive();
                IsLoading = true;
                UpdateStatus = "Initializing...";
            });

            try
            {
                List<SkinModel> localSkins = await SkinSyncService.LoadLocalSkinsAsync().ConfigureAwait(false);
                if (localSkins.Count > 0)
                {
                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        AllSkins = localSkins;
                        RefreshUnlockedChristmasSkins();
                        SkinsTabVM.OnSkinsLoaded();
                    });
                }

                await SeasonalThemeService
                    .SyncRemoteSeasonalConfigAsync(UpdateService)
                    .ConfigureAwait(false);

                bool ranDeltaTextureSync = false;
                if (
                    !TextureDownloadService.AreTexturesInstalled()
                    && !UpdateService.IsOffline
                    && Directory.Exists(
                        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Textures", "Hulls")
                    )
                )
                {
                    UpdateStatus = "Checking for texture pack updates...";
                    _ = await TextureDownloadService.SyncDeltaTexturesAsync(
                        (status, _) =>
                        {
                            Application.Current?.Dispatcher.Invoke(() =>
                            {
                                UpdateStatus = status;
                            });
                        }
                    );
                    ranDeltaTextureSync = true;
                }

                if (!TextureDownloadService.AreTexturesInstalled())
                {
                    bool shouldDownload = true;
                    string initialPreference = Settings?.PreferredTextureMirror ?? "Cloudflare";

                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        TextureSourceSelectionDialog dialog = new(initialPreference);
                        if (
                            Application.Current?.MainWindow != null
                            && Application.Current.MainWindow.IsVisible
                        )
                        {
                            dialog.Owner = Application.Current.MainWindow;
                        }

                        bool? dialogResult = dialog.ShowDialog();
                        if (dialogResult == true)
                        {
                            if (Settings != null)
                            {
                                Settings.PreferredTextureMirror = dialog.SelectedMirror;
                                SettingsService.Save(Settings);
                            }
                            shouldDownload = true;
                        }
                        else
                        {
                            shouldDownload = false;
                        }
                    });

                    if (shouldDownload)
                    {
                        UpdateStatus = "Connecting to download server...";
                        bool downloaded =
                            await TextureDownloadService.DownloadAndExtractTexturesAsync(
                                (status, percent) =>
                                {
                                    Application.Current?.Dispatcher.Invoke(() =>
                                    {
                                        UpdateStatus = status;
                                    });
                                }
                            );

                        if (!downloaded)
                        {
                            Log.Warning(
                                "Could not download initial texture pack. App will run in offline mode."
                            );
                            _ = NotificationService.ShowAsync(
                                LocalizationService.GetString("Loc_Main_TexturePackTitle"),
                                LocalizationService.GetString("Loc_Main_TexturePackOffline"),
                                ControlAppearance.Caution
                            );
                        }
                    }
                    else
                    {
                        Log.Information(
                            "User skipped initial texture pack download. Running in offline mode."
                        );
                        _ = NotificationService.ShowAsync(
                            LocalizationService.GetString("Loc_Main_TexturePackTitle"),
                            LocalizationService.GetString("Loc_Main_TexturePackSkipped"),
                            ControlAppearance.Caution
                        );
                    }
                }

                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    IsLoading = false;
                    UpdateStatus = string.Empty;
                });

                await RunBackgroundStartupTasksAsync(ranDeltaTextureSync).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Unhandled exception during initialization.");
                _ = Application.Current?.Dispatcher.InvokeAsync(() =>
                {
                    IsLoading = false;
                    UpdateStatus = string.Empty;
                });
            }
        }

        private async Task RunBackgroundStartupTasksAsync(bool skipDeltaTextureSync = false)
        {
            Task<DeviceBanCheckResult?> banTask = Task.Run(async () =>
            {
                try
                {
                    DeviceBanCheckResult res = await DeviceBanService.VerifyDeviceStatusAsync();
                    await Application.Current.Dispatcher.InvokeAsync(() => ApplyBanResult(res));
                    if (!res.IsBanned)
                    {
                        DeviceBanService.StartPeriodicVerification(TimeSpan.FromMinutes(5));
                    }
                    return res;
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed initial device ban verification.");
                    return null;
                }
            });

            Task licenseTask = Task.Run(async () =>
            {
                try
                {
                    bool isUnlocked = await PremiumService.CheckAndSyncAssignedLicenseAsync(
                        Settings,
                        forceSync: true
                    );
                    Log.Information(
                        "Initial premium license sync completed. IsUnlocked: {IsUnlocked}",
                        isUnlocked
                    );
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed initial premium license sync.");
                }
            });

            Task backupsTask = Task.Run(() =>
            {
                try
                {
                    SwapService.PurgeOldBackups(Settings.MaxBackupRetentionDays);
                    Application.Current?.Dispatcher.Invoke(BackupsTabVM.LoadBackups);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to purge or load backups.");
                }
            });

            Task paintsTask = PaintsTabVM.LoadInGamePaintsAsync();
            Task shotEffectsTask = ShotEffectsTabVM.LoadShotEffectsAsync();
            Task updateCheckTask = CheckForAppUpdatesAsync();

            try
            {
                BeginBackgroundStatus("Checking account & syncing updates...");
                DeviceBanCheckResult? banCheck = await banTask;
                if (banCheck?.IsBanned == true)
                {
                    return;
                }

                Task remoteSkinsTask = LoadSkinsAsync(isBackgroundStartup: true);
                Task deltaTexturesTask =
                    !skipDeltaTextureSync && !UpdateService.IsOffline
                        ? TextureDownloadService.SyncDeltaTexturesAsync()
                        : Task.CompletedTask;

                await Task.WhenAll(licenseTask, _christmasAccessCheckTask);
                Task scriptsTask = SyncHtml5ScriptsAsync();

                await Task.WhenAll(
                    backupsTask,
                    paintsTask,
                    shotEffectsTask,
                    scriptsTask,
                    remoteSkinsTask,
                    deltaTexturesTask,
                    updateCheckTask
                );
            }
            finally
            {
                EndBackgroundStatus();
            }
        }

        public async Task ReloadSkinsDataAsync()
        {
            await LoadSkinsAsync();
        }

        public async Task LoadSkinsAsync(bool isBackgroundStartup = false)
        {
            try
            {
                if (!isBackgroundStartup)
                {
                    IsLoading = true;
                }

                void HandleProgressChanged(string status)
                {
                    SetActiveOrBackgroundStatus(status, isBackgroundStartup);
                }

                SkinSyncService.ProgressChanged += HandleProgressChanged;
                (List<SkinModel>? skins, List<InGamePaintModel>? remoteInGamePaints) = (null, null);
                try
                {
                    (skins, remoteInGamePaints) = await SkinSyncService.SyncAndLoadSkinsAsync();
                }
                finally
                {
                    SkinSyncService.ProgressChanged -= HandleProgressChanged;
                }

                if (!isBackgroundStartup)
                {
                    await SyncHtml5ScriptsAsync();
                }

                if (UpdateService.IsOffline)
                {
                    await NotificationService.ShowAsync(
                        LocalizationService.GetString("Loc_Main_OfflineModeTitle"),
                        LocalizationService.GetString("Loc_Main_OfflineModeDesc"),
                        ControlAppearance.Info
                    );
                }

                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    AllSkins = skins ?? [];
                    RefreshUnlockedChristmasSkins();
                    SkinsTabVM.OnSkinsLoaded();
                    PaintsTabVM.OnSkinsLoaded();
                });

                if (remoteInGamePaints != null)
                {
                    await PaintsTabVM.LoadInGamePaintsAsync();
                }

                int missingPreviewsCount = PaintsTabVM.InGamePaints.Count(p =>
                    !string.IsNullOrEmpty(p.PreviewImage)
                    && !File.Exists(
                        Path.Combine(
                            AppDomain.CurrentDomain.BaseDirectory,
                            p.PreviewImage.Replace("\\", "/")
                        )
                    )
                );
                if (missingPreviewsCount > 0 && !UpdateService.IsOffline)
                {
                    if (!isBackgroundStartup)
                    {
                        _ = Application.Current?.Dispatcher.BeginInvoke(() =>
                        {
                            UpdateStatus =
                                $"Downloading paint previews ({missingPreviewsCount})...";
                        });
                    }
                    int completedPreviews = 0;
                    object progressLock = new();
                    using SemaphoreSlim semaphore = new(10);
                    List<Task> downloadTasks = [];

                    foreach (InGamePaintModel paint in PaintsTabVM.InGamePaints)
                    {
                        if (string.IsNullOrEmpty(paint.PreviewImage))
                        {
                            continue;
                        }

                        string localPreview = Path.Combine(
                            AppDomain.CurrentDomain.BaseDirectory,
                            paint.PreviewImage.Replace("\\", "/")
                        );
                        if (File.Exists(localPreview))
                        {
                            continue;
                        }

                        string remoteUrl =
                            $"{Constants.GitHubRawUrl}/{paint.PreviewImage.Replace("\\", "/")}";
                        downloadTasks.Add(
                            Task.Run(async () =>
                            {
                                await semaphore.WaitAsync();
                                try
                                {
                                    if (!isBackgroundStartup)
                                    {
                                        lock (progressLock)
                                        {
                                            UpdateStatus =
                                                $"Syncing in-game paints ({completedPreviews + 1}/{missingPreviewsCount}): {paint.Name}...";
                                        }
                                    }

                                    Log.Information(
                                        "Downloading missing in-game paint preview: {Path}",
                                        paint.PreviewImage
                                    );
                                    _ = Directory.CreateDirectory(
                                        Path.GetDirectoryName(localPreview)!
                                    );
                                    using HttpResponseMessage res =
                                        await UpdateService.GetWithRetryAsync(remoteUrl);
                                    byte[] data = await res.Content.ReadAsByteArrayAsync();
                                    await File.WriteAllBytesAsync(localPreview, data);
                                }
                                catch (Exception ex)
                                {
                                    Log.Warning(
                                        "Failed to download in-game paint preview {Name}: {Message}",
                                        paint.Name,
                                        ex.Message
                                    );
                                }
                                finally
                                {
                                    int currentCompleted = Interlocked.Increment(
                                        ref completedPreviews
                                    );
                                    if (!isBackgroundStartup)
                                    {
                                        lock (progressLock)
                                        {
                                            UpdateStatus =
                                                $"Syncing in-game paints ({currentCompleted}/{missingPreviewsCount})...";
                                        }
                                    }
                                    _ = semaphore.Release();
                                }
                            })
                        );
                    }

                    await Task.WhenAll(downloadTasks);
                }

                if (!isBackgroundStartup)
                {
                    UpdateStatus = string.Empty;
                    IsLoading = false;
                }
            }
            catch (Exception ex)
            {
                IsLoading = false;
                Log.Error(ex, "Failed to load skins.");
                await NotificationService.ShowAsync(
                    LocalizationService.GetString("Loc_Msg_Error"),
                    LocalizationService.GetString("Loc_Main_FailedLoadSkins", ex.Message),
                    ControlAppearance.Danger
                );
            }
        }

        private int _deferredPackSyncActive;
        private FileSystemWatcher? _cacheDataWatcher;
        private CancellationTokenSource? _cacheWatcherDebounceCts;
        private readonly Lock _cacheWatcherLock = new();

        private void StartOrUpdateCacheDataWatcher(string? cacheRootPath)
        {
            lock (_cacheWatcherLock)
            {
                _cacheWatcherDebounceCts?.Cancel();
                _cacheWatcherDebounceCts?.Dispose();
                _cacheWatcherDebounceCts = null;

                _cacheDataWatcher?.Dispose();
                _cacheDataWatcher = null;

                if (string.IsNullOrWhiteSpace(cacheRootPath))
                {
                    return;
                }

                string? cacheDataDir = ResolveCacheDataDir(cacheRootPath);
                if (string.IsNullOrEmpty(cacheDataDir) || !Directory.Exists(cacheDataDir))
                {
                    return;
                }

                try
                {
                    FileSystemWatcher watcher = new(cacheDataDir, "f_*")
                    {
                        NotifyFilter =
                            NotifyFilters.FileName
                            | NotifyFilters.LastWrite
                            | NotifyFilters.Size,
                        IncludeSubdirectories = false,
                        EnableRaisingEvents = true,
                    };
                    watcher.Created += OnCacheDataBundleChanged;
                    watcher.Changed += OnCacheDataBundleChanged;
                    watcher.Renamed += OnCacheDataBundleChanged;
                    _cacheDataWatcher = watcher;
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to start Cache_Data watcher at {Dir}", cacheDataDir);
                }
            }
        }

        private static string? ResolveCacheDataDir(string cacheRootPath)
        {
            string trimmed = cacheRootPath.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar
            );
            if (
                string.Equals(
                    Path.GetFileName(trimmed),
                    "Cache_Data",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                return trimmed;
            }

            string direct = Path.Combine(trimmed, "Cache", "Cache_Data");
            if (Directory.Exists(direct))
            {
                return direct;
            }

            string sub = Path.Combine(trimmed, "Cache_Data");
            return Directory.Exists(sub) ? sub : null;
        }

        private void OnCacheDataBundleChanged(object sender, FileSystemEventArgs e)
        {
            if (Path.GetFileName(e.Name ?? string.Empty).Contains('.'))
            {
                return;
            }

            CancellationToken token;
            lock (_cacheWatcherLock)
            {
                _cacheWatcherDebounceCts?.Cancel();
                _cacheWatcherDebounceCts?.Dispose();
                _cacheWatcherDebounceCts = new CancellationTokenSource();
                token = _cacheWatcherDebounceCts.Token;
            }

            _ = Task.Run(
                async () =>
                {
                    try
                    {
                        await Task.Delay(2000, token).ConfigureAwait(false);
                        if (
                            token.IsCancellationRequested
                            || string.IsNullOrWhiteSpace(CachePath)
                            || !Directory.Exists(CachePath)
                        )
                        {
                            return;
                        }

                        string packHotkey = string.IsNullOrWhiteSpace(Settings.ProTankiPackHotkey)
                            ? "F8"
                            : Settings.ProTankiPackHotkey;
                        string skinAnimHotkey = string.IsNullOrWhiteSpace(
                            Settings.SkinAnimMenuHotkey
                        )
                            ? "F9"
                            : Settings.SkinAnimMenuHotkey;

                        bool hasPending = Html5CacheService.HasPendingHtml5Patches(
                            CachePath,
                            Settings,
                            packHotkey,
                            skinAnimHotkey
                        );
                        if (!hasPending)
                        {
                            return;
                        }

                        Log.Information(
                            "Detected unpatched/updated ProTanki HTML5 bundles in Cache_Data; triggering auto-sync."
                        );
                        await SyncHtml5ScriptsAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        Log.Warning("Cache_Data watcher auto-sync was canceled.");
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Cache_Data watcher auto-sync failed.");
                    }
                },
                token
            );
        }

        private async Task SyncHtml5ScriptsAsync()
        {
            try
            {
                bool scriptFileUpdated = false;
#if !DEBUG
                if (!UpdateService.IsOffline)
                {
                    string[] scriptPaths =
                    [
                        "Scripts/protanki_pack.js",
                        "Scripts/protanki_skin_animations.js",
                        "Scripts/ComboManager.js",
                        "Scripts/FavoritePaints.js",
                        "Scripts/BanGuard.js",
                        "Scripts/Automation.js",
                        "Scripts/BattleHistory.js",
                        "Scripts/ChatTranslator.js",
                        "Scripts/BattleListSort.js",
                        "Scripts/BattleListFilter.js",
                        "Scripts/BattleCreatePresets.js",
                        "Scripts/BattleLinkCopy.js",
                        "Scripts/BattleReplay.js",
                        "Scripts/ProfileViewer.js",
                        "Scripts/VoiceChat.js",
                        "Scripts/patch_signatures.json",
                    ];

                    bool[] updatedFlags = await Task.WhenAll(
                        scriptPaths.Select(async relativePath =>
                        {
                            string? remoteContent = await UpdateService.FetchRemoteTextFileAsync(
                                relativePath
                            );
                            if (string.IsNullOrWhiteSpace(remoteContent))
                            {
                                return false;
                            }

                            string localPath = Path.Combine(
                                AppDomain.CurrentDomain.BaseDirectory,
                                relativePath.Replace('/', Path.DirectorySeparatorChar)
                            );
                            string? existing = File.Exists(localPath)
                                ? await File.ReadAllTextAsync(localPath, Encoding.UTF8)
                                : null;

                            if (!string.Equals(existing, remoteContent, StringComparison.Ordinal))
                            {
                                string? dir = Path.GetDirectoryName(localPath);
                                if (!string.IsNullOrEmpty(dir))
                                {
                                    _ = Directory.CreateDirectory(dir);
                                }

                                await File.WriteAllTextAsync(
                                    localPath,
                                    remoteContent,
                                    Encoding.UTF8
                                );
                                Log.Information(
                                    "Updated local HTML5 script from remote: {Path}",
                                    relativePath
                                );
                                return true;
                            }

                            return false;
                        })
                    );
                    scriptFileUpdated = updatedFlags.Any(updated => updated);
                }
#endif

                await SyncHtml5CacheScriptsIfNeededAsync(scriptFileUpdated);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to sync HTML5 scripts.");
            }
            finally
            {
                _hasCompletedInitialScriptSync = true;
            }
        }

        private async Task SyncHtml5CacheScriptsIfNeededAsync(bool forcePendingUpdate = false)
        {
            if (string.IsNullOrWhiteSpace(CachePath) || !Directory.Exists(CachePath))
            {
                return;
            }

            await _html5ScriptSyncLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!CacheService.IsGameRunning())
                {
                    await Task.Run(() => ApplyHtml5ScriptsToCache(CachePath)).ConfigureAwait(false);
                }
                else
                {
                    string packHotkey = string.IsNullOrWhiteSpace(Settings.ProTankiPackHotkey)
                        ? "F8"
                        : Settings.ProTankiPackHotkey;
                    string skinAnimHotkey = string.IsNullOrWhiteSpace(Settings.SkinAnimMenuHotkey)
                        ? "F9"
                        : Settings.SkinAnimMenuHotkey;
                    bool updatePending = await Task.Run(() =>
                        forcePendingUpdate
                        || Html5CacheService.HasPendingHtml5Patches(
                            CachePath,
                            Settings,
                            packHotkey,
                            skinAnimHotkey
                        )
                    ).ConfigureAwait(false);
                    if (updatePending)
                    {
                        ScheduleDeferredPackSync(CachePath);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to sync HTML5 cache scripts.");
            }
            finally
            {
                _ = _html5ScriptSyncLock.Release();
            }
        }

        private void ApplyHtml5ScriptsToCache(string cachePath)
        {
            (bool detectedShaders, bool detectedSkinAnim) =
                Html5CacheService.GetAppliedScriptStatus(cachePath);
            bool shadersEnabled = Settings.EnableProTankiPack || detectedShaders;
            bool skinAnimEnabled = Settings.EnableSkinAnimations || detectedSkinAnim;
            string shaderHotkey = string.IsNullOrWhiteSpace(Settings.ProTankiPackHotkey)
                ? "F8"
                : Settings.ProTankiPackHotkey;
            string skinAnimHotkey = string.IsNullOrWhiteSpace(Settings.SkinAnimMenuHotkey)
                ? "F9"
                : Settings.SkinAnimMenuHotkey;

            bool isBackground = !IsLoading;
            BeginBackgroundStatus("Checking ProTanki HTML5 cache...");
            try
            {
                Html5CacheService.SyncAppliedScripts(
                    cachePath,
                    shadersEnabled,
                    shaderHotkey,
                    skinAnimEnabled,
                    skinAnimHotkey,
                    status => SetActiveOrBackgroundStatus(status, isBackground)
                );
            }
            finally
            {
                EndBackgroundStatus();
            }
        }

        private void ScheduleDeferredPackSync(string cachePath)
        {
            const string updateMsg =
                "ProTanki Pack update is ready. Please restart ProTanki to apply the changes.";
            Services.PackLogListener.PendingUpdateMessage = updateMsg;

            Services.PackLogListener? listener =
                App.ServiceProvider?.GetService(typeof(Services.PackLogListener))
                as Services.PackLogListener;
            bool startedTemporaryListener = false;
            if (listener != null && !listener.IsRunning)
            {
                listener.Start();
                startedTemporaryListener = listener.IsRunning;
            }

            _ = NotificationService.ShowAsync(
                LocalizationService.GetString("Loc_Main_PackUpdateReadyTitle"),
                LocalizationService.GetString("Loc_Main_PackUpdateReadyDesc"),
                ControlAppearance.Info
            );

            if (Interlocked.CompareExchange(ref _deferredPackSyncActive, 1, 0) != 0)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    while (CacheService.IsGameRunning())
                    {
                        await Task.Delay(3000).ConfigureAwait(false);
                    }

                    Services.PackLogListener.PendingUpdateMessage = null;
                    if (
                        startedTemporaryListener
                        && !Settings.EnablePackLogListener
                        && !Settings.EnableProTankiPack
                    )
                    {
                        listener?.Stop();
                    }

                    if (Directory.Exists(cachePath))
                    {
                        ApplyHtml5ScriptsToCache(cachePath);
                        Log.Information("Deferred ProTanki Pack sync completed after game exit.");
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Deferred ProTanki Pack sync failed.");
                }
                finally
                {
                    _ = Interlocked.Exchange(ref _deferredPackSyncActive, 0);
                }
            });
        }

        public async Task<bool> EnsureSafeToOperate()
        {
            if (string.IsNullOrWhiteSpace(CachePath) || !Directory.Exists(CachePath))
            {
                await NotificationService.ShowAsync(
                    LocalizationService.GetString("Loc_Msg_Error"),
                    LocalizationService.GetString("Loc_Main_InvalidCachePath"),
                    ControlAppearance.Danger
                );
                return false;
            }

            if (CacheService.IsGameRunning())
            {
                MessageBox messageBox = new()
                {
                    Title = LocalizationService.GetString("Loc_Main_GameRunningTitle"),
                    Content = LocalizationService.GetString("Loc_Main_GameRunningDesc"),
                    PrimaryButtonText = LocalizationService.GetString("Loc_Common_Ok"),
                    SecondaryButtonText = string.Empty,
                };
                _ = await messageBox.ShowDialogAsync();
                return false;
            }

            return true;
        }

        public void SaveTheme(ApplicationTheme theme)
        {
            Settings.Theme = theme;
            SaveSettings();
        }

        public void SaveSettings()
        {
            SettingsService.Save(Settings);
        }

        public async Task TriggerUpdateCheckAsync()
        {
            IsLoading = true;
            UpdateStatus = "Checking for updates...";
            _ = await CheckForAppUpdatesAsync(p => UpdateStatus = p);
            IsLoading = false;
            UpdateStatus = string.Empty;
        }

        internal async Task<bool> PerformUpdateCheckAsync(Action<string> onProgress)
        {
            return await CheckForAppUpdatesAsync(onProgress);
        }

        public string? LatestGitHubRelease { get; internal set; }

        public async Task ShowNotificationAsync(
            string title,
            string message,
            ControlAppearance appearance
        )
        {
            await NotificationService.ShowAsync(title, message, appearance);
        }

        private async Task<bool> CheckForAppUpdatesAsync(Action<string>? onProgress = null)
        {
            onProgress?.Invoke("Checking for updates...");

            GitHubReleaseModel? release = await UpdateService.CheckForAppUpdatesAsync();
            if (release != null)
            {
                LatestGitHubRelease = release.TagName;
                string currentVersion = FormatVersion(
                    Assembly.GetExecutingAssembly().GetName().Version
                );
                string latestVersion = release.TagName.TrimStart('v');

                Log.Information(
                    $"Current local version = {currentVersion}, Latest GitHub version = {latestVersion}"
                );

                if (IsNewerVersion(currentVersion, latestVersion))
                {
                    onProgress?.Invoke($"Update available: {release.TagName}");

                    string updateContent =
                        $"A new version ({release.TagName}) is available. Download and install it now?";
                    if (!string.IsNullOrWhiteSpace(release.Body))
                    {
                        updateContent += $"\n\nRelease notes:\n\n{release.Body}";
                    }

                    FlowDocumentScrollViewer docViewer = new()
                    {
                        MaxHeight = 350,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Document = MarkdownParser.ParseToFlowDocument(updateContent),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                    };

                    MessageBox messageBox = new()
                    {
                        Title = LocalizationService.GetString("Loc_Main_UpdateAvailableTitle"),
                        Content = docViewer,
                        PrimaryButtonText = LocalizationService.GetString("Loc_Main_UpdateNow"),
                        SecondaryButtonText = LocalizationService.GetString("Loc_Main_Later"),
                        MaxWidth = 580,
                    };

                    MessageBoxResult result = await messageBox.ShowDialogAsync();
                    if (result == MessageBoxResult.Primary)
                    {
                        onProgress?.Invoke(
                            LocalizationService.GetString("Loc_Main_DownloadingUpdate")
                        );
                        try
                        {
                            GitHubAssetModel exeAsset = release.Assets.FirstOrDefault(a =>
                                a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                            )
                                ?? throw new FileNotFoundException(
                                    "No installer executable (.exe) found in release assets."
                                );
                            void HandleProgress(double p)
                            {
                                onProgress?.Invoke(
                                    LocalizationService.GetString(
                                        "Loc_Main_DownloadingUpdatePercent",
                                        $"{p:F0}"
                                    )
                                );
                            }

                            await UpdateService.DownloadAndRunInstallerAsync(
                                exeAsset.BrowserDownloadUrl,
                                HandleProgress
                            );
                        }
                        catch (Exception ex)
                        {
                            Log.Error(ex, "Failed to download update installer.");
                            await NotificationService.ShowAsync(
                                LocalizationService.GetString("Loc_Main_UpdateErrorTitle"),
                                LocalizationService.GetString(
                                    "Loc_Main_UpdateErrorDesc",
                                    ex.Message
                                ),
                                ControlAppearance.Danger
                            );
                        }
                    }
                    return true;
                }
            }
            onProgress?.Invoke("App is up-to-date.");
            return false;
        }

        public static string FormatVersion(Version? version)
        {
            return version == null ? "3.0"
                : version.Build > 0 ? $"{version.Major}.{version.Minor}.{version.Build}"
                : $"{version.Major}.{version.Minor}";
        }

        internal static bool IsNewerVersion(string currentVersion, string latestVersion)
        {
            try
            {
                Version current = NormalizeVersion(new Version(currentVersion));
                Version latest = NormalizeVersion(new Version(latestVersion));
                return latest > current;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, $"Failed to parse versions: {currentVersion} vs {latestVersion}");
                return false;
            }
        }

        private static Version NormalizeVersion(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        public string ResolveActiveCachePath()
        {
            return !string.IsNullOrWhiteSpace(Settings.CustomHtml5CachePath)
                ? Settings.CustomHtml5CachePath
                : SwapService.DetectCachePath();
        }

        private void ExecuteBrowse(object? parameter)
        {
            Microsoft.Win32.OpenFolderDialog dialog = new()
            {
                Title = "Select ProTanki HTML5 Cache Folder",
                InitialDirectory = string.IsNullOrEmpty(CachePath)
                    ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
                    : CachePath,
            };

            if (dialog.ShowDialog() == true)
            {
                CachePath = dialog.FolderName;
                Settings.CustomHtml5CachePath = CachePath;
                SettingsService.Save(Settings);
                Html5CacheService.InvalidateCache();
                Log.Information(
                    "User selected custom HTML5 cache path: {Path}",
                    CachePath
                );
            }
        }

        private async Task ExecuteRestore(object? parameter)
        {
            if (!await EnsureSafeToOperate())
            {
                return;
            }

            string notificationTitle = string.Empty;
            string notificationMessage = string.Empty;
            ControlAppearance notificationAppearance = ControlAppearance.Info;

            try
            {
                IsLoading = true;

                UpdateStatus = "Restoring original textures...";
                Log.Information(
                    "Restoring original game textures from 'Originals' backup folder to cache path: {CachePath}",
                    CachePath
                );
                bool restored = await Task.Run(() => SwapService.RestoreFullCache(CachePath));
                if (restored)
                {
                    notificationTitle = "Success";
                    notificationMessage = "Original game textures successfully restored!";
                    notificationAppearance = ControlAppearance.Success;

                    UpdateStatus = "Restoring original textures...";
                    await Task.Delay(2500);
                }
                else
                {
                    notificationTitle = "Error";
                    notificationMessage =
                        "Failed to restore textures. Ensure you have applied swaps first so that backups exist.";
                    notificationAppearance = ControlAppearance.Danger;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to restore original textures.");
                notificationTitle = "Error";
                notificationMessage = $"Failed to restore: {ex.Message}";
                notificationAppearance = ControlAppearance.Danger;
            }
            finally
            {
                IsLoading = false;
                UpdateStatus = string.Empty;
            }

            if (!string.IsNullOrEmpty(notificationTitle))
            {
                await NotificationService.ShowAsync(
                    notificationTitle,
                    notificationMessage,
                    notificationAppearance
                );
            }
        }

        private async Task ExecuteClearCache(object? parameter)
        {
            if (!await EnsureSafeToOperate())
            {
                return;
            }

            string title = LocalizationService.GetString("Loc_ClearCache_ConfirmTitle");
            if (string.IsNullOrWhiteSpace(title) || title == "Loc_ClearCache_ConfirmTitle")
            {
                title = "Clear Cache";
            }

            string message = LocalizationService.GetString("Loc_ClearCache_ConfirmMessage");
            if (string.IsNullOrWhiteSpace(message) || message == "Loc_ClearCache_ConfirmMessage")
            {
                message =
                    "Are you sure you want to clear the ProTanki cache? All cached game textures will be removed.";
            }

            string yesText = LocalizationService.GetString("Loc_Common_Yes");
            if (string.IsNullOrWhiteSpace(yesText) || yesText == "Loc_Common_Yes")
            {
                yesText = "Yes";
            }

            string noText = LocalizationService.GetString("Loc_Common_No");
            if (string.IsNullOrWhiteSpace(noText) || noText == "Loc_Common_No")
            {
                noText = "No";
            }

            MessageBox messageBox = new()
            {
                Title = title,
                Content = message,
                PrimaryButtonText = yesText,
                CloseButtonText = noText,
                Owner = Application.Current?.MainWindow,
            };

            if (await messageBox.ShowDialogAsync() != MessageBoxResult.Primary)
            {
                return;
            }

            string notificationTitle = string.Empty;
            string notificationMessage = string.Empty;
            ControlAppearance notificationAppearance = ControlAppearance.Info;

            try
            {
                IsLoading = true;
                UpdateStatus = "Clearing ProTanki cache...";
                Log.Information($"Clearing ProTanki cache directory: {CachePath}");

                await Task.Run(() => SwapService.ClearCache(CachePath));

                notificationTitle = "Success";
                notificationMessage =
                    "ProTanki cache successfully cleared! Launch the game to re-cache textures.";
                notificationAppearance = ControlAppearance.Success;

                UpdateStatus = "Clearing ProTanki cache...";
                await Task.Delay(2500);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to clear cache.");
                notificationTitle = "Error";
                notificationMessage = $"Failed to clear cache: {ex.Message}";
                notificationAppearance = ControlAppearance.Danger;
            }
            finally
            {
                IsLoading = false;
                UpdateStatus = string.Empty;
            }

            if (!string.IsNullOrEmpty(notificationTitle))
            {
                await NotificationService.ShowAsync(
                    notificationTitle,
                    notificationMessage,
                    notificationAppearance
                );
            }
        }

        public void RefreshUnlockedChristmasSkins()
        {
            IReadOnlyList<string> unlocked = PremiumService.UnlockedChristmasSkinIds;
            bool isFullPremium = PremiumService.IsPremiumUnlocked;

            foreach (SkinModel skin in AllSkins)
            {
                skin.IsEventUnlocked =
                    skin.IsPremium
                    && !isFullPremium
                    && unlocked.Contains(skin.Name, StringComparer.OrdinalIgnoreCase);
            }

            SkinsTabVM.RefreshGiftedSkinsState();
            ChatTabVM.RefreshGiftedSkins();
        }

        private async Task CheckChristmasChatAccessAsync()
        {
            _ = await ChatService.CheckAccessAsync();
            PremiumService.NotifyAdminStatusChanged();
            _ = Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                IsChristmasChatVisible = true;
                ChatTabVM.RefreshSpecialThemeAccess();
                OnPropertyChanged(nameof(IsGlobalAuroraThemeVisible));
                OnPropertyChanged(nameof(AppTitleText));
            });
        }
    }
}
