using Serilog;
using System.Buffers.Binary;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;
using TextureSwapper.Services.Composers;

namespace TextureSwapper.Services
{
    public sealed class PackSwapperService
    {
        private const uint BntMagic = 0x544E4231;
        public const int MaxOriginalBntBytes = 32 * 1024 * 1024;

        private readonly ISettingsService _settingsService;
        private readonly IPremiumService _premiumService;
        private readonly IBntArchiveService _bntArchiveService;
        private readonly ITaraService _taraService;
        private readonly IEquipmentTargetService _equipmentTargetService;
        private readonly string _liveSwapsDir;
        private readonly string _itemsDir;
        private readonly string _activeSwapsFile;
        private readonly string _originalsDir;
        private readonly Lock _stateLock = new();

        private static readonly HttpClient RepoAssetHttpClient = new(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) }
        )
        {
            Timeout = TimeSpan.FromSeconds(15),
        };

        private static readonly JsonSerializerOptions JsonReadOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        private static readonly JsonSerializerOptions JsonWriteOptions = new()
        {
            WriteIndented = false,
        };

        private readonly Dictionary<string, AppliedSwapRecord> _appliedItems = new(
            StringComparer.Ordinal
        );
        private readonly Dictionary<long, string> _activeResourceFiles = [];

        private sealed class AppliedEntryOverride
        {
            public long ResourceId { get; set; }
            public string EntryFileName { get; set; } = string.Empty;
            public string RelativeDataPath { get; set; } = string.Empty;
            public bool IsUpdatedAlpha { get; set; }
        }

        private sealed class AppliedSwapRecord
        {
            public string ItemKey { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string Category { get; set; } = string.Empty;
            public string ItemName { get; set; } = string.Empty;
            public string Tier { get; set; } = string.Empty;
            public string Turret { get; set; } = string.Empty;
            public string SourceFolder { get; set; } = string.Empty;
            public bool IsPremium { get; set; }
            public List<long> ResourceIds { get; set; } = [];
            public List<AppliedEntryOverride> Overrides { get; set; } = [];
        }

        private sealed class PersistedLiveSwapsState
        {
            public Dictionary<string, AppliedSwapRecord> Items { get; set; } = new(
                StringComparer.Ordinal
            );
        }

        static PackSwapperService()
        {
            _ = RepoAssetHttpClient.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "TextureSwapper/2.0"
            );
        }

        public PackSwapperService(
            ISettingsService settingsService,
            IPremiumService premiumService,
            IBntArchiveService bntArchiveService,
            ITaraService taraService,
            IEquipmentTargetService equipmentTargetService
        )
        {
            _settingsService = settingsService;
            _premiumService = premiumService;
            _bntArchiveService = bntArchiveService;
            _taraService = taraService;
            _equipmentTargetService = equipmentTargetService;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _liveSwapsDir = Path.Combine(baseDir, "LiveSwaps");
            _itemsDir = Path.Combine(_liveSwapsDir, "items");
            _activeSwapsFile = Path.Combine(_liveSwapsDir, "active_swaps.json");
            _originalsDir = Path.Combine(baseDir, Constants.BackupsDir, "Html5", Constants.OriginalsDir);

            LoadState();
        }

        private void LoadState()
        {
            lock (_stateLock)
            {
                _appliedItems.Clear();
                _activeResourceFiles.Clear();

                if (!File.Exists(_activeSwapsFile))
                {
                    return;
                }

                try
                {
                    string json = File.ReadAllText(_activeSwapsFile, Encoding.UTF8);
                    PersistedLiveSwapsState? state = JsonSerializer.Deserialize<PersistedLiveSwapsState>(
                        json,
                        JsonReadOptions
                    );
                    if (state?.Items == null)
                    {
                        return;
                    }

                    foreach ((string key, AppliedSwapRecord rec) in state.Items)
                    {
                        _appliedItems[key] = rec;
                        foreach (long resId in rec.ResourceIds)
                        {
                            string bntPath = Path.Combine(_liveSwapsDir, $"{resId}.bnt");
                            if (File.Exists(bntPath))
                            {
                                _activeResourceFiles[resId] = bntPath;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to load LiveSwaps active_swaps.json");
                }
            }
        }

        private void SaveStateLocked()
        {
            _ = Directory.CreateDirectory(_liveSwapsDir);
            PersistedLiveSwapsState state = new()
            {
                Items = new Dictionary<string, AppliedSwapRecord>(
                    _appliedItems,
                    StringComparer.Ordinal
                ),
            };
            string json = JsonSerializer.Serialize(state, JsonWriteOptions);
            string tmp = _activeSwapsFile + ".tmp";
            File.WriteAllText(tmp, json, Encoding.UTF8);
            File.Move(tmp, _activeSwapsFile, overwrite: true);
        }

        public void ClearLiveSwapsState()
        {
            lock (_stateLock)
            {
                _appliedItems.Clear();
                _activeResourceFiles.Clear();
                try
                {
                    if (Directory.Exists(_liveSwapsDir))
                    {
                        Directory.Delete(_liveSwapsDir, recursive: true);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to delete LiveSwaps directory");
                }
            }
        }

        public bool SaveOriginalBntIfMissing(long resourceId, byte[] bntBytes)
        {
            if (resourceId <= 0 || bntBytes == null || bntBytes.Length < 8 || bntBytes.Length > MaxOriginalBntBytes)
            {
                return false;
            }

            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(bntBytes.AsSpan(0, 4));
            if (magic != BntMagic)
            {
                return false;
            }

            _ = _bntArchiveService.Unpack(bntBytes);

            _ = Directory.CreateDirectory(_originalsDir);
            string origPath = Path.Combine(_originalsDir, $"{resourceId}.bnt");
            lock (_stateLock)
            {
                if (File.Exists(origPath))
                {
                    return true;
                }

                string tmp = origPath + ".tmp";
                File.WriteAllBytes(tmp, bntBytes);
                File.Move(tmp, origPath, overwrite: false);
            }

            return true;
        }

        public byte[]? GetOriginalBntBytes(long resourceId)
        {
            if (resourceId <= 0)
            {
                return null;
            }

            string origPath = Path.Combine(_originalsDir, $"{resourceId}.bnt");
            return File.Exists(origPath) ? File.ReadAllBytes(origPath) : null;
        }

        public byte[]? GetOriginalEntryBytes(long resourceId, string entryFileName)
        {
            byte[]? bnt = GetOriginalBntBytes(resourceId);
            if (bnt == null || string.IsNullOrWhiteSpace(entryFileName))
            {
                return null;
            }

            List<TaraEntry> entries = _bntArchiveService.Unpack(bnt);
            TaraEntry? match = entries.FirstOrDefault(e =>
                e.FileName.Equals(entryFileName, StringComparison.OrdinalIgnoreCase)
            );
            return match?.Data;
        }

        public byte[]? GetLiveSwappedBntBytes(long resourceId)
        {
            if (resourceId <= 0)
            {
                return null;
            }

            lock (_stateLock)
            {
                if (
                    _activeResourceFiles.TryGetValue(resourceId, out string? path)
                    && File.Exists(path)
                )
                {
                    return File.ReadAllBytes(path);
                }

                string fallback = Path.Combine(_liveSwapsDir, $"{resourceId}.bnt");
                return File.Exists(fallback) ? File.ReadAllBytes(fallback) : null;
            }
        }

        public JsonObject BuildPremiumStatusObject()
        {
            AppSettings settings = _settingsService.Load();
            bool isUnlocked = _premiumService.IsPremiumUnlocked;
            string key = settings.PremiumLicenseKey ?? string.Empty;
            string maskedKey =
                key.Length >= 8 ? $"{key[..4]}****{key[^4..]}"
                : string.IsNullOrWhiteSpace(key) ? string.Empty
                : "****";

            string hwidPrefix = string.Empty;
            try
            {
                string hwid = HardwareFingerprintHelper.GetMachineHwid();
                if (hwid.Length >= 8)
                {
                    hwidPrefix = hwid[..8];
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to get machine HWID.");
            }

            JsonArray christmasArr = [.. _premiumService.UnlockedChristmasSkinIds];

            return new JsonObject
            {
                ["isPremiumUnlocked"] = isUnlocked,
                ["isTrial"] = settings.IsTrialLicense && isUnlocked,
                ["hasClaimedTrial"] = settings.HasClaimedTrial,
                ["expiresAtUtc"] = settings.PremiumExpiresAtUtc ?? string.Empty,
                ["maskedKey"] = maskedKey,
                ["nickname"] = settings.UserNickname ?? string.Empty,
                ["hwidPrefix"] = hwidPrefix,
                ["unlockedChristmasSkins"] = christmasArr,
            };
        }

        public JsonObject GetStatusJson()
        {
            lock (_stateLock)
            {
                JsonArray activeIds = [.. _activeResourceFiles.Keys.OrderBy(x => x)];

                JsonArray backedUpIds = [];
                if (Directory.Exists(_originalsDir))
                {
                    foreach (string file in Directory.EnumerateFiles(_originalsDir, "*.bnt"))
                    {
                        if (
                            long.TryParse(
                                Path.GetFileNameWithoutExtension(file),
                                out long resId
                            )
                        )
                        {
                            backedUpIds.Add(resId);
                        }
                    }
                }

                JsonArray itemsArr = [];
                foreach (AppliedSwapRecord rec in _appliedItems.Values)
                {
                    itemsArr.Add(SerializeAppliedRecord(rec));
                }

                return new JsonObject
                {
                    ["ok"] = true,
                    ["activeCount"] = _appliedItems.Count,
                    ["activeFileCount"] = _activeResourceFiles.Count,
                    ["activeResourceIds"] = activeIds,
                    ["backedUpResourceIds"] = backedUpIds,
                    ["appliedItems"] = itemsArr,
                    ["premium"] = BuildPremiumStatusObject(),
                    ["shotLighting"] = BuildShotLightingStatusObject(),
                    ["otherFilters"] = BuildOtherFiltersStatusObject(),
                };
            }
        }

        public JsonObject BuildShotLightingStatusObject()
        {
            AppSettings settings = _settingsService.Load();
            bool noGlow = string.Equals(
                settings.ShotDynamicLightingMode,
                "NoGlow",
                StringComparison.OrdinalIgnoreCase
            );
            JsonObject mapObj = [];
            foreach ((string kind, Html5TurretLightOverride ov) in settings.ActiveHtml5ShotLighting)
            {
                if (
                    string.IsNullOrWhiteSpace(kind)
                    || !ShotLightingColorHelper.TryParseColorInt(
                        ov.ColorHex,
                        ov.IsDark,
                        out int primary
                    )
                )
                {
                    continue;
                }

                JsonObject entry = new() { ["p"] = primary };
                if (
                    (!string.IsNullOrWhiteSpace(ov.SecondaryColorHex) || ov.IsSecondaryDark)
                    && ShotLightingColorHelper.TryParseColorInt(
                        ov.SecondaryColorHex,
                        ov.IsSecondaryDark,
                        out int sec
                    )
                )
                {
                    entry["s"] = sec;
                }
                mapObj[kind] = entry;
            }

            return new JsonObject
            {
                ["mode"] = settings.ShotDynamicLightingMode ?? "Matched",
                ["noGlow"] = noGlow,
                ["map"] = mapObj,
            };
        }

        public JsonObject UpdateShotLighting(JsonElement body)
        {
            AppSettings settings = _settingsService.Load();
            if (body.TryGetProperty("noGlow", out JsonElement ngEl))
            {
                settings.ShotDynamicLightingMode = ngEl.GetBoolean() ? "NoGlow" : "Matched";
            }
            if (body.TryGetProperty("mode", out JsonElement modeEl) && modeEl.ValueKind == JsonValueKind.String)
            {
                settings.ShotDynamicLightingMode = modeEl.GetString() ?? "Matched";
            }
            if (body.TryGetProperty("map", out JsonElement mapEl) && mapEl.ValueKind == JsonValueKind.Object)
            {
                settings.ActiveHtml5ShotLighting.Clear();
                foreach (JsonProperty prop in mapEl.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }
                    int pVal = prop.Value.TryGetProperty("p", out JsonElement pEl) ? pEl.GetInt32() : 0;
                    bool isDark = pVal < 0;
                    string hex = isDark ? "#000000" : $"#{pVal & 0xFFFFFF:X6}";
                    Html5TurretLightOverride ov = new() { ColorHex = hex, IsDark = isDark };
                    if (prop.Value.TryGetProperty("s", out JsonElement sEl))
                    {
                        int sVal = sEl.GetInt32();
                        ov.IsSecondaryDark = sVal < 0;
                        ov.SecondaryColorHex = sVal < 0 ? "#000000" : $"#{sVal & 0xFFFFFF:X6}";
                    }
                    settings.ActiveHtml5ShotLighting[prop.Name] = ov;
                }
            }
            _settingsService.Save(settings);
            return new JsonObject
            {
                ["ok"] = true,
                ["shotLighting"] = BuildShotLightingStatusObject(),
            };
        }

        public JsonObject BuildOtherFiltersStatusObject()
        {
            AppSettings settings = _settingsService.Load();
            return new JsonObject
            {
                ["hideSkins"] = settings.HideOtherPlayersSkinsHtml5,
                ["hideShots"] = settings.HideOtherPlayersShotEffectsHtml5,
            };
        }

        public JsonObject UpdateOtherFilters(JsonElement body)
        {
            AppSettings settings = _settingsService.Load();
            if (body.TryGetProperty("hideSkins", out JsonElement hs))
            {
                settings.HideOtherPlayersSkinsHtml5 = hs.GetBoolean();
            }
            if (body.TryGetProperty("hideShots", out JsonElement hsh))
            {
                settings.HideOtherPlayersShotEffectsHtml5 = hsh.GetBoolean();
            }
            _settingsService.Save(settings);
            return new JsonObject
            {
                ["ok"] = true,
                ["otherFilters"] = BuildOtherFiltersStatusObject(),
            };
        }

        public JsonObject GetCatalogJson(bool forceRefresh = false)
        {
            if (forceRefresh)
            {
                _equipmentTargetService.Reload();
            }

            JsonObject premObj = BuildPremiumStatusObject();
            bool isPremiumUnlocked = _premiumService.IsPremiumUnlocked;

            HashSet<string> appliedKeys;
            bool lcNormal;
            bool lcWinter;
            bool dustApplied;
            bool parachuteApplied;
            lock (_stateLock)
            {
                appliedKeys = new HashSet<string>(_appliedItems.Keys, StringComparer.Ordinal);
                lcNormal = appliedKeys.Contains("LCProps:Normal");
                lcWinter = appliedKeys.Contains("LCProps:Winter");
                dustApplied = appliedKeys.Any(k => k.StartsWith("Dust:", StringComparison.Ordinal));
                parachuteApplied = appliedKeys.Contains("Parachute:Custom");
            }

            JsonArray BuildSkinArray(string fileName, bool includeTierMeta, bool forceAnimated = false)
            {
                JsonArray arr = [];
                List<SkinModel> skins = LoadJsonList<SkinModel>(fileName);
                SkinSyncService.ApplyDemonicPremiumFlags(skins);

                foreach (SkinModel skin in skins)
                {
                    bool isPrem = forceAnimated || skin.IsPremium;
                    bool xmasUnlocked = _premiumService.UnlockedChristmasSkinIds.Contains(
                        skin.Name,
                        StringComparer.OrdinalIgnoreCase
                    );
                    bool locked = isPrem && !isPremiumUnlocked && !xmasUnlocked;
                    string itemKey = ComputeItemKey(skin.Category, skin.SourceFolder, skin.Name);

                    JsonObject obj = new()
                    {
                        ["Category"] = skin.Category,
                        ["ItemName"] = skin.ItemName,
                        ["Name"] = skin.Name,
                        ["SourceFolder"] = skin.SourceFolder,
                        ["PreviewImage"] = skin.PreviewImage,
                        ["DetailsTarget"] = skin.DetailsTarget,
                        ["LightmapTarget"] = skin.LightmapTarget,
                        ["AlphaTarget"] = skin.AlphaTarget,
                        ["ModelTarget"] = skin.ModelTarget,
                        ["TracksTarget"] = skin.TracksTarget,
                        ["ImagesXmlTarget"] = skin.ImagesXmlTarget,
                        ["SecondaryDetailsTarget"] = skin.SecondaryDetailsTarget,
                        ["SecondaryModelTarget"] = skin.SecondaryModelTarget,
                        ["PreviewResourceId"] = skin.PreviewResourceId,
                        ["PreviewTargetUrl"] = skin.PreviewTargetUrl,
                        ["SubCategory"] = skin.SubCategory,
                        ["IsPremium"] = isPrem,
                        ["isPremium"] = isPrem,
                        ["locked"] = locked,
                        ["itemKey"] = itemKey,
                        ["applied"] = appliedKeys.Contains(itemKey),
                        ["isAnimatedPaint"] = forceAnimated,
                    };

                    if (!string.IsNullOrWhiteSpace(skin.PreviewImage))
                    {
                        obj["previewPath"] = skin.PreviewImage;
                    }

                    if (includeTierMeta)
                    {
                        string m1Key = ComputeTierItemKey(skin.Category, skin.SourceFolder, skin.Name, "M1");
                        string m2Key = ComputeTierItemKey(skin.Category, skin.SourceFolder, skin.Name, "M2");
                        string m3Key = ComputeTierItemKey(skin.Category, skin.SourceFolder, skin.Name, "M3");
                        obj["appliedTiers"] = new JsonObject
                        {
                            ["M1"] = appliedKeys.Contains(m1Key),
                            ["M2"] = appliedKeys.Contains(m2Key),
                            ["M3"] = appliedKeys.Contains(m3Key),
                        };
                        obj["itemKeysByTier"] = new JsonObject
                        {
                            ["M1"] = m1Key,
                            ["M2"] = m2Key,
                            ["M3"] = m3Key,
                        };
                        obj["tierInfo"] = BuildTierInfoObject(skin);
                        obj["isXtTarget"] = skin.IsXtTargetSkin;
                        obj["hasCustomModel"] = skin.HasCustomModel;
                    }

                    arr.Add(obj);
                }

                return arr;
            }

            JsonArray shotEffectsArr = [];
            foreach (ShotEffectModel se in LoadJsonList<ShotEffectModel>(Constants.ShotEffectsJson))
            {
                bool locked = se.IsPremium && !isPremiumUnlocked;
                string itemKey = ComputeItemKey("ShotEffects", se.SourceFolder, se.Name);
                JsonArray targetsArr = [.. se.Targets];

                JsonObject obj = new()
                {
                    ["Turret"] = se.Turret,
                    ["Name"] = se.Name,
                    ["SourceFolder"] = se.SourceFolder,
                    ["PreviewImage"] = se.PreviewImage,
                    ["Category"] = "ShotEffects",
                    ["ItemName"] = se.Turret,
                    ["Targets"] = targetsArr,
                    ["IsPremium"] = se.IsPremium,
                    ["isPremium"] = se.IsPremium,
                    ["locked"] = locked,
                    ["itemKey"] = itemKey,
                    ["applied"] = appliedKeys.Contains(itemKey),
                };
                if (!string.IsNullOrWhiteSpace(se.PreviewImage))
                {
                    obj["previewPath"] = se.PreviewImage;
                }

                Html5TurretLightOverride? lightOv = ShotLightingColorHelper.ResolveOverride(se);
                if (
                    lightOv != null
                    && ShotLightingColorHelper.TryMapTurretToHtml5Kind(se.Turret, out string kind)
                    && ShotLightingColorHelper.TryParseColorInt(
                        lightOv.ColorHex,
                        lightOv.IsDark,
                        out int pInt
                    )
                )
                {
                    JsonObject slObj = new() { ["kind"] = kind, ["p"] = pInt };
                    if (
                        (!string.IsNullOrWhiteSpace(lightOv.SecondaryColorHex) || lightOv.IsSecondaryDark)
                        && ShotLightingColorHelper.TryParseColorInt(
                            lightOv.SecondaryColorHex,
                            lightOv.IsSecondaryDark,
                            out int sInt
                        )
                    )
                    {
                        slObj["s"] = sInt;
                    }
                    obj["shotLight"] = slObj;
                }

                shotEffectsArr.Add(obj);
            }

            JsonArray propsArr = [];
            foreach (PropModel prop in LoadJsonList<PropModel>("props.json"))
            {
                if (
                    !Html5ResourceMapper.TryDecodeBase64Target(
                        prop.LibraryBase64Url,
                        out Html5ResourceTarget? target
                    )
                    || target == null
                )
                {
                    continue;
                }
                string itemKey = $"Props:{target.ResourceId}:{prop.TextureFilename.ToLowerInvariant()}";
                propsArr.Add(
                    new JsonObject
                    {
                        ["Id"] = prop.Id,
                        ["Name"] = prop.Name,
                        ["Category"] = prop.Category,
                        ["LibraryBase64Url"] = prop.LibraryBase64Url,
                        ["TextureFilename"] = prop.TextureFilename,
                        ["MeshFilename"] = prop.MeshFilename,
                        ["resourceId"] = target.ResourceId,
                        ["entryFileName"] = target.EntryFileName,
                        ["itemKey"] = itemKey,
                        ["applied"] = appliedKeys.Contains(itemKey),
                        ["isPremium"] = true,
                        ["locked"] = !isPremiumUnlocked,
                    }
                );
            }

            JsonArray ingamePaintsArr = [];
            foreach (InGamePaintModel ig in LoadJsonList<InGamePaintModel>(Constants.InGamePaintsJson))
            {
                if (
                    !Html5ResourceMapper.TryDecodeBase64Target(
                        ig.TargetUrl,
                        out Html5ResourceTarget? decoded
                    )
                    || decoded == null
                )
                {
                    continue;
                }
                JsonObject obj = new()
                {
                    ["Name"] = ig.Name,
                    ["TargetUrl"] = ig.TargetUrl,
                    ["PreviewImage"] = ig.PreviewImage,
                    ["PreviewResourceId"] = ig.PreviewResourceId,
                    ["PreviewTargetUrl"] = ig.PreviewTargetUrl,
                    ["resourceId"] = decoded.ResourceId,
                    ["entryFileName"] = decoded.EntryFileName,
                };
                if (!string.IsNullOrWhiteSpace(ig.PreviewImage))
                {
                    obj["previewPath"] = ig.PreviewImage;
                }
                ingamePaintsArr.Add(obj);
            }

            return new JsonObject
            {
                ["ok"] = true,
                ["hulls"] = BuildSkinArray(Constants.HullsSkinsJson, includeTierMeta: true),
                ["turrets"] = BuildSkinArray(Constants.TurretsSkinsJson, includeTierMeta: true),
                ["paints"] = BuildSkinArray(Constants.PaintsSkinsJson, includeTierMeta: false),
                ["animatedPaints"] = BuildSkinArray(
                    Constants.AnimatedPaintsSkinsJson,
                    includeTierMeta: false,
                    forceAnimated: true
                ),
                ["ingamePaints"] = ingamePaintsArr,
                ["supplies"] = BuildSkinArray(Constants.SuppliesSkinsJson, includeTierMeta: false),
                ["spawners"] = BuildSkinArray(Constants.SpawnersSkinsJson, includeTierMeta: false),
                ["shotEffects"] = shotEffectsArr,
                ["props"] = propsArr,
                ["lcPackApplied"] = lcNormal,
                ["lcWinterApplied"] = lcWinter,
                ["dustApplied"] = dustApplied,
                ["parachuteApplied"] = parachuteApplied,
                ["premium"] = premObj,
                ["status"] = GetStatusJson(),
            };
        }

        private JsonObject BuildTierInfoObject(SkinModel skin)
        {
            JsonObject result = [];
            foreach (string tier in new[] { "M1", "M2", "M3" })
            {
                SkinTierResolution res = _equipmentTargetService.ResolveSkinForTier(skin, tier);
                string modeStr = res.Mode switch
                {
                    SkinTierResolutionMode.NativeM3 => "native",
                    SkinTierResolutionMode.NativeTier => "native",
                    SkinTierResolutionMode.CustomModelFallback => "customFallback",
                    SkinTierResolutionMode.BaseM3ModelFallback => "baseM3Fallback",
                    _ => "unavailable",
                };
                result[tier] = new JsonObject
                {
                    ["available"] = res.IsAvailable,
                    ["mode"] = modeStr,
                    ["resourceId"] = res.TargetResourceId,
                    ["reason"] = res.UnavailableReason ?? string.Empty,
                };
            }
            return result;
        }

        public (byte[] Bytes, string ContentType)? GetRepoAssetBytes(string relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath))
            {
                return null;
            }

            string normalized = relPath.Replace('\\', '/').TrimStart('/');
            if (
                normalized.Contains("..", StringComparison.Ordinal)
                || normalized.EndsWith(".enc", StringComparison.OrdinalIgnoreCase)
            )
            {
                return null;
            }

            if (
                !normalized.StartsWith("Textures/", StringComparison.OrdinalIgnoreCase)
                && !normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
            )
            {
                return null;
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string primary = FileHelper.GetSafePath(baseDir, normalized);
            string devRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", ".."));
            string devPath = FileHelper.GetSafePath(devRoot, normalized);

            byte[]? bytes = null;
            if (File.Exists(primary))
            {
                bytes = File.ReadAllBytes(primary);
            }
            else if (File.Exists(devPath))
            {
                bytes = File.ReadAllBytes(devPath);
            }
            else
            {
                try
                {
                    string url = $"{Constants.GitHubRawUrl}/{normalized}";
                    using HttpResponseMessage resp = RepoAssetHttpClient
                        .GetAsync(url)
                        .GetAwaiter()
                        .GetResult();
                    if (resp.IsSuccessStatusCode)
                    {
                        bytes = resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                        if (bytes.Length > 0)
                        {
                            string? dir = Path.GetDirectoryName(primary);
                            if (!string.IsNullOrEmpty(dir))
                            {
                                _ = Directory.CreateDirectory(dir);
                            }
                            File.WriteAllBytes(primary, bytes);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Remote repo-asset download failed for {Path}", normalized);
                }
            }

            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }

            string mime = GetMimeForFile(normalized);
            return (bytes, mime);
        }

        public async Task<JsonObject> ApplyItemAsync(JsonElement req, CancellationToken ct = default)
        {
            string category = GetStr(req, "Category");
            string name = GetStr(req, "Name");
            string itemName = GetStr(req, "ItemName");
            string sourceFolder = GetStr(req, "SourceFolder");
            HashSet<long> triedBackupIds = ParseIdSet(req, "triedBackupIds");

            if (category.Equals("ShotEffects", StringComparison.OrdinalIgnoreCase))
            {
                return await ApplyShotEffectItemAsync(req, triedBackupIds, ct);
            }

            bool isAnimatedPaint =
                req.TryGetProperty("isAnimatedPaint", out JsonElement apEl) && apEl.GetBoolean();
            bool isPaint = category.Equals("Paints", StringComparison.OrdinalIgnoreCase);

            SkinModel skin = new()
            {
                Category = category,
                Name = name,
                ItemName = itemName,
                SourceFolder = sourceFolder,
                PreviewImage = GetStr(req, "PreviewImage"),
                DetailsTarget = GetStr(req, "DetailsTarget"),
                LightmapTarget = GetStr(req, "LightmapTarget"),
                AlphaTarget = GetStr(req, "AlphaTarget"),
                ModelTarget = GetStr(req, "ModelTarget"),
                TracksTarget = GetStr(req, "TracksTarget"),
                ImagesXmlTarget = GetStr(req, "ImagesXmlTarget"),
                SecondaryDetailsTarget = GetStr(req, "SecondaryDetailsTarget"),
                SecondaryModelTarget = GetStr(req, "SecondaryModelTarget"),
                PreviewTargetUrl = GetStr(req, "PreviewTargetUrl"),
                IsPremium =
                    (req.TryGetProperty("IsPremium", out JsonElement p1) && p1.GetBoolean())
                    || (req.TryGetProperty("isPremium", out JsonElement p2) && p2.GetBoolean())
                    || isAnimatedPaint,
            };
            if (req.TryGetProperty("PreviewResourceId", out JsonElement pidEl) && pidEl.ValueKind == JsonValueKind.Number)
            {
                skin.PreviewResourceId = pidEl.GetInt64();
            }

            SkinSyncService.ApplyDemonicPremiumFlags([skin]);

            bool xmasUnlocked = _premiumService.UnlockedChristmasSkinIds.Contains(
                skin.Name,
                StringComparer.OrdinalIgnoreCase
            );
            if ((skin.IsPremium || isAnimatedPaint) && !_premiumService.IsPremiumUnlocked && !xmasUnlocked)
            {
                return ErrorJson("An active Premium license is required for this item.");
            }

            string targetTier = GetStr(req, "targetTier");
            if (string.IsNullOrWhiteSpace(targetTier))
            {
                targetTier = "M3";
            }

            string? inGamePaintName = null;
            if (isPaint)
            {
                string targetUrl = GetStr(req, "targetUrl");
                if (string.IsNullOrWhiteSpace(targetUrl))
                {
                    return ErrorJson("Missing targetUrl for in-game paint.");
                }
                skin.DetailsTarget = targetUrl;
                inGamePaintName = GetStr(req, "targetPaintName");
                if (
                    req.TryGetProperty("targetPreviewResourceId", out JsonElement tpId)
                    && tpId.ValueKind == JsonValueKind.Number
                )
                {
                    skin.PreviewResourceId = tpId.GetInt64();
                }
                if (req.TryGetProperty("targetPreviewUrl", out JsonElement tpUrl) && tpUrl.ValueKind == JsonValueKind.String)
                {
                    skin.PreviewTargetUrl = tpUrl.GetString() ?? string.Empty;
                }
                skin.SwapPaintGaragePreview = _settingsService.Load().SwapPaintGaragePreview;
            }
            else if (
                category.Equals("Hulls", StringComparison.OrdinalIgnoreCase)
                || category.Equals("Turrets", StringComparison.OrdinalIgnoreCase)
            )
            {
                SkinTierResolution res = _equipmentTargetService.ResolveSkinForTier(skin, targetTier);
                if (!res.IsAvailable || res.ResolvedSkin == null)
                {
                    return ErrorJson(res.UnavailableReason ?? $"Skin unavailable for {targetTier}.");
                }
                skin = res.ResolvedSkin;
            }

            string texturesDir = SwapService.ResolveTexturesDirectory(skin.EffectiveSourceFolder);
            List<(string Source, string TargetB64)> copyOps = [];
            if (isPaint)
            {
                string paintFile = $"{skin.Name}.png";
                if (!string.IsNullOrEmpty(skin.PreviewImage))
                {
                    string prevExt = Path.GetExtension(skin.PreviewImage);
                    if (
                        !string.IsNullOrEmpty(prevExt)
                        && !prevExt.Contains("preview", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        paintFile = $"{skin.Name}{prevExt}";
                    }
                }
                if (
                    !File.Exists(FileHelper.GetSafePath(texturesDir, paintFile))
                    && File.Exists(FileHelper.GetSafePath(texturesDir, $"{skin.Name}.jpg"))
                )
                {
                    paintFile = $"{skin.Name}.jpg";
                }
                copyOps.Add((FileHelper.GetSafePath(texturesDir, paintFile), skin.DetailsTarget));
            }
            else
            {
                string detailsFile =
                    category.Equals("Spawners", StringComparison.OrdinalIgnoreCase)
                    && skin.Name.Contains("Parachute", StringComparison.OrdinalIgnoreCase)
                        ? "para.jpg"
                        : "details.jpg";
                if (!string.IsNullOrEmpty(skin.DetailsTarget))
                {
                    copyOps.Add((FileHelper.GetSafePath(texturesDir, detailsFile), skin.DetailsTarget));
                }
                if (!string.IsNullOrEmpty(skin.LightmapTarget))
                {
                    copyOps.Add((FileHelper.GetSafePath(texturesDir, "lightmap.jpg"), skin.LightmapTarget));
                }
                if (!string.IsNullOrEmpty(skin.AlphaTarget))
                {
                    copyOps.Add((FileHelper.GetSafePath(texturesDir, "alpha.jpg"), skin.AlphaTarget));
                }
                if (!string.IsNullOrEmpty(skin.ModelTarget))
                {
                    string modelPath = FileHelper.GetSafePath(texturesDir, "object.3ds");
                    if (
                        !File.Exists(modelPath)
                        && !File.Exists(modelPath + ".enc")
                        && !string.IsNullOrEmpty(skin.FallbackModelPath)
                    )
                    {
                        modelPath = SwapService.ResolveFallbackAssetPath(skin.FallbackModelPath);
                    }
                    copyOps.Add((modelPath, skin.ModelTarget));
                }
                if (!string.IsNullOrEmpty(skin.TracksTarget))
                {
                    copyOps.Add((FileHelper.GetSafePath(texturesDir, "tracks.jpg"), skin.TracksTarget));
                }
                if (!string.IsNullOrEmpty(skin.ImagesXmlTarget))
                {
                    copyOps.Add((FileHelper.GetSafePath(texturesDir, "images.xml"), skin.ImagesXmlTarget));
                }
                if (!string.IsNullOrEmpty(skin.SecondaryDetailsTarget))
                {
                    copyOps.Add((FileHelper.GetSafePath(texturesDir, "details.jpg"), skin.SecondaryDetailsTarget));
                }
                if (!string.IsNullOrEmpty(skin.SecondaryModelTarget))
                {
                    copyOps.Add((FileHelper.GetSafePath(texturesDir, "object.3ds"), skin.SecondaryModelTarget));
                }
            }

            List<(string Source, Html5ResourceTarget Target, bool IsEncrypted)> resolvedOps = [];
            List<string> missingRequired = [];
            bool hasEncrypted = false;

            foreach ((string src, string targetB64) in copyOps)
            {
                if (
                    !Html5ResourceMapper.TryDecodeBase64Target(
                        targetB64,
                        out Html5ResourceTarget? decoded
                    )
                    || decoded == null
                )
                {
                    continue;
                }

                string fn = Path.GetFileName(src);
                bool isOptional =
                    fn.Equals("alpha.jpg", StringComparison.OrdinalIgnoreCase)
                    || fn.Equals("images.xml", StringComparison.OrdinalIgnoreCase);

                (string? resolvedPath, bool isEncrypted) = SwapService.ResolveAssetSource(src);
                if (resolvedPath != null)
                {
                    resolvedOps.Add((resolvedPath, decoded, isEncrypted));
                    if (isEncrypted)
                    {
                        hasEncrypted = true;
                    }
                }
                else if (!isOptional)
                {
                    missingRequired.Add(fn);
                }
            }

            if (missingRequired.Count > 0)
            {
                return ErrorJson(
                    $"Missing required texture file(s) for '{skin.Name}': {string.Join(", ", missingRequired.Distinct(StringComparer.OrdinalIgnoreCase))}"
                );
            }
            if (resolvedOps.Count == 0)
            {
                return ErrorJson($"Texture files for '{skin.Name}' were not found locally.");
            }

            List<long> targetIds = [.. resolvedOps.Select(op => op.Target.ResourceId).Distinct()];
            long? previewResId = SwapService.ResolvePaintPreviewResourceId(skin);

            List<long> missingOrigIds = [];
            foreach (long id in targetIds)
            {
                if (!File.Exists(Path.Combine(_originalsDir, $"{id}.bnt")) && !triedBackupIds.Contains(id))
                {
                    missingOrigIds.Add(id);
                }
            }
            if (
                previewResId is > 0
                && !File.Exists(Path.Combine(_originalsDir, $"{previewResId.Value}.bnt"))
                && !triedBackupIds.Contains(previewResId.Value)
            )
            {
                missingOrigIds.Add(previewResId.Value);
            }

            if (missingOrigIds.Count > 0)
            {
                return NeedsOriginalJson(missingOrigIds);
            }

            string? partialGoldWarning = null;
            bool isGoldBox = skin.ItemName.Equals("Gold Box", StringComparison.OrdinalIgnoreCase);
            if (!isPaint)
            {
                List<long> missingIds = [.. targetIds.Where(id => !File.Exists(Path.Combine(_originalsDir, $"{id}.bnt")))];
                if (missingIds.Count > 0)
                {
                    if (isGoldBox && missingIds.Count < targetIds.Count)
                    {
                        HashSet<long> missingSet = [.. missingIds];
                        resolvedOps = [.. resolvedOps.Where(op => !missingSet.Contains(op.Target.ResourceId))];
                        targetIds = [.. resolvedOps.Select(op => op.Target.ResourceId).Distinct()];
                        string cachedList = string.Join(
                            ", ",
                            targetIds.Order().Select(SwapService.FormatGoldBoxResourceLabel)
                        );
                        string missingList = string.Join(
                            ", ",
                            missingIds.Order().Select(SwapService.FormatGoldBoxResourceLabel)
                        );
                        partialGoldWarning =
                            $"Applied {cachedList}; skipped uncached {missingList}. Let that gold box drop once in-game to cache it, then re-apply.";
                        Log.Warning(
                            "Partial cache for live Gold Box swap '{SkinName}': {Warning}",
                            skin.Name,
                            partialGoldWarning
                        );
                    }
                    else
                    {
                        long firstMissing = missingIds[0];
                        return ErrorJson(
                            $"Resource #{firstMissing} is not cached in ProTanki yet. Equip/view it once in the Garage or join a battle, then retry."
                        );
                    }
                }
            }

            byte[]? decKey = null;
            if (hasEncrypted)
            {
                if (!IntegrityChecker.ValidateAssemblyIntegrity())
                {
                    return ErrorJson("Application integrity verification failed.");
                }
                decKey = await _premiumService.GetAssetDecryptionKeyAsync();
                if (decKey == null || decKey.Length != 32)
                {
                    return ErrorJson("An active Premium license is required to decrypt this item.");
                }
            }

            List<(long ResourceId, string EntryFileName, byte[] Data, bool IsAlpha)> entryPayloads = [];
            bool stampAnimHeader =
                isPaint
                && (
                    isAnimatedPaint
                    || skin.ItemName.Equals("Animated", StringComparison.OrdinalIgnoreCase)
                    || skin.ItemName.Equals("Noizy Paints", StringComparison.OrdinalIgnoreCase)
                    || File.Exists(FileHelper.GetSafePath(texturesDir, $"{skin.Name}.json"))
                );

            foreach ((string src, Html5ResourceTarget target, bool isEncrypted) in resolvedOps)
            {
                ct.ThrowIfCancellationRequested();
                byte[] payload =
                    isEncrypted && decKey != null
                        ? await SwapService.DecryptAssetToBytesAsync(src, decKey, ct)
                        : await File.ReadAllBytesAsync(src, ct);

                if (stampAnimHeader)
                {
                    payload = SwapService.EnsureAnimatedPaintMetadataHeader(
                        payload,
                        skin.Name,
                        texturesDir
                    );
                }

                bool isAlpha = target.EntryFileName.Equals(
                    "details_alpha.jpg",
                    StringComparison.OrdinalIgnoreCase
                );
                entryPayloads.Add((target.ResourceId, target.EntryFileName, payload, isAlpha));
            }

            if (previewResId is > 0)
            {
                byte[]? prevOrig = GetOriginalBntBytes(previewResId.Value);
                if (prevOrig != null)
                {
                    try
                    {
                        List<TaraEntry> prevEntries = _bntArchiveService.Unpack(prevOrig);
                        byte[]? existingAlpha = prevEntries
                            .FirstOrDefault(e =>
                                e.FileName.Equals("alpha.jpg", StringComparison.OrdinalIgnoreCase)
                            )
                            ?.Data;

                        byte[]? previewSrcBytes = await ReadPaintPreviewSourceBytesAsync(
                            skin,
                            texturesDir,
                            decKey,
                            ct
                        );
                        if (previewSrcBytes != null)
                        {
                            PaintPreviewPair pair = PaintPreviewComposer.BuildStaticPreviewPair(
                                previewSrcBytes,
                                existingAlpha
                            );
                            entryPayloads.Add((previewResId.Value, "image.jpg", pair.ImageJpgBytes, false));
                            entryPayloads.Add((previewResId.Value, "alpha.jpg", pair.AlphaJpgBytes, false));
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Non-fatal Garage preview build error for {Name}", skin.Name);
                    }
                }
            }

            string itemKey =
                category.Equals("Hulls", StringComparison.OrdinalIgnoreCase)
                || category.Equals("Turrets", StringComparison.OrdinalIgnoreCase)
                    ? ComputeTierItemKey(category, sourceFolder, name, targetTier)
                    : ComputeItemKey(category, sourceFolder, name);

            List<long> displacedTargets = [.. entryPayloads.Select(e => e.ResourceId).Distinct()];
            JsonObject swapResult = CommitAppliedSwap(
                itemKey,
                name: skin.Name,
                category: category,
                itemName: string.IsNullOrEmpty(inGamePaintName) ? skin.ItemName : inGamePaintName,
                tier: targetTier,
                turret: string.Empty,
                sourceFolder: sourceFolder,
                isPremium: skin.IsPremium || isAnimatedPaint,
                entryPayloads: entryPayloads,
                allowStandaloneSingleImage: isPaint,
                displaceSameResourceCategories: isPaint
                    ? ["Paints", "CustomPaint"]
                    : category is "Hulls" or "Turrets" or "Supplies" or "Spawners"
                        ? [category]
                        : [],
                displacedResourceIds: displacedTargets
            );
            if (!string.IsNullOrEmpty(partialGoldWarning))
            {
                swapResult["warning"] = partialGoldWarning;
            }
            return swapResult;
        }

        private async Task<byte[]?> ReadPaintPreviewSourceBytesAsync(
            SkinModel skin,
            string texturesDir,
            byte[]? decKey,
            CancellationToken ct
        )
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            List<string> candidates = [];
            if (!string.IsNullOrWhiteSpace(skin.PreviewImage))
            {
                string trimmed = skin.PreviewImage.Trim();
                candidates.Add(FileHelper.GetSafePath(baseDir, trimmed));
                if (trimmed.StartsWith("Textures/", StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(
                        FileHelper.GetSafePath(
                            baseDir,
                            Path.Combine("Textures", "Encrypted", trimmed["Textures/".Length..])
                        )
                    );
                }
                candidates.Add(FileHelper.GetSafePath(texturesDir, Path.GetFileName(trimmed)));
            }
            candidates.Add(FileHelper.GetSafePath(texturesDir, $"{skin.Name}_preview.png"));
            candidates.Add(FileHelper.GetSafePath(texturesDir, $"{skin.Name}_preview.jpg"));
            candidates.Add(FileHelper.GetSafePath(texturesDir, $"{skin.Name}.png"));
            candidates.Add(FileHelper.GetSafePath(texturesDir, $"{skin.Name}.jpg"));

            foreach (string cand in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                (string? found, bool enc) = SwapService.ResolveAssetSource(cand);
                if (found == null)
                {
                    continue;
                }
                if (enc)
                {
                    byte[]? key = decKey ?? await _premiumService.GetAssetDecryptionKeyAsync();
                    return key == null || key.Length != 32 ? null : await SwapService.DecryptAssetToBytesAsync(found, key, ct);
                }
                return await File.ReadAllBytesAsync(found, ct);
            }
            return null;
        }

        private async Task<JsonObject> ApplyShotEffectItemAsync(
            JsonElement req,
            HashSet<long> triedBackupIds,
            CancellationToken ct
        )
        {
            string turret = GetStr(req, "Turret");
            string name = GetStr(req, "Name");
            string sourceFolder = GetStr(req, "SourceFolder");
            bool isPremium =
                (req.TryGetProperty("IsPremium", out JsonElement p1) && p1.GetBoolean())
                || (req.TryGetProperty("isPremium", out JsonElement p2) && p2.GetBoolean());

            if (isPremium && !_premiumService.IsPremiumUnlocked)
            {
                return ErrorJson("An active Premium license is required for this shot effect.");
            }

            List<string> rawTargets = [];
            if (req.TryGetProperty("Targets", out JsonElement tArr) && tArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement el in tArr.EnumerateArray())
                {
                    string? s = el.GetString();
                    if (!string.IsNullOrWhiteSpace(s))
                    {
                        rawTargets.Add(s);
                    }
                }
            }

            List<Html5ResourceTarget> decodedTargets = [];
            foreach (string t in rawTargets)
            {
                if (Html5ResourceMapper.TryDecodeBase64Target(t, out Html5ResourceTarget? d) && d != null)
                {
                    decodedTargets.Add(d);
                }
            }

            if (decodedTargets.Count == 0)
            {
                return ErrorJson("No valid targets found for shot effect.");
            }

            List<long> missingOrig = [];
            foreach (long id in decodedTargets.Select(t => t.ResourceId).Distinct())
            {
                if (!File.Exists(Path.Combine(_originalsDir, $"{id}.bnt")) && !triedBackupIds.Contains(id))
                {
                    missingOrig.Add(id);
                }
            }
            if (missingOrig.Count > 0)
            {
                return NeedsOriginalJson(missingOrig);
            }

            string texturesDir = SwapService.ResolveTexturesDirectory(sourceFolder);
            List<(string Source, Html5ResourceTarget Target, bool IsEncrypted)> resolvedOps = [];
            bool hasEncrypted = false;

            foreach (Html5ResourceTarget target in decodedTargets)
            {
                if (!File.Exists(Path.Combine(_originalsDir, $"{target.ResourceId}.bnt")))
                {
                    continue;
                }

                string src = FileHelper.GetSafePath(texturesDir, target.Base64Target);
                (string? resolvedPath, bool isEnc) = SwapService.ResolveAssetSource(src);
                if (resolvedPath == null)
                {
                    string unpadded = target.Base64Target.TrimEnd('=');
                    if (!unpadded.Equals(target.Base64Target, StringComparison.Ordinal))
                    {
                        (resolvedPath, isEnc) = SwapService.ResolveAssetSource(
                            FileHelper.GetSafePath(texturesDir, unpadded)
                        );
                    }
                }
                if (resolvedPath != null)
                {
                    resolvedOps.Add((resolvedPath, target, isEnc));
                    if (isEnc)
                    {
                        hasEncrypted = true;
                    }
                }
            }

            if (resolvedOps.Count == 0)
            {
                return ErrorJson(
                    $"Shot effect resources for '{name}' are not cached yet. Join a battle with {turret} once, then retry."
                );
            }

            byte[]? decKey = null;
            if (hasEncrypted)
            {
                if (!IntegrityChecker.ValidateAssemblyIntegrity())
                {
                    return ErrorJson("Application integrity verification failed.");
                }
                decKey = await _premiumService.GetAssetDecryptionKeyAsync();
                if (decKey == null || decKey.Length != 32)
                {
                    return ErrorJson("An active Premium license is required to decrypt this shot effect.");
                }
            }

            List<(long ResourceId, string EntryFileName, byte[] Data, bool IsAlpha)> entryPayloads = [];
            foreach ((string src, Html5ResourceTarget target, bool isEnc) in resolvedOps)
            {
                ct.ThrowIfCancellationRequested();
                byte[] payload =
                    isEnc && decKey != null
                        ? await SwapService.DecryptAssetToBytesAsync(src, decKey, ct)
                        : await File.ReadAllBytesAsync(src, ct);
                entryPayloads.Add((target.ResourceId, target.EntryFileName, payload, false));
            }

            ShotEffectModel shotModel = new()
            {
                Turret = turret,
                Name = name,
                SourceFolder = sourceFolder,
                IsPremium = isPremium,
                Targets = rawTargets,
            };

            JsonObject? shotLightUpdate = null;
            if (ShotLightingColorHelper.TryMapTurretToHtml5Kind(turret, out string html5Kind))
            {
                Html5TurretLightOverride? lightOv = ShotLightingColorHelper.ResolveOverride(shotModel);
                if (lightOv != null)
                {
                    lightOv.ResourceIds = [.. resolvedOps.Select(op => op.Target.ResourceId).Distinct()];
                    AppSettings settings = _settingsService.Load();
                    settings.ActiveHtml5ShotLighting[html5Kind] = lightOv;
                    _settingsService.Save(settings);

                    if (
                        ShotLightingColorHelper.TryParseColorInt(
                            lightOv.ColorHex,
                            lightOv.IsDark,
                            out int pInt
                        )
                    )
                    {
                        shotLightUpdate = new JsonObject { ["kind"] = html5Kind, ["p"] = pInt };
                        if (
                            (!string.IsNullOrWhiteSpace(lightOv.SecondaryColorHex) || lightOv.IsSecondaryDark)
                            && ShotLightingColorHelper.TryParseColorInt(
                                lightOv.SecondaryColorHex,
                                lightOv.IsSecondaryDark,
                                out int sInt
                            )
                        )
                        {
                            shotLightUpdate["s"] = sInt;
                        }
                    }
                }
            }

            string itemKey = ComputeItemKey("ShotEffects", sourceFolder, name);
            JsonObject result = CommitAppliedSwap(
                itemKey,
                name: name,
                category: "ShotEffects",
                itemName: turret,
                tier: string.Empty,
                turret: turret,
                sourceFolder: sourceFolder,
                isPremium: isPremium,
                entryPayloads: entryPayloads,
                allowStandaloneSingleImage: false,
                displaceSameResourceCategories: ["ShotEffects"],
                displacedResourceIds: [.. entryPayloads.Select(e => e.ResourceId).Distinct()]
            );

            if (shotLightUpdate != null)
            {
                result["shotLightUpdate"] = shotLightUpdate;
            }
            result["shotLighting"] = BuildShotLightingStatusObject();
            return result;
        }

        public async Task<JsonObject> ApplyCustomTargetsAsync(
            JsonElement req,
            CancellationToken ct = default
        )
        {
            string category = GetStr(req, "category");
            string name = GetStr(req, "name");
            string turret = GetStr(req, "turret");
            string itemKey = GetStr(req, "itemKey");
            if (string.IsNullOrWhiteSpace(itemKey))
            {
                itemKey = $"{category}:{name}";
            }

            bool isFree =
                category.Equals("CustomPaint", StringComparison.OrdinalIgnoreCase)
                || (
                    category.Equals("ShotEffects", StringComparison.OrdinalIgnoreCase)
                    && turret.Equals("Railgun", StringComparison.OrdinalIgnoreCase)
                );

            if (!isFree && !_premiumService.IsPremiumUnlocked)
            {
                return ErrorJson("An active Premium license is required for this editor.");
            }

            if (!req.TryGetProperty("targets", out JsonElement tArr) || tArr.ValueKind != JsonValueKind.Array)
            {
                return ErrorJson("Missing targets array.");
            }

            HashSet<long> triedBackupIds = ParseIdSet(req, "triedBackupIds");
            List<(Html5ResourceTarget Target, string Format, byte[] ImageBytes, string AlphaPath)> parsed = [];

            foreach (JsonElement tEl in tArr.EnumerateArray())
            {
                string targetUrl = GetStr(tEl, "targetUrl");
                if (
                    !Html5ResourceMapper.TryDecodeBase64Target(
                        targetUrl,
                        out Html5ResourceTarget? decoded
                    )
                    || decoded == null
                )
                {
                    continue;
                }

                string format = GetStr(tEl, "format");
                string dataB64 = GetStr(tEl, "dataBase64");
                string alphaRepoPath = GetStr(tEl, "alphaRepoPath");
                if (string.IsNullOrWhiteSpace(dataB64))
                {
                    continue;
                }

                byte[] imgBytes = Convert.FromBase64String(dataB64);
                parsed.Add((decoded, format, imgBytes, alphaRepoPath));
            }

            if (parsed.Count == 0)
            {
                return ErrorJson("No valid custom target payloads.");
            }

            List<long> missingOrig = [];
            foreach (long id in parsed.Select(x => x.Target.ResourceId).Distinct())
            {
                if (!File.Exists(Path.Combine(_originalsDir, $"{id}.bnt")) && !triedBackupIds.Contains(id))
                {
                    missingOrig.Add(id);
                }
            }
            if (missingOrig.Count > 0)
            {
                return NeedsOriginalJson(missingOrig);
            }

            List<(long ResourceId, string EntryFileName, byte[] Data, bool IsAlpha)> entryPayloads = [];
            foreach ((Html5ResourceTarget target, string format, byte[] imgBytes, string alphaRepoPath) in parsed)
            {
                ct.ThrowIfCancellationRequested();
                byte[] finalBytes = imgBytes;
                if (format.Equals("tara", StringComparison.OrdinalIgnoreCase))
                {
                    byte[]? alphaBytes = null;
                    if (!string.IsNullOrWhiteSpace(alphaRepoPath))
                    {
                        alphaBytes = GetRepoAssetBytes(alphaRepoPath)?.Bytes;
                    }
                    if (alphaBytes == null)
                    {
                        byte[]? origBnt = GetOriginalBntBytes(target.ResourceId);
                        if (origBnt != null)
                        {
                            TaraEntry? origEntry = _bntArchiveService
                                .Unpack(origBnt)
                                .FirstOrDefault(e =>
                                    e.FileName.Equals(
                                        target.EntryFileName,
                                        StringComparison.OrdinalIgnoreCase
                                    )
                                );
                            if (origEntry?.Data != null)
                            {
                                List<TaraEntry> inner = _taraService.Unpack(origEntry.Data);
                                alphaBytes = inner
                                    .FirstOrDefault(x =>
                                        x.FileName.Contains(
                                            "alpha",
                                            StringComparison.OrdinalIgnoreCase
                                        )
                                    )
                                    ?.Data;
                            }
                        }
                    }

                    List<TaraEntry> taraEntries =
                    [
                        new TaraEntry { FileName = "image.jpg", Data = imgBytes },
                    ];
                    if (alphaBytes != null)
                    {
                        taraEntries.Add(new TaraEntry { FileName = "alpha.jpg", Data = alphaBytes });
                    }
                    finalBytes = _taraService.Pack(taraEntries);
                }

                entryPayloads.Add((target.ResourceId, target.EntryFileName, finalBytes, false));
            }

            JsonObject? shotLightUpdate = null;
            if (
                req.TryGetProperty("shotLight", out JsonElement slEl)
                && slEl.ValueKind == JsonValueKind.Object
            )
            {
                string kind = GetStr(slEl, "kind");
                int pVal = slEl.TryGetProperty("p", out JsonElement pEl) ? pEl.GetInt32() : 0;
                if (!string.IsNullOrWhiteSpace(kind))
                {
                    bool isDark = pVal < 0;
                    AppSettings settings = _settingsService.Load();
                    settings.ActiveHtml5ShotLighting[kind] = new Html5TurretLightOverride
                    {
                        ColorHex = isDark ? "#000000" : $"#{pVal & 0xFFFFFF:X6}",
                        IsDark = isDark,
                        ResourceIds = [.. entryPayloads.Select(e => e.ResourceId).Distinct()],
                    };
                    _settingsService.Save(settings);
                    shotLightUpdate = new JsonObject { ["kind"] = kind, ["p"] = pVal };
                }
            }

            bool isCustomPaint = category.Equals("CustomPaint", StringComparison.OrdinalIgnoreCase);
            JsonObject result = CommitAppliedSwap(
                itemKey,
                name: name,
                category: category,
                itemName: turret,
                tier: string.Empty,
                turret: turret,
                sourceFolder: string.Empty,
                isPremium: !isFree,
                entryPayloads: entryPayloads,
                allowStandaloneSingleImage: isCustomPaint,
                displaceSameResourceCategories: isCustomPaint
                    ? ["Paints", "CustomPaint"]
                    : [],
                displacedResourceIds: [.. entryPayloads.Select(e => e.ResourceId).Distinct()]
            );

            if (shotLightUpdate != null)
            {
                result["shotLightUpdate"] = shotLightUpdate;
            }
            result["shotLighting"] = BuildShotLightingStatusObject();
            return result;
        }

        public JsonObject GetPropOriginalTexture(JsonElement req)
        {
            if (!_premiumService.IsPremiumUnlocked)
            {
                return ErrorJson("Premium license required for Props Editor.");
            }

            string libB64 = GetStr(req, "LibraryBase64Url");
            string texFilename = GetStr(req, "TextureFilename");
            HashSet<long> triedBackupIds = ParseIdSet(req, "triedBackupIds");

            if (
                !Html5ResourceMapper.TryDecodeBase64Target(
                    libB64,
                    out Html5ResourceTarget? target
                )
                || target == null
            )
            {
                return ErrorJson("Invalid LibraryBase64Url for prop.");
            }

            byte[]? origBnt = GetOriginalBntBytes(target.ResourceId);
            if (origBnt == null)
            {
                return !triedBackupIds.Contains(target.ResourceId)
                    ? NeedsOriginalJson([target.ResourceId])
                    : ErrorJson(
                    $"Prop library #{target.ResourceId} is not cached in ProTanki yet. Play a map containing this prop once, then retry."
                );
            }

            List<TaraEntry> bntEntries = _bntArchiveService.Unpack(origBnt);
            TaraEntry? libEntry = bntEntries.FirstOrDefault(e =>
                e.FileName.Equals(target.EntryFileName, StringComparison.OrdinalIgnoreCase)
            );
            if (libEntry?.Data == null)
            {
                return ErrorJson($"Entry '{target.EntryFileName}' not found in 1BNT #{target.ResourceId}.");
            }

            List<TaraEntry> taraEntries = _taraService.Unpack(libEntry.Data);
            TaraEntry? matched =
                taraEntries.FirstOrDefault(e =>
                    e.FileName.Equals(texFilename, StringComparison.OrdinalIgnoreCase)
                )
                ?? taraEntries.FirstOrDefault(e =>
                    Path.GetFileName(e.FileName)
                        .Equals(Path.GetFileName(texFilename), StringComparison.OrdinalIgnoreCase)
                );

            return matched?.Data == null
                ? ErrorJson($"Texture '{texFilename}' not found in {target.EntryFileName}.")
                : new JsonObject
                {
                    ["ok"] = true,
                    ["fileName"] = matched.FileName,
                    ["mime"] = GetMimeForFile(matched.FileName),
                    ["dataBase64"] = Convert.ToBase64String(matched.Data),
                };
        }

        public JsonObject ApplyCustomPropTexture(JsonElement req)
        {
            if (!_premiumService.IsPremiumUnlocked)
            {
                return ErrorJson("Premium license required for Props Editor.");
            }

            string libB64 = GetStr(req, "LibraryBase64Url");
            string texFilename = GetStr(req, "TextureFilename");
            string propName = GetStr(req, "Name");
            string dataB64 = GetStr(req, "dataBase64");
            HashSet<long> triedBackupIds = ParseIdSet(req, "triedBackupIds");

            if (string.IsNullOrWhiteSpace(dataB64))
            {
                return ErrorJson("Missing composed texture bytes.");
            }
            if (
                !Html5ResourceMapper.TryDecodeBase64Target(
                    libB64,
                    out Html5ResourceTarget? target
                )
                || target == null
            )
            {
                return ErrorJson("Invalid LibraryBase64Url.");
            }

            byte[]? origBnt = GetOriginalBntBytes(target.ResourceId);
            if (origBnt == null)
            {
                return !triedBackupIds.Contains(target.ResourceId)
                    ? NeedsOriginalJson([target.ResourceId])
                    : ErrorJson($"Prop library #{target.ResourceId} is not cached in ProTanki yet.");
            }

            byte[] newTexBytes = Convert.FromBase64String(dataB64);

            lock (_stateLock)
            {
                byte[] workingBnt = GetLiveSwappedBntBytes(target.ResourceId) ?? origBnt;
                List<TaraEntry> bntEntries = _bntArchiveService.Unpack(workingBnt);
                TaraEntry? libEntry = bntEntries.FirstOrDefault(e =>
                    e.FileName.Equals(target.EntryFileName, StringComparison.OrdinalIgnoreCase)
                );
                if (libEntry?.Data == null)
                {
                    return ErrorJson($"Entry '{target.EntryFileName}' not found.");
                }

                List<TaraEntry> taraEntries = _taraService.Unpack(libEntry.Data);
                TaraEntry? matched =
                    taraEntries.FirstOrDefault(e =>
                        e.FileName.Equals(texFilename, StringComparison.OrdinalIgnoreCase)
                    )
                    ?? taraEntries.FirstOrDefault(e =>
                        Path.GetFileName(e.FileName)
                            .Equals(Path.GetFileName(texFilename), StringComparison.OrdinalIgnoreCase)
                    );
                if (matched == null)
                {
                    return ErrorJson($"Texture '{texFilename}' not found in prop archive.");
                }

                matched.Data = newTexBytes;
                libEntry.Data = _taraService.Pack(taraEntries);

                string itemKey = $"Props:{target.ResourceId}:{texFilename.ToLowerInvariant()}";
                string packedBntPath = PersistSingleLibraryBntLocked(
                    itemKey,
                    name: string.IsNullOrEmpty(propName) ? texFilename : propName,
                    category: "Props",
                    target.ResourceId,
                    target.EntryFileName,
                    libEntry.Data
                );

                _activeResourceFiles[target.ResourceId] = packedBntPath;
                SaveStateLocked();

                return new JsonObject
                {
                    ["ok"] = true,
                    ["itemKey"] = itemKey,
                    ["appliedResourceIds"] = new JsonArray(target.ResourceId),
                    ["evictResourceIds"] = new JsonArray(target.ResourceId),
                    ["status"] = GetStatusJson(),
                };
            }
        }

        public JsonObject ApplyLcPropPack(JsonElement req)
        {
            if (!_premiumService.IsPremiumUnlocked)
            {
                return ErrorJson("Premium license required for LC Props Pack.");
            }

            bool winter = req.TryGetProperty("winter", out JsonElement wEl) && wEl.GetBoolean();
            string catFilter = GetStr(req, "category");
            HashSet<long> triedBackupIds = ParseIdSet(req, "triedBackupIds");

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string lcDir = Path.Combine(baseDir, "Textures", "Props", "LC");
            if (!Directory.Exists(lcDir))
            {
                string devLc = Path.GetFullPath(
                    Path.Combine(baseDir, "..", "..", "..", "Textures", "Props", "LC")
                );
                if (Directory.Exists(devLc))
                {
                    lcDir = devLc;
                }
            }
            if (!Directory.Exists(lcDir))
            {
                return ErrorJson("Legacy props folder (Textures/Props/LC) was not found.");
            }

            List<PropModel> allProps = LoadJsonList<PropModel>("props.json");
            Dictionary<long, (Html5ResourceTarget Target, List<PropModel> Props)> groups = [];
            foreach (PropModel p in allProps)
            {
                if (
                    !string.IsNullOrWhiteSpace(catFilter)
                    && !catFilter.Equals("all", StringComparison.OrdinalIgnoreCase)
                    && !p.Category.Equals(catFilter, StringComparison.OrdinalIgnoreCase)
                )
                {
                    continue;
                }
                if (
                    !Html5ResourceMapper.TryDecodeBase64Target(
                        p.LibraryBase64Url,
                        out Html5ResourceTarget? target
                    )
                    || target == null
                )
                {
                    continue;
                }
                if (!groups.TryGetValue(target.ResourceId, out (Html5ResourceTarget Target, List<PropModel> Props) grp))
                {
                    grp = (target, []);
                    groups[target.ResourceId] = grp;
                }
                grp.Props.Add(p);
            }

            List<long> unbacked = [.. groups.Keys
                .Where(id =>
                    !File.Exists(Path.Combine(_originalsDir, $"{id}.bnt"))
                    && !triedBackupIds.Contains(id)
                )];
            if (unbacked.Count > 0)
            {
                return NeedsOriginalJson(unbacked);
            }

            Dictionary<string, string> normalAssetByFile = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> winterAssetByFile = new(StringComparer.OrdinalIgnoreCase);
            foreach (string subDir in Directory.EnumerateDirectories(lcDir))
            {
                bool isW = Path.GetFileName(subDir)
                    .Contains("winter", StringComparison.OrdinalIgnoreCase);
                Dictionary<string, string> dict = isW ? winterAssetByFile : normalAssetByFile;
                foreach (string file in Directory.EnumerateFiles(subDir))
                {
                    string fn = Path.GetFileName(file);
                    _ = dict.TryAdd(fn, file);
                }
            }

            int matchedProps = 0;
            int changedEntries = 0;
            List<long> modifiedResIds = [];
            List<(long ResourceId, string EntryFileName, byte[] Data, bool IsAlpha)> entryPayloads = [];

            foreach ((long resId, (Html5ResourceTarget target, List<PropModel> props)) in groups)
            {
                byte[]? origBnt = GetOriginalBntBytes(resId);
                if (origBnt == null)
                {
                    continue;
                }
                List<TaraEntry> bntEntries = _bntArchiveService.Unpack(origBnt);
                TaraEntry? libEntry = bntEntries.FirstOrDefault(e =>
                    e.FileName.Equals(target.EntryFileName, StringComparison.OrdinalIgnoreCase)
                );
                if (libEntry?.Data == null)
                {
                    continue;
                }

                List<TaraEntry> taraEntries = _taraService.Unpack(libEntry.Data);
                bool libChanged = false;
                foreach (TaraEntry entry in taraEntries)
                {
                    string ext = Path.GetExtension(entry.FileName).ToLowerInvariant();
                    if (ext is not (".jpg" or ".png" or ".3ds"))
                    {
                        continue;
                    }
                    string? srcFile = null;
                    if (winter && winterAssetByFile.TryGetValue(entry.FileName, out string? wf))
                    {
                        srcFile = wf;
                    }
                    else if (normalAssetByFile.TryGetValue(entry.FileName, out string? nf))
                    {
                        srcFile = nf;
                    }
                    if (srcFile != null)
                    {
                        entry.Data = File.ReadAllBytes(srcFile);
                        libChanged = true;
                        changedEntries++;
                    }
                }

                if (libChanged)
                {
                    matchedProps += props.Count;
                    modifiedResIds.Add(resId);
                    entryPayloads.Add((resId, target.EntryFileName, _taraService.Pack(taraEntries), false));
                }
            }

            if (modifiedResIds.Count == 0)
            {
                return ErrorJson("No cached prop libraries matched LC assets. Play a few maps first so their libraries are cached.");
            }

            string itemKey = $"LCProps:{(winter ? "Winter" : "Normal")}";
            JsonObject res = CommitAppliedSwap(
                itemKey,
                name: winter ? "LC Winter Props" : "LC Normal Props",
                category: "LCProps",
                itemName: "Props",
                tier: string.Empty,
                turret: string.Empty,
                sourceFolder: "Textures/Props/LC",
                isPremium: true,
                entryPayloads: entryPayloads,
                allowStandaloneSingleImage: false,
                displaceSameResourceCategories: ["LCProps", "Props"],
                displacedResourceIds: modifiedResIds
            );
            res["matchedProps"] = matchedProps;
            res["changedEntries"] = changedEntries;
            return res;
        }

        public JsonObject RemoveItem(JsonElement req)
        {
            string itemKey = GetStr(req, "itemKey");
            string turret = GetStr(req, "turret");

            lock (_stateLock)
            {
                List<string> keysToRemove = [];
                if (!string.IsNullOrWhiteSpace(itemKey))
                {
                    if (_appliedItems.ContainsKey(itemKey))
                    {
                        keysToRemove.Add(itemKey);
                    }
                }
                else if (!string.IsNullOrWhiteSpace(turret))
                {
                    foreach (AppliedSwapRecord rec in _appliedItems.Values)
                    {
                        if (
                            rec.Category.Equals("ShotEffects", StringComparison.OrdinalIgnoreCase)
                            && rec.Turret.Equals(turret, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            keysToRemove.Add(rec.ItemKey);
                        }
                    }
                }

                HashSet<long> touchedResIds = [];
                List<string> clearedShotKinds = [];

                foreach (string k in keysToRemove)
                {
                    if (_appliedItems.TryGetValue(k, out AppliedSwapRecord? rec))
                    {
                        foreach (long id in rec.ResourceIds)
                        {
                            _ = touchedResIds.Add(id);
                        }
                        if (
                            rec.Category.Equals("ShotEffects", StringComparison.OrdinalIgnoreCase)
                            && ShotLightingColorHelper.TryMapTurretToHtml5Kind(rec.Turret, out string kind)
                        )
                        {
                            clearedShotKinds.Add(kind);
                        }
                        DeleteItemPayloadFolderLocked(k);
                        _ = _appliedItems.Remove(k);
                    }
                }

                if (clearedShotKinds.Count > 0)
                {
                    AppSettings settings = _settingsService.Load();
                    bool slChanged = false;
                    foreach (string kind in clearedShotKinds)
                    {
                        if (settings.ActiveHtml5ShotLighting.Remove(kind))
                        {
                            slChanged = true;
                        }
                    }
                    if (slChanged)
                    {
                        _settingsService.Save(settings);
                    }
                }

                List<long> restoredIds = RebuildTouchedResourcesLocked(touchedResIds);
                SaveStateLocked();

                JsonArray evictArr = [.. touchedResIds.OrderBy(x => x)];
                JsonArray restoredArr = [.. restoredIds];
                JsonArray clrArr = [.. clearedShotKinds.Distinct(StringComparer.OrdinalIgnoreCase)];

                return new JsonObject
                {
                    ["ok"] = true,
                    ["evictResourceIds"] = evictArr,
                    ["restoredResourceIds"] = restoredArr,
                    ["clearShotLightKinds"] = clrArr,
                    ["shotLighting"] = BuildShotLightingStatusObject(),
                    ["status"] = GetStatusJson(),
                };
            }
        }

        public JsonObject ResetAll()
        {
            lock (_stateLock)
            {
                List<long> allIds = [.. _activeResourceFiles.Keys.OrderBy(x => x)];
                List<string> clearedKinds = [];

                AppSettings settings = _settingsService.Load();
                if (settings.ActiveHtml5ShotLighting.Count > 0)
                {
                    clearedKinds.AddRange(settings.ActiveHtml5ShotLighting.Keys);
                    settings.ActiveHtml5ShotLighting.Clear();
                    _settingsService.Save(settings);
                }

                ClearLiveSwapsState();

                JsonArray evictArr = [.. allIds];
                JsonArray clrArr = [.. clearedKinds];

                return new JsonObject
                {
                    ["ok"] = true,
                    ["evictResourceIds"] = evictArr,
                    ["restoredResourceIds"] = evictArr.DeepClone(),
                    ["clearShotLightKinds"] = clrArr,
                    ["shotLighting"] = BuildShotLightingStatusObject(),
                    ["status"] = GetStatusJson(),
                };
            }
        }

        private string PersistSingleLibraryBntLocked(
            string itemKey,
            string name,
            string category,
            long resourceId,
            string entryFileName,
            byte[] libBytes
        )
        {
            string itemDir = GetItemStorageDir(itemKey);
            _ = Directory.CreateDirectory(itemDir);
            string relPath = Path.Combine(
                Path.GetFileName(itemDir),
                $"{resourceId}_{SanitizeName(entryFileName)}.bin"
            );
            string fullEntryPath = Path.Combine(_itemsDir, relPath);
            File.WriteAllBytes(fullEntryPath, libBytes);

            AppliedSwapRecord rec = new()
            {
                ItemKey = itemKey,
                Name = name,
                Category = category,
                IsPremium = true,
                ResourceIds = [resourceId],
                Overrides =
                [
                    new AppliedEntryOverride
                    {
                        ResourceId = resourceId,
                        EntryFileName = entryFileName,
                        RelativeDataPath = relPath,
                    },
                ],
            };
            _appliedItems[itemKey] = rec;

            byte[]? origBnt = GetOriginalBntBytes(resourceId);
            List<TaraEntry> entries = origBnt != null ? _bntArchiveService.Unpack(origBnt) : [];
            SwapService.UpsertTaraEntry(entries, entryFileName, libBytes);
            _ = Directory.CreateDirectory(_liveSwapsDir);
            string bntPath = Path.Combine(_liveSwapsDir, $"{resourceId}.bnt");
            File.WriteAllBytes(bntPath, _bntArchiveService.Pack(entries));
            return bntPath;
        }

        private JsonObject CommitAppliedSwap(
            string itemKey,
            string name,
            string category,
            string itemName,
            string tier,
            string turret,
            string sourceFolder,
            bool isPremium,
            List<(long ResourceId, string EntryFileName, byte[] Data, bool IsAlpha)> entryPayloads,
            bool allowStandaloneSingleImage,
            string[] displaceSameResourceCategories,
            List<long> displacedResourceIds
        )
        {
            lock (_stateLock)
            {
                HashSet<long> touchedIds = [.. displacedResourceIds];

                if (displaceSameResourceCategories.Length > 0)
                {
                    HashSet<long> resSet = [.. displacedResourceIds];
                    List<string> displacedKeys = [.. _appliedItems.Values
                        .Where(existing =>
                            !existing.ItemKey.Equals(itemKey, StringComparison.Ordinal)
                            && displaceSameResourceCategories.Contains(
                                existing.Category,
                                StringComparer.OrdinalIgnoreCase
                            )
                            && existing.ResourceIds.Any(resSet.Contains)
                        )
                        .Select(existing => existing.ItemKey)];

                    foreach (string dk in displacedKeys)
                    {
                        if (_appliedItems.TryGetValue(dk, out AppliedSwapRecord? oldRec))
                        {
                            foreach (long id in oldRec.ResourceIds)
                            {
                                _ = touchedIds.Add(id);
                            }
                            DeleteItemPayloadFolderLocked(dk);
                            _ = _appliedItems.Remove(dk);
                        }
                    }
                }

                DeleteItemPayloadFolderLocked(itemKey);
                string itemDir = GetItemStorageDir(itemKey);
                _ = Directory.CreateDirectory(itemDir);

                AppliedSwapRecord record = new()
                {
                    ItemKey = itemKey,
                    Name = name,
                    Category = category,
                    ItemName = itemName,
                    Tier = tier,
                    Turret = turret,
                    SourceFolder = sourceFolder,
                    IsPremium = isPremium,
                    ResourceIds = [.. entryPayloads.Select(e => e.ResourceId).Distinct()],
                };

                foreach ((long resId, string entryFileName, byte[] data, bool isAlpha) in entryPayloads)
                {
                    string relPath = Path.Combine(
                        Path.GetFileName(itemDir),
                        $"{resId}_{SanitizeName(entryFileName)}.bin"
                    );
                    File.WriteAllBytes(Path.Combine(_itemsDir, relPath), data);
                    record.Overrides.Add(
                        new AppliedEntryOverride
                        {
                            ResourceId = resId,
                            EntryFileName = entryFileName,
                            RelativeDataPath = relPath,
                            IsUpdatedAlpha = isAlpha,
                        }
                    );
                    _ = touchedIds.Add(resId);
                }

                _appliedItems[itemKey] = record;
                _ = RebuildTouchedResourcesLocked(touchedIds, allowStandaloneSingleImage);
                SaveStateLocked();

                JsonArray appliedArr = [.. record.ResourceIds];

                return new JsonObject
                {
                    ["ok"] = true,
                    ["itemKey"] = itemKey,
                    ["appliedResourceIds"] = appliedArr,
                    ["evictResourceIds"] = appliedArr.DeepClone(),
                    ["status"] = GetStatusJson(),
                };
            }
        }

        private List<long> RebuildTouchedResourcesLocked(
            HashSet<long> touchedIds,
            bool allowStandaloneSingleImage = false
        )
        {
            List<long> restoredIds = [];
            _ = Directory.CreateDirectory(_liveSwapsDir);

            foreach (long resId in touchedIds)
            {
                List<(AppliedSwapRecord Record, AppliedEntryOverride Override)> resourcePairs =
                [
                    .. _appliedItems.Values
                        .SelectMany(rec => rec.Overrides.Select(ov => (Record: rec, Override: ov)))
                        .Where(pair => pair.Override.ResourceId == resId),
                ];
                List<AppliedEntryOverride> activeOverrides = [.. resourcePairs.Select(pair => pair.Override)];

                string outPath = Path.Combine(_liveSwapsDir, $"{resId}.bnt");
                if (activeOverrides.Count == 0)
                {
                    _ = _activeResourceFiles.Remove(resId);
                    if (File.Exists(outPath))
                    {
                        File.Delete(outPath);
                    }
                    restoredIds.Add(resId);
                    continue;
                }

                byte[]? origBnt = GetOriginalBntBytes(resId);
                List<TaraEntry> entries;
                if (origBnt != null)
                {
                    entries = _bntArchiveService.Unpack(origBnt);
                }
                else if (
                    allowStandaloneSingleImage
                    || activeOverrides.All(o =>
                        o.EntryFileName.Equals("image.jpg", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    entries = [];
                }
                else
                {
                    continue;
                }

                bool updatedAlpha = false;
                foreach (AppliedEntryOverride ov in activeOverrides)
                {
                    string dataPath = Path.Combine(_itemsDir, ov.RelativeDataPath);
                    if (!File.Exists(dataPath))
                    {
                        continue;
                    }
                    byte[] data = File.ReadAllBytes(dataPath);
                    SwapService.UpsertTaraEntry(entries, ov.EntryFileName, data);
                    if (ov.IsUpdatedAlpha)
                    {
                        updatedAlpha = true;
                    }
                }

                if (updatedAlpha)
                {
                    _bntArchiveService.UpdateModelImagesXml(entries, hasAlpha: true);
                }

                if (
                    resourcePairs.Any(pair =>
                        pair.Record.ItemName.Equals("Gold Box", StringComparison.OrdinalIgnoreCase)
                    )
                    && activeOverrides.Any(ov =>
                        ov.EntryFileName.Equals("object.3ds", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    string? goldTexName = activeOverrides
                        .Select(ov => ov.EntryFileName)
                        .FirstOrDefault(fn =>
                            fn.Equals("goat.jpg", StringComparison.OrdinalIgnoreCase)
                            || fn.Equals("box.jpg", StringComparison.OrdinalIgnoreCase)
                        );
                    if (goldTexName != null)
                    {
                        SwapService.EnsureGoldBoxAliasInImagesXml(entries, goldTexName);
                    }
                }

                byte[] packed = _bntArchiveService.Pack(entries);
                string tmp = outPath + ".tmp";
                File.WriteAllBytes(tmp, packed);
                File.Move(tmp, outPath, overwrite: true);
                _activeResourceFiles[resId] = outPath;
            }

            return restoredIds;
        }

        private void DeleteItemPayloadFolderLocked(string itemKey)
        {
            string dir = GetItemStorageDir(itemKey);
            if (Directory.Exists(dir))
            {
                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to delete item payload folder for key: {ItemKey}", itemKey);
                }
            }
        }

        private string GetItemStorageDir(string itemKey)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(itemKey));
            string hex = Convert.ToHexString(hash[..12]).ToLowerInvariant();
            return Path.Combine(_itemsDir, hex);
        }

        private static string SanitizeName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new(name.Length);
            foreach (char c in name)
            {
                _ = sb.Append(invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c);
            }
            return sb.ToString();
        }

        private static JsonObject SerializeAppliedRecord(AppliedSwapRecord rec)
        {
            JsonArray resArr = [.. rec.ResourceIds];
            return new JsonObject
            {
                ["itemKey"] = rec.ItemKey,
                ["name"] = rec.Name,
                ["category"] = rec.Category,
                ["itemName"] = rec.ItemName,
                ["tier"] = rec.Tier,
                ["turret"] = rec.Turret,
                ["sourceFolder"] = rec.SourceFolder,
                ["isPremium"] = rec.IsPremium,
                ["resourceIds"] = resArr,
            };
        }

        private static List<T> LoadJsonList<T>(string fileName)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string primary = Path.Combine(baseDir, fileName);
            string devPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", fileName));
            string? path =
                File.Exists(primary) ? primary
                : File.Exists(devPath) ? devPath
                : null;
            if (path == null)
            {
                return [];
            }

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                return JsonSerializer.Deserialize<List<T>>(json, JsonReadOptions) ?? [];
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to deserialize {File}", fileName);
                return [];
            }
        }

        private static string ComputeItemKey(string category, string sourceFolder, string name)
        {
            return $"{category}:{sourceFolder}:{name}";
        }

        private static string ComputeTierItemKey(
            string category,
            string sourceFolder,
            string name,
            string tier
        )
        {
            return $"{category}:{sourceFolder}:{name}:{tier}";
        }

        private static string GetStr(JsonElement el, string prop)
        {
            return el.ValueKind == JsonValueKind.Object
                && el.TryGetProperty(prop, out JsonElement val)
                && val.ValueKind == JsonValueKind.String
                ? val.GetString() ?? string.Empty
                : string.Empty;
        }

        private static HashSet<long> ParseIdSet(JsonElement el, string prop)
        {
            HashSet<long> set = [];
            if (
                el.ValueKind == JsonValueKind.Object
                && el.TryGetProperty(prop, out JsonElement arr)
                && arr.ValueKind == JsonValueKind.Array
            )
            {
                foreach (JsonElement item in arr.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out long id))
                    {
                        _ = set.Add(id);
                    }
                }
            }
            return set;
        }

        private static JsonObject NeedsOriginalJson(IEnumerable<long> missingIds)
        {
            JsonArray arr = [.. missingIds.Distinct()];
            return new JsonObject
            {
                ["ok"] = false,
                ["needsOriginalIds"] = arr,
            };
        }

        private static JsonObject ErrorJson(string error)
        {
            return new() { ["ok"] = false, ["error"] = error };
        }

        private static string GetMimeForFile(string fileName)
        {
            string lower = fileName.ToLowerInvariant();
            return lower.EndsWith(".png", StringComparison.Ordinal)
                ? "image/png"
                : lower.EndsWith(".webp", StringComparison.Ordinal)
                ? "image/webp"
                : lower.EndsWith(".json", StringComparison.Ordinal)
                ? "application/json"
                : lower.EndsWith(".xml", StringComparison.Ordinal) ? "application/xml" : "image/jpeg";
        }
    }
}
