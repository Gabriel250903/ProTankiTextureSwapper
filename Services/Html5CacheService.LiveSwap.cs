using Serilog;
using System.IO;
using System.Text.RegularExpressions;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string LiveSwapStartMarker = "/*__TS_LIVE_SWAP_S__*/";
        private const string LiveSwapEndMarker = "/*__TS_LIVE_SWAP_E__*/";

        [GeneratedRegex(
            @"constructor\((?<a>[A-Za-z0-9_$]+),(?<b>[A-Za-z0-9_$]+),(?<c>[A-Za-z0-9_$]+),(?<d>[A-Za-z0-9_$]+)\)\{this\['loader'\]=\k<a>,this\['registry'\]=\k<b>,"
        )]
        private static partial Regex LiveSwapCoreResSvcRegex();

        [GeneratedRegex(
            @"async\['(?<fn>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{let\s+(?<b>[A-Za-z0-9_$]+)=[A-Za-z0-9_$]+\(\k<a>\);if\(\k<b>===null\)return!\[\];this\['files'\]\['clear'\]\(\);"
        )]
        private static partial Regex LiveSwapCoreTrDeserRegex();

        [GeneratedRegex(
            @"this\['(?<geo>\$p\d+)'\]\['(?<get>\$p\d+)'\]\('geo\|res\|'\+(?<r>[A-Za-z0-9_$]+)\['id'\]\+'\|'\+\k<r>\['version'\]"
        )]
        private static partial Regex LiveSwapCoreTvbGeoRegex();

        [GeneratedRegex(
            @"\['ngAfterViewInit'\]\(\)\{[^}]*?this\['stage'\]=(?<s>[A-Za-z0-9_$]+),this\['tank'\]=new\s+[A-Za-z0-9_$]+\(\k<s>\['root'\][^;]+?,this\['box'\]=new\s+[A-Za-z0-9_$]+\(\k<s>\['root'\][^;]+?,this\['(?<loadBox>\$p\d+)'\]\(\),this\['(?<loadTank>\$p\d+)'\]\(\);\}"
        )]
        private static partial Regex LiveSwapGaragePreviewRegex();

        [GeneratedRegex(@"\['ngOnDestroy'\]\(\)\{this\['rotation'\]\['stop'\]\(\)")]
        private static partial Regex LiveSwapGarageDestroyRegex();

        [GeneratedRegex(
            @"async\['(?<fn>\$p\d+)'\]\((?<tank>[A-Za-z0-9_$]+),(?<sig>[A-Za-z0-9_$]+)\)\{let\s+(?<vis>[A-Za-z0-9_$]+)=await\s+this\['visuals'\]\['load'\]\(\k<tank>\);"
        )]
        private static partial Regex LiveSwapBattleIhLoadRegex();

        [GeneratedRegex(
            @"(?<cls>[A-Za-z0-9_$]+)=class\{constructor\((?<l>[A-Za-z0-9_$]+)\)\{this\['links'\]=\k<l>;\}\['reconcile'\]\((?<list>[A-Za-z0-9_$]+)\)\{let\s+\{entities:"
        )]
        private static partial Regex LiveSwapBattleRosterRegex();

        [GeneratedRegex(
            @"this\['links'\]\['snapshot'\]\['apply'\]\((?<ent>[A-Za-z0-9_$]+),(?<data>[A-Za-z0-9_$]+)\)"
        )]
        private static partial Regex LiveSwapBattleSnapshotApplyRegex();

        [GeneratedRegex(
            @"\['dispose'\]\(\)\{let\s+\{entities:[A-Za-z0-9_$]+,\$p\d+:[A-Za-z0-9_$]+,\$p\d+:[A-Za-z0-9_$]+\}=this\['links'\];"
        )]
        private static partial Regex LiveSwapBattleRosterDisposeRegex();

        [GeneratedRegex(
            @"constructor\((?<r>[A-Za-z0-9_$]+),(?<s>[A-Za-z0-9_$]+)='EffectsMaterialRegistry'\)\{this\['resources'\]=\k<r>,this\['source'\]=\k<s>,"
        )]
        private static partial Regex LiveSwapBattleNnRegex();

        internal static bool ContainsLiveSwapMarkers(string jsText)
        {
            return jsText.Contains(LiveSwapStartMarker, StringComparison.Ordinal);
        }

        internal static string StripLiveSwapHooks(string jsText)
        {
            return RemoveMarkerSection(jsText, LiveSwapStartMarker, LiveSwapEndMarker);
        }

        internal static string PatchCoreBundleForLiveSwap(
            string jsText,
            out List<string> matchedHooks,
            out List<string> missingHooks,
            out Dictionary<string, string> symbols
        )
        {
            matchedHooks = [];
            missingHooks = [];
            symbols = new Dictionary<string, string>(StringComparer.Ordinal);

            string clean = StripLiveSwapHooks(jsText);
            string result = clean;

            string? trDeserFn = null;
            Match trMatch = PatchSignatureProvider.MatchHook("LiveSwap.CoreTrDeser", result, LiveSwapCoreTrDeserRegex());
            if (trMatch.Success)
            {
                trDeserFn = trMatch.Groups["fn"].Value;
                symbols["trDeserFn"] = trDeserFn;
                matchedHooks.Add("CORE_TR_DESER");
            }

            string? geoProp = null;
            string? texProp = null;
            Match geoMatch = PatchSignatureProvider.MatchHook("LiveSwap.CoreTvbGeo", result, LiveSwapCoreTvbGeoRegex());
            if (geoMatch.Success)
            {
                geoProp = geoMatch.Groups["geo"].Value;
                symbols["geoCacheProp"] = geoProp;

                Regex fieldsDisposeRegex = new(
                    @"\['(?<tex>\$p\d+)'\]=new\s+[A-Za-z0-9_$]+\([^;]{1,80}\);\['"
                        + Regex.Escape(geoProp)
                        + @"'\]=new\s+[A-Za-z0-9_$]+\([^;]{1,80}\);[\s\S]{0,120}?\['dispose'\]\(\)\{"
                );
                Match fdMatch = fieldsDisposeRegex.Match(result);
                if (fdMatch.Success)
                {
                    texProp = fdMatch.Groups["tex"].Value;
                    symbols["texCacheProp"] = texProp;

                    int dispEnd = fdMatch.Index + fdMatch.Length;
                    result = result.Insert(
                        dispEnd,
                        $"{LiveSwapStartMarker}globalThis['__tsTankBuilders']?.delete(this),{LiveSwapEndMarker}"
                    );

                    Regex texMethodRegex = new(
                        @"return\s+this\['"
                            + Regex.Escape(texProp)
                            + @"'\]\['\$p\d+'\]\('tex\|'\+"
                    );
                    Match tmMatch = texMethodRegex.Match(result);
                    if (tmMatch.Success)
                    {
                        int retIdx = tmMatch.Index + "return ".Length;
                        string tvbMeta =
                            $"(globalThis['__tsLiveMeta']=Object['assign'](globalThis['__tsLiveMeta']||{{}},{{'geoCacheProp':'{geoProp}','texCacheProp':'{texProp}'}})),";
                        result = result.Insert(
                            retIdx,
                            $"{LiveSwapStartMarker}(globalThis['__tsTankBuilders']=globalThis['__tsTankBuilders']||new Set()).add(this),{tvbMeta}{LiveSwapEndMarker}"
                        );
                        matchedHooks.Add("CORE_TVB_GEO");
                    }
                    else
                    {
                        missingHooks.Add("CORE_TVB_TEX_METHOD");
                    }
                }
                else
                {
                    missingHooks.Add("CORE_TVB_FIELDS");
                }
            }
            else
            {
                missingHooks.Add("CORE_TVB_GEO");
            }

            Match resMatch = PatchSignatureProvider.MatchHook("LiveSwap.CoreResSvc", result, LiveSwapCoreResSvcRegex());
            if (resMatch.Success)
            {
                string metaAssign =
                    $"(globalThis['__tsLiveMeta']=Object['assign'](globalThis['__tsLiveMeta']||{{}},{{"
                    + (trDeserFn != null ? $"'trDeserFn':'{trDeserFn}'," : string.Empty)
                    + (geoProp != null ? $"'geoCacheProp':'{geoProp}'," : string.Empty)
                    + (texProp != null ? $"'texCacheProp':'{texProp}'" : string.Empty)
                    + $"}})),";
                int insertPos = resMatch.Index + resMatch.Length;
                result = result.Insert(
                    insertPos,
                    $"{LiveSwapStartMarker}(globalThis['__tsResService']=this),{metaAssign}{LiveSwapEndMarker}"
                );
                matchedHooks.Add("CORE_RES_SVC");
            }

            return result;
        }

        internal static string PatchCoreBattleBundleForLiveSwap(
            string jsText,
            out List<string> matchedHooks,
            out List<string> missingHooks,
            out Dictionary<string, string> symbols
        )
        {
            matchedHooks = [];
            missingHooks = [];
            symbols = new Dictionary<string, string>(StringComparer.Ordinal);

            string clean = StripLiveSwapHooks(jsText);
            string result = clean;

            string? trDeserFn = null;
            Match trMatch = PatchSignatureProvider.MatchHook("LiveSwap.CoreTrDeser", result, LiveSwapCoreTrDeserRegex());
            if (trMatch.Success)
            {
                trDeserFn = trMatch.Groups["fn"].Value;
                symbols["trDeserFn"] = trDeserFn;
                matchedHooks.Add("CORE_TR_DESER");
            }
            else
            {
                missingHooks.Add("CORE_TR_DESER");
            }

            Match resMatch = PatchSignatureProvider.MatchHook("LiveSwap.CoreResSvc", result, LiveSwapCoreResSvcRegex());
            if (resMatch.Success)
            {
                string metaAssign = trDeserFn != null
                    ? $"(globalThis['__tsLiveMeta']=Object['assign'](globalThis['__tsLiveMeta']||{{}},{{'trDeserFn':'{trDeserFn}'}})),"
                    : string.Empty;
                int insertPos = resMatch.Index + resMatch.Length;
                result = result.Insert(
                    insertPos,
                    $"{LiveSwapStartMarker}(globalThis['__tsResService']=this),{metaAssign}{LiveSwapEndMarker}"
                );
                matchedHooks.Add("CORE_RES_SVC");
            }
            else
            {
                missingHooks.Add("CORE_RES_SVC");
            }

            return result;
        }

        internal static string PatchGarageBundleForLiveSwap(
            string jsText,
            out List<string> matchedHooks,
            out List<string> missingHooks,
            out Dictionary<string, string> symbols
        )
        {
            matchedHooks = [];
            missingHooks = [];
            symbols = new Dictionary<string, string>(StringComparer.Ordinal);

            string clean = StripLiveSwapHooks(jsText);
            string result = clean;

            Match pvMatch = PatchSignatureProvider.MatchHook("LiveSwap.GaragePreview", result, LiveSwapGaragePreviewRegex());
            if (pvMatch.Success)
            {
                string loadBox = pvMatch.Groups["loadBox"].Value;
                string loadTank = pvMatch.Groups["loadTank"].Value;
                symbols["loadBox"] = loadBox;
                symbols["loadTank"] = loadTank;
                int closeBracePos = pvMatch.Index + pvMatch.Length - 1;
                result = result.Insert(
                    closeBracePos,
                    $"{LiveSwapStartMarker}globalThis['__tsGaragePreview']={{cmp:this,loadBox:'{loadBox}',loadTank:'{loadTank}'}};{LiveSwapEndMarker}"
                );
                matchedHooks.Add("GARAGE_PREVIEW");

                Match destroyMatch = PatchSignatureProvider.MatchHook("LiveSwap.GarageDestroy", result, LiveSwapGarageDestroyRegex());
                if (destroyMatch.Success)
                {
                    int openBraceEnd =
                        destroyMatch.Index + "['ngOnDestroy'](){".Length;
                    result = result.Insert(
                        openBraceEnd,
                        $"{LiveSwapStartMarker}if(globalThis['__tsGaragePreview']?.cmp===this)globalThis['__tsGaragePreview']=null;{LiveSwapEndMarker}"
                    );
                }
            }
            else
            {
                missingHooks.Add("GARAGE_PREVIEW");
            }

            return result;
        }

        internal static string PatchBattleBundleForLiveSwap(
            string jsText,
            out List<string> matchedHooks,
            out List<string> missingHooks,
            out Dictionary<string, string> symbols
        )
        {
            matchedHooks = [];
            missingHooks = [];
            symbols = new Dictionary<string, string>(StringComparer.Ordinal);

            string clean = StripLiveSwapHooks(jsText);
            string result = clean;

            Match ihMatch = PatchSignatureProvider.MatchHook("LiveSwap.BattleIhLoad", result, LiveSwapBattleIhLoadRegex());
            if (ihMatch.Success)
            {
                symbols["ihLoadFn"] = ihMatch.Groups["fn"].Value;
                int bracePos =
                    ihMatch.Index + ihMatch.Value.IndexOf('{') + 1;
                result = result.Insert(
                    bracePos,
                    $"{LiveSwapStartMarker}globalThis['__tsBattleTankFactory']=this;{LiveSwapEndMarker}"
                );
                matchedHooks.Add("BATTLE_IH_LOAD");
            }
            else
            {
                missingHooks.Add("BATTLE_IH_LOAD");
            }

            Match rosterMatch = PatchSignatureProvider.MatchHook("LiveSwap.BattleRoster", result, LiveSwapBattleRosterRegex());
            if (rosterMatch.Success)
            {
                int ctorInsert =
                    rosterMatch.Index
                    + rosterMatch.Value.IndexOf("}['reconcile']", StringComparison.Ordinal);
                result = result.Insert(
                    ctorInsert,
                    $"{LiveSwapStartMarker}globalThis['__tsBattleRoster']=this;{LiveSwapEndMarker}"
                );

                result = PatchSignatureProvider.ReplaceAll(
                    "LiveSwap.BattleSnapshotApply",
                    result,
                    LiveSwapBattleSnapshotApplyRegex(),
                    m =>
                        $"{LiveSwapStartMarker}({m.Groups["ent"].Value}['__tsTankData']={m.Groups["data"].Value}),{LiveSwapEndMarker}{m.Value}"
                );

                Match rDispMatch = PatchSignatureProvider.MatchHook("LiveSwap.BattleRosterDispose", result, LiveSwapBattleRosterDisposeRegex());
                if (rDispMatch.Success)
                {
                    int dispBrace = rDispMatch.Index + "['dispose'](){".Length;
                    result = result.Insert(
                        dispBrace,
                        $"{LiveSwapStartMarker}if(globalThis['__tsBattleRoster']===this)globalThis['__tsBattleRoster']=null;{LiveSwapEndMarker}"
                    );
                }

                matchedHooks.Add("BATTLE_ROSTER");
            }
            else
            {
                missingHooks.Add("BATTLE_ROSTER");
            }

            Match nnMatch = PatchSignatureProvider.MatchHook("LiveSwap.BattleNn", result, LiveSwapBattleNnRegex());
            if (nnMatch.Success)
            {
                int insertPos = nnMatch.Index + nnMatch.Length;
                result = result.Insert(
                    insertPos,
                    $"{LiveSwapStartMarker}(globalThis['__tsEffectsRegs']=globalThis['__tsEffectsRegs']||new Set()).add(this),{LiveSwapEndMarker}"
                );
                matchedHooks.Add("BATTLE_NN");
            }
            else
            {
                missingHooks.Add("BATTLE_NN");
            }

            return result;
        }

        private void ApplyLiveSwapHooks(
            string cacheRootPath,
            List<BundlePatchDiagnostic>? diagnostics = null
        )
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
                Log.Warning(ex, "LiveSwap hook skipped because ProTanki cache is locked.");
                return;
            }

            string originalsCacheDataDir = GetOriginalsCacheDataDir();
            bool anyModified = false;

            foreach (
                string bundlePath in GetIndexedBundlePaths(
                    cacheDataDir,
                    e => e.IsCore || e.IsBattleCore || e.IsGarage || e.IsBattleRender
                )
            )
            {
                string fileName = Path.GetFileName(bundlePath);
                if (fileName.Contains('.') || !TryReadZstdBundle(bundlePath, out byte[] rawBytes, out string jsText))
                {
                    continue;
                }

                string bundleKind;
                string patched;
                List<string> matched;
                List<string> missing;
                Dictionary<string, string> symbols;

                if (jsText.Contains("TankPaintMaterial", StringComparison.Ordinal))
                {
                    bundleKind = "Core";
                    patched = PatchCoreBundleForLiveSwap(jsText, out matched, out missing, out symbols);
                }
                else if (
                    LiveSwapCoreResSvcRegex().IsMatch(jsText)
                    || LiveSwapCoreTrDeserRegex().IsMatch(jsText)
                )
                {
                    bundleKind = "CoreBattle";
                    patched = PatchCoreBattleBundleForLiveSwap(jsText, out matched, out missing, out symbols);
                }
                else if (
                    jsText.Contains("app-garage-tank-preview", StringComparison.Ordinal)
                    && jsText.Contains("['ngAfterViewInit']", StringComparison.Ordinal)
                )
                {
                    bundleKind = "Garage";
                    patched = PatchGarageBundleForLiveSwap(jsText, out matched, out missing, out symbols);
                }
                else if (jsText.Contains("EffectsMaterialRegistry", StringComparison.Ordinal))
                {
                    bundleKind = "Battle";
                    patched = PatchBattleBundleForLiveSwap(jsText, out matched, out missing, out symbols);
                }
                else
                {
                    continue;
                }

                if (string.Equals(patched, jsText, StringComparison.Ordinal))
                {
                    continue;
                }

                string clean = StripLiveSwapHooks(jsText);
                WritePatchedZstdBundle(
                    cacheDataDir,
                    originalsCacheDataDir,
                    bundlePath,
                    fileName,
                    rawBytes,
                    rawBytes.Length,
                    patched,
                    saveBackup: !HasOtherCustomPatches(clean, BundlePatchFlags.None),
                    patchName: "LiveSwap",
                    cleanOriginalJsForFingerprint: clean
                );
                anyModified = true;

                diagnostics?.Add(
                    new BundlePatchDiagnostic
                    {
                        FileName = fileName,
                        BundleKind = bundleKind,
                        Feature = "LiveSwap",
                        Status = missing.Count == 0 ? "Patched" : "Partial",
                        BuildFingerprint = ComputeBuildFingerprint(clean),
                        MatchedHooks = matched,
                        MissingSignatures = missing,
                        ResolvedSymbols = symbols,
                    }
                );
                Log.Information(
                    "Applied LiveSwap hooks ({Kind}: {Matched}) to {File}.",
                    bundleKind,
                    string.Join(",", matched),
                    fileName
                );
            }

            if (anyModified)
            {
                ClearCodeCacheJs(rootDir);
                InvalidateCache();
            }
        }

        private void RestoreLiveSwapHooks(string cacheRootPath)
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
            catch
            {
                return;
            }

            string originalsCacheDataDir = GetOriginalsCacheDataDir();
            bool anyModified = false;

            foreach (
                string bundlePath in GetIndexedBundlePaths(
                    cacheDataDir,
                    e => e.IsCore || e.IsBattleCore || e.IsGarage || e.IsBattleRender
                )
            )
            {
                string fileName = Path.GetFileName(bundlePath);
                if (fileName.Contains('.') || !TryReadZstdBundle(bundlePath, out byte[] rawBytes, out string jsText))
                {
                    continue;
                }

                if (!ContainsLiveSwapMarkers(jsText))
                {
                    continue;
                }

                string reverted = StripLiveSwapHooks(jsText);
                string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                if (
                    !HasOtherCustomPatches(reverted, BundlePatchFlags.LiveSwap)
                    && File.Exists(backupFile)
                    && TryRestoreCleanOriginalBundle(
                        cacheDataDir,
                        bundlePath,
                        fileName,
                        rawBytes.Length,
                        backupFile,
                        expectedBuildFingerprint: ComputeBuildFingerprint(reverted)
                    )
                )
                {
                    anyModified = true;
                    continue;
                }

                WritePatchedZstdBundle(
                    cacheDataDir,
                    originalsCacheDataDir,
                    bundlePath,
                    fileName,
                    rawBytes,
                    rawBytes.Length,
                    reverted,
                    saveBackup: false
                );
                anyModified = true;
            }

            if (anyModified)
            {
                ClearCodeCacheJs(rootDir);
                InvalidateCache();
            }
        }
    }
}
