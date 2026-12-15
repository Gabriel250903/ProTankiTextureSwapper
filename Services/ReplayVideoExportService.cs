using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;
using Serilog;

namespace TextureSwapper.Services
{
    public sealed partial class ReplayVideoExportService : IDisposable
    {
        public const int MaxChunkBytes = 16 * 1024 * 1024;
        public const long MaxStagingBytes = 16L * 1024 * 1024 * 1024;
        private const string FfmpegDownloadUrl =
            "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";

        private static readonly HttpClient DownloadClient = CreateDownloadClient();

        private static HttpClient CreateDownloadClient()
        {
            HttpClient client = new() { Timeout = TimeSpan.FromMinutes(20) };
            client.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "TextureSwapper-ReplayExporter/1.0"
            );
            return client;
        }

        [GeneratedRegex("^[A-Za-z0-9_-]{8,64}$")]
        private static partial Regex SafeSessionIdRegex();

        [GeneratedRegex("[^A-Za-z0-9._ -]+")]
        private static partial Regex InvalidNameCharsRegex();

        private sealed class VideoStagingSession
        {
            public required string SessionId { get; init; }
            public required string StagingWebmPath { get; init; }
            public required string FileBaseName { get; init; }
            public string VideoCodec { get; init; } = string.Empty;
            public int Fps { get; init; }
            public long BytesWritten { get; set; }
            public long LastActivityUtcMs;
            public object WriteLock { get; } = new();
            public FileStream? Stream { get; set; }
        }

        private sealed class VideoOfflineSession
        {
            public required string SessionId { get; init; }
            public required string VideoPath { get; init; }
            public string? AudioPath { get; init; }
            public required string FileBaseName { get; init; }
            public required string StreamFormat { get; init; } // "h264" | "ivf" | "mjpeg"
            public string VideoCodec { get; init; } = string.Empty;
            public int Width { get; init; }
            public int Height { get; init; }
            public int Fps { get; init; }
            public bool HasAudio { get; init; }
            public int AudioSampleRate { get; init; }
            public int AudioChannels { get; init; }
            public long VideoBytesWritten { get; set; }
            public long AudioBytesWritten { get; set; }
            public long LastActivityUtcMs;
            public object WriteLock { get; } = new();
            public FileStream? VideoStream { get; set; }
            public FileStream? AudioStream { get; set; }
        }

        public sealed class VideoCapabilitiesStatus
        {
            public bool Ok { get; init; } = true;
            public bool FfmpegAvailable { get; init; }
            public string FfmpegPath { get; init; } = string.Empty;
            public string OutputDirectory { get; init; } = string.Empty;
            public string[] Formats { get; init; } = ["webm"];
            public string InstallState { get; init; } = "idle";
            public int InstallProgress { get; init; }
            public string InstallMessage { get; init; } = string.Empty;
            public string InstallError { get; init; } = string.Empty;
        }

        public sealed class VideoFinishResult
        {
            public bool Ok { get; init; }
            public string Format { get; init; } = string.Empty;
            public string FilePath { get; init; } = string.Empty;
            public string FolderPath { get; init; } = string.Empty;
            public string FileName { get; init; } = string.Empty;
            public long Bytes { get; init; }
            public string? Error { get; init; }
        }

        private readonly string _stagingDir;
        private readonly string _ffmpegToolDir;
        private readonly string _outputDir;
        private readonly ConcurrentDictionary<string, VideoStagingSession> _sessions = new(
            StringComparer.Ordinal
        );
        private readonly ConcurrentDictionary<string, VideoOfflineSession> _offlineSessions =
            new(StringComparer.Ordinal);
        private readonly object _installLock = new();
        private readonly SemaphoreSlim _hwProbeLock = new(1, 1);
        private bool _hwEncoderProbed;
        private string? _cachedHwH264Encoder;
        private readonly CancellationTokenSource _disposeCts = new();
        private string _installState = "idle";
        private int _installProgress;
        private string _installMessage = string.Empty;
        private string _installError = string.Empty;
        private Task? _installTask;
        private int _disposed;

        public ReplayVideoExportService()
            : this(
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "TextureSwapper",
                    "Replays",
                    ".video_staging"
                ),
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "TextureSwapper",
                    "Tools",
                    "ffmpeg"
                ),
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                    "TextureSwapper Replays"
                )
            ) { }

        public ReplayVideoExportService(
            string stagingDirectory,
            string ffmpegToolDirectory,
            string outputDirectory
        )
        {
            _stagingDir = stagingDirectory;
            _ffmpegToolDir = ffmpegToolDirectory;
            _outputDir = outputDirectory;
            Directory.CreateDirectory(_stagingDir);
            Directory.CreateDirectory(_ffmpegToolDir);
            Directory.CreateDirectory(_outputDir);
            CleanupStaleStaging();
        }

        public string OutputDirectory => _outputDir;

        public static bool IsSafeSessionId(string? id) =>
            !string.IsNullOrWhiteSpace(id) && SafeSessionIdRegex().IsMatch(id);

        private void CleanupStaleStaging()
        {
            try
            {
                string[] patterns = ["*.webm", "*.h264", "*.ivf", "*.mjpeg", "*.pcm"];
                foreach (string pattern in patterns)
                {
                    foreach (string file in Directory.EnumerateFiles(_stagingDir, pattern))
                    {
                        TryDeleteFile(file);
                    }
                }
            }
            catch { }
        }

        public string? FindFfmpegExecutable()
        {
            string managed = Path.Combine(_ffmpegToolDir, "ffmpeg.exe");
            if (File.Exists(managed))
            {
                return managed;
            }

            string wingetLink = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft",
                "WinGet",
                "Links",
                "ffmpeg.exe"
            );
            if (File.Exists(wingetLink))
            {
                return wingetLink;
            }

            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(pathEnv))
            {
                foreach (string dir in pathEnv.Split(Path.PathSeparator))
                {
                    string trimmed = dir.Trim().Trim('"');
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        continue;
                    }
                    try
                    {
                        string candidate = Path.Combine(trimmed, "ffmpeg.exe");
                        if (File.Exists(candidate))
                        {
                            return candidate;
                        }
                    }
                    catch { }
                }
            }

            try
            {
                string wingetPkgs = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Microsoft",
                    "WinGet",
                    "Packages"
                );
                if (Directory.Exists(wingetPkgs))
                {
                    foreach (string pkg in Directory.EnumerateDirectories(wingetPkgs, "*FFmpeg*"))
                    {
                        string? hit = Directory
                            .EnumerateFiles(pkg, "ffmpeg.exe", SearchOption.AllDirectories)
                            .FirstOrDefault();
                        if (!string.IsNullOrEmpty(hit))
                        {
                            return hit;
                        }
                    }
                }
            }
            catch { }

            return null;
        }

        public VideoCapabilitiesStatus GetCapabilities()
        {
            string? ffmpeg = FindFfmpegExecutable();
            bool hasFfmpeg = !string.IsNullOrEmpty(ffmpeg);
            lock (_installLock)
            {
                return new VideoCapabilitiesStatus
                {
                    Ok = true,
                    FfmpegAvailable = hasFfmpeg,
                    FfmpegPath = ffmpeg ?? string.Empty,
                    OutputDirectory = _outputDir,
                    Formats = hasFfmpeg ? ["mp4", "mkv", "webm"] : ["webm"],
                    InstallState =
                        hasFfmpeg && _installState == "idle" ? "installed" : _installState,
                    InstallProgress = hasFfmpeg && _installState == "idle" ? 100 : _installProgress,
                    InstallMessage = _installMessage,
                    InstallError = _installError,
                };
            }
        }

        public VideoCapabilitiesStatus StartFfmpegInstall()
        {
            string? existing = FindFfmpegExecutable();
            if (!string.IsNullOrEmpty(existing))
            {
                Log.Information("FFmpeg install skipped; already available at {Path}", existing);
                lock (_installLock)
                {
                    _installState = "installed";
                    _installProgress = 100;
                    _installMessage = "FFmpeg is already installed.";
                    _installError = string.Empty;
                }
                return GetCapabilities();
            }

            lock (_installLock)
            {
                if (_installTask is { IsCompleted: false })
                {
                    Log.Debug(
                        "FFmpeg install already in progress (state={State}, progress={Progress}%)",
                        _installState,
                        _installProgress
                    );
                    return GetCapabilities();
                }
                Log.Information(
                    "Starting FFmpeg download from {Url} into {ToolDir}",
                    FfmpegDownloadUrl,
                    _ffmpegToolDir
                );
                _installState = "downloading";
                _installProgress = 1;
                _installMessage = "Downloading FFmpeg package...";
                _installError = string.Empty;
                _installTask = Task.Run(() => RunFfmpegInstallAsync(_disposeCts.Token));
            }
            return GetCapabilities();
        }

        private static readonly TimeSpan FfmpegReadInactivityTimeout = TimeSpan.FromSeconds(30);

        private async Task RunFfmpegInstallAsync(CancellationToken ct)
        {
            string zipPath = Path.Combine(_ffmpegToolDir, $"ffmpeg_dl_{Guid.NewGuid():N}.zip");
            string extractTemp = Path.Combine(_ffmpegToolDir, "ffmpeg.exe.tmp");
            string finalExe = Path.Combine(_ffmpegToolDir, "ffmpeg.exe");
            long readTotal = 0;
            try
            {
                Directory.CreateDirectory(_ffmpegToolDir);
                using (
                    HttpResponseMessage resp = await DownloadClient
                        .GetAsync(FfmpegDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct)
                        .ConfigureAwait(false)
                )
                {
                    long total = resp.Content.Headers.ContentLength ?? -1;
                    Log.Information(
                        "FFmpeg HTTP response: {StatusCode} from {Uri} (ContentLength={ContentLength})",
                        (int)resp.StatusCode,
                        resp.RequestMessage?.RequestUri,
                        total
                    );
                    resp.EnsureSuccessStatusCode();
                    await using Stream netStream = await resp
                        .Content.ReadAsStreamAsync(ct)
                        .ConfigureAwait(false);
                    await using FileStream fs = new(
                        zipPath,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.None,
                        65_536,
                        useAsync: true
                    );
                    byte[] buffer = new byte[65_536];
                    int lastLoggedBucket = -1;
                    while (true)
                    {
                        int n;
                        using (
                            CancellationTokenSource readCts =
                                CancellationTokenSource.CreateLinkedTokenSource(ct)
                        )
                        {
                            readCts.CancelAfter(FfmpegReadInactivityTimeout);
                            try
                            {
                                n = await netStream
                                    .ReadAsync(buffer, readCts.Token)
                                    .ConfigureAwait(false);
                            }
                            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                            {
                                throw new TimeoutException(
                                    $"FFmpeg download stalled with no data for {FfmpegReadInactivityTimeout.TotalSeconds:F0}s after {readTotal / (1024.0 * 1024.0):F1} MB."
                                );
                            }
                        }
                        if (n <= 0)
                        {
                            break;
                        }
                        await fs.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                        readTotal += n;
                        int pct =
                            total > 0
                                ? Math.Clamp((int)(readTotal * 85 / total), 1, 85)
                                : Math.Min(80, 5 + (int)(readTotal / (2 * 1024 * 1024)));
                        lock (_installLock)
                        {
                            _installProgress = pct;
                            _installMessage =
                                $"Downloading FFmpeg ({readTotal / (1024.0 * 1024.0):F1} MB)...";
                        }
                        int bucket = total > 0 ? pct / 10 : (int)(readTotal / (10 * 1024 * 1024));
                        if (bucket > lastLoggedBucket)
                        {
                            lastLoggedBucket = bucket;
                            Log.Information(
                                "FFmpeg download progress: {Pct}% ({ReadMB:F1} MB / {TotalMB:F1} MB)",
                                pct,
                                readTotal / (1024.0 * 1024.0),
                                total > 0 ? total / (1024.0 * 1024.0) : -1.0
                            );
                        }
                    }
                }

                Log.Information(
                    "FFmpeg archive downloaded ({Bytes} bytes) to {ZipPath}; starting extraction",
                    readTotal,
                    zipPath
                );

                lock (_installLock)
                {
                    _installState = "extracting";
                    _installProgress = 90;
                    _installMessage = "Extracting ffmpeg.exe...";
                }

                using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                {
                    ZipArchiveEntry? entry = archive.Entries.FirstOrDefault(e =>
                        e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase)
                        || e.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase)
                    )
                        ?? throw new InvalidOperationException(
                            "ffmpeg.exe was not found inside the downloaded archive."
                        );
                    Log.Information(
                        "Extracting FFmpeg archive entry {EntryName} ({EntryBytes} bytes) to {FinalExe}",
                        entry.FullName,
                        entry.Length,
                        finalExe
                    );
                    entry.ExtractToFile(extractTemp, overwrite: true);
                }

                if (File.Exists(finalExe))
                {
                    File.Delete(finalExe);
                }
                File.Move(extractTemp, finalExe);

                lock (_installLock)
                {
                    _installState = "installed";
                    _installProgress = 100;
                    _installMessage = "FFmpeg installed successfully.";
                    _installError = string.Empty;
                }
                Log.Information("Installed portable FFmpeg to {Path}", finalExe);
            }
            catch (Exception ex)
            {
                Log.Warning(
                    ex,
                    "Failed to install FFmpeg (state={State}, bytesRead={BytesRead})",
                    _installState,
                    readTotal
                );
                TryDeleteFile(extractTemp);
                lock (_installLock)
                {
                    _installState = "failed";
                    _installProgress = 0;
                    _installError = ex.Message;
                    _installMessage = "FFmpeg install failed: " + ex.Message;
                }
            }
            finally
            {
                TryDeleteFile(zipPath);
            }
        }

        public string StartSession(string? fileBaseName, string? videoCodec, int fps)
        {
            long nowMs = Environment.TickCount64;
            foreach (var kv in _sessions)
            {
                if (
                    nowMs - Volatile.Read(ref kv.Value.LastActivityUtcMs) > 1_800_000
                    && _sessions.TryRemove(kv.Key, out VideoStagingSession? stale)
                )
                {
                    lock (stale.WriteLock)
                    {
                        stale.Stream?.Dispose();
                        stale.Stream = null;
                    }
                    TryDeleteFile(stale.StagingWebmPath);
                }
            }
            string sessionId = "vid_" + Guid.NewGuid().ToString("N")[..16];
            string cleanBase = SanitizeFileName(fileBaseName);
            string webmPath = Path.Combine(_stagingDir, sessionId + ".webm");
            FileStream fs = new(
                webmPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.Read,
                65_536
            );
            VideoStagingSession session = new()
            {
                SessionId = sessionId,
                StagingWebmPath = webmPath,
                FileBaseName = cleanBase,
                VideoCodec = (videoCodec ?? string.Empty).Trim().ToLowerInvariant(),
                Fps = Math.Clamp(fps <= 0 ? 60 : fps, 15, 360),
                LastActivityUtcMs = Environment.TickCount64,
                Stream = fs,
            };
            _sessions[sessionId] = session;
            return sessionId;
        }

        public bool AppendChunk(string sessionId, byte[] chunk)
        {
            if (!_sessions.TryGetValue(sessionId, out VideoStagingSession? session))
            {
                return false;
            }
            lock (session.WriteLock)
            {
                if (session.Stream == null)
                {
                    return false;
                }
                if (session.BytesWritten + chunk.Length > MaxStagingBytes)
                {
                    throw new InvalidDataException("Video staging size limit exceeded.");
                }
                session.Stream.Write(chunk, 0, chunk.Length);
                session.BytesWritten += chunk.Length;
                session.LastActivityUtcMs = Environment.TickCount64;
                return true;
            }
        }

        public void AbortSession(string sessionId)
        {
            if (!_sessions.TryRemove(sessionId, out VideoStagingSession? session))
            {
                return;
            }
            lock (session.WriteLock)
            {
                CloseStream(session);
                TryDeleteFile(session.StagingWebmPath);
            }
        }

        public async Task<VideoFinishResult> FinishAndConvertAsync(
            string sessionId,
            string? format,
            CancellationToken ct
        )
        {
            if (!_sessions.TryRemove(sessionId, out VideoStagingSession? session))
            {
                return new VideoFinishResult { Ok = false, Error = "Export session not found." };
            }

            lock (session.WriteLock)
            {
                CloseStream(session);
            }

            string ext = (format ?? "mp4").Trim().ToLowerInvariant();
            if (ext is not ("mp4" or "mkv" or "webm"))
            {
                TryDeleteFile(session.StagingWebmPath);
                return new VideoFinishResult { Ok = false, Error = "Unsupported video format." };
            }

            try
            {
                if (!File.Exists(session.StagingWebmPath) || session.BytesWritten <= 0)
                {
                    return new VideoFinishResult
                    {
                        Ok = false,
                        Error = "Recorded video stream was empty.",
                    };
                }

                Directory.CreateDirectory(_outputDir);
                string outputPath = AllocateUniqueOutputPath(session.FileBaseName, ext);
                string? ffmpeg = FindFfmpegExecutable();

                if (ext == "webm" && string.IsNullOrEmpty(ffmpeg))
                {
                    File.Move(session.StagingWebmPath, outputPath, overwrite: true);
                }
                else
                {
                    if (string.IsNullOrEmpty(ffmpeg))
                    {
                        return new VideoFinishResult
                        {
                            Ok = false,
                            Error =
                                "FFmpeg is not installed. Click Install FFmpeg or export as WebM.",
                        };
                    }

                    (bool ok, string err) = await ConvertWithFfmpegAsync(
                            ffmpeg,
                            session.StagingWebmPath,
                            outputPath,
                            ext,
                            session.VideoCodec,
                            ct
                        )
                        .ConfigureAwait(false);
                    if (!ok)
                    {
                        TryDeleteFile(outputPath);
                        return new VideoFinishResult
                        {
                            Ok = false,
                            Error = string.IsNullOrWhiteSpace(err)
                                ? "FFmpeg conversion failed."
                                : err,
                        };
                    }
                }

                FileInfo fi = new(outputPath);
                return new VideoFinishResult
                {
                    Ok = true,
                    Format = ext,
                    FilePath = outputPath,
                    FolderPath = _outputDir,
                    FileName = Path.GetFileName(outputPath),
                    Bytes = fi.Exists ? fi.Length : 0,
                };
            }
            finally
            {
                TryDeleteFile(session.StagingWebmPath);
            }
        }

        private async Task<(bool Ok, string Error)> ConvertWithFfmpegAsync(
            string ffmpegExe,
            string inputWebm,
            string outputPath,
            string format,
            string videoCodec,
            CancellationToken ct
        )
        {
            if (format == "mkv" || format == "webm")
            {
                (bool remuxOk, string remuxErr) = await RunFfmpegProcessAsync(
                        ffmpegExe,
                        [
                            "-y",
                            "-err_detect",
                            "ignore_err",
                            "-fflags",
                            "+genpts",
                            "-i",
                            inputWebm,
                            "-c",
                            "copy",
                            "-map",
                            "0",
                            outputPath,
                        ],
                        ct
                    )
                    .ConfigureAwait(false);
                if (remuxOk)
                {
                    return (true, string.Empty);
                }

                string[] fallbackArgs =
                    format == "mkv"
                        ? [
                            "-y",
                            "-err_detect",
                            "ignore_err",
                            "-fflags",
                            "+genpts",
                            "-i",
                            inputWebm,
                            "-c:v",
                            "libx264",
                            "-preset",
                            "veryfast",
                            "-crf",
                            "18",
                            "-pix_fmt",
                            "yuv420p",
                            "-c:a",
                            "aac",
                            "-b:a",
                            "192k",
                            outputPath,
                        ]
                        : [
                            "-y",
                            "-err_detect",
                            "ignore_err",
                            "-fflags",
                            "+genpts",
                            "-i",
                            inputWebm,
                            "-c:v",
                            "libvpx-vp9",
                            "-crf",
                            "28",
                            "-b:v",
                            "0",
                            "-c:a",
                            "libopus",
                            outputPath,
                        ];
                (bool fbOk, string fbErr) = await RunFfmpegProcessAsync(
                        ffmpegExe,
                        fallbackArgs,
                        ct
                    )
                    .ConfigureAwait(false);
                return fbOk ? (true, string.Empty) : (false, string.IsNullOrWhiteSpace(fbErr) ? remuxErr : fbErr);
            }

            // MP4: zero-cost video copy when MediaRecorder already produced H.264, otherwise fast high-quality H.264 encode
            if (
                videoCodec.Contains("h264", StringComparison.Ordinal)
                || videoCodec.Contains("avc1", StringComparison.Ordinal)
            )
            {
                (bool copyOk, _) = await RunFfmpegProcessAsync(
                        ffmpegExe,
                        [
                            "-y",
                            "-err_detect",
                            "ignore_err",
                            "-fflags",
                            "+genpts",
                            "-i",
                            inputWebm,
                            "-c:v",
                            "copy",
                            "-c:a",
                            "aac",
                            "-b:a",
                            "192k",
                            "-movflags",
                            "+faststart",
                            outputPath,
                        ],
                        ct
                    )
                    .ConfigureAwait(false);
                if (copyOk)
                {
                    return (true, string.Empty);
                }
            }

            return await RunFfmpegProcessAsync(
                    ffmpegExe,
                    [
                        "-y",
                        "-err_detect",
                        "ignore_err",
                        "-fflags",
                        "+genpts",
                        "-i",
                        inputWebm,
                        "-c:v",
                        "libx264",
                        "-preset",
                        "veryfast",
                        "-crf",
                        "18",
                        "-pix_fmt",
                        "yuv420p",
                        "-fps_mode",
                        "vfr",
                        "-c:a",
                        "aac",
                        "-b:a",
                        "192k",
                        "-movflags",
                        "+faststart",
                        outputPath,
                    ],
                    ct
                )
                .ConfigureAwait(false);
        }

        private static async Task<(bool Ok, string Error)> RunFfmpegProcessAsync(
            string ffmpegExe,
            string[] args,
            CancellationToken ct,
            bool expectOutputFile = true
        )
        {
            ProcessStartInfo psi = new()
            {
                FileName = ffmpegExe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            foreach (string a in args)
            {
                psi.ArgumentList.Add(a);
            }

            using Process proc = new() { StartInfo = psi };
            proc.Start();
            Task<string> stderrTask = proc.StandardError.ReadToEndAsync(ct);
            Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
            try
            {
                await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: true);
                        await proc.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                }
                catch { }
                throw;
            }
            string stderr = await stderrTask.ConfigureAwait(false);
            _ = await stdoutTask.ConfigureAwait(false);
            if (proc.ExitCode == 0 && (!expectOutputFile || File.Exists(args[^1])))
            {
                return (true, string.Empty);
            }
            string lastLine = stderr
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .LastOrDefault()
                ?? $"Exit code {proc.ExitCode}";
            return (false, lastLine);
        }

        // --- Offline Fast Replay-to-Video Staging & Muxing ---

        public string StartOfflineSession(
            string? fileBaseName,
            string? streamFormat,
            string? videoCodec,
            int width,
            int height,
            int fps,
            bool hasAudio,
            int audioSampleRate,
            int audioChannels
        )
        {
            long nowMs = Environment.TickCount64;
            foreach (var kv in _offlineSessions)
            {
                if (
                    nowMs - Volatile.Read(ref kv.Value.LastActivityUtcMs) > 1_800_000
                    && _offlineSessions.TryRemove(kv.Key, out VideoOfflineSession? stale)
                )
                {
                    CloseAndDeleteOfflineSession(stale);
                }
            }

            string fmt = (streamFormat ?? "h264").Trim().ToLowerInvariant();
            if (fmt is not ("h264" or "ivf" or "mjpeg"))
            {
                throw new ArgumentException(
                    "Unsupported offline stream format.",
                    nameof(streamFormat)
                );
            }

            string sessionId = "off_" + Guid.NewGuid().ToString("N")[..16];
            string cleanBase = SanitizeFileName(fileBaseName);
            string videoPath = Path.Combine(_stagingDir, $"{sessionId}.{fmt}");
            string? audioPath = hasAudio ? Path.Combine(_stagingDir, $"{sessionId}.pcm") : null;

            FileStream videoStream = new(
                videoPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.Read,
                131_072
            );
            FileStream? audioStream = null;
            if (audioPath != null)
            {
                try
                {
                    audioStream = new FileStream(
                        audioPath,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.Read,
                        131_072
                    );
                }
                catch
                {
                    videoStream.Dispose();
                    TryDeleteFile(videoPath);
                    throw;
                }
            }

            VideoOfflineSession session = new()
            {
                SessionId = sessionId,
                VideoPath = videoPath,
                AudioPath = audioPath,
                FileBaseName = cleanBase,
                StreamFormat = fmt,
                VideoCodec = (videoCodec ?? string.Empty).Trim().ToLowerInvariant(),
                Width = Math.Clamp(width <= 0 ? 1280 : width, 160, 7680),
                Height = Math.Clamp(height <= 0 ? 720 : height, 120, 4320),
                Fps = Math.Clamp(fps <= 0 ? 60 : fps, 15, 360),
                HasAudio = hasAudio,
                AudioSampleRate = Math.Clamp(audioSampleRate <= 0 ? 48000 : audioSampleRate, 22050, 96000),
                AudioChannels = Math.Clamp(audioChannels <= 0 ? 2 : audioChannels, 1, 2),
                LastActivityUtcMs = Environment.TickCount64,
                VideoStream = videoStream,
                AudioStream = audioStream,
            };
            _offlineSessions[sessionId] = session;
            return sessionId;
        }

        public bool AppendOfflineChunk(string sessionId, bool isAudio, byte[] chunk)
        {
            if (!_offlineSessions.TryGetValue(sessionId, out VideoOfflineSession? session))
            {
                return false;
            }
            lock (session.WriteLock)
            {
                FileStream? target = isAudio ? session.AudioStream : session.VideoStream;
                if (target == null)
                {
                    return false;
                }
                if (
                    session.VideoBytesWritten + session.AudioBytesWritten + chunk.Length
                    > MaxStagingBytes
                )
                {
                    throw new InvalidDataException("Offline video staging size limit exceeded.");
                }
                target.Write(chunk, 0, chunk.Length);
                if (isAudio)
                {
                    session.AudioBytesWritten += chunk.Length;
                }
                else
                {
                    session.VideoBytesWritten += chunk.Length;
                }
                session.LastActivityUtcMs = Environment.TickCount64;
                return true;
            }
        }

        public void AbortOfflineSession(string sessionId)
        {
            if (!_offlineSessions.TryRemove(sessionId, out VideoOfflineSession? session))
            {
                return;
            }
            CloseAndDeleteOfflineSession(session);
        }

        public async Task<VideoFinishResult> FinishOfflineAndMuxAsync(
            string sessionId,
            string? format,
            CancellationToken ct
        )
        {
            if (!_offlineSessions.TryRemove(sessionId, out VideoOfflineSession? session))
            {
                return new VideoFinishResult
                {
                    Ok = false,
                    Error = "Offline export session not found.",
                };
            }

            lock (session.WriteLock)
            {
                CloseOfflineStreams(session);
            }

            string ext = (format ?? "mp4").Trim().ToLowerInvariant();
            if (ext is not ("mp4" or "mkv" or "webm"))
            {
                DeleteOfflineSessionFiles(session);
                return new VideoFinishResult { Ok = false, Error = "Unsupported video format." };
            }

            try
            {
                if (!File.Exists(session.VideoPath) || session.VideoBytesWritten <= 0)
                {
                    return new VideoFinishResult
                    {
                        Ok = false,
                        Error = "Captured offline video stream was empty.",
                    };
                }

                string? ffmpeg = FindFfmpegExecutable();
                if (string.IsNullOrEmpty(ffmpeg))
                {
                    return new VideoFinishResult
                    {
                        Ok = false,
                        Error = "FFmpeg is not installed. Click Install FFmpeg first.",
                    };
                }

                bool includeAudio =
                    session.HasAudio
                    && session.AudioPath != null
                    && File.Exists(session.AudioPath)
                    && session.AudioBytesWritten > 0;

                Directory.CreateDirectory(_outputDir);
                string outputPath = AllocateUniqueOutputPath(session.FileBaseName, ext);

                (bool ok, string err) = await MuxOfflineWithFfmpegAsync(
                        ffmpeg,
                        session,
                        includeAudio,
                        outputPath,
                        ext,
                        ct
                    )
                    .ConfigureAwait(false);
                if (!ok)
                {
                    TryDeleteFile(outputPath);
                    return new VideoFinishResult
                    {
                        Ok = false,
                        Error = string.IsNullOrWhiteSpace(err)
                            ? "FFmpeg muxing failed."
                            : err,
                    };
                }

                FileInfo fi = new(outputPath);
                return new VideoFinishResult
                {
                    Ok = true,
                    Format = ext,
                    FilePath = outputPath,
                    FolderPath = _outputDir,
                    FileName = Path.GetFileName(outputPath),
                    Bytes = fi.Exists ? fi.Length : 0,
                };
            }
            finally
            {
                DeleteOfflineSessionFiles(session);
            }
        }

        private async Task<(bool Ok, string Error)> MuxOfflineWithFfmpegAsync(
            string ffmpegExe,
            VideoOfflineSession session,
            bool includeAudio,
            string outputPath,
            string ext,
            CancellationToken ct
        )
        {
            List<string> inputArgs = ["-y"];
            if (session.StreamFormat == "h264")
            {
                inputArgs.Add("-fflags");
                inputArgs.Add("+genpts");
                inputArgs.Add("-r");
                inputArgs.Add(session.Fps.ToString());
                inputArgs.Add("-i");
                inputArgs.Add(session.VideoPath);
            }
            else if (session.StreamFormat == "mjpeg")
            {
                inputArgs.Add("-f");
                inputArgs.Add("image2pipe");
                inputArgs.Add("-vcodec");
                inputArgs.Add("mjpeg");
                inputArgs.Add("-framerate");
                inputArgs.Add(session.Fps.ToString());
                inputArgs.Add("-i");
                inputArgs.Add(session.VideoPath);
            }
            else // "ivf"
            {
                inputArgs.Add("-i");
                inputArgs.Add(session.VideoPath);
            }

            if (includeAudio && session.AudioPath != null)
            {
                inputArgs.Add("-f");
                inputArgs.Add("s16le");
                inputArgs.Add("-ar");
                inputArgs.Add(session.AudioSampleRate.ToString());
                inputArgs.Add("-ac");
                inputArgs.Add(session.AudioChannels.ToString());
                inputArgs.Add("-i");
                inputArgs.Add(session.AudioPath);
            }

            // Fast zero-reencode remux paths
            if (session.StreamFormat == "h264" && ext is "mp4" or "mkv")
            {
                List<string> args =
                [
                    .. inputArgs,
                    "-c:v",
                    "copy",
                    "-bsf:v",
                    $"setts=pts=N/({session.Fps}*TB):dts=N/({session.Fps}*TB)",
                ];
                AppendOfflineAudioAndContainerArgs(args, includeAudio, ext, isWebm: false);
                args.Add(outputPath);
                return await RunFfmpegProcessAsync(ffmpegExe, [.. args], ct).ConfigureAwait(false);
            }

            if (session.StreamFormat == "ivf" && ext is "mkv" or "webm")
            {
                List<string> args = [.. inputArgs, "-c:v", "copy"];
                AppendOfflineAudioAndContainerArgs(
                    args,
                    includeAudio,
                    ext,
                    isWebm: ext == "webm"
                );
                args.Add(outputPath);
                return await RunFfmpegProcessAsync(ffmpegExe, [.. args], ct).ConfigureAwait(false);
            }

            // Transcode fallback: WebM (VP9)
            if (ext == "webm")
            {
                List<string> args =
                [
                    .. inputArgs,
                    "-c:v",
                    "libvpx-vp9",
                    "-crf",
                    "28",
                    "-b:v",
                    "0",
                    "-deadline",
                    "realtime",
                    "-cpu-used",
                    "5",
                    "-pix_fmt",
                    "yuv420p",
                ];
                AppendOfflineAudioAndContainerArgs(args, includeAudio, ext, isWebm: true);
                args.Add(outputPath);
                return await RunFfmpegProcessAsync(ffmpegExe, [.. args], ct).ConfigureAwait(false);
            }

            // Transcode fallback: MP4 / MKV (try GPU H.264 encoder first, then libx264)
            string? hwEnc = await DetectHardwareH264EncoderAsync(ffmpegExe, ct)
                .ConfigureAwait(false);
            if (!string.IsNullOrEmpty(hwEnc))
            {
                List<string> hwArgs = [.. inputArgs, "-c:v", hwEnc, "-pix_fmt", "yuv420p"];
                AppendOfflineAudioAndContainerArgs(hwArgs, includeAudio, ext, isWebm: false);
                hwArgs.Add(outputPath);
                (bool hwOk, _) = await RunFfmpegProcessAsync(ffmpegExe, [.. hwArgs], ct)
                    .ConfigureAwait(false);
                if (hwOk)
                {
                    return (true, string.Empty);
                }
                TryDeleteFile(outputPath);
            }

            List<string> swArgs =
            [
                .. inputArgs,
                "-c:v",
                "libx264",
                "-preset",
                "veryfast",
                "-crf",
                "18",
                "-pix_fmt",
                "yuv420p",
            ];
            AppendOfflineAudioAndContainerArgs(swArgs, includeAudio, ext, isWebm: false);
            swArgs.Add(outputPath);
            return await RunFfmpegProcessAsync(ffmpegExe, [.. swArgs], ct).ConfigureAwait(false);
        }

        private static void AppendOfflineAudioAndContainerArgs(
            List<string> args,
            bool includeAudio,
            string ext,
            bool isWebm
        )
        {
            if (includeAudio)
            {
                if (isWebm)
                {
                    args.Add("-c:a");
                    args.Add("libopus");
                    args.Add("-b:a");
                    args.Add("160k");
                }
                else
                {
                    args.Add("-c:a");
                    args.Add("aac");
                    args.Add("-b:a");
                    args.Add("192k");
                }
                args.Add("-shortest");
            }
            else
            {
                args.Add("-an");
            }

            if (ext == "mp4")
            {
                args.Add("-movflags");
                args.Add("+faststart");
            }
        }

        private async Task<string?> DetectHardwareH264EncoderAsync(
            string ffmpegExe,
            CancellationToken ct
        )
        {
            if (_hwEncoderProbed)
            {
                return _cachedHwH264Encoder;
            }
            await _hwProbeLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (_hwEncoderProbed)
                {
                    return _cachedHwH264Encoder;
                }
                foreach (string enc in new[] { "h264_nvenc", "h264_amf", "h264_qsv" })
                {
                    try
                    {
                        (bool ok, _) = await RunFfmpegProcessAsync(
                                ffmpegExe,
                                [
                                    "-y",
                                    "-f",
                                    "lavfi",
                                    "-i",
                                    "color=c=black:s=128x128:r=30:d=0.05",
                                    "-frames:v",
                                    "1",
                                    "-c:v",
                                    enc,
                                    "-f",
                                    "null",
                                    "-",
                                ],
                                ct,
                                expectOutputFile: false
                            )
                            .ConfigureAwait(false);
                        if (ok)
                        {
                            _cachedHwH264Encoder = enc;
                            Log.Information("Detected hardware H.264 FFmpeg encoder: {Encoder}", enc);
                            break;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch { }
                }
                _hwEncoderProbed = true;
                return _cachedHwH264Encoder;
            }
            finally
            {
                _hwProbeLock.Release();
            }
        }

        private static void CloseOfflineStreams(VideoOfflineSession session)
        {
            if (session.VideoStream != null)
            {
                try
                {
                    session.VideoStream.Flush();
                }
                catch { }
                try
                {
                    session.VideoStream.Dispose();
                }
                catch { }
                session.VideoStream = null;
            }
            if (session.AudioStream != null)
            {
                try
                {
                    session.AudioStream.Flush();
                }
                catch { }
                try
                {
                    session.AudioStream.Dispose();
                }
                catch { }
                session.AudioStream = null;
            }
        }

        private static void DeleteOfflineSessionFiles(VideoOfflineSession session)
        {
            TryDeleteFile(session.VideoPath);
            if (!string.IsNullOrEmpty(session.AudioPath))
            {
                TryDeleteFile(session.AudioPath);
            }
        }

        private static void CloseAndDeleteOfflineSession(VideoOfflineSession session)
        {
            lock (session.WriteLock)
            {
                CloseOfflineStreams(session);
                DeleteOfflineSessionFiles(session);
            }
        }

        public bool OpenOutputFolder(string? filePath)
        {
            try
            {
                Directory.CreateDirectory(_outputDir);
                string rootFull = Path.GetFullPath(_outputDir);
                if (
                    !string.IsNullOrWhiteSpace(filePath)
                    && Path.GetFullPath(filePath) is string candidate
                    && candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(candidate)
                )
                {
                    Process.Start(
                        new ProcessStartInfo("explorer.exe", $"/select,\"{candidate}\"")
                        {
                            UseShellExecute = true,
                        }
                    );
                    return true;
                }

                Process.Start(
                    new ProcessStartInfo("explorer.exe", $"\"{rootFull}\"")
                    {
                        UseShellExecute = true,
                    }
                );
                return true;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to open replay video folder");
                return false;
            }
        }

        private string AllocateUniqueOutputPath(string baseName, string ext)
        {
            string candidate = Path.Combine(_outputDir, $"{baseName}.{ext}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
            for (int n = 2; n < 1000; n++)
            {
                string next = Path.Combine(_outputDir, $"{baseName}_{n}.{ext}");
                if (!File.Exists(next))
                {
                    return next;
                }
            }
            return Path.Combine(
                _outputDir,
                $"{baseName}_{Guid.NewGuid().ToString("N")[..6]}.{ext}"
            );
        }

        private static string SanitizeFileName(string? name)
        {
            string raw = string.IsNullOrWhiteSpace(name)
                ? $"Replay_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}"
                : name.Trim();
            string cleaned = InvalidNameCharsRegex().Replace(raw, "_").Trim('.', ' ', '_');
            if (cleaned.Length > 80)
            {
                cleaned = cleaned[..80].TrimEnd('.', ' ', '_');
            }
            return string.IsNullOrEmpty(cleaned) ? "Replay" : cleaned;
        }

        private static void CloseStream(VideoStagingSession session)
        {
            if (session.Stream == null)
            {
                return;
            }
            try
            {
                session.Stream.Flush();
            }
            catch { }
            try
            {
                session.Stream.Dispose();
            }
            catch { }
            session.Stream = null;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch { }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }
            try
            {
                _disposeCts.Cancel();
            }
            catch { }
            foreach (VideoStagingSession session in _sessions.Values)
            {
                lock (session.WriteLock)
                {
                    CloseStream(session);
                    TryDeleteFile(session.StagingWebmPath);
                }
            }
            _sessions.Clear();
            foreach (VideoOfflineSession offline in _offlineSessions.Values)
            {
                CloseAndDeleteOfflineSession(offline);
            }
            _offlineSessions.Clear();
            _hwProbeLock.Dispose();
            _disposeCts.Dispose();
        }
    }
}
