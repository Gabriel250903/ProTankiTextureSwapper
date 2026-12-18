using Serilog;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using TextureSwapper.Core;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;

namespace TextureSwapper.Services
{
    public sealed class TextureDownloadService(ISettingsService? settingsService = null)
        : ITextureDownloadService
    {
        private static readonly HttpClient _httpClient;
        private static readonly SemaphoreSlim _downloadGate = new(1, 1);
        private const int StreamBufferSize = 131072;
        private readonly ISettingsService? _settingsService = settingsService;

        static TextureDownloadService()
        {
            SocketsHttpHandler handler = new()
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(20),
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 10,
                EnableMultipleHttp2Connections = true,
            };

            _httpClient = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(15) };
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "ProTankiTextureSwapper");
        }

        public static void CleanupOrphanedTempFiles()
        {
            DateTime cutoffUtc = DateTime.UtcNow.AddHours(-1);
            try
            {
                string tempDir = Path.GetTempPath();
                foreach (string file in Directory.EnumerateFiles(tempDir, "textures_*.*"))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (
                        (
                            ext == ".zip"
                            || ext == ".part"
                            || ext == ".tmp"
                            || file.EndsWith(".zip.part", StringComparison.OrdinalIgnoreCase)
                        )
                        && File.GetLastWriteTimeUtc(file) < cutoffUtc
                    )
                    {
                        try
                        {
                            File.Delete(file);
                        }
                        catch
                        {
                            Log.Error(
                                "Failed to delete orphaned temporary textures file: {Path}",
                                file
                            );
                        }
                    }
                }

                string texturesDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Textures"
                );
                if (Directory.Exists(texturesDir))
                {
                    foreach (
                        string tmp in Directory.EnumerateFiles(
                            texturesDir,
                            "*.tmp",
                            SearchOption.AllDirectories
                        )
                    )
                    {
                        if (File.GetLastWriteTimeUtc(tmp) < cutoffUtc)
                        {
                            try
                            {
                                File.Delete(tmp);
                            }
                            catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to clean orphaned textures temp files.");
            }
        }

        public bool AreTexturesInstalled()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string versionFile = Path.Combine(
                    baseDir,
                    "Textures",
                    Constants.TexturesVersionFileName
                );
                string manifestFile = Path.Combine(
                    baseDir,
                    "Textures",
                    Constants.TexturesManifestFileName
                );

                bool versionMatches = false;
                if (File.Exists(versionFile))
                {
                    string versionContent = File.ReadAllText(versionFile);
                    versionMatches = versionContent.Contains(
                        $"Version={Constants.RequiredTexturesPackVersion}",
                        StringComparison.Ordinal
                    );
                }

                if (!versionMatches)
                {
                    if (!File.Exists(manifestFile))
                    {
                        return false;
                    }

                    TextureManifestModel? manifest = null;
                    try
                    {
                        manifest = JsonSerializer.Deserialize<TextureManifestModel>(
                            File.ReadAllText(manifestFile),
                            ManifestJsonOptions
                        );
                    }
                    catch { }

                    if (
                        manifest == null
                        || !string.Equals(
                            manifest.PackVersion,
                            Constants.RequiredTexturesPackVersion,
                            StringComparison.Ordinal
                        )
                    )
                    {
                        return false;
                    }
                }

                string hullsDir = Path.Combine(baseDir, "Textures", "Hulls");
                string turretsDir = Path.Combine(baseDir, "Textures", "Turrets");
                string shotEffectsDir = Path.Combine(baseDir, "Textures", "ShotEffects");
                string paintsDir = Path.Combine(baseDir, "Textures", "Paints");
                string animatedPaintsDir = Path.Combine(
                    baseDir,
                    "Textures",
                    "Encrypted",
                    "Paints",
                    "Animated"
                );

                if (
                    !Directory.Exists(hullsDir)
                    || !Directory.Exists(turretsDir)
                    || !Directory.Exists(shotEffectsDir)
                    || !Directory.Exists(paintsDir)
                    || !Directory.Exists(animatedPaintsDir)
                )
                {
                    return false;
                }

                bool hasHulls = Directory
                    .EnumerateFiles(hullsDir, "*.*", SearchOption.AllDirectories)
                    .Any();
                bool hasTurrets = Directory
                    .EnumerateFiles(turretsDir, "*.*", SearchOption.AllDirectories)
                    .Any();
                bool hasShotEffects = Directory
                    .EnumerateFiles(shotEffectsDir, "*.*", SearchOption.AllDirectories)
                    .Any();
                bool hasPaints = Directory
                    .EnumerateFiles(paintsDir, "*.*", SearchOption.AllDirectories)
                    .Any();
                bool hasAnimatedPaints = Directory
                    .EnumerateFiles(animatedPaintsDir, "*.*", SearchOption.AllDirectories)
                    .Any();

                return hasHulls && hasTurrets && hasShotEffects && hasPaints && hasAnimatedPaints;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to verify existing textures directory status.");
                return false;
            }
        }

        public async Task<bool> DownloadAndExtractTexturesAsync(
            Action<string, double>? onProgress = null,
            CancellationToken cancellationToken = default
        )
        {
            string tempZipPath = Path.Combine(
                Path.GetTempPath(),
                $"textures_{Guid.NewGuid():N}.zip"
            );
            string tempPartPath = tempZipPath + ".part";
            bool isLocalFileOverride = false;
            bool lockAcquired = false;

            try
            {
                await _downloadGate.WaitAsync(cancellationToken);
                lockAcquired = true;
                CleanupOrphanedTempFiles();
                string? envOverride = Environment.GetEnvironmentVariable("TEXTURES_DOWNLOAD_URL");
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;

#if DEBUG
                string localFallbackZip = Path.Combine(baseDir, Constants.TexturesZipFileName);
                string projectOutputZip = Path.GetFullPath(
                    Path.Combine(baseDir, "..", "..", "..", "Output", Constants.TexturesZipFileName)
                );

                if (!string.IsNullOrEmpty(envOverride) && File.Exists(envOverride))
                {
                    Log.Information("Using local file override for textures: {Path}", envOverride);
                    tempZipPath = envOverride;
                    isLocalFileOverride = true;
                }
                else if (File.Exists(localFallbackZip))
                {
                    Log.Information(
                        "Found local textures.zip in application directory: {Path}",
                        localFallbackZip
                    );
                    tempZipPath = localFallbackZip;
                    isLocalFileOverride = true;
                }
                else if (File.Exists(projectOutputZip) && string.IsNullOrEmpty(envOverride))
                {
                    Log.Information(
                        "Auto-detected Output/textures.zip in project directory: {Path}",
                        projectOutputZip
                    );
                    tempZipPath = projectOutputZip;
                    isLocalFileOverride = true;
                }
#else
                string localFallbackZip = Path.Combine(baseDir, Constants.TexturesZipFileName);
                if (!string.IsNullOrEmpty(envOverride) && File.Exists(envOverride))
                {
                    Log.Information("Using local file override for textures: {Path}", envOverride);
                    tempZipPath = envOverride;
                    isLocalFileOverride = true;
                }
                else if (File.Exists(localFallbackZip))
                {
                    Log.Information(
                        "Found local textures.zip in application directory: {Path}",
                        localFallbackZip
                    );
                    tempZipPath = localFallbackZip;
                    isLocalFileOverride = true;
                }
#endif

                if (!isLocalFileOverride)
                {
                    string preferredMirror = _settingsService?.Load()?.PreferredTextureMirror
                        ?? "Cloudflare";
                    string[] candidateMirrors =
                        !string.IsNullOrEmpty(envOverride) ? [envOverride]
                        : string.Equals(
                            preferredMirror,
                            "GitHub",
                            StringComparison.OrdinalIgnoreCase
                        )
                            ?
                            [
                                Constants.TexturesLatestDownloadUrl,
                                Constants.TexturesWorkerDownloadUrl,
                            ]
                        : Constants.TexturesDownloadMirrors;
                    bool downloadSucceeded = false;
                    Exception? lastException = null;

                    for (int mirrorIndex = 0; mirrorIndex < candidateMirrors.Length; mirrorIndex++)
                    {
                        string downloadUrl = candidateMirrors[mirrorIndex];
                        const int maxAttemptsPerMirror = 2;

                        for (int attempt = 1; attempt <= maxAttemptsPerMirror; attempt++)
                        {
                            try
                            {
                                onProgress?.Invoke("Connecting to download server...", 0);
                                Log.Information(
                                    "Downloading textures (Mirror {MirrorIndex}/{TotalMirrors}, Attempt {Attempt}/{MaxAttempts}) from {Url}",
                                    mirrorIndex + 1,
                                    candidateMirrors.Length,
                                    attempt,
                                    maxAttemptsPerMirror,
                                    downloadUrl
                                );

                                using HttpResponseMessage response = await _httpClient.GetAsync(
                                    downloadUrl,
                                    HttpCompletionOption.ResponseHeadersRead,
                                    cancellationToken
                                );

                                if (
                                    response.StatusCode == HttpStatusCode.NotFound
                                    && downloadUrl == Constants.TexturesLatestDownloadUrl
                                )
                                {
                                    Log.Warning(
                                        "Latest release download URL returned 404. Checking GitHub releases for latest textures.zip asset..."
                                    );
                                    string? resolvedUrl = await TryResolveReleaseAssetUrlAsync(
                                        cancellationToken
                                    );
                                    if (
                                        !string.IsNullOrEmpty(resolvedUrl)
                                        && resolvedUrl != downloadUrl
                                    )
                                    {
                                        downloadUrl = resolvedUrl;
                                        Log.Information(
                                            "Retrying download with resolved release URL: {Url}",
                                            downloadUrl
                                        );
                                        attempt--;
                                        continue;
                                    }
                                }

                                _ = response.EnsureSuccessStatusCode();
                                long totalBytes = response.Content.Headers.ContentRange?.Length
                                    ?? response.Content.Headers.ContentLength
                                    ?? -1L;

                                using Stream contentStream =
                                    await response.Content.ReadAsStreamAsync(cancellationToken);
                                using (
                                    FileStream fileStream = new(
                                        tempPartPath,
                                        FileMode.Create,
                                        FileAccess.Write,
                                        FileShare.None,
                                        StreamBufferSize,
                                        FileOptions.Asynchronous | FileOptions.SequentialScan
                                    )
                                )
                                {
                                    byte[] buffer = new byte[StreamBufferSize];
                                    long totalRead = 0L;
                                    int read;
                                    long lastReportedBytes = 0L;
                                    Stopwatch speedStopwatch = Stopwatch.StartNew();

                                    while (
                                        (
                                            read = await contentStream.ReadAsync(
                                                buffer.AsMemory(0, buffer.Length),
                                                cancellationToken
                                            )
                                        ) > 0
                                    )
                                    {
                                        await fileStream.WriteAsync(
                                            buffer.AsMemory(0, read),
                                            cancellationToken
                                        );
                                        totalRead += read;

                                        if (
                                            speedStopwatch.ElapsedMilliseconds >= 150
                                            || totalRead == totalBytes
                                        )
                                        {
                                            double elapsedSec = speedStopwatch.Elapsed.TotalSeconds;
                                            double speedMbps =
                                                elapsedSec > 0
                                                    ? (totalRead - lastReportedBytes)
                                                        / (1024.0 * 1024.0)
                                                        / elapsedSec
                                                    : 0;

                                            if (totalBytes > 0)
                                            {
                                                double percent =
                                                    (double)totalRead / totalBytes * 100.0;
                                                double currentMb = totalRead / (1024.0 * 1024.0);
                                                double totalMb = totalBytes / (1024.0 * 1024.0);
                                                onProgress?.Invoke(
                                                    $"Downloading textures... {percent:F0}% ({currentMb:F1} / {totalMb:F1} MB - {speedMbps:F1} MB/s)",
                                                    percent
                                                );
                                            }
                                            else
                                            {
                                                double mbRead = totalRead / (1024.0 * 1024.0);
                                                onProgress?.Invoke(
                                                    $"Downloading textures... ({mbRead:F1} MB - {speedMbps:F1} MB/s)",
                                                    0
                                                );
                                            }

                                            lastReportedBytes = totalRead;
                                            speedStopwatch.Restart();
                                        }
                                    }

                                    if (totalBytes > 0 && totalRead < totalBytes)
                                    {
                                        throw new IOException(
                                            $"Download was incomplete: received {totalRead} of {totalBytes} bytes."
                                        );
                                    }
                                }

                                if (File.Exists(tempZipPath))
                                {
                                    try
                                    {
                                        File.Delete(tempZipPath);
                                    }
                                    catch { }
                                }
                                File.Move(tempPartPath, tempZipPath);

                                downloadSucceeded = true;
                                break;
                            }
                            catch (Exception ex)
                                when (attempt < maxAttemptsPerMirror
                                    && !cancellationToken.IsCancellationRequested
                                )
                            {
                                lastException = ex;
                                int delaySeconds = (int)Math.Pow(2, attempt - 1);
                                Log.Warning(
                                    ex,
                                    "Download attempt {Attempt} from mirror {Url} failed. Retrying in {Delay}s...",
                                    attempt,
                                    downloadUrl,
                                    delaySeconds
                                );
                                onProgress?.Invoke(
                                    $"Connection interrupted. Retrying in {delaySeconds}s...",
                                    0
                                );

                                if (File.Exists(tempPartPath))
                                {
                                    try
                                    {
                                        File.Delete(tempPartPath);
                                    }
                                    catch { }
                                }
                                if (File.Exists(tempZipPath))
                                {
                                    try
                                    {
                                        File.Delete(tempZipPath);
                                    }
                                    catch { }
                                }

                                await Task.Delay(
                                    TimeSpan.FromSeconds(delaySeconds),
                                    cancellationToken
                                );
                            }
                            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                            {
                                lastException = ex;
                                Log.Warning(
                                    ex,
                                    "Mirror {Url} failed. Falling back to next mirror...",
                                    downloadUrl
                                );

                                if (File.Exists(tempPartPath))
                                {
                                    try
                                    {
                                        File.Delete(tempPartPath);
                                    }
                                    catch { }
                                }
                                if (File.Exists(tempZipPath))
                                {
                                    try
                                    {
                                        File.Delete(tempZipPath);
                                    }
                                    catch { }
                                }
                                break;
                            }
                        }

                        if (downloadSucceeded)
                        {
                            break;
                        }
                    }

                    if (!downloadSucceeded)
                    {
                        throw new HttpRequestException(
                            "Failed to download textures from all configured mirrors.",
                            lastException
                        );
                    }
                }

                onProgress?.Invoke("Verifying texture pack...", 100);
                Log.Information("Validating archive integrity: {ZipPath}", tempZipPath);

                await Task.Run(
                    () =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        using ZipArchive verifyArchive = ZipFile.OpenRead(tempZipPath);
                        if (verifyArchive.Entries.Count == 0)
                        {
                            throw new InvalidDataException(
                                "Downloaded texture pack archive is empty."
                            );
                        }

                        foreach (ZipArchiveEntry entry in verifyArchive.Entries)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (string.IsNullOrEmpty(entry.Name))
                            {
                                continue;
                            }

                            using Stream entryStream = entry.Open();
                            uint crc = 0xFFFFFFFFu;
                            byte[] verifyBuf = new byte[81920];
                            long totalBytes = 0;
                            int bytesRead;
                            while ((bytesRead = entryStream.Read(verifyBuf, 0, verifyBuf.Length)) > 0)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                for (int i = 0; i < bytesRead; i++)
                                {
                                    crc ^= verifyBuf[i];
                                    for (int b = 0; b < 8; b++)
                                    {
                                        crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : (crc >> 1);
                                    }
                                }
                                totalBytes += bytesRead;
                            }
                            uint finalCrc = ~crc;

                            if (totalBytes != entry.Length || finalCrc != entry.Crc32)
                            {
                                throw new InvalidDataException(
                                    $"ZIP entry '{entry.FullName}' failed integrity check (len={totalBytes}/{entry.Length}, crc={finalCrc:X8}/{entry.Crc32:X8})."
                                );
                            }
                        }
                    },
                    cancellationToken
                );

                onProgress?.Invoke("Extracting textures...", 0);
                Log.Information("Starting extraction from {ZipPath}", tempZipPath);

                await Task.Run(
                    () =>
                    {
                        using ZipArchive archive = ZipFile.OpenRead(tempZipPath);

                        string texturesFolder = Path.Combine(baseDir, "Textures");
                        string safeTargetRoot = Path.GetFullPath(texturesFolder);
                        if (!safeTargetRoot.EndsWith(Path.DirectorySeparatorChar))
                        {
                            safeTargetRoot += Path.DirectorySeparatorChar;
                        }

                        string versionFile = Path.Combine(
                            safeTargetRoot,
                            Constants.TexturesVersionFileName
                        );
                        string manifestFile = Path.Combine(
                            safeTargetRoot,
                            Constants.TexturesManifestFileName
                        );

                        if (File.Exists(manifestFile))
                        {
                            File.Delete(manifestFile);
                        }

                        if (Directory.Exists(safeTargetRoot) && !File.Exists(versionFile))
                        {
                            Log.Warning(
                                "Previous incomplete or unversioned Textures directory detected. Cleaning up before fresh extraction (preserving Premium/)..."
                            );
                            try
                            {
                                foreach (
                                    string subDir in Directory.EnumerateDirectories(safeTargetRoot)
                                )
                                {
                                    string name = Path.GetFileName(
                                        subDir.TrimEnd(
                                            Path.DirectorySeparatorChar,
                                            Path.AltDirectorySeparatorChar
                                        )
                                    );
                                    if (name.Equals("Premium", StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }

                                    Directory.Delete(subDir, recursive: true);
                                }

                                foreach (string topFile in Directory.EnumerateFiles(safeTargetRoot))
                                {
                                    File.Delete(topFile);
                                }
                            }
                            catch (Exception ex)
                            {
                                Log.Warning(
                                    ex,
                                    "Failed to fully purge partial Textures directory."
                                );
                            }
                        }

                        if (File.Exists(versionFile))
                        {
                            File.Delete(versionFile);
                        }

                        Directory.CreateDirectory(safeTargetRoot);

                        int totalEntries = archive.Entries.Count;
                        int processedEntries = 0;
                        int failedEntries = 0;

                        foreach (ZipArchiveEntry entry in archive.Entries)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            string entryPath = entry.FullName.Replace('\\', '/').TrimStart('/');

                            if (
                                entryPath.StartsWith(
                                    "Textures/",
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                            {
                                entryPath = entryPath["Textures/".Length..];
                            }

                            if (string.IsNullOrWhiteSpace(entryPath))
                            {
                                continue;
                            }

                            string destPath = Path.GetFullPath(
                                Path.Combine(safeTargetRoot, entryPath)
                            );

                            if (
                                !destPath.StartsWith(
                                    safeTargetRoot,
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                            {
                                Log.Warning(
                                    "Zip Slip attempt detected and blocked: {Entry}",
                                    entry.FullName
                                );
                                continue;
                            }

                            if (string.IsNullOrEmpty(entry.Name) || entryPath.EndsWith('/'))
                            {
                                _ = Directory.CreateDirectory(destPath);
                                continue;
                            }

                            string? parentDir = Path.GetDirectoryName(destPath);
                            if (!string.IsNullOrEmpty(parentDir))
                            {
                                _ = Directory.CreateDirectory(parentDir);
                            }

                            if (File.Exists(destPath))
                            {
                                try
                                {
                                    File.SetAttributes(destPath, FileAttributes.Normal);
                                }
                                catch { }
                            }

                            try
                            {
                                entry.ExtractToFile(destPath, overwrite: true);
                            }
                            catch (Exception ex)
                            {
                                failedEntries++;
                                Log.Warning(
                                    ex,
                                    "Failed to extract '{Entry}' to '{Dest}'.",
                                    entry.FullName,
                                    destPath
                                );
                                continue;
                            }

                            processedEntries++;
                            if (processedEntries % 25 == 0 || processedEntries == totalEntries)
                            {
                                double percent =
                                    totalEntries > 0
                                        ? (double)processedEntries / totalEntries * 100.0
                                        : 100.0;
                                onProgress?.Invoke(
                                    $"Extracting textures... {percent:F0}% ({processedEntries}/{totalEntries})",
                                    percent
                                );
                            }
                        }

                        if (failedEntries > 0 || (totalEntries > 0 && processedEntries == 0))
                        {
                            throw new IOException(
                                $"Texture archive extraction incomplete: {failedEntries} entry/entries failed."
                            );
                        }

                        File.WriteAllText(
                            versionFile,
                            $"Version={Constants.RequiredTexturesPackVersion}\nInstalledAt={DateTime.UtcNow:O}"
                        );
                    },
                    cancellationToken
                );

                Log.Information("Textures extraction completed successfully.");
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to download and extract texture pack.");
                return false;
            }
            finally
            {
                if (!isLocalFileOverride)
                {
                    if (File.Exists(tempPartPath))
                    {
                        try
                        {
                            File.Delete(tempPartPath);
                        }
                        catch { }
                    }

                    if (File.Exists(tempZipPath))
                    {
                        try
                        {
                            File.Delete(tempZipPath);
                        }
                        catch (Exception ex)
                        {
                            Log.Warning(
                                ex,
                                "Failed to delete temporary textures zip file: {Path}",
                                tempZipPath
                            );
                        }
                    }
                }

                if (lockAcquired)
                {
                    _downloadGate.Release();
                }
            }
        }

        private static async Task<string?> TryResolveReleaseAssetUrlAsync(
            CancellationToken cancellationToken
        )
        {
            try
            {
                using HttpResponseMessage response = await _httpClient.GetAsync(
                    $"{Constants.GitHubApiUrl}/releases",
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken
                );

                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                List<GitHubReleaseModel>? releases = await JsonSerializer.DeserializeAsync<
                    List<GitHubReleaseModel>
                >(stream, cancellationToken: cancellationToken);

                if (releases != null)
                {
                    foreach (GitHubReleaseModel release in releases)
                    {
                        GitHubAssetModel? asset = release.Assets.FirstOrDefault(a =>
                            a.Name.Equals(
                                Constants.TexturesZipFileName,
                                StringComparison.OrdinalIgnoreCase
                            )
                        );

                        if (asset != null && !string.IsNullOrEmpty(asset.BrowserDownloadUrl))
                        {
                            Log.Information(
                                "Found textures.zip in release {Tag}: {Url}",
                                release.TagName,
                                asset.BrowserDownloadUrl
                            );
                            return asset.BrowserDownloadUrl;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to resolve textures.zip via GitHub releases API.");
            }

            return null;
        }

        public async Task<bool> SyncDeltaTexturesAsync(
            Action<string, double>? onProgress = null,
            CancellationToken cancellationToken = default
        )
        {
            bool lockAcquired = false;
            try
            {
                await _downloadGate.WaitAsync(cancellationToken);
                lockAcquired = true;
                CleanupOrphanedTempFiles();

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string texturesDir = Path.Combine(baseDir, "Textures");
                if (!Directory.Exists(texturesDir))
                {
                    return false;
                }

                TextureManifestModel? remoteManifest = await FetchRemoteManifestAsync(
                    cancellationToken
                );
                if (remoteManifest == null || remoteManifest.Files.Count == 0)
                {
                    Log.Debug("Remote texture manifest unavailable or empty; skipping delta sync.");
                    return true;
                }

                string localManifestPath = Path.Combine(
                    texturesDir,
                    Constants.TexturesManifestFileName
                );
                TextureManifestModel? localManifest = await LoadOrBuildLocalManifestAsync(
                    texturesDir,
                    localManifestPath,
                    cancellationToken
                );

                List<KeyValuePair<string, TextureManifestFileEntry>> toDownload = [];
                string safeRoot = Path.GetFullPath(texturesDir);
                if (!safeRoot.EndsWith(Path.DirectorySeparatorChar))
                {
                    safeRoot += Path.DirectorySeparatorChar;
                }

                foreach (KeyValuePair<string, TextureManifestFileEntry> kvp in remoteManifest.Files)
                {
                    string relPath = kvp.Key.Replace('\\', '/').TrimStart('/');
                    if (
                        string.IsNullOrWhiteSpace(relPath)
                        || relPath.Split('/').Any(seg => seg is ".." or ".")
                        || relPath.StartsWith("Premium/", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        continue;
                    }

                    string destPath = Path.GetFullPath(
                        Path.Combine(safeRoot, relPath.Replace('/', Path.DirectorySeparatorChar))
                    );
                    if (!destPath.StartsWith(safeRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    bool needsDownload =
                        !File.Exists(destPath)
                        || localManifest == null
                        || !localManifest.Files.TryGetValue(
                            relPath,
                            out TextureManifestFileEntry? localEntry
                        )
                        || !string.Equals(
                            localEntry.Sha256,
                            kvp.Value.Sha256,
                            StringComparison.OrdinalIgnoreCase
                        );

                    if (needsDownload)
                    {
                        toDownload.Add(
                            new KeyValuePair<string, TextureManifestFileEntry>(relPath, kvp.Value)
                        );
                    }
                }

                if (toDownload.Count == 0)
                {
                    await PersistDeltaManifestAndVersionAsync(
                        texturesDir,
                        localManifestPath,
                        remoteManifest,
                        cancellationToken
                    );
                    Log.Debug("Texture pack is already up to date with remote manifest.");
                    return true;
                }

                Log.Information(
                    "Delta texture sync found {Count} new or updated texture file(s).",
                    toDownload.Count
                );

                if (File.Exists(localManifestPath))
                {
                    try
                    {
                        File.Delete(localManifestPath);
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Failed to invalidate local manifest before delta update.");
                    }
                }

                int completed = 0;
                int failed = 0;
                using SemaphoreSlim semaphore = new(8);
                List<Task> tasks = new(toDownload.Count);

                foreach (KeyValuePair<string, TextureManifestFileEntry> item in toDownload)
                {
                    tasks.Add(
                        Task.Run(
                            async () =>
                            {
                                await semaphore.WaitAsync(cancellationToken);
                                try
                                {
                                    string destPath = Path.GetFullPath(
                                        Path.Combine(
                                            safeRoot,
                                            item.Key.Replace('/', Path.DirectorySeparatorChar)
                                        )
                                    );
                                    bool ok = await DownloadSingleTextureAsync(
                                        item.Key,
                                        item.Value.Sha256,
                                        destPath,
                                        cancellationToken
                                    );
                                    if (!ok)
                                    {
                                        _ = Interlocked.Increment(ref failed);
                                    }
                                }
                                finally
                                {
                                    _ = semaphore.Release();
                                    int done = Interlocked.Increment(ref completed);
                                    double pct = (double)done / toDownload.Count * 100.0;
                                    onProgress?.Invoke(
                                        $"Updating textures... {pct:F0}% ({done}/{toDownload.Count})",
                                        pct
                                    );
                                }
                            },
                            cancellationToken
                        )
                    );
                }

                await Task.WhenAll(tasks);

                if (failed == 0)
                {
                    await PersistDeltaManifestAndVersionAsync(
                        texturesDir,
                        localManifestPath,
                        remoteManifest,
                        cancellationToken
                    );
                    Log.Information(
                        "Delta texture sync completed ({Count} file(s) updated).",
                        toDownload.Count
                    );
                    return true;
                }

                Log.Warning(
                    "Delta texture sync finished with {FailedCount} failed file(s).",
                    failed
                );
                return false;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Delta texture sync failed.");
                return false;
            }
            finally
            {
                if (lockAcquired)
                {
                    _ = _downloadGate.Release();
                }
            }
        }

        private static async Task PersistDeltaManifestAndVersionAsync(
            string texturesDir,
            string localManifestPath,
            TextureManifestModel remoteManifest,
            CancellationToken cancellationToken
        )
        {
            string manifestJson = JsonSerializer.Serialize(remoteManifest, ManifestJsonOptions);
            string tempManifestPath = $"{localManifestPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllTextAsync(tempManifestPath, manifestJson, cancellationToken);
                File.Move(tempManifestPath, localManifestPath, overwrite: true);
            }
            finally
            {
                try
                {
                    if (File.Exists(tempManifestPath))
                    {
                        File.Delete(tempManifestPath);
                    }
                }
                catch { }
            }

            string versionFile = Path.Combine(texturesDir, Constants.TexturesVersionFileName);
            string targetVersion = string.IsNullOrWhiteSpace(remoteManifest.PackVersion)
                ? Constants.RequiredTexturesPackVersion
                : remoteManifest.PackVersion;
            string tempVersionPath = $"{versionFile}.{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllTextAsync(
                    tempVersionPath,
                    $"Version={targetVersion}\nInstalledAt={DateTime.UtcNow:O}",
                    cancellationToken
                );
                File.Move(tempVersionPath, versionFile, overwrite: true);
            }
            finally
            {
                try
                {
                    if (File.Exists(tempVersionPath))
                    {
                        File.Delete(tempVersionPath);
                    }
                }
                catch { }
            }
        }

        private static readonly JsonSerializerOptions ManifestJsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = false,
        };

        private static async Task<TextureManifestModel?> FetchRemoteManifestAsync(
            CancellationToken cancellationToken
        )
        {
            (string Url, bool UseApiKey)[] sources =
            [
                (Constants.TexturesWorkerManifestUrl, true),
                ($"{Constants.GitHubRawUrl}/Textures/{Constants.TexturesManifestFileName}", false),
            ];

            foreach ((string url, bool useApiKey) in sources)
            {
                try
                {
                    using HttpRequestMessage req = new(HttpMethod.Get, url);
                    if (useApiKey)
                    {
                        req.Headers.Add("X-Api-Key", Constants.GatekeeperClientAppId);
                    }

                    using HttpResponseMessage res = await _httpClient.SendAsync(
                        req,
                        HttpCompletionOption.ResponseContentRead,
                        cancellationToken
                    );
                    if (!res.IsSuccessStatusCode)
                    {
                        continue;
                    }

                    await using Stream stream = await res.Content.ReadAsStreamAsync(
                        cancellationToken
                    );
                    TextureManifestModel? parsed =
                        await JsonSerializer.DeserializeAsync<TextureManifestModel>(
                            stream,
                            ManifestJsonOptions,
                            cancellationToken
                        );
                    if (parsed != null && parsed.Files.Count > 0)
                    {
                        if (
                            !string.IsNullOrWhiteSpace(parsed.PackVersion)
                            && !string.Equals(
                                parsed.PackVersion.Trim(),
                                Constants.RequiredTexturesPackVersion,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            Log.Warning(
                                "Skipping remote texture manifest from {Url}: packVersion '{Actual}' != required '{Required}'.",
                                url,
                                parsed.PackVersion,
                                Constants.RequiredTexturesPackVersion
                            );
                            continue;
                        }
                        return parsed;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Failed to fetch texture manifest from {Url}", url);
                }
            }

            return null;
        }

        private static async Task<TextureManifestModel?> LoadOrBuildLocalManifestAsync(
            string texturesDir,
            string localManifestPath,
            CancellationToken cancellationToken
        )
        {
            if (File.Exists(localManifestPath))
            {
                try
                {
                    await using FileStream fs = File.OpenRead(localManifestPath);
                    TextureManifestModel? parsed =
                        await JsonSerializer.DeserializeAsync<TextureManifestModel>(
                            fs,
                            ManifestJsonOptions,
                            cancellationToken
                        );
                    if (parsed != null)
                    {
                        return parsed;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to read local textures_manifest.json; rebuilding.");
                }
            }

            return await Task.Run(
                () =>
                {
                    Dictionary<string, TextureManifestFileEntry> entries = new(
                        StringComparer.OrdinalIgnoreCase
                    );
                    foreach (
                        string file in Directory.EnumerateFiles(
                            texturesDir,
                            "*.*",
                            SearchOption.AllDirectories
                        )
                    )
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string rel = Path.GetRelativePath(texturesDir, file).Replace('\\', '/');
                        if (
                            rel.StartsWith("Premium/", StringComparison.OrdinalIgnoreCase)
                            || rel.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                            || rel.Equals(
                                Constants.TexturesVersionFileName,
                                StringComparison.OrdinalIgnoreCase
                            )
                            || rel.Equals(
                                Constants.TexturesManifestFileName,
                                StringComparison.OrdinalIgnoreCase
                            )
                            || rel.Equals(
                                "Encrypted/.encrypt_cache.json",
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            continue;
                        }

                        FileInfo fi = new(file);
                        using FileStream fs = File.OpenRead(file);
                        string sha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                        entries[rel] = new TextureManifestFileEntry
                        {
                            Sha256 = sha,
                            Size = fi.Length,
                        };
                    }

                    return new TextureManifestModel
                    {
                        PackVersion = Constants.RequiredTexturesPackVersion,
                        GeneratedAtUtc = DateTime.UtcNow.ToString("O"),
                        Files = entries,
                    };
                },
                cancellationToken
            );
        }

        private static async Task<bool> DownloadSingleTextureAsync(
            string relativePath,
            string expectedSha256,
            string destPath,
            CancellationToken cancellationToken
        )
        {
            if (
                string.IsNullOrWhiteSpace(expectedSha256)
                || expectedSha256.Length != 64
                || !expectedSha256.All(Uri.IsHexDigit)
            )
            {
                Log.Warning(
                    "Skipping texture {RelPath}: manifest entry has invalid or missing SHA-256 digest.",
                    relativePath
                );
                return false;
            }

            string encodedRel = string.Join(
                "/",
                relativePath.Split('/').Select(Uri.EscapeDataString)
            );
            (string Url, bool UseApiKey)[] mirrors =
            [
                ($"{Constants.TexturesWorkerBaseUrl}/{encodedRel}", true),
                ($"{Constants.GitHubRawUrl}/Textures/{encodedRel}", false),
            ];

            foreach ((string url, bool useApiKey) in mirrors)
            {
                try
                {
                    using HttpRequestMessage req = new(HttpMethod.Get, url);
                    if (useApiKey)
                    {
                        req.Headers.Add("X-Api-Key", Constants.GatekeeperClientAppId);
                    }

                    using HttpResponseMessage res = await _httpClient.SendAsync(
                        req,
                        HttpCompletionOption.ResponseContentRead,
                        cancellationToken
                    );
                    if (!res.IsSuccessStatusCode)
                    {
                        continue;
                    }

                    byte[] data = await res.Content.ReadAsByteArrayAsync(cancellationToken);
                    string actualSha = Convert
                        .ToHexString(SHA256.HashData(data))
                        .ToLowerInvariant();
                    if (
                        !string.Equals(
                            actualSha,
                            expectedSha256,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        Log.Warning(
                            "SHA-256 mismatch for {RelPath} from {Url}. Expected {Expected}, got {Actual}.",
                            relativePath,
                            url,
                            expectedSha256,
                            actualSha
                        );
                        continue;
                    }

                    string? parentDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(parentDir))
                    {
                        _ = Directory.CreateDirectory(parentDir);
                    }

                    string tempPath = $"{destPath}.{Guid.NewGuid():N}.tmp";
                    try
                    {
                        await File.WriteAllBytesAsync(tempPath, data, cancellationToken);
                        File.Move(tempPath, destPath, overwrite: true);
                        return true;
                    }
                    finally
                    {
                        try
                        {
                            if (File.Exists(tempPath))
                            {
                                File.Delete(tempPath);
                            }
                        }
                        catch { }
                    }
                }
                catch (Exception ex)
                {
                    Log.Debug(
                        ex,
                        "Failed to download delta texture {RelPath} from {Url}",
                        relativePath,
                        url
                    );
                }
            }

            return false;
        }

        private sealed class TextureManifestModel
        {
            [JsonPropertyName("packVersion")]
            public string PackVersion { get; set; } = string.Empty;

            [JsonPropertyName("generatedAtUtc")]
            public string GeneratedAtUtc { get; set; } = string.Empty;

            [JsonPropertyName("files")]
            public Dictionary<string, TextureManifestFileEntry> Files { get; set; } =
                new(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class TextureManifestFileEntry
        {
            [JsonPropertyName("sha256")]
            public string Sha256 { get; set; } = string.Empty;

            [JsonPropertyName("size")]
            public long Size { get; set; }
        }
    }
}
