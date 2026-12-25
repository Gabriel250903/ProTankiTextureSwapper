using Serilog;
using System.Collections.Concurrent;
using System.IO;
using System.Media;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;

namespace TextureSwapper.Services
{
    public sealed partial class PackLogListener(
        ISettingsService settingsService,
        IDeviceBanService deviceBanService,
        IPremiumService? premiumService = null
    ) : IDisposable
    {
        public PackLogListener(
            ISettingsService settingsService,
            IDeviceBanService deviceBanService,
            IPremiumService? premiumService = null,
            PackSwapperService? packSwapperService = null
        ) : this(settingsService, deviceBanService, premiumService)
        {
            _packSwapperService = packSwapperService;
        }

        private readonly PackSwapperService? _packSwapperService;
        private readonly IPremiumService? _premiumService = premiumService;
        private const string Prefix = "http://127.0.0.1:47921/";
        private const int MaxTranslateCacheEntries = 1000;
        private const int MaxTranslateQueryLength = 4000;
        private const int MaxBatchItems = 20;
        private const int MaxBatchItemLength = 1000;
        private const int MaxLogPayloadBytes = 64 * 1024;
        private const int MaxHotkeyPayloadBytes = 4096;
        private const int MaxHistoryArchiveBytes = 2 * 1024 * 1024;
        private const int MaxHistoryFiles = 2000;
        private const int MaxAutomationSoundBytes = 5 * 1024 * 1024;
        private const int DefaultJoinSoundDurationMs = 3000;
        private static readonly HashSet<string> AllowedAutomationSoundExts = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3", ".wav", ".m4a", ".aac", ".wma", ".ogg", ".webm"
        };
        private static readonly HashSet<string> DesktopNativeSoundExts = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3", ".wav", ".m4a", ".aac", ".wma"
        };
        private static readonly Lock AutomationSoundSync = new();
        private static MediaPlayer? _automationMediaPlayer;
        private static DispatcherTimer? _automationStopTimer;
        private static SoundPlayer? _automationDefaultPlayer;
        private static int _automationDefaultPlayGen;
        private static readonly JsonSerializerOptions CaseInsensitiveJsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly JsonSerializerOptions CamelCaseJsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        private static readonly Regex SafeHistoryKeyRegex = GetSafeHistoryKeyRegex();
        private static readonly Regex SafeLangRegex = GetSafeLangRegex();
        private static readonly Regex SafeShareCodeRegex = GetSafeShareCodeRegex();
        private static readonly Lock HistorySync = new();

        [GeneratedRegex("^[A-Za-z0-9_-]{4,80}$")]
        private static partial Regex GetSafeHistoryKeyRegex();

        [GeneratedRegex(@"^[A-Za-z]{2,3}(?:-[A-Za-z0-9]{2,4})?$")]
        private static partial Regex GetSafeLangRegex();

        [GeneratedRegex("^PT-[A-Z2-9]{4}-[A-Z2-9]{4}$", RegexOptions.IgnoreCase)]
        private static partial Regex GetSafeShareCodeRegex();
        private static readonly HttpClient TranslateHttpClient = CreateTranslateHttpClient();
        private static readonly HttpClient ReplayShareHttpClient = CreateReplayShareHttpClient();
        private static readonly HttpClient ProfileHttpClient = CreateProfileHttpClient();
        private static readonly ConcurrentDictionary<
            string,
            (string Json, DateTime ExpiresUtc)
        > ProfileCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<
            string,
            (string Text, string SrcLang, DateTime ExpiresUtc)
        > TranslateCache = new();
        private static readonly ConcurrentDictionary<
            string,
            Lazy<Task<(string Text, string SrcLang, string Provider)>>
        > InflightTranslations = new();
        private static readonly SemaphoreSlim BatchFallbackThrottle = new(4, 4);
        private static readonly string[] LingvaMirrors =
        [
            "https://lingva.ml",
            "https://lingva.lunar.icu",
            "https://translate.plausibility.cloud",
        ];
        private static int _pruneRunning;
        private static readonly Lock _voiceTokenLock = new();
        private static string? _cachedVoiceTokenJson;
        private static long _cachedVoiceTokenCacheUntilMs;
        private static readonly Lock _voiceMicLock = new();
        private static CancellationTokenSource? _activeVoiceMicCts;
        private static long _edgeCooldownUntilTicks;
        private static long _clients5CooldownUntilTicks;
        private static long _gtxCooldownUntilTicks;
        private static long _myMemoryCooldownUntilTicks;
        private static long _lingvaCooldownUntilTicks;

        private static HttpClient CreateTranslateHttpClient()
        {
            SocketsHttpHandler handler = new()
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            };
            HttpClient client = new(handler) { Timeout = TimeSpan.FromSeconds(6) };
            _ = client.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0"
            );
            return client;
        }

        private static HttpClient CreateReplayShareHttpClient()
        {
            SocketsHttpHandler handler = new()
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(45) };
        }

        private static HttpClient CreateProfileHttpClient()
        {
            SocketsHttpHandler handler = new()
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            };
            HttpClient client = new(handler) { Timeout = TimeSpan.FromSeconds(10) };
            _ = client.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
            );
            return client;
        }

        private static readonly byte[] TransparentGif =
        [
            0x47,
            0x49,
            0x46,
            0x38,
            0x39,
            0x61,
            0x01,
            0x00,
            0x01,
            0x00,
            0x80,
            0x00,
            0x00,
            0x00,
            0x00,
            0x00,
            0xFF,
            0xFF,
            0xFF,
            0x21,
            0xF9,
            0x04,
            0x01,
            0x00,
            0x00,
            0x00,
            0x00,
            0x2C,
            0x00,
            0x00,
            0x00,
            0x00,
            0x01,
            0x00,
            0x01,
            0x00,
            0x00,
            0x02,
            0x02,
            0x44,
            0x01,
            0x00,
            0x3B,
        ];

        private readonly ISettingsService _settingsService = settingsService;
        private readonly IDeviceBanService _deviceBanService = deviceBanService;
        private readonly ReplayStorageService _replayStorage = new();
        private readonly ReplayVideoExportService _replayVideoExport = new();
        private readonly SemaphoreSlim _requestConcurrency = new(32, 32);
        private readonly Lock _hotkeyLock = new();
        private HttpListener? _listener;
        private CancellationTokenSource? _cts;
        private readonly Lock _sync = new();

        public static string? PendingUpdateMessage
        {
            get => Volatile.Read(ref field);
            set => Volatile.Write(ref field, value);
        }

        public event Action<string>? MenuHotkeyChanged;
        public event Action<string>? InGameNicknameDetected;
        public string? LastDetectedNickname { get; private set; }

        public bool IsRunning { get; private set; }

        public void Start()
        {
            lock (_sync)
            {
                if (IsRunning)
                {
                    return;
                }

                try
                {
                    _cts = new CancellationTokenSource();
                    _listener = new HttpListener();
                    _listener.Prefixes.Add(Prefix);
                    _listener.Start();
                    IsRunning = true;
                    CancellationToken token = _cts.Token;
                    HttpListener listener = _listener;
                    _ = Task.Run(() => ListenLoopAsync(listener, token));
                    Log.Information("ProTanki Pack log listener started on {Prefix}", Prefix);
                }
                catch (Exception ex)
                {
                    IsRunning = false;
                    Log.Warning(
                        ex,
                        "Could not start ProTanki Pack log listener on {Prefix}",
                        Prefix
                    );
                    StopInternal();
                }
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                if (!IsRunning && _listener == null)
                {
                    return;
                }
                StopInternal();
                Log.Information("ProTanki Pack log listener stopped.");
            }
        }

        private void StopInternal()
        {
            IsRunning = false;
            lock (_voiceMicLock)
            {
                try
                {
                    _activeVoiceMicCts?.Cancel();
                }
                catch { }
                _activeVoiceMicCts = null;
            }
            try
            {
                _cts?.Cancel();
            }
            catch { }
            try
            {
                _listener?.Stop();
            }
            catch { }
            try
            {
                _listener?.Close();
            }
            catch { }
            try
            {
                _cts?.Dispose();
            }
            catch { }
            _listener = null;
            _cts = null;
        }

        private async Task ListenLoopAsync(HttpListener listener, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await listener.GetContextAsync().ConfigureAwait(false);
                }
                catch
                {
                    break;
                }

                try
                {
                    await _requestConcurrency.WaitAsync(ct).ConfigureAwait(false);
                }
                catch
                {
                    try
                    {
                        ctx.Response.StatusCode = 503;
                        ctx.Response.Close();
                    }
                    catch { }
                    break;
                }

                try
                {
                    _ = Task.Run(() => HandleRequestAsync(ctx), CancellationToken.None);
                }
                catch
                {
                    try
                    {
                        ctx.Response.Close();
                    }
                    catch { }
                    try
                    {
                        _ = _requestConcurrency.Release();
                    }
                    catch { }
                    throw;
                }
            }
        }

        private static bool IsAllowedOrigin(string? origin)
        {
            return string.IsNullOrWhiteSpace(origin) || (!string.Equals(origin, "null", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri)
                && uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                && (
                    uri.Host.Equals("play-protanki.com", StringComparison.OrdinalIgnoreCase)
                    || uri.Host.EndsWith(".play-protanki.com", StringComparison.OrdinalIgnoreCase)
                ));
        }

        private async Task HandleAdminXmasEventProxyAsync(
            HttpListenerContext ctx,
            string workerPath,
            string payloadJson
        )
        {
            if (!ctx.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 405;
                return;
            }
            if (!IsAuthorizedRequest(ctx.Request))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            if (
                !ChatService.IsAdminDevice
                || !AdminSession.IsAuthenticated
                || string.IsNullOrWhiteSpace(AdminSession.CurrentSecret)
            )
            {
                WriteJsonResponse(
                    ctx,
                    403,
                    new
                    {
                        success = false,
                        error = "Admin session is not logged in inside TextureSwapper.",
                    }
                );
                return;
            }

            try
            {
                using HttpRequestMessage req = new(
                    HttpMethod.Post,
                    $"{Constants.GatekeeperWorkerUrl}{workerPath}"
                );
                req.Content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
                _ = req.Headers.TryAddWithoutValidation("X-Admin-Secret", AdminSession.CurrentSecret);
                _ = req.Headers.TryAddWithoutValidation(
                    "X-Admin-Hwid",
                    HardwareFingerprintHelper.GetMachineHwid()
                );

                using HttpResponseMessage res = await ProfileHttpClient.SendAsync(req);
                string body = await res.Content.ReadAsStringAsync();
                byte[] bytes = Encoding.UTF8.GetBytes(
                    string.IsNullOrWhiteSpace(body) ? "{}" : body
                );
                ctx.Response.StatusCode = (int)res.StatusCode;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to proxy admin xmas event request to {Path}", workerPath);
                WriteJsonResponse(
                    ctx,
                    502,
                    new { success = false, error = "Failed to reach Worker: " + ex.Message }
                );
            }
        }

        private bool IsAuthorizedRequest(HttpListenerRequest request, string? fallbackToken = null)
        {
            string expected = _settingsService.Load().PackIpcToken;
            if (string.IsNullOrWhiteSpace(expected))
            {
                return false;
            }

            string provided = request.Headers["X-PTPack-Token"] ?? fallbackToken ?? string.Empty;
            return provided.Length == expected.Length
                && CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(provided),
                    Encoding.UTF8.GetBytes(expected)
                );
        }

        private async Task HandleRequestAsync(HttpListenerContext ctx)
        {
            try
            {
                string? origin = ctx.Request.Headers["Origin"];
                if (!IsAllowedOrigin(origin))
                {
                    ctx.Response.StatusCode = 403;
                    return;
                }

                if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-voice/mic",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleVoiceMicWebSocketAsync(ctx).ConfigureAwait(false);
                    return;
                }

                if (!string.IsNullOrWhiteSpace(origin))
                {
                    ctx.Response.Headers["Access-Control-Allow-Origin"] = origin;
                    ctx.Response.Headers["Vary"] = "Origin";
                }
                ctx.Response.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
                ctx.Response.Headers["Access-Control-Allow-Headers"] =
                    "Content-Type, X-PTPack-Token";

                if (ctx.Request.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 204;
                    ctx.Response.Close();
                    return;
                }

                if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-status",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }
                    string? pendingMsg = PendingUpdateMessage;
                    string json = JsonSerializer.Serialize(
                        new
                        {
                            pendingUpdate = !string.IsNullOrEmpty(pendingMsg),
                            message = pendingMsg ?? string.Empty,
                        }
                    );
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-ban-status",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }
                    DeviceBanCheckResult banRes = await _deviceBanService.VerifyDeviceStatusAsync(
                        forceRefresh: false
                    );
                    if (banRes.NetworkError && !banRes.IsBanned)
                    {
                        AppSettings? s = _settingsService.Load();
                        if (
                            s?.LastKnownBanActive == true
                            && !(
                                s.LastKnownBanIsTemporary
                                && DateTimeOffset.TryParse(
                                    s.LastKnownBanExpiresAtUtc,
                                    out DateTimeOffset exp
                                )
                                && exp <= DateTimeOffset.UtcNow
                            )
                        )
                        {
                            banRes = new DeviceBanCheckResult
                            {
                                IsBanned = true,
                                IsTemporary = s.LastKnownBanIsTemporary,
                                Reason = s.LastKnownBanReason,
                                ExpiresAt = s.LastKnownBanExpiresAtUtc,
                                Scope = s.LastKnownBanScope,
                            };
                        }
                    }
                    string banJson = JsonSerializer.Serialize(
                        new
                        {
                            isBanned = banRes.IsBanned,
                            reason = banRes.Reason,
                            isTemporary = banRes.IsTemporary,
                            expiresAt = banRes.ExpiresAt,
                            scope = banRes.Scope,
                            networkError = banRes.NetworkError,
                        }
                    );
                    byte[] bytes = Encoding.UTF8.GetBytes(banJson);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-log",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }
                    string level = ctx.Request.QueryString["level"] ?? "error";
                    string message = ctx.Request.QueryString["msg"] ?? string.Empty;

                    if (
                        string.IsNullOrEmpty(message)
                        && ctx.Request.HasEntityBody
                        && ctx.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        byte[] bodyBytes = await ReadRequestBytesAsync(
                                ctx.Request,
                                MaxLogPayloadBytes
                            )
                            .ConfigureAwait(false);
                        string body = Encoding.UTF8.GetString(bodyBytes);
                        if (!string.IsNullOrWhiteSpace(body))
                        {
                            try
                            {
                                using JsonDocument doc = JsonDocument.Parse(body);
                                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                                {
                                    if (
                                        doc.RootElement.TryGetProperty(
                                            "level",
                                            out JsonElement lvlEl
                                        )
                                    )
                                    {
                                        level = lvlEl.GetString() ?? level;
                                    }
                                    if (
                                        doc.RootElement.TryGetProperty("msg", out JsonElement msgEl)
                                    )
                                    {
                                        message = msgEl.GetString() ?? body;
                                    }
                                }
                                else
                                {
                                    message = body;
                                }
                            }
                            catch
                            {
                                message = body;
                            }
                        }
                    }

                    if (
                        !string.IsNullOrWhiteSpace(message)
                        && _settingsService.Load().EnablePackLogListener
                    )
                    {
                        if (message.Length > 2000)
                        {
                            message = message[..2000];
                        }

                        switch (level.ToLowerInvariant())
                        {
                            case "warn":
                            case "warning":
                                Log.Warning("[Client/ProTanki Pack] {Message}", message);
                                break;
                            case "info":
                            case "log":
                                Log.Information("[Client/ProTanki Pack] {Message}", message);
                                break;
                            default:
                                Log.Error("[Client/ProTanki Pack] {Message}", message);
                                break;
                        }
                    }

                    if (ctx.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Response.StatusCode = 200;
                        ctx.Response.ContentType = "image/gif";
                        ctx.Response.OutputStream.Write(TransparentGif, 0, TransparentGif.Length);
                    }
                    else
                    {
                        ctx.Response.StatusCode = 204;
                    }
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-hotkey",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!ctx.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Response.StatusCode = 405;
                        return;
                    }

                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }

                    string requestedKey = string.Empty;

                    if (ctx.Request.HasEntityBody)
                    {
                        byte[] bodyBytes = await ReadRequestBytesAsync(
                                ctx.Request,
                                MaxHotkeyPayloadBytes
                            )
                            .ConfigureAwait(false);
                        string body = Encoding.UTF8.GetString(bodyBytes);
                        if (!string.IsNullOrWhiteSpace(body))
                        {
                            try
                            {
                                using JsonDocument doc = JsonDocument.Parse(body);
                                if (
                                    doc.RootElement.ValueKind == JsonValueKind.Object
                                    && doc.RootElement.TryGetProperty(
                                        "hotkey",
                                        out JsonElement hotkeyEl
                                    )
                                )
                                {
                                    requestedKey = hotkeyEl.GetString() ?? string.Empty;
                                }
                            }
                            catch (JsonException)
                            {
                                if (body.TrimStart().StartsWith('{'))
                                {
                                    ctx.Response.StatusCode = 400;
                                    return;
                                }
                                requestedKey = body.Trim();
                            }
                        }
                    }

                    if (!Constants.IsValidShaderHotkey(requestedKey))
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    string normalized = Constants.NormalizeShaderHotkey(requestedKey);
                    bool hotkeyUpdated = false;
                    bool saveFailed = false;
                    lock (_hotkeyLock)
                    {
                        AppSettings settings = _settingsService.Load();
                        if (
                            !string.Equals(
                                settings.ProTankiPackHotkey,
                                normalized,
                                StringComparison.Ordinal
                            )
                        )
                        {
                            string prev = settings.ProTankiPackHotkey;
                            settings.ProTankiPackHotkey = normalized;
                            if (_settingsService.TrySave(settings))
                            {
                                hotkeyUpdated = true;
                            }
                            else
                            {
                                settings.ProTankiPackHotkey = prev;
                                saveFailed = true;
                            }
                        }
                    }

                    if (saveFailed)
                    {
                        WriteJsonResponse(ctx, 500, new { ok = false, error = "settings_save_failed" });
                        return;
                    }

                    if (hotkeyUpdated)
                    {
                        Log.Information(
                            "[Client/ProTanki Pack] ProTanki Pack menu hotkey synced from client: {Hotkey}",
                            normalized
                        );
                        MenuHotkeyChanged?.Invoke(normalized);
                    }

                    string json = JsonSerializer.Serialize(new { ok = true, hotkey = normalized });
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-translate",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }

                    string q = ctx.Request.QueryString["q"] ?? string.Empty;
                    string tl = (ctx.Request.QueryString["tl"] ?? "en").Trim();
                    string sl = (ctx.Request.QueryString["sl"] ?? "auto").Trim();
                    bool wantRomanize = string.Equals(
                        ctx.Request.QueryString["rm"],
                        "1",
                        StringComparison.Ordinal
                    );
                    if (
                        string.IsNullOrWhiteSpace(q)
                        || q.Length > MaxTranslateQueryLength
                        || !SafeLangRegex.IsMatch(tl)
                        || (
                            !sl.Equals("auto", StringComparison.OrdinalIgnoreCase)
                            && !SafeLangRegex.IsMatch(sl)
                        )
                    )
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    try
                    {
                        string? romanized = null;
                        string translatedText;
                        string srcLang;
                        string provider;

                        if (wantRomanize && !IsInCooldown(ref _gtxCooldownUntilTicks))
                        {
                            try
                            {
                                (string Text, string SrcLang, string Romanized)? rmRes =
                                    await TryTranslateGtxWithRomanizeAsync(q, sl, tl)
                                        .ConfigureAwait(false);
                                if (rmRes != null)
                                {
                                    translatedText = rmRes.Value.Text;
                                    srcLang = rmRes.Value.SrcLang;
                                    romanized = rmRes.Value.Romanized;
                                    provider = "gtx";
                                }
                                else
                                {
                                    (translatedText, srcLang, provider) =
                                        await TranslateWithFallbackAsync(q, sl, tl)
                                            .ConfigureAwait(false);
                                }
                            }
                            catch (HttpRequestException ex)
                                when (ex.StatusCode
                                        is HttpStatusCode.TooManyRequests
                                            or HttpStatusCode.Forbidden
                                )
                            {
                                SetCooldown(ref _gtxCooldownUntilTicks, 30);
                                (translatedText, srcLang, provider) =
                                    await TranslateWithFallbackAsync(q, sl, tl)
                                        .ConfigureAwait(false);
                            }
                            catch
                            {
                                (translatedText, srcLang, provider) =
                                    await TranslateWithFallbackAsync(q, sl, tl)
                                        .ConfigureAwait(false);
                            }
                        }
                        else
                        {
                            (translatedText, srcLang, provider) =
                                await TranslateWithFallbackAsync(q, sl, tl).ConfigureAwait(false);
                        }

                        string outJson = JsonSerializer.Serialize(
                            new
                            {
                                text = translatedText,
                                srcLang,
                                provider,
                                romanized,
                            }
                        );
                        byte[] bytes = Encoding.UTF8.GetBytes(outJson);
                        ctx.Response.StatusCode = 200;
                        ctx.Response.ContentType = "application/json; charset=utf-8";
                        ctx.Response.Headers["Cache-Control"] = "no-store";
                        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    }
                    catch (Exception ex)
                    {
                        Log.Debug(ex, "Local translate proxy failed.");
                        ctx.Response.StatusCode = 502;
                    }
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-translate-batch",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!ctx.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Response.StatusCode = 405;
                        return;
                    }

                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }

                    if (!ctx.Request.HasEntityBody)
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    byte[] rawBodyBytes = await ReadRequestBytesAsync(ctx.Request, 65_536)
                        .ConfigureAwait(false);
                    string rawBody = Encoding.UTF8.GetString(rawBodyBytes);

                    if (string.IsNullOrWhiteSpace(rawBody))
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    string tl = "en";
                    string sl = "auto";
                    List<string> rawItems = [];

                    try
                    {
                        using JsonDocument bodyDoc = JsonDocument.Parse(rawBody);
                        if (bodyDoc.RootElement.ValueKind != JsonValueKind.Object)
                        {
                            ctx.Response.StatusCode = 400;
                            return;
                        }

                        if (
                            bodyDoc.RootElement.TryGetProperty("tl", out JsonElement tlEl)
                            && tlEl.ValueKind == JsonValueKind.String
                        )
                        {
                            tl = tlEl.GetString() ?? "en";
                        }

                        if (
                            bodyDoc.RootElement.TryGetProperty("sl", out JsonElement slEl)
                            && slEl.ValueKind == JsonValueKind.String
                        )
                        {
                            sl = slEl.GetString() ?? "auto";
                        }

                        if (
                            !bodyDoc.RootElement.TryGetProperty("items", out JsonElement itemsEl)
                            || itemsEl.ValueKind != JsonValueKind.Array
                        )
                        {
                            ctx.Response.StatusCode = 400;
                            return;
                        }

                        foreach (JsonElement itemEl in itemsEl.EnumerateArray())
                        {
                            if (rawItems.Count >= MaxBatchItems)
                            {
                                break;
                            }

                            string val =
                                itemEl.ValueKind == JsonValueKind.String
                                    ? (itemEl.GetString() ?? string.Empty).Trim()
                                    : string.Empty;
                            if (val.Length > MaxBatchItemLength)
                            {
                                val = val[..MaxBatchItemLength];
                            }
                            rawItems.Add(val);
                        }
                    }
                    catch
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    tl = tl.Trim();
                    sl = sl.Trim();
                    if (
                        rawItems.Count == 0
                        || !SafeLangRegex.IsMatch(tl)
                        || (
                            !sl.Equals("auto", StringComparison.OrdinalIgnoreCase)
                            && !SafeLangRegex.IsMatch(sl)
                        )
                    )
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    (string Text, string SrcLang, string Provider, string? Error)[] results = await TranslateBatchWithFallbackAsync(rawItems, sl, tl)
                        .ConfigureAwait(false);

                    string outJson = JsonSerializer.Serialize(
                        new
                        {
                            results = results.Select(r => new
                            {
                                text = r.Text,
                                srcLang = r.SrcLang,
                                provider = r.Provider,
                                error = r.Error,
                            }),
                        }
                    );
                    byte[] bytes = Encoding.UTF8.GetBytes(outJson);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-translit",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }

                    string q = (ctx.Request.QueryString["q"] ?? string.Empty).Trim();
                    string itc = (ctx.Request.QueryString["itc"] ?? string.Empty).Trim();
                    bool validItc = itc
                        is "ar-t-i0-und"
                            or "zh-t-i0-pinyin"
                            or "hi-t-i0-und"
                            or "fa-t-i0-und"
                            or "el-t-i0-und"
                            or "he-t-i0-und";
                    if (string.IsNullOrWhiteSpace(q) || q.Length > 500 || !validItc)
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    try
                    {
                        string url =
                            $"https://inputtools.google.com/request?text={Uri.EscapeDataString(q)}&itc={Uri.EscapeDataString(itc)}&num=1&cp=0&cs=1&ie=utf-8&oe=utf-8";
                        using HttpResponseMessage resp = await TranslateHttpClient
                            .GetAsync(url)
                            .ConfigureAwait(false);
                        _ = resp.EnsureSuccessStatusCode();
                        string rawJson = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        using JsonDocument doc = JsonDocument.Parse(rawJson);
                        string converted = string.Empty;
                        if (
                            doc.RootElement.ValueKind == JsonValueKind.Array
                            && doc.RootElement.GetArrayLength() >= 2
                            && string.Equals(
                                doc.RootElement[0].GetString(),
                                "SUCCESS",
                                StringComparison.OrdinalIgnoreCase
                            )
                            && doc.RootElement[1].ValueKind == JsonValueKind.Array
                            && doc.RootElement[1].GetArrayLength() > 0
                        )
                        {
                            JsonElement first = doc.RootElement[1][0];
                            if (
                                first.ValueKind == JsonValueKind.Array
                                && first.GetArrayLength() >= 2
                                && first[1].ValueKind == JsonValueKind.Array
                                && first[1].GetArrayLength() > 0
                            )
                            {
                                converted = first[1][0].GetString() ?? string.Empty;
                            }
                        }

                        WriteJsonResponse(ctx, 200, new { text = converted });
                    }
                    catch (Exception ex)
                    {
                        Log.Debug(ex, "Local translit proxy failed.");
                        ctx.Response.StatusCode = 502;
                    }
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-translate-ai",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!ctx.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Response.StatusCode = 405;
                        return;
                    }
                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }
                    if (!ctx.Request.HasEntityBody)
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    byte[] bodyBytes = await ReadRequestBytesAsync(ctx.Request, 16_384)
                        .ConfigureAwait(false);
                    string rawBody = Encoding.UTF8.GetString(bodyBytes);
                    string text = string.Empty;
                    string tl = "en";
                    string apiKey = string.Empty;
                    string model = "gemini-2.0-flash";
                    try
                    {
                        using JsonDocument bodyDoc = JsonDocument.Parse(rawBody);
                        if (bodyDoc.RootElement.ValueKind != JsonValueKind.Object)
                        {
                            ctx.Response.StatusCode = 400;
                            return;
                        }
                        if (bodyDoc.RootElement.TryGetProperty("text", out JsonElement tEl) && tEl.ValueKind == JsonValueKind.String)
                        {
                            text = (tEl.GetString() ?? string.Empty).Trim();
                        }
                        if (bodyDoc.RootElement.TryGetProperty("tl", out JsonElement tlEl) && tlEl.ValueKind == JsonValueKind.String)
                        {
                            tl = (tlEl.GetString() ?? "en").Trim();
                        }
                        if (bodyDoc.RootElement.TryGetProperty("apiKey", out JsonElement kEl) && kEl.ValueKind == JsonValueKind.String)
                        {
                            apiKey = (kEl.GetString() ?? string.Empty).Trim();
                        }
                        if (bodyDoc.RootElement.TryGetProperty("model", out JsonElement mEl) && mEl.ValueKind == JsonValueKind.String)
                        {
                            string requestedModel = (mEl.GetString() ?? string.Empty).Trim();
                            if (!string.IsNullOrEmpty(requestedModel))
                            {
                                model = requestedModel;
                            }
                        }
                    }
                    catch
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    bool safeModel = model.Length is >= 3 and <= 64
                        && model.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.');
                    if (
                        string.IsNullOrWhiteSpace(text)
                        || text.Length > 1000
                        || !SafeLangRegex.IsMatch(tl)
                        || string.IsNullOrWhiteSpace(apiKey)
                        || apiKey.Length > 200
                        || apiKey.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
                        || !safeModel
                    )
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    try
                    {
                        string prompt =
                            $"Translate this ProTanki Online game chat message to language code '{tl}'. "
                            + "Understand gaming slang, typos, and romanized text (Pinyin, Arabizi, Latin-script Georgian/Russian/Arabic/etc.). "
                            + "Preserve @mentions, [CLAN] tags, URLs, and emoticons. "
                            + "Return ONLY the translated text with no quotes or explanation:\n"
                            + text;
                        string reqJson = JsonSerializer.Serialize(
                            new
                            {
                                contents = new[]
                                {
                                    new
                                    {
                                        parts = new[] { new { text = prompt } },
                                    },
                                },
                                generationConfig = new
                                {
                                    temperature = 0.2,
                                    maxOutputTokens = 256,
                                },
                            }
                        );
                        string endpoint =
                            $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
                        using HttpRequestMessage req = new(HttpMethod.Post, endpoint)
                        {
                            Content = new StringContent(reqJson, Encoding.UTF8, "application/json"),
                        };
                        _ = req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);

                        using HttpResponseMessage resp = await TranslateHttpClient
                            .SendAsync(req)
                            .ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            int status = (int)resp.StatusCode;
                            WriteJsonResponse(
                                ctx,
                                status is 400 or 401 or 403 or 404 or 429 ? status : 502,
                                new { error = $"Gemini HTTP {status}" }
                            );
                            return;
                        }

                        string respRaw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        using JsonDocument respDoc = JsonDocument.Parse(respRaw);
                        string translated = string.Empty;
                        if (
                            respDoc.RootElement.TryGetProperty("candidates", out JsonElement cands)
                            && cands.ValueKind == JsonValueKind.Array
                            && cands.GetArrayLength() > 0
                            && cands[0].TryGetProperty("content", out JsonElement contentEl)
                            && contentEl.TryGetProperty("parts", out JsonElement partsEl)
                            && partsEl.ValueKind == JsonValueKind.Array
                            && partsEl.GetArrayLength() > 0
                            && partsEl[0].TryGetProperty("text", out JsonElement outTextEl)
                            && outTextEl.ValueKind == JsonValueKind.String
                        )
                        {
                            translated = (outTextEl.GetString() ?? string.Empty).Trim();
                        }

                        if (string.IsNullOrEmpty(translated))
                        {
                            WriteJsonResponse(ctx, 502, new { error = "Empty AI response" });
                            return;
                        }

                        WriteJsonResponse(
                            ctx,
                            200,
                            new
                            {
                                text = translated,
                                srcLang = "ai",
                                provider = "gemini",
                            }
                        );
                    }
                    catch (Exception ex)
                    {
                        Log.Debug(ex, "Local Gemini translate proxy failed.");
                        ctx.Response.StatusCode = 502;
                    }
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-translate-clear",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!ctx.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Response.StatusCode = 405;
                        return;
                    }

                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }

                    int cleared = TranslateCache.Count;
                    TranslateCache.Clear();
                    _ = Interlocked.Exchange(ref _edgeCooldownUntilTicks, 0);
                    _ = Interlocked.Exchange(ref _clients5CooldownUntilTicks, 0);
                    _ = Interlocked.Exchange(ref _gtxCooldownUntilTicks, 0);
                    _ = Interlocked.Exchange(ref _myMemoryCooldownUntilTicks, 0);
                    _ = Interlocked.Exchange(ref _lingvaCooldownUntilTicks, 0);
                    WriteJsonResponse(ctx, 200, new { ok = true, cleared });
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-xmas-status",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }
                    try
                    {
                        using HttpResponseMessage res = await ProfileHttpClient.GetAsync(
                            $"{Constants.GatekeeperWorkerUrl}/xmas-event/status?t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"
                        );
                        string body = await res.Content.ReadAsStringAsync();
                        byte[] bytes = Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                        ctx.Response.StatusCode = (int)res.StatusCode;
                        ctx.Response.ContentType = "application/json; charset=utf-8";
                        ctx.Response.Headers["Cache-Control"] = "no-store";
                        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    }
                    catch (Exception ex)
                    {
                        WriteJsonResponse(ctx, 502, new { active = false, error = ex.Message });
                    }
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-xmas-trigger",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleAdminXmasEventProxyAsync(ctx, "/xmas-event/trigger", "{\"leadSec\":5,\"durationSec\":90}");
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-xmas-stop",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleAdminXmasEventProxyAsync(ctx, "/xmas-event/stop", "{}");
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-logs",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }

                    string fileName = string.Empty;
                    string content;
                    try
                    {
                        string logPath = App.CurrentLogFilePath;
                        if (!string.IsNullOrEmpty(logPath) && File.Exists(logPath))
                        {
                            fileName = Path.GetFileName(logPath);
                            using FileStream fs = new(
                                logPath,
                                FileMode.Open,
                                FileAccess.Read,
                                FileShare.ReadWrite
                            );
                            const long maxBytes = 100_000;
                            bool truncated = fs.Length > maxBytes;
                            if (truncated)
                            {
                                _ = fs.Seek(-maxBytes, SeekOrigin.End);
                            }

                            using StreamReader reader = new(fs, Encoding.UTF8);
                            content = reader.ReadToEnd();
                            if (truncated)
                            {
                                int firstNl = content.IndexOf('\n');
                                if (firstNl >= 0 && firstNl + 1 < content.Length)
                                {
                                    content = content[(firstNl + 1)..];
                                }
                            }
                        }
                        else
                        {
                            content = "No log file found.";
                        }
                    }
                    catch (Exception ex)
                    {
                        content = "Error reading log file: " + ex.Message;
                    }

                    string json = JsonSerializer.Serialize(
                        new
                        {
                            ok = true,
                            file = fileName,
                            content,
                        }
                    );
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-nickname",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleNicknameReportAsync(ctx).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-profile",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleProfileProxyAsync(ctx, isTop: false).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-top",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleProfileProxyAsync(ctx, isTop: true).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/patch-report",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    if (!IsAuthorizedRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = 403;
                        return;
                    }

                    string reportPath = Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        "Backups",
                        "Html5",
                        "last_patch_report.json"
                    );

                    PatchRunReport? report = null;
                    string? readError = null;
                    if (File.Exists(reportPath))
                    {
                        try
                        {
                            string raw = File.ReadAllText(reportPath, Encoding.UTF8);
                            report = JsonSerializer.Deserialize<PatchRunReport>(raw);
                        }
                        catch (Exception ex)
                        {
                            readError = ex.Message;
                        }
                    }

                    string json = JsonSerializer.Serialize(
                        new
                        {
                            ok = true,
                            report,
                            error = readError,
                        }
                    );
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                    ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.StartsWith(
                        "/ptpack-replay/video/",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleReplayVideoRequestAsync(ctx).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.StartsWith(
                        "/ptpack-replay/",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleReplayRequestAsync(ctx).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.StartsWith(
                        "/ptpack-history/",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleHistoryArchiveRequestAsync(ctx).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.StartsWith(
                        "/ptpack-swapper/",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandlePackSwapperRequestAsync(ctx).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.StartsWith(
                        "/ptpack-license/",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandlePackLicenseRequestAsync(ctx).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-voice/token",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleVoiceTokenRequestAsync(ctx).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.Equals(
                        "/ptpack-voice/devices",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleVoiceDevicesRequestAsync(ctx).ConfigureAwait(false);
                }
                else if (
                    ctx.Request.Url?.AbsolutePath.StartsWith(
                        "/ptpack-automation/",
                        StringComparison.OrdinalIgnoreCase
                    ) == true
                )
                {
                    await HandleAutomationSoundRequestAsync(ctx).ConfigureAwait(false);
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                }
            }
            catch (InvalidDataException)
            {
                try
                {
                    ctx.Response.StatusCode = 413;
                }
                catch { }
            }
            catch (JsonException)
            {
                try
                {
                    ctx.Response.StatusCode = 400;
                }
                catch { }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Unhandled error handling ProTanki Pack IPC request.");
                try
                {
                    ctx.Response.StatusCode = 500;
                }
                catch { }
            }
            finally
            {
                try
                {
                    ctx.Response.Close();
                }
                catch { }
                try
                {
                    _ = _requestConcurrency.Release();
                }
                catch { }
            }
        }

        private bool IsBattleReplayPremiumAllowed(HttpListenerContext ctx)
        {
            if (_premiumService?.IsPremiumUnlocked ?? false)
            {
                return true;
            }

            WriteJsonResponse(
                ctx,
                403,
                new { ok = false, error = "Battle Replay requires Premium." }
            );
            return false;
        }

        private async Task HandleReplayRequestAsync(HttpListenerContext ctx)
        {
            if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
            {
                ctx.Response.StatusCode = 403;
                return;
            }

            if (!IsBattleReplayPremiumAllowed(ctx))
            {
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath ?? string.Empty;
            string method = ctx.Request.HttpMethod;

            if (path.Equals("/ptpack-replay/start", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                byte[] body = await ReadRequestBytesAsync(ctx.Request, 65_536)
                    .ConfigureAwait(false);
                ReplayStorageService.ReplayStartRequest? req =
                    body.Length > 0
                        ? JsonSerializer.Deserialize<ReplayStorageService.ReplayStartRequest>(
                            body,
                            CaseInsensitiveJsonOptions
                        )
                        : new ReplayStorageService.ReplayStartRequest();
                string replayId = _replayStorage.StartSession(
                    req ?? new ReplayStorageService.ReplayStartRequest()
                );
                WriteJsonResponse(ctx, 200, new { ok = true, replayId });
                return;
            }

            if (path.Equals("/ptpack-replay/chunk", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                string id = ctx.Request.QueryString["id"] ?? string.Empty;
                if (!ReplayStorageService.IsSafeReplayId(id))
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }

                byte[] chunk = await ReadRequestBytesAsync(
                        ctx.Request,
                        ReplayStorageService.MaxChunkBytes
                    )
                    .ConfigureAwait(false);
                if (!_replayStorage.AppendChunk(id, chunk))
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 204;
                return;
            }

            if (path.Equals("/ptpack-replay/finish", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                string id = ctx.Request.QueryString["id"] ?? string.Empty;
                if (!ReplayStorageService.IsSafeReplayId(id))
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }

                byte[] body = await ReadRequestBytesAsync(ctx.Request, 4 * 1024 * 1024)
                    .ConfigureAwait(false);
                ReplayStorageService.ReplayFinishRequest? req =
                    body.Length > 0
                        ? JsonSerializer.Deserialize<ReplayStorageService.ReplayFinishRequest>(
                            body,
                            CaseInsensitiveJsonOptions
                        )
                        : new ReplayStorageService.ReplayFinishRequest();
                ReplayStorageService.ReplayIndexEntry? entry = _replayStorage.FinishSession(
                    id,
                    req ?? new ReplayStorageService.ReplayFinishRequest()
                );
                if (entry == null)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                WriteJsonResponse(ctx, 200, new { ok = true, entry });
                return;
            }

            if (path.Equals("/ptpack-replay/abort", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string id = ctx.Request.QueryString["id"] ?? string.Empty;
                _replayStorage.AbortSession(id);
                ctx.Response.StatusCode = 204;
                return;
            }

            if (path.Equals("/ptpack-replay/list", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                List<ReplayStorageService.ReplayIndexEntry> replays = _replayStorage.ListReplays();
                WriteJsonResponse(ctx, 200, new { ok = true, replays });
                return;
            }

            if (path.Equals("/ptpack-replay/get", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string id = ctx.Request.QueryString["id"] ?? string.Empty;
                byte[]? raw = _replayStorage.ReadDecompressedReplay(id);
                if (raw == null)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.ContentLength64 = raw.Length;
                await ctx.Response.OutputStream.WriteAsync(raw).ConfigureAwait(false);
                return;
            }

            if (path.Equals("/ptpack-replay/pin", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string id = ctx.Request.QueryString["id"] ?? string.Empty;
                bool pinned = string.Equals(
                    ctx.Request.QueryString["pinned"],
                    "1",
                    StringComparison.Ordinal
                );
                if (!_replayStorage.SetPinned(id, pinned))
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                WriteJsonResponse(ctx, 200, new { ok = true, pinned });
                return;
            }

            if (path.Equals("/ptpack-replay/delete", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string id = ctx.Request.QueryString["id"] ?? string.Empty;
                if (!_replayStorage.DeleteReplay(id))
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                WriteJsonResponse(ctx, 200, new { ok = true });
                return;
            }

            if (path.Equals("/ptpack-replay/export", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string id = ctx.Request.QueryString["id"] ?? string.Empty;
                bool stripChat = string.Equals(
                    ctx.Request.QueryString["stripChat"],
                    "1",
                    StringComparison.Ordinal
                );
                byte[]? zstdBytes = _replayStorage.ExportReplayBytes(id, stripChat);
                if (zstdBytes == null)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.Headers["Content-Disposition"] =
                    $"attachment; filename=\"{id}.ptreplay\"";
                ctx.Response.ContentLength64 = zstdBytes.Length;
                await ctx.Response.OutputStream.WriteAsync(zstdBytes).ConfigureAwait(false);
                return;
            }

            if (path.Equals("/ptpack-replay/import", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                byte[] zstdBytes = await ReadRequestBytesAsync(ctx.Request, 32 * 1024 * 1024)
                    .ConfigureAwait(false);
                ReplayStorageService.ReplayIndexEntry? entry = _replayStorage.ImportReplay(
                    zstdBytes
                );
                if (entry == null)
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                WriteJsonResponse(ctx, 200, new { ok = true, entry });
                return;
            }

            if (path.Equals("/ptpack-replay/save-trimmed", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                byte[] rawPtrp = await ReadRequestBytesAsync(
                        ctx.Request,
                        ReplayStorageService.MaxUncompressedReplayBytes
                    )
                    .ConfigureAwait(false);
                ReplayStorageService.ReplayIndexEntry? entry = _replayStorage.SaveConstructedReplay(
                    rawPtrp
                );
                if (entry == null)
                {
                    Log.Warning("Failed to save trimmed replay ({Bytes} bytes).", rawPtrp.Length);
                    WriteJsonResponse(
                        ctx,
                        400,
                        new { ok = false, error = "Invalid or empty trimmed replay payload." }
                    );
                    return;
                }
                Log.Information(
                    "Saved trimmed replay {ReplayId} ({DurationMs} ms, {CompressedBytes} bytes).",
                    entry.ReplayId,
                    entry.DurationMs,
                    entry.CompressedBytes
                );
                WriteJsonResponse(ctx, 200, new { ok = true, entry });
                return;
            }

            if (path.Equals("/ptpack-replay/share", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string id = ctx.Request.QueryString["id"] ?? string.Empty;
                if (!ReplayStorageService.IsSafeReplayId(id))
                {
                    WriteJsonResponse(ctx, 400, new { ok = false, error = "Invalid replay ID." });
                    return;
                }
                bool stripChat = !string.Equals(
                    ctx.Request.QueryString["stripChat"],
                    "0",
                    StringComparison.Ordinal
                );

                ReplayStorageService.ReplayIndexEntry? entry = _replayStorage.GetReplayEntry(id);
                if (entry == null)
                {
                    WriteJsonResponse(ctx, 404, new { ok = false, error = "Replay not found." });
                    return;
                }

                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (
                    !string.IsNullOrWhiteSpace(entry.ShareCode)
                    && entry.ShareExpiresAt.HasValue
                    && entry.ShareExpiresAt.Value > nowMs + 60_000
                    && entry.ShareStrippedChat == stripChat
                )
                {
                    WriteJsonResponse(
                        ctx,
                        200,
                        new
                        {
                            ok = true,
                            code = entry.ShareCode,
                            expiresAt = entry.ShareExpiresAt.Value,
                            sizeBytes = entry.CompressedBytes,
                            cached = true,
                        }
                    );
                    return;
                }

                byte[]? zstdBytes = _replayStorage.ExportReplayBytes(id, stripChat);
                if (zstdBytes == null)
                {
                    WriteJsonResponse(ctx, 404, new { ok = false, error = "Replay not found." });
                    return;
                }
                if (zstdBytes.Length > ReplayStorageService.MaxSharedReplayBytes)
                {
                    double mb = zstdBytes.Length / (1024.0 * 1024.0);
                    WriteJsonResponse(
                        ctx,
                        413,
                        new
                        {
                            ok = false,
                            error = $"Replay is {mb:F1} MB (max 12 MB). Use TRIM in the replay HUD to share a highlight clip.",
                        }
                    );
                    return;
                }

                string hwid = _deviceBanService.GetDeviceHardwareId();
                string metaJson = JsonSerializer.Serialize(
                    new
                    {
                        mapName = entry.MapName,
                        mode = entry.Mode,
                        durationMs = entry.DurationMs,
                        recorderUserId = entry.RecorderUserId,
                        trimmed = entry.Trimmed,
                        clientBuildFingerprint = entry.ClientBuildFingerprint,
                        formatVersion = ReplayStorageService.FormatVersion,
                    }
                );

                try
                {
                    using HttpRequestMessage workerReq = new(
                        HttpMethod.Post,
                        $"{Constants.GatekeeperWorkerUrl}/replays/share"
                    );
                    _ = workerReq.Headers.TryAddWithoutValidation(
                        "X-Api-Key",
                        Constants.GatekeeperClientAppId
                    );
                    _ = workerReq.Headers.TryAddWithoutValidation("X-HWID", hwid);
                    _ = workerReq.Headers.TryAddWithoutValidation("X-Replay-Meta", metaJson);
                    ByteArrayContent content = new(zstdBytes);
                    content.Headers.ContentType = new MediaTypeHeaderValue(
                        "application/octet-stream"
                    );
                    workerReq.Content = content;

                    using HttpResponseMessage workerRes = await ReplayShareHttpClient
                        .SendAsync(workerReq)
                        .ConfigureAwait(false);
                    string respText = await workerRes
                        .Content.ReadAsStringAsync()
                        .ConfigureAwait(false);

                    if (!workerRes.IsSuccessStatusCode)
                    {
                        Log.Warning(
                            "Replay share upload rejected by worker for {ReplayId}: HTTP {Status} {Body}",
                            id,
                            (int)workerRes.StatusCode,
                            respText
                        );
                        WriteRawJsonOrError(
                            ctx,
                            (int)workerRes.StatusCode,
                            respText,
                            "Share upload failed."
                        );
                        return;
                    }

                    using JsonDocument doc = JsonDocument.Parse(respText);
                    string? code = doc.RootElement.TryGetProperty("code", out JsonElement codeEl)
                        ? codeEl.GetString()
                        : null;
                    long expiresAt = doc.RootElement.TryGetProperty(
                        "expiresAt",
                        out JsonElement expEl
                    )
                        ? expEl.GetInt64()
                        : nowMs + (7L * 24 * 60 * 60 * 1000);
                    long sizeBytes = doc.RootElement.TryGetProperty(
                        "sizeBytes",
                        out JsonElement szEl
                    )
                        ? szEl.GetInt64()
                        : zstdBytes.Length;

                    if (!string.IsNullOrWhiteSpace(code))
                    {
                        _ = _replayStorage.SetShareInfo(id, code, expiresAt, stripChat);
                        Log.Information(
                            "Shared replay {ReplayId} -> {Code} ({SizeBytes} bytes).",
                            id,
                            code,
                            sizeBytes
                        );
                    }

                    WriteJsonResponse(
                        ctx,
                        200,
                        new
                        {
                            ok = true,
                            code,
                            expiresAt,
                            sizeBytes,
                            cached = false,
                        }
                    );
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to upload shared replay {ReplayId}.", id);
                    WriteJsonResponse(
                        ctx,
                        502,
                        new { ok = false, error = "Could not reach replay share server." }
                    );
                }
                return;
            }

            if (path.Equals("/ptpack-replay/share-meta", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string rawCode = (ctx.Request.QueryString["code"] ?? string.Empty)
                    .Trim()
                    .ToUpperInvariant();
                if (!SafeShareCodeRegex.IsMatch(rawCode))
                {
                    WriteJsonResponse(
                        ctx,
                        400,
                        new { ok = false, error = "Invalid code format (expected PT-XXXX-XXXX)." }
                    );
                    return;
                }

                try
                {
                    using HttpRequestMessage workerReq = new(
                        HttpMethod.Get,
                        $"{Constants.GatekeeperWorkerUrl}/replays/share/{rawCode}/meta"
                    );
                    _ = workerReq.Headers.TryAddWithoutValidation(
                        "X-Api-Key",
                        Constants.GatekeeperClientAppId
                    );
                    using HttpResponseMessage workerRes = await ReplayShareHttpClient
                        .SendAsync(workerReq)
                        .ConfigureAwait(false);
                    string respText = await workerRes
                        .Content.ReadAsStringAsync()
                        .ConfigureAwait(false);
                    WriteRawJsonOrError(
                        ctx,
                        (int)workerRes.StatusCode,
                        respText,
                        "Replay code not found or expired."
                    );
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to fetch shared replay meta for {Code}.", rawCode);
                    WriteJsonResponse(
                        ctx,
                        502,
                        new { ok = false, error = "Could not reach replay share server." }
                    );
                }
                return;
            }

            if (path.Equals("/ptpack-replay/import-code", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string rawCode = (ctx.Request.QueryString["code"] ?? string.Empty)
                    .Trim()
                    .ToUpperInvariant();
                if (!SafeShareCodeRegex.IsMatch(rawCode))
                {
                    WriteJsonResponse(
                        ctx,
                        400,
                        new { ok = false, error = "Invalid code format (expected PT-XXXX-XXXX)." }
                    );
                    return;
                }

                try
                {
                    using HttpRequestMessage workerReq = new(
                        HttpMethod.Get,
                        $"{Constants.GatekeeperWorkerUrl}/replays/share/{rawCode}"
                    );
                    _ = workerReq.Headers.TryAddWithoutValidation(
                        "X-Api-Key",
                        Constants.GatekeeperClientAppId
                    );
                    using CancellationTokenSource replayCts = new(TimeSpan.FromSeconds(30));
                    using HttpResponseMessage workerRes = await ReplayShareHttpClient
                        .SendAsync(
                            workerReq,
                            HttpCompletionOption.ResponseHeadersRead,
                            replayCts.Token
                        )
                        .ConfigureAwait(false);
                    if (!workerRes.IsSuccessStatusCode)
                    {
                        const int MaxErrorBytes = 64 * 1024;
                        await using Stream errStream = await workerRes
                            .Content.ReadAsStreamAsync(replayCts.Token)
                            .ConfigureAwait(false);
                        using MemoryStream errMs = new();
                        byte[] errBuf = new byte[4096];
                        int errTotal = 0;
                        int errRead;
                        while (
                            errTotal < MaxErrorBytes
                            && (
                                errRead = await errStream
                                    .ReadAsync(
                                        errBuf.AsMemory(
                                            0,
                                            Math.Min(errBuf.Length, MaxErrorBytes - errTotal)
                                        ),
                                        replayCts.Token
                                    )
                                    .ConfigureAwait(false)
                            ) > 0
                        )
                        {
                            errMs.Write(errBuf, 0, errRead);
                            errTotal += errRead;
                        }
                        string errBody = Encoding.UTF8.GetString(errMs.ToArray());
                        WriteRawJsonOrError(
                            ctx,
                            (int)workerRes.StatusCode,
                            errBody,
                            "Replay code not found or expired."
                        );
                        return;
                    }

                    if (
                        workerRes.Content.Headers.ContentLength.HasValue
                        && workerRes.Content.Headers.ContentLength.Value
                            > ReplayStorageService.MaxSharedReplayBytes
                    )
                    {
                        WriteJsonResponse(
                            ctx,
                            413,
                            new { ok = false, error = "Downloaded replay exceeds 12 MB limit." }
                        );
                        return;
                    }

                    await using Stream stream = await workerRes
                        .Content.ReadAsStreamAsync(replayCts.Token)
                        .ConfigureAwait(false);
                    using MemoryStream ms = new();
                    byte[] buf = new byte[32768];
                    int total = 0;
                    int read;
                    while (
                        (read = await stream.ReadAsync(buf, replayCts.Token).ConfigureAwait(false))
                        > 0
                    )
                    {
                        total += read;
                        if (total > ReplayStorageService.MaxSharedReplayBytes)
                        {
                            WriteJsonResponse(
                                ctx,
                                413,
                                new { ok = false, error = "Downloaded replay exceeds 12 MB limit." }
                            );
                            return;
                        }
                        ms.Write(buf, 0, read);
                    }

                    ReplayStorageService.ReplayIndexEntry? entry = _replayStorage.ImportReplay(
                        ms.ToArray()
                    );
                    if (entry == null)
                    {
                        WriteJsonResponse(
                            ctx,
                            400,
                            new
                            {
                                ok = false,
                                error = "Downloaded replay file is invalid or corrupted.",
                            }
                        );
                        return;
                    }

                    WriteJsonResponse(ctx, 200, new { ok = true, entry });
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to import shared replay code {Code}.", rawCode);
                    WriteJsonResponse(
                        ctx,
                        502,
                        new { ok = false, error = "Could not download shared replay." }
                    );
                }
                return;
            }

            ctx.Response.StatusCode = 404;
        }

        private async Task HandleReplayVideoRequestAsync(HttpListenerContext ctx)
        {
            if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
            {
                ctx.Response.StatusCode = 403;
                return;
            }

            if (!IsBattleReplayPremiumAllowed(ctx))
            {
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath ?? string.Empty;
            string method = ctx.Request.HttpMethod;

            if (
                path.Equals("/ptpack-replay/video/capabilities", StringComparison.OrdinalIgnoreCase)
            )
            {
                if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                WriteJsonResponse(ctx, 200, _replayVideoExport.GetCapabilities());
                return;
            }

            if (
                path.Equals(
                    "/ptpack-replay/video/install-ffmpeg",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                WriteJsonResponse(ctx, 200, _replayVideoExport.StartFfmpegInstall());
                return;
            }

            if (path.Equals("/ptpack-replay/video/start", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                byte[] body = await ReadRequestBytesAsync(ctx.Request, 16_384)
                    .ConfigureAwait(false);
                string? fileBaseName = null;
                string? videoCodec = null;
                int fps = 60;
                if (body.Length > 0)
                {
                    using JsonDocument doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("fileBaseName", out JsonElement bEl))
                    {
                        fileBaseName = bEl.GetString();
                    }

                    if (doc.RootElement.TryGetProperty("videoCodec", out JsonElement cEl))
                    {
                        videoCodec = cEl.GetString();
                    }

                    if (
                        doc.RootElement.TryGetProperty("fps", out JsonElement fEl)
                        && fEl.TryGetInt32(out int parsedFps)
                    )
                    {
                        fps = parsedFps;
                    }
                }
                string sessionId = _replayVideoExport.StartSession(fileBaseName, videoCodec, fps);
                WriteJsonResponse(ctx, 200, new { ok = true, sessionId });
                return;
            }

            if (path.Equals("/ptpack-replay/video/chunk", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string sid = ctx.Request.QueryString["session"] ?? string.Empty;
                if (!ReplayVideoExportService.IsSafeSessionId(sid))
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                byte[] chunk = await ReadRequestBytesAsync(
                        ctx.Request,
                        ReplayVideoExportService.MaxChunkBytes
                    )
                    .ConfigureAwait(false);
                if (!_replayVideoExport.AppendChunk(sid, chunk))
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 204;
                return;
            }

            if (path.Equals("/ptpack-replay/video/finish", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string sid = ctx.Request.QueryString["session"] ?? string.Empty;
                if (!ReplayVideoExportService.IsSafeSessionId(sid))
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                string format = ctx.Request.QueryString["format"] ?? "mp4";
                using CancellationTokenSource finishCts = new(TimeSpan.FromMinutes(20));
                ReplayVideoExportService.VideoFinishResult res = await _replayVideoExport
                    .FinishAndConvertAsync(sid, format, finishCts.Token)
                    .ConfigureAwait(false);
                WriteJsonResponse(ctx, res.Ok ? 200 : 400, res);
                return;
            }

            if (path.Equals("/ptpack-replay/video/abort", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string sid = ctx.Request.QueryString["session"] ?? string.Empty;
                if (ReplayVideoExportService.IsSafeSessionId(sid))
                {
                    _replayVideoExport.AbortSession(sid);
                }
                ctx.Response.StatusCode = 204;
                return;
            }

            if (path.Equals("/ptpack-replay/video/open-folder", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                byte[] body = await ReadRequestBytesAsync(ctx.Request, 16_384)
                    .ConfigureAwait(false);
                string? filePath = null;
                if (body.Length > 0)
                {
                    using JsonDocument doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("filePath", out JsonElement pEl))
                    {
                        filePath = pEl.GetString();
                    }
                }
                bool opened = _replayVideoExport.OpenOutputFolder(filePath);
                WriteJsonResponse(ctx, 200, new { ok = opened });
                return;
            }

            if (
                path.Equals(
                    "/ptpack-replay/video/offline/start",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                byte[] body = await ReadRequestBytesAsync(ctx.Request, 16_384)
                    .ConfigureAwait(false);
                string? fileBaseName = null;
                string? streamFormat = null;
                string? videoCodec = null;
                int width = 1280;
                int height = 720;
                int fps = 60;
                bool hasAudio = false;
                int audioSampleRate = 48000;
                int audioChannels = 2;
                if (body.Length > 0)
                {
                    using JsonDocument doc = JsonDocument.Parse(body);
                    JsonElement root = doc.RootElement;
                    if (root.TryGetProperty("fileBaseName", out JsonElement bEl))
                    {
                        fileBaseName = bEl.GetString();
                    }

                    if (root.TryGetProperty("streamFormat", out JsonElement sfEl))
                    {
                        streamFormat = sfEl.GetString();
                    }

                    if (root.TryGetProperty("videoCodec", out JsonElement vcEl))
                    {
                        videoCodec = vcEl.GetString();
                    }

                    if (root.TryGetProperty("width", out JsonElement wEl) && wEl.TryGetInt32(out int w))
                    {
                        width = w;
                    }

                    if (root.TryGetProperty("height", out JsonElement hEl) && hEl.TryGetInt32(out int h))
                    {
                        height = h;
                    }

                    if (root.TryGetProperty("fps", out JsonElement fEl) && fEl.TryGetInt32(out int f))
                    {
                        fps = f;
                    }

                    if (
                        root.TryGetProperty("hasAudio", out JsonElement aEl)
                        && aEl.ValueKind is JsonValueKind.True or JsonValueKind.False
                    )
                    {
                        hasAudio = aEl.GetBoolean();
                    }

                    if (
                        root.TryGetProperty("audioSampleRate", out JsonElement srEl)
                        && srEl.TryGetInt32(out int sr)
                    )
                    {
                        audioSampleRate = sr;
                    }

                    if (
                        root.TryGetProperty("audioChannels", out JsonElement chEl)
                        && chEl.TryGetInt32(out int ch)
                    )
                    {
                        audioChannels = ch;
                    }
                }
                try
                {
                    string sessionId = _replayVideoExport.StartOfflineSession(
                        fileBaseName,
                        streamFormat,
                        videoCodec,
                        width,
                        height,
                        fps,
                        hasAudio,
                        audioSampleRate,
                        audioChannels
                    );
                    WriteJsonResponse(ctx, 200, new { ok = true, sessionId });
                }
                catch (ArgumentException ex)
                {
                    WriteJsonResponse(ctx, 400, new { ok = false, error = ex.Message });
                }
                return;
            }

            if (
                path.Equals(
                    "/ptpack-replay/video/offline/chunk",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string sid = ctx.Request.QueryString["session"] ?? string.Empty;
                if (!ReplayVideoExportService.IsSafeSessionId(sid))
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                string kind = ctx.Request.QueryString["kind"] ?? "video";
                bool isAudio = kind.Equals("audio", StringComparison.OrdinalIgnoreCase);
                byte[] chunk = await ReadRequestBytesAsync(
                        ctx.Request,
                        ReplayVideoExportService.MaxChunkBytes
                    )
                    .ConfigureAwait(false);
                if (!_replayVideoExport.AppendOfflineChunk(sid, isAudio, chunk))
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 204;
                return;
            }

            if (
                path.Equals(
                    "/ptpack-replay/video/offline/finish",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string sid = ctx.Request.QueryString["session"] ?? string.Empty;
                if (!ReplayVideoExportService.IsSafeSessionId(sid))
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                string format = ctx.Request.QueryString["format"] ?? "mp4";
                using CancellationTokenSource finishCts = new(TimeSpan.FromMinutes(20));
                ReplayVideoExportService.VideoFinishResult res = await _replayVideoExport
                    .FinishOfflineAndMuxAsync(sid, format, finishCts.Token)
                    .ConfigureAwait(false);
                WriteJsonResponse(ctx, res.Ok ? 200 : 400, res);
                return;
            }

            if (
                path.Equals(
                    "/ptpack-replay/video/offline/abort",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                string sid = ctx.Request.QueryString["session"] ?? string.Empty;
                if (ReplayVideoExportService.IsSafeSessionId(sid))
                {
                    _replayVideoExport.AbortOfflineSession(sid);
                }
                ctx.Response.StatusCode = 204;
                return;
            }

            ctx.Response.StatusCode = 404;
        }

        private async Task HandleHistoryArchiveRequestAsync(HttpListenerContext ctx)
        {
            if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
            {
                ctx.Response.StatusCode = 403;
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath ?? string.Empty;
            string method = ctx.Request.HttpMethod;
            string historyDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TextureSwapper",
                "BattleHistory"
            );

            if (path.Equals("/ptpack-history/archive", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                byte[] body;
                try
                {
                    body = await ReadRequestBytesAsync(ctx.Request, MaxHistoryArchiveBytes)
                        .ConfigureAwait(false);
                }
                catch (InvalidDataException)
                {
                    ctx.Response.StatusCode = 413;
                    return;
                }

                if (body.Length == 0)
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }

                string key;
                byte[] recordBytes;
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(body);
                    if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    if (
                        !doc.RootElement.TryGetProperty("key", out JsonElement keyEl)
                        || keyEl.ValueKind != JsonValueKind.String
                    )
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    key = keyEl.GetString() ?? string.Empty;
                    if (!SafeHistoryKeyRegex.IsMatch(key))
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    if (
                        !doc.RootElement.TryGetProperty("record", out JsonElement recordEl)
                        || recordEl.ValueKind == JsonValueKind.Undefined
                        || recordEl.ValueKind == JsonValueKind.Null
                    )
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    recordBytes = Encoding.UTF8.GetBytes(recordEl.GetRawText());
                }
                catch
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }

                int count;
                try
                {
                    lock (HistorySync)
                    {
                        _ = Directory.CreateDirectory(historyDir);
                        string targetPath = Path.Combine(historyDir, $"{key}.json");
                        string tmpPath = Path.Combine(historyDir, $"{key}.{Guid.NewGuid():N}.tmp");
                        try
                        {
                            File.WriteAllBytes(tmpPath, recordBytes);
                            File.Move(tmpPath, targetPath, overwrite: true);
                        }
                        catch
                        {
                            try
                            {
                                if (File.Exists(tmpPath))
                                {
                                    File.Delete(tmpPath);
                                }
                            }
                            catch { }
                            throw;
                        }

                        DirectoryInfo dirInfo = new(historyDir);
                        FileInfo[] files = dirInfo.GetFiles("*.json");
                        if (files.Length > MaxHistoryFiles)
                        {
                            foreach (
                                FileInfo oldFile in files
                                    .OrderBy(f => f.LastWriteTimeUtc)
                                    .Take(files.Length - MaxHistoryFiles)
                            )
                            {
                                try
                                {
                                    oldFile.Delete();
                                }
                                catch { }
                            }

                            files = dirInfo.GetFiles("*.json");
                        }

                        count = files.Length;
                    }
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Failed to archive battle history entry {Key}.", key);
                    ctx.Response.StatusCode = 500;
                    return;
                }

                WriteJsonResponse(
                    ctx,
                    200,
                    new
                    {
                        ok = true,
                        key,
                        count,
                    }
                );
                return;
            }

            if (path.Equals("/ptpack-history/get", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                string key = ctx.Request.QueryString["key"] ?? string.Empty;
                if (!SafeHistoryKeyRegex.IsMatch(key))
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }

                JsonElement record;
                bool found;
                lock (HistorySync)
                {
                    string filePath = Path.Combine(historyDir, $"{key}.json");
                    if (!File.Exists(filePath))
                    {
                        found = false;
                        record = default;
                    }
                    else
                    {
                        try
                        {
                            byte[] raw = File.ReadAllBytes(filePath);
                            using JsonDocument doc = JsonDocument.Parse(raw);
                            record = doc.RootElement.Clone();
                            found = true;
                        }
                        catch
                        {
                            found = false;
                            record = default;
                        }
                    }
                }

                if (!found)
                {
                    WriteJsonResponse(ctx, 404, new { ok = false });
                    return;
                }

                WriteJsonResponse(
                    ctx,
                    200,
                    new
                    {
                        ok = true,
                        key,
                        record,
                    }
                );
                return;
            }

            if (path.Equals("/ptpack-history/status", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                int count = 0;
                long totalBytes = 0;
                lock (HistorySync)
                {
                    if (Directory.Exists(historyDir))
                    {
                        FileInfo[] files = new DirectoryInfo(historyDir).GetFiles("*.json");
                        count = files.Length;
                        totalBytes = files.Sum(f => f.Length);
                    }
                }

                WriteJsonResponse(
                    ctx,
                    200,
                    new
                    {
                        ok = true,
                        count,
                        totalBytes,
                    }
                );
                return;
            }

            if (path.Equals("/ptpack-history/delete", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                if (string.Equals(ctx.Request.QueryString["all"], "1", StringComparison.Ordinal))
                {
                    int failedCount = 0;
                    lock (HistorySync)
                    {
                        if (Directory.Exists(historyDir))
                        {
                            foreach (
                                FileInfo file in new DirectoryInfo(historyDir).GetFiles("*.json")
                            )
                            {
                                try
                                {
                                    file.Delete();
                                }
                                catch (Exception ex)
                                {
                                    failedCount++;
                                    Log.Debug(ex, "Failed to delete battle history file {File}.", file.Name);
                                }
                            }
                        }
                    }

                    WriteJsonResponse(ctx, failedCount > 0 ? 500 : 200, new { ok = failedCount == 0, failedCount });
                    return;
                }

                string key = ctx.Request.QueryString["key"] ?? string.Empty;
                if (!SafeHistoryKeyRegex.IsMatch(key))
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }

                lock (HistorySync)
                {
                    string filePath = Path.Combine(historyDir, $"{key}.json");
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                }

                WriteJsonResponse(ctx, 200, new { ok = true });
                return;
            }

            ctx.Response.StatusCode = 404;
        }

        private static async Task<byte[]> ReadRequestBytesAsync(
            HttpListenerRequest request,
            int maxBytes
        )
        {
            if (!request.HasEntityBody)
            {
                return [];
            }

            using MemoryStream ms = new();
            byte[] buffer = new byte[32768];
            int total = 0;
            int read;
            while ((read = await request.InputStream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw new InvalidDataException("Request payload exceeds limit.");
                }
                ms.Write(buffer, 0, read);
            }
            return ms.ToArray();
        }

        private static void WriteJsonNodeResponse(
            HttpListenerContext ctx,
            int statusCode,
            JsonObject obj
        )
        {
            byte[] bytes = Encoding.UTF8.GetBytes(obj.ToJsonString());
            ctx.Response.StatusCode = statusCode;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
        }

        private static async Task<JsonDocument> ReadJsonBodyAsync(
            HttpListenerRequest request,
            int maxBytes
        )
        {
            byte[] raw = await ReadRequestBytesAsync(request, maxBytes).ConfigureAwait(false);
            return raw.Length == 0 ? JsonDocument.Parse("{}") : JsonDocument.Parse(raw);
        }

        private async Task HandlePackSwapperRequestAsync(HttpListenerContext ctx)
        {
            if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
            {
                ctx.Response.StatusCode = 403;
                return;
            }

            if (!ChatService.IsAdminDevice)
            {
                WriteJsonResponse(ctx, 403, new { ok = false, error = "Admin access required." });
                return;
            }

            if (_packSwapperService == null)
            {
                WriteJsonResponse(
                    ctx,
                    503,
                    new { ok = false, error = "PackSwapperService is unavailable." }
                );
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath ?? string.Empty;
            string method = ctx.Request.HttpMethod;

            if (path.Equals("/ptpack-swapper/status", StringComparison.OrdinalIgnoreCase))
            {
                WriteJsonNodeResponse(ctx, 200, _packSwapperService.GetStatusJson());
                return;
            }

            if (path.Equals("/ptpack-swapper/catalog", StringComparison.OrdinalIgnoreCase))
            {
                bool refresh = ctx.Request.QueryString["refresh"] == "1";
                WriteJsonNodeResponse(ctx, 200, _packSwapperService.GetCatalogJson(refresh));
                return;
            }

            if (path.Equals("/ptpack-swapper/backup-orig", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                if (!long.TryParse(ctx.Request.QueryString["id"], out long resId) || resId <= 0)
                {
                    WriteJsonResponse(ctx, 400, new { ok = false, error = "Invalid resource id." });
                    return;
                }
                byte[] raw = await ReadRequestBytesAsync(
                        ctx.Request,
                        PackSwapperService.MaxOriginalBntBytes
                    )
                    .ConfigureAwait(false);
                bool saved = _packSwapperService.SaveOriginalBntIfMissing(resId, raw);
                WriteJsonResponse(ctx, saved ? 200 : 400, new { ok = saved, resourceId = resId });
                return;
            }

            if (path.Equals("/ptpack-swapper/resource", StringComparison.OrdinalIgnoreCase))
            {
                if (!long.TryParse(ctx.Request.QueryString["id"], out long resId) || resId <= 0)
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                byte[]? bytes = _packSwapperService.GetLiveSwappedBntBytes(resId);
                if (bytes == null)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                return;
            }

            if (path.Equals("/ptpack-swapper/orig-bnt", StringComparison.OrdinalIgnoreCase))
            {
                if (!long.TryParse(ctx.Request.QueryString["id"], out long resId) || resId <= 0)
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                byte[]? bytes = _packSwapperService.GetOriginalBntBytes(resId);
                if (bytes == null)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                return;
            }

            if (path.Equals("/ptpack-swapper/orig", StringComparison.OrdinalIgnoreCase))
            {
                if (!long.TryParse(ctx.Request.QueryString["id"], out long resId) || resId <= 0)
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                string file = ctx.Request.QueryString["file"] ?? string.Empty;
                byte[]? bytes = _packSwapperService.GetOriginalEntryBytes(resId, file);
                if (bytes == null)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                return;
            }

            if (path.Equals("/ptpack-swapper/repo-asset", StringComparison.OrdinalIgnoreCase))
            {
                string relPath = ctx.Request.QueryString["path"] ?? string.Empty;
                (byte[] Bytes, string ContentType)? asset = _packSwapperService.GetRepoAssetBytes(relPath);
                if (!asset.HasValue)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = asset.Value.ContentType;
                ctx.Response.Headers["Cache-Control"] = "private, max-age=3600";
                ctx.Response.OutputStream.Write(asset.Value.Bytes, 0, asset.Value.Bytes.Length);
                return;
            }

            if (path.Equals("/ptpack-swapper/apply", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 2 * 1024 * 1024)
                    .ConfigureAwait(false);
                JsonObject res = await _packSwapperService
                    .ApplyItemAsync(doc.RootElement)
                    .ConfigureAwait(false);
                WriteJsonNodeResponse(ctx, 200, res);
                return;
            }

            if (path.Equals("/ptpack-swapper/apply-custom", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 16 * 1024 * 1024)
                    .ConfigureAwait(false);
                JsonObject res = await _packSwapperService
                    .ApplyCustomTargetsAsync(doc.RootElement)
                    .ConfigureAwait(false);
                WriteJsonNodeResponse(ctx, 200, res);
                return;
            }

            if (path.Equals("/ptpack-swapper/remove", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 1024 * 1024)
                    .ConfigureAwait(false);
                WriteJsonNodeResponse(ctx, 200, _packSwapperService.RemoveItem(doc.RootElement));
                return;
            }

            if (path.Equals("/ptpack-swapper/reset", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                WriteJsonNodeResponse(ctx, 200, _packSwapperService.ResetAll());
                return;
            }

            if (path.Equals("/ptpack-swapper/props/texture", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 1024 * 1024)
                    .ConfigureAwait(false);
                WriteJsonNodeResponse(
                    ctx,
                    200,
                    _packSwapperService.GetPropOriginalTexture(doc.RootElement)
                );
                return;
            }

            if (path.Equals("/ptpack-swapper/props/apply", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 16 * 1024 * 1024)
                    .ConfigureAwait(false);
                WriteJsonNodeResponse(
                    ctx,
                    200,
                    _packSwapperService.ApplyCustomPropTexture(doc.RootElement)
                );
                return;
            }

            if (path.Equals("/ptpack-swapper/props/apply-lc", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 1024 * 1024)
                    .ConfigureAwait(false);
                WriteJsonNodeResponse(
                    ctx,
                    200,
                    _packSwapperService.ApplyLcPropPack(doc.RootElement)
                );
                return;
            }

            if (path.Equals("/ptpack-swapper/shot-lighting", StringComparison.OrdinalIgnoreCase))
            {
                if (method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 1024 * 1024)
                        .ConfigureAwait(false);
                    WriteJsonNodeResponse(
                        ctx,
                        200,
                        _packSwapperService.UpdateShotLighting(doc.RootElement)
                    );
                }
                else
                {
                    WriteJsonNodeResponse(
                        ctx,
                        200,
                        _packSwapperService.BuildShotLightingStatusObject()
                    );
                }
                return;
            }

            if (path.Equals("/ptpack-swapper/other-filters", StringComparison.OrdinalIgnoreCase))
            {
                if (method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 1024 * 1024)
                        .ConfigureAwait(false);
                    WriteJsonNodeResponse(
                        ctx,
                        200,
                        _packSwapperService.UpdateOtherFilters(doc.RootElement)
                    );
                }
                else
                {
                    WriteJsonNodeResponse(
                        ctx,
                        200,
                        _packSwapperService.BuildOtherFiltersStatusObject()
                    );
                }
                return;
            }

            ctx.Response.StatusCode = 404;
        }

        private async Task HandleVoiceTokenRequestAsync(HttpListenerContext ctx)
        {
            if (!ctx.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 405;
                return;
            }
            string? origin = ctx.Request.Headers["Origin"];
            if (string.IsNullOrWhiteSpace(origin) || !IsAllowedOrigin(origin))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            if (!IsAuthorizedRequest(ctx.Request))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            DeviceBanCheckResult banRes = await _deviceBanService
                .VerifyDeviceStatusAsync(forceRefresh: false)
                .ConfigureAwait(false);
            if (banRes.IsBanned)
            {
                WriteJsonResponse(ctx, 403, new { ok = false, error = "Device is banned." });
                return;
            }

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            lock (_voiceTokenLock)
            {
                if (
                    _cachedVoiceTokenJson != null
                    && nowMs < _cachedVoiceTokenCacheUntilMs
                )
                {
                    byte[] cachedBytes = Encoding.UTF8.GetBytes(_cachedVoiceTokenJson);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                    ctx.Response.OutputStream.Write(cachedBytes, 0, cachedBytes.Length);
                    return;
                }
            }

            try
            {
                string hwid = HardwareFingerprintHelper.GetMachineHwid();
                using HttpRequestMessage req = new(
                    HttpMethod.Post,
                    $"{Constants.GatekeeperWorkerUrl}/voice/token"
                );
                _ = req.Headers.TryAddWithoutValidation("X-Api-Key", Constants.GatekeeperClientAppId);
                _ = req.Headers.TryAddWithoutValidation("X-HWID", hwid);
                req.Content = new StringContent("{}", Encoding.UTF8, "application/json");

                using HttpResponseMessage res = await ProfileHttpClient.SendAsync(req).ConfigureAwait(false);
                string body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (res.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(body))
                {
                    long cacheUntil = nowMs + 60_000;
                    try
                    {
                        using JsonDocument doc = JsonDocument.Parse(body);
                        bool capReached =
                            doc.RootElement.TryGetProperty("capReached", out JsonElement capEl)
                            && capEl.ValueKind == JsonValueKind.True;
                        if (
                            !capReached
                            && doc.RootElement.TryGetProperty("exp", out JsonElement expEl)
                            && expEl.TryGetInt64(out long expMs)
                        )
                        {
                            cacheUntil = Math.Max(nowMs + 60_000, expMs - 3_600_000);
                        }
                    }
                    catch
                    {
                        // Leave short TTL on unexpected JSON shape
                    }

                    lock (_voiceTokenLock)
                    {
                        _cachedVoiceTokenJson = body;
                        _cachedVoiceTokenCacheUntilMs = cacheUntil;
                    }
                }

                byte[] bytes = Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                ctx.Response.StatusCode = (int)res.StatusCode;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to fetch voice chat token from Worker.");
                WriteJsonResponse(ctx, 502, new { ok = false, error = "Voice token service unreachable." });
            }
        }

        private async Task HandleVoiceDevicesRequestAsync(HttpListenerContext ctx)
        {
            if (!ctx.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 405;
                return;
            }
            string? origin = ctx.Request.Headers["Origin"];
            if (string.IsNullOrWhiteSpace(origin) || !IsAllowedOrigin(origin))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            if (!IsAuthorizedRequest(ctx.Request))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            DeviceBanCheckResult banRes = await _deviceBanService
                .VerifyDeviceStatusAsync(forceRefresh: false)
                .ConfigureAwait(false);
            if (banRes.IsBanned)
            {
                WriteJsonResponse(ctx, 403, new { ok = false, error = "Device is banned." });
                return;
            }

            List<DesktopMicDeviceInfo> devices = DesktopMicCaptureSession.ListInputDevices();
            WriteJsonResponse(
                ctx,
                200,
                new
                {
                    ok = true,
                    devices = devices.Select(d => new { deviceId = d.DeviceId, label = d.Label }),
                }
            );
        }

        private async Task HandleVoiceMicWebSocketAsync(HttpListenerContext ctx)
        {
            string? origin = ctx.Request.Headers["Origin"];
            if (string.IsNullOrWhiteSpace(origin) || !IsAllowedOrigin(origin))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            if (!ctx.Request.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = 426;
                return;
            }
            DeviceBanCheckResult banRes = await _deviceBanService
                .VerifyDeviceStatusAsync(forceRefresh: false)
                .ConfigureAwait(false);
            if (banRes.IsBanned)
            {
                WriteJsonResponse(ctx, 403, new { ok = false, error = "Device is banned." });
                return;
            }

            string? deviceId = ctx.Request.QueryString["device"];
            if (!DesktopMicCaptureSession.TryOpen(deviceId, out DesktopMicCaptureSession? mic, out string? micErr) || mic == null)
            {
                Log.Warning("Desktop mic bridge failed to open microphone: {Error}", micErr);
                WriteJsonResponse(ctx, 503, new { ok = false, error = micErr ?? "Microphone unavailable." });
                return;
            }

            using DesktopMicCaptureSession capture = mic;
            using CancellationTokenSource sessionCts = CancellationTokenSource.CreateLinkedTokenSource(
                _cts?.Token ?? CancellationToken.None
            );
            CancellationTokenSource? previousCts;
            lock (_voiceMicLock)
            {
                previousCts = _activeVoiceMicCts;
                _activeVoiceMicCts = sessionCts;
            }
            if (previousCts != null)
            {
                try
                {
                    previousCts.Cancel();
                }
                catch { }
            }

            System.Net.WebSockets.HttpListenerWebSocketContext wsCtx;
            try
            {
                wsCtx = await ctx.AcceptWebSocketAsync(subProtocol: null).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to accept desktop mic WebSocket.");
                lock (_voiceMicLock)
                {
                    if (ReferenceEquals(_activeVoiceMicCts, sessionCts))
                    {
                        _activeVoiceMicCts = null;
                    }
                }
                return;
            }

            System.Net.WebSockets.WebSocket ws = wsCtx.WebSocket;
            Log.Information("Desktop mic bridge started (rate={Rate}Hz, device={Device}).", capture.SampleRate, string.IsNullOrWhiteSpace(deviceId) ? "default" : deviceId);

            try
            {
                string metaJson = JsonSerializer.Serialize(
                    new
                    {
                        type = "meta",
                        sampleRate = capture.SampleRate,
                        channels = capture.Channels,
                    }
                );
                byte[] metaBytes = Encoding.UTF8.GetBytes(metaJson);
                await ws.SendAsync(
                        new ArraySegment<byte>(metaBytes),
                        System.Net.WebSockets.WebSocketMessageType.Text,
                        endOfMessage: true,
                        sessionCts.Token
                    )
                    .ConfigureAwait(false);

                Task recvWatch = Task.Run(
                    async () =>
                    {
                        byte[] rxBuf = new byte[256];
                        try
                        {
                            while (
                                !sessionCts.IsCancellationRequested
                                && ws.State == System.Net.WebSockets.WebSocketState.Open
                            )
                            {
                                System.Net.WebSockets.WebSocketReceiveResult r =
                                    await ws.ReceiveAsync(
                                            new ArraySegment<byte>(rxBuf),
                                            sessionCts.Token
                                        )
                                        .ConfigureAwait(false);
                                if (r.MessageType == System.Net.WebSockets.WebSocketMessageType.Close)
                                {
                                    break;
                                }
                            }
                        }
                        catch { }
                        finally
                        {
                            try
                            {
                                sessionCts.Cancel();
                            }
                            catch { }
                        }
                    },
                    CancellationToken.None
                );

                await foreach (
                    byte[] pcmChunk in capture.Reader.ReadAllAsync(sessionCts.Token).ConfigureAwait(false)
                )
                {
                    if (ws.State != System.Net.WebSockets.WebSocketState.Open)
                    {
                        break;
                    }
                    await ws.SendAsync(
                            new ArraySegment<byte>(pcmChunk),
                            System.Net.WebSockets.WebSocketMessageType.Binary,
                            endOfMessage: true,
                            sessionCts.Token
                        )
                        .ConfigureAwait(false);
                }

                await recvWatch.ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (System.Net.WebSockets.WebSocketException) { }
            catch (Exception ex)
            {
                Log.Debug(ex, "Desktop mic bridge session ended.");
            }
            finally
            {
                lock (_voiceMicLock)
                {
                    if (ReferenceEquals(_activeVoiceMicCts, sessionCts))
                    {
                        _activeVoiceMicCts = null;
                    }
                }
                if (
                    ws.State == System.Net.WebSockets.WebSocketState.Open
                    || ws.State == System.Net.WebSockets.WebSocketState.CloseReceived
                )
                {
                    try
                    {
                        using CancellationTokenSource closeCts = new(TimeSpan.FromMilliseconds(500));
                        await ws.CloseAsync(
                                System.Net.WebSockets.WebSocketCloseStatus.NormalClosure,
                                "closed",
                                closeCts.Token
                            )
                            .ConfigureAwait(false);
                    }
                    catch { }
                }
                Log.Information("Desktop mic bridge stopped and microphone released.");
            }
        }

        private async Task HandlePackLicenseRequestAsync(HttpListenerContext ctx)
        {
            if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
            {
                ctx.Response.StatusCode = 403;
                return;
            }

            if (_premiumService == null || _packSwapperService == null)
            {
                WriteJsonResponse(
                    ctx,
                    503,
                    new { ok = false, error = "License service is unavailable." }
                );
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath ?? string.Empty;
            string method = ctx.Request.HttpMethod;

            if (path.Equals("/ptpack-license/status", StringComparison.OrdinalIgnoreCase))
            {
                JsonObject res = _packSwapperService.BuildPremiumStatusObject();
                res["ok"] = true;
                WriteJsonNodeResponse(ctx, 200, res);
                return;
            }

            if (path.Equals("/ptpack-license/activate", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 64 * 1024)
                    .ConfigureAwait(false);
                string key =
                    doc.RootElement.TryGetProperty("licenseKey", out JsonElement kEl)
                    && kEl.ValueKind == JsonValueKind.String
                        ? kEl.GetString() ?? string.Empty
                        : string.Empty;
                string nick =
                    doc.RootElement.TryGetProperty("nickname", out JsonElement nEl)
                    && nEl.ValueKind == JsonValueKind.String
                        ? nEl.GetString() ?? string.Empty
                        : string.Empty;
                if (string.IsNullOrWhiteSpace(nick))
                {
                    nick = _settingsService.Load().UserNickname;
                }
                if (string.IsNullOrWhiteSpace(nick))
                {
                    nick = Environment.UserName;
                }

                PremiumActivationResult actRes = await _premiumService
                    .ActivatePremiumKeyAsync(key, nick)
                    .ConfigureAwait(false);
                JsonObject outObj = new()
                {
                    ["ok"] = actRes.Success,
                    ["message"] = actRes.Success ? "Premium activated!" : actRes.ErrorMessage,
                    ["error"] = actRes.Success ? string.Empty : actRes.ErrorMessage,
                    ["premium"] = _packSwapperService.BuildPremiumStatusObject(),
                };
                WriteJsonNodeResponse(ctx, 200, outObj);
                return;
            }

            if (path.Equals("/ptpack-license/trial", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                using JsonDocument doc = await ReadJsonBodyAsync(ctx.Request, 64 * 1024)
                    .ConfigureAwait(false);
                string nick =
                    doc.RootElement.TryGetProperty("nickname", out JsonElement nEl)
                    && nEl.ValueKind == JsonValueKind.String
                        ? nEl.GetString() ?? string.Empty
                        : string.Empty;

                PremiumActivationResult trialRes = await _premiumService
                    .StartFreeTrialAsync(nick)
                    .ConfigureAwait(false);
                JsonObject outObj = new()
                {
                    ["ok"] = trialRes.Success,
                    ["message"] = trialRes.Success
                        ? "3-day free trial activated!"
                        : trialRes.ErrorMessage,
                    ["error"] = trialRes.Success ? string.Empty : trialRes.ErrorMessage,
                    ["premium"] = _packSwapperService.BuildPremiumStatusObject(),
                };
                WriteJsonNodeResponse(ctx, 200, outObj);
                return;
            }

            if (path.Equals("/ptpack-license/sync", StringComparison.OrdinalIgnoreCase))
            {
                bool force = ctx.Request.QueryString["force"] == "1";
                AppSettings settings = _settingsService.Load();
                _ = await _premiumService
                    .CheckAndSyncAssignedLicenseAsync(settings, forceSync: force)
                    .ConfigureAwait(false);
                JsonObject statusObj = _packSwapperService.BuildPremiumStatusObject();
                statusObj["ok"] = true;
                WriteJsonNodeResponse(ctx, 200, statusObj);
                return;
            }

            ctx.Response.StatusCode = 404;
        }

        private static void WriteJsonResponse(HttpListenerContext ctx, int statusCode, object obj)
        {
            string json = JsonSerializer.Serialize(
                obj,
                CamelCaseJsonOptions
            );
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            ctx.Response.StatusCode = statusCode;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
        }

        private static void WriteRawJsonOrError(
            HttpListenerContext ctx,
            int statusCode,
            string rawBody,
            string fallbackError
        )
        {
            if (!string.IsNullOrWhiteSpace(rawBody))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(rawBody);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        byte[] rawBytes = Encoding.UTF8.GetBytes(rawBody);
                        ctx.Response.StatusCode = statusCode;
                        ctx.Response.ContentType = "application/json; charset=utf-8";
                        ctx.Response.Headers["Cache-Control"] = "no-store";
                        ctx.Response.OutputStream.Write(rawBytes, 0, rawBytes.Length);
                        return;
                    }
                }
                catch { }
            }
            WriteJsonResponse(ctx, statusCode, new { ok = false, error = fallbackError });
        }

        private static bool IsInCooldown(ref long cooldownTicks)
        {
            long until = Interlocked.Read(ref cooldownTicks);
            return until > DateTime.UtcNow.Ticks;
        }

        private static void SetCooldown(ref long cooldownTicks, int seconds)
        {
            long target = DateTime.UtcNow.AddSeconds(seconds).Ticks;
            _ = Interlocked.Exchange(ref cooldownTicks, target);
        }

        private static void PruneTranslateCache()
        {
            if (Interlocked.CompareExchange(ref _pruneRunning, 1, 0) != 0)
            {
                return;
            }

            try
            {
                DateTime now = DateTime.UtcNow;
                foreach (KeyValuePair<string, (string Text, string SrcLang, DateTime ExpiresUtc)> kvp in TranslateCache)
                {
                    if (kvp.Value.ExpiresUtc <= now)
                    {
                        _ = TranslateCache.TryRemove(kvp.Key, out _);
                    }
                }

                if (TranslateCache.Count < MaxTranslateCacheEntries)
                {
                    return;
                }

                int removeCount = Math.Max(1, TranslateCache.Count / 4);
                IEnumerable<string> oldestKeys = TranslateCache
                    .ToArray()
                    .OrderBy(kvp => kvp.Value.ExpiresUtc)
                    .Take(removeCount)
                    .Select(kvp => kvp.Key);

                foreach (string key in oldestKeys)
                {
                    _ = TranslateCache.TryRemove(key, out _);
                }
            }
            finally
            {
                Volatile.Write(ref _pruneRunning, 0);
            }
        }

        private static void CacheTranslation(string cacheKey, string text, string srcLang)
        {
            if (TranslateCache.Count >= MaxTranslateCacheEntries)
            {
                PruneTranslateCache();
            }

            TranslateCache[cacheKey] = (text, srcLang, DateTime.UtcNow.AddHours(6));
        }

        private static async Task<(
            string Text,
            string SrcLang,
            string Provider,
            string? Error
        )[]> TranslateBatchWithFallbackAsync(List<string> items, string sl, string tl)
        {
            string normSl = string.IsNullOrWhiteSpace(sl) ? "auto" : sl.Trim();
            string normTl = string.IsNullOrWhiteSpace(tl) ? "en" : tl.Trim();
            (string Text, string SrcLang, string Provider, string? Error)[] output = new (string Text, string SrcLang, string Provider, string? Error)[
                items.Count
            ];
            DateTime now = DateTime.UtcNow;

            Dictionary<string, List<int>> pendingByText = new(StringComparer.Ordinal);
            List<string> distinctMisses = [];

            for (int i = 0; i < items.Count; i++)
            {
                string item = items[i];
                if (string.IsNullOrWhiteSpace(item))
                {
                    output[i] = (string.Empty, string.Empty, "skip", null);
                    continue;
                }

                string cacheKey = $"{normSl}|{normTl}|{item}";
                if (TranslateCache.TryGetValue(cacheKey, out (string Text, string SrcLang, DateTime ExpiresUtc) cached) && cached.ExpiresUtc > now)
                {
                    output[i] = (cached.Text, cached.SrcLang, "cache", null);
                    continue;
                }

                if (!pendingByText.TryGetValue(item, out List<int>? indices))
                {
                    indices = [];
                    pendingByText[item] = indices;
                    distinctMisses.Add(item);
                }
                indices.Add(i);
            }

            void ResolveMiss(string text, string translated, string srcLang, string provider)
            {
                if (!pendingByText.TryGetValue(text, out List<int>? indices))
                {
                    return;
                }

                CacheTranslation($"{normSl}|{normTl}|{text}", translated, srcLang);
                foreach (int idx in indices)
                {
                    output[idx] = (translated, srcLang, provider, null);
                }
                _ = pendingByText.Remove(text);
            }

            if (distinctMisses.Count > 0 && !IsInCooldown(ref _edgeCooldownUntilTicks))
            {
                try
                {
                    List<(string Text, string SrcLang)?>? edgeResults = await TryTranslateEdgeBatchAsync(
                            distinctMisses,
                            normSl,
                            normTl
                        )
                        .ConfigureAwait(false);
                    if (edgeResults != null)
                    {
                        for (int i = 0; i < distinctMisses.Count && i < edgeResults.Count; i++)
                        {
                            (string Text, string SrcLang)? res = edgeResults[i];
                            if (res.HasValue && !string.IsNullOrEmpty(res.Value.Text))
                            {
                                ResolveMiss(
                                    distinctMisses[i],
                                    res.Value.Text,
                                    res.Value.SrcLang,
                                    "edge"
                                );
                            }
                        }
                    }
                }
                catch (HttpRequestException ex)
                    when (ex.StatusCode is HttpStatusCode.TooManyRequests)
                {
                    SetCooldown(ref _edgeCooldownUntilTicks, 30);
                    Log.Debug(ex, "Edge batch rate-limited; cooling down for 30s.");
                }
                catch (HttpRequestException ex)
                    when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    SetCooldown(ref _edgeCooldownUntilTicks, 60);
                    Log.Debug(ex, "Edge batch auth/forbidden; cooling down for 60s.");
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Edge batch translate attempt failed.");
                }
            }

            if (pendingByText.Count > 0 && !IsInCooldown(ref _clients5CooldownUntilTicks))
            {
                List<string> remaining = [.. pendingByText.Keys];
                int totalChars = remaining.Sum(s => s.Length);
                if (totalChars <= 1500)
                {
                    try
                    {
                        List<(string Text, string SrcLang)?>? c5Results = await TryTranslateClients5BatchAsync(
                                remaining,
                                normSl,
                                normTl
                            )
                            .ConfigureAwait(false);
                        if (c5Results != null)
                        {
                            for (int i = 0; i < remaining.Count && i < c5Results.Count; i++)
                            {
                                (string Text, string SrcLang)? res = c5Results[i];
                                if (res.HasValue && !string.IsNullOrEmpty(res.Value.Text))
                                {
                                    ResolveMiss(
                                        remaining[i],
                                        res.Value.Text,
                                        res.Value.SrcLang,
                                        "clients5"
                                    );
                                }
                            }
                        }
                    }
                    catch (HttpRequestException ex)
                        when (ex.StatusCode
                                is HttpStatusCode.TooManyRequests
                                    or HttpStatusCode.Forbidden
                        )
                    {
                        SetCooldown(ref _clients5CooldownUntilTicks, 30);
                        Log.Debug(ex, "Clients5 batch rate-limited; cooling down for 30s.");
                    }
                    catch (Exception ex)
                    {
                        Log.Debug(ex, "Clients5 batch translate attempt failed.");
                    }
                }
            }

            if (pendingByText.Count > 0)
            {
                List<string> remaining = [.. pendingByText.Keys];
                Task[] tasks =
                [
                    .. remaining.Select(async text =>
                    {
                        await BatchFallbackThrottle.WaitAsync().ConfigureAwait(false);
                        try
                        {
                            (string? Text, string? SrcLang, string? Provider) =
                                await TranslateWithFallbackAsync(text, normSl, normTl)
                                    .ConfigureAwait(false);
                            lock (output)
                            {
                                if (pendingByText.TryGetValue(text, out List<int>? indices))
                                {
                                    foreach (int idx in indices)
                                    {
                                        output[idx] = (Text, SrcLang, Provider, null);
                                    }
                                    _ = pendingByText.Remove(text);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            lock (output)
                            {
                                if (pendingByText.TryGetValue(text, out List<int>? indices))
                                {
                                    foreach (int idx in indices)
                                    {
                                        output[idx] = (
                                            string.Empty,
                                            string.Empty,
                                            string.Empty,
                                            ex.Message
                                        );
                                    }
                                    _ = pendingByText.Remove(text);
                                }
                            }
                        }
                        finally
                        {
                            _ = BatchFallbackThrottle.Release();
                        }
                    }),
                ];

                await Task.WhenAll(tasks).ConfigureAwait(false);
            }

            return output;
        }

        private static async Task<(
            string Text,
            string SrcLang,
            string Provider
        )> TranslateWithFallbackAsync(string q, string sl, string tl)
        {
            string normSl = string.IsNullOrWhiteSpace(sl) ? "auto" : sl.Trim();
            string normTl = string.IsNullOrWhiteSpace(tl) ? "en" : tl.Trim();
            string cacheKey = $"{normSl}|{normTl}|{q}";

            if (
                TranslateCache.TryGetValue(cacheKey, out (string Text, string SrcLang, DateTime ExpiresUtc) cached)
                && cached.ExpiresUtc > DateTime.UtcNow
            )
            {
                return (cached.Text, cached.SrcLang, "cache");
            }

            Lazy<Task<(string Text, string SrcLang, string Provider)>> lazyTask =
                InflightTranslations.GetOrAdd(cacheKey, _ => new Lazy<
                    Task<(string Text, string SrcLang, string Provider)>
                >(
                    () => ExecuteSingleTranslationAsync(q, normSl, normTl, cacheKey),
                    LazyThreadSafetyMode.ExecutionAndPublication
                ));

            try
            {
                return await lazyTask.Value.ConfigureAwait(false);
            }
            finally
            {
                _ = InflightTranslations.TryRemove(
                    new KeyValuePair<
                        string,
                        Lazy<Task<(string Text, string SrcLang, string Provider)>>
                    >(cacheKey, lazyTask)
                );
            }
        }

        private static async Task<(
            string Text,
            string SrcLang,
            string Provider
        )> ExecuteSingleTranslationAsync(string q, string normSl, string normTl, string cacheKey)
        {
            (string Text, string SrcLang)? result = null;
            string provider = string.Empty;

            if (!IsInCooldown(ref _edgeCooldownUntilTicks))
            {
                try
                {
                    result = await TryTranslateEdgeAsync(q, normSl, normTl).ConfigureAwait(false);
                    provider = "edge";
                }
                catch (HttpRequestException ex)
                    when (ex.StatusCode is HttpStatusCode.TooManyRequests)
                {
                    SetCooldown(ref _edgeCooldownUntilTicks, 30);
                    Log.Debug(ex, "Edge rate-limited; cooling down for 30s.");
                }
                catch (HttpRequestException ex)
                    when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    SetCooldown(ref _edgeCooldownUntilTicks, 60);
                    Log.Debug(ex, "Edge auth/forbidden; cooling down for 60s.");
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Edge translate attempt failed.");
                }
            }

            if (result == null && !IsInCooldown(ref _clients5CooldownUntilTicks))
            {
                try
                {
                    result = await TryTranslateClients5Async(q, normSl, normTl)
                        .ConfigureAwait(false);
                    provider = "clients5";
                }
                catch (HttpRequestException ex)
                    when (ex.StatusCode
                            is HttpStatusCode.TooManyRequests
                                or HttpStatusCode.Forbidden
                    )
                {
                    SetCooldown(ref _clients5CooldownUntilTicks, 30);
                    Log.Debug(ex, "Clients5 rate-limited; cooling down for 30s.");
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Clients5 translate attempt failed.");
                }
            }

            if (result == null && !IsInCooldown(ref _gtxCooldownUntilTicks))
            {
                try
                {
                    result = await TryTranslateGtxAsync(q, normSl, normTl).ConfigureAwait(false);
                    provider = "gtx";
                }
                catch (HttpRequestException ex)
                    when (ex.StatusCode
                            is HttpStatusCode.TooManyRequests
                                or HttpStatusCode.Forbidden
                    )
                {
                    SetCooldown(ref _gtxCooldownUntilTicks, 30);
                    Log.Debug(ex, "GTX rate-limited; cooling down for 30s.");
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "GTX translate attempt failed.");
                }
            }

            if (result == null && !IsInCooldown(ref _myMemoryCooldownUntilTicks))
            {
                try
                {
                    result = await TryTranslateMyMemoryAsync(q, normSl, normTl)
                        .ConfigureAwait(false);
                    provider = "mymemory";
                }
                catch (HttpRequestException ex)
                    when (ex.StatusCode
                            is HttpStatusCode.TooManyRequests
                                or HttpStatusCode.Forbidden
                    )
                {
                    SetCooldown(ref _myMemoryCooldownUntilTicks, 60);
                    Log.Debug(ex, "MyMemory rate-limited; cooling down for 60s.");
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "MyMemory translate fallback failed.");
                }
            }

            if (result == null && !IsInCooldown(ref _lingvaCooldownUntilTicks))
            {
                try
                {
                    result = await TryTranslateLingvaAsync(q, normSl, normTl).ConfigureAwait(false);
                    provider = "lingva";
                }
                catch (Exception ex)
                {
                    SetCooldown(ref _lingvaCooldownUntilTicks, 30);
                    Log.Debug(ex, "Lingva translate fallback failed.");
                }
            }

            if (result == null || string.IsNullOrEmpty(result.Value.Text))
            {
                throw new InvalidOperationException("All translation providers failed.");
            }

            CacheTranslation(cacheKey, result.Value.Text, result.Value.SrcLang);
            return (result.Value.Text, result.Value.SrcLang, provider);
        }

        private static string ToEdgeLang(string code)
        {
            if (
                string.IsNullOrWhiteSpace(code)
                || code.Equals("auto", StringComparison.OrdinalIgnoreCase)
            )
            {
                return string.Empty;
            }
            if (code.Equals("zh-CN", StringComparison.OrdinalIgnoreCase))
            {
                return "zh-Hans";
            }
            return code.Equals("zh-TW", StringComparison.OrdinalIgnoreCase)
                ? "zh-Hant"
                : code.Equals("tl", StringComparison.OrdinalIgnoreCase)
                ? "fil"
                : code.Equals("iw", StringComparison.OrdinalIgnoreCase) ? "he" : code;
        }

        private static string FromEdgeLang(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return string.Empty;
            }
            return code.Equals("zh-Hans", StringComparison.OrdinalIgnoreCase)
                ? "zh-CN"
                : code.Equals("zh-Hant", StringComparison.OrdinalIgnoreCase)
                ? "zh-TW"
                : code.Equals("fil", StringComparison.OrdinalIgnoreCase) ? "tl" : code;
        }

        private static async Task<(string Text, string SrcLang)?> TryTranslateEdgeAsync(
            string q,
            string sl,
            string tl
        )
        {
            List<(string Text, string SrcLang)?>? results = await TryTranslateEdgeBatchAsync([q], sl, tl).ConfigureAwait(false);
            return results != null && results.Count > 0 ? results[0] : null;
        }

        private static async Task<List<(string Text, string SrcLang)?>?> TryTranslateEdgeBatchAsync(
            List<string> items,
            string sl,
            string tl
        )
        {
            string edgeSl = ToEdgeLang(sl);
            string edgeTl = ToEdgeLang(tl);
            if (string.IsNullOrEmpty(edgeTl))
            {
                edgeTl = "en";
            }

            string url =
                $"https://edge.microsoft.com/translate/translatetext?from={Uri.EscapeDataString(edgeSl)}&to={Uri.EscapeDataString(edgeTl)}&isEnterpriseClient=false";
            string bodyJson = JsonSerializer.Serialize(items);
            using StringContent content = new(bodyJson, Encoding.UTF8, "application/json");
            using HttpResponseMessage resp = await TranslateHttpClient
                .PostAsync(url, content)
                .ConfigureAwait(false);
            _ = resp.EnsureSuccessStatusCode();

            string rawJson = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            List<(string Text, string SrcLang)?> results = new(items.Count);
            bool isAuto = sl.Equals("auto", StringComparison.OrdinalIgnoreCase);

            foreach (JsonElement entry in doc.RootElement.EnumerateArray())
            {
                string text = string.Empty;
                if (
                    entry.TryGetProperty("translations", out JsonElement transArr)
                    && transArr.ValueKind == JsonValueKind.Array
                    && transArr.GetArrayLength() > 0
                    && transArr[0].TryGetProperty("text", out JsonElement txtEl)
                    && txtEl.ValueKind == JsonValueKind.String
                )
                {
                    text = txtEl.GetString() ?? string.Empty;
                }

                string srcLang = isAuto ? string.Empty : sl;
                if (
                    entry.TryGetProperty("detectedLanguage", out JsonElement detEl)
                    && detEl.ValueKind == JsonValueKind.Object
                    && detEl.TryGetProperty("language", out JsonElement langEl)
                    && langEl.ValueKind == JsonValueKind.String
                )
                {
                    srcLang = FromEdgeLang(langEl.GetString() ?? string.Empty);
                }

                results.Add(string.IsNullOrEmpty(text) ? null : (text, srcLang));
            }

            return results;
        }

        private static async Task<(string Text, string SrcLang)?> TryTranslateClients5Async(
            string q,
            string sl,
            string tl
        )
        {
            List<(string Text, string SrcLang)?>? results = await TryTranslateClients5BatchAsync([q], sl, tl).ConfigureAwait(false);
            return results != null && results.Count > 0 ? results[0] : null;
        }

        private static async Task<List<(
            string Text,
            string SrcLang
        )?>?> TryTranslateClients5BatchAsync(List<string> items, string sl, string tl)
        {
            StringBuilder urlBuilder = new(
                $"https://clients5.google.com/translate_a/t?client=dict-chrome-ex&sl={Uri.EscapeDataString(sl)}&tl={Uri.EscapeDataString(tl)}"
            );
            foreach (string item in items)
            {
                _ = urlBuilder.Append("&q=").Append(Uri.EscapeDataString(item));
            }

            using HttpResponseMessage resp = await TranslateHttpClient
                .GetAsync(urlBuilder.ToString())
                .ConfigureAwait(false);
            _ = resp.EnsureSuccessStatusCode();

            string rawJson = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            bool isAuto = sl.Equals("auto", StringComparison.OrdinalIgnoreCase);
            List<(string Text, string SrcLang)?> results = new(items.Count);

            foreach (JsonElement elem in doc.RootElement.EnumerateArray())
            {
                if (elem.ValueKind == JsonValueKind.Array && elem.GetArrayLength() > 0)
                {
                    string text =
                        elem[0].ValueKind == JsonValueKind.String
                            ? (elem[0].GetString() ?? string.Empty)
                            : string.Empty;
                    string srcLang =
                        elem.GetArrayLength() > 1 && elem[1].ValueKind == JsonValueKind.String
                            ? (elem[1].GetString() ?? string.Empty)
                            : (isAuto ? string.Empty : sl);
                    results.Add(string.IsNullOrEmpty(text) ? null : (text, srcLang));
                }
                else if (elem.ValueKind == JsonValueKind.String)
                {
                    string text = elem.GetString() ?? string.Empty;
                    results.Add(
                        string.IsNullOrEmpty(text) ? null : (text, isAuto ? string.Empty : sl)
                    );
                }
                else
                {
                    results.Add(null);
                }
            }

            return results;
        }

        private static async Task<(string Text, string SrcLang)?> TryTranslateGtxAsync(
            string q,
            string sl,
            string tl
        )
        {
            (string Text, string SrcLang, string Romanized)? res =
                await TryTranslateGtxWithRomanizeAsync(q, sl, tl, includeRomanize: false)
                    .ConfigureAwait(false);
            return res.HasValue ? (res.Value.Text, res.Value.SrcLang) : null;
        }

        private static async Task<(string Text, string SrcLang, string Romanized)?> TryTranslateGtxWithRomanizeAsync(
            string q,
            string sl,
            string tl,
            bool includeRomanize = true
        )
        {
            string dtParam = includeRomanize ? "dt=t&dt=rm" : "dt=t";
            string[] endpoints =
            [
                $"https://clients5.google.com/translate_a/single?client=dict-chrome-ex&sl={Uri.EscapeDataString(sl)}&tl={Uri.EscapeDataString(tl)}&{dtParam}&q={Uri.EscapeDataString(q)}",
                $"https://translate.googleapis.com/translate_a/single?client=gtx&sl={Uri.EscapeDataString(sl)}&tl={Uri.EscapeDataString(tl)}&{dtParam}&q={Uri.EscapeDataString(q)}",
            ];
            Exception? lastEx = null;
            foreach (string targetUrl in endpoints)
            {
                try
                {
                    using HttpResponseMessage resp = await TranslateHttpClient
                        .GetAsync(targetUrl)
                        .ConfigureAwait(false);
                    _ = resp.EnsureSuccessStatusCode();
                    string rawJson = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    using JsonDocument doc = JsonDocument.Parse(rawJson);
                    StringBuilder sb = new();
                    StringBuilder rmSb = new();
                    if (
                        doc.RootElement.ValueKind == JsonValueKind.Array
                        && doc.RootElement.GetArrayLength() > 0
                    )
                    {
                        JsonElement segs = doc.RootElement[0];
                        if (segs.ValueKind == JsonValueKind.Array)
                        {
                            foreach (JsonElement seg in segs.EnumerateArray())
                            {
                                if (seg.ValueKind != JsonValueKind.Array)
                                {
                                    continue;
                                }
                                if (seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                                {
                                    _ = sb.Append(seg[0].GetString());
                                }
                                else if (
                                    includeRomanize
                                    && seg.GetArrayLength() > 2
                                    && seg[2].ValueKind == JsonValueKind.String
                                )
                                {
                                    _ = rmSb.Append(seg[2].GetString());
                                }
                            }
                        }
                    }
                    string srcLang =
                        doc.RootElement.ValueKind == JsonValueKind.Array
                        && doc.RootElement.GetArrayLength() > 2
                        && doc.RootElement[2].ValueKind == JsonValueKind.String
                            ? (doc.RootElement[2].GetString() ?? string.Empty)
                            : string.Empty;

                    string text = sb.ToString();
                    string romanized = rmSb.ToString().Trim();
                    if (!string.IsNullOrEmpty(text))
                    {
                        return (text, srcLang, romanized);
                    }
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                }
            }

            return lastEx != null ? throw lastEx : null;
        }

        private static async Task<(string Text, string SrcLang)?> TryTranslateLingvaAsync(
            string q,
            string sl,
            string tl
        )
        {
            Exception? lastEx = null;
            foreach (string mirror in LingvaMirrors)
            {
                try
                {
                    string url =
                        $"{mirror}/api/v1/{Uri.EscapeDataString(sl)}/{Uri.EscapeDataString(tl)}/{Uri.EscapeDataString(q)}";
                    using HttpResponseMessage resp = await TranslateHttpClient
                        .GetAsync(url)
                        .ConfigureAwait(false);
                    _ = resp.EnsureSuccessStatusCode();
                    string rawJson = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    using JsonDocument doc = JsonDocument.Parse(rawJson);
                    if (
                        doc.RootElement.TryGetProperty("translation", out JsonElement transEl)
                        && transEl.ValueKind == JsonValueKind.String
                    )
                    {
                        string text = transEl.GetString() ?? string.Empty;
                        string srcLang = string.Empty;
                        if (
                            doc.RootElement.TryGetProperty("info", out JsonElement infoEl)
                            && infoEl.TryGetProperty("detectedSource", out JsonElement srcEl)
                            && srcEl.ValueKind == JsonValueKind.String
                        )
                        {
                            srcLang = srcEl.GetString() ?? string.Empty;
                        }
                        if (!string.IsNullOrEmpty(text))
                        {
                            return (text, srcLang);
                        }
                    }
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                }
            }

            return lastEx != null ? throw lastEx : null;
        }

        private static async Task<(string Text, string SrcLang)?> TryTranslateMyMemoryAsync(
            string q,
            string sl,
            string tl
        )
        {
            bool isAuto = sl.Equals("auto", StringComparison.OrdinalIgnoreCase);
            string langPair = isAuto ? $"autodetect|{tl}" : $"{sl}|{tl}";
            string url =
                $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(q)}&langpair={Uri.EscapeDataString(langPair)}";
            using HttpResponseMessage resp = await TranslateHttpClient
                .GetAsync(url)
                .ConfigureAwait(false);
            _ = resp.EnsureSuccessStatusCode();
            string rawJson = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(rawJson);

            if (
                doc.RootElement.TryGetProperty("quotaFinished", out JsonElement quotaEl)
                && quotaEl.ValueKind == JsonValueKind.True
            )
            {
                SetCooldown(ref _myMemoryCooldownUntilTicks, 60);
                return null;
            }

            if (
                doc.RootElement.TryGetProperty("responseStatus", out JsonElement statusEl)
                && statusEl.ValueKind == JsonValueKind.Number
                && statusEl.TryGetInt32(out int statusCode)
                && statusCode != 200
            )
            {
                if (statusCode == 429)
                {
                    SetCooldown(ref _myMemoryCooldownUntilTicks, 60);
                }
                return null;
            }

            if (
                doc.RootElement.TryGetProperty("responseData", out JsonElement rdEl)
                && rdEl.TryGetProperty("translatedText", out JsonElement transEl)
                && transEl.ValueKind == JsonValueKind.String
            )
            {
                string text = transEl.GetString() ?? string.Empty;
                if (
                    string.IsNullOrEmpty(text)
                    || text.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase)
                    || text.StartsWith("QUERY LENGTH LIMIT", StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (text.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase))
                    {
                        SetCooldown(ref _myMemoryCooldownUntilTicks, 60);
                    }
                    return null;
                }

                string srcLang = isAuto ? string.Empty : sl;
                if (
                    rdEl.TryGetProperty("detectedLanguage", out JsonElement detEl)
                    && detEl.ValueKind == JsonValueKind.String
                )
                {
                    string det = detEl.GetString() ?? string.Empty;
                    if (
                        !string.IsNullOrWhiteSpace(det)
                        && !det.Equals("autodetect", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        srcLang = det;
                    }
                }

                return (text, srcLang);
            }
            return null;
        }

        private async Task HandleNicknameReportAsync(HttpListenerContext ctx)
        {
            if (!IsAuthorizedRequest(ctx.Request))
            {
                ctx.Response.StatusCode = 403;
                return;
            }

            if (!ctx.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 405;
                return;
            }

            byte[] bodyBytes = await ReadRequestBytesAsync(ctx.Request, MaxHotkeyPayloadBytes)
                .ConfigureAwait(false);
            string body = Encoding.UTF8.GetString(bodyBytes);
            string rawNick = string.Empty;

            if (!string.IsNullOrWhiteSpace(body))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(body);
                    if (
                        doc.RootElement.ValueKind == JsonValueKind.Object
                        && doc.RootElement.TryGetProperty("nickname", out JsonElement nEl)
                        && nEl.ValueKind == JsonValueKind.String
                    )
                    {
                        rawNick = nEl.GetString() ?? string.Empty;
                    }
                }
                catch
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
            }

            string cleanNick = rawNick.Trim();
            if (
                string.IsNullOrEmpty(cleanNick)
                || cleanNick.Length > 32
                || cleanNick.Any(char.IsControl)
            )
            {
                ctx.Response.StatusCode = 400;
                return;
            }

            lock (_hotkeyLock)
            {
                LastDetectedNickname = cleanNick;
                try
                {
                    AppSettings settings = _settingsService.Load();
                    if (!string.Equals(settings.UserNickname, cleanNick, StringComparison.Ordinal))
                    {
                        string prevNick = settings.UserNickname;
                        settings.UserNickname = cleanNick;
                        if (_settingsService.TrySave(settings))
                        {
                            Log.Information(
                                "Synced in-game nickname from ProTanki: {Nickname}",
                                cleanNick
                            );
                        }
                        else
                        {
                            settings.UserNickname = prevNick;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Failed to persist synced in-game nickname.");
                }
            }

            string? latestNick = LastDetectedNickname;
            if (!string.IsNullOrEmpty(latestNick))
            {
                try
                {
                    InGameNicknameDetected?.Invoke(latestNick);
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "InGameNicknameDetected handler failed.");
                }
            }

            string okJson = JsonSerializer.Serialize(new { ok = true, nickname = cleanNick });
            byte[] okBytes = Encoding.UTF8.GetBytes(okJson);
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.OutputStream.Write(okBytes, 0, okBytes.Length);
        }

        private async Task HandleProfileProxyAsync(HttpListenerContext ctx, bool isTop)
        {
            if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
            {
                ctx.Response.StatusCode = 403;
                return;
            }

            string rawLang = ctx.Request.QueryString["lang"] ?? "en";
            string lang = SafeLangRegex.IsMatch(rawLang) ? rawLang.ToLowerInvariant() : "en";
            bool forceRefresh = string.Equals(
                ctx.Request.QueryString["refresh"],
                "1",
                StringComparison.Ordinal
            );

            string targetUrl;
            string cacheKey;
            TimeSpan ttl;

            if (isTop)
            {
                targetUrl = $"https://ratings.pro-tanki.online/get_stat/top/?lang={lang}";
                cacheKey = $"top:{lang}";
                ttl = TimeSpan.FromMinutes(2);
            }
            else
            {
                string user = (ctx.Request.QueryString["user"] ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(user) || user.Length > 32 || user.Any(char.IsControl))
                {
                    ctx.Response.StatusCode = 400;
                    byte[] errBytes = Encoding.UTF8.GetBytes("{\"responseType\":\"INVALID_USER\"}");
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    ctx.Response.OutputStream.Write(errBytes, 0, errBytes.Length);
                    return;
                }

                targetUrl =
                    $"https://ratings.pro-tanki.online/get_stat/profile/?user={Uri.EscapeDataString(user)}&lang={lang}";
                cacheKey = $"profile:{user}:{lang}";
                ttl = TimeSpan.FromSeconds(60);
            }

            if (
                !forceRefresh
                && ProfileCache.TryGetValue(cacheKey, out (string Json, DateTime ExpiresUtc) cached)
                && cached.ExpiresUtc > DateTime.UtcNow
            )
            {
                byte[] cachedBytes = Encoding.UTF8.GetBytes(cached.Json);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.OutputStream.Write(cachedBytes, 0, cachedBytes.Length);
                return;
            }

            try
            {
                using HttpResponseMessage res = await ProfileHttpClient
                    .GetAsync(targetUrl)
                    .ConfigureAwait(false);
                string payload = await res.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (res.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(payload))
                {
                    if (ProfileCache.Count > 250)
                    {
                        ProfileCache.Clear();
                    }
                    ProfileCache[cacheKey] = (payload, DateTime.UtcNow.Add(ttl));
                }

                byte[] bytes = Encoding.UTF8.GetBytes(payload);
                ctx.Response.StatusCode = (int)res.StatusCode;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "ProTanki profile proxy failed for {Url}", targetUrl);
                ctx.Response.StatusCode = 502;
                byte[] errBytes = Encoding.UTF8.GetBytes("{\"responseType\":\"PROXY_ERROR\"}");
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.OutputStream.Write(errBytes, 0, errBytes.Length);
            }
        }

        private static string GetAutomationSoundsDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TextureSwapper",
                "AutomationSounds"
            );
        }

        private static string? FindCustomAutomationSoundFile(string dir)
        {
            return !Directory.Exists(dir) ? null : Directory.EnumerateFiles(dir, "custom.*").FirstOrDefault();
        }

        private static void DeleteCustomAutomationSoundFiles(string dir)
        {
            if (!Directory.Exists(dir))
            {
                return;
            }
            foreach (string existing in Directory.EnumerateFiles(dir, "custom.*"))
            {
                try
                {
                    File.Delete(existing);
                }
                catch (Exception ex)
                {
                    Log.Error("Failed to delete custom automation sound file {File}: {Error}", existing, ex.Message);
                }
            }
        }

        private static void StopAutomationPlayback()
        {
            _ = Interlocked.Increment(ref _automationDefaultPlayGen);
            lock (AutomationSoundSync)
            {
                try
                {
                    _automationDefaultPlayer?.Stop();
                    _automationDefaultPlayer?.Dispose();
                    _automationDefaultPlayer = null;
                }
                catch { }
            }

            Dispatcher? dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.HasShutdownStarted)
            {
                _ = dispatcher.InvokeAsync(() =>
                {
                    try
                    {
                        _automationStopTimer?.Stop();
                        if (_automationMediaPlayer != null)
                        {
                            _automationMediaPlayer.Stop();
                            _automationMediaPlayer.Close();
                        }
                    }
                    catch { }
                });
            }
        }

        private static byte[] BuildDefaultJoinChimeWav(double volume)
        {
            const int sampleRate = 22050;
            const double totalSec = 1.45;
            int numSamples = (int)(sampleRate * totalSec);
            short[] pcm = new short[numSamples];
            double clampedVol = Math.Clamp(volume, 0.0, 1.0);

            // Pleasant three-note rising chime (C5 -> E5 -> G5) with soft decay
            (double start, double dur, double freq, double gain)[] notes =
            [
                (0.00, 0.55, 523.25, 0.34),
                (0.11, 0.65, 659.25, 0.30),
                (0.22, 1.15, 783.99, 0.32),
            ];

            for (int i = 0; i < numSamples; i++)
            {
                double t = (double)i / sampleRate;
                double sample = 0.0;
                foreach ((double start, double dur, double freq, double gain) in notes)
                {
                    if (t < start || t > start + dur)
                    {
                        continue;
                    }

                    double dt = t - start;
                    double env = Math.Min(1.0, dt / 0.015) * Math.Exp(-dt * 3.4);
                    double wave = Math.Sin(2.0 * Math.PI * freq * dt)
                        + (0.25 * Math.Sin(4.0 * Math.PI * freq * dt));
                    sample += wave * env * gain;
                }
                sample = Math.Clamp(sample * clampedVol, -0.95, 0.95);
                pcm[i] = (short)(sample * short.MaxValue);
            }

            using MemoryStream ms = new(44 + (numSamples * 2));
            using BinaryWriter bw = new(ms, Encoding.ASCII, true);
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + (numSamples * 2));
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16); // PCM chunk size
            bw.Write((short)1); // PCM format
            bw.Write((short)1); // Mono
            bw.Write(sampleRate);
            bw.Write(sampleRate * 2); // Byte rate
            bw.Write((short)2); // Block align
            bw.Write((short)16); // Bits per sample
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(numSamples * 2);
            for (int i = 0; i < numSamples; i++)
            {
                bw.Write(pcm[i]);
            }
            bw.Flush();
            return ms.ToArray();
        }

        private async Task HandleAutomationSoundRequestAsync(HttpListenerContext ctx)
        {
            if (!IsAuthorizedRequest(ctx.Request, ctx.Request.QueryString["token"]))
            {
                ctx.Response.StatusCode = 403;
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath ?? string.Empty;
            string method = ctx.Request.HttpMethod;
            string soundsDir = GetAutomationSoundsDir();

            if (path.Equals("/ptpack-automation/sound", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                string ext = (ctx.Request.QueryString["ext"] ?? string.Empty).Trim().ToLowerInvariant();
                if (!ext.StartsWith('.'))
                {
                    ext = "." + ext;
                }

                if (!AllowedAutomationSoundExts.Contains(ext))
                {
                    WriteJsonResponse(ctx, 400, new { ok = false, error = "Unsupported audio format." });
                    return;
                }

                byte[] body;
                try
                {
                    body = await ReadRequestBytesAsync(ctx.Request, MaxAutomationSoundBytes).ConfigureAwait(false);
                }
                catch (InvalidDataException)
                {
                    WriteJsonResponse(ctx, 413, new { ok = false, error = "Audio file exceeds 5 MB limit." });
                    return;
                }

                if (body.Length == 0)
                {
                    WriteJsonResponse(ctx, 400, new { ok = false, error = "Empty audio file." });
                    return;
                }

                StopAutomationPlayback();
                _ = Directory.CreateDirectory(soundsDir);
                DeleteCustomAutomationSoundFiles(soundsDir);
                string destPath = Path.Combine(soundsDir, "custom" + ext);
                await File.WriteAllBytesAsync(destPath, body).ConfigureAwait(false);
                WriteJsonResponse(ctx, 200, new
                {
                    ok = true,
                    nativeSupported = DesktopNativeSoundExts.Contains(ext)
                });
                return;
            }

            if (path.Equals("/ptpack-automation/sound-clear", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }
                StopAutomationPlayback();
                DeleteCustomAutomationSoundFiles(soundsDir);
                WriteJsonResponse(ctx, 200, new { ok = true });
                return;
            }

            if (path.Equals("/ptpack-automation/play-sound", StringComparison.OrdinalIgnoreCase))
            {
                if (!method.Equals("POST", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 405;
                    return;
                }

                double volume = 0.7;
                bool useCustom = false;
                int maxDurationMs = DefaultJoinSoundDurationMs;

                if (ctx.Request.HasEntityBody)
                {
                    try
                    {
                        byte[] bodyBytes = await ReadRequestBytesAsync(ctx.Request, 4096).ConfigureAwait(false);
                        string body = Encoding.UTF8.GetString(bodyBytes);
                        if (!string.IsNullOrWhiteSpace(body))
                        {
                            using JsonDocument doc = JsonDocument.Parse(body);
                            JsonElement root = doc.RootElement;
                            if (root.TryGetProperty("volume", out JsonElement volEl) && volEl.TryGetDouble(out double v))
                            {
                                volume = Math.Clamp(v, 0.0, 1.0);
                            }
                            if (root.TryGetProperty("useCustom", out JsonElement customEl) && (customEl.ValueKind == JsonValueKind.True || customEl.ValueKind == JsonValueKind.False))
                            {
                                useCustom = customEl.GetBoolean();
                            }
                            if (root.TryGetProperty("maxDurationMs", out JsonElement durEl) && durEl.TryGetInt32(out int d))
                            {
                                maxDurationMs = Math.Clamp(d, 500, 5000);
                            }
                        }
                    }
                    catch { }
                }

                if (volume <= 0.001)
                {
                    WriteJsonResponse(ctx, 200, new { played = true, mode = "muted" });
                    return;
                }

                string? customFile = useCustom ? FindCustomAutomationSoundFile(soundsDir) : null;
                if (useCustom && customFile != null)
                {
                    string ext = Path.GetExtension(customFile);
                    if (!DesktopNativeSoundExts.Contains(ext))
                    {
                        WriteJsonResponse(ctx, 200, new { played = false, reason = "unsupported_format" });
                        return;
                    }

                    Dispatcher? dispatcher = Application.Current?.Dispatcher;
                    if (dispatcher == null || dispatcher.HasShutdownStarted)
                    {
                        WriteJsonResponse(ctx, 200, new { played = false, reason = "no_dispatcher" });
                        return;
                    }

                    StopAutomationPlayback();
                    await dispatcher.InvokeAsync(() =>
                    {
                        try
                        {
                            _automationStopTimer ??= new DispatcherTimer();
                            _automationStopTimer.Stop();
                            _automationMediaPlayer ??= new MediaPlayer();
                            _automationMediaPlayer.Stop();
                            _automationMediaPlayer.Close();
                            _automationMediaPlayer.Open(new Uri(customFile, UriKind.Absolute));
                            _automationMediaPlayer.Volume = volume;
                            _automationMediaPlayer.Position = TimeSpan.Zero;
                            _automationMediaPlayer.Play();

                            _automationStopTimer.Interval = TimeSpan.FromMilliseconds(maxDurationMs);
                            _automationStopTimer.Tick -= OnAutomationStopTimerTick;
                            _automationStopTimer.Tick += OnAutomationStopTimerTick;
                            _automationStopTimer.Start();
                        }
                        catch (Exception ex)
                        {
                            Log.Debug(ex, "Failed to play custom automation join sound.");
                        }
                    });

                    WriteJsonResponse(ctx, 200, new { played = true, mode = "custom" });
                    return;
                }

                if (useCustom && customFile == null)
                {
                    WriteJsonResponse(ctx, 200, new { played = false, reason = "missing_custom" });
                    return;
                }

                // Default synthesized chime played via SoundPlayer on background thread
                StopAutomationPlayback();
                int gen = Volatile.Read(ref _automationDefaultPlayGen);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        byte[] wav = BuildDefaultJoinChimeWav(volume);
                        using MemoryStream ms = new(wav);
                        using SoundPlayer sp = new(ms);
                        lock (AutomationSoundSync)
                        {
                            if (Volatile.Read(ref _automationDefaultPlayGen) != gen)
                            {
                                return;
                            }

                            _automationDefaultPlayer = sp;
                        }
                        sp.Play();
                        await Task.Delay(maxDurationMs).ConfigureAwait(false);
                        lock (AutomationSoundSync)
                        {
                            if (_automationDefaultPlayer == sp)
                            {
                                try { sp.Stop(); } catch { }
                                _automationDefaultPlayer = null;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Debug(ex, "Failed to play default automation join sound.");
                    }
                });

                WriteJsonResponse(ctx, 200, new { played = true, mode = "default" });
                return;
            }

            ctx.Response.StatusCode = 404;
        }

        private static void OnAutomationStopTimerTick(object? sender, EventArgs e)
        {
            if (sender is DispatcherTimer timer)
            {
                timer.Stop();
            }
            try
            {
                _automationMediaPlayer?.Stop();
                _automationMediaPlayer?.Close();
            }
            catch { }
        }

        public void Dispose()
        {
            StopAutomationPlayback();
            lock (_sync)
            {
                StopInternal();
            }
            _replayStorage.Dispose();
            _replayVideoExport.Dispose();
            _requestConcurrency.Dispose();
        }
    }
}
