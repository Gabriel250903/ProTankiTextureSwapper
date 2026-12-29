using System.Text.RegularExpressions;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string BattleSortHookStart = "/*__TS_BS_S__*/";
        private const string BattleSortHookEnd = "/*__TS_BS_E__*/";
        private const string BattleSortOrigStart = "/*__TS_BS_ORIG__*/";
        private const string BattleSortOrigEnd = "/*__TS_BS_ORIG_E__*/";
        private const string BattleInfoHookStart = "/*__TS_BI_S__*/";
        private const string BattleInfoHookEnd = "/*__TS_BI_E__*/";
        private const string BattleInfoOrigStart = "/*__TS_BI_ORIG__*/";
        private const string BattleInfoOrigEnd = "/*__TS_BI_ORIG_E__*/";
        private const string BattleCreateHookStart = "/*__TS_BC_S__*/";
        private const string BattleCreateHookEnd = "/*__TS_BC_E__*/";
        private const string BattleJoinHookStart = "/*__TS_BJ_S__*/";
        private const string BattleJoinHookEnd = "/*__TS_BJ_E__*/";

        [GeneratedRegex(
            @"\['items'\]=(?<compFn>[A-Za-z0-9_$]+)\(\(\)=>(?<expr>[A-Za-z0-9_$]+\(this\['battles'\]\(\)\?\?\[\]\))\);\['selectedId'\]=(?<sigFn>[A-Za-z0-9_$]+)\(\(\)=>this\['selectedBattleId'\]\(\)\);"
        )]
        private static partial Regex BattleSortItemsRegex();

        [GeneratedRegex(
            @"\['row'\]\((?<bVar>[A-Za-z0-9_$]+),[^)]+\)\{let\s+[A-Za-z0-9_$]+=\k<bVar>\['(?<accProp>\$p\d+)'\]\?\?!!\[\],[\s\S]{0,600}?'title':(?<titleWrap>[A-Za-z0-9_$]+)\(\k<bVar>,(?<fmtFn>[A-Za-z0-9_$]+)\(\k<bVar>,this\['lang'\]\['(?<langFn>\$p\d+)'\]\)\)"
        )]
        private static partial Regex BattleSortRowRegex();

        [GeneratedRegex(
            @"(?:return\s+(?<bVar>[A-Za-z0-9_$]+)\['(?<dmProp>\$p\d+)'\]\?\[this\['counter'\]\([^,]+,[^,]+,\k<bVar>\['all'\],\k<bVar>\['(?<dmFullProp>\$p\d+)'\]\)\]:\[this\['counter'\]\([^,]+,[^,]+,\k<bVar>\['(?<redProp>\$p\d+)'\],\k<bVar>\['(?<redFullProp>\$p\d+)'\]\),this\['counter'\]\([^,]+,[^,]+,\k<bVar>\['(?<blueProp>\$p\d+)'\],\k<bVar>\['(?<blueFullProp>\$p\d+)'\]\)\]|if\((?<bVar2>[A-Za-z0-9_$]+)\['(?<dmProp2>\$p\d+)'\]\)return\[this\['counter'\]\([^,]+,[^,]+,\k<bVar2>\['all'\],\k<bVar2>\['(?<dmFullProp2>\$p\d+)'\]\)\];let\s+[A-Za-z0-9_$]+=\[this\['counter'\]\([^,]+,[^,]+,\k<bVar2>\['(?<redProp2>\$p\d+)'\],\k<bVar2>\['(?<redFullProp2>\$p\d+)'\]\),this\['counter'\]\([^,]+,[^,]+,\k<bVar2>\['(?<blueProp2>\$p\d+)'\],\k<bVar2>\['(?<blueFullProp2>\$p\d+)'\]\)\];(?:return\s+\k<bVar2>\['(?<greenProp>\$p\d+)'\]!==void\s+0x0&&[A-Za-z0-9_$]+\['push'\]\(this\['counter'\]\([^,]+,[^,]+,\k<bVar2>\['\k<greenProp>'\],\k<bVar2>\['(?<greenFullProp>\$p\d+)'\]\)\))?)"
        )]
        private static partial Regex BattleSortCounterRegex();

        [GeneratedRegex(
            @"this\['icon'\]\('friendHere','friend',[\s\S]{0,500}?return\s+(?<bVar>[A-Za-z0-9_$]+)\['(?<dmProp>\$p\d+)'\]\?[A-Za-z0-9_$]+\(\k<bVar>\['friends'\]\?\?0x0,[\s\S]{0,80}?\):(?:[A-Za-z0-9_$]+\['\$p\d+'\]!==void\s+0x0\?[A-Za-z0-9_$]+\((?<friendsFn>[A-Za-z0-9_$]+)\(\k<bVar>\),[\s\S]{0,80}?\):)?\([A-Za-z0-9_$]+\(\k<bVar>\['(?<fr1Prop>\$p\d+)'\]\?\?0x0,[\s\S]{0,80}?\),[A-Za-z0-9_$]+\(\k<bVar>\['(?<fr2Prop>\$p\d+)'\]\?\?0x0,"
        )]
        private static partial Regex BattleSortFriendsRegex();

        [GeneratedRegex(
            @"\['data'\]=(?<writableSig>[A-Za-z0-9_$]+)\(null\);\['battle'\]=(?<compFn>[A-Za-z0-9_$]+)\(\(\)=>(?<expr>this\['data'\]\(\)\?\?[A-Za-z0-9_$]+)\);"
        )]
        private static partial Regex BattleInfoBattleRegex();

        [GeneratedRegex(
            @"\['[^']+'\]=(?<writableSig>[A-Za-z0-9_$]+)\((?:null|0x0|0|''|!\[\]|false)\);"
        )]
        private static partial Regex BattleListWritableSigRegex();

        [GeneratedRegex(
            @"this\['icon'\]\([A-Za-z0-9_$]+\(this\['battle'\]\(\)\['(?<modeProp>\$p\d+)'\]\)\)"
        )]
        private static partial Regex BattleInfoModeRegex();

        [GeneratedRegex(@"this\['battle'\]\(\)\['(?<timeLimProp>\$p\d+)'\]!==0x0\?")]
        private static partial Regex BattleInfoTimeLimitRegex();

        [GeneratedRegex(
            @"this\['countdown'\]\['start'\]\([A-Za-z0-9_$]+\['(?<timeLeftProp>\$p\d+)'\]\)"
        )]
        private static partial Regex BattleInfoTimeLeftRegex();

        [GeneratedRegex(
            @"\['(?<joinFn>\$p\d+)'\]\((?<side>[A-Za-z0-9_$]+)\)\{this\['(?<canFn>\$p\d+)'\]\(\k<side>\)&&this\['facade'\]\['play'\]\(\k<side>\);\}"
        )]
        private static partial Regex BattleInfoJoinRegex();

        [GeneratedRegex(
            @"\['mapId'\]=[A-Za-z0-9_$]+\(''\);\['themeName'\]=[A-Za-z0-9_$]+\(''\);\['mode'\]=[A-Za-z0-9_$]+\(0x0\);\['players'\]=[A-Za-z0-9_$]+\(0x0\);\['minutes'\]=[A-Za-z0-9_$]+\([^)]+\);\['(?<rangeProp>\$p\d+)'\]=[A-Za-z0-9_$]+\(\{'min':0x1,'max':0x1\}\);\['pro'\]=[A-Za-z0-9_$]+\(!\[\]\);\['options'\]=[A-Za-z0-9_$]+\([^)]+\);"
        )]
        private static partial Regex BattleCreateFieldsRegex();

        [GeneratedRegex(
            @"\['(?<scoresProp>\$p\d+)'\]=[A-Za-z0-9_$]+\(\{'kills':0x0,'flags':0x0,'points':0x0,'assault':0x0\}\);"
        )]
        private static partial Regex BattleCreateScoresRegex();

        [GeneratedRegex(
            @"\['(?<setMapFn>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{this\['mapId'\]\['set'\]\(\k<a>\);"
        )]
        private static partial Regex BattleCreateSetMapRegex();

        [GeneratedRegex(
            @"\['(?<setThemeFn>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{this\['themeName'\]\['set'\]\(\k<a>\),this\['\$p\d+'\]\(\);\}"
        )]
        private static partial Regex BattleCreateSetThemeRegex();

        [GeneratedRegex(
            @"\['(?<setModeFn>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{this\['mode'\]\['set'\]\(\k<a>\);"
        )]
        private static partial Regex BattleCreateSetModeRegex();

        [GeneratedRegex(
            @"\['(?<setPlayersFn>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{let\s+[A-Za-z0-9_$]+=this\['limit'\]\(\);[A-Za-z0-9_$]+&&this\['players'\]\['set'\]\("
        )]
        private static partial Regex BattleCreateSetPlayersRegex();

        [GeneratedRegex(
            @"\['(?<setScoreFn>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+)\)\{let\s+[A-Za-z0-9_$]+=[A-Za-z0-9_$]+\[this\['mode'\]\(\)\];this\['\$p\d+'\]\['update'\]"
        )]
        private static partial Regex BattleCreateSetScoreRegex();

        [GeneratedRegex(
            @"constructor\(\)\{let\s+(?<el>[A-Za-z0-9_$]+)=this\['host'\]\['nativeElement'\];"
        )]
        private static partial Regex BattleCreateCtorRegex();

        [GeneratedRegex(
            @"'valueChange',function\([A-Za-z0-9_$]+\)\{return\s+[A-Za-z0-9_$]+\['name'\]\['(?<setNameFn>\$p\d+)'\]\([A-Za-z0-9_$]+\);\}\)\('textChanged',function\([A-Za-z0-9_$]+\)\{return\s+[A-Za-z0-9_$]+\['name'\]\['(?<checkNameFn>\$p\d+)'\]"
        )]
        private static partial Regex BattleCreateNameFnsRegex();

        private static string StripMarkerSpan(string jsText, string startMarker, string endMarker)
        {
            string result = jsText;
            int startIdx;
            while ((startIdx = result.IndexOf(startMarker, StringComparison.Ordinal)) >= 0)
            {
                int endIdx = result.IndexOf(endMarker, startIdx, StringComparison.Ordinal);
                if (endIdx < 0)
                {
                    break;
                }

                result = string.Concat(
                    result.AsSpan(0, startIdx),
                    result.AsSpan(endIdx + endMarker.Length)
                );
            }

            return result;
        }

        private static bool ContainsBattleListSortMarkers(string jsText)
        {
            return jsText.Contains(BattleSortHookStart, StringComparison.Ordinal)
                || jsText.Contains(BattleInfoHookStart, StringComparison.Ordinal)
                || jsText.Contains(BattleCreateHookStart, StringComparison.Ordinal)
                || jsText.Contains(BattleJoinHookStart, StringComparison.Ordinal);
        }

        private static string StripBattleListHookMarker(
            string jsText,
            string startMarker,
            string endMarker,
            string origStartMarker,
            string origEndMarker,
            string assignMarker,
            string restoredPrefix
        )
        {
            string result = jsText;
            int startIdx;
            while ((startIdx = result.IndexOf(startMarker, StringComparison.Ordinal)) >= 0)
            {
                int endIdx = result.IndexOf(endMarker, startIdx, StringComparison.Ordinal);
                if (endIdx < 0)
                {
                    break;
                }

                string span = result[(startIdx + startMarker.Length)..endIdx];
                int assignIdx = span.IndexOf(assignMarker, StringComparison.Ordinal);
                int arrowIdx =
                    assignIdx >= 0
                        ? span.IndexOf(
                            "(()=>{",
                            assignIdx + assignMarker.Length,
                            StringComparison.Ordinal
                        )
                        : -1;
                int origStartIdx = span.IndexOf(origStartMarker, StringComparison.Ordinal);
                int origEndIdx =
                    origStartIdx >= 0
                        ? span.IndexOf(
                            origEndMarker,
                            origStartIdx + origStartMarker.Length,
                            StringComparison.Ordinal
                        )
                        : -1;

                if (
                    assignIdx < 0
                    || arrowIdx <= assignIdx + assignMarker.Length
                    || origStartIdx < 0
                    || origEndIdx < 0
                )
                {
                    break;
                }

                string compFn = span[(assignIdx + assignMarker.Length)..arrowIdx];
                string origExpr = span[(origStartIdx + origStartMarker.Length)..origEndIdx];
                string restored = $"{restoredPrefix}{compFn}(()=>{origExpr});";

                result = string.Concat(
                    result.AsSpan(0, startIdx),
                    restored,
                    result.AsSpan(endIdx + endMarker.Length)
                );
            }

            return result;
        }

        private static string StripBattleListSortFromJs(string jsText)
        {
            string result = StripBattleListHookMarker(
                jsText,
                BattleSortHookStart,
                BattleSortHookEnd,
                BattleSortOrigStart,
                BattleSortOrigEnd,
                ";['items']=",
                "['items']="
            );
            result = StripBattleListHookMarker(
                result,
                BattleInfoHookStart,
                BattleInfoHookEnd,
                BattleInfoOrigStart,
                BattleInfoOrigEnd,
                "['battle']=",
                "['battle']="
            );
            result = StripMarkerSpan(result, BattleJoinHookStart, BattleJoinHookEnd);
            return StripMarkerSpan(result, BattleCreateHookStart, BattleCreateHookEnd);
        }

        private static bool TryPatchGarageForBattleListSortHooks(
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

            Match itemsMatch = PatchSignatureProvider.MatchHook("BattleListSort.Items", patchedJs, BattleSortItemsRegex());
            if (!itemsMatch.Success)
            {
                missingSignatures?.Add("BattleSortItems");
                error = "Could not locate app-battle-list items signal in Garage/Lobby bundle.";
                return false;
            }
            matchedHooks?.Add("BattleSortItems");

            int selectedIdOffset = itemsMatch.Value.IndexOf(
                ";['selectedId']=",
                StringComparison.Ordinal
            );
            if (selectedIdOffset < 0)
            {
                missingSignatures?.Add("BattleSortSelectedId");
                error = "Could not locate app-battle-list selectedId boundary.";
                return false;
            }

            string compFn = itemsMatch.Groups["compFn"].Value;
            string expr = itemsMatch.Groups["expr"].Value;
            _ = itemsMatch.Groups["sigFn"].Value;

            int winStart = itemsMatch.Index;
            int winLen = Math.Min(patchedJs.Length - winStart, 8000);
            string blWindow = patchedJs.Substring(winStart, winLen);

            List<string> metaParts = [];
            string? dmProp = null;

            Match rowMatch = PatchSignatureProvider.MatchHook("BattleListSort.Row", blWindow, BattleSortRowRegex());
            if (rowMatch.Success)
            {
                matchedHooks?.Add("BattleSortRow");
                string accProp = rowMatch.Groups["accProp"].Value;
                string titleWrap = rowMatch.Groups["titleWrap"].Value;
                string fmtFn = rowMatch.Groups["fmtFn"].Value;
                string langFn = rowMatch.Groups["langFn"].Value;
                if (resolvedSymbols != null)
                {
                    resolvedSymbols["accProp"] = accProp;
                    resolvedSymbols["langFn"] = langFn;
                }
                metaParts.Add($"acc:'{accProp}'");
                metaParts.Add(
                    $"titleFn:(_b)=>{titleWrap}(_b,{fmtFn}(_b,this['lang']['{langFn}']))"
                );
                metaParts.Add(
                    $"mapFn:(_b)=>{fmtFn}(_b,this['lang']['{langFn}'])"
                );
            }
            else
            {
                missingSignatures?.Add("BattleSortRow");
            }

            Match counterMatch = PatchSignatureProvider.MatchHook("BattleListSort.Counter", blWindow, BattleSortCounterRegex());
            if (counterMatch.Success)
            {
                matchedHooks?.Add("BattleSortCounter");
                dmProp = counterMatch.Groups["dmProp"].Success
                    ? counterMatch.Groups["dmProp"].Value
                    : counterMatch.Groups["dmProp2"].Value;
                string dmFullProp = counterMatch.Groups["dmFullProp"].Success
                    ? counterMatch.Groups["dmFullProp"].Value
                    : counterMatch.Groups["dmFullProp2"].Value;
                string redProp = counterMatch.Groups["redProp"].Success
                    ? counterMatch.Groups["redProp"].Value
                    : counterMatch.Groups["redProp2"].Value;
                string redFullProp = counterMatch.Groups["redFullProp"].Success
                    ? counterMatch.Groups["redFullProp"].Value
                    : counterMatch.Groups["redFullProp2"].Value;
                string blueProp = counterMatch.Groups["blueProp"].Success
                    ? counterMatch.Groups["blueProp"].Value
                    : counterMatch.Groups["blueProp2"].Value;
                string blueFullProp = counterMatch.Groups["blueFullProp"].Success
                    ? counterMatch.Groups["blueFullProp"].Value
                    : counterMatch.Groups["blueFullProp2"].Value;
                if (resolvedSymbols != null)
                {
                    resolvedSymbols["dmProp"] = dmProp;
                    resolvedSymbols["dmFullProp"] = dmFullProp;
                    resolvedSymbols["redProp"] = redProp;
                    resolvedSymbols["redFullProp"] = redFullProp;
                    resolvedSymbols["blueProp"] = blueProp;
                    resolvedSymbols["blueFullProp"] = blueFullProp;
                }
                metaParts.Add($"dm:'{dmProp}'");
                metaParts.Add($"dmFull:'{dmFullProp}'");
                metaParts.Add($"red:'{redProp}'");
                metaParts.Add($"redFull:'{redFullProp}'");
                metaParts.Add($"blue:'{blueProp}'");
                metaParts.Add($"blueFull:'{blueFullProp}'");
                if (counterMatch.Groups["greenProp"].Success && counterMatch.Groups["greenFullProp"].Success)
                {
                    string greenProp = counterMatch.Groups["greenProp"].Value;
                    string greenFullProp = counterMatch.Groups["greenFullProp"].Value;
                    if (resolvedSymbols != null)
                    {
                        resolvedSymbols["greenProp"] = greenProp;
                        resolvedSymbols["greenFullProp"] = greenFullProp;
                    }
                    metaParts.Add($"green:'{greenProp}'");
                    metaParts.Add($"greenFull:'{greenFullProp}'");
                }
            }
            else
            {
                missingSignatures?.Add("BattleSortCounter");
            }

            Match friendsMatch = PatchSignatureProvider.MatchHook("BattleListSort.Friends", blWindow, BattleSortFriendsRegex());
            if (friendsMatch.Success)
            {
                matchedHooks?.Add("BattleSortFriends");
                string frDmProp = friendsMatch.Groups["dmProp"].Value;
                if (dmProp is null)
                {
                    dmProp = frDmProp;
                    metaParts.Add($"dm:'{dmProp}'");
                    resolvedSymbols?["dmProp"] = dmProp;
                }
                string fr1Prop = friendsMatch.Groups["fr1Prop"].Value;
                string fr2Prop = friendsMatch.Groups["fr2Prop"].Value;
                if (resolvedSymbols != null)
                {
                    resolvedSymbols["fr1Prop"] = fr1Prop;
                    resolvedSymbols["fr2Prop"] = fr2Prop;
                }
                metaParts.Add($"fr1:'{fr1Prop}'");
                metaParts.Add($"fr2:'{fr2Prop}'");
                if (friendsMatch.Groups["friendsFn"].Success)
                {
                    string friendsFn = friendsMatch.Groups["friendsFn"].Value;
                    resolvedSymbols?["friendsFn"] = friendsFn;
                    metaParts.Add($"friendsFn:(_b)=>{friendsFn}(_b)");
                }
            }
            else
            {
                missingSignatures?.Add("BattleSortFriends");
            }

            string metaObj = "{" + string.Join(",", metaParts) + "}";
            Match preBiMatch = PatchSignatureProvider.MatchHook("BattleListSort.BattleInfoBattle", patchedJs, BattleInfoBattleRegex());
            string writableSig = preBiMatch.Success
                ? preBiMatch.Groups["writableSig"].Value
                : string.Empty;
            if (string.IsNullOrEmpty(writableSig) || writableSig == compFn)
            {
                Match wsMatch = PatchSignatureProvider.MatchHook("BattleListSort.WritableSig", blWindow, BattleListWritableSigRegex());
                if (wsMatch.Success)
                {
                    writableSig = wsMatch.Groups["writableSig"].Value;
                }
            }
            if (string.IsNullOrEmpty(writableSig) || writableSig == compFn)
            {
                missingSignatures?.Add("BattleSortWritableSignal");
                error = "Could not locate writable signal factory for app-battle-list.";
                return false;
            }
            string wrappedItems =
                $"{BattleSortHookStart}['__tsBlTick']={writableSig}(0);['items']={compFn}(()=>{{window.__tsBattleListCmp=this;this['__tsBlTick']();let __tsOrig={BattleSortOrigStart}{expr}{BattleSortOrigEnd};if(window.__tsAutomation&&window.__tsAutomation.onBattleListUpdate)window.__tsAutomation.onBattleListUpdate(__tsOrig,{metaObj});if(window.__tsAutoEquip&&window.__tsAutoEquip.onBattleListUpdate)window.__tsAutoEquip.onBattleListUpdate(__tsOrig,{metaObj});return window.__tsBattleSort?window.__tsBattleSort.sort(this,__tsOrig,{metaObj}):__tsOrig;}});{BattleSortHookEnd}";

            int replaceLen = selectedIdOffset + 1;
            patchedJs = string.Concat(
                patchedJs.AsSpan(0, itemsMatch.Index),
                wrappedItems,
                patchedJs.AsSpan(itemsMatch.Index + replaceLen)
            );

            Match biMatch = PatchSignatureProvider.MatchHook("BattleListSort.BattleInfoBattle", patchedJs, BattleInfoBattleRegex());
            if (!biMatch.Success)
            {
                missingSignatures?.Add("BattleInfoBattle");
            }
            else
            {
                int biAssignOffset = biMatch.Value.IndexOf(
                    ";['battle']=",
                    StringComparison.Ordinal
                );
                if (biAssignOffset < 0)
                {
                    missingSignatures?.Add("BattleInfoBattleAssign");
                }
                else
                {
                    matchedHooks?.Add("BattleInfoBattle");
                    string biCompFn = biMatch.Groups["compFn"].Value;
                    string biExpr = biMatch.Groups["expr"].Value;

                    int biWinStart = biMatch.Index;
                    int biWinLen = Math.Min(patchedJs.Length - biWinStart, 5000);
                    string biWindow = patchedJs.Substring(biWinStart, biWinLen);

                    List<string> biMetaParts = [];

                    Match biModeMatch = PatchSignatureProvider.MatchHook("BattleListSort.BattleInfoMode", biWindow, BattleInfoModeRegex());
                    if (biModeMatch.Success)
                    {
                        matchedHooks?.Add("BattleInfoMode");
                        string modeProp = biModeMatch.Groups["modeProp"].Value;
                        resolvedSymbols?["modeProp"] = modeProp;
                        biMetaParts.Add($"mode:'{modeProp}'");
                    }
                    else
                    {
                        missingSignatures?.Add("BattleInfoMode");
                    }

                    Match biTimeLimMatch = PatchSignatureProvider.MatchHook("BattleListSort.BattleInfoTimeLimit", biWindow, BattleInfoTimeLimitRegex());
                    if (biTimeLimMatch.Success)
                    {
                        matchedHooks?.Add("BattleInfoTimeLimit");
                        string timeLimProp = biTimeLimMatch.Groups["timeLimProp"].Value;
                        resolvedSymbols?["timeLimProp"] = timeLimProp;
                        biMetaParts.Add($"timeLim:'{timeLimProp}'");
                    }
                    else
                    {
                        missingSignatures?.Add("BattleInfoTimeLimit");
                    }

                    Match biTimeLeftMatch = PatchSignatureProvider.MatchHook("BattleListSort.BattleInfoTimeLeft", biWindow, BattleInfoTimeLeftRegex());
                    if (biTimeLeftMatch.Success)
                    {
                        matchedHooks?.Add("BattleInfoTimeLeft");
                        string timeLeftProp = biTimeLeftMatch.Groups["timeLeftProp"].Value;
                        resolvedSymbols?["timeLeftProp"] = timeLeftProp;
                        biMetaParts.Add($"timeLeft:'{timeLeftProp}'");
                    }
                    else
                    {
                        missingSignatures?.Add("BattleInfoTimeLeft");
                    }

                    string biMetaObj = "{" + string.Join(",", biMetaParts) + "}";
                    string wrappedBattleInfo =
                        $"{BattleInfoHookStart}['battle']={biCompFn}(()=>{{window.__tsBattleInfoCmp=this;if(this['facade'])window.__tsBattleInfoFacade=this['facade'];let __tsB={BattleInfoOrigStart}{biExpr}{BattleInfoOrigEnd};if(window.__tsBattleSort&&window.__tsBattleSort.onBattleInfo)window.__tsBattleSort.onBattleInfo(__tsB,{biMetaObj});if(window.__tsBattleLink&&window.__tsBattleLink.onBattleInfo)window.__tsBattleLink.onBattleInfo(__tsB);if(window.__tsAutomation&&window.__tsAutomation.onBattleInfoUpdate)window.__tsAutomation.onBattleInfoUpdate(__tsB);if(window.__tsAutoEquip&&window.__tsAutoEquip.onBattleInfoUpdate)window.__tsAutoEquip.onBattleInfoUpdate(__tsB,{biMetaObj});return __tsB;}});{BattleInfoHookEnd}";

                    int biBattleStart = biMatch.Index + biAssignOffset + 1;
                    int biBattleLen = biMatch.Length - (biAssignOffset + 1);
                    patchedJs = string.Concat(
                        patchedJs.AsSpan(0, biBattleStart),
                        wrappedBattleInfo,
                        patchedJs.AsSpan(biBattleStart + biBattleLen)
                    );

                    int bjWinStart = biBattleStart;
                    int bjWinLen = Math.Min(patchedJs.Length - bjWinStart, 6000);
                    Match bjMatch = PatchSignatureProvider.MatchHook(
                        "BattleListSort.BattleInfoJoin",
                        patchedJs.Substring(bjWinStart, bjWinLen),
                        BattleInfoJoinRegex()
                    );
                    if (bjMatch.Success)
                    {
                        matchedHooks?.Add("BattleInfoJoin");
                        string joinFn = bjMatch.Groups["joinFn"].Value;
                        string sideVar = bjMatch.Groups["side"].Value;
                        string canFn = bjMatch.Groups["canFn"].Value;
                        if (resolvedSymbols != null)
                        {
                            resolvedSymbols["joinFn"] = joinFn;
                            resolvedSymbols["canJoinFn"] = canFn;
                        }
                        int bjBraceOffset = bjMatch.Value.IndexOf('{');
                        int bjInsertAt = bjWinStart + bjMatch.Index + bjBraceOffset + 1;
                        string joinHook =
                            $"{BattleJoinHookStart}if(window.__tsAutoEquip&&window.__tsAutoEquip.interceptJoin&&window.__tsAutoEquip.interceptJoin(this,{sideVar},()=>this['{canFn}']({sideVar}),()=>this['facade']['play']({sideVar}),{biMetaObj}))return;{BattleJoinHookEnd}";
                        patchedJs = patchedJs.Insert(bjInsertAt, joinHook);
                    }
                    else
                    {
                        missingSignatures?.Add("BattleInfoJoin");
                    }
                }
            }

            TryPatchBattleCreateHooks(
                ref patchedJs,
                missingSignatures,
                matchedHooks,
                resolvedSymbols
            );

            return true;
        }

        private static void TryPatchBattleCreateHooks(
            ref string patchedJs,
            List<string>? missingSignatures,
            List<string>? matchedHooks = null,
            Dictionary<string, string>? resolvedSymbols = null
        )
        {
            Match fieldsMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateFields", patchedJs, BattleCreateFieldsRegex());
            if (!fieldsMatch.Success)
            {
                missingSignatures?.Add("BattleCreateFields");
                return;
            }

            int bcStart = fieldsMatch.Index;
            int bcLen = Math.Min(patchedJs.Length - bcStart, 8000);
            string bcWindow = patchedJs.Substring(bcStart, bcLen);

            Match ctorMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateCtor", bcWindow, BattleCreateCtorRegex());
            if (!ctorMatch.Success)
            {
                missingSignatures?.Add("BattleCreateCtor");
                return;
            }
            matchedHooks?.Add("BattleCreate");

            string rangeProp = fieldsMatch.Groups["rangeProp"].Value;
            resolvedSymbols?["rangeProp"] = rangeProp;
            List<string> bcMeta = [$"range:'{rangeProp}'"];

            Match scoresMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateScores", bcWindow, BattleCreateScoresRegex());
            if (scoresMatch.Success)
            {
                string scoresProp = scoresMatch.Groups["scoresProp"].Value;
                resolvedSymbols?["scoresProp"] = scoresProp;
                bcMeta.Add($"scores:'{scoresProp}'");
            }

            Match mapMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateSetMap", bcWindow, BattleCreateSetMapRegex());
            if (mapMatch.Success)
            {
                string fn = mapMatch.Groups["setMapFn"].Value;
                resolvedSymbols?["setMapFn"] = fn;
                bcMeta.Add($"setMap:'{fn}'");
            }

            Match themeMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateSetTheme", bcWindow, BattleCreateSetThemeRegex());
            if (themeMatch.Success)
            {
                string fn = themeMatch.Groups["setThemeFn"].Value;
                resolvedSymbols?["setThemeFn"] = fn;
                bcMeta.Add($"setTheme:'{fn}'");
            }

            Match modeMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateSetMode", bcWindow, BattleCreateSetModeRegex());
            if (modeMatch.Success)
            {
                string fn = modeMatch.Groups["setModeFn"].Value;
                resolvedSymbols?["setModeFn"] = fn;
                bcMeta.Add($"setMode:'{fn}'");
            }

            Match playersMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateSetPlayers", bcWindow, BattleCreateSetPlayersRegex());
            if (playersMatch.Success)
            {
                string fn = playersMatch.Groups["setPlayersFn"].Value;
                resolvedSymbols?["setPlayersFn"] = fn;
                bcMeta.Add($"setPlayers:'{fn}'");
            }

            Match scoreMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateSetScore", bcWindow, BattleCreateSetScoreRegex());
            if (scoreMatch.Success)
            {
                string fn = scoreMatch.Groups["setScoreFn"].Value;
                resolvedSymbols?["setScoreFn"] = fn;
                bcMeta.Add($"setScore:'{fn}'");
            }

            int tplLen = Math.Min(patchedJs.Length - bcStart, 16000);
            Match nameFnsMatch = PatchSignatureProvider.MatchHook("BattleListSort.CreateNameFns", patchedJs.Substring(bcStart, tplLen), BattleCreateNameFnsRegex());
            if (nameFnsMatch.Success)
            {
                string sn = nameFnsMatch.Groups["setNameFn"].Value;
                string cn = nameFnsMatch.Groups["checkNameFn"].Value;
                if (resolvedSymbols != null)
                {
                    resolvedSymbols["setNameFn"] = sn;
                    resolvedSymbols["checkNameFn"] = cn;
                }
                bcMeta.Add($"setName:'{sn}'");
                bcMeta.Add($"checkName:'{cn}'");
            }

            string bcMetaObj = "{" + string.Join(",", bcMeta) + "}";
            string hook =
                $"{BattleCreateHookStart}window.__tsBattleCreateCmp=this;window.__tsBattlePresets&&window.__tsBattlePresets.attach&&window.__tsBattlePresets.attach(this,{bcMetaObj});{BattleCreateHookEnd}";

            int insertAt = bcStart + ctorMatch.Index + ctorMatch.Length;
            patchedJs = string.Concat(
                patchedJs.AsSpan(0, insertAt),
                hook,
                patchedJs.AsSpan(insertAt)
            );
        }
    }
}
