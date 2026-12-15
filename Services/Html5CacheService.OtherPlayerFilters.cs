using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Serilog;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string OtherFilterMarker = "/*__TS_OTHER_FILTER__*/";

        [GeneratedRegex(@"/\*__TS_OTHER_FILTER(?:_V\d+)?__\*/")]
        private static partial Regex OtherFilterMarkerRegex();

        private const string OpfCfgStart = "/*__TS_OPF_CFG_S__*/";
        private const string OpfCfgEnd = "/*__TS_OPF_CFG_E__*/";
        private const string OpfSkinStart = "/*__TS_OPF_SKIN_S__*/";
        private const string OpfSkinEnd = "/*__TS_OPF_SKIN_E__*/";
        private const string OpfSkinResStart = "/*__TS_OPF_SKIN_RES_S__*/";
        private const string OpfSkinResEnd = "/*__TS_OPF_SKIN_RES_E__*/";
        private const string OpfSfxStart = "/*__TS_OPF_SFX_S__*/";
        private const string OpfSfxEnd = "/*__TS_OPF_SFX_E__*/";
        private const string OpfCtxStart = "/*__TS_OPF_CTX_S__*/";
        private const string OpfCtxEnd = "/*__TS_OPF_CTX_E__*/";

        // Match Lb.load(tank) -> let parts = tank['parts']; if (parts['$pXXXX'] <= 0x0 || parts['$pYYYY'] <= 0x0) throw new Error('Tank\x20model\x20resources\x20are\x20invalid
        [GeneratedRegex(
            @"async\['load'\]\((?<tank>[A-Za-z0-9_$]+)\)\{let\s+(?<parts>[A-Za-z0-9_$]+)=\k<tank>\['parts'\];if\(\k<parts>\['(?<hullRes>\$p\d+)'\]<=0x0\|\|\k<parts>\['(?<turretRes>\$p\d+)'\]<=0x0\)throw\s+new\s+Error\('Tank\\x20model\\x20resources\\x20are\\x20invalid"
        )]
        private static partial Regex OpfLbLoadRegex();

        // Match let [hullResVar, turretResVar, ...]=await Promise['all']([this['config']['resources']['$pXXXX'](parts['$pYYYY']),this['config']['resources']['$pXXXX'](parts['$pZZZZ']),
        private static readonly Regex _opfLbPromiseAllRegex = new(
            @"let\s+\[(?<hullVar>[A-Za-z0-9_$]+),(?<turretVar>[A-Za-z0-9_$]+),(?<paintVar>[A-Za-z0-9_$]+),(?<deadVar>[A-Za-z0-9_$]+)\]=await\s+Promise\['all'\]\(\[this\['config'\]\['resources'\]\['(?<resGet>\$p\d+)'\]\([^)]+\),this\['config'\]\['resources'\]\['\k<resGet>'\]\([^)]+\),this\['\$p\d+'\]\([^)]+\),.*?\]\);",
            RegexOptions.Compiled
        );

        private static Regex OpfLbPromiseAllRegex() => _opfLbPromiseAllRegex;

        // Match {'hull': parts['$pXXXX'], 'turret': parts['$pYYYY']} inside Lb.load
        [GeneratedRegex(
            @"\{'hull':(?<parts>[A-Za-z0-9_$]+)\['(?<hullId>\$p\d+)'\],'turret':\k<parts>\['(?<turretId>\$p\d+)'\]\}"
        )]
        private static partial Regex OpfLbIdsRegex();

        // Match Oy.$pXXXX(spec, sfx, plat, sig) { let kind = fn(spec['turret']['id']), entry = this['turrets'][kind]; if (!entry?.['model']['$pYYYY'](spec)) return new cls(); sig?.['throwIfAborted']();
        [GeneratedRegex(
            @"async\['(?<fn>\$p\d+)'\]\((?<spec>[A-Za-z0-9_$]+),(?<sfx>[A-Za-z0-9_$]+),(?<plat>[A-Za-z0-9_$]+),(?<sig>[A-Za-z0-9_$]+)\)\{let\s+(?<kind>[A-Za-z0-9_$]+)=[A-Za-z0-9_$]+\(\k<spec>\['turret'\]\['id'\]\),(?<entry>[A-Za-z0-9_$]+)=this\['turrets'\]\[\k<kind>\];if\(!\k<entry>\?\.\['model'\]\['\$p\d+'\]\(\k<spec>\)\)return\s+new\s+[A-Za-z0-9_$]+\(\);\k<sig>\?\.\['throwIfAborted'\]\(\);"
        )]
        private static partial Regex OpfOySfxRegex();

        // Match ,(?<ctx>[A-Za-z0-9_$]+)=(?<expr>[A-Za-z0-9_$]+\([A-Za-z0-9_$]+\(\{\},this\['context'\]\),\{'\$pXXXX':new\s+[A-Za-z0-9_$]+\([^)]+\),'\$pYYYY':[A-Za-z0-9_$]+\}\)),
        private static readonly Regex _opfOyCtxRegex = new(
            @",(?<ctx>[A-Za-z0-9_$]+)=(?<expr>[A-Za-z0-9_$]+\([A-Za-z0-9_$]+\(\{\},this\['context'\]\),\{'\$p\d+':new\s+[A-Za-z0-9_$]+\([^)]+\),'\$p\d+':[A-Za-z0-9_$]+\}\)),",
            RegexOptions.Compiled
        );

        private static Regex OpfOyCtxRegex() => _opfOyCtxRegex;

        [GeneratedRegex(
            @"\['resolvedTextures'\]=new\s+Set\(\);\['resolvedMaterials'\]=new\s+Set\(\);\['(?<setA>\$p\d+)'\]=new\s+Set\(\);\['(?<setB>\$p\d+)'\]=new\s+Set\(\);"
        )]
        private static partial Regex OpfResolvedSetsRegex();

        [GeneratedRegex(
            @"let\s+[A-Za-z0-9_$]+=[A-Za-z0-9_$]+\['(?<ctxMats>\$p\d+)'\],[A-Za-z0-9_$]+=[A-Za-z0-9_$]+\['fireTexture'\]\['resourceId'\]"
        )]
        private static partial Regex OpfCtxMatsRegex();

        [GeneratedRegex(
            @",(?<ctx>[A-Za-z0-9_$]+)=[A-Za-z0-9_$]+\([A-Za-z0-9_$]+\(\{\},this\['context'\]\)"
        )]
        private static partial Regex OpfCtxExprVarRegex();

        [GeneratedRegex(
            @"(?<=/\*__TS_SL_SFX_E__\*/)\?globalThis\['__tsOtherFilterCfg'\]\['wrapCtx'\]\([^)]+\):[^)]+\)/\*__TS_OPF_CTX_E__\*/,[A-Za-z0-9_$]+,[A-Za-z0-9_$]+,[A-Za-z0-9_$]+\)"
        )]
        private static partial Regex OpfCtxTrailingLeftoverRegex();

        [GeneratedRegex(
            @"/\*__TS_OPF_CTX_S__\*/\(globalThis\['__tsOtherFilterCfg'\]\?\.\['maybeWrap'\]\?\?\(\(x\)=>x\)\)\("
        )]
        private static partial Regex OpfCtxStripStartRegex();

        [GeneratedRegex(@",![A-Za-z0-9_$]+\['local'\]\)/\*__TS_OPF_CTX_E__\*/")]
        private static partial Regex OpfCtxStripEndRegex();

        internal static bool ContainsOtherPlayerFilterMarkers(string jsText) =>
            OtherFilterMarkerRegex().IsMatch(jsText)
            || jsText.Contains(OpfCfgStart, StringComparison.Ordinal)
            || jsText.Contains(OpfSkinStart, StringComparison.Ordinal)
            || jsText.Contains(OpfSkinResStart, StringComparison.Ordinal)
            || jsText.Contains(OpfSfxStart, StringComparison.Ordinal)
            || jsText.Contains(OpfCtxStart, StringComparison.Ordinal);

        public void SyncOtherPlayerVisualFilters(string cacheRootPath)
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
                        "OtherPlayerFilters sync skipped because ProTanki cache is locked."
                    );
                    return;
                }

                ISettingsService? svc = settingsService
                    ?? App.ServiceProvider?.GetService(typeof(ISettingsService))
                        as ISettingsService;
                AppSettings settings = svc?.Load() ?? new AppSettings();

                bool hideSkins = settings.HideOtherPlayersSkinsHtml5;
                bool hideShots = settings.HideOtherPlayersShotEffectsHtml5;
                bool shouldEnable = hideSkins || hideShots;

                string originalsCacheDataDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Backups",
                    "Html5",
                    "Originals",
                    "Cache_Data"
                );
                Directory.CreateDirectory(originalsCacheDataDir);

                OpfConfigPayload? cfgPayload = shouldEnable
                    ? BuildOtherPlayerFilterPayload(hideSkins, hideShots)
                    : null;

                bool anyModified = false;
                List<BundlePatchDiagnostic> diagnostics = [];

                foreach (
                    string battlePath in GetIndexedBundlePaths(cacheDataDir, e => e.IsBattleRender)
                )
                {
                    if (!TryReadZstdBundle(battlePath, out byte[] rawBytes, out string jsText))
                    {
                        continue;
                    }

                    string fileName = Path.GetFileName(battlePath);
                    bool hasExisting = ContainsOtherPlayerFilterMarkers(jsText);

                    if (shouldEnable && cfgPayload != null)
                    {
                        string expectedFlags =
                            $"hideSkins:{(hideSkins ? "true" : "false")},hideShots:{(hideShots ? "true" : "false")}";
                        if (
                            hasExisting
                            && jsText.Contains(expectedFlags, StringComparison.Ordinal)
                            && jsText.Contains(OpfSfxStart, StringComparison.Ordinal)
                            && jsText.Contains(cfgPayload.OrigBntJson, StringComparison.Ordinal)
                        )
                        {
                            continue;
                        }

                        string stripped = StripOtherPlayerFilterPatches(jsText);
                        string patched = ApplyOtherPlayerFilterPatches(
                            stripped,
                            cfgPayload,
                            out List<string> matchedHooks,
                            out List<string> missingHooks,
                            out Dictionary<string, string> resolvedSymbols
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
                                Feature = "OtherPlayerFilters",
                                Status = missingHooks.Count == 0 ? "Patched" : "Partial",
                                BuildFingerprint = fingerprint,
                                MatchedHooks = matchedHooks,
                                MissingSignatures = missingHooks,
                                ResolvedSymbols = resolvedSymbols,
                            }
                        );
                        Log.Information(
                            "Applied HTML5 OtherPlayerFilters patch to {File} (hideSkins={HideSkins}, hideShots={HideShots}).",
                            fileName,
                            hideSkins,
                            hideShots
                        );
                    }
                    else if (hasExisting)
                    {
                        string reverted = StripOtherPlayerFilterPatches(jsText);
                        string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                        if (
                            !HasOtherCustomPatches(reverted, BundlePatchFlags.OtherPlayerFilters)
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
                                "Restored original HTML5 Battle bundle {File} for OtherPlayerFilters.",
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
                            "Removed HTML5 OtherPlayerFilters patch from {File}.",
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

        private static string StripOtherPlayerFilterPatches(string jsText)
        {
            string result = RemoveMarkerSection(jsText, OpfCfgStart, OpfCfgEnd);
            result = RemoveMarkerSection(result, OpfSkinStart, OpfSkinEnd);
            result = RemoveMarkerSection(result, OpfSkinResStart, OpfSkinResEnd);
            result = RemoveMarkerSection(result, OpfSfxStart, OpfSfxEnd);

            // Auto-heal if an earlier OpfCtxStart was truncated by ShotLighting's /*__TS_SL_SFX_S__*/
            Match oyForHeal = OpfOySfxRegex().Match(result);
            if (oyForHeal.Success && result.Contains(OpfCtxStart, StringComparison.Ordinal))
            {
                string specVar = oyForHeal.Groups["spec"].Value;
                string sfxVar = oyForHeal.Groups["sfx"].Value;
                string platVar = oyForHeal.Groups["plat"].Value;
                string ctxVar = "_0x42288c";
                Match ctxVarMatch = OpfCtxExprVarRegex()
                    .Match(
                        result[oyForHeal.Index..Math.Min(result.Length, oyForHeal.Index + 2500)]
                    );
                if (ctxVarMatch.Success)
                {
                    ctxVar = ctxVarMatch.Groups["ctx"].Value;
                }

                string sfxVarInBody = "_0x27fbee";
                Match sfxBodyMatch = Regex.Match(
                    result[oyForHeal.Index..Math.Min(result.Length, oyForHeal.Index + 2500)],
                    @"let\s+(?<sb>[A-Za-z0-9_$]+)=" + Regex.Escape(sfxVar) + @"\?"
                );
                if (sfxBodyMatch.Success)
                {
                    sfxVarInBody = sfxBodyMatch.Groups["sb"].Value;
                }

                result = Regex.Replace(
                    result,
                    Regex.Escape(OpfCtxStart)
                        + @"\(\(![A-Za-z0-9_$]+\['local'\][^)]*\)(?=/\*__TS_SL_SFX_S__\*/)",
                    $"{ctxVar},{sfxVarInBody},{platVar},{specVar})"
                );
                result = OpfCtxTrailingLeftoverRegex().Replace(result, string.Empty);
            }

            result = OpfCtxStripStartRegex().Replace(result, string.Empty);
            result = OpfCtxStripEndRegex().Replace(result, string.Empty);
            result = OtherFilterMarkerRegex().Replace(result, string.Empty);
            return result.TrimStart('\r', '\n');
        }

        private static string RemoveMarkerSection(
            string jsText,
            string startMarker,
            string endMarker
        )
        {
            while (true)
            {
                int startIdx = jsText.IndexOf(startMarker, StringComparison.Ordinal);
                if (startIdx < 0)
                {
                    return jsText;
                }

                int endIdx = jsText.IndexOf(
                    endMarker,
                    startIdx + startMarker.Length,
                    StringComparison.Ordinal
                );
                if (endIdx < 0)
                {
                    return jsText;
                }

                jsText = jsText[..startIdx] + jsText[(endIdx + endMarker.Length)..];
            }
        }

        private static string ApplyOtherPlayerFilterPatches(
            string jsText,
            OpfConfigPayload cfgPayload,
            out List<string> matchedHooks,
            out List<string> missingHooks,
            out Dictionary<string, string> resolvedSymbols
        )
        {
            matchedHooks = [];
            missingHooks = [];
            resolvedSymbols = new Dictionary<string, string>(StringComparer.Ordinal);

            string result = jsText;
            string resGetProp = "$p2759";
            string setAProp = "$p4284";
            string setBProp = "$p4286";
            string ctxMatsProp = "$p1504";

            Match setsMatch = OpfResolvedSetsRegex().Match(result);
            if (setsMatch.Success)
            {
                setAProp = setsMatch.Groups["setA"].Value;
                setBProp = setsMatch.Groups["setB"].Value;
                resolvedSymbols["resolvedSetA"] = setAProp;
                resolvedSymbols["resolvedSetB"] = setBProp;
            }

            Match ctxMatsMatch = OpfCtxMatsRegex().Match(result);
            if (ctxMatsMatch.Success)
            {
                ctxMatsProp = ctxMatsMatch.Groups["ctxMats"].Value;
                resolvedSymbols["ctxMats"] = ctxMatsProp;
            }

            Match lbLoadMatch = OpfLbLoadRegex().Match(result);
            if (lbLoadMatch.Success)
            {
                string tankVar = lbLoadMatch.Groups["tank"].Value;
                string partsVar = lbLoadMatch.Groups["parts"].Value;
                string hullResProp = lbLoadMatch.Groups["hullRes"].Value;
                string turretResProp = lbLoadMatch.Groups["turretRes"].Value;

                string hullIdProp = "$p2218";
                string turretIdProp = "$p5616";
                int searchStart = lbLoadMatch.Index;
                int searchLen = Math.Min(1200, result.Length - searchStart);
                Match idsMatch = OpfLbIdsRegex().Match(result, searchStart, searchLen);
                if (idsMatch.Success && idsMatch.Groups["parts"].Value == partsVar)
                {
                    hullIdProp = idsMatch.Groups["hullId"].Value;
                    turretIdProp = idsMatch.Groups["turretId"].Value;
                }

                string skinHook =
                    $"{OpfSkinStart}if(!{tankVar}['local']&&globalThis['__tsOtherFilterCfg']?.['hideSkins']){{"
                    + $"try{{const __tsF=globalThis['__tsOtherFilterCfg'];"
                    + $"if(__tsF['resolve']){{"
                    + $"{partsVar}['{hullResProp}']=__tsF['resolve']({partsVar}['{hullResProp}'],{partsVar}['{hullIdProp}']);"
                    + $"{partsVar}['{turretResProp}']=__tsF['resolve']({partsVar}['{turretResProp}'],{partsVar}['{turretIdProp}']);"
                    + $"}}}}catch(__tsE){{globalThis['__tsOtherFilterCfg']?.['log']?.('warn','skin resolve failed:'+(__tsE?.['stack']||__tsE));}}"
                    + $"}}{OpfSkinEnd}";

                int injectPos =
                    lbLoadMatch.Index + lbLoadMatch.Value.IndexOf("if(", StringComparison.Ordinal);
                result = result.Insert(injectPos, skinHook);
                matchedHooks.Add("OpfLbLoad");

                Match paMatch = OpfLbPromiseAllRegex()
                    .Match(
                        result,
                        lbLoadMatch.Index,
                        Math.Min(1500, result.Length - lbLoadMatch.Index)
                    );
                if (paMatch.Success)
                {
                    resGetProp = paMatch.Groups["resGet"].Value;
                    resolvedSymbols["resGet"] = resGetProp;
                    string hullVar = paMatch.Groups["hullVar"].Value;
                    string turretVar = paMatch.Groups["turretVar"].Value;
                    string resHook =
                        $"{OpfSkinResStart}if(!{tankVar}['local']&&globalThis['__tsOtherFilterCfg']?.['hideSkins']&&globalThis['__tsOtherFilterCfg']?.['getOrig3ds']){{"
                        + $"try{{{hullVar}=await globalThis['__tsOtherFilterCfg']['getOrig3ds']({hullVar},{partsVar}['{hullResProp}']);"
                        + $"{turretVar}=await globalThis['__tsOtherFilterCfg']['getOrig3ds']({turretVar},{partsVar}['{turretResProp}']);}}"
                        + $"catch(__tsE){{globalThis['__tsOtherFilterCfg']?.['log']?.('warn','getOrig3ds failed:'+(__tsE?.['stack']||__tsE));}}"
                        + $"}}{OpfSkinResEnd}";
                    result = result.Insert(paMatch.Index + paMatch.Length, resHook);
                    matchedHooks.Add("OpfLbPromiseAll");
                }
                else
                {
                    missingHooks.Add("OpfLbPromiseAll");
                }
            }
            else
            {
                missingHooks.Add("OpfLbLoad");
            }

            Match oyMatch = OpfOySfxRegex().Match(result);
            if (oyMatch.Success)
            {
                string sfxVar = oyMatch.Groups["sfx"].Value;
                string platVar = oyMatch.Groups["plat"].Value;

                string sfxHook =
                    $"{OpfSfxStart}if(!{platVar}['local']&&globalThis['__tsOtherFilterCfg']?.['hideShots']&&{sfxVar}){{"
                    + $"try{{{sfxVar}=Object['assign']({{}},{sfxVar},{{'bcsh':null,'lighting':null}});"
                    + $"if({sfxVar}['flamethrower']){sfxVar}['flamethrower']=Object['assign']({{}},{sfxVar}['flamethrower'],{{'colorTransform':[]}});}}"
                    + $"catch(__tsE){{globalThis['__tsOtherFilterCfg']?.['log']?.('warn','sfx filter failed:'+(__tsE?.['stack']||__tsE));}}"
                    + $"}}{OpfSfxEnd}";

                int injectPos = oyMatch.Index + oyMatch.Length;
                result = result.Insert(injectPos, sfxHook);
                matchedHooks.Add("OpfOySfx");

                Match ctxMatch = OpfOyCtxRegex()
                    .Match(result, oyMatch.Index, Math.Min(2500, result.Length - oyMatch.Index));
                if (ctxMatch.Success)
                {
                    string ctxVar = ctxMatch.Groups["ctx"].Value;
                    string expr = ctxMatch.Groups["expr"].Value;
                    string replacement =
                        $",{ctxVar}={OpfCtxStart}(globalThis['__tsOtherFilterCfg']?.['maybeWrap']??((x)=>x))({expr},!{platVar}['local']){OpfCtxEnd},";
                    result =
                        result[..ctxMatch.Index]
                        + replacement
                        + result[(ctxMatch.Index + ctxMatch.Length)..];
                    matchedHooks.Add("OpfOyCtx");
                }
                else
                {
                    missingHooks.Add("OpfOyCtx");
                }
            }
            else
            {
                missingHooks.Add("OpfOySfx");
            }

            if (matchedHooks.Count > 0)
            {
                string cfgBlock = BuildOtherPlayerFilterConfigBlock(
                    cfgPayload,
                    resGetProp,
                    setAProp,
                    setBProp,
                    ctxMatsProp
                );
                result = cfgBlock + "\n" + result;
            }

            return result;
        }

        private sealed record OpfConfigPayload(
            bool HideSkins,
            bool HideShots,
            string BaseIdsJson,
            string BaseByKeyJson,
            string SkinMapJson,
            string OrigBntJson
        );

        private static OpfConfigPayload BuildOtherPlayerFilterPayload(
            bool hideSkins,
            bool hideShots
        )
        {
            var (baseIds, baseByKey) = LoadBaseEquipmentLookup();
            Dictionary<string, string> origBntBase64 = LoadOriginalBntBackups(
                baseIds,
                includeSkins: hideSkins,
                includeShots: hideShots
            );

            Dictionary<long, long> skinToBaseMap = new()
            {
                [1844] = 2052, // Viking XT -> Viking M3
                [2158] = 2076, // Firebird XT -> Firebird M3
                [2166] = 2100, // Railgun XT -> Railgun M3
                [15266] = 2422, // Hammer XT -> Hammer M3
                [13366] = 2092, // Isida XT -> Isida M3
                [2198] = 2406, // Thunder XT -> Thunder M3
            };

            return new OpfConfigPayload(
                hideSkins,
                hideShots,
                JsonSerializer.Serialize(baseIds),
                JsonSerializer.Serialize(baseByKey),
                JsonSerializer.Serialize(skinToBaseMap),
                JsonSerializer.Serialize(origBntBase64)
            );
        }

        private static string BuildOtherPlayerFilterConfigBlock(
            OpfConfigPayload payload,
            string resGetProp,
            string setAProp,
            string setBProp,
            string ctxMatsProp
        )
        {
            string baseIdsJson = payload.BaseIdsJson;
            string baseByKeyJson = payload.BaseByKeyJson;
            string skinMapJson = payload.SkinMapJson;
            string origBntJson = payload.OrigBntJson;

            string hideSkinsJs = payload.HideSkins ? "true" : "false";
            string hideShotsJs = payload.HideShots ? "true" : "false";

            string cfgJs =
                "(function(){"
                + $"const baseSet=new Set({baseIdsJson});"
                + $"const byKey={baseByKeyJson};"
                + $"const skinMap={skinMapJson};"
                + $"const origBnt={origBntJson};"
                + "const origResCache=new Map();"
                + "const alias={'flamethrower':'firebird','shotgun':'hammer','machinegun':'vulcan','artillery':'magnum'};"
                + "const plainM0=/^(dictator|hornet|hunter|mammoth|titan|viking|wasp|firebird|freeze|hammer|isida|railgun|ricochet|shaft|smoky|thunder|twins|vulcan|flamethrower|shotgun|machinegun|artillery)_m0$/i;"
                + "const equipRe=/(dictator|hornet|hunter|mammoth|titan|viking|wasp|firebird|freeze|hammer|isida|railgun|ricochet|shaft|smoky|thunder|twins|vulcan|flamethrower|shotgun|machinegun|artillery)/i;"
                + "const tierRe=/(?:^|_)(m[1-3])(?:$|_)/i;"
                + "function resolve(resId,strId){"
                + "const numId=Number(resId);"
                + "if(skinMap[numId]!==undefined)return skinMap[numId];"
                + "if(baseSet.has(numId))return numId;"
                + "if(typeof strId==='string'){"
                + "const s=strId.toLowerCase();"
                + "if(plainM0.test(s))return resId;"
                + "const em=s.match(equipRe);"
                + "if(em){"
                + "const eq=alias[em[1]]||em[1];"
                + "const tm=s.match(tierRe);"
                + "const tier=tm?tm[1]:'m3';"
                + "const mapped=byKey[eq+'_'+tier]||byKey[eq+'_m3'];"
                + "if(mapped!==undefined)return mapped;"
                + "}"
                + "}"
                + "return resId;"
                + "}"
                + "function parseBnt(b64){"
                + "const bin=atob(b64);"
                + "const bytes=new Uint8Array(bin.length);"
                + "for(let i=0;i<bin.length;i++)bytes[i]=bin.charCodeAt(i);"
                + "const dv=new DataView(bytes.buffer);"
                + "const dec=new TextDecoder('utf-8');"
                + "const map=new Map();"
                + "if(bytes.length<8||dv.getUint32(0,true)!==0x544E4231)return map;"
                + "const count=dv.getUint32(4,true);"
                + "let off=8;"
                + "for(let i=0;i<count&&off+8<=bytes.length;i++){"
                + "const nLen=dv.getUint32(off,true);off+=4;"
                + "if(off+nLen+4>bytes.length)break;"
                + "const name=dec.decode(bytes.subarray(off,off+nLen));off+=nLen;"
                + "const dLen=dv.getUint32(off,true);off+=4;"
                + "if(off+dLen>bytes.length)break;"
                + "const data=bytes.subarray(off,off+dLen);off+=dLen;"
                + "map.set(name,data);"
                + "}"
                + "return map;"
                + "}"
                + "function findReloadMethod(proto){"
                + "for(let cur=proto;cur&&cur!==Object.prototype;cur=Object.getPrototypeOf(cur)){"
                + "for(const k of Object.getOwnPropertyNames(cur)){"
                + "if(k==='constructor'||k==='serialize'||k==='unload')continue;"
                + "const desc=Object.getOwnPropertyDescriptor(cur,k);"
                + "if(!desc||typeof desc.value!=='function')continue;"
                + "const fn=desc.value;"
                + "if(fn.length===0){"
                + "const src=String(fn);"
                + "if(src.includes(\"'files'\")||src.includes(\"'tara'\"))return k;"
                + "}"
                + "}"
                + "}"
                + "return null;"
                + "}"
                + "const opfLogSeen=new Set();"
                + "function opfLog(lvl,msg){"
                + "try{if(opfLogSeen.size>=40||opfLogSeen.has(msg))return;opfLogSeen.add(msg);"
                + "const txt='[TS_OPF] '+msg;"
                + "(lvl==='warn'?console.warn:console.log)(txt);"
                + "if(!Array.isArray(globalThis['__tsOpfLogs']))globalThis['__tsOpfLogs']=[];"
                + "if(globalThis['__tsOpfLogs'].length<40)globalThis['__tsOpfLogs'].push({lvl:lvl,msg:txt});"
                + "if(typeof globalThis['__tsReportLog']==='function')globalThis['__tsReportLog'](lvl,txt);"
                + "}catch(_){}"
                + "}"
                + "function safeProxyGet(target,prop,receiver,ov){"
                + "if(ov&&Object.prototype.hasOwnProperty.call(ov,prop)){"
                + "const d=Reflect.getOwnPropertyDescriptor(target,prop);"
                + "if(!d||d.configurable||d.writable)return ov[prop];"
                + "}"
                + "const v=Reflect.get(target,prop,receiver);"
                + "return typeof v==='function'?v.bind(receiver):v;"
                + "}"
                + "async function getOrigRes(res,id){"
                + "const key=String(id);"
                + "const b64=origBnt[key];"
                + "if(!b64||!res){opfLog('log','getOrigRes skip key='+key+' hasB64='+Boolean(b64)+' hasRes='+Boolean(res));return res;}"
                + "if(origResCache.has(key))return origResCache.get(key);"
                + "try{"
                + "const parsed=parseBnt(b64);"
                + "const ov={files:parsed,id:-Math.abs(Number(res['id']??id))-1000000,version:0};"
                + "const proxy=new Proxy(res,{"
                + "get(target,prop,receiver){return safeProxyGet(target,prop,receiver,ov);},"
                + "set(target,prop,value){ov[prop]=value;return true;},"
                + "has(target,prop){return (prop in ov)||(prop in target);}"
                + "});"
                + "const reloadFn=findReloadMethod(Object.getPrototypeOf(res));"
                + "if(reloadFn&&typeof proxy[reloadFn]==='function'){try{await proxy[reloadFn]();}catch(e){opfLog('warn','reload failed '+key+':'+(e?.stack||e));}}"
                + "origResCache.set(key,proxy);"
                + "opfLog('log','getOrigRes ok key='+key+' files='+parsed.size+' reload='+reloadFn);"
                + "return proxy;"
                + "}catch(err){opfLog('warn','getOrigRes failed '+key+':'+(err?.stack||err));return res;}"
                + "}"
                + "const wrappedRes=new WeakMap();"
                + "function wrapResources(realRes){"
                + "if(!realRes)return realRes;"
                + "if(wrappedRes.has(realRes))return wrappedRes.get(realRes);"
                + $"const getFn=async function(id){{const r=await realRes['{resGetProp}'](id);return await getOrigRes(r,id);}};"
                + "const rp=new Proxy(realRes,{"
                + "get(target,prop,receiver){"
                + $"if(prop==='{resGetProp}')return getFn;"
                + "return safeProxyGet(target,prop,receiver,null);"
                + "}"
                + "});"
                + "wrappedRes.set(realRes,rp);"
                + "return rp;"
                + "}"
                + "const wrappedMats=new WeakMap();"
                + "function wrapMaterials(mats){"
                + "if(!mats)return mats;"
                + "if(wrappedMats.has(mats))return wrappedMats.get(mats);"
                + "const ov={textures:new Map(),materials:new Map(),animations:new Map(),models:new Map(),resolvedTextures:new Set(),resolvedMaterials:new Set()};"
                + $"ov['{setAProp}']=new Set();ov['{setBProp}']=new Set();"
                + "if(mats['resources'])ov['resources']=wrapResources(mats['resources']);"
                + "const m=new Proxy(mats,{"
                + "get(target,prop,receiver){return safeProxyGet(target,prop,receiver,ov);},"
                + "set(target,prop,value){ov[prop]=value;return true;},"
                + "has(target,prop){return (prop in ov)||(prop in target);}"
                + "});"
                + "wrappedMats.set(mats,m);"
                + "return m;"
                + "}"
                + "function wrapCtx(ctx){"
                + "if(!ctx||!Object.keys(origBnt).length)return ctx;"
                + "try{"
                + "const c=Object.assign({},ctx);"
                + $"if(c['{ctxMatsProp}'])c['{ctxMatsProp}']=wrapMaterials(c['{ctxMatsProp}']);"
                + "if(c['resources'])c['resources']=wrapResources(c['resources']);"
                + "return c;"
                + "}catch(err){opfLog('warn','wrapCtx failed:'+(err?.stack||err));return ctx;}"
                + "}"
                + "function maybeWrap(ctx,isOther){"
                + "try{return (isOther&&hideShotsFlag)?wrapCtx(ctx):ctx;}catch(err){opfLog('warn','maybeWrap failed:'+(err?.stack||err));return ctx;}"
                + "}"
                + $"const hideShotsFlag={hideShotsJs};"
                + $"opfLog('log','init hideSkins={hideSkinsJs} hideShots={hideShotsJs} origKeys='+Object.keys(origBnt).length);"
                + $"globalThis['__tsOtherFilterCfg']={{hideSkins:{hideSkinsJs},hideShots:{hideShotsJs},resolve:resolve,getOrig3ds:getOrigRes,wrapCtx:wrapCtx,maybeWrap:maybeWrap,log:opfLog}};"
                + "})();";

            return $"{OpfCfgStart}{OtherFilterMarker}\n{cfgJs}\n{OpfCfgEnd}";
        }

        private static Dictionary<string, string> LoadOriginalBntBackups(
            List<long> baseEquipmentIds,
            bool includeSkins,
            bool includeShots
        )
        {
            Dictionary<string, string> result = [];
            string originalsDir = FileHelper.GetSafePath(
                AppDomain.CurrentDomain.BaseDirectory,
                Path.Combine(Constants.BackupsDir, "Html5", Constants.OriginalsDir)
            );
            if (!Directory.Exists(originalsDir))
            {
                return result;
            }

            HashSet<long> targetIds = [];
            if (includeSkins)
            {
                foreach (long id in baseEquipmentIds)
                {
                    targetIds.Add(id);
                }
            }

            if (includeShots)
            {
                HashSet<long> paintIds = LoadKnownPaintResourceIds();
                foreach (string bntFile in Directory.EnumerateFiles(originalsDir, "*.bnt"))
                {
                    string stem = Path.GetFileNameWithoutExtension(bntFile);
                    if (!long.TryParse(stem, out long resId) || paintIds.Contains(resId))
                    {
                        continue;
                    }

                    if (!includeSkins && baseEquipmentIds.Contains(resId))
                    {
                        continue;
                    }

                    try
                    {
                        byte[] bytes = File.ReadAllBytes(bntFile);
                        if (bytes.Length < 8 || bytes.Length > 2 * 1024 * 1024)
                        {
                            continue;
                        }

                        // Only include shot-effect image/tara archives (skip 3DS models if !includeSkins, and skip huge map/prop packs)
                        if (
                            BntContainsEntryPrefix(bytes, "image.")
                            || BntContainsEntryPrefix(bytes, "alpha.")
                        )
                        {
                            targetIds.Add(resId);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(
                            ex,
                            "Failed to inspect backup {Path} for OtherPlayerFilters.",
                            bntFile
                        );
                    }
                }
            }

            foreach (long resId in targetIds)
            {
                string bntPath = Path.Combine(originalsDir, $"{resId}.bnt");
                if (!File.Exists(bntPath))
                {
                    continue;
                }

                try
                {
                    byte[] bytes = File.ReadAllBytes(bntPath);
                    if (bytes.Length >= 8)
                    {
                        result[resId.ToString()] = Convert.ToBase64String(bytes);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to read original 1BNT backup {Path}", bntPath);
                }
            }

            return result;
        }

        private static bool BntContainsEntryPrefix(byte[] bntBytes, string prefix)
        {
            if (bntBytes.Length < 8 || BitConverter.ToUInt32(bntBytes, 0) != 0x544E4231)
            {
                return false;
            }

            uint count = BitConverter.ToUInt32(bntBytes, 4);
            int off = 8;
            for (uint i = 0; i < count && off + 8 <= bntBytes.Length; i++)
            {
                int nLen = BitConverter.ToInt32(bntBytes, off);
                off += 4;
                if (nLen <= 0 || off + nLen + 4 > bntBytes.Length)
                {
                    return false;
                }

                string name = System.Text.Encoding.UTF8.GetString(bntBytes, off, nLen);
                off += nLen;
                int dLen = BitConverter.ToInt32(bntBytes, off);
                off += 4;
                if (dLen < 0 || off + dLen > bntBytes.Length)
                {
                    return false;
                }

                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                off += dLen;
            }

            return false;
        }

        private static HashSet<long> LoadKnownPaintResourceIds()
        {
            HashSet<long> ids = [];
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (
                string fileName in new[]
                {
                    Constants.InGamePaintsJson,
                    Constants.PaintsSkinsJson,
                    Constants.AnimatedPaintsSkinsJson,
                }
            )
            {
                string path = Path.Combine(baseDir, fileName);
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
                    if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    foreach (JsonElement el in doc.RootElement.EnumerateArray())
                    {
                        if (
                            el.TryGetProperty("Targets", out JsonElement targets)
                            && targets.ValueKind == JsonValueKind.Array
                        )
                        {
                            foreach (JsonElement t in targets.EnumerateArray())
                            {
                                if (
                                    Html5ResourceMapper.TryDecodeBase64Target(
                                        t.GetString(),
                                        out Html5ResourceTarget? dec
                                    )
                                    && dec != null
                                )
                                {
                                    ids.Add(dec.ResourceId);
                                }
                            }
                        }
                        if (el.TryGetProperty("Target", out JsonElement singleTarget))
                        {
                            if (
                                Html5ResourceMapper.TryDecodeBase64Target(
                                    singleTarget.GetString(),
                                    out Html5ResourceTarget? dec
                                )
                                && dec != null
                            )
                            {
                                ids.Add(dec.ResourceId);
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore malformed paint manifests
                }
            }

            return ids;
        }

        private static (
            List<long> BaseIds,
            Dictionary<string, long> BaseByKey
        ) LoadBaseEquipmentLookup()
        {
            HashSet<long> baseIds = [];
            Dictionary<string, long> baseByKey = new(StringComparer.OrdinalIgnoreCase);

            string eqPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "equipment_targets.json"
            );
            if (File.Exists(eqPath))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(eqPath));
                    foreach (string category in new[] { "Hulls", "Turrets" })
                    {
                        if (!doc.RootElement.TryGetProperty(category, out JsonElement catEl))
                        {
                            continue;
                        }

                        foreach (JsonProperty itemProp in catEl.EnumerateObject())
                        {
                            string itemKey = itemProp.Name.ToLowerInvariant();
                            foreach (JsonProperty tierProp in itemProp.Value.EnumerateObject())
                            {
                                string tierKey = tierProp.Name.ToLowerInvariant();
                                if (
                                    tierProp.Value.TryGetProperty(
                                        "ResourceId",
                                        out JsonElement ridEl
                                    ) && ridEl.TryGetInt64(out long rid)
                                )
                                {
                                    baseIds.Add(rid);
                                    baseByKey[$"{itemKey}_{tierKey}"] = rid;
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning(
                        ex,
                        "Failed to parse equipment_targets.json for OtherPlayerFilters."
                    );
                }
            }

            if (baseByKey.Count == 0)
            {
                (string Key, long Id)[] fallback =
                [
                    ("dictator_m3", 1746),
                    ("hornet_m3", 1804),
                    ("hunter_m3", 1820),
                    ("mammoth_m3", 1828),
                    ("titan_m3", 1836),
                    ("viking_m3", 2052),
                    ("wasp_m3", 2060),
                    ("firebird_m3", 2076),
                    ("freeze_m3", 2084),
                    ("hammer_m3", 2422),
                    ("isida_m3", 2092),
                    ("railgun_m3", 2100),
                    ("ricochet_m3", 2174),
                    ("shaft_m3", 2182),
                    ("smoky_m3", 2190),
                    ("thunder_m3", 2406),
                    ("twins_m3", 2414),
                    ("vulcan_m3", 2430),
                ];
                foreach ((string key, long id) in fallback)
                {
                    baseIds.Add(id);
                    baseByKey[key] = id;
                }
            }

            return ([.. baseIds], baseByKey);
        }
    }
}
