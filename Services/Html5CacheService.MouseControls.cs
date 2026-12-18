using Serilog;
using System.IO;
using System.Text.RegularExpressions;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string MouseNoFsStartMarker = "/*__TS_MOUSE_NO_FS_S__*/";
        private const string MouseNoFsEndMarker = "/*__TS_MOUSE_NO_FS_E__*/";

        [GeneratedRegex(@"/\*__TS_MOUSE_NO_FS_S__\*/.*?/\*__TS_MOUSE_NO_FS_E__\*/", RegexOptions.Singleline)]
        private static partial Regex MouseNoFsStripRegex();

        [GeneratedRegex(
            @"(let\s+(?<doc>[A-Za-z0-9_$]+)=this\['target'\]\['document'\];)(?<body>[A-Za-z0-9_$]+&&!\k<doc>\['fullscreenElement'\]&&Promise\['resolve'\]\(\k<doc>\['documentElement'\]\['requestFullscreen'\]\?\.\(\)\)\['catch'\]\(\(\)=>\{\}\);)"
        )]
        private static partial Regex MouseNoFsRequestFullscreenRegex();

        [GeneratedRegex(
            @"(\['\$p\d+'\]=\(\)=>\{)(this\['target'\]\['document'\]\['fullscreenElement'\]\|\|this\['\$p\d+'\]\(\);\};)"
        )]
        private static partial Regex MouseNoFsFullscreenChangeRegex();

        internal static bool ContainsMouseNoFsMarkers(string jsText)
        {
            return jsText.Contains(MouseNoFsStartMarker, StringComparison.Ordinal);
        }

        private static string StripMouseControlsNoFsPatches(string jsText)
        {
            return !ContainsMouseNoFsMarkers(jsText) ? jsText : MouseNoFsStripRegex().Replace(jsText, string.Empty);
        }

        private static string ApplyMouseControlsNoFsPatches(
            string jsText,
            out List<string> matchedHooks,
            out List<string> missingHooks
        )
        {
            matchedHooks = [];
            missingHooks = [];
            string result = jsText;

            Match reqFsMatch = PatchSignatureProvider.MatchHook(
                "MouseControls.RequestFullscreen",
                result,
                MouseNoFsRequestFullscreenRegex()
            );
            if (reqFsMatch.Success)
            {
                result = PatchSignatureProvider.ReplaceFirst(
                    "MouseControls.RequestFullscreen",
                    result,
                    MouseNoFsRequestFullscreenRegex(),
                    $"$1{MouseNoFsStartMarker}false&&{MouseNoFsEndMarker}${{body}}"
                );
                matchedHooks.Add("Eb.requestFullscreen");
            }
            else
            {
                missingHooks.Add("Eb.requestFullscreen");
            }

            Match fsChangeMatch = PatchSignatureProvider.MatchHook(
                "MouseControls.FullscreenChange",
                result,
                MouseNoFsFullscreenChangeRegex()
            );
            if (fsChangeMatch.Success)
            {
                result = PatchSignatureProvider.ReplaceFirst(
                    "MouseControls.FullscreenChange",
                    result,
                    MouseNoFsFullscreenChangeRegex(),
                    $"$1{MouseNoFsStartMarker}return;{MouseNoFsEndMarker}$2"
                );
                matchedHooks.Add("Eb.fullscreenchange");
            }
            else
            {
                missingHooks.Add("Eb.fullscreenchange");
            }

            return result;
        }

        public void SyncMouseControlsWithoutFullscreen(string cacheRootPath)
        {
            lock (_cacheWriteLock)
            {
                if (string.IsNullOrWhiteSpace(cacheRootPath))
                {
                    return;
                }

                if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
                {
                    return;
                }

                string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
                if (!Directory.Exists(cacheDataDir))
                {
                    return;
                }

                try
                {
                    EnsureCacheUnlocked(cacheDataDir);
                }
                catch (IOException ex)
                {
                    Log.Warning(
                        ex,
                        "MouseControlsWithoutFullscreen sync skipped because ProTanki cache is locked."
                    );
                    return;
                }

                ISettingsService? svc = settingsService
                    ?? App.ServiceProvider?.GetService(typeof(ISettingsService))
                        as ISettingsService;
                AppSettings settings = svc?.Load() ?? new AppSettings();
                bool shouldEnable = settings.MouseControlsWithoutFullscreenHtml5;

                string originalsCacheDataDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Backups",
                    "Html5",
                    "Originals",
                    "Cache_Data"
                );
                _ = Directory.CreateDirectory(originalsCacheDataDir);

                bool anyModified = false;
                List<BundlePatchDiagnostic> diagnostics = [];

                foreach (
                    string battlePath in GetIndexedBundlePaths(
                        cacheDataDir,
                        e => e.IsHud || e.IsBattleRender
                    )
                )
                {
                    if (!TryReadZstdBundle(battlePath, out byte[] rawBytes, out string jsText))
                    {
                        continue;
                    }

                    if (!jsText.Contains("'requestPointerLock'", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string fileName = Path.GetFileName(battlePath);
                    bool hasExisting = ContainsMouseNoFsMarkers(jsText);

                    if (shouldEnable)
                    {
                        string stripped = StripMouseControlsNoFsPatches(jsText);
                        string patched = ApplyMouseControlsNoFsPatches(
                            stripped,
                            out List<string> matchedHooks,
                            out List<string> missingHooks
                        );

                        if (string.Equals(patched, jsText, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        string fingerprint = ComputeBuildFingerprint(stripped);
                        WritePatchedZstdBundle(
                            cacheDataDir,
                            originalsCacheDataDir,
                            battlePath,
                            fileName,
                            rawBytes,
                            rawBytes.Length,
                            patched,
                            saveBackup: !HasOtherCustomPatches(jsText, BundlePatchFlags.None),
                            cleanOriginalJsForFingerprint: stripped
                        );
                        anyModified = true;
                        diagnostics.Add(
                            new BundlePatchDiagnostic
                            {
                                FileName = fileName,
                                BundleKind = "Battle",
                                Feature = "MouseControlsNoFullscreen",
                                Status = missingHooks.Count == 0 ? "Patched" : "Partial",
                                BuildFingerprint = fingerprint,
                                MatchedHooks = matchedHooks,
                                MissingSignatures = missingHooks,
                            }
                        );
                        Log.Information(
                            "Applied HTML5 MouseControlsWithoutFullscreen patch to {File}.",
                            fileName
                        );
                    }
                    else if (hasExisting)
                    {
                        string reverted = StripMouseControlsNoFsPatches(jsText);
                        string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                        if (
                            !HasOtherCustomPatches(
                                reverted,
                                BundlePatchFlags.MouseControlsNoFullscreen
                            )
                            && File.Exists(backupFile)
                            && TryRestoreCleanOriginalBundle(
                                cacheDataDir,
                                battlePath,
                                fileName,
                                rawBytes.Length,
                                backupFile,
                                expectedBuildFingerprint: ComputeBuildFingerprint(reverted)
                            )
                        )
                        {
                            anyModified = true;
                            Log.Information(
                                "Restored original HTML5 Battle bundle {File} for MouseControlsWithoutFullscreen.",
                                fileName
                            );
                            continue;
                        }

                        WritePatchedZstdBundle(
                            cacheDataDir,
                            originalsCacheDataDir,
                            battlePath,
                            fileName,
                            rawBytes,
                            rawBytes.Length,
                            reverted,
                            saveBackup: false
                        );
                        anyModified = true;
                        Log.Information(
                            "Removed HTML5 MouseControlsWithoutFullscreen patch from {File}.",
                            fileName
                        );
                    }
                }

                if (diagnostics.Count > 0)
                {
                    RecordAndSavePatchReport(cacheDataDir, diagnostics, replaceAll: false);
                }

                if (anyModified)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                }
            }
        }
    }
}
