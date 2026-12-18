using Serilog;
using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TextureSwapper.Services
{
    internal static class PatchSignatureProvider
    {
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);
        private static readonly Lock LoadLock = new();
        private static DateTime _cachedWriteTimeUtc = DateTime.MinValue;
        private static Dictionary<string, IReadOnlyList<Regex>> _cachedHooks = new(
            StringComparer.Ordinal
        );
        private static readonly ConcurrentDictionary<string, bool> LoggedInvalidPatterns = new(
            StringComparer.Ordinal
        );

        private static string ManifestPath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", "patch_signatures.json");

        private static IReadOnlyList<Regex>? GetOverrideRegexes(string hookKey)
        {
            string path = ManifestPath;
            if (!File.Exists(path))
            {
                return null;
            }

            DateTime writeTimeUtc = File.GetLastWriteTimeUtc(path);
            Dictionary<string, IReadOnlyList<Regex>> hooksSnapshot;

            lock (LoadLock)
            {
                if (writeTimeUtc != _cachedWriteTimeUtc)
                {
                    _cachedHooks = LoadManifest(path);
                    _cachedWriteTimeUtc = writeTimeUtc;
                }

                hooksSnapshot = _cachedHooks;
            }

            return hooksSnapshot.TryGetValue(hookKey, out IReadOnlyList<Regex>? list) ? list : null;
        }

        private static Dictionary<string, IReadOnlyList<Regex>> LoadManifest(string path)
        {
            Dictionary<string, IReadOnlyList<Regex>> result = new(StringComparer.Ordinal);
            try
            {
                string json = File.ReadAllText(path);
                using JsonDocument doc = JsonDocument.Parse(json);
                if (
                    !doc.RootElement.TryGetProperty("hooks", out JsonElement hooksEl)
                    || hooksEl.ValueKind != JsonValueKind.Object
                )
                {
                    return result;
                }

                foreach (JsonProperty prop in hooksEl.EnumerateObject())
                {
                    List<Regex> compiled = [];
                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        AddCompiledPattern(prop.Name, prop.Value.GetString(), compiled);
                    }
                    else if (prop.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement item in prop.Value.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.String)
                            {
                                AddCompiledPattern(prop.Name, item.GetString(), compiled);
                            }
                        }
                    }

                    if (compiled.Count > 0)
                    {
                        result[prop.Name] = compiled;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to parse Scripts/patch_signatures.json; using built-in signatures.");
            }

            return result;
        }

        private static void AddCompiledPattern(
            string hookKey,
            string? pattern,
            List<Regex> target
        )
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                return;
            }

            try
            {
                target.Add(
                    new Regex(
                        pattern,
                        RegexOptions.Compiled | RegexOptions.CultureInvariant,
                        RegexTimeout
                    )
                );
            }
            catch (Exception ex)
            {
                string cacheKey = $"{hookKey}:{pattern}";
                if (LoggedInvalidPatterns.TryAdd(cacheKey, true))
                {
                    Log.Warning(
                        ex,
                        "Invalid regex override for hook {HookKey} in patch_signatures.json.",
                        hookKey
                    );
                }
            }
        }

        public static Match MatchHook(string hookKey, string input, Regex fallbackRegex)
        {
            IReadOnlyList<Regex>? overrides = GetOverrideRegexes(hookKey);
            if (overrides != null)
            {
                foreach (Regex rx in overrides)
                {
                    Match m = rx.Match(input);
                    if (m.Success)
                    {
                        return m;
                    }
                }
            }

            return fallbackRegex.Match(input);
        }

        public static Match MatchHook(
            string hookKey,
            string input,
            Regex fallbackRegex,
            int startAt,
            int length
        )
        {
            IReadOnlyList<Regex>? overrides = GetOverrideRegexes(hookKey);
            if (overrides != null)
            {
                foreach (Regex rx in overrides)
                {
                    Match m = rx.Match(input, startAt, length);
                    if (m.Success)
                    {
                        return m;
                    }
                }
            }

            return fallbackRegex.Match(input, startAt, length);
        }

        public static MatchCollection MatchesHook(string hookKey, string input, Regex fallbackRegex)
        {
            IReadOnlyList<Regex>? overrides = GetOverrideRegexes(hookKey);
            if (overrides != null)
            {
                foreach (Regex rx in overrides)
                {
                    MatchCollection matches = rx.Matches(input);
                    if (matches.Count > 0)
                    {
                        return matches;
                    }
                }
            }

            return fallbackRegex.Matches(input);
        }

        public static string ReplaceFirst(
            string hookKey,
            string input,
            Regex fallbackRegex,
            string replacement
        )
        {
            Regex chosen = ResolveMatchingRegex(hookKey, input, fallbackRegex);
            return chosen.Replace(input, replacement, 1);
        }

        public static string ReplaceFirst(
            string hookKey,
            string input,
            Regex fallbackRegex,
            MatchEvaluator evaluator
        )
        {
            Regex chosen = ResolveMatchingRegex(hookKey, input, fallbackRegex);
            return chosen.Replace(input, evaluator, 1);
        }

        public static string ReplaceAll(
            string hookKey,
            string input,
            Regex fallbackRegex,
            string replacement
        )
        {
            Regex chosen = ResolveMatchingRegex(hookKey, input, fallbackRegex);
            return chosen.Replace(input, replacement);
        }

        public static string ReplaceAll(
            string hookKey,
            string input,
            Regex fallbackRegex,
            MatchEvaluator evaluator
        )
        {
            Regex chosen = ResolveMatchingRegex(hookKey, input, fallbackRegex);
            return chosen.Replace(input, evaluator);
        }

        public static bool IsMatchHook(string hookKey, string input, Regex fallbackRegex)
        {
            IReadOnlyList<Regex>? overrides = GetOverrideRegexes(hookKey);
            if (overrides != null)
            {
                foreach (Regex rx in overrides)
                {
                    if (rx.IsMatch(input))
                    {
                        return true;
                    }
                }
            }

            return fallbackRegex.IsMatch(input);
        }

        private static Regex ResolveMatchingRegex(string hookKey, string input, Regex fallbackRegex)
        {
            IReadOnlyList<Regex>? overrides = GetOverrideRegexes(hookKey);
            if (overrides != null)
            {
                foreach (Regex rx in overrides)
                {
                    if (rx.IsMatch(input))
                    {
                        return rx;
                    }
                }
            }

            return fallbackRegex;
        }
    }
}
