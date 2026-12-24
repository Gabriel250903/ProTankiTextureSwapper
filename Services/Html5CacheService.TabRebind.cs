using Serilog;
using System.IO;
using System.Text.RegularExpressions;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string TabRebindStartMarker = "/*__TS_TAB_REBIND_S__*/";
        private const string TabRebindEndMarker = "/*__TS_TAB_REBIND_E__*/";

        [GeneratedRegex(@"/\*__TS_TAB_REBIND_S__\*/.*?/\*__TS_TAB_REBIND_E__\*/", RegexOptions.Singleline)]
        private static partial Regex TabRebindStripRegex();

        internal static bool ContainsTabRebindMarkers(string jsText)
        {
            return jsText.Contains(TabRebindStartMarker, StringComparison.Ordinal);
        }

        internal static string GetExpectedTabRebindMarkerSnippet(string targetCode)
        {
            string normalized = Constants.NormalizeTabRebindKey(targetCode);
            return $"window.__tsTabRebindCode=\"{normalized}\";";
        }

        private static string StripTabRebindPatches(string jsText)
        {
            return !ContainsTabRebindMarkers(jsText) ? jsText : TabRebindStripRegex().Replace(jsText, string.Empty);
        }

        private static string BuildTabRebindSnippet(string targetCode)
        {
            string normalized = Constants.NormalizeTabRebindKey(targetCode);
            return $"{TabRebindStartMarker}(function(){{" +
                $"window.__tsTabRebindCode=\"{normalized}\";" +
                "if(window.__tsTabRebindInit)return;" +
                "window.__tsTabRebindInit=true;" +
                "function h(e){" +
                "if(!e||e.__tsTabRebind)return;" +
                "var t=window.__tsTabRebindCode;" +
                "if(!t||e.code!==t)return;" +
                "e.preventDefault();e.stopImmediatePropagation();" +
                "var ev=new KeyboardEvent(e.type,{key:'Tab',code:'Tab',keyCode:9,which:9,bubbles:true,cancelable:true,repeat:!!e.repeat,shiftKey:!!e.shiftKey,ctrlKey:!!e.ctrlKey,altKey:!!e.altKey,metaKey:!!e.metaKey});" +
                "try{Object.defineProperty(ev,'__tsTabRebind',{value:true});}catch(_){ev.__tsTabRebind=true;}" +
                "try{Object.defineProperty(ev,'keyCode',{value:9});}catch(_){}" +
                "try{Object.defineProperty(ev,'which',{value:9});}catch(_){}" +
                "var dst=e.target||document.activeElement||window;" +
                "dst.dispatchEvent(ev);" +
                "}" +
                "window.addEventListener('keydown',h,true);" +
                "window.addEventListener('keyup',h,true);" +
                $"}})();{TabRebindEndMarker}";
        }

        private static bool IsTabRebindTargetBundle(string jsText)
        {
            return jsText.Contains("'aria-label','Tab'", StringComparison.Ordinal)
                || jsText.Contains("'requestPointerLock'", StringComparison.Ordinal);
        }

        public void SyncTabRebind(string cacheRootPath)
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
                        "TabRebind sync skipped because ProTanki cache is locked."
                    );
                    return;
                }

                ISettingsService? svc = settingsService
                    ?? App.ServiceProvider?.GetService(typeof(ISettingsService))
                        as ISettingsService;
                AppSettings settings = svc?.Load() ?? new AppSettings();
                bool shouldEnable = settings.EnableTabRebindHtml5;
                string normalizedKey = Constants.NormalizeTabRebindKey(settings.TabRebindKeyHtml5);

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

                    if (!IsTabRebindTargetBundle(jsText))
                    {
                        continue;
                    }

                    string fileName = Path.GetFileName(battlePath);
                    bool hasExisting = ContainsTabRebindMarkers(jsText);

                    if (shouldEnable)
                    {
                        string stripped = StripTabRebindPatches(jsText);
                        string patched = BuildTabRebindSnippet(normalizedKey) + stripped;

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
                                Feature = "TabRebind",
                                Status = "Patched",
                                BuildFingerprint = fingerprint,
                                MatchedHooks = [$"window.tabRebind({normalizedKey}->Tab)"],
                                MissingSignatures = [],
                            }
                        );
                        Log.Information(
                            "Applied HTML5 TabRebind patch ({Key} -> Tab) to {File}.",
                            normalizedKey,
                            fileName
                        );
                    }
                    else if (hasExisting)
                    {
                        string reverted = StripTabRebindPatches(jsText);
                        string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                        if (
                            !HasOtherCustomPatches(reverted, BundlePatchFlags.TabRebind)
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
                                "Restored original HTML5 Battle bundle {File} for TabRebind.",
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
                            "Removed HTML5 TabRebind patch from {File}.",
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
