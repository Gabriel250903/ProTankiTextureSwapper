using Serilog;
using System.IO;
using System.Text.RegularExpressions;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string BfSpawnHookStart = "/*__TS_BF_SPN_S__*/";
        private const string BfSpawnHookEnd = "/*__TS_BF_SPN_E__*/";
        private const string BfListHookStart = "/*__TS_BF_LST_S__*/";
        private const string BfListHookEnd = "/*__TS_BF_LST_E__*/";
        private const string BfTakenHookStart = "/*__TS_BF_TKN_S__*/";
        private const string BfTakenHookEnd = "/*__TS_BF_TKN_E__*/";
        private const string BfRemHookStart = "/*__TS_BF_REM_S__*/";
        private const string BfRemHookEnd = "/*__TS_BF_REM_E__*/";
        private const string BfEndHookStart = "/*__TS_BF_END_S__*/";
        private const string BfEndHookEnd = "/*__TS_BF_END_E__*/";
        private const string BfInitHookStart = "/*__TS_BF_INI_S__*/";
        private const string BfInitHookEnd = "/*__TS_BF_INI_E__*/";
        private const string BfFinHookStart = "/*__TS_BF_FIN_S__*/";
        private const string BfFinHookEnd = "/*__TS_BF_FIN_E__*/";
        private const string BfHistDspHookStart = "/*__TS_BF_HDSP_S__*/";
        private const string BfHistDspHookEnd = "/*__TS_BF_HDSP_E__*/";
        private const string BfHistUidHookStart = "/*__TS_BF_HUID_S__*/";
        private const string BfHistUidHookEnd = "/*__TS_BF_HUID_E__*/";
        private const string BfPanelNickHookStart = "/*__TS_BF_PNICK_S__*/";
        private const string BfPanelNickHookEnd = "/*__TS_BF_PNICK_E__*/";
        private const string BtlCamHookStart = "/*__TS_BTL_CAM_S__*/";
        private const string BtlCamHookEnd = "/*__TS_BTL_CAM_E__*/";
        private const string BtlRecHookStart = "/*__TS_BTL_REC_S__*/";
        private const string BtlRecHookEnd = "/*__TS_BTL_REC_E__*/";
        private const string BtlPickHookStart = "/*__TS_BTL_PCK_S__*/";
        private const string BtlPickHookEnd = "/*__TS_BTL_PCK_E__*/";
        private const string BtlRemHookStart = "/*__TS_BTL_REM_S__*/";
        private const string BtlRemHookEnd = "/*__TS_BTL_REM_E__*/";

        [GeneratedRegex(
            @"\['(?<m>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{this\['bonuses'\]\['\k<m>'\]\(\k<a>\);(?=\}\['\$p\d+'\]\([A-Za-z0-9_$]+,[A-Za-z0-9_$]+,[A-Za-z0-9_$]+\)\{this\['bonuses'\])"
        )]
        private static partial Regex BfBonusListRegex();

        [GeneratedRegex(
            @"\['(?<m>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+),(?<b>[A-Za-z0-9_$]+),(?<c>[A-Za-z0-9_$]+)\)\{this\['bonuses'\]\['\k<m>'\]\(\k<a>,\k<b>,\k<c>\);"
        )]
        private static partial Regex BfBonusSpawnRegex();

        [GeneratedRegex(
            @"\['(?<m>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{this\['bonuses'\]\['\k<m>'\]\(\k<a>\);(?=\}\['\$p\d+'\]\([A-Za-z0-9_$]+\)\{this\['bonuses'\][^}]+\}\['\$p\d+'\]\(\)\{this\['tanks'\])"
        )]
        private static partial Regex BfBonusTakenRegex();

        [GeneratedRegex(
            @"\['(?<m>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{this\['bonuses'\]\['\k<m>'\]\(\k<a>\);(?=\}\['\$p\d+'\]\(\)\{this\['tanks'\])"
        )]
        private static partial Regex BfBonusRemoveRegex();

        [GeneratedRegex(@"\['\$p\d+'\]\(\)\{this\['tanks'\]\['\$p\d+'\]\(\),")]
        private static partial Regex BfBattleUnloadRegex();

        [GeneratedRegex(
            @"\['\$p\d+'\]\((?<a>[A-Za-z0-9_$]+),(?<b>[A-Za-z0-9_$]+),(?<c>[A-Za-z0-9_$]+),(?<d>[A-Za-z0-9_$]+),(?<e>[A-Za-z0-9_$]+)\)\{this\['battlefield'\]\['initialized'\]\("
        )]
        private static partial Regex BfBattleInitRegex();

        [GeneratedRegex(
            @"\['\$p\d+'\]\(\)\{this\['\$p\d+'\]\['log'\]\('\[battlefield\]\\x20Battle\\x20finished\.'\),"
        )]
        private static partial Regex BfBattleFinishRegex();

        [GeneratedRegex(@"\['dispatch'\]\((?<id>[A-Za-z0-9_$]+),(?<buf>[A-Za-z0-9_$]+)(?:,[A-Za-z0-9_$]+)?\)\{")]
        private static partial Regex BfHistDispatchRegex();

        [GeneratedRegex(
            @"let\s+[A-Za-z0-9_$]+=[A-Za-z0-9_$]+\['nickname'\]===this\['(?<u>\$p\d+)'\],[A-Za-z0-9_$]+=[A-Za-z0-9_$]+\([A-Za-z0-9_$]+,[A-Za-z0-9_$]+,this\['marks'\]\['of'\]\([A-Za-z0-9_$]+\['nickname'\]\)\);"
        )]
        private static partial Regex BfHistUidRegex();

        [GeneratedRegex(
            @"this\['app'\]\['\$p\d+'\]\(\(*(?<pn>[A-Za-z0-9_$]+\['playerName'\])\)*\),[^}]*?\['open'\]\('panel'"
        )]
        private static partial Regex BfPanelNickRegex();

        [GeneratedRegex(
            @"let\s+(?<cam>[A-Za-z0-9_$]+)=this\['config'\]\['camera'\];\k<cam>\['updateMatrixWorld'\]\(\),this\['(?<vp>\$p\d+)'\]\['multiplyMatrices'\]\(\k<cam>\['projectionMatrix'\],\k<cam>\['matrixWorldInverse'\]\)"
        )]
        private static partial Regex BtlCamVpRegex();

        [GeneratedRegex(
            @"\['reconcile'\]\((?<a>[A-Za-z0-9_$]+)\)\{this\['\$p\d+'\]\['clear'\]\(\);for\(let\s+[A-Za-z0-9_$]+\s+of\s+\k<a>\)this\['\$p\d+'\]\['set'\]\([A-Za-z0-9_$]+\['bonusId'\]"
        )]
        private static partial Regex BtlHuReconcileRegex();

        [GeneratedRegex(
            @"\['\$p\d+'\]\((?<a>[A-Za-z0-9_$]+)\)\{for\(let\s+(?<e>[A-Za-z0-9_$]+)\s+of\s+\k<a>\)\{if\(this\['\$p\d+'\]\['has'\]\(\k<e>\['\$p\d+'\]\)\)continue;this\['\$p\d+'\]\['add'\]\(\k<e>\['\$p\d+'\]\);let\s+[A-Za-z0-9_$]+=this\['\$p\d+'\]\['get'\]\(\k<e>\['bonusId'\]\)"
        )]
        private static partial Regex BtlHuPickupRegex();

        [GeneratedRegex(
            @"\['\$p\d+'\]\((?<a>[A-Za-z0-9_$]+)\)\{for\(let\s+(?<e>[A-Za-z0-9_$]+)\s+of\s+\k<a>\)this\['\$p\d+'\]\['has'\]\(\k<e>\['\$p\d+'\]\)\|\|\(this\['\$p\d+'\]\['add'\]\(\k<e>\['\$p\d+'\]\),this\['\$p\d+'\]\['get'\]\(\k<e>\['bonusId'\]\)"
        )]
        private static partial Regex BtlHuRemoveRegex();

        private void ApplyBattleFeatureHooks(
            string cacheRootPath,
            List<BundlePatchDiagnostic>? diagnostics = null
        )
        {
            lock (_cacheWriteLock)
            {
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
                        "Battle features hook skipped because ProTanki cache is locked."
                    );
                    diagnostics?.Add(
                        new BundlePatchDiagnostic
                        {
                            FileName = "(battle)",
                            BundleKind = "Battle",
                            Feature = "BattleFeatures",
                            Status = "Failed",
                            Reason = ex.Message,
                        }
                    );
                    return;
                }

                string originalsCacheDataDir = GetOriginalsCacheDataDir();

                bool allowSupplyTimers = ChatService.IsAdminDevice;
                bool allowBattleReplay = IsBattleReplayAllowed;
                bool allowMapAmbient =
                    IsMapAmbientOverrideEnabled && IsValidMapAmbientUrl(MapAmbientMp3Url);
                int patchedCount = 0;

                foreach (
                    string bundlePath in GetIndexedBundlePaths(cacheDataDir, e =>
                        e.IsBattleCore || e.IsBattleRender
                    )
                )
                {
                    string fileName = Path.GetFileName(bundlePath);
                    if (fileName.Contains('.'))
                    {
                        continue;
                    }

                    if (!TryReadZstdBundle(bundlePath, out byte[] rawBytes, out string originalJs))
                    {
                        continue;
                    }

                    bool isCore = originalJs.Contains(
                        "[battlefield]\\x20Battle\\x20finished.",
                        StringComparison.Ordinal
                    );
                    bool isBattle =
                        originalJs.Contains("pickupSoundResource", StringComparison.Ordinal)
                        && originalJs.Contains("multiplyMatrices", StringComparison.Ordinal);
                    if (!isCore && !isBattle)
                    {
                        continue;
                    }

                    bool hasExistingBtlHooks =
                        isBattle
                        && (
                            originalJs.Contains(BtlCamHookStart, StringComparison.Ordinal)
                            || originalJs.Contains(BtlRecHookStart, StringComparison.Ordinal)
                            || originalJs.Contains(BtlPickHookStart, StringComparison.Ordinal)
                            || originalJs.Contains(BtlRemHookStart, StringComparison.Ordinal)
                            || HasBattleReplayHooks(originalJs)
                            || HasMapAmbientHooks(originalJs)
                        );

                    if (
                        !isCore
                        && !allowSupplyTimers
                        && !allowBattleReplay
                        && !allowMapAmbient
                        && !hasExistingBtlHooks
                    )
                    {
                        continue;
                    }

                    string workingJs = originalJs;
                    string cleanBeforeHooks = workingJs;
                    if (isCore)
                    {
                        workingJs = StripBattleFeaturesFromJs(workingJs);
                        workingJs = StripBattleReplayFromJs(workingJs);
                        cleanBeforeHooks = workingJs;
                        List<string> missingCore = [];
                        List<string> matchedCore = [];
                        Dictionary<string, string> symbolsCore = [];
                        if (
                            !TryPatchBundleForBattleFeatures(
                                workingJs,
                                allowSupplyTimers,
                                out string bfPatched,
                                out string? err,
                                missingCore,
                                matchedCore,
                                symbolsCore
                            )
                        )
                        {
                            Log.Warning(
                                "Battle features hook skipped on {File}: {Error}",
                                fileName,
                                err
                            );
                            diagnostics?.Add(
                                new BundlePatchDiagnostic
                                {
                                    FileName = fileName,
                                    BundleKind = "CoreBattle",
                                    Feature = "BattleFeatures",
                                    Status = "Skipped",
                                    BuildFingerprint = ComputeBuildFingerprint(cleanBeforeHooks),
                                    Reason = err,
                                    MissingSignatures = missingCore,
                                    MatchedHooks = matchedCore,
                                    ResolvedSymbols = symbolsCore,
                                }
                            );
                        }
                        else
                        {
                            workingJs = bfPatched;
                            diagnostics?.Add(
                                new BundlePatchDiagnostic
                                {
                                    FileName = fileName,
                                    BundleKind = "CoreBattle",
                                    Feature = "BattleFeatures",
                                    Status = missingCore.Count > 0 ? "Partial" : "Patched",
                                    BuildFingerprint = ComputeBuildFingerprint(cleanBeforeHooks),
                                    MissingSignatures = missingCore,
                                    MatchedHooks = matchedCore,
                                    ResolvedSymbols = symbolsCore,
                                }
                            );
                        }

                        if (allowBattleReplay)
                        {
                            List<string> missingReplayCore = [];
                            List<string> matchedReplayCore = [];
                            Dictionary<string, string> symbolsReplayCore = [];
                            if (
                                TryPatchCoreBundleForReplay(
                                    workingJs,
                                    out string replayPatchedCore,
                                    out string? rErr,
                                    missingReplayCore,
                                    matchedReplayCore,
                                    symbolsReplayCore
                                )
                            )
                            {
                                workingJs = replayPatchedCore;
                                diagnostics?.Add(
                                    new BundlePatchDiagnostic
                                    {
                                        FileName = fileName,
                                        BundleKind = "CoreBattle",
                                        Feature = "BattleReplay",
                                        Status =
                                            missingReplayCore.Count > 0 ? "Partial" : "Patched",
                                        BuildFingerprint = ComputeBuildFingerprint(
                                            cleanBeforeHooks
                                        ),
                                        MissingSignatures = missingReplayCore,
                                        MatchedHooks = matchedReplayCore,
                                        ResolvedSymbols = symbolsReplayCore,
                                    }
                                );
                            }
                            else
                            {
                                Log.Debug(
                                    "BattleReplay core hook skipped on {File}: {Error}",
                                    fileName,
                                    rErr
                                );
                                diagnostics?.Add(
                                    new BundlePatchDiagnostic
                                    {
                                        FileName = fileName,
                                        BundleKind = "CoreBattle",
                                        Feature = "BattleReplay",
                                        Status = "Skipped",
                                        BuildFingerprint = ComputeBuildFingerprint(
                                            cleanBeforeHooks
                                        ),
                                        Reason = rErr,
                                        MissingSignatures = missingReplayCore,
                                        MatchedHooks = matchedReplayCore,
                                        ResolvedSymbols = symbolsReplayCore,
                                    }
                                );
                            }
                        }
                    }
                    if (isBattle)
                    {
                        workingJs = StripLiveBattleRenderHooksFromJs(workingJs);
                        workingJs = StripMapAmbientFromJs(workingJs);
                        if (!isCore)
                        {
                            workingJs = StripBattleReplayFromJs(workingJs);
                        }
                        cleanBeforeHooks = workingJs;
                        List<string> missingBattle = [];
                        List<string> matchedBattle = [];
                        Dictionary<string, string> symbolsBattle = [];
                        string bPatched = workingJs;
                        if (
                            allowSupplyTimers
                            && !TryPatchBattleBundleForTimers(
                                workingJs,
                                out bPatched,
                                out string? bErr,
                                missingBattle,
                                matchedBattle,
                                symbolsBattle
                            )
                        )
                        {
                            Log.Warning(
                                "Battle timer hook skipped on {File}: {Error}",
                                fileName,
                                bErr
                            );
                            diagnostics?.Add(
                                new BundlePatchDiagnostic
                                {
                                    FileName = fileName,
                                    BundleKind = "BattleRender",
                                    Feature = "SupplyTimers",
                                    Status = "Skipped",
                                    BuildFingerprint = ComputeBuildFingerprint(cleanBeforeHooks),
                                    Reason = bErr,
                                    MissingSignatures = missingBattle,
                                    MatchedHooks = matchedBattle,
                                    ResolvedSymbols = symbolsBattle,
                                }
                            );
                        }
                        else if (allowSupplyTimers)
                        {
                            workingJs = bPatched;
                            diagnostics?.Add(
                                new BundlePatchDiagnostic
                                {
                                    FileName = fileName,
                                    BundleKind = "BattleRender",
                                    Feature = "SupplyTimers",
                                    Status = missingBattle.Count > 0 ? "Partial" : "Patched",
                                    BuildFingerprint = ComputeBuildFingerprint(cleanBeforeHooks),
                                    MissingSignatures = missingBattle,
                                    MatchedHooks = matchedBattle,
                                    ResolvedSymbols = symbolsBattle,
                                }
                            );
                        }

                        if (allowBattleReplay)
                        {
                            List<string> missingReplayRender = [];
                            List<string> matchedReplayRender = [];
                            Dictionary<string, string> symbolsReplayRender = [];
                            if (
                                TryPatchRenderBundleForReplay(
                                    workingJs,
                                    out string replayPatchedRender,
                                    out string? rrErr,
                                    missingReplayRender,
                                    matchedReplayRender,
                                    symbolsReplayRender
                                )
                            )
                            {
                                workingJs = replayPatchedRender;
                                diagnostics?.Add(
                                    new BundlePatchDiagnostic
                                    {
                                        FileName = fileName,
                                        BundleKind = "BattleRender",
                                        Feature = "BattleReplay",
                                        Status =
                                            missingReplayRender.Count > 0 ? "Partial" : "Patched",
                                        BuildFingerprint = ComputeBuildFingerprint(
                                            cleanBeforeHooks
                                        ),
                                        MissingSignatures = missingReplayRender,
                                        MatchedHooks = matchedReplayRender,
                                        ResolvedSymbols = symbolsReplayRender,
                                    }
                                );
                            }
                            else
                            {
                                Log.Debug(
                                    "BattleReplay render hook skipped on {File}: {Error}",
                                    fileName,
                                    rrErr
                                );
                                diagnostics?.Add(
                                    new BundlePatchDiagnostic
                                    {
                                        FileName = fileName,
                                        BundleKind = "BattleRender",
                                        Feature = "BattleReplay",
                                        Status = "Skipped",
                                        BuildFingerprint = ComputeBuildFingerprint(
                                            cleanBeforeHooks
                                        ),
                                        Reason = rrErr,
                                        MissingSignatures = missingReplayRender,
                                        MatchedHooks = matchedReplayRender,
                                        ResolvedSymbols = symbolsReplayRender,
                                    }
                                );
                            }
                        }

                        if (allowMapAmbient)
                        {
                            List<string> missingAmbient = [];
                            List<string> matchedAmbient = [];
                            Dictionary<string, string> symbolsAmbient = [];
                            if (
                                TryPatchBattleBundleForMapAmbient(
                                    workingJs,
                                    MapAmbientMp3Url,
                                    out string ambientPatched,
                                    out string? ambErr,
                                    missingAmbient,
                                    matchedAmbient,
                                    symbolsAmbient
                                )
                            )
                            {
                                workingJs = ambientPatched;
                                diagnostics?.Add(
                                    new BundlePatchDiagnostic
                                    {
                                        FileName = fileName,
                                        BundleKind = "BattleRender",
                                        Feature = "MapAmbient",
                                        Status =
                                            missingAmbient.Count > 0 ? "Partial" : "Patched",
                                        BuildFingerprint = ComputeBuildFingerprint(
                                            cleanBeforeHooks
                                        ),
                                        MissingSignatures = missingAmbient,
                                        MatchedHooks = matchedAmbient,
                                        ResolvedSymbols = symbolsAmbient,
                                    }
                                );
                            }
                            else
                            {
                                Log.Warning(
                                    "MapAmbient hook skipped on {File}: {Error}",
                                    fileName,
                                    ambErr
                                );
                                diagnostics?.Add(
                                    new BundlePatchDiagnostic
                                    {
                                        FileName = fileName,
                                        BundleKind = "BattleRender",
                                        Feature = "MapAmbient",
                                        Status = "Skipped",
                                        BuildFingerprint = ComputeBuildFingerprint(
                                            cleanBeforeHooks
                                        ),
                                        Reason = ambErr,
                                        MissingSignatures = missingAmbient,
                                        MatchedHooks = matchedAmbient,
                                        ResolvedSymbols = symbolsAmbient,
                                    }
                                );
                            }
                        }
                    }

                    if (string.Equals(workingJs, originalJs, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    WritePatchedZstdBundle(
                        cacheDataDir,
                        originalsCacheDataDir,
                        bundlePath,
                        fileName,
                        rawBytes,
                        rawBytes.Length,
                        workingJs,
                        saveBackup: !HasOtherCustomPatches(originalJs, BundlePatchFlags.None),
                        patchName: "BattleFeatures",
                        cleanOriginalJsForFingerprint: cleanBeforeHooks
                    );
                    patchedCount++;
                    Log.Information("Applied HTML5 Battle feature hooks to {File}.", fileName);
                }

                if (patchedCount > 0)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                }
            }
        }

        private void RestoreBattleFeatureHooks(string cacheRootPath)
        {
            lock (_cacheWriteLock)
            {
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
                    Log.Warning(ex, "RestoreBattleFeatureHooks aborted due to cache lock.");
                    return;
                }

                string originalsCacheDataDir = GetOriginalsCacheDataDir();
                bool anyModified = false;

                foreach (string bundlePath in Directory.EnumerateFiles(cacheDataDir, "f_*"))
                {
                    string fileName = Path.GetFileName(bundlePath);
                    if (fileName.Contains('.'))
                    {
                        continue;
                    }

                    if (!TryReadZstdBundle(bundlePath, out byte[] rawBytes, out string currentJs))
                    {
                        continue;
                    }

                    bool hasBf =
                        currentJs.Contains(BfSpawnHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfListHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfTakenHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfRemHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfEndHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfInitHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfFinHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfHistDspHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfHistUidHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BfPanelNickHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BtlCamHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BtlRecHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BtlPickHookStart, StringComparison.Ordinal)
                        || currentJs.Contains(BtlRemHookStart, StringComparison.Ordinal)
                        || HasBattleReplayHooks(currentJs);

                    if (!hasBf)
                    {
                        continue;
                    }

                    string stripped = StripBattleFeaturesFromJs(currentJs);
                    stripped = StripLiveBattleRenderHooksFromJs(stripped);
                    stripped = StripBattleReplayFromJs(stripped);

                    string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                    if (
                        !HasOtherCustomPatches(
                            currentJs,
                            BundlePatchFlags.BattleFeatures | BundlePatchFlags.BattleReplay
                        )
                        && File.Exists(backupFile)
                        && TryRestoreCleanOriginalBundle(
                            cacheDataDir,
                            bundlePath,
                            fileName,
                            rawBytes.Length,
                            backupFile,
                            expectedBuildFingerprint: ComputeBuildFingerprint(stripped)
                        )
                    )
                    {
                        anyModified = true;
                        Log.Information("Restored clean core bundle {File} from backup.", fileName);
                        continue;
                    }

                    WritePatchedZstdBundle(
                        cacheDataDir,
                        originalsCacheDataDir,
                        bundlePath,
                        fileName,
                        rawBytes,
                        rawBytes.Length,
                        stripped,
                        saveBackup: false
                    );
                    anyModified = true;
                    Log.Information("Removed HTML5 Battle feature hooks from {File}.", fileName);
                }

                if (anyModified)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                }
            }
        }

        private static string StripBattleFeaturesFromJs(string jsText)
        {
            string r = RemoveMarkerSpan(jsText, BfSpawnHookStart, BfSpawnHookEnd);
            r = RemoveMarkerSpan(r, BfListHookStart, BfListHookEnd);
            r = RemoveMarkerSpan(r, BfTakenHookStart, BfTakenHookEnd);
            r = RemoveMarkerSpan(r, BfRemHookStart, BfRemHookEnd);
            r = RemoveMarkerSpan(r, BfEndHookStart, BfEndHookEnd);
            r = RemoveMarkerSpan(r, BfInitHookStart, BfInitHookEnd);
            r = RemoveMarkerSpan(r, BfFinHookStart, BfFinHookEnd);
            r = RemoveAllMarkerSpans(r, BfHistDspHookStart, BfHistDspHookEnd);
            r = RemoveAllMarkerSpans(r, BfHistUidHookStart, BfHistUidHookEnd);
            r = RemoveAllMarkerSpans(r, BfPanelNickHookStart, BfPanelNickHookEnd);
            return r;
        }

        private static bool TryPatchBundleForBattleFeatures(
            string cleanJs,
            bool includeSupplyTimers,
            out string patchedJs,
            out string? error,
            List<string>? missingSignatures = null,
            List<string>? matchedHooks = null,
            Dictionary<string, string>? resolvedSymbols = null
        )
        {
            patchedJs = cleanJs;
            error = null;

            Match hdsp = PatchSignatureProvider.MatchHook("BattleFeatures.HistDispatch", patchedJs, BfHistDispatchRegex());
            if (hdsp.Success)
            {
                matchedHooks?.Add("BfHistDispatch");
                patchedJs = patchedJs.Insert(
                    hdsp.Index + hdsp.Length,
                    $"{BfHistDspHookStart}window.__tsBattleHistory?.onIncoming?.({hdsp.Groups["id"].Value},{hdsp.Groups["buf"].Value});window.__tsVoiceChat?.onIncoming?.({hdsp.Groups["id"].Value},{hdsp.Groups["buf"].Value});{BfHistDspHookEnd}"
                );
            }
            else
            {
                missingSignatures?.Add("BfHistDispatch");
            }

            Match huid = PatchSignatureProvider.MatchHook("BattleFeatures.HistUid", patchedJs, BfHistUidRegex());
            if (huid.Success)
            {
                matchedHooks?.Add("BfHistUid");
                string uProp = huid.Groups["u"].Value;
                resolvedSymbols?["selfUidProp"] = uProp;
                patchedJs = patchedJs.Insert(
                    huid.Index,
                    $"{BfHistUidHookStart}window.__tsBattleHistory?.setSelfUserId?.(this['{uProp}']);window.__tsVoiceChat?.setSelfUserId?.(this['{uProp}']);{BfHistUidHookEnd}"
                );
            }
            else
            {
                missingSignatures?.Add("BfHistUid");
            }

            Match pnick = PatchSignatureProvider.MatchHook("BattleFeatures.PanelNick", patchedJs, BfPanelNickRegex());
            if (pnick.Success)
            {
                matchedHooks?.Add("BfPanelNick");
                Group pnGroup = pnick.Groups["pn"];
                string pnExpr = pnGroup.Value;
                string pnWrapped =
                    $"({BfPanelNickHookStart}window.__tsReportSelfNickname?.({pnExpr}),{BfPanelNickHookEnd}{pnExpr})";
                patchedJs = string.Concat(
                    patchedJs.AsSpan(0, pnGroup.Index),
                    pnWrapped,
                    patchedJs.AsSpan(pnGroup.Index + pnGroup.Length)
                );
            }
            else
            {
                missingSignatures?.Add("BfPanelNick");
            }

            if (includeSupplyTimers)
            {
                Match lst = PatchSignatureProvider.MatchHook("BattleFeatures.BonusList", patchedJs, BfBonusListRegex());
                if (lst.Success)
                {
                    matchedHooks?.Add("BfBonusList");
                    patchedJs = patchedJs.Insert(
                        lst.Index + lst.Length,
                        $"{BfListHookStart}window.__tsSupplyTimers?.onBonusList?.({lst.Groups["a"].Value});{BfListHookEnd}"
                    );
                }
                else
                {
                    missingSignatures?.Add("BfBonusList");
                }

                Match spn = PatchSignatureProvider.MatchHook("BattleFeatures.BonusSpawn", patchedJs, BfBonusSpawnRegex());
                if (!spn.Success)
                {
                    missingSignatures?.Add("BfBonusSpawn");
                }
                else
                {
                    matchedHooks?.Add("BfBonusSpawn");
                    patchedJs = patchedJs.Insert(
                        spn.Index + spn.Length,
                        $"{BfSpawnHookStart}window.__tsSupplyTimers?.onBonusSpawn?.({spn.Groups["a"].Value},{spn.Groups["b"].Value},{spn.Groups["c"].Value});{BfSpawnHookEnd}"
                    );

                    Match tkn = PatchSignatureProvider.MatchHook("BattleFeatures.BonusTaken", patchedJs, BfBonusTakenRegex());
                    if (tkn.Success)
                    {
                        matchedHooks?.Add("BfBonusTaken");
                        patchedJs = patchedJs.Insert(
                            tkn.Index + tkn.Length,
                            $"{BfTakenHookStart}window.__tsSupplyTimers?.onBonusPickup?.({tkn.Groups["a"].Value});{BfTakenHookEnd}"
                        );
                    }
                    else
                    {
                        missingSignatures?.Add("BfBonusTaken");
                    }
                }

                Match rem = PatchSignatureProvider.MatchHook("BattleFeatures.BonusRemove", patchedJs, BfBonusRemoveRegex());
                if (rem.Success)
                {
                    matchedHooks?.Add("BfBonusRemove");
                    patchedJs = patchedJs.Insert(
                        rem.Index + rem.Length,
                        $"{BfRemHookStart}window.__tsSupplyTimers?.onBonusPickup?.({rem.Groups["a"].Value});{BfRemHookEnd}"
                    );
                }

                Match unl = PatchSignatureProvider.MatchHook("BattleFeatures.BattleUnload", patchedJs, BfBattleUnloadRegex());
                if (unl.Success)
                {
                    matchedHooks?.Add("BfBattleUnload");
                    patchedJs = patchedJs.Insert(
                        unl.Index + unl.Length,
                        $"{BfEndHookStart}window.__tsSupplyTimers?.onBattleEnd?.();{BfEndHookEnd}"
                    );
                }
            }

            return true;
        }

        private static string StripLiveBattleRenderHooksFromJs(string jsText)
        {
            string r = RemoveMarkerSpan(jsText, BtlCamHookStart, BtlCamHookEnd);
            r = Regex.Replace(r, @"\['matrixWorldInverse'\]\)\s*,+", "['matrixWorldInverse']),");
            r = RemoveMarkerSpan(r, BtlRecHookStart, BtlRecHookEnd);
            r = RemoveMarkerSpan(r, BtlPickHookStart, BtlPickHookEnd);
            r = RemoveMarkerSpan(r, BtlRemHookStart, BtlRemHookEnd);
            return r;
        }

        private static bool TryPatchBattleBundleForTimers(
            string cleanJs,
            out string patchedJs,
            out string? error,
            List<string>? missingSignatures = null,
            List<string>? matchedHooks = null,
            Dictionary<string, string>? resolvedSymbols = null
        )
        {
            patchedJs = cleanJs;
            error = null;

            Match cam = PatchSignatureProvider.MatchHook("BattleFeatures.CamVp", patchedJs, BtlCamVpRegex());
            if (!cam.Success)
            {
                missingSignatures?.Add("BtlCamVp");
                error = "Could not locate battle camera VP projector.";
                return false;
            }
            matchedHooks?.Add("BtlCamVp");
            string vpProp = cam.Groups["vp"].Value;
            resolvedSymbols?["camVpProp"] = vpProp;
            int insertPos = cam.Index + cam.Length;
            while (
                insertPos + 1 < patchedJs.Length
                && patchedJs[insertPos] == ','
                && patchedJs[insertPos + 1] == ','
            )
            {
                patchedJs = patchedJs.Remove(insertPos, 1);
            }
            patchedJs = patchedJs.Insert(
                insertPos,
                $"{BtlCamHookStart},(window.__ptCamVP=this['{vpProp}']['elements']){BtlCamHookEnd}"
            );

            Match rec = PatchSignatureProvider.MatchHook("BattleFeatures.HuReconcile", patchedJs, BtlHuReconcileRegex());
            if (rec.Success)
            {
                matchedHooks?.Add("BtlHuReconcile");
                int braceIdx = patchedJs.IndexOf('{', rec.Index);
                if (braceIdx >= 0)
                {
                    patchedJs = patchedJs.Insert(
                        braceIdx + 1,
                        $"{BtlRecHookStart}window.__tsSupplyTimers?.onHuReconcile?.({rec.Groups["a"].Value});{BtlRecHookEnd}"
                    );
                }
            }

            Match pck = PatchSignatureProvider.MatchHook("BattleFeatures.HuPickup", patchedJs, BtlHuPickupRegex());
            if (pck.Success)
            {
                matchedHooks?.Add("BtlHuPickup");
                int braceIdx = patchedJs.IndexOf('{', pck.Index);
                if (braceIdx >= 0)
                {
                    patchedJs = patchedJs.Insert(
                        braceIdx + 1,
                        $"{BtlPickHookStart}window.__tsSupplyTimers?.onHuPickup?.({pck.Groups["a"].Value});{BtlPickHookEnd}"
                    );
                }
            }

            Match rem = PatchSignatureProvider.MatchHook("BattleFeatures.HuRemove", patchedJs, BtlHuRemoveRegex());
            if (rem.Success)
            {
                matchedHooks?.Add("BtlHuRemove");
                int braceIdx = patchedJs.IndexOf('{', rem.Index);
                if (braceIdx >= 0)
                {
                    patchedJs = patchedJs.Insert(
                        braceIdx + 1,
                        $"{BtlRemHookStart}window.__tsSupplyTimers?.onHuRemove?.({rem.Groups["a"].Value});{BtlRemHookEnd}"
                    );
                }
            }

            return true;
        }
    }
}
