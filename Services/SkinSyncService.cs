using Serilog;
using System.IO;
using System.Text.Json;
using System.Windows;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services
{
    public sealed class SkinSyncService(
        IUpdateService updateService,
        ISettingsService settingsService,
        IEquipmentTargetService? equipmentTargetService = null
    ) : ISkinSyncService
    {
        private readonly IUpdateService _updateService = updateService;
        private readonly ISettingsService _settingsService = settingsService;
        private readonly IEquipmentTargetService? _equipmentTargetService = equipmentTargetService;
        public event Action<string>? ProgressChanged;
        public event Action<SkinModel>? SkinPreviewUpdated;
        private readonly JsonSerializerOptions options = new() { WriteIndented = true };

        private static (string Name, string LocalPath, string RemoteFileName)[] GetSkinCategories(
            string baseDir
        )
        {
            return [
                (
                    Name: "Hulls",
                    LocalPath: Path.Combine(baseDir, Constants.HullsSkinsJson),
                    RemoteFileName: Constants.HullsSkinsJson
                ),
                (
                    Name: "Turrets",
                    LocalPath: Path.Combine(baseDir, Constants.TurretsSkinsJson),
                    RemoteFileName: Constants.TurretsSkinsJson
                ),
                (
                    Name: "Supplies",
                    LocalPath: Path.Combine(baseDir, Constants.SuppliesSkinsJson),
                    RemoteFileName: Constants.SuppliesSkinsJson
                ),
                (
                    Name: "Spawners",
                    LocalPath: Path.Combine(baseDir, Constants.SpawnersSkinsJson),
                    RemoteFileName: Constants.SpawnersSkinsJson
                ),
                (
                    Name: "Paints",
                    LocalPath: Path.Combine(baseDir, Constants.PaintsSkinsJson),
                    RemoteFileName: Constants.PaintsSkinsJson
                ),
                (
                    Name: "Animated Paints",
                    LocalPath: Path.Combine(baseDir, Constants.AnimatedPaintsSkinsJson),
                    RemoteFileName: Constants.AnimatedPaintsSkinsJson
                ),
            ];
        }

        internal static void ApplyDemonicPremiumFlags(IEnumerable<SkinModel> skins)
        {
            foreach (SkinModel skin in skins)
            {
                if (
                    (
                        skin.Name.Contains("Demonic", StringComparison.OrdinalIgnoreCase)
                        || skin.SourceFolder.Contains("Demonic", StringComparison.OrdinalIgnoreCase)
                        || skin.Name.Contains(" DC", StringComparison.OrdinalIgnoreCase)
                        || skin.SourceFolder.Contains("/DC/", StringComparison.OrdinalIgnoreCase)
                    )
                    && !skin.Name.Equals("Titan Demonic", StringComparison.OrdinalIgnoreCase)
                    && !skin.Name.Equals("Hammer DC Old", StringComparison.OrdinalIgnoreCase)
                    && !skin.Name.Equals("Ricochet DC Old", StringComparison.OrdinalIgnoreCase)
                )
                {
                    skin.IsPremium = true;
                }
            }
        }

        public async Task<List<SkinModel>> LoadLocalSkinsAsync(
            CancellationToken cancellationToken = default
        )
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            (string Name, string LocalPath, string RemoteFileName)[] categories = GetSkinCategories(baseDir);

            List<SkinModel>[] perCategory = await Task.WhenAll(
                categories.Select(async cat =>
                {
                    if (!File.Exists(cat.LocalPath))
                    {
                        return [];
                    }

                    try
                    {
                        string json = await File.ReadAllTextAsync(cat.LocalPath, cancellationToken);
                        if (string.IsNullOrEmpty(json))
                        {
                            return [];
                        }

                        List<SkinModel> skins = JsonSerializer.Deserialize<List<SkinModel>>(json)
                            ?? [];
                        ApplyDemonicPremiumFlags(skins);
                        return skins;
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "Failed to deserialize local {Category} skins.", cat.Name);
                        return [];
                    }
                })
            );

            List<SkinModel> combined = [];
            foreach (List<SkinModel> catSkins in perCategory)
            {
                combined.AddRange(catSkins);
            }
            return combined;
        }

        public async Task<(
            List<SkinModel> Skins,
            List<InGamePaintModel>? RemoteInGamePaints
        )> SyncAndLoadSkinsAsync(CancellationToken cancellationToken = default)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            (string Name, string LocalPath, string RemoteFileName)[] categories = GetSkinCategories(baseDir);

            List<SkinModel> combinedSkins = [];
            List<InGamePaintModel>? remoteInGamePaints = null;

            using SemaphoreSlim assetSemaphore = new(5, 5);
            Task<List<SkinModel>>[] categoryTasks = categories
                .Select(cat =>
                    SyncCategoryAsync(
                        cat.Name,
                        cat.LocalPath,
                        cat.RemoteFileName,
                        assetSemaphore,
                        cancellationToken
                    )
                )
                .ToArray();

            Task<List<InGamePaintModel>?> inGamePaintsTask = SyncInGamePaintsInternalAsync(
                baseDir,
                cancellationToken
            );
            Task equipmentTargetsTask = SyncEquipmentTargetsInternalAsync(
                baseDir,
                cancellationToken
            );

            await Task.WhenAll(Task.WhenAll(categoryTasks), inGamePaintsTask, equipmentTargetsTask);

            foreach (Task<List<SkinModel>> catTask in categoryTasks)
            {
                combinedSkins.AddRange(await catTask);
            }

            remoteInGamePaints = await inGamePaintsTask;
            return (combinedSkins, remoteInGamePaints);
        }

        private async Task<List<SkinModel>> SyncCategoryAsync(
            string Name,
            string LocalPath,
            string RemoteFileName,
            SemaphoreSlim assetSemaphore,
            CancellationToken cancellationToken
        )
        {
            {
                string localJson = File.Exists(LocalPath)
                    ? await File.ReadAllTextAsync(LocalPath, cancellationToken)
                    : string.Empty;
                List<SkinModel> catSkins = [];
                if (!string.IsNullOrEmpty(localJson))
                {
                    try
                    {
                        catSkins = JsonSerializer.Deserialize<List<SkinModel>>(localJson) ?? [];
                    }
                    catch (JsonException ex)
                    {
                        Log.Error(ex, $"Failed to deserialize local {Name} skins.");
                    }
                }

                if (_updateService.IsOffline)
                {
                    ApplyDemonicPremiumFlags(catSkins);
                    return catSkins;
                }

                ProgressChanged?.Invoke($"Syncing {Name.ToLower()} database...");
                (List<SkinModel>? remoteSkins, string? remoteJson) =
                    await _updateService.FetchRemoteSkinsFileAsync(RemoteFileName);

                if (remoteSkins != null && remoteJson != localJson)
                {
                    bool skipTargets = _settingsService.Load().SkipRemoteTargetSync;
                    Log.Information(
                        $"Remote {RemoteFileName} is different from local. Merging changes... (PreserveLocalTargets: {skipTargets})"
                    );
                    bool merged = false;
                    foreach (SkinModel remoteSkin in remoteSkins)
                    {
                        if (
                            RemoteFileName == Constants.PaintsSkinsJson
                            && remoteSkin.ItemName != null
                            && (
                                remoteSkin.ItemName.Equals(
                                    "Animated",
                                    StringComparison.OrdinalIgnoreCase
                                )
                                || remoteSkin.ItemName.Equals(
                                    "Noizy Paints",
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                        )
                        {
                            continue;
                        }

                        SkinModel? localSkin = catSkins.FirstOrDefault(s =>
                            s.Name.Equals(remoteSkin.Name, StringComparison.OrdinalIgnoreCase)
                            && (s.ItemName ?? string.Empty).Equals(
                                remoteSkin.ItemName ?? string.Empty,
                                StringComparison.OrdinalIgnoreCase
                            )
                        );
                        if (localSkin != null)
                        {
                            bool targetsChanged =
                                localSkin.DetailsTarget != remoteSkin.DetailsTarget
                                || localSkin.LightmapTarget != remoteSkin.LightmapTarget
                                || localSkin.AlphaTarget != remoteSkin.AlphaTarget
                                || localSkin.ModelTarget != remoteSkin.ModelTarget
                                || localSkin.SecondaryDetailsTarget
                                    != remoteSkin.SecondaryDetailsTarget
                                || localSkin.SecondaryModelTarget
                                    != remoteSkin.SecondaryModelTarget;

                            bool isLocalEncrypted = localSkin.SourceFolder.StartsWith(
                                "Textures/Encrypted",
                                StringComparison.OrdinalIgnoreCase
                            );
                            bool isAnimatedCategory =
                                (
                                    localSkin.ItemName != null
                                    && localSkin.ItemName.Equals(
                                        "Animated",
                                        StringComparison.OrdinalIgnoreCase
                                    )
                                )
                                || (
                                    remoteSkin.ItemName != null
                                    && remoteSkin.ItemName.Equals(
                                        "Animated",
                                        StringComparison.OrdinalIgnoreCase
                                    )
                                );

                            bool isAnimated =
                                isAnimatedCategory
                                || localSkin.SourceFolder.StartsWith(
                                    "Textures/Paints/Animated",
                                    StringComparison.OrdinalIgnoreCase
                                )
                                || localSkin.SourceFolder.StartsWith(
                                    "Textures/Encrypted/Paints/Animated",
                                    StringComparison.OrdinalIgnoreCase
                                );

                            bool metaChanged =
                                !isLocalEncrypted
                                && (
                                    localSkin.SourceFolder != remoteSkin.SourceFolder
                                    || localSkin.PreviewImage != remoteSkin.PreviewImage
                                );

                            if (targetsChanged || metaChanged || isAnimated)
                            {
                                if (!skipTargets)
                                {
                                    localSkin.DetailsTarget = remoteSkin.DetailsTarget;
                                    localSkin.LightmapTarget = remoteSkin.LightmapTarget;
                                    localSkin.AlphaTarget = remoteSkin.AlphaTarget;
                                    localSkin.ModelTarget = remoteSkin.ModelTarget;
                                    localSkin.SecondaryDetailsTarget =
                                        remoteSkin.SecondaryDetailsTarget;
                                    localSkin.SecondaryModelTarget =
                                        remoteSkin.SecondaryModelTarget;
                                }
                                else if (targetsChanged)
                                {
                                    Log.Information(
                                        "Preserve Local Target URLs enabled: preserved local targets for {SkinName}.",
                                        localSkin.Name
                                    );
                                }

                                if (isAnimatedCategory)
                                {
                                    localSkin.SourceFolder = "Textures/Encrypted/Paints/Animated";
                                    localSkin.PreviewImage =
                                        $"Textures/Encrypted/Paints/Animated/{localSkin.Name}_preview.png";
                                    localSkin.IsPremium = true;
                                }
                                else if (!isLocalEncrypted)
                                {
                                    localSkin.SourceFolder = remoteSkin.SourceFolder;
                                    localSkin.PreviewImage = remoteSkin.PreviewImage;
                                }
                                merged = true;
                            }

                            if (localSkin.IsExperimental != remoteSkin.IsExperimental)
                            {
                                localSkin.IsExperimental = remoteSkin.IsExperimental;
                                merged = true;
                            }

                            if (localSkin.IsPremium != remoteSkin.IsPremium)
                            {
                                localSkin.IsPremium = remoteSkin.IsPremium;
                                merged = true;
                            }
                        }
                        else
                        {
                            if (
                                remoteSkin.ItemName != null
                                && remoteSkin.ItemName.Equals(
                                    "Animated",
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                            {
                                remoteSkin.SourceFolder = "Textures/Encrypted/Paints/Animated";
                                remoteSkin.PreviewImage =
                                    $"Textures/Encrypted/Paints/Animated/{remoteSkin.Name}_preview.png";
                                remoteSkin.IsPremium = true;
                            }
                            catSkins.Add(remoteSkin);
                            merged = true;
                        }
                    }

                    HashSet<string> remoteKeys = new(
                        remoteSkins.Select(s => $"{s.ItemName ?? string.Empty}:{s.Name}"),
                        StringComparer.OrdinalIgnoreCase
                    );
                    int removed = catSkins.RemoveAll(s =>
                        !remoteKeys.Contains($"{s.ItemName ?? string.Empty}:{s.Name}")
                        && s.ItemName != "Uploaded"
                        && !s.SourceFolder.StartsWith(
                            "Textures/Encrypted",
                            StringComparison.OrdinalIgnoreCase
                        )
                        && !s.IsPremium
                        && IsSkinMissingAssets(s)
                    );
                    if (removed > 0)
                    {
                        merged = true;
                    }

                    if (merged)
                    {
                        string mergedJson = JsonSerializer.Serialize(catSkins, options);
                        await AtomicWriteAllTextAsync(LocalPath, mergedJson, cancellationToken);
                    }
                }

                List<SkinModel> missing =
                [
                    .. catSkins.Where(s => s.ItemName != "Uploaded" && IsSkinMissingAssets(s)),
                ];
                if (missing.Count > 25)
                {
                    Log.Warning(
                        "{Count} {Category} skins are missing. Skipping individual file sync to prevent GitHub rate limits.",
                        missing.Count,
                        Name
                    );
                }

                if (missing.Count > 0 && missing.Count <= 25 && !_updateService.IsOffline)
                {
                    int completed = 0;
                    object progressLock = new();
                    List<Task> downloadTasks = [];

                    foreach (SkinModel skin in missing)
                    {
                        downloadTasks.Add(
                            Task.Run(
                                async () =>
                                {
                                    await assetSemaphore.WaitAsync(cancellationToken);
                                    try
                                    {
                                        lock (progressLock)
                                        {
                                            ProgressChanged?.Invoke(
                                                $"Syncing {Name.ToLower()} ({completed + 1}/{missing.Count}): {skin.Name}..."
                                            );
                                        }

                                        await _updateService.EnsureAssetsExistAsync(skin, p =>
                                        {
                                            lock (progressLock)
                                            {
                                                ProgressChanged?.Invoke(
                                                    $"Syncing {Name.ToLower()} ({completed + 1}/{missing.Count}): {skin.Name} - {p}"
                                                );
                                            }
                                        });

                                        Application.Current?.Dispatcher.Invoke(() =>
                                        {
                                            skin.NotifyPreviewChanged();
                                            SkinPreviewUpdated?.Invoke(skin);
                                        });
                                    }
                                    finally
                                    {
                                        _ = assetSemaphore.Release();
                                        int currentCompleted = Interlocked.Increment(ref completed);
                                        lock (progressLock)
                                        {
                                            ProgressChanged?.Invoke(
                                                $"Syncing {Name.ToLower()} ({currentCompleted}/{missing.Count})..."
                                            );
                                        }
                                    }
                                },
                                cancellationToken
                            )
                        );
                    }

                    await Task.WhenAll(downloadTasks);
                }

                ApplyDemonicPremiumFlags(catSkins);
                return catSkins;
            }
        }

        private async Task<List<InGamePaintModel>?> SyncInGamePaintsInternalAsync(
            string baseDir,
            CancellationToken cancellationToken
        )
        {
            List<InGamePaintModel>? remoteInGamePaints = null;
            try
            {
                string localInGamePath = Path.Combine(baseDir, Constants.InGamePaintsJson);
                string localInGameJson = File.Exists(localInGamePath)
                    ? await File.ReadAllTextAsync(localInGamePath, cancellationToken)
                    : string.Empty;
                ProgressChanged?.Invoke("Syncing in-game paints database...");
                (List<InGamePaintModel>? fetchedPaints, string? remoteInGameJson) =
                    await _updateService.FetchRemoteInGamePaintsFileAsync(
                        Constants.InGamePaintsJson
                    );
                if (fetchedPaints != null && remoteInGameJson != localInGameJson)
                {
                    Log.Information(
                        "Remote ingame_paints.json is different from local. Updating..."
                    );
                    await AtomicWriteAllTextAsync(
                        localInGamePath,
                        remoteInGameJson!,
                        cancellationToken
                    );
                    remoteInGamePaints = fetchedPaints;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to sync remote ingame_paints.json");
            }

            return remoteInGamePaints;
        }

        private async Task SyncEquipmentTargetsInternalAsync(
            string baseDir,
            CancellationToken cancellationToken
        )
        {
            try
            {
                if (!_updateService.IsOffline && !_settingsService.Load().SkipRemoteTargetSync)
                {
                    string localTargetsPath = Path.Combine(baseDir, Constants.EquipmentTargetsJson);
                    string localTargetsJson = File.Exists(localTargetsPath)
                        ? await File.ReadAllTextAsync(localTargetsPath, cancellationToken)
                        : string.Empty;
                    string? remoteTargetsJson = await _updateService.FetchRemoteTextFileAsync(
                        Constants.EquipmentTargetsJson
                    );
                    if (
                        !string.IsNullOrWhiteSpace(remoteTargetsJson)
                        && remoteTargetsJson != localTargetsJson
                    )
                    {
                        EquipmentTargetsCatalog? parsedTargets =
                            JsonSerializer.Deserialize<EquipmentTargetsCatalog>(remoteTargetsJson);
                        if (parsedTargets != null)
                        {
                            await AtomicWriteAllTextAsync(
                                localTargetsPath,
                                remoteTargetsJson,
                                cancellationToken
                            );
                            Log.Information("Updated local equipment_targets.json from remote.");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to sync remote equipment_targets.json");
            }
            finally
            {
                _equipmentTargetService?.Reload();
            }
        }

        public async Task<List<ShotEffectModel>> SyncAndLoadShotEffectsAsync(
            CancellationToken cancellationToken = default
        )
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string localPath = Path.Combine(baseDir, Constants.ShotEffectsJson);

            string localJson = File.Exists(localPath)
                ? await File.ReadAllTextAsync(localPath, cancellationToken)
                : string.Empty;
            List<ShotEffectModel> shotEffects = [];
            if (!string.IsNullOrEmpty(localJson))
            {
                try
                {
                    shotEffects = JsonSerializer.Deserialize<List<ShotEffectModel>>(localJson)
                        ?? [];
                }
                catch (JsonException ex)
                {
                    Log.Error(ex, "Failed to deserialize local shot effects.");
                }
            }

            if (_updateService.IsOffline)
            {
                return shotEffects;
            }

            try
            {
                ProgressChanged?.Invoke("Syncing shot effects database...");
                (List<ShotEffectModel>? remoteEffects, string? remoteJson) =
                    await _updateService.FetchRemoteShotEffectsFileAsync(Constants.ShotEffectsJson);

                if (remoteEffects != null && remoteJson != localJson)
                {
                    bool skipTargets = _settingsService.Load().SkipRemoteTargetSync;
                    Log.Information(
                        $"Remote shot_effects.json is different from local. Merging changes... (PreserveLocalTargets: {skipTargets})"
                    );
                    bool merged = false;
                    foreach (ShotEffectModel remoteEffect in remoteEffects)
                    {
                        ShotEffectModel? localEffect = shotEffects.FirstOrDefault(s =>
                            s.Turret.Equals(remoteEffect.Turret, StringComparison.OrdinalIgnoreCase)
                            && s.Name.Equals(remoteEffect.Name, StringComparison.OrdinalIgnoreCase)
                        );
                        if (localEffect != null)
                        {
                            bool targetsChanged =
                                string.Join(",", localEffect.Targets)
                                != string.Join(",", remoteEffect.Targets);
                            bool metaChanged =
                                !localEffect.SourceFolder.Equals(
                                    remoteEffect.SourceFolder,
                                    StringComparison.OrdinalIgnoreCase
                                )
                                || !localEffect.PreviewImage.Equals(
                                    remoteEffect.PreviewImage,
                                    StringComparison.OrdinalIgnoreCase
                                )
                                || localEffect.IsPremium != remoteEffect.IsPremium;

                            if (targetsChanged || metaChanged)
                            {
                                localEffect.SourceFolder = remoteEffect.SourceFolder;
                                localEffect.PreviewImage = remoteEffect.PreviewImage;
                                localEffect.IsPremium = remoteEffect.IsPremium;
                                if (!skipTargets)
                                {
                                    localEffect.Targets = remoteEffect.Targets;
                                }
                                else if (targetsChanged)
                                {
                                    Log.Information(
                                        "Preserve Local Target URLs enabled: preserved local shot effect targets for {Turret} - {Name}.",
                                        localEffect.Turret,
                                        localEffect.Name
                                    );
                                }
                                merged = true;
                            }
                        }
                        else
                        {
                            shotEffects.Add(remoteEffect);
                            merged = true;
                        }
                    }

                    HashSet<string> remoteKeys = new(
                        remoteEffects.Select(s => $"{s.Turret}:{s.Name}"),
                        StringComparer.OrdinalIgnoreCase
                    );
                    int removed = shotEffects.RemoveAll(s =>
                        !remoteKeys.Contains($"{s.Turret}:{s.Name}")
                    );
                    if (removed > 0)
                    {
                        merged = true;
                    }

                    if (merged)
                    {
                        string mergedJson = JsonSerializer.Serialize(shotEffects, options);
                        await AtomicWriteAllTextAsync(localPath, mergedJson, cancellationToken);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to sync remote shot_effects.json");
            }

            return shotEffects;
        }

        public List<BackupModel> LoadBackups()
        {
            string backupsRoot = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                Constants.BackupsDir,
                "Html5"
            );
            if (!Directory.Exists(backupsRoot))
            {
                return [];
            }

            List<BackupModel> backups = [];

            string[] zipFiles = Directory.GetFiles(backupsRoot, "*.zip");
            foreach (string file in zipFiles)
            {
                FileInfo fi = new(file);
                string nameWithoutExt = Path.GetFileNameWithoutExtension(file);
                backups.Add(
                    new BackupModel
                    {
                        FolderName = fi.Name,
                        DisplayName = nameWithoutExt.Replace("_", " "),
                        CreationDate = fi.CreationTime,
                        FullPath = fi.FullName,
                    }
                );
            }

            return [.. backups.OrderByDescending(b => b.CreationDate)];
        }

        public List<InGamePaintModel> LoadInGamePaints()
        {
            string jsonPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                Constants.InGamePaintsJson
            );
            List<InGamePaintModel> list = [];

            if (File.Exists(jsonPath))
            {
                try
                {
                    string json = File.ReadAllText(jsonPath);
                    list = JsonSerializer.Deserialize<List<InGamePaintModel>>(json) ?? [];
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Failed to deserialize ingame_paints.json");
                }
            }

            string inGameDir = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Textures",
                "Paints",
                "InGame"
            );
            if (Directory.Exists(inGameDir))
            {
                string[] files =
                [
                    .. Directory
                        .GetFiles(inGameDir, "*.*")
                        .Where(f =>
                            f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                            || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                            || f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                        ),
                ];

                bool modified = false;
                foreach (string file in files)
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (!list.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    {
                        string relativePreview = Path.Combine(
                                "Textures",
                                "Paints",
                                "InGame",
                                Path.GetFileName(file)
                            )
                            .Replace("\\", "/");
                        string targetUrl = name.ToLower();

                        list.Add(
                            new InGamePaintModel
                            {
                                Name = name,
                                PreviewImage = relativePreview,
                                TargetUrl = targetUrl,
                            }
                        );
                        modified = true;
                    }
                }

                if (modified || !File.Exists(jsonPath))
                {
                    try
                    {
                        string json = JsonSerializer.Serialize(list, options);
                        File.WriteAllText(jsonPath, json);
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "Failed to write ingame_paints.json");
                    }
                }
            }

            return list;
        }

        private static async Task AtomicWriteAllTextAsync(
            string path,
            string contents,
            CancellationToken cancellationToken = default
        )
        {
            string directory = Path.GetDirectoryName(path) ?? string.Empty;
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                _ = Directory.CreateDirectory(directory);
            }

            string tempPath = path + ".tmp";
            await File.WriteAllTextAsync(tempPath, contents, cancellationToken);
            File.Move(tempPath, path, overwrite: true);
        }

        private bool IsSkinMissingAssets(SkinModel skin)
        {
            if (
                string.IsNullOrEmpty(skin.PreviewImage)
                || skin.PreviewImage.StartsWith("pack:", StringComparison.OrdinalIgnoreCase)
            )
            {
                return false;
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string previewPath = Path.GetFullPath(
                Path.Combine(baseDir, skin.PreviewImage.Replace("\\", "/"))
            );
            if (!File.Exists(previewPath))
            {
                return true;
            }

            if (skin.Category.Equals("Paints", StringComparison.OrdinalIgnoreCase))
            {
                string folder = Path.Combine(baseDir, skin.SourceFolder.Replace("\\", "/"));
                bool found = false;
                if (Directory.Exists(folder))
                {
                    string[] allowedExts =
                    [
                        ".png",
                        ".jpg",
                        ".jpeg",
                        ".png.enc",
                        ".jpg.enc",
                        ".jpeg.enc",
                    ];
                    foreach (string ext in allowedExts)
                    {
                        if (File.Exists(Path.Combine(folder, $"{skin.Name}{ext}")))
                        {
                            found = true;
                            break;
                        }
                    }
                }
                return !found;
            }

            List<string> suffixes =
                skin.Category.Equals("Supplies", StringComparison.OrdinalIgnoreCase)
                || skin.Category.Equals("Spawners", StringComparison.OrdinalIgnoreCase)
                    ? (
                        skin.Category.Equals("Spawners", StringComparison.OrdinalIgnoreCase)
                        && skin.Name.Contains("Parachute", StringComparison.OrdinalIgnoreCase)
                            ? ["para"]
                            : ["details"]
                    )
                    : ["details", "lightmap"];

            if (!string.IsNullOrEmpty(skin.AlphaTarget))
            {
                suffixes.Add("alpha");
            }

            string baseFolder = Path.Combine(baseDir, skin.SourceFolder.Replace("\\", "/"));
            if (!Directory.Exists(baseFolder))
            {
                return true;
            }

            string targetFolder = baseFolder;
            if (
                skin.Category is "Turrets" or "Hulls"
                && !Directory.EnumerateFiles(baseFolder, "details.*").Any()
            )
            {
                string m3Folder = Path.Combine(baseFolder, "M3");
                if (Directory.Exists(m3Folder))
                {
                    targetFolder = m3Folder;
                }
            }

            foreach (string suffix in suffixes)
            {
                bool found = false;
                if (Directory.Exists(targetFolder))
                {
                    string[] matchingFiles = Directory.GetFiles(targetFolder, $"{suffix}.*");
                    foreach (string file in matchingFiles)
                    {
                        string fname = Path.GetFileName(file);
                        if (fname.EndsWith(".enc", StringComparison.OrdinalIgnoreCase))
                        {
                            found = true;
                            break;
                        }
                        string ext = Path.GetExtension(file).ToLower();
                        string[] allowed = [".png", ".jpg", ".jpeg"];
                        if (allowed.Contains(ext))
                        {
                            found = true;
                            break;
                        }
                    }
                }
                if (!found)
                {
                    return true;
                }
            }

            if (!string.IsNullOrEmpty(skin.ModelTarget))
            {
                if (
                    !File.Exists(Path.Combine(targetFolder, "object.3ds"))
                    && !File.Exists(Path.Combine(targetFolder, "object.3ds.enc"))
                    && !File.Exists(Path.Combine(baseFolder, "object.3ds"))
                    && !File.Exists(Path.Combine(baseFolder, "object.3ds.enc"))
                )
                {
                    return true;
                }
            }

            return false;
        }
    }
}
