using Serilog;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string ShotLightBattleMarker = "/*__TS_SHOT_LIGHT__*/";

        [GeneratedRegex(@"/\*__TS_SHOT_LIGHT(?:_V(?<ver>\d+))?__\*/")]
        private static partial Regex ShotLightBattleMarkerRegex();

        private const string ShotLightCoreMarker = "/*__TS_SHOT_LIGHT_CORE_V1__*/";
        private const string ShotLightCfgStartMarker = "/*__TS_SHOT_LIGHT_CFG_START_V1__*/";
        private const string ShotLightCfgEndMarker = "/*__TS_SHOT_LIGHT_CFG_END_V1__*/";
        private const string ShotLightP986Start = "/*__TS_SL_P986_S__*/";
        private const string ShotLightP986End = "/*__TS_SL_P986_E__*/";
        private const string ShotLightMpStart = "/*__TS_SL_MP_S__*/";
        private const string ShotLightMpEnd = "/*__TS_SL_MP_E__*/";
        private const string ShotLightBcshStart = "/*__TS_SL_BCSH_S__*/";
        private const string ShotLightBcshEnd = "/*__TS_SL_BCSH_E__*/";
        private const string ShotLightDarkBlendStart = "/*__TS_SL_DB_S__*/";
        private const string ShotLightDarkBlendEnd = "/*__TS_SL_DB_E__*/";
        private const string ShotLightSfxDarkStart = "/*__TS_SL_SFX_S__*/";
        private const string ShotLightSfxDarkEnd = "/*__TS_SL_SFX_E__*/";
        private const string ShotLightSmokyXkStart = "/*__TS_SL_XK_S__*/";
        private const string ShotLightSmokyXkEnd = "/*__TS_SL_XK_E__*/";

        private const string BkGroundOrig = @"base\x20+\x20albedo\x20*\x20flashDynamicLight()";
        private const string BkGroundPatched =
            @"max(\x20base\x20+\x20albedo\x20*\x20flashDynamicLight(),\x20vec3(\x200.0\x20)\x20)";
        private const string WkSpriteOrig =
            @"spriteBase\x20+\x20spriteAlbedo\x20*\x20flashDynamicLight()";
        private const string WkSpritePatched =
            @"max(\x20spriteBase\x20+\x20spriteAlbedo\x20*\x20flashDynamicLight(),\x20vec3(\x200.0\x20)\x20)";
        private const string UvLimitOrig = @"'\x20\x20float\x20dynLightLimit\x20=\x20(\x20min(";
        private const string UvLimitPatched =
            @"'\x20\x20float\x20dynLightLimit\x20=\x20dynLightTotal\x20<\x200.0\x20?\x201.0\x20:\x20(\x20min(";
        private const string UvOutOrig =
            @"'\x20\x20gl_FragColor.rgb\x20=\x20pow(\x20clamp(\x20dynLightOut,\x200.0,\x201.0\x20),\x20vec3(\x202.2\x20)\x20);'";
        private const string UvOutPatched =
            @"'\x20\x20gl_FragColor.rgb\x20=\x20pow(\x20clamp(\x20dynLightTotal\x20<\x200.0\x20?\x20dynLightBase\x20*\x20exp(\x20max(\x20dynLightTotal,\x20-4.0\x20)\x20*\x200.45\x20)\x20:\x20dynLightOut,\x200.0,\x201.0\x20),\x20vec3(\x202.2\x20)\x20);'";

        [GeneratedRegex(
            @"function\s+(?<fn>[A-Za-z0-9_$]+)\((?<arg>[A-Za-z0-9_$]+)\)\{return\s+(?<ft>[A-Za-z0-9_$]+)\(\k<arg>>>0x10&0xff,\k<arg>>>0x8&0xff,\k<arg>&0xff\);\}"
        )]
        private static partial Regex ShotLightFrOrigRegex();

        [GeneratedRegex(
            @"function\s+(?<fn>[A-Za-z0-9_$]+)\((?<arg>[A-Za-z0-9_$]+)\)\{if\(\k<arg><0\)return\{'r':-1,'g':-1,'b':-1\};return\s+(?<ft>[A-Za-z0-9_$]+)\(\k<arg>>>0x10&0xff,\k<arg>>>0x8&0xff,\k<arg>&0xff\);\}"
        )]
        private static partial Regex ShotLightFrPatchedRegex();

        [GeneratedRegex(
            @"\['(?<fn>[A-Za-z0-9_$]+)'\]\((?<kind>[A-Za-z0-9_$]+),(?<mod>[A-Za-z0-9_$]+),(?<lit>[A-Za-z0-9_$]+)\)\{for\(let\s+(?<eff>[A-Za-z0-9_$]+)\s+of\s+\k<lit>\?\.\['effects'\]\?\?\[\]\)\{"
        )]
        private static partial Regex ShotLightP986OrigRegex();

        [GeneratedRegex(
            @"let\s+(?<sfxVar>[A-Za-z0-9_$]+)=(?<dataVar>[A-Za-z0-9_$]+)\?(?<turretEntry>[A-Za-z0-9_$]+)\['sfx'\]\(\k<dataVar>\):null;this\['lightSources'\]\['[A-Za-z0-9_$]+'\]\((?<kindVar>[A-Za-z0-9_$]+),.*?\[(?<resVar>[A-Za-z0-9_$]+)\]=await\s+Promise\['all'\]\(\[(?<loadCall>\k<turretEntry>\['[A-Za-z0-9_$]+'\]\([^)]+\))"
        )]
        private static partial Regex ShotLightZySfxOrigRegex();

        [GeneratedRegex(
            @"(?<a>[A-Za-z0-9_$]+)\['color'\]>>>(?<shift>[A-Za-z0-9_$]+)&0xff\)\/0xff,\((?<b>[A-Za-z0-9_$]+)\['color'\]>>>\k<shift>&0xff\)\/0xff(?:,[A-Za-z0-9_$]+)?\)\*0xff\)\/0xff;return\{'intensity':(?<interp>[A-Za-z0-9_$]+)\(\k<a>\['intensity'\],\k<b>\['intensity'\](?:,[A-Za-z0-9_$]+)?\),'attenuationBegin':\k<interp>\(\k<a>\['attenuationBegin'\],\k<b>\['attenuationBegin'\](?:,[A-Za-z0-9_$]+)?\),'attenuationEnd':\k<interp>\(\k<a>\['attenuationEnd'\],\k<b>\['attenuationEnd'\](?:,[A-Za-z0-9_$]+)?\),'color':\{'r':(?<colFn>[A-Za-z0-9_$]+)\(0x10\),'g':\k<colFn>\(0x8\),'b':\k<colFn>\(0x0\)\}\};"
        )]
        private static partial Regex ShotLightMpOrigRegex();

        [GeneratedRegex(
            @"let\s+\{colors:(?<col>[A-Za-z0-9_$]+),ranges:(?<rng>[A-Za-z0-9_$]+),types:(?<typ>[A-Za-z0-9_$]+)\}=(?<obj>[A-Za-z0-9_$]+),(?<cidx>[A-Za-z0-9_$]+)=(?<lidx>[A-Za-z0-9_$]+)\*0x3,(?<lum>[A-Za-z0-9_$]+)=Math\['max'\]\(\k<col>\[\k<cidx>\],\k<col>\[\k<cidx>\+0x1\],\k<col>\[\k<cidx>\+0x2\]\);"
        )]
        private static partial Regex ShotLightJtOrigRegex();

        [GeneratedRegex(
            @"Math\['max'\]\(Math\['abs'\]\((?<col>[A-Za-z0-9_$]+)\[(?<cidx>[A-Za-z0-9_$]+)\]\),Math\['abs'\]\(\k<col>\[\k<cidx>\+0x1\]\),Math\['abs'\]\(\k<col>\[\k<cidx>\+0x2\]\)\)"
        )]
        private static partial Regex ShotLightJtPatchedRegex();

        [GeneratedRegex(
            @"function\s+(?<fn>[A-Za-z0-9_$]+)\((?<arg1>[A-Za-z0-9_$]+),(?<arg2>[A-Za-z0-9_$]+)\)\{let\s+(?<idx>[A-Za-z0-9_$]+)=\k<arg2>\*0x3;return\s+(?<weights>[A-Za-z0-9_$]+)\[0x0\]\*\k<arg1>\['colors'\]\[\k<idx>\]\+\k<weights>\[0x1\]\*\k<arg1>\['colors'\]\[\k<idx>\+0x1\]\+\k<weights>\[0x2\]\*\k<arg1>\['colors'\]\[\k<idx>\+0x2\];\}"
        )]
        private static partial Regex ShotLightFmOrigRegex();

        [GeneratedRegex(
            @"function\s+(?<fn>[A-Za-z0-9_$]+)\((?<arg1>[A-Za-z0-9_$]+),(?<arg2>[A-Za-z0-9_$]+)\)\{let\s+(?<idx>[A-Za-z0-9_$]+)=\k<arg2>\*0x3;return\s+/\*__TS_SHOT_LIGHT_CORE_V1__\*/Math\['abs'\]\((?<weights>[A-Za-z0-9_$]+)\[0x0\]\*\k<arg1>\['colors'\]\[\k<idx>\]\+\k<weights>\[0x1\]\*\k<arg1>\['colors'\]\[\k<idx>\+0x1\]\+\k<weights>\[0x2\]\*\k<arg1>\['colors'\]\[\k<idx>\+0x2\]\);\}"
        )]
        private static partial Regex ShotLightFmPatchedRegex();

        [GeneratedRegex(
            @"function\s+(?<fn>[A-Za-z0-9_$]+)\((?<tex>[A-Za-z0-9_$]+),(?<blend>[A-Za-z0-9_$]+)=(?<def>[A-Za-z0-9_$]+)\)\{let\s+(?<mat>[A-Za-z0-9_$]+)=new\s+(?<cls>[A-Za-z0-9_$]+)\(\{'map':\k<tex>,'transparent':!!\[\],'depthWrite':!\[\],'blending':\k<blend>,'toneMapped':!\[\]\}\);"
        )]
        private static partial Regex ShotLightSeOrigRegex();

        [GeneratedRegex(
            @"function\s+(?<fn>[A-Za-z0-9_$]+)\((?<tex>[A-Za-z0-9_$]+),(?<blend>[A-Za-z0-9_$]+)=(?<def>[A-Za-z0-9_$]+)\)\{let\s+(?<mat>[A-Za-z0-9_$]+)=new\s+(?<cls>[A-Za-z0-9_$]+)\(\{'map':\k<tex>,'transparent':!!\[\],'depthWrite':!\[\],'side':[A-Za-z0-9_$]+,'forceSinglePass':!!\[\],'blending':\k<blend>,'toneMapped':!\[\]\}\);"
        )]
        private static partial Regex ShotLightFeOrigRegex();

        [GeneratedRegex(
            @"function\s+(?<fn>[A-Za-z0-9_$]+)\((?<tex>[A-Za-z0-9_$]+)\)\{let\s+(?<mat>[A-Za-z0-9_$]+)=(?<ut>[A-Za-z0-9_$]+)\(\k<tex>\);return\s+(?<wrap>[A-Za-z0-9_$]+)\(\k<mat>,\{'flag':'smokyMuzzleAlpha'"
        )]
        private static partial Regex ShotLightSmokyXkOrigRegex();

        public void SyncShotDynamicLighting(string cacheRootPath)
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
                        "Shot Dynamic Lighting sync skipped because ProTanki cache is locked."
                    );
                    RecordAndSavePatchReport(
                        cacheDataDir,
                        [
                            new BundlePatchDiagnostic
                            {
                                FileName = "(shot-lighting)",
                                BundleKind = "Battle/Core",
                                Feature = "ShotLighting",
                                Status = "Failed",
                                Reason = ex.Message,
                            },
                        ],
                        replaceAll: false
                    );
                    return;
                }

                ISettingsService? svc = settingsService
                    ?? App.ServiceProvider?.GetService(typeof(ISettingsService))
                        as ISettingsService;
                AppSettings settings = svc?.Load() ?? new AppSettings();

                string cfgJson = BuildShotLightConfigJson(
                    settings,
                    out bool shouldPatchBattle,
                    out bool shouldPatchCore
                );
                string cfgBlock =
                    $"{ShotLightCfgStartMarker}\n;globalThis['__tsShotLightCfg']={cfgJson};\n{ShotLightCfgEndMarker}";

                string originalsCacheDataDir = GetOriginalsCacheDataDir();

                List<string> battlePaths = GetIndexedBundlePaths(cacheDataDir, e =>
                    e.IsBattleLighting
                );
                List<string> corePaths = GetIndexedBundlePaths(cacheDataDir, e => e.IsCore);

                bool anyModified = false;
                int battleSucceeded = 0;
                List<string> skippedBattleFiles = [];
                List<BundlePatchDiagnostic> diagnostics = [];

                foreach (string battlePath in battlePaths)
                {
                    if (!TryReadZstdBundle(battlePath, out byte[] rawBytes, out string jsText))
                    {
                        continue;
                    }

                    string fileName = Path.GetFileName(battlePath);
                    if (shouldPatchBattle)
                    {
                        string bodyWithoutCfg = RemoveMarkerSpan(
                                jsText,
                                ShotLightCfgStartMarker,
                                ShotLightCfgEndMarker
                            )
                            .TrimEnd('\r', '\n');

                        bool hasExistingPatch = ShotLightBattleMarkerRegex()
                            .IsMatch(bodyWithoutCfg);
                        string sourceBody = bodyWithoutCfg;
                        string fingerprint = string.Empty;
                        List<string> matchedSigs = [];
                        string patchedBody;

                        if (
                            hasExistingPatch
                            && bodyWithoutCfg.Contains(ShotLightBattleMarker, StringComparison.Ordinal)
                        )
                        {
                            patchedBody = bodyWithoutCfg;
                        }
                        else
                        {
                            fingerprint = ComputeBuildFingerprint(sourceBody);
                            if (hasExistingPatch)
                            {
                                sourceBody = RemoveBattleShotLightingPatch(
                                    bodyWithoutCfg,
                                    out bool strippedOk
                                );
                                if (!strippedOk)
                                {
                                    Log.Warning(
                                        "Could not strip existing HTML5 Shot Dynamic Lighting patch in bundle {File}.",
                                        fileName
                                    );
                                    diagnostics.Add(
                                        new BundlePatchDiagnostic
                                        {
                                            FileName = fileName,
                                            BundleKind = "Battle",
                                            Feature = "ShotLighting",
                                            Status = "Skipped",
                                            BuildFingerprint = fingerprint,
                                            Reason = "Existing ShotLighting patch strip failed.",
                                        }
                                    );
                                    continue;
                                }

                                fingerprint = ComputeBuildFingerprint(sourceBody);
                            }

                            List<string> missingSigs = [];
                            patchedBody = ApplyBattleShotLightingPatch(
                                sourceBody,
                                out bool ok,
                                missingSigs,
                                matchedSigs
                            );
                            if (!ok)
                            {
                                skippedBattleFiles.Add(fileName);
                                diagnostics.Add(
                                    new BundlePatchDiagnostic
                                    {
                                        FileName = fileName,
                                        BundleKind = "Battle",
                                        Feature = "ShotLighting",
                                        Status = "Skipped",
                                        BuildFingerprint = fingerprint,
                                        Reason = "ShotLighting battle signatures did not match.",
                                        MissingSignatures = missingSigs,
                                        MatchedHooks = matchedSigs,
                                    }
                                );
                                continue;
                            }
                        }

                        battleSucceeded++;
                        string finalJs = patchedBody + "\n" + cfgBlock;
                        if (string.Equals(jsText, finalJs, StringComparison.Ordinal))
                        {
                            diagnostics.Add(
                                new BundlePatchDiagnostic
                                {
                                    FileName = fileName,
                                    BundleKind = "Battle",
                                    Feature = "ShotLighting",
                                    Status = "AlreadyPatched",
                                    BuildFingerprint = fingerprint,
                                    MatchedHooks = matchedSigs,
                                }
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
                            finalJs,
                            saveBackup: !hasExistingPatch
                                && !HasOtherCustomPatches(
                                    sourceBody,
                                    BundlePatchFlags.ShotLighting
                                ),
                            patchName: "ShotLighting",
                            cleanOriginalJsForFingerprint: sourceBody
                        );
                        anyModified = true;
                        diagnostics.Add(
                            new BundlePatchDiagnostic
                            {
                                FileName = fileName,
                                BundleKind = "Battle",
                                Feature = "ShotLighting",
                                Status = "Patched",
                                BuildFingerprint = fingerprint,
                                MatchedHooks = matchedSigs,
                            }
                        );
                        Log.Information(
                            "Synced HTML5 Shot Dynamic Lighting in Battle bundle {File}.",
                            fileName
                        );
                    }
                    else
                    {
                        bool hasAnyShotLight =
                            ShotLightBattleMarkerRegex().IsMatch(jsText)
                            || jsText.Contains(ShotLightCfgStartMarker, StringComparison.Ordinal);
                        if (!hasAnyShotLight)
                        {
                            continue;
                        }

                        string stripped = RemoveMarkerSpan(
                                jsText,
                                ShotLightCfgStartMarker,
                                ShotLightCfgEndMarker
                            )
                            .TrimEnd('\r', '\n');
                        string cleanForFp = RemoveBattleShotLightingPatch(
                            stripped,
                            out bool batCleanOk
                        );
                        string? expectedFp = batCleanOk
                            ? ComputeBuildFingerprint(cleanForFp)
                            : null;

                        string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                        if (
                            !HasOtherCustomPatches(jsText, BundlePatchFlags.ShotLighting)
                            && File.Exists(backupFile)
                            && TryRestoreCleanOriginalBundle(
                                cacheDataDir,
                                battlePath,
                                fileName,
                                rawBytes.Length,
                                backupFile,
                                expectedBuildFingerprint: expectedFp
                            )
                        )
                        {
                            anyModified = true;
                            Log.Information(
                                "Restored original HTML5 Battle bundle {File} for Shot Dynamic Lighting.",
                                fileName
                            );
                            continue;
                        }

                        bool hasBattleMarker = ShotLightBattleMarkerRegex().IsMatch(stripped);
                        bool ok = true;
                        string reverted = hasBattleMarker
                            ? RemoveBattleShotLightingPatch(stripped, out ok)
                            : stripped;
                        if (!ok)
                        {
                            Log.Warning(
                                "Could not cleanly remove HTML5 Shot Dynamic Lighting patch from {File}.",
                                fileName
                            );
                            continue;
                        }

                        if (!string.Equals(jsText, reverted, StringComparison.Ordinal))
                        {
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
                                "Removed HTML5 Shot Dynamic Lighting patch from Battle bundle {File}.",
                                fileName
                            );
                        }
                    }
                }

                if (skippedBattleFiles.Count > 0)
                {
                    string skippedList = string.Join(", ", skippedBattleFiles);
                    if (battleSucceeded > 0)
                    {
                        Log.Debug(
                            "Skipped legacy/unmatched HTML5 Shot Dynamic Lighting bundle(s): {Files}.",
                            skippedList
                        );
                    }
                    else
                    {
                        Log.Warning(
                            "Could not safely apply HTML5 Shot Dynamic Lighting patch in bundle(s): {Files}.",
                            skippedList
                        );
                    }
                }

                foreach (string corePath in corePaths)
                {
                    if (!TryReadZstdBundle(corePath, out byte[] rawBytes, out string jsText))
                    {
                        continue;
                    }

                    string fileName = Path.GetFileName(corePath);
                    string fingerprint = ComputeBuildFingerprint(jsText);
                    bool hasCorePatch = jsText.Contains(
                        ShotLightCoreMarker,
                        StringComparison.Ordinal
                    );

                    if (shouldPatchCore)
                    {
                        if (hasCorePatch)
                        {
                            diagnostics.Add(
                                new BundlePatchDiagnostic
                                {
                                    FileName = fileName,
                                    BundleKind = "Core",
                                    Feature = "ShotLightingCore",
                                    Status = "AlreadyPatched",
                                    BuildFingerprint = fingerprint,
                                    MatchedHooks = ["ShotLightFm"],
                                }
                            );
                            continue;
                        }

                        List<string> missingCoreSigs = [];
                        string patchedCore = ApplyCoreShotLightingPatch(
                            jsText,
                            out bool ok,
                            missingCoreSigs
                        );
                        if (!ok)
                        {
                            Log.Warning(
                                "Could not safely apply HTML5 Shot Dynamic Lighting Core patch in bundle {File}.",
                                fileName
                            );
                            diagnostics.Add(
                                new BundlePatchDiagnostic
                                {
                                    FileName = fileName,
                                    BundleKind = "Core",
                                    Feature = "ShotLightingCore",
                                    Status = "Skipped",
                                    BuildFingerprint = fingerprint,
                                    Reason = "ShotLighting core signature did not match.",
                                    MissingSignatures = missingCoreSigs,
                                }
                            );
                            continue;
                        }

                        WritePatchedZstdBundle(
                            cacheDataDir,
                            originalsCacheDataDir,
                            corePath,
                            fileName,
                            rawBytes,
                            rawBytes.Length,
                            patchedCore,
                            saveBackup: !HasOtherCustomPatches(
                                jsText,
                                BundlePatchFlags.ShotLighting
                            ),
                            patchName: "ShotLightingCore",
                            cleanOriginalJsForFingerprint: jsText
                        );
                        anyModified = true;
                        diagnostics.Add(
                            new BundlePatchDiagnostic
                            {
                                FileName = fileName,
                                BundleKind = "Core",
                                Feature = "ShotLightingCore",
                                Status = "Patched",
                                BuildFingerprint = fingerprint,
                                MatchedHooks = ["ShotLightFm"],
                            }
                        );
                        Log.Information(
                            "Applied HTML5 Shot Dynamic Lighting Core patch to {File}.",
                            fileName
                        );
                    }
                    else if (hasCorePatch)
                    {
                        string revertedCore = RemoveCoreShotLightingPatch(jsText, out bool ok);
                        string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                        if (
                            !HasOtherCustomPatches(jsText, BundlePatchFlags.ShotLighting)
                            && File.Exists(backupFile)
                            && TryRestoreCleanOriginalBundle(
                                cacheDataDir,
                                corePath,
                                fileName,
                                rawBytes.Length,
                                backupFile,
                                expectedBuildFingerprint: ok
                                    ? ComputeBuildFingerprint(revertedCore)
                                    : null
                            )
                        )
                        {
                            anyModified = true;
                            Log.Information(
                                "Restored original HTML5 Core bundle {File} for Shot Dynamic Lighting.",
                                fileName
                            );
                            continue;
                        }

                        if (!ok)
                        {
                            Log.Warning(
                                "Could not cleanly remove HTML5 Shot Dynamic Lighting Core patch from {File}.",
                                fileName
                            );
                            continue;
                        }

                        WritePatchedZstdBundle(
                            cacheDataDir,
                            originalsCacheDataDir,
                            corePath,
                            fileName,
                            rawBytes,
                            rawBytes.Length,
                            revertedCore,
                            saveBackup: false
                        );
                        anyModified = true;
                        Log.Information(
                            "Removed HTML5 Shot Dynamic Lighting Core patch from {File}.",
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

        internal static string BuildShotLightConfigJson(
            AppSettings settings,
            out bool shouldPatchBattle,
            out bool shouldPatchCore
        )
        {
            bool noGlow = string.Equals(
                settings.ShotDynamicLightingMode,
                "NoGlow",
                StringComparison.OrdinalIgnoreCase
            );

            Dictionary<string, Dictionary<string, int>> map = new(StringComparer.OrdinalIgnoreCase);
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

                Dictionary<string, int> entry = new() { ["p"] = primary };
                if (
                    (!string.IsNullOrWhiteSpace(ov.SecondaryColorHex) || ov.IsSecondaryDark)
                    && ShotLightingColorHelper.TryParseColorInt(
                        ov.SecondaryColorHex,
                        ov.IsSecondaryDark,
                        out int secondary
                    )
                )
                {
                    entry["s"] = secondary;
                }

                map[kind] = entry;
            }

            shouldPatchBattle = noGlow || map.Count > 0;
            shouldPatchCore = shouldPatchBattle;

            return JsonSerializer.Serialize(new { noGlow, map });
        }

        internal static string ApplyBattleShotLightingPatch(
            string jsText,
            out bool ok,
            List<string>? missingSignatures = null,
            List<string>? matchedHooks = null
        )
        {
            ok = false;

            bool matchFr = PatchSignatureProvider.MatchesHook("ShotLighting.FrOrig", jsText, ShotLightFrOrigRegex()).Count == 1;
            bool matchP986 = PatchSignatureProvider.MatchesHook("ShotLighting.P986Orig", jsText, ShotLightP986OrigRegex()).Count == 1;
            bool matchZy = PatchSignatureProvider.MatchesHook("ShotLighting.ZySfxOrig", jsText, ShotLightZySfxOrigRegex()).Count == 1;
            bool matchMp = PatchSignatureProvider.MatchesHook("ShotLighting.MpOrig", jsText, ShotLightMpOrigRegex()).Count == 1;
            bool matchJt = PatchSignatureProvider.MatchesHook("ShotLighting.JtOrig", jsText, ShotLightJtOrigRegex()).Count == 1;
            bool matchSe = PatchSignatureProvider.MatchesHook("ShotLighting.SeOrig", jsText, ShotLightSeOrigRegex()).Count == 1;
            bool matchFe = PatchSignatureProvider.MatchesHook("ShotLighting.FeOrig", jsText, ShotLightFeOrigRegex()).Count == 1;
            bool hasSmokyXk = jsText.Contains("'smokyMuzzleAlpha'", StringComparison.Ordinal);
            bool matchXk = PatchSignatureProvider.MatchesHook("ShotLighting.SmokyXkOrig", jsText, ShotLightSmokyXkOrigRegex()).Count == 1;
            bool matchBk = CountOccurrences(jsText, BkGroundOrig) == 1;
            bool matchWk = CountOccurrences(jsText, WkSpriteOrig) == 1;
            bool matchUvLim = CountOccurrences(jsText, UvLimitOrig) == 1;
            bool matchUvOut = CountOccurrences(jsText, UvOutOrig) == 1;

            if (matchedHooks != null)
            {
                if (matchFr)
                {
                    matchedHooks.Add("ShotLightFr");
                }

                if (matchP986)
                {
                    matchedHooks.Add("ShotLightP986");
                }

                if (matchZy)
                {
                    matchedHooks.Add("ShotLightZySfx");
                }

                if (matchMp)
                {
                    matchedHooks.Add("ShotLightMp");
                }

                if (matchJt)
                {
                    matchedHooks.Add("ShotLightJt");
                }

                if (matchSe)
                {
                    matchedHooks.Add("ShotLightSe");
                }

                if (matchFe)
                {
                    matchedHooks.Add("ShotLightFe");
                }

                if (matchXk)
                {
                    matchedHooks.Add("ShotLightSmokyXk");
                }

                if (matchBk)
                {
                    matchedHooks.Add("BkGround");
                }

                if (matchWk)
                {
                    matchedHooks.Add("WkSprite");
                }

                if (matchUvLim)
                {
                    matchedHooks.Add("UvLimit");
                }

                if (matchUvOut)
                {
                    matchedHooks.Add("UvOut");
                }
            }

            if (
                !matchFr
                || !matchP986
                || !matchZy
                || !matchMp
                || !matchJt
                || !matchSe
                || !matchFe
                || (hasSmokyXk && !matchXk)
                || !matchBk
                || !matchWk
                || !matchUvLim
                || !matchUvOut
            )
            {
                if (missingSignatures != null)
                {
                    if (!matchFr)
                    {
                        missingSignatures.Add("ShotLightFrOrig");
                    }

                    if (!matchP986)
                    {
                        missingSignatures.Add("ShotLightP986Orig");
                    }

                    if (!matchZy)
                    {
                        missingSignatures.Add("ShotLightZySfxOrig");
                    }

                    if (!matchMp)
                    {
                        missingSignatures.Add("ShotLightMpOrig");
                    }

                    if (!matchJt)
                    {
                        missingSignatures.Add("ShotLightJtOrig");
                    }

                    if (!matchSe)
                    {
                        missingSignatures.Add("ShotLightSeOrig");
                    }

                    if (!matchFe)
                    {
                        missingSignatures.Add("ShotLightFeOrig");
                    }

                    if (hasSmokyXk && !matchXk)
                    {
                        missingSignatures.Add("ShotLightSmokyXkOrig");
                    }

                    if (!matchBk)
                    {
                        missingSignatures.Add("BkGroundOrig");
                    }

                    if (!matchWk)
                    {
                        missingSignatures.Add("WkSpriteOrig");
                    }

                    if (!matchUvLim)
                    {
                        missingSignatures.Add("UvLimitOrig");
                    }

                    if (!matchUvOut)
                    {
                        missingSignatures.Add("UvOutOrig");
                    }
                }
                return jsText;
            }

            string result = PatchSignatureProvider.ReplaceFirst(
                "ShotLighting.FrOrig",
                jsText,
                ShotLightFrOrigRegex(),
                m =>
                    $"function {m.Groups["fn"].Value}({m.Groups["arg"].Value}){{if({m.Groups["arg"].Value}<0)return{{'r':-1,'g':-1,'b':-1}};return {m.Groups["ft"].Value}({m.Groups["arg"].Value}>>0x10&0xff,{m.Groups["arg"].Value}>>0x8&0xff,{m.Groups["arg"].Value}&0xff);}}"
            );

            result = PatchSignatureProvider.ReplaceFirst(
                "ShotLighting.ZySfxOrig",
                result,
                ShotLightZySfxOrigRegex(),
                m =>
                    {
                        string dataVar = m.Groups["dataVar"].Value;
                        string kindVar = m.Groups["kindVar"].Value;
                        string loadCall = m.Groups["loadCall"].Value;
                        string injectBefore =
                            $"{ShotLightBcshStart}if({dataVar}&&globalThis['__tsShotLightCfg']?.['map']?.[{kindVar}])"
                            + $"{{{dataVar}=Object['assign']({{}},{dataVar},{{'bcsh':null}});"
                            + $"if({dataVar}['flamethrower']){dataVar}['flamethrower']=Object['assign']({{}},{dataVar}['flamethrower'],{{'colorTransform':[]}});}}"
                            + $"{ShotLightBcshEnd}";
                        string injectAfterLoad =
                            $"{ShotLightSfxDarkStart}['then'](function(__tsS){{"
                            + $"var __tsCfg=__tsS&&globalThis['__tsShotLightCfg']?.['map']?.[{kindVar}];"
                            + $"if(__tsCfg){{"
                            + $"var __tsIsDark=(__tsCfg['p']<0||__tsCfg['s']<0),__tsCol=__tsCfg['p'],__tsSecCol=(__tsCfg['s']>=0?__tsCfg['s']:__tsCol),__tsIsIsida=({kindVar}==='isida');"
                            + $"var __tsRecol=function(__tsT,__tsC){{"
                            + $"if(!__tsT||!__tsT['image']||__tsT['__tsRecolP']===__tsC)return;"
                            + $"var __tsImg=__tsT['__tsOrigImg']||__tsT['image'];"
                            + $"var __tsW0=__tsImg['width']||0,__tsH0=__tsImg['height']||0;"
                            + $"if(__tsW0<=0||__tsH0<=0)return;"
                            + $"__tsT['__tsOrigImg']=__tsImg;"
                            + $"try{{var __tsCv=document['createElement']('canvas');__tsCv['width']=__tsW0;__tsCv['height']=__tsH0;"
                            + $"var __tsCx=__tsCv['getContext']('2d');if(!__tsCx)return;__tsCx['drawImage'](__tsImg,0,0);"
                            + $"var __tsId=__tsCx['getImageData'](0,0,__tsW0,__tsH0),__tsD=__tsId['data'];"
                            + $"var __tsR=(__tsC>>16)&0xff,__tsG=(__tsC>>8)&0xff,__tsB=__tsC&0xff;"
                            + $"for(var __tsI=0;__tsI<__tsD['length'];__tsI+=4){{"
                            + $"var __tsL=Math['max'](__tsD[__tsI],__tsD[__tsI+1],__tsD[__tsI+2])/255;"
                            + $"var __tsMin=Math['min'](__tsD[__tsI],__tsD[__tsI+1],__tsD[__tsI+2])/255;"
                            + $"var __tsWht=__tsMin>0.82?(__tsMin-0.82)/0.18:0;"
                            + $"__tsD[__tsI]=__tsR*__tsL+(255-__tsR*__tsL)*__tsWht;"
                            + $"__tsD[__tsI+1]=__tsG*__tsL+(255-__tsG*__tsL)*__tsWht;"
                            + $"__tsD[__tsI+2]=__tsB*__tsL+(255-__tsB*__tsL)*__tsWht;"
                            + $"}}"
                            + $"__tsCx['putImageData'](__tsId,0,0);"
                            + $"if(__tsT['source']&&__tsT['source']['constructor']){{__tsT['source']=new __tsT['source']['constructor'](__tsCv);}}"
                            + $"__tsT['image']=__tsCv;__tsT['needsUpdate']=true;__tsT['__tsRecolP']=__tsC;"
                            + $"}}catch(__tsE){{}}}};"
                            + $"if(__tsIsIsida&&!__tsIsDark&&__tsS['resources']&&__tsS['resources']['materials']){{"
                            + $"var __tsM=__tsS['resources']['materials'];"
                            + $"if(__tsM['$p2138']&&__tsM['$p2138']['texture']&&(__tsM['$p2138']===__tsM['$p2233']||__tsM['$p2138']['texture']===__tsM['$p2233']?.['texture'])){{var __tsHC=Object['assign']({{}},__tsM['$p2138'],{{'texture':__tsM['$p2138']['texture']['clone']()}});__tsM['$p2138']=__tsHC;__tsM['$p2139']=__tsHC;}}"
                            + $"if(__tsM['$p2233']&&__tsM['$p2233']['texture']&&__tsM['$p5127']&&__tsM['$p2233']['texture']===__tsM['$p5127']['map']){{__tsM['$p2233']=Object['assign']({{}},__tsM['$p2233'],{{'texture':__tsM['$p2233']['texture']['clone']()}});}}"
                            + $"}}"
                            + $"var __tsSeen=new Set(),__tsSkip={{'sfx':1,'runner':1,'platform':1,'context':1,'scene':1,'turret':1,'hull':1,'controller':1,'targeting':1,'callback':1,'lightSources':1,'sounds':1,'warmups':1}},__tsW=function(__tsO,__tsD,__tsInHit,__tsRole){{"
                            + $"if(!__tsO||typeof __tsO!=='object'||__tsD>6||__tsSeen['has'](__tsO))return;"
                            + $"__tsSeen['add'](__tsO);"
                            + $"var __tsRC=__tsRole===1?__tsCol:__tsRole===2?__tsSecCol:__tsRole===3?0xffffff:__tsCol;"
                            + $"if(__tsO['isTexture']){{if(__tsIsDark)__tsO['__tsDarkShot']=true;else if(__tsRole>0&&__tsRC>=0)__tsRecol(__tsO,__tsRC);return;}}"
                            + $"if(__tsO['isMaterial']){{if(__tsIsDark){{if(__tsO['map'])__tsO['map']['__tsDarkShot']=true;if(__tsO['blending']===2){{__tsO['blending']=1;__tsO['needsUpdate']=true;}}if(__tsO['color']&&__tsO['color']['setRGB'])__tsO['color']['setRGB'](0,0,0);}}else if((__tsInHit||__tsRole>0)&&__tsRC>=0&&__tsO['map']){{__tsRecol(__tsO['map'],__tsRC);}}return;}}"
                            + $"for(var __tsK in __tsO){{if(!__tsSkip[__tsK]&&Object['prototype']['hasOwnProperty']['call'](__tsO,__tsK)){{"
                            + $"var __tsNR=__tsRole;"
                            + $"if(__tsIsIsida){{if(__tsK==='damagingRay'||__tsK==='damagingBall'||__tsK==='$p1271'||__tsK==='$p1272')__tsNR=1;else if(__tsK==='healingRay'||__tsK==='healingBall'||__tsK==='$p2138'||__tsK==='$p2139')__tsNR=2;else if(__tsK==='$p2233'||__tsK==='$p5127')__tsNR=3;}}"
                            + $"__tsW(__tsO[__tsK],__tsD+1,__tsInHit||__tsK==='hit',__tsNR);}}}}"
                            + $"}};__tsW(__tsS,0,false,0);}}return __tsS;}}){ShotLightSfxDarkEnd}";
                        return injectBefore + m.Value + injectAfterLoad;
                    }
                );

            result = PatchSignatureProvider.ReplaceFirst(
                "ShotLighting.SeOrig",
                result,
                ShotLightSeOrigRegex(),
                m =>
                    {
                        string tex = m.Groups["tex"].Value;
                        string blend = m.Groups["blend"].Value;
                        string def = m.Groups["def"].Value;
                        string mat = m.Groups["mat"].Value;
                        string inject =
                            $"{ShotLightDarkBlendStart}if({tex}?.['__tsDarkShot']){blend}={def};{ShotLightDarkBlendEnd}";
                        return Regex.Replace(
                            m.Value,
                            $@"\blet\s+{Regex.Escape(mat)}\s*=",
                            match => $"{inject}{match.Value}",
                            RegexOptions.CultureInvariant
                        );
                    }
                );

            result = PatchSignatureProvider.ReplaceFirst(
                "ShotLighting.FeOrig",
                result,
                ShotLightFeOrigRegex(),
                m =>
                    {
                        string tex = m.Groups["tex"].Value;
                        string blend = m.Groups["blend"].Value;
                        string def = m.Groups["def"].Value;
                        string mat = m.Groups["mat"].Value;
                        string inject =
                            $"{ShotLightDarkBlendStart}if({tex}?.['__tsDarkShot']){blend}={def};{ShotLightDarkBlendEnd}";
                        return Regex.Replace(
                            m.Value,
                            $@"\blet\s+{Regex.Escape(mat)}\s*=",
                            match => $"{inject}{match.Value}",
                            RegexOptions.CultureInvariant
                        );
                    }
                );

            if (matchXk)
            {
                result = PatchSignatureProvider.ReplaceFirst(
                    "ShotLighting.SmokyXkOrig",
                    result,
                    ShotLightSmokyXkOrigRegex(),
                    m =>
                        {
                            string mat = m.Groups["mat"].Value;
                            string wrap = m.Groups["wrap"].Value;
                            string inject =
                                $"{ShotLightSmokyXkStart}if(globalThis['__tsShotLightCfg']?.['map']?.['smoky']?.['p']<0){{{mat}['blending']=1;return {mat};}}{ShotLightSmokyXkEnd}";
                            return Regex.Replace(
                                m.Value,
                                $@"\breturn\s+{Regex.Escape(wrap)}\(",
                                match => $"{inject}{match.Value}",
                                RegexOptions.CultureInvariant
                            );
                        }
                    );
            }

            result = PatchSignatureProvider.ReplaceFirst(
                "ShotLighting.P986Orig",
                result,
                ShotLightP986OrigRegex(),
                m =>
                    {
                        string fn = m.Groups["fn"].Value;
                        string kind = m.Groups["kind"].Value;
                        string mod = m.Groups["mod"].Value;
                        string lit = m.Groups["lit"].Value;
                        string eff = m.Groups["eff"].Value;
                        string inject =
                            $"{ShotLightP986Start}{ShotLightBattleMarker}"
                            + $"var __tsC=globalThis['__tsShotLightCfg'];if(__tsC){{if(__tsC['noGlow'])return;"
                            + $"var __tsO=__tsC['map']&&__tsC['map'][{kind}];"
                            + $"if(__tsO){lit}=Object['assign']({{}},{lit},{{'effects':({lit}?.['effects']??[])['map'](function(__tsE){{"
                            + $"if(!__tsE)return __tsE;"
                            + $"var __tsCol=(__tsE['name']==='friendBeam'||__tsE['name']==='friendLoop')&&__tsO['s']!==undefined?__tsO['s']:__tsO['p'];"
                            + $"return __tsCol===undefined?__tsE:Object['assign']({{}},__tsE,{{'records':(__tsE['records']??[])['map'](function(__tsR){{return __tsR?Object['assign']({{}},__tsR,{{'color':__tsCol}}):__tsR;}})}});"
                            + $"}})}});}}{ShotLightP986End}";
                        return $"['{fn}']({kind},{mod},{lit}){{{inject}for(let {eff} of {lit}?.['effects']??[]){{";
                    }
                );

            result = PatchSignatureProvider.ReplaceFirst(
                "ShotLighting.MpOrig",
                result,
                ShotLightMpOrigRegex(),
                m =>
                    {
                        string a = m.Groups["a"].Value;
                        string b = m.Groups["b"].Value;
                        string colFn = m.Groups["colFn"].Value;
                        string origColorProp =
                            $"'color':{{'r':{colFn}(0x10),'g':{colFn}(0x8),'b':{colFn}(0x0)}}";
                        string patchedColorProp =
                            $"'color':{ShotLightMpStart}({a}['color']<0||{b}['color']<0)?{{'r':-1,'g':-1,'b':-1}}:{ShotLightMpEnd}{{'r':{colFn}(0x10),'g':{colFn}(0x8),'b':{colFn}(0x0)}}";
                        return m.Value.Replace(
                            origColorProp,
                            patchedColorProp,
                            StringComparison.Ordinal
                        );
                    }
                );

            result = PatchSignatureProvider.ReplaceFirst(
                "ShotLighting.JtOrig",
                result,
                ShotLightJtOrigRegex(),
                m =>
                    {
                        string col = m.Groups["col"].Value;
                        string cidx = m.Groups["cidx"].Value;
                        string origMax =
                            $"Math['max']({col}[{cidx}],{col}[{cidx}+0x1],{col}[{cidx}+0x2])";
                        string patchedMax =
                            $"Math['max'](Math['abs']({col}[{cidx}]),Math['abs']({col}[{cidx}+0x1]),Math['abs']({col}[{cidx}+0x2]))";
                        return m.Value.Replace(origMax, patchedMax, StringComparison.Ordinal);
                    }
                );

            result = result
                .Replace(BkGroundOrig, BkGroundPatched, StringComparison.Ordinal)
                .Replace(WkSpriteOrig, WkSpritePatched, StringComparison.Ordinal)
                .Replace(UvLimitOrig, UvLimitPatched, StringComparison.Ordinal)
                .Replace(UvOutOrig, UvOutPatched, StringComparison.Ordinal);

            ok = true;
            return result;
        }

        internal static string RemoveBattleShotLightingPatch(string jsText, out bool ok)
        {
            ok = false;
            Match markerMatch = ShotLightBattleMarkerRegex().Match(jsText);
            int ver = markerMatch.Success
                ? (
                    markerMatch.Groups["ver"].Success
                        ? int.Parse(markerMatch.Groups["ver"].Value)
                        : int.MaxValue
                )
                : 0;

            if (
                ShotLightFrPatchedRegex().Matches(jsText).Count != 1
                || !jsText.Contains(ShotLightP986Start, StringComparison.Ordinal)
                || (ver >= 2 && !jsText.Contains(ShotLightBcshStart, StringComparison.Ordinal))
                || (
                    ver >= 3
                    && (
                        !jsText.Contains(ShotLightDarkBlendStart, StringComparison.Ordinal)
                        || !jsText.Contains(ShotLightSfxDarkStart, StringComparison.Ordinal)
                        || (
                            jsText.Contains("'smokyMuzzleAlpha'", StringComparison.Ordinal)
                            && !jsText.Contains(ShotLightSmokyXkStart, StringComparison.Ordinal)
                        )
                    )
                )
                || !jsText.Contains(ShotLightMpStart, StringComparison.Ordinal)
                || ShotLightJtPatchedRegex().Matches(jsText).Count != 1
                || CountOccurrences(jsText, BkGroundPatched) != 1
                || CountOccurrences(jsText, WkSpritePatched) != 1
                || CountOccurrences(jsText, UvLimitPatched) != 1
                || CountOccurrences(jsText, UvOutPatched) != 1
            )
            {
                return jsText;
            }

            string result = RemoveMarkerSpan(
                jsText,
                ShotLightCfgStartMarker,
                ShotLightCfgEndMarker
            );
            result = RemoveMarkerSpan(result, ShotLightP986Start, ShotLightP986End);
            result = RemoveMarkerSpan(result, ShotLightBcshStart, ShotLightBcshEnd);
            result = RemoveMarkerSpan(result, ShotLightSfxDarkStart, ShotLightSfxDarkEnd);
            result = RemoveMarkerSpan(result, ShotLightSmokyXkStart, ShotLightSmokyXkEnd);
            result = RemoveAllMarkerSpans(result, ShotLightDarkBlendStart, ShotLightDarkBlendEnd);
            result = RemoveMarkerSpan(result, ShotLightMpStart, ShotLightMpEnd);

            result = ShotLightFrPatchedRegex()
                .Replace(
                    result,
                    m =>
                        $"function {m.Groups["fn"].Value}({m.Groups["arg"].Value}){{return {m.Groups["ft"].Value}({m.Groups["arg"].Value}>>0x10&0xff,{m.Groups["arg"].Value}>>0x8&0xff,{m.Groups["arg"].Value}&0xff);}}",
                    1
                );

            result = ShotLightJtPatchedRegex()
                .Replace(
                    result,
                    m =>
                    {
                        string col = m.Groups["col"].Value;
                        string cidx = m.Groups["cidx"].Value;
                        return $"Math['max']({col}[{cidx}],{col}[{cidx}+0x1],{col}[{cidx}+0x2])";
                    },
                    1
                );

            result = result
                .Replace(BkGroundPatched, BkGroundOrig, StringComparison.Ordinal)
                .Replace(WkSpritePatched, WkSpriteOrig, StringComparison.Ordinal)
                .Replace(UvLimitPatched, UvLimitOrig, StringComparison.Ordinal)
                .Replace(UvOutPatched, UvOutOrig, StringComparison.Ordinal);

            ok = true;
            return result;
        }

        internal static string ApplyCoreShotLightingPatch(
            string jsText,
            out bool ok,
            List<string>? missingSignatures = null
        )
        {
            ok = false;
            if (PatchSignatureProvider.MatchesHook("ShotLighting.FmOrig", jsText, ShotLightFmOrigRegex()).Count != 1)
            {
                missingSignatures?.Add("ShotLightFmOrig");
                return jsText;
            }

            string result = PatchSignatureProvider.ReplaceFirst(
                "ShotLighting.FmOrig",
                jsText,
                ShotLightFmOrigRegex(),
                m =>
                    $"function {m.Groups["fn"].Value}({m.Groups["arg1"].Value},{m.Groups["arg2"].Value}){{let {m.Groups["idx"].Value}={m.Groups["arg2"].Value}*0x3;return {ShotLightCoreMarker}Math['abs']({m.Groups["weights"].Value}[0x0]*{m.Groups["arg1"].Value}['colors'][{m.Groups["idx"].Value}]+{m.Groups["weights"].Value}[0x1]*{m.Groups["arg1"].Value}['colors'][{m.Groups["idx"].Value}+0x1]+{m.Groups["weights"].Value}[0x2]*{m.Groups["arg1"].Value}['colors'][{m.Groups["idx"].Value}+0x2]);}}"
            );
            ok = true;
            return result;
        }

        internal static string RemoveCoreShotLightingPatch(string jsText, out bool ok)
        {
            ok = false;
            if (ShotLightFmPatchedRegex().Matches(jsText).Count != 1)
            {
                return jsText;
            }

            string result = ShotLightFmPatchedRegex()
                .Replace(
                    jsText,
                    m =>
                        $"function {m.Groups["fn"].Value}({m.Groups["arg1"].Value},{m.Groups["arg2"].Value}){{let {m.Groups["idx"].Value}={m.Groups["arg2"].Value}*0x3;return {m.Groups["weights"].Value}[0x0]*{m.Groups["arg1"].Value}['colors'][{m.Groups["idx"].Value}]+{m.Groups["weights"].Value}[0x1]*{m.Groups["arg1"].Value}['colors'][{m.Groups["idx"].Value}+0x1]+{m.Groups["weights"].Value}[0x2]*{m.Groups["arg1"].Value}['colors'][{m.Groups["idx"].Value}+0x2];}}",
                    1
                );
            ok = true;
            return result;
        }

        private bool TryRestoreCleanOriginalBundle(
            string cacheDataDir,
            string destPath,
            string fileName,
            int currentDiskSize,
            string backupFile,
            string? expectedBuildFingerprint = null
        )
        {
            try
            {
                string originalsCacheDataDir = Path.GetDirectoryName(backupFile)
                    ?? GetOriginalsCacheDataDir();
                return TryRestoreVerifiedBackupAtomic(
                    cacheDataDir,
                    originalsCacheDataDir,
                    destPath,
                    fileName,
                    currentDiskSize,
                    backupFile,
                    out _,
                    backupJs =>
                        !ShotLightBattleMarkerRegex().IsMatch(backupJs)
                        && !backupJs.Contains(ShotLightCoreMarker, StringComparison.Ordinal)
                        && !backupJs.Contains(ShotLightCfgStartMarker, StringComparison.Ordinal)
                        && !backupJs.Contains(ShadersStartMarker, StringComparison.Ordinal)
                        && !backupJs.Contains(SkinAnimStartMarker, StringComparison.Ordinal),
                    expectedBuildFingerprint: expectedBuildFingerprint
                );
            }
            catch
            {
                return false;
            }
        }

        private static string RemoveMarkerSpan(string text, string startMarker, string endMarker)
        {
            int startIdx = text.IndexOf(startMarker, StringComparison.Ordinal);
            if (startIdx < 0)
            {
                return text;
            }

            int endIdx = text.IndexOf(endMarker, startIdx, StringComparison.Ordinal);
            return endIdx < 0
                ? text
                : string.Concat(text.AsSpan(0, startIdx), text.AsSpan(endIdx + endMarker.Length));
        }

        private static string RemoveAllMarkerSpans(
            string text,
            string startMarker,
            string endMarker
        )
        {
            string current = text;
            while (current.Contains(startMarker, StringComparison.Ordinal))
            {
                string next = RemoveMarkerSpan(current, startMarker, endMarker);
                if (ReferenceEquals(next, current) || next.Length == current.Length)
                {
                    break;
                }
                current = next;
            }
            return current;
        }

        private static int CountOccurrences(string haystack, string needle)
        {
            int count = 0;
            int idx = 0;
            while ((idx = haystack.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
            {
                count++;
                idx += needle.Length;
            }
            return count;
        }
    }
}
