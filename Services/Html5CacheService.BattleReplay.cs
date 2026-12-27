using System.Text.RegularExpressions;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService
    {
        private const string BrDispatchStart = "/*__TS_BR_DSP_S__*/";
        private const string BrDispatchEnd = "/*__TS_BR_DSP_E__*/";
        private const string BrSendStart = "/*__TS_BR_SND_S__*/";
        private const string BrSendEnd = "/*__TS_BR_SND_E__*/";
        private const string BrBattleInitStart = "/*__TS_BR_INI_S__*/";
        private const string BrBattleInitEnd = "/*__TS_BR_INI_E__*/";
        private const string BrStatsSpecStart = "/*__TS_BR_SPC_S__*/";
        private const string BrStatsSpecOrig = "/*__TS_BR_SPC_ORIG__*/";
        private const string BrStatsSpecOrigEnd = "/*__TS_BR_SPC_ORIG_E__*/";
        private const string BrStatsSpecEnd = "/*__TS_BR_SPC_E__*/";
        private const string BrTankLocalStart = "/*__TS_BR_LOC_S__*/";
        private const string BrTankLocalOrig = "/*__TS_BR_LOC_ORIG__*/";
        private const string BrTankLocalOrigEnd = "/*__TS_BR_LOC_ORIG_E__*/";
        private const string BrTankLocalEnd = "/*__TS_BR_LOC_E__*/";
        private const string BrSpeedhackStart = "/*__TS_BR_SPD_S__*/";
        private const string BrSpeedhackEnd = "/*__TS_BR_SPD_E__*/";
        private const string BrLayoutStart = "/*__TS_BR_LAY_S__*/";
        private const string BrLayoutEnd = "/*__TS_BR_LAY_E__*/";

        private const string BrWorldTickStart = "/*__TS_BR_WLD_S__*/";
        private const string BrWorldTickEnd = "/*__TS_BR_WLD_E__*/";
        private const string BrSoundTickStart = "/*__TS_BR_AUD_S__*/";
        private const string BrSoundTickEnd = "/*__TS_BR_AUD_E__*/";
        private const string BrRenderSkipStart = "/*__TS_BR_RND_S__*/";
        private const string BrRenderSkipEnd = "/*__TS_BR_RND_E__*/";
        private const string BrSpectatorBridgeStart = "/*__TS_BR_CAM_S__*/";
        private const string BrSpectatorBridgeEnd = "/*__TS_BR_CAM_E__*/";
        private const string BrEffectClockStart = "/*__TS_BR_ECLK_S__*/";
        private const string BrEffectClockOrig = "/*__TS_BR_ECLK_ORIG__*/";
        private const string BrEffectClockOrigEnd = "/*__TS_BR_ECLK_ORIG_E__*/";
        private const string BrEffectClockEnd = "/*__TS_BR_ECLK_E__*/";
        private const string BrTitleClockStart = "/*__TS_BR_TCLK_S__*/";
        private const string BrTitleClockOrig = "/*__TS_BR_TCLK_ORIG__*/";
        private const string BrTitleClockOrigEnd = "/*__TS_BR_TCLK_ORIG_E__*/";
        private const string BrTitleClockEnd = "/*__TS_BR_TCLK_E__*/";
        private const string BrEffectExpireStart = "/*__TS_BR_EXP_S__*/";
        private const string BrEffectExpireEnd = "/*__TS_BR_EXP_E__*/";
        private const string BrBonusClockStart = "/*__TS_BR_BCLK_S__*/";
        private const string BrBonusClockOrig = "/*__TS_BR_BCLK_ORIG__*/";
        private const string BrBonusClockOrigEnd = "/*__TS_BR_BCLK_ORIG_E__*/";
        private const string BrBonusClockEnd = "/*__TS_BR_BCLK_E__*/";
        private const string BrTitleHealthStart = "/*__TS_BR_HP_S__*/";
        private const string BrTitleHealthEnd = "/*__TS_BR_HP_E__*/";
        private const string BrTitleDtStart = "/*__TS_BR_TDT_S__*/";
        private const string BrTitleDtEnd = "/*__TS_BR_TDT_E__*/";
        private const string BrDeathClockStart = "/*__TS_BR_DCLK_S__*/";
        private const string BrDeathClockOrig = "/*__TS_BR_DCLK_ORIG__*/";
        private const string BrDeathClockOrigEnd = "/*__TS_BR_DCLK_ORIG_E__*/";
        private const string BrDeathClockEnd = "/*__TS_BR_DCLK_E__*/";
        private const string BrReconcileStart = "/*__TS_BR_REC_S__*/";
        private const string BrReconcileEnd = "/*__TS_BR_REC_E__*/";
        private const string BrTickerStart = "/*__TS_BR_TCK_S__*/";
        private const string BrTickerEnd = "/*__TS_BR_TCK_E__*/";

        [GeneratedRegex(@"\['dispatch'\]\((?<id>[A-Za-z0-9_$]+),(?<buf>[A-Za-z0-9_$]+)(?:,[A-Za-z0-9_$]+)?\)\{")]
        private static partial Regex BrDispatchRegex();

        [GeneratedRegex(
            @"let\s+(?<buf>[A-Za-z0-9_$]+)=(?<wr>[A-Za-z0-9_$]+)\['toArrayBuffer'\]\(\);if\(\k<buf>\['length'\]>[A-Za-z0-9_$]+\)throw new Error\('Packet\\x20'\+(?<id>[A-Za-z0-9_$]+)\+'\\x20exceeds\\x20the\\x20size\\x20limit'\);"
        )]
        private static partial Regex BrSendRegex();

        [GeneratedRegex(
            @"\['(?<m>\$p\d+)'\]\((?<a>[A-Za-z0-9_$]+),(?<b>[A-Za-z0-9_$]+),(?<c>[A-Za-z0-9_$]+),(?<d>[A-Za-z0-9_$]+),(?<e>[A-Za-z0-9_$]+)\)\{(?:\/\*__TS_BF_INI_S__\*\/[\s\S]*?\/\*__TS_BF_INI_E__\*\/)?this\['battlefield'\]\['initialized'\]\("
        )]
        private static partial Regex BrBattleInitRegex();

        [GeneratedRegex(
            @"this\['spectator'\]=(?<s>[A-Za-z0-9_$]+),this\['(?<p>\$p\d+)'\]=[A-Za-z0-9_$]+,this\['timeLeft'\]="
        )]
        private static partial Regex BrStatsSpecRegex();

        [GeneratedRegex(
            @"let\s+(?<loc>[A-Za-z0-9_$]+)=(?<t>[A-Za-z0-9_$]+)\['nickname'\]===this\['(?<u>\$p\d+)'\],(?<m>[A-Za-z0-9_$]+)=[A-Za-z0-9_$]+\(\k<t>,\k<loc>,this\['marks'\]\['of'\]\(\k<t>\['nickname'\]\)\);"
        )]
        private static partial Regex BrTankLocalRegex();

        [GeneratedRegex(
            @"\['check'\]\(\)\{let\s+[A-Za-z0-9_$]+=performance\['now'\]\(\),[A-Za-z0-9_$]+=Date\['now'\]\(\),"
        )]
        private static partial Regex BrSpeedhackRegex();

        [GeneratedRegex(
            @"'effectLevel':Math\['max'\]\(0x0,[A-Za-z0-9_$]+\),'(?:\$p\d+|startedAt)':(?<perf>performance\['now'\]\(\))"
        )]
        private static partial Regex BrEffectStartClockRegex();

        [GeneratedRegex(
            @"let\s+[A-Za-z0-9_$]+=(?<perf>performance\['now'\]\(\));for\(let\s+[A-Za-z0-9_$]+\s+of\s+[A-Za-z0-9_$]+\?\?\[\]\)\s*[A-Za-z0-9_$]+\?\.\['userId'\]&&this\['snapshots'\]\['update'\]"
        )]
        private static partial Regex BrEffectsInitClockRegex();

        [GeneratedRegex(@"\['inBattle'\]\(\)\{return this\['origin'\]\(\)===0x3;\}")]
        private static partial Regex BrLayoutRegex();

        [GeneratedRegex(
            @"\['(?<sw>\$p\d+)'\]\((?<o>[A-Za-z0-9_$]+),(?<s>[A-Za-z0-9_$]+)\)\{this\['origin'\]\['set'\]\(\k<o>\),this\['state'\]\['set'\]\(\k<s>\),"
        )]
        private static partial Regex BrLayoutSwitchRegex();

        [GeneratedRegex(
            @"\['(?<m>\$p\d+)'\]=(?<f>[A-Za-z0-9_$]+)=>\{let\s+(?<t>[A-Za-z0-9_$]+)=\k<f>\['(?<p1>\$p\d+)'\]\*0x3e8,(?<dt>[A-Za-z0-9_$]+)=\k<f>\['(?<p2>\$p\d+)'\]\*0x3e8;this\['config'\]\['world'\]\(\)\?\.\['(?<w>\$p\d+)'\]\['(?<fn>\$p\d+)'\]\(this\['(?<now>\$p\d+)'\]\),this\['(?<run>\$p\d+)'\]\(\k<f>\['(?<p3>\$p\d+)'\]\),"
        )]
        private static partial Regex BrQhWorldTickRegex();

        [GeneratedRegex(
            @"\['(?<m>\$p\d+)'\]=(?<f>[A-Za-z0-9_$]+)=>\{let\s+(?<cam>[A-Za-z0-9_$]+)=this\['config'\]\['camera'\]\(\);!\k<cam>\|\|!this\['config'\]\['(?<a1>\$p\d+)'\]\(\)\|\|this\['config'\]\['(?<a2>\$p\d+)'\]\(\)\|\|\(this\['config'\]\['sound'\]\['update'\]\(\k<cam>,\k<f>\['(?<dt>\$p\d+)'\]\*0x3e8\),"
        )]
        private static partial Regex BrQhSoundTickRegex();

        [GeneratedRegex(
            @"\['(?<m>\$p\d+)'\]=(?<f>[A-Za-z0-9_$]+)=>\{let\s+\{render:(?<r>[A-Za-z0-9_$]+)\}=this\['config'\];this\['config'\]\['(?<a1>\$p\d+)'\]\(\)\?\(?\k<r>\['renderFrame'\]\(\k<f>\['(?<dt>\$p\d+)'\](?:,[^(),]+)*\)(?:,[^:]+)?\)?:\k<r>\['clearFrame'\]\(\),\k<r>\['sampleStats'\]\(\);\};"
        )]
        private static partial Regex BrQhRenderFrameRegex();

        [GeneratedRegex(
            @"this\['(?<sub>\$p\d+)'\]=this\['deps'\]\['battlefield'\]\['(?<ev>\$p\d+)'\]\((?<u>[A-Za-z0-9_$]+)=>this\['(?<w>\$p\d+)'\]\?\.\['spectator'\]\['focusUser'\]\(\k<u>\)\)"
        )]
        private static partial Regex BrSpectatorBridgeRegex();

        [GeneratedRegex(@"this\['blinker'\]\['init'\]\((?<perf>performance\['now'\]\(\))\)")]
        private static partial Regex BrGbHideClockRegex();

        [GeneratedRegex(
            @"this\['effects'\]\['set'\]\([A-Za-z0-9_$]+,(?<perf>performance\['now'\]\(\))\)"
        )]
        private static partial Regex BrTbSetEffectsClockRegex();

        [GeneratedRegex(
            @"\['\$p\d+'\]=(?<perf>performance\['now'\]\(\));\['\$p\d+'\]=0x0;\['\$p\d+'\]=!\[\];\['\$p\d+'\]=!\[\];\['disposed'\]=!\[\];"
        )]
        private static partial Regex BrTbCtorClockRegex();

        [GeneratedRegex(
            @"this\['effects'\]\['update'\]\((?<perf>performance\['now'\]\(\)),0x0,this\['width'\]\)"
        )]
        private static partial Regex BrTbRedrawClockRegex();

        [GeneratedRegex(
            @"return\s+this\['(?<end>\$p\d+)'\]===[A-Za-z0-9_$]+&&this\['effectLevel'\]===[A-Za-z0-9_$]+&&this\['(?<inf>\$p\d+)'\]===[A-Za-z0-9_$]+&&this\['phase'\]!=='hidden'&&!this\['(?<hid>\$p\d+)'\]\?!\[\]:"
        )]
        private static partial Regex BrGbPropsRegex();

        [GeneratedRegex(
            @"\['update'\]\((?<now>[A-Za-z0-9_$]+),(?<dt>[A-Za-z0-9_$]+),(?<ctx>[A-Za-z0-9_$]+)\)\{if\(this\['phase'\]==='hidden'\)return!\[\];"
        )]
        private static partial Regex BrGbUpdateRegex();

        [GeneratedRegex(
            @"\['\$p\d+'\]\((?<arg>[A-Za-z0-9_$]+)\)\{let (?<now>[A-Za-z0-9_$]+)=(?<perf>performance\['now'\]\(\)),(?<dt>[A-Za-z0-9_$]+)=\(\k<now>-this\['(?<last>\$p\d+)'\]\)\/0x3e8;this\['\k<last>'\]=\k<now>,this\['motion'\]\?\.\['step'\]\(Math\['min'\]\(\k<arg>,\k<dt>\)\);\}"
        )]
        private static partial Regex BrFuStepRegex();

        [GeneratedRegex(
            @"\['(?<ref>\$p\d+)'\]\(\)\{for\(let (?<t>[A-Za-z0-9_$]+) of this\['links'\]\['entities'\]\['values'\]\(\)\)\k<t>\['\$p\d+'\]\['setConfiguration'\]\(this\['(?<cfg>\$p\d+)'\]\(\k<t>\)\);\}"
        )]
        private static partial Regex BrGcRefreshRegex();

        [GeneratedRegex(
            @"\['(?<cfg>\$p\d+)'\]\((?<t>[A-Za-z0-9_$]+)\)\{if\(\k<t>\['local'\]\)return (?<c>[A-Za-z0-9_$]+)\['HEALTH'\]\|\k<c>\['WEAPON'\]\|\k<c>\['EFFECTS'\];let (?<l>[A-Za-z0-9_$]+)=this\['links'\]\['entities'\]\['local'\];return\(\k<l>\?[A-Za-z0-9_$]+\(\k<l>,\k<t>\):this\['config'\]\['\$p\d+'\]\(\)\)\?\k<c>\['LABEL'\]\|\k<c>\['EFFECTS'\]\|\k<c>\['HEALTH'\]:\k<c>\['LABEL'\]\|\k<c>\['EFFECTS'\];\}"
        )]
        private static partial Regex BrGcConfigRegex();

        [GeneratedRegex(
            @"\['tick'\]\((?<t>[A-Za-z0-9_$]+)\)\{let (?<now>[A-Za-z0-9_$]+)=Math\['max'\]\(\k<t>,this\['(?<last>\$p\d+)'\]\),(?<el>[A-Za-z0-9_$]+)=this\['\$p\d+'\]\(\k<now>\),(?<dt>[A-Za-z0-9_$]+)=\(\k<now>-this\['\k<last>'\]\)\/0x3e8;this\['\k<last>'\]=\k<now>;let (?<fr>[A-Za-z0-9_$]+)=\{'(?<p3>\$p\d+)':\k<now>,'(?<p1>\$p\d+)':\k<el>,'(?<p2>\$p\d+)':\k<dt>,'hidden':this\['hidden'\]\};for\(let (?<it>[A-Za-z0-9_$]+) of this\['(?<tasks>\$p\d+)'\]\)\(!this\['hidden'\]\|\|!\k<it>\['\$p\d+'\]\)&&\k<it>\['task'\]\(\k<fr>\);\}"
        )]
        private static partial Regex BrYaTickerRegex();

        [GeneratedRegex(
            @"let\s+(?<dt>[A-Za-z0-9_$]+)=(?<now>[A-Za-z0-9_$]+)-this\['(?<last>\$p\d+)'\];this\['\k<last>'\]=\k<now>,this\['\$p\d+'\]\(\k<dt>\),this\['\$p\d+'\]\(\k<now>,\k<dt>\);"
        )]
        private static partial Regex BrTbDtRegex();

        [GeneratedRegex(
            @"if\((?<e>[A-Za-z0-9_$]+)\['(?<prop>\$p\d+|deathState)'\]\)return;\k<e>\['\k<prop>'\]=\{'startTime':(?<perf>performance\['now'\]\(\))\};"
        )]
        private static partial Regex BrDeathStartClockRegex();

        [GeneratedRegex(
            @"let\s+(?<d>[A-Za-z0-9_$]+)=[A-Za-z0-9_$]+\['(?<prop>\$p\d+|deathState)'\];if\(!\k<d>\)return;let\s+[A-Za-z0-9_$]+=(?<perf>performance\['now'\]\(\))-\k<d>\['startTime'\];"
        )]
        private static partial Regex BrDeathFadeClockRegex();

        [GeneratedRegex(
            @"for\(let\s+(?<snap>[A-Za-z0-9_$]+)\s+of\s+[A-Za-z0-9_$]+\)\{let\s+(?<ent>[A-Za-z0-9_$]+)=[A-Za-z0-9_$]+\['get'\]\(\k<snap>\['userId'\]\);[\s\S]{1,420}?!\s*\k<ent>\)\{[^}]+continue;\}(?:;\}|(?:\/\*__TS_LIVE_SWAP_S__\*\/[\s\S]*?\/\*__TS_LIVE_SWAP_E__\*\/)?this\['links'\]\['snapshot'\]\['apply'\]\(\k<ent>,\k<snap>\);\})"
        )]
        private static partial Regex BrRosterReconcileRegex();

        private static bool HasBattleReplayHooks(string jsText)
        {
            return jsText.Contains(BrDispatchStart, StringComparison.Ordinal)
                || jsText.Contains(BrSendStart, StringComparison.Ordinal)
                || jsText.Contains(BrBattleInitStart, StringComparison.Ordinal)
                || jsText.Contains(BrStatsSpecStart, StringComparison.Ordinal)
                || jsText.Contains(BrTankLocalStart, StringComparison.Ordinal)
                || jsText.Contains(BrSpeedhackStart, StringComparison.Ordinal)
                || jsText.Contains(BrLayoutStart, StringComparison.Ordinal)
                || jsText.Contains(BrEffectClockStart, StringComparison.Ordinal)
                || jsText.Contains(BrWorldTickStart, StringComparison.Ordinal)
                || jsText.Contains(BrSoundTickStart, StringComparison.Ordinal)
                || jsText.Contains(BrRenderSkipStart, StringComparison.Ordinal)
                || jsText.Contains(BrSpectatorBridgeStart, StringComparison.Ordinal)
                || jsText.Contains(BrTitleClockStart, StringComparison.Ordinal)
                || jsText.Contains(BrEffectExpireStart, StringComparison.Ordinal)
                || jsText.Contains(BrBonusClockStart, StringComparison.Ordinal)
                || jsText.Contains(BrTitleHealthStart, StringComparison.Ordinal)
                || jsText.Contains(BrTitleDtStart, StringComparison.Ordinal)
                || jsText.Contains(BrDeathClockStart, StringComparison.Ordinal)
                || jsText.Contains(BrReconcileStart, StringComparison.Ordinal)
                || jsText.Contains(BrTickerStart, StringComparison.Ordinal);
        }

        private static bool HasAllCoreBattleReplayHooks(string jsText)
        {
            return jsText.Contains(BrDispatchStart, StringComparison.Ordinal)
                && jsText.Contains(BrSendStart, StringComparison.Ordinal)
                && jsText.Contains(BrBattleInitStart, StringComparison.Ordinal)
                && jsText.Contains(BrStatsSpecStart, StringComparison.Ordinal)
                && jsText.Contains(BrTankLocalStart, StringComparison.Ordinal)
                && jsText.Contains(BrSpeedhackStart, StringComparison.Ordinal)
                && jsText.Contains(BrEffectClockStart, StringComparison.Ordinal);
        }

        private static bool HasAllRenderBattleReplayHooks(string jsText)
        {
            return jsText.Contains(BrWorldTickStart, StringComparison.Ordinal)
                && jsText.Contains(BrSoundTickStart, StringComparison.Ordinal)
                && jsText.Contains(BrRenderSkipStart, StringComparison.Ordinal)
                && jsText.Contains(BrTitleClockStart, StringComparison.Ordinal)
                && jsText.Contains(BrEffectExpireStart, StringComparison.Ordinal)
                && jsText.Contains(BrBonusClockStart, StringComparison.Ordinal)
                && jsText.Contains(BrTitleHealthStart, StringComparison.Ordinal)
                && jsText.Contains(BrTitleDtStart, StringComparison.Ordinal)
                && jsText.Contains(BrDeathClockStart, StringComparison.Ordinal)
                && jsText.Contains(BrReconcileStart, StringComparison.Ordinal)
                && jsText.Contains(BrTickerStart, StringComparison.Ordinal);
        }

        private static string WrapReplayClockExpr(
            string origStart,
            string origEnd,
            string startMarker,
            string endMarker,
            string origPerfExpr
        )
        {
            return $"{startMarker}(window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying()?window.__tsBattleReplay.now():{origStart}{origPerfExpr}{origEnd}){endMarker}";
        }

        private static string ReplaceGroupSpan(string input, Group group, string replacement)
        {
            return string.Concat(
                input.AsSpan(0, group.Index),
                replacement,
                input.AsSpan(group.Index + group.Length)
            );
        }

        private static string UnwrapBrOriginMarker(
            string text,
            string startMarker,
            string origStart,
            string origEnd,
            string endMarker
        )
        {
            string current = text;
            int idx;
            while ((idx = current.IndexOf(startMarker, StringComparison.Ordinal)) >= 0)
            {
                int endIdx = current.IndexOf(endMarker, idx, StringComparison.Ordinal);
                if (endIdx < 0)
                {
                    break;
                }
                int origS = current.IndexOf(origStart, idx, StringComparison.Ordinal);
                int origE =
                    origS >= 0
                        ? current.IndexOf(
                            origEnd,
                            origS + origStart.Length,
                            StringComparison.Ordinal
                        )
                        : -1;
                if (origS < 0 || origE < 0 || origE > endIdx)
                {
                    break;
                }
                string origExpr = current[(origS + origStart.Length)..origE];
                current = string.Concat(
                    current.AsSpan(0, idx),
                    origExpr,
                    current.AsSpan(endIdx + endMarker.Length)
                );
            }
            return current;
        }

        private static string StripBattleReplayFromJs(string jsText)
        {
            string r = RemoveAllMarkerSpans(jsText, BrDispatchStart, BrDispatchEnd);
            r = RemoveAllMarkerSpans(r, BrSendStart, BrSendEnd);
            r = RemoveAllMarkerSpans(r, BrBattleInitStart, BrBattleInitEnd);
            r = UnwrapBrOriginMarker(
                r,
                BrStatsSpecStart,
                BrStatsSpecOrig,
                BrStatsSpecOrigEnd,
                BrStatsSpecEnd
            );
            r = UnwrapBrOriginMarker(
                r,
                BrTankLocalStart,
                BrTankLocalOrig,
                BrTankLocalOrigEnd,
                BrTankLocalEnd
            );
            r = RemoveAllMarkerSpans(r, BrSpeedhackStart, BrSpeedhackEnd);
            r = RemoveAllMarkerSpans(r, BrLayoutStart, BrLayoutEnd);
            r = UnwrapBrOriginMarker(
                r,
                BrEffectClockStart,
                BrEffectClockOrig,
                BrEffectClockOrigEnd,
                BrEffectClockEnd
            );
            r = RemoveAllMarkerSpans(r, BrWorldTickStart, BrWorldTickEnd);
            r = RemoveAllMarkerSpans(r, BrSoundTickStart, BrSoundTickEnd);
            r = RemoveAllMarkerSpans(r, BrRenderSkipStart, BrRenderSkipEnd);
            r = RemoveAllMarkerSpans(r, BrSpectatorBridgeStart, BrSpectatorBridgeEnd);
            r = UnwrapBrOriginMarker(
                r,
                BrTitleClockStart,
                BrTitleClockOrig,
                BrTitleClockOrigEnd,
                BrTitleClockEnd
            );
            r = RemoveAllMarkerSpans(r, BrEffectExpireStart, BrEffectExpireEnd);
            r = UnwrapBrOriginMarker(
                r,
                BrBonusClockStart,
                BrBonusClockOrig,
                BrBonusClockOrigEnd,
                BrBonusClockEnd
            );
            r = RemoveAllMarkerSpans(r, BrTitleHealthStart, BrTitleHealthEnd);
            r = RemoveAllMarkerSpans(r, BrTitleDtStart, BrTitleDtEnd);
            r = UnwrapBrOriginMarker(
                r,
                BrDeathClockStart,
                BrDeathClockOrig,
                BrDeathClockOrigEnd,
                BrDeathClockEnd
            );
            r = RemoveAllMarkerSpans(r, BrReconcileStart, BrReconcileEnd);
            r = RemoveAllMarkerSpans(r, BrTickerStart, BrTickerEnd);
            return r;
        }

        private static bool TryPatchCoreBundleForReplay(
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

            Match dsp = PatchSignatureProvider.MatchHook("BattleReplay.Dispatch", patchedJs, BrDispatchRegex());
            if (!dsp.Success)
            {
                missingSignatures?.Add("BrDispatch");
                error = "Could not locate Network.dispatch for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrDispatch");
            patchedJs = patchedJs.Insert(
                dsp.Index + dsp.Length,
                $"{BrDispatchStart}window.__tsReplayNet=this;if(window.__tsBattleReplay&&window.__tsBattleReplay.onIncoming(this,{dsp.Groups["id"].Value},{dsp.Groups["buf"].Value})===false)return;{BrDispatchEnd}"
            );

            Match snd = PatchSignatureProvider.MatchHook("BattleReplay.Send", patchedJs, BrSendRegex());
            if (!snd.Success)
            {
                missingSignatures?.Add("BrSend");
                error = "Could not locate Network.send for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrSend");
            patchedJs = patchedJs.Insert(
                snd.Index + snd.Length,
                $"{BrSendStart}window.__tsReplayNet=this;if(window.__tsBattleReplay&&window.__tsBattleReplay.onOutgoing(this,{snd.Groups["id"].Value},{snd.Groups["buf"].Value})===false)return;{BrSendEnd}"
            );

            Match ini = PatchSignatureProvider.MatchHook("BattleReplay.BattleInit", patchedJs, BrBattleInitRegex());
            if (!ini.Success)
            {
                missingSignatures?.Add("BrBattleInit");
                error = "Could not locate To.battlefield.initialized for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrBattleInit");
            int initCallIdx = patchedJs.IndexOf(
                "this['battlefield']['initialized'](",
                ini.Index,
                StringComparison.Ordinal
            );
            patchedJs = patchedJs.Insert(
                initCallIdx,
                $"{BrBattleInitStart}if(window.__tsBattleReplay&&window.__tsBattleReplay.onBattleInit){ini.Groups["d"].Value}=window.__tsBattleReplay.onBattleInit({ini.Groups["d"].Value})||{ini.Groups["d"].Value};{BrBattleInitEnd}"
            );

            Match spc = PatchSignatureProvider.MatchHook("BattleReplay.StatsSpec", patchedJs, BrStatsSpecRegex());
            if (!spc.Success)
            {
                missingSignatures?.Add("BrStatsSpec");
                error = "Could not locate StatsInit spectator flag for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrStatsSpec");
            string spcVar = spc.Groups["s"].Value;
            string spcTarget = $"this['spectator']={spcVar}";
            int spcRel = patchedJs.IndexOf(spcTarget, spc.Index, StringComparison.Ordinal);
            if (spcRel >= 0)
            {
                string replacement =
                    $"this['spectator']={BrStatsSpecStart}(window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying()?true:{BrStatsSpecOrig}{spcVar}{BrStatsSpecOrigEnd}){BrStatsSpecEnd}";
                patchedJs = string.Concat(
                    patchedJs.AsSpan(0, spcRel),
                    replacement,
                    patchedJs.AsSpan(spcRel + spcTarget.Length)
                );
            }

            Match loc = PatchSignatureProvider.MatchHook("BattleReplay.TankLocal", patchedJs, BrTankLocalRegex());
            if (!loc.Success)
            {
                missingSignatures?.Add("BrTankLocal");
                error = "Could not locate tank.local check for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrTankLocal");
            string uProp = loc.Groups["u"].Value;
            resolvedSymbols?["replaySelfUidProp"] = uProp;
            string locExpr = $"{loc.Groups["t"].Value}['nickname']===this['{uProp}']";
            int locRel = patchedJs.IndexOf(locExpr, loc.Index, StringComparison.Ordinal);
            if (locRel >= 0)
            {
                string replacement =
                    $"{BrTankLocalStart}((window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying())?![]:(window.__tsBattleReplay&&window.__tsBattleReplay.setRecorderUserId&&window.__tsBattleReplay.setRecorderUserId(this['{uProp}']),{BrTankLocalOrig}{locExpr}{BrTankLocalOrigEnd})){BrTankLocalEnd}";
                patchedJs = string.Concat(
                    patchedJs.AsSpan(0, locRel),
                    replacement,
                    patchedJs.AsSpan(locRel + locExpr.Length)
                );
            }

            Match spd = PatchSignatureProvider.MatchHook("BattleReplay.Speedhack", patchedJs, BrSpeedhackRegex());
            if (!spd.Success)
            {
                missingSignatures?.Add("BrSpeedhack");
                error = "Could not locate Gf speedhack check for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrSpeedhack");
            int spdBrace = patchedJs.IndexOf('{', spd.Index);
            patchedJs = patchedJs.Insert(
                spdBrace + 1,
                $"{BrSpeedhackStart}if(window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying())return;{BrSpeedhackEnd}"
            );

            Match lay = PatchSignatureProvider.MatchHook("BattleReplay.Layout", patchedJs, BrLayoutRegex());
            if (lay.Success)
            {
                matchedHooks?.Add("BrLayout");
                int layBrace = patchedJs.IndexOf('{', lay.Index);
                patchedJs = patchedJs.Insert(
                    layBrace + 1,
                    $"{BrLayoutStart}window.__tsReplayLayout=this;{BrLayoutEnd}"
                );
            }
            else
            {
                missingSignatures?.Add("BrLayout");
            }

            Match laySw = PatchSignatureProvider.MatchHook("BattleReplay.LayoutSwitch", patchedJs, BrLayoutSwitchRegex());
            if (laySw.Success)
            {
                matchedHooks?.Add("BrLayoutSwitch");
                int swBrace = patchedJs.IndexOf('{', laySw.Index);
                patchedJs = patchedJs.Insert(
                    swBrace + 1,
                    $"{BrLayoutStart}window.__tsReplayLayout=this;{BrLayoutEnd}"
                );
            }

            Match effStart = PatchSignatureProvider.MatchHook("BattleReplay.EffectStartClock", patchedJs, BrEffectStartClockRegex());
            Match effInit = PatchSignatureProvider.MatchHook("BattleReplay.EffectsInitClock", patchedJs, BrEffectsInitClockRegex());
            if (effStart.Success && effInit.Success)
            {
                matchedHooks?.Add("BrEffectClock");
                string clkExpr = WrapReplayClockExpr(
                    BrEffectClockOrig,
                    BrEffectClockOrigEnd,
                    BrEffectClockStart,
                    BrEffectClockEnd,
                    "performance['now']()"
                );
                patchedJs = ReplaceGroupSpan(patchedJs, effStart.Groups["perf"], clkExpr);
                effInit = PatchSignatureProvider.MatchHook("BattleReplay.EffectsInitClock", patchedJs, BrEffectsInitClockRegex());
                if (effInit.Success)
                {
                    patchedJs = ReplaceGroupSpan(patchedJs, effInit.Groups["perf"], clkExpr);
                }
            }
            else
            {
                missingSignatures?.Add("BrEffectClock");
            }

            return true;
        }

        private static bool TryPatchRenderBundleForReplay(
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

            Match wld = PatchSignatureProvider.MatchHook("BattleReplay.QhWorldTick", patchedJs, BrQhWorldTickRegex());
            if (!wld.Success)
            {
                missingSignatures?.Add("BrQhWorldTick");
                error = "Could not locate Qh simulation tick stage for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrQhWorldTick");
            string p1 = wld.Groups["p1"].Value;
            string p2 = wld.Groups["p2"].Value;
            string p3 = wld.Groups["p3"].Value;
            string nowKey = wld.Groups["now"].Value;
            if (resolvedSymbols != null)
            {
                resolvedSymbols["qhTickP1"] = p1;
                resolvedSymbols["qhTickP2"] = p2;
                resolvedSymbols["qhTickP3"] = p3;
                resolvedSymbols["qhNowProp"] = nowKey;
            }
            int wldBrace = patchedJs.IndexOf('{', wld.Index);
            string fVar = wld.Groups["f"].Value;
            patchedJs = patchedJs.Insert(
                wldBrace + 1,
                $"{BrWorldTickStart}window.__tsReplayEngine=this;if(window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying()){{{fVar}=window.__tsBattleReplay.transformSimFrame({fVar},'{p1}','{p2}','{p3}',this,'{nowKey}');if(!{fVar})return;}}{BrWorldTickEnd}"
            );

            Match aud = PatchSignatureProvider.MatchHook("BattleReplay.QhSoundTick", patchedJs, BrQhSoundTickRegex());
            if (!aud.Success)
            {
                missingSignatures?.Add("BrQhSoundTick");
                error = "Could not locate Qh sound tick stage for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrQhSoundTick");
            int audBrace = patchedJs.IndexOf('{', aud.Index);
            patchedJs = patchedJs.Insert(
                audBrace + 1,
                $"{BrSoundTickStart}if(window.__tsBattleReplay&&window.__tsBattleReplay.shouldMuteSound())return;{BrSoundTickEnd}"
            );

            Match rnd = PatchSignatureProvider.MatchHook("BattleReplay.QhRenderFrame", patchedJs, BrQhRenderFrameRegex());
            if (!rnd.Success)
            {
                missingSignatures?.Add("BrQhRenderFrame");
                error = "Could not locate Qh render frame stage for BattleReplay.";
                return false;
            }
            matchedHooks?.Add("BrQhRenderFrame");
            int rndBrace = patchedJs.IndexOf('{', rnd.Index);
            patchedJs = patchedJs.Insert(
                rndBrace + 1,
                $"{BrRenderSkipStart}if(window.__tsBattleReplay&&window.__tsBattleReplay.shouldSkipRender())return;{BrRenderSkipEnd}"
            );

            Match cam = PatchSignatureProvider.MatchHook("BattleReplay.SpectatorBridge", patchedJs, BrSpectatorBridgeRegex());
            if (cam.Success)
            {
                matchedHooks?.Add("BrSpectatorBridge");
                string worldKey = cam.Groups["w"].Value;
                resolvedSymbols?["replayWorldKey"] = worldKey;
                patchedJs = patchedJs.Insert(
                    cam.Index + cam.Length,
                    $"{BrSpectatorBridgeStart},(window.__tsReplayStage=this,window.__tsReplayWorldKey='{worldKey}'){BrSpectatorBridgeEnd}"
                );
            }
            else
            {
                missingSignatures?.Add("BrSpectatorBridge");
            }

            string tClkExpr = WrapReplayClockExpr(
                BrTitleClockOrig,
                BrTitleClockOrigEnd,
                BrTitleClockStart,
                BrTitleClockEnd,
                "performance['now']()"
            );
            Match tc1 = PatchSignatureProvider.MatchHook("BattleReplay.GbHideClock", patchedJs, BrGbHideClockRegex());
            Match tc2 = PatchSignatureProvider.MatchHook("BattleReplay.TbSetEffectsClock", patchedJs, BrTbSetEffectsClockRegex());
            Match tc3 = PatchSignatureProvider.MatchHook("BattleReplay.TbCtorClock", patchedJs, BrTbCtorClockRegex());
            Match tc4 = PatchSignatureProvider.MatchHook("BattleReplay.TbRedrawClock", patchedJs, BrTbRedrawClockRegex());
            if (tc1.Success && tc2.Success && tc3.Success && tc4.Success)
            {
                matchedHooks?.Add("BrTitleClock");
                patchedJs = ReplaceGroupSpan(patchedJs, tc1.Groups["perf"], tClkExpr);
                tc2 = PatchSignatureProvider.MatchHook("BattleReplay.TbSetEffectsClock", patchedJs, BrTbSetEffectsClockRegex());
                if (tc2.Success)
                {
                    patchedJs = ReplaceGroupSpan(patchedJs, tc2.Groups["perf"], tClkExpr);
                }

                tc3 = PatchSignatureProvider.MatchHook("BattleReplay.TbCtorClock", patchedJs, BrTbCtorClockRegex());
                if (tc3.Success)
                {
                    patchedJs = ReplaceGroupSpan(patchedJs, tc3.Groups["perf"], tClkExpr);
                }

                tc4 = PatchSignatureProvider.MatchHook("BattleReplay.TbRedrawClock", patchedJs, BrTbRedrawClockRegex());
                if (tc4.Success)
                {
                    patchedJs = ReplaceGroupSpan(patchedJs, tc4.Groups["perf"], tClkExpr);
                }
            }
            else
            {
                missingSignatures?.Add("BrTitleClock");
            }

            Match gbProps = PatchSignatureProvider.MatchHook("BattleReplay.GbProps", patchedJs, BrGbPropsRegex());
            Match gbUpd = PatchSignatureProvider.MatchHook("BattleReplay.GbUpdate", patchedJs, BrGbUpdateRegex());
            if (gbProps.Success && gbUpd.Success)
            {
                matchedHooks?.Add("BrEffectExpire");
                string endProp = gbProps.Groups["end"].Value;
                string infProp = gbProps.Groups["inf"].Value;
                string hidProp = gbProps.Groups["hid"].Value;
                string nowVar = gbUpd.Groups["now"].Value;
                if (resolvedSymbols != null)
                {
                    resolvedSymbols["gbEndAtProp"] = endProp;
                    resolvedSymbols["gbInfiniteProp"] = infProp;
                    resolvedSymbols["gbHidingProp"] = hidProp;
                }
                patchedJs = patchedJs.Insert(
                    gbUpd.Index + gbUpd.Length,
                    $"{BrEffectExpireStart}if(window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying()&&!this['{infProp}']&&this['{endProp}']>0){{if(!this['{hidProp}']&&{nowVar}>=this['{endProp}'])this['hide']();if(this['{hidProp}']&&{nowVar}>=this['{endProp}']+500&&this['blinker']){{this['blinker']['value']=0;this['blinker']['speed']=-1;}}}}{BrEffectExpireEnd}"
                );
            }
            else
            {
                missingSignatures?.Add("BrEffectExpire");
            }

            Match fuStep = PatchSignatureProvider.MatchHook("BattleReplay.FuStep", patchedJs, BrFuStepRegex());
            if (fuStep.Success)
            {
                matchedHooks?.Add("BrBonusClock");
                string lastProp = fuStep.Groups["last"].Value;
                resolvedSymbols?["fuLastProp"] = lastProp;
                string bClkExpr = WrapReplayClockExpr(
                    BrBonusClockOrig,
                    BrBonusClockOrigEnd,
                    BrBonusClockStart,
                    BrBonusClockEnd,
                    "performance['now']()"
                );
                patchedJs = ReplaceGroupSpan(patchedJs, fuStep.Groups["perf"], bClkExpr);
                patchedJs = Regex.Replace(
                    patchedJs,
                    $@"this\['{Regex.Escape(lastProp)}'\]=performance\['now'\]\(\)",
                    $"this['{lastProp}']={bClkExpr}"
                );
            }
            else
            {
                missingSignatures?.Add("BrBonusClock");
            }

            Match gcRef = PatchSignatureProvider.MatchHook("BattleReplay.GcRefresh", patchedJs, BrGcRefreshRegex());
            Match gcCfg = PatchSignatureProvider.MatchHook("BattleReplay.GcConfig", patchedJs, BrGcConfigRegex());
            if (
                gcRef.Success
                && gcCfg.Success
                && gcRef.Groups["cfg"].Value == gcCfg.Groups["cfg"].Value
            )
            {
                matchedHooks?.Add("BrTitleHealth");
                string refMethod = gcRef.Groups["ref"].Value;
                string tVar = gcCfg.Groups["t"].Value;
                string cVar = gcCfg.Groups["c"].Value;
                if (resolvedSymbols != null)
                {
                    resolvedSymbols["gcRefreshMethod"] = refMethod;
                    resolvedSymbols["gcConfigMethod"] = gcCfg.Groups["cfg"].Value;
                }
                int cfgBrace = patchedJs.IndexOf('{', gcCfg.Index);
                patchedJs = patchedJs.Insert(
                    cfgBrace + 1,
                    $"{BrTitleHealthStart}window.__tsReplayRefreshTitles=()=>this['{refMethod}']();if(window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying())return window.__tsBattleReplay.shouldShowHealthBar({tVar})?({cVar}['LABEL']|{cVar}['EFFECTS']|{cVar}['HEALTH']):({cVar}['LABEL']|{cVar}['EFFECTS']);{BrTitleHealthEnd}"
                );
            }
            else
            {
                missingSignatures?.Add("BrTitleHealth");
            }

            Match tbDt = PatchSignatureProvider.MatchHook("BattleReplay.TbDt", patchedJs, BrTbDtRegex());
            if (tbDt.Success)
            {
                matchedHooks?.Add("BrTitleDt");
                string dtVar = tbDt.Groups["dt"].Value;
                int semiIdx = patchedJs.IndexOf(';', tbDt.Index);
                if (semiIdx >= 0)
                {
                    patchedJs = patchedJs.Insert(
                        semiIdx + 1,
                        $"{BrTitleDtStart}if(window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying()&&({dtVar}<0||!Number.isFinite({dtVar}))){dtVar}=0;{BrTitleDtEnd}"
                    );
                }
            }

            Match dStart = PatchSignatureProvider.MatchHook("BattleReplay.DeathStartClock", patchedJs, BrDeathStartClockRegex());
            Match dFade = PatchSignatureProvider.MatchHook("BattleReplay.DeathFadeClock", patchedJs, BrDeathFadeClockRegex());
            if (dStart.Success && dFade.Success)
            {
                matchedHooks?.Add("BrDeathClock");
                string dClkExpr = WrapReplayClockExpr(
                    BrDeathClockOrig,
                    BrDeathClockOrigEnd,
                    BrDeathClockStart,
                    BrDeathClockEnd,
                    "performance['now']()"
                );
                patchedJs = ReplaceGroupSpan(patchedJs, dStart.Groups["perf"], dClkExpr);
                dFade = PatchSignatureProvider.MatchHook("BattleReplay.DeathFadeClock", patchedJs, BrDeathFadeClockRegex());
                if (dFade.Success)
                {
                    patchedJs = ReplaceGroupSpan(patchedJs, dFade.Groups["perf"], dClkExpr);
                }
            }
            else
            {
                missingSignatures?.Add("BrDeathClock");
            }

            Match rec = PatchSignatureProvider.MatchHook("BattleReplay.RosterReconcile", patchedJs, BrRosterReconcileRegex());
            if (rec.Success)
            {
                matchedHooks?.Add("BrRosterReconcile");
                if (!rec.Value.Contains("['snapshot']['apply']", StringComparison.Ordinal))
                {
                    string entVar = rec.Groups["ent"].Value;
                    string snapVar = rec.Groups["snap"].Value;
                    int closeIdx = rec.Index + rec.Length - 1;
                    patchedJs = patchedJs.Insert(
                        closeIdx,
                        $"{BrReconcileStart}if(window.__tsBattleReplay&&window.__tsBattleReplay.isPlaying())this['links']['snapshot']['apply']({entVar},{snapVar});{BrReconcileEnd}"
                    );
                }
            }
            else
            {
                missingSignatures?.Add("BrRosterReconcile");
            }

            Match tck = PatchSignatureProvider.MatchHook("BattleReplay.YaTicker", patchedJs, BrYaTickerRegex());
            if (tck.Success)
            {
                matchedHooks?.Add("BrTicker");
                string lastProp = tck.Groups["last"].Value;
                string yaP1 = tck.Groups["p1"].Value;
                string yaP2 = tck.Groups["p2"].Value;
                string yaP3 = tck.Groups["p3"].Value;
                string tasksProp = tck.Groups["tasks"].Value;
                if (resolvedSymbols != null)
                {
                    resolvedSymbols["yaLastProp"] = lastProp;
                    resolvedSymbols["yaTasksProp"] = tasksProp;
                    resolvedSymbols["yaP1"] = yaP1;
                    resolvedSymbols["yaP2"] = yaP2;
                    resolvedSymbols["yaP3"] = yaP3;
                }
                int tckBrace = patchedJs.IndexOf('{', tck.Index);
                patchedJs = patchedJs.Insert(
                    tckBrace + 1,
                    $"{BrTickerStart}window.__tsReplayTicker=this;window.__tsReplayTickerKeys={{p1:'{yaP1}',p2:'{yaP2}',p3:'{yaP3}'}};if(window.__tsBattleReplay&&window.__tsBattleReplay.isOfflineRendering&&window.__tsBattleReplay.isOfflineRendering()){{if(!window.__tsReplayManualTick)return;let __tsF=window.__tsReplayManualTick;this['{lastProp}']=__tsF['{yaP3}'];for(let __tsT of this['{tasksProp}'])__tsT['task'](__tsF);return;}}{BrTickerEnd}"
                );
            }
            else
            {
                missingSignatures?.Add("BrTicker");
            }

            return true;
        }
    }
}
