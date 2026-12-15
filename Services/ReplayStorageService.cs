using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Serilog;
using ZstdSharp;

namespace TextureSwapper.Services
{
    public sealed partial class ReplayStorageService : IDisposable
    {
        public const int FormatVersion = 1;
        public const int MaxUncompressedReplayBytes = 64 * 1024 * 1024;
        public const int MaxSharedReplayBytes = 12 * 1024 * 1024;
        public const int MaxChunkBytes = 8 * 1024 * 1024;
        public const int DefaultMaxUnpinnedReplays = 25;
        public const long DefaultMaxTotalBytes = 250L * 1024 * 1024;
        private static readonly long SessionIdleTimeoutMs = (long)
            TimeSpan.FromMinutes(30).TotalMilliseconds;

        private static readonly byte[] MagicBytes = [(byte)'P', (byte)'T', (byte)'R', (byte)'P'];
        private static readonly HashSet<int> BattleChatPacketIds =
        [
            0x4b19ca1f,
            0x5b5be633,
            0x24290830,
            unchecked((int)0xe5375ec2), // -0x1ac8a13e
            unchecked((int)0xd9aafdf0), // -0x26550210
            unchecked((int)0xb0a5086c), // -0x4f5af794
            0x385a9f8d,
        ];

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private static readonly JsonSerializerOptions CompactJsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private readonly string _replaysDir;
        private readonly string _stagingDir;
        private readonly string _indexPath;
        private readonly object _indexLock = new();
        private readonly ConcurrentDictionary<string, StagingSession> _sessions = new(
            StringComparer.Ordinal
        );
        private readonly Timer _idleEvictionTimer;
        private int _disposed;

        private sealed class StagingSession
        {
            public required string ReplayId { get; init; }
            public required string TempFilePath { get; init; }
            public required ReplayStartRequest StartMeta { get; init; }
            public long StartedUtcMs { get; init; }
            public long LastActivityUtcMs;
            public long BytesWritten { get; set; }
            public object WriteLock { get; } = new();
            public FileStream? Stream { get; set; }
        }

        public sealed class ReplayPlayerInfo
        {
            public string Nickname { get; set; } = string.Empty;
            public int Team { get; set; } = 2;
            public int Rank { get; set; }
            public string Turret { get; set; } = string.Empty;
            public string Hull { get; set; } = string.Empty;
        }

        public sealed class ReplayEventMarker
        {
            public long TMs { get; set; }
            public string Kind { get; set; } = string.Empty;
            public string Label { get; set; } = string.Empty;
        }

        public sealed class ReplayStartRequest
        {
            public string? BattleId { get; set; }
            public string? MapName { get; set; }
            public string? Mode { get; set; }
            public string? RecorderUserId { get; set; }
            public string? ClientBuildFingerprint { get; set; }
            public long StartedAt { get; set; }
        }

        public sealed class ReplayFinishRequest
        {
            public string? BattleId { get; set; }
            public string? MapName { get; set; }
            public string? Mode { get; set; }
            public string? RecorderUserId { get; set; }
            public string? ClientBuildFingerprint { get; set; }
            public long StartedAt { get; set; }
            public long DurationMs { get; set; }
            public string? Result { get; set; }
            public int Kills { get; set; }
            public int Deaths { get; set; }
            public int Score { get; set; }
            public string? TeamScore { get; set; }
            public int Place { get; set; }
            public int Crystals { get; set; }
            public int RoundNumber { get; set; }
            public string? Turret { get; set; }
            public string? Hull { get; set; }
            public string? Paint { get; set; }
            public int FrameCount { get; set; }
            public int? MaxUnpinnedReplays { get; set; }
            public List<string>? ResourceManifests { get; set; }
            public List<ReplayPlayerInfo>? Players { get; set; }
            public List<ReplayEventMarker>? Events { get; set; }
        }

        public sealed class ReplayIndexEntry
        {
            public string ReplayId { get; set; } = string.Empty;
            public string BattleId { get; set; } = string.Empty;
            public string MapName { get; set; } = "Battle";
            public string Mode { get; set; } = "DM";
            public string RecorderUserId { get; set; } = string.Empty;
            public string ClientBuildFingerprint { get; set; } = string.Empty;
            public long StartedAt { get; set; }
            public long DurationMs { get; set; }
            public string Result { get; set; } = "DRAW";
            public int Kills { get; set; }
            public int Deaths { get; set; }
            public int Score { get; set; }
            public string TeamScore { get; set; } = string.Empty;
            public int Place { get; set; }
            public int Crystals { get; set; }
            public int RoundNumber { get; set; } = 1;
            public string Turret { get; set; } = string.Empty;
            public string Hull { get; set; } = string.Empty;
            public string Paint { get; set; } = string.Empty;
            public int FrameCount { get; set; }
            public int ManifestCount { get; set; }
            public long CompressedBytes { get; set; }
            public long UncompressedBytes { get; set; }
            public bool Pinned { get; set; }
            public string? ShareCode { get; set; }
            public long? ShareExpiresAt { get; set; }
            public bool ShareStrippedChat { get; set; }
            public bool Trimmed { get; set; }
            public string? TrimSourceReplayId { get; set; }
            public long? TrimStartMs { get; set; }
            public long? TrimEndMs { get; set; }
            public List<ReplayPlayerInfo>? Players { get; set; }
            public List<ReplayEventMarker>? Events { get; set; }
        }

        [GeneratedRegex("^[A-Za-z0-9_-]{8,64}$")]
        private static partial Regex SafeReplayIdRegex();

        public ReplayStorageService()
            : this(
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "TextureSwapper",
                    "Replays"
                )
            ) { }

        public ReplayStorageService(string replaysDirectory)
        {
            _replaysDir = replaysDirectory;
            _stagingDir = Path.Combine(_replaysDir, ".staging");
            _indexPath = Path.Combine(_replaysDir, "index.json");
            Directory.CreateDirectory(_replaysDir);
            Directory.CreateDirectory(_stagingDir);
            CleanupStaleStaging();
            _idleEvictionTimer = new Timer(
                _ => EvictIdleSessions(),
                null,
                TimeSpan.FromMinutes(5),
                TimeSpan.FromMinutes(5)
            );
        }

        public static bool IsSafeReplayId(string? replayId)
        {
            return !string.IsNullOrEmpty(replayId) && SafeReplayIdRegex().IsMatch(replayId);
        }

        public string StartSession(ReplayStartRequest req)
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                string replayId =
                    $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
                string tempPath = Path.Combine(_stagingDir, $"{replayId}.tmp");
                FileStream stream = new(
                    tempPath,
                    FileMode.Create,
                    FileAccess.ReadWrite,
                    FileShare.Read,
                    bufferSize: 32768
                );
                StagingSession session = new()
                {
                    ReplayId = replayId,
                    TempFilePath = tempPath,
                    StartMeta = req,
                    StartedUtcMs = nowMs,
                    LastActivityUtcMs = nowMs,
                    Stream = stream,
                };
                _sessions[replayId] = session;
                return replayId;
            }

            throw new ObjectDisposedException(nameof(ReplayStorageService));
        }

        public bool AppendChunk(string replayId, ReadOnlySpan<byte> chunkBytes)
        {
            if (
                !IsSafeReplayId(replayId) || !_sessions.TryGetValue(replayId, out StagingSession? s)
            )
            {
                return false;
            }

            Interlocked.Exchange(
                ref s.LastActivityUtcMs,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            );

            if (chunkBytes.Length == 0)
            {
                return true;
            }

            if (chunkBytes.Length > MaxChunkBytes)
            {
                return false;
            }

            lock (s.WriteLock)
            {
                if (s.Stream == null)
                {
                    return false;
                }
                if (s.BytesWritten + chunkBytes.Length > MaxUncompressedReplayBytes)
                {
                    return false;
                }
                s.Stream.Write(chunkBytes);
                s.BytesWritten += chunkBytes.Length;
                return true;
            }
        }

        public ReplayIndexEntry? FinishSession(string replayId, ReplayFinishRequest req)
        {
            if (!IsSafeReplayId(replayId) || !_sessions.TryRemove(replayId, out StagingSession? s))
            {
                return null;
            }

            byte[] stagedFrameBytes;
            lock (s.WriteLock)
            {
                try
                {
                    s.Stream?.Flush();
                    s.Stream?.Dispose();
                    s.Stream = null;
                    stagedFrameBytes = File.Exists(s.TempFilePath)
                        ? File.ReadAllBytes(s.TempFilePath)
                        : [];
                }
                finally
                {
                    TryDeleteFile(s.TempFilePath);
                }
            }

            if (stagedFrameBytes.Length == 0)
            {
                return null;
            }

            List<byte[]> manifests = [];
            if (req.ResourceManifests != null)
            {
                foreach (string b64 in req.ResourceManifests)
                {
                    if (string.IsNullOrWhiteSpace(b64))
                    {
                        continue;
                    }
                    try
                    {
                        byte[] raw = Convert.FromBase64String(b64);
                        if (raw.Length > 0)
                        {
                            manifests.Add(raw);
                        }
                    }
                    catch { }
                }
            }

            long startedAt =
                req.StartedAt > 0
                    ? req.StartedAt
                    : (s.StartMeta.StartedAt > 0 ? s.StartMeta.StartedAt : s.StartedUtcMs);

            ReplayIndexEntry entry = new()
            {
                ReplayId = replayId,
                BattleId = req.BattleId ?? s.StartMeta.BattleId ?? string.Empty,
                MapName = req.MapName ?? s.StartMeta.MapName ?? "Battle",
                Mode = req.Mode ?? s.StartMeta.Mode ?? "DM",
                RecorderUserId = req.RecorderUserId ?? s.StartMeta.RecorderUserId ?? string.Empty,
                ClientBuildFingerprint = req.ClientBuildFingerprint
                    ?? s.StartMeta.ClientBuildFingerprint
                    ?? string.Empty,
                StartedAt = startedAt,
                DurationMs = Math.Max(0, req.DurationMs),
                Result = string.IsNullOrWhiteSpace(req.Result) ? "DRAW" : req.Result,
                Kills = Math.Max(0, req.Kills),
                Deaths = Math.Max(0, req.Deaths),
                Score = Math.Max(0, req.Score),
                TeamScore = req.TeamScore ?? string.Empty,
                Place = Math.Max(0, req.Place),
                Crystals = Math.Max(0, req.Crystals),
                RoundNumber = Math.Max(1, req.RoundNumber),
                Turret = req.Turret ?? string.Empty,
                Hull = req.Hull ?? string.Empty,
                Paint = req.Paint ?? string.Empty,
                FrameCount = Math.Max(0, req.FrameCount),
                ManifestCount = manifests.Count,
                Pinned = false,
                Players = req.Players,
                Events = req.Events,
            };

            byte[] uncompressed = BuildContainer(entry, manifests, stagedFrameBytes);
            if (uncompressed.Length > MaxUncompressedReplayBytes)
            {
                Log.Warning(
                    "Replay {ReplayId} exceeded max uncompressed size ({Size} bytes); discarding.",
                    replayId,
                    uncompressed.Length
                );
                return null;
            }

            byte[] compressed;
            using (Compressor comp = new(6))
            {
                compressed = comp.Wrap(uncompressed).ToArray();
            }

            entry.UncompressedBytes = uncompressed.Length;
            entry.CompressedBytes = compressed.Length;

            string finalPath = GetReplayFilePath(replayId);
            WriteAtomicBytes(finalPath, compressed);

            lock (_indexLock)
            {
                List<ReplayIndexEntry> index = LoadIndexInternal();
                index.RemoveAll(e => string.Equals(e.ReplayId, replayId, StringComparison.Ordinal));
                index.Insert(0, entry);
                EnforceRetentionInternal(
                    index,
                    req.MaxUnpinnedReplays ?? DefaultMaxUnpinnedReplays,
                    DefaultMaxTotalBytes
                );
                SaveIndexInternal(index);
            }

            return entry;
        }

        public void AbortSession(string replayId)
        {
            if (!IsSafeReplayId(replayId) || !_sessions.TryRemove(replayId, out StagingSession? s))
            {
                return;
            }

            lock (s.WriteLock)
            {
                try
                {
                    s.Stream?.Dispose();
                    s.Stream = null;
                }
                catch { }
                TryDeleteFile(s.TempFilePath);
            }
        }

        public List<ReplayIndexEntry> ListReplays()
        {
            lock (_indexLock)
            {
                List<ReplayIndexEntry> index = LoadIndexInternal();
                int before = index.Count;
                index.RemoveAll(e =>
                    !IsSafeReplayId(e.ReplayId) || !File.Exists(GetReplayFilePath(e.ReplayId))
                );
                if (index.Count != before)
                {
                    SaveIndexInternal(index);
                }
                return [.. index.OrderByDescending(e => e.StartedAt)];
            }
        }

        public byte[]? ReadDecompressedReplay(string replayId)
        {
            if (!IsSafeReplayId(replayId))
            {
                return null;
            }

            string path = GetReplayFilePath(replayId);
            if (!File.Exists(path))
            {
                return null;
            }

            byte[] compressed = File.ReadAllBytes(path);
            byte[] uncompressed = DecompressBounded(compressed);
            return ValidateContainerMagic(uncompressed) ? uncompressed : null;
        }

        public bool SetPinned(string replayId, bool pinned)
        {
            if (!IsSafeReplayId(replayId))
            {
                return false;
            }

            lock (_indexLock)
            {
                List<ReplayIndexEntry> index = LoadIndexInternal();
                ReplayIndexEntry? item = index.FirstOrDefault(e =>
                    string.Equals(e.ReplayId, replayId, StringComparison.Ordinal)
                );
                if (item == null)
                {
                    return false;
                }
                item.Pinned = pinned;
                SaveIndexInternal(index);
                return true;
            }
        }

        public ReplayIndexEntry? GetReplayEntry(string replayId)
        {
            if (!IsSafeReplayId(replayId) || !File.Exists(GetReplayFilePath(replayId)))
            {
                return null;
            }

            lock (_indexLock)
            {
                List<ReplayIndexEntry> index = LoadIndexInternal();
                return index.FirstOrDefault(e =>
                    string.Equals(e.ReplayId, replayId, StringComparison.Ordinal)
                );
            }
        }

        public bool SetShareInfo(
            string replayId,
            string? shareCode,
            long? expiresAt,
            bool strippedChat
        )
        {
            if (!IsSafeReplayId(replayId))
            {
                return false;
            }

            lock (_indexLock)
            {
                List<ReplayIndexEntry> index = LoadIndexInternal();
                ReplayIndexEntry? item = index.FirstOrDefault(e =>
                    string.Equals(e.ReplayId, replayId, StringComparison.Ordinal)
                );
                if (item == null)
                {
                    return false;
                }
                item.ShareCode = string.IsNullOrWhiteSpace(shareCode) ? null : shareCode;
                item.ShareExpiresAt = expiresAt;
                item.ShareStrippedChat = strippedChat;
                SaveIndexInternal(index);
                return true;
            }
        }

        public bool DeleteReplay(string replayId)
        {
            if (!IsSafeReplayId(replayId))
            {
                return false;
            }

            string path = GetReplayFilePath(replayId);
            bool existed = File.Exists(path);
            TryDeleteFile(path);

            lock (_indexLock)
            {
                List<ReplayIndexEntry> index = LoadIndexInternal();
                int removed = index.RemoveAll(e =>
                    string.Equals(e.ReplayId, replayId, StringComparison.Ordinal)
                );
                if (removed > 0)
                {
                    SaveIndexInternal(index);
                    existed = true;
                }
            }

            return existed;
        }

        public byte[]? ExportReplayBytes(string replayId, bool stripChat)
        {
            if (!IsSafeReplayId(replayId))
            {
                return null;
            }

            string path = GetReplayFilePath(replayId);
            if (!File.Exists(path))
            {
                return null;
            }

            if (!stripChat)
            {
                return File.ReadAllBytes(path);
            }

            byte[]? raw = ReadDecompressedReplay(replayId);
            if (
                raw == null
                || !TryParseContainerParts(
                    raw,
                    out byte[] headerJson,
                    out List<byte[]> manifests,
                    out ReadOnlyMemory<byte> framesMem
                )
            )
            {
                return null;
            }

            using MemoryStream filteredFrames = new();
            ReadOnlySpan<byte> frames = framesMem.Span;
            int offset = 0;
            int keptCount = 0;
            while (offset + 13 <= frames.Length)
            {
                int packetId = BinaryPrimitives.ReadInt32LittleEndian(frames.Slice(offset + 5, 4));
                uint len = BinaryPrimitives.ReadUInt32LittleEndian(frames.Slice(offset + 9, 4));
                if (len > MaxUncompressedReplayBytes || offset + 13 + (int)len > frames.Length)
                {
                    break;
                }
                int frameTotal = 13 + (int)len;
                if (!BattleChatPacketIds.Contains(packetId))
                {
                    filteredFrames.Write(frames.Slice(offset, frameTotal));
                    keptCount++;
                }
                offset += frameTotal;
            }

            ReplayIndexEntry? headerObj = JsonSerializer.Deserialize<ReplayIndexEntry>(
                headerJson,
                CompactJsonOptions
            );
            if (headerObj != null)
            {
                headerObj.FrameCount = keptCount;
                headerJson = JsonSerializer.SerializeToUtf8Bytes(headerObj, CompactJsonOptions);
            }

            byte[] rebuilt = AssembleContainerBytes(
                headerJson,
                manifests,
                filteredFrames.ToArray()
            );
            using Compressor comp = new(6);
            return comp.Wrap(rebuilt).ToArray();
        }

        public ReplayIndexEntry? SaveConstructedReplay(ReadOnlySpan<byte> uncompressedPtrpBytes)
        {
            if (
                uncompressedPtrpBytes.IsEmpty
                || uncompressedPtrpBytes.Length > MaxUncompressedReplayBytes
            )
            {
                return null;
            }

            byte[] raw = uncompressedPtrpBytes.ToArray();
            if (
                !ValidateContainerMagic(raw)
                || !TryParseContainerParts(
                    raw,
                    out byte[] headerBytes,
                    out List<byte[]> manifests,
                    out ReadOnlyMemory<byte> framesMem
                )
            )
            {
                return null;
            }

            if (framesMem.IsEmpty)
            {
                return null;
            }

            ReplayIndexEntry? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<ReplayIndexEntry>(
                    headerBytes,
                    CompactJsonOptions
                );
            }
            catch
            {
                return null;
            }

            if (parsed == null)
            {
                return null;
            }

            lock (_indexLock)
            {
                string replayId =
                    $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
                while (File.Exists(GetReplayFilePath(replayId)))
                {
                    replayId =
                        $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
                }

                parsed.ReplayId = replayId;
                parsed.Pinned = true;
                parsed.ManifestCount = manifests.Count;
                parsed.ShareCode = null;
                parsed.ShareExpiresAt = null;
                parsed.ShareStrippedChat = false;

                byte[] canonicalUncompressed = BuildContainer(parsed, manifests, framesMem.Span);
                if (canonicalUncompressed.Length > MaxUncompressedReplayBytes)
                {
                    return null;
                }

                byte[] compressed;
                using (Compressor comp = new(6))
                {
                    compressed = comp.Wrap(canonicalUncompressed).ToArray();
                }

                parsed.UncompressedBytes = canonicalUncompressed.Length;
                parsed.CompressedBytes = compressed.Length;

                WriteAtomicBytes(GetReplayFilePath(replayId), compressed);

                List<ReplayIndexEntry> index = LoadIndexInternal();
                index.RemoveAll(e => string.Equals(e.ReplayId, replayId, StringComparison.Ordinal));
                index.Insert(0, parsed);
                SaveIndexInternal(index);
                return parsed;
            }
        }

        public ReplayIndexEntry? ImportReplay(ReadOnlySpan<byte> zstdBytes)
        {
            if (
                zstdBytes.Length < 4
                || zstdBytes[0] != 0x28
                || zstdBytes[1] != 0xB5
                || zstdBytes[2] != 0x2F
                || zstdBytes[3] != 0xFD
            )
            {
                return null;
            }

            byte[] uncompressed;
            try
            {
                uncompressed = DecompressBounded(zstdBytes.ToArray());
            }
            catch
            {
                return null;
            }

            if (
                !ValidateContainerMagic(uncompressed)
                || !TryParseContainerParts(uncompressed, out byte[] headerBytes, out _, out _)
            )
            {
                return null;
            }

            ReplayIndexEntry? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<ReplayIndexEntry>(
                    headerBytes,
                    CompactJsonOptions
                );
            }
            catch
            {
                return null;
            }

            if (parsed == null)
            {
                return null;
            }

            string candidateId = IsSafeReplayId(parsed.ReplayId)
                ? parsed.ReplayId
                : $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";

            lock (_indexLock)
            {
                if (File.Exists(GetReplayFilePath(candidateId)))
                {
                    candidateId =
                        $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
                }

                parsed.ReplayId = candidateId;
                parsed.Pinned = true;
                parsed.UncompressedBytes = uncompressed.Length;
                parsed.CompressedBytes = zstdBytes.Length;

                WriteAtomicBytes(GetReplayFilePath(candidateId), zstdBytes.ToArray());

                List<ReplayIndexEntry> index = LoadIndexInternal();
                index.RemoveAll(e =>
                    string.Equals(e.ReplayId, candidateId, StringComparison.Ordinal)
                );
                index.Insert(0, parsed);
                SaveIndexInternal(index);
                return parsed;
            }
        }

        private string GetReplayFilePath(string replayId)
        {
            return Path.Combine(_replaysDir, $"{replayId}.ptreplay");
        }

        private static byte[] BuildContainer(
            ReplayIndexEntry header,
            IReadOnlyList<byte[]> manifests,
            ReadOnlySpan<byte> frameBytes
        )
        {
            byte[] headerJson = JsonSerializer.SerializeToUtf8Bytes(header, CompactJsonOptions);
            return AssembleContainerBytes(headerJson, manifests, frameBytes);
        }

        private static byte[] AssembleContainerBytes(
            ReadOnlySpan<byte> headerJson,
            IReadOnlyList<byte[]> manifests,
            ReadOnlySpan<byte> frameBytes
        )
        {
            using MemoryStream ms = new(16 + headerJson.Length + frameBytes.Length);
            Span<byte> scratch = stackalloc byte[8];

            ms.Write(MagicBytes);
            BinaryPrimitives.WriteUInt16LittleEndian(scratch[..2], FormatVersion);
            BinaryPrimitives.WriteUInt16LittleEndian(scratch.Slice(2, 2), 0);
            ms.Write(scratch[..4]);

            BinaryPrimitives.WriteUInt32LittleEndian(scratch[..4], (uint)headerJson.Length);
            ms.Write(scratch[..4]);
            ms.Write(headerJson);

            BinaryPrimitives.WriteUInt32LittleEndian(scratch[..4], (uint)manifests.Count);
            ms.Write(scratch[..4]);
            foreach (byte[] m in manifests)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(scratch[..4], (uint)m.Length);
                ms.Write(scratch[..4]);
                ms.Write(m);
            }

            ms.Write(frameBytes);
            return ms.ToArray();
        }

        private static bool ValidateContainerMagic(ReadOnlySpan<byte> data)
        {
            if (data.Length < 16)
            {
                return false;
            }
            if (!data[..4].SequenceEqual(MagicBytes))
            {
                return false;
            }
            ushort version = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4, 2));
            return version == FormatVersion;
        }

        private static bool TryParseContainerParts(
            byte[] data,
            out byte[] headerJson,
            out List<byte[]> manifests,
            out ReadOnlyMemory<byte> framesMem
        )
        {
            headerJson = [];
            manifests = [];
            framesMem = ReadOnlyMemory<byte>.Empty;

            if (!ValidateContainerMagic(data))
            {
                return false;
            }

            int pos = 8;
            uint headerLen = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos, 4));
            pos += 4;
            if (headerLen > 4 * 1024 * 1024 || pos + (int)headerLen + 4 > data.Length)
            {
                return false;
            }
            headerJson = data.AsSpan(pos, (int)headerLen).ToArray();
            pos += (int)headerLen;

            uint manifestCount = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos, 4));
            pos += 4;
            if (manifestCount > 2048)
            {
                return false;
            }

            for (uint i = 0; i < manifestCount; i++)
            {
                if (pos + 4 > data.Length)
                {
                    return false;
                }
                uint mLen = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos, 4));
                pos += 4;
                if (mLen > MaxUncompressedReplayBytes || pos + (int)mLen > data.Length)
                {
                    return false;
                }
                manifests.Add(data.AsSpan(pos, (int)mLen).ToArray());
                pos += (int)mLen;
            }

            framesMem = data.AsMemory(pos);
            return true;
        }

        private static byte[] DecompressBounded(byte[] zstdBytes)
        {
            using MemoryStream input = new(zstdBytes);
            using DecompressionStream ds = new(input);
            using MemoryStream output = new();
            byte[] buf = new byte[65536];
            int total = 0;
            int read;
            while ((read = ds.Read(buf, 0, buf.Length)) > 0)
            {
                total += read;
                if (total > MaxUncompressedReplayBytes)
                {
                    throw new InvalidDataException(
                        "Replay exceeds maximum allowed uncompressed size."
                    );
                }
                output.Write(buf, 0, read);
            }
            return output.ToArray();
        }

        private List<ReplayIndexEntry> LoadIndexInternal()
        {
            if (!File.Exists(_indexPath))
            {
                return [];
            }

            try
            {
                string json = File.ReadAllText(_indexPath, Encoding.UTF8);
                return JsonSerializer.Deserialize<List<ReplayIndexEntry>>(json, JsonOptions) ?? [];
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to read replay index.json; starting fresh.");
                return [];
            }
        }

        private void SaveIndexInternal(List<ReplayIndexEntry> index)
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(index, JsonOptions);
            WriteAtomicBytes(_indexPath, bytes);
        }

        private void EnforceRetentionInternal(
            List<ReplayIndexEntry> index,
            int maxUnpinnedCount,
            long maxTotalBytes
        )
        {
            int cap = Math.Clamp(maxUnpinnedCount, 1, 500);
            List<ReplayIndexEntry> ordered = [.. index.OrderByDescending(e => e.StartedAt)];

            int unpinnedSeen = 0;
            long runningBytes = 0;
            List<string> toDelete = [];

            foreach (ReplayIndexEntry entry in ordered)
            {
                long sz = entry.CompressedBytes;
                if (sz <= 0 && File.Exists(GetReplayFilePath(entry.ReplayId)))
                {
                    sz = new FileInfo(GetReplayFilePath(entry.ReplayId)).Length;
                }

                if (entry.Pinned)
                {
                    runningBytes += sz;
                    continue;
                }

                unpinnedSeen++;
                if (unpinnedSeen > cap || runningBytes + sz > maxTotalBytes)
                {
                    toDelete.Add(entry.ReplayId);
                }
                else
                {
                    runningBytes += sz;
                }
            }

            if (toDelete.Count > 0)
            {
                HashSet<string> delSet = new(toDelete, StringComparer.Ordinal);
                index.RemoveAll(e => delSet.Contains(e.ReplayId));
                foreach (string id in toDelete)
                {
                    TryDeleteFile(GetReplayFilePath(id));
                }
            }
        }

        private void CleanupStaleStaging()
        {
            try
            {
                DateTime cutoff = DateTime.UtcNow.AddHours(-2);
                foreach (string file in Directory.EnumerateFiles(_stagingDir, "*.tmp"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < cutoff)
                        {
                            File.Delete(file);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void WriteAtomicBytes(string targetPath, byte[] bytes)
        {
            string tmp = $"{targetPath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, targetPath, overwrite: true);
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

        private void EvictIdleSessions()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            long cutoffMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - SessionIdleTimeoutMs;
            foreach (KeyValuePair<string, StagingSession> kv in _sessions)
            {
                if (Interlocked.Read(ref kv.Value.LastActivityUtcMs) < cutoffMs)
                {
                    AbortSession(kv.Key);
                }
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                _idleEvictionTimer.Dispose();
            }
            catch { }

            foreach (string id in _sessions.Keys)
            {
                AbortSession(id);
            }
        }
    }
}
