using Serilog;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string MapAmbientHookStart = "/*__TS_MAP_AMB_S__*/";
        private const string MapAmbientHookEnd = "/*__TS_MAP_AMB_E__*/";

        public static bool IsMapAmbientOverrideEnabled { get; set; } = false;
        public static string MapAmbientMp3Url { get; set; } = string.Empty;

        [GeneratedRegex(
            @"if\(!(?<res>[A-Za-z0-9_$]+)\)throw new Error\('Ambient\\x20sound\\x20resource\\x20'\+[A-Za-z0-9_$]+\+'\\x20is\\x20not\\x20loaded'\);let\s+(?<buf>[A-Za-z0-9_$]+)=await\s+this\['(?<aud>\$p\d+)'\]\['decode'\]\(\k<res>\);(?<gen>[A-Za-z0-9_$]+)===this\['(?<genProp>\$p\d+)'\]&&\(this\['(?<ambProp>\$p\d+)'\]=\k<buf>,this\['(?<startFn>\$p\d+)'\]\(\)\);"
        )]
        private static partial Regex MapAmbientLoadRegex();

        internal static bool HasMapAmbientHooks(string jsText)
        {
            return jsText.Contains(MapAmbientHookStart, StringComparison.Ordinal);
        }

        internal static string StripMapAmbientFromJs(string jsText)
        {
            return RemoveAllMarkerSpans(jsText, MapAmbientHookStart, MapAmbientHookEnd);
        }

        private static bool IsValidMapAmbientUrl(string? url)
        {
            return !string.IsNullOrWhiteSpace(url)
                && Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri)
                && (
                    uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
                    || uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                );
        }

        internal static bool TryPatchBattleBundleForMapAmbient(
            string jsText,
            string? mp3Url,
            out string patchedJs,
            out string? error,
            List<string>? missingSignatures = null,
            List<string>? matchedHooks = null,
            Dictionary<string, string>? resolvedSymbols = null
        )
        {
            patchedJs = jsText;
            error = null;

            string clean = StripMapAmbientFromJs(jsText);
            if (!IsValidMapAmbientUrl(mp3Url))
            {
                patchedJs = clean;
                error = "map_ambient_mp3_url is empty or not a valid http(s) URL.";
                return false;
            }

            Match m = PatchSignatureProvider.MatchHook(
                "MapAmbient.LoadAmbient",
                clean,
                MapAmbientLoadRegex()
            );
            if (!m.Success)
            {
                missingSignatures?.Add("MapAmbient.LoadAmbient");
                error = "Could not locate ambientSound loader in battle render bundle.";
                patchedJs = clean;
                return false;
            }

            matchedHooks?.Add("MapAmbient.LoadAmbient");
            string bufVar = m.Groups["buf"].Value;
            string audProp = m.Groups["aud"].Value;
            string genVar = m.Groups["gen"].Value;
            string genProp = m.Groups["genProp"].Value;
            string ambProp = m.Groups["ambProp"].Value;
            string startFn = m.Groups["startFn"].Value;

            if (resolvedSymbols != null)
            {
                resolvedSymbols["audProp"] = audProp;
                resolvedSymbols["genProp"] = genProp;
                resolvedSymbols["ambProp"] = ambProp;
                resolvedSymbols["startFn"] = startFn;
            }

            string urlLiteral = JsonSerializer.Serialize(mp3Url!.Trim());
            string injection =
                $"{MapAmbientHookStart}"
                + $"try{{"
                + $"const __tsAmbUrl=globalThis['__tsMapAmbUrl']||{urlLiteral};"
                + $"if(__tsAmbUrl){{"
                + $"let __tsAmbBuf=globalThis['__tsMapAmbCache']?.[__tsAmbUrl];"
                + $"if(!__tsAmbBuf){{"
                + $"const __tsAmbResp=await fetch(__tsAmbUrl,{{mode:'cors',cache:'force-cache'}});"
                + $"if(__tsAmbResp['ok']){{"
                + $"const __tsAmbRaw=await __tsAmbResp['arrayBuffer']();"
                + $"const __tsAmbCtx=new OfflineAudioContext(2,1,48000);"
                + $"__tsAmbBuf=await __tsAmbCtx['decodeAudioData'](__tsAmbRaw);"
                + $"(globalThis['__tsMapAmbCache']||(globalThis['__tsMapAmbCache']={{}}))[__tsAmbUrl]=__tsAmbBuf;"
                + $"}}"
                + $"}}"
                + $"if(__tsAmbBuf){bufVar}=__tsAmbBuf;"
                + $"}}"
                + $"}}catch(__tsAmbErr){{console['warn']('[ts-ambient] fallback to default:',__tsAmbErr);}}"
                + $"{MapAmbientHookEnd}";

            int insertAt = m.Value.IndexOf(
                $"{genVar}===this['{genProp}']",
                StringComparison.Ordinal
            );
            if (insertAt < 0)
            {
                error = "Failed to locate ambientSound assignment point.";
                patchedJs = clean;
                return false;
            }

            int absInsert = m.Index + insertAt;
            patchedJs = clean.Insert(absInsert, injection);
            Log.Debug(
                "Patched MapAmbient hook (aud={Aud}, ambProp={Amb}, startFn={Start})",
                audProp,
                ambProp,
                startFn
            );
            return true;
        }

        public void SyncMapAmbient(string cacheRootPath)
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
                        "MapAmbient sync skipped because ProTanki cache is locked."
                    );
                    return;
                }

                string originalsCacheDataDir = GetOriginalsCacheDataDir();
                bool shouldPatch =
                    IsMapAmbientOverrideEnabled && IsValidMapAmbientUrl(MapAmbientMp3Url);
                bool anyModified = false;

                foreach (
                    string bundlePath in GetIndexedBundlePaths(cacheDataDir, e => e.IsBattleRender)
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

                    if (
                        !originalJs.Contains("pickupSoundResource", StringComparison.Ordinal)
                        || !originalJs.Contains("multiplyMatrices", StringComparison.Ordinal)
                    )
                    {
                        continue;
                    }

                    string cleanJs = StripMapAmbientFromJs(originalJs);
                    string workingJs = cleanJs;
                    if (shouldPatch)
                    {
                        if (
                            !TryPatchBattleBundleForMapAmbient(
                                workingJs,
                                MapAmbientMp3Url,
                                out string patched,
                                out string? err
                            )
                        )
                        {
                            Log.Warning(
                                "MapAmbient hook skipped on {File}: {Error}",
                                fileName,
                                err
                            );
                            continue;
                        }
                        workingJs = patched;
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
                        saveBackup: !HasOtherCustomPatches(
                            originalJs,
                            BundlePatchFlags.MapAmbient
                        ),
                        patchName: "MapAmbient",
                        cleanOriginalJsForFingerprint: cleanJs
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
}
