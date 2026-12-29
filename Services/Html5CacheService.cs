using Serilog;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TextureSwapper.Core.Interfaces;
using TextureSwapper.Core.Models;
using TextureSwapper.Helpers.Utilities;
using ZstdSharp;

namespace TextureSwapper.Services
{
    public partial class Html5CacheService(
        IBntArchiveService bntArchiveService,
        ISettingsService? settingsService = null,
        IPremiumService? premiumService = null
    ) : IHtml5CacheService
    {
        private const string LevelDbFolderName = "https_play-protanki.com_0.indexeddb.leveldb";
        private const string BlobFolderName = "https_play-protanki.com_0.indexeddb.blob";
        private const int LogBlockSize = 32768;

        private const byte ObjectStoreDataEntryType = 0x01;
        private const byte BlobEntryType = 0x03;

        private static readonly byte[] BytesFieldTag =
        [
            0x22,
            0x05,
            (byte)'b',
            (byte)'y',
            (byte)'t',
            (byte)'e',
            (byte)'s',
        ];
        private static readonly byte[] UpdatedAtFieldTag =
        [
            0x22,
            0x09,
            (byte)'u',
            (byte)'p',
            (byte)'d',
            (byte)'a',
            (byte)'t',
            (byte)'e',
            (byte)'d',
            (byte)'A',
            (byte)'t',
        ];
        private static readonly byte[] DataFieldTag =
        [
            0x22,
            0x04,
            (byte)'d',
            (byte)'a',
            (byte)'t',
            (byte)'a',
            (byte)'B',
        ];
        private static readonly byte[] ObjectTrailer = [0x7B, 0x08];
        private static readonly byte[] ChecksumFieldTag =
        [
            0x22,
            0x08,
            (byte)'c',
            (byte)'h',
            (byte)'e',
            (byte)'c',
            (byte)'k',
            (byte)'s',
            (byte)'u',
            (byte)'m',
        ];
        private static readonly byte[] WrapperMimeUtf16Be = Encoding.BigEndianUnicode.GetBytes(
            "application/vnd.blink-idb-value-wrapper"
        );

        private readonly IBntArchiveService _bntArchiveService = bntArchiveService;
        private readonly IPremiumService? _premiumService = premiumService;
        private readonly object _syncLock = new();
        private readonly object _cacheWriteLock = new();

        private bool IsBattleReplayAllowed => _premiumService?.IsPremiumUnlocked ?? false;

        [Flags]
        internal enum BundlePatchFlags
        {
            None = 0,
            Shaders = 1 << 0,
            SkinAnimations = 1 << 1,
            AnimPaint = 1 << 2,
            GarageStage = 1 << 3,
            ShotLighting = 1 << 5,
            ComboManager = 1 << 6,
            FavoritePaints = 1 << 7,
            BattleListSort = 1 << 8,
            BattleFeatures = 1 << 9,
            BattleReplay = 1 << 10,
            ChatTranslator = 1 << 11,
            OtherPlayerFilters = 1 << 12,
            MouseControlsNoFullscreen = 1 << 13,
            LiveSwap = 1 << 14,
            TabRebind = 1 << 15,
            MapAmbient = 1 << 16,
        }

        internal static BundlePatchFlags DetectAppliedPatches(string jsText)
        {
            BundlePatchFlags flags = BundlePatchFlags.None;
            if (jsText.Contains(ShadersStartMarker, StringComparison.Ordinal))
            {
                flags |= BundlePatchFlags.Shaders;
            }

            if (jsText.Contains(SkinAnimStartMarker, StringComparison.Ordinal))
            {
                flags |= BundlePatchFlags.SkinAnimations;
            }

            if (jsText.Contains("__tsAnimPaint", StringComparison.Ordinal))
            {
                flags |= BundlePatchFlags.AnimPaint;
            }

            if (
                jsText.Contains("__tsGarageStage", StringComparison.Ordinal)
                || jsText.Contains("f0=0x64,b0=0x64", StringComparison.Ordinal)
            )
            {
                flags |= BundlePatchFlags.GarageStage;
            }

            if (
                jsText.Contains(ShotLightCoreMarker, StringComparison.Ordinal)
                || ShotLightBattleMarkerRegex().IsMatch(jsText)
                || jsText.Contains(ShotLightCfgStartMarker, StringComparison.Ordinal)
            )
            {
                flags |= BundlePatchFlags.ShotLighting;
            }

            if (
                jsText.Contains(ComboManagerStartMarker, StringComparison.Ordinal)
                || jsText.Contains(ComboHookNgStart, StringComparison.Ordinal)
                || jsText.Contains(ComboHookTabsStart, StringComparison.Ordinal)
                || jsText.Contains(ComboHookSelStart, StringComparison.Ordinal)
            )
            {
                flags |= BundlePatchFlags.ComboManager;
            }

            if (
                jsText.Contains(FavPaintsStartMarker, StringComparison.Ordinal)
                || jsText.Contains(FavPaintsSortHookStart, StringComparison.Ordinal)
                || jsText.Contains(FavPaintsRenderHookStart, StringComparison.Ordinal)
                || jsText.Contains(FavPaintsGarageHookStart, StringComparison.Ordinal)
            )
            {
                flags |= BundlePatchFlags.FavoritePaints;
            }

            if (ContainsBattleListSortMarkers(jsText))
            {
                flags |= BundlePatchFlags.BattleListSort;
            }

            if (
                jsText.Contains(BfSpawnHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfListHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfTakenHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfRemHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfEndHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfInitHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfFinHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfHistDspHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfHistUidHookStart, StringComparison.Ordinal)
                || jsText.Contains(BfPanelNickHookStart, StringComparison.Ordinal)
                || jsText.Contains(BtlCamHookStart, StringComparison.Ordinal)
                || jsText.Contains(BtlRecHookStart, StringComparison.Ordinal)
                || jsText.Contains(BtlPickHookStart, StringComparison.Ordinal)
                || jsText.Contains(BtlRemHookStart, StringComparison.Ordinal)
            )
            {
                flags |= BundlePatchFlags.BattleFeatures;
            }

            if (HasBattleReplayHooks(jsText))
            {
                flags |= BundlePatchFlags.BattleReplay;
            }

            if (ContainsChatTranslatorMarkers(jsText))
            {
                flags |= BundlePatchFlags.ChatTranslator;
            }

            if (ContainsOtherPlayerFilterMarkers(jsText))
            {
                flags |= BundlePatchFlags.OtherPlayerFilters;
            }

            if (ContainsMouseNoFsMarkers(jsText))
            {
                flags |= BundlePatchFlags.MouseControlsNoFullscreen;
            }

            if (ContainsLiveSwapMarkers(jsText))
            {
                flags |= BundlePatchFlags.LiveSwap;
            }

            if (ContainsTabRebindMarkers(jsText))
            {
                flags |= BundlePatchFlags.TabRebind;
            }

            if (HasMapAmbientHooks(jsText))
            {
                flags |= BundlePatchFlags.MapAmbient;
            }

            return flags;
        }

        internal static bool HasOtherCustomPatches(string jsText, BundlePatchFlags ignoreFlags)
        {
            return (DetectAppliedPatches(jsText) & ~ignoreFlags) != BundlePatchFlags.None;
        }

        private string? _cachedLevelDbDir;
        private string? _cachedLevelDbSnapshot;
        private Dictionary<string, ResourceRecord>? _cachedRecords;
        private ulong _maxSequenceNumber;
        private string? _activeLogFilePath;

        private sealed class BundleIndexEntry
        {
            public long Length { get; set; }
            public long LastWriteTicks { get; set; }
            public bool IsCore { get; set; }
            public bool IsGarage { get; set; }
            public bool IsHud { get; set; }
            public bool IsBattleLighting { get; set; }
            public bool IsBattleCore { get; set; }
            public bool IsBattleRender { get; set; }
            public bool IsBattleChat { get; set; }
            public bool IsLobbyChat { get; set; }
        }

        private string? _cachedCacheDataDir;
        private string? _cachedCacheDataSnapshot;
        private string? _cachedCoreBundlePath;
        private string? _cachedGarageBundlePath;
        private string? _cachedHudBundlePath;
        private bool _persistedBundleIndexLoaded;
        private readonly Dictionary<string, BundleIndexEntry> _bundleIndexCache = new(
            StringComparer.OrdinalIgnoreCase
        );

        private readonly object _payloadCacheLock = new();
        private string? _cachedShaderPayloadKey;
        private string? _cachedShaderPayload;
        private string _cachedShaderHashMarker = string.Empty;

        private const string BundleIndexCacheFileName = "bundle_index_cache.json";
        private const string BackupManifestFileName = "manifest.json";
        private const string LastPatchReportFileName = "last_patch_report.json";
        private static readonly JsonSerializerOptions DiagnosticJsonOptions = new()
        {
            WriteIndented = true,
        };
        private static readonly object ManifestFileSync = new();

        public PatchRunReport? LastPatchReport { get; private set; }

        private sealed class ResourceRecord
        {
            public required string Key { get; init; }
            public required byte[] RawUserKey { get; init; }
            public byte DatabaseId { get; init; } = 1;
            public ulong IdbVersion { get; set; }
            public bool IsExternalBlob { get; set; }
            public ulong BlobNumber { get; set; }
            public byte[] DataValueBytes { get; set; } = [];
            public byte[]? BlobEntryValueBytes { get; set; }
        }

        public void InvalidateCache()
        {
            lock (_syncLock)
            {
                _cachedRecords = null;
                _cachedLevelDbDir = null;
                _cachedLevelDbSnapshot = null;
                _cachedCacheDataDir = null;
                _cachedCacheDataSnapshot = null;
                _cachedCoreBundlePath = null;
                _cachedGarageBundlePath = null;
                _cachedHudBundlePath = null;
                _persistedBundleIndexLoaded = false;
                _bundleIndexCache.Clear();
            }
            lock (_payloadCacheLock)
            {
                _cachedShaderPayloadKey = null;
                _cachedShaderPayload = null;
                _cachedShaderHashMarker = string.Empty;
            }
        }

        public bool TryResolveHtml5Paths(
            string cacheRootPath,
            out string levelDbDir,
            out string blobDir
        )
        {
            levelDbDir = string.Empty;
            blobDir = string.Empty;

            if (string.IsNullOrWhiteSpace(cacheRootPath))
            {
                return false;
            }

            string trimmed = cacheRootPath.Trim();

            string candidateLdb1 = Path.Combine(trimmed, "IndexedDB", LevelDbFolderName);
            string candidateBlob1 = Path.Combine(trimmed, "IndexedDB", BlobFolderName);
            if (Directory.Exists(candidateLdb1))
            {
                levelDbDir = candidateLdb1;
                blobDir = candidateBlob1;
                return true;
            }

            string candidateLdb2 = Path.Combine(trimmed, LevelDbFolderName);
            string candidateBlob2 = Path.Combine(trimmed, BlobFolderName);
            if (Directory.Exists(candidateLdb2))
            {
                levelDbDir = candidateLdb2;
                blobDir = candidateBlob2;
                return true;
            }

            if (
                Directory.Exists(trimmed)
                && Path.GetFileName(trimmed)
                    .Equals(LevelDbFolderName, StringComparison.OrdinalIgnoreCase)
            )
            {
                levelDbDir = trimmed;
                string parent = Path.GetDirectoryName(trimmed) ?? trimmed;
                blobDir = Path.Combine(parent, BlobFolderName);
                return true;
            }

            return false;
        }

        public bool ResourceExists(string cacheRootPath, long resourceId)
        {
            if (!TryResolveHtml5Paths(cacheRootPath, out string levelDbDir, out string blobDir))
            {
                return false;
            }

            lock (_syncLock)
            {
                EnsureIndexLoaded(levelDbDir);
                string key = $"{resourceId}:default";
                if (
                    _cachedRecords == null
                    || !_cachedRecords.TryGetValue(key, out ResourceRecord? rec)
                )
                {
                    return false;
                }

                if (rec.IsExternalBlob)
                {
                    string blobPath = GetBlobFilePath(blobDir, rec.DatabaseId, rec.BlobNumber);
                    return File.Exists(blobPath);
                }

                return rec.DataValueBytes.Length > 0;
            }
        }

        public IReadOnlyList<long> GetCachedResourceIds(string cacheRootPath)
        {
            if (!TryResolveHtml5Paths(cacheRootPath, out string levelDbDir, out string blobDir))
            {
                return [];
            }

            lock (_syncLock)
            {
                EnsureIndexLoaded(levelDbDir);
                if (_cachedRecords == null || _cachedRecords.Count == 0)
                {
                    return [];
                }

                HashSet<long> ids = [];
                foreach (KeyValuePair<string, ResourceRecord> kvp in _cachedRecords)
                {
                    if (!kvp.Key.EndsWith(":default", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    ReadOnlySpan<char> idPart = kvp.Key.AsSpan(
                        0,
                        kvp.Key.Length - ":default".Length
                    );
                    if (
                        !long.TryParse(
                            idPart,
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out long resourceId
                        )
                    )
                    {
                        continue;
                    }

                    ResourceRecord rec = kvp.Value;
                    bool exists = rec.IsExternalBlob
                        ? File.Exists(GetBlobFilePath(blobDir, rec.DatabaseId, rec.BlobNumber))
                        : rec.DataValueBytes.Length > 0;
                    if (exists)
                    {
                        _ = ids.Add(resourceId);
                    }
                }

                List<long> sorted = [.. ids];
                sorted.Sort();
                return sorted;
            }
        }

        public byte[]? ReadRawBntBytes(string cacheRootPath, long resourceId)
        {
            if (!TryResolveHtml5Paths(cacheRootPath, out string levelDbDir, out string blobDir))
            {
                return null;
            }

            lock (_syncLock)
            {
                EnsureIndexLoaded(levelDbDir);
                string key = $"{resourceId}:default";
                if (
                    _cachedRecords == null
                    || !_cachedRecords.TryGetValue(key, out ResourceRecord? rec)
                )
                {
                    return null;
                }

                byte[]? v8Bytes = ReadUncompressedV8Payload(rec, blobDir);
                if (v8Bytes == null)
                {
                    return null;
                }

                int dataTagIdx = IndexOfBytes(v8Bytes, DataFieldTag, 0);
                if (dataTagIdx < 0)
                {
                    return null;
                }

                int pos = dataTagIdx + DataFieldTag.Length;
                if (
                    !TryReadVarint(v8Bytes, ref pos, out ulong bntLen)
                    || bntLen > (ulong)(v8Bytes.Length - pos)
                )
                {
                    return null;
                }

                byte[] bnt = new byte[(int)bntLen];
                Buffer.BlockCopy(v8Bytes, pos, bnt, 0, (int)bntLen);
                return bnt;
            }
        }

        public List<TaraEntry>? ReadResourceEntries(string cacheRootPath, long resourceId)
        {
            byte[]? rawBnt = ReadRawBntBytes(cacheRootPath, resourceId);
            return rawBnt == null ? null : _bntArchiveService.Unpack(rawBnt);
        }

        public bool WriteResourceEntries(
            string cacheRootPath,
            long resourceId,
            IReadOnlyList<TaraEntry> entries
        )
        {
            byte[] bntBytes = _bntArchiveService.Pack(entries);
            return WriteRawBntBytes(cacheRootPath, resourceId, bntBytes);
        }

        public bool WriteRawBntBytes(
            string cacheRootPath,
            long resourceId,
            ReadOnlySpan<byte> bntBytes
        )
        {
            if (!TryResolveHtml5Paths(cacheRootPath, out string levelDbDir, out string blobDir))
            {
                return false;
            }

            lock (_syncLock)
            {
                if (IsLevelDbLocked(levelDbDir))
                {
                    return false;
                }
                EnsureIndexLoaded(levelDbDir);
                string key = $"{resourceId}:default";
                if (
                    _cachedRecords == null
                    || !_cachedRecords.TryGetValue(key, out ResourceRecord? rec)
                )
                {
                    return false;
                }

                byte[]? existingV8 = ReadUncompressedV8Payload(rec, blobDir);
                if (existingV8 == null)
                {
                    return false;
                }

                byte[]? updatedV8 = RebuildV8Payload(existingV8, bntBytes);
                if (updatedV8 == null)
                {
                    return false;
                }

                if (rec.IsExternalBlob)
                {
                    string blobPath = GetBlobFilePath(blobDir, rec.DatabaseId, rec.BlobNumber);
                    string? parentDir = Path.GetDirectoryName(blobPath);
                    if (!string.IsNullOrEmpty(parentDir))
                    {
                        _ = Directory.CreateDirectory(parentDir);
                    }

                    string tempBlobPath = $"{blobPath}.tmp_{Guid.NewGuid():N}";
                    string? backupBlobPath = File.Exists(blobPath)
                        ? $"{blobPath}.bak_{Guid.NewGuid():N}"
                        : null;
                    bool blobReplaced = false;

                    try
                    {
                        using (
                            FileStream bfs = new(
                                tempBlobPath,
                                FileMode.CreateNew,
                                FileAccess.Write,
                                FileShare.None
                            )
                        )
                        {
                            bfs.Write(updatedV8);
                            bfs.Flush(true);
                        }

                        if (backupBlobPath != null)
                        {
                            File.Copy(blobPath, backupBlobPath, overwrite: true);
                        }

                        File.Move(tempBlobPath, blobPath, overwrite: true);
                        blobReplaced = true;

                        using MemoryStream dataValMs = new();
                        WriteVarint(dataValMs, rec.IdbVersion);
                        dataValMs.WriteByte(0xFF);
                        dataValMs.WriteByte(0x11);
                        dataValMs.WriteByte(0x01);
                        WriteVarint(dataValMs, (ulong)updatedV8.Length);
                        dataValMs.WriteByte(0x00);
                        byte[] newDataVal = dataValMs.ToArray();

                        using MemoryStream blobValMs = new();
                        blobValMs.WriteByte(0x00);
                        WriteVarint(blobValMs, rec.BlobNumber);
                        WriteVarint(blobValMs, (ulong)(WrapperMimeUtf16Be.Length / 2));
                        blobValMs.Write(WrapperMimeUtf16Be);
                        WriteVarint(blobValMs, (ulong)updatedV8.Length);
                        byte[] newBlobVal = blobValMs.ToArray();

                        byte[] blobEntryPrefix =
                        [
                            0x00,
                            rec.DatabaseId,
                            rec.RawUserKey.Length > 2 ? rec.RawUserKey[2] : (byte)0x01,
                            BlobEntryType,
                            0x01,
                        ];
                        byte[] blobEntryUserKey = BuildUserKey(blobEntryPrefix, rec.Key);

                        AppendWriteBatchToWal(
                            levelDbDir,
                            [(rec.RawUserKey, newDataVal), (blobEntryUserKey, newBlobVal)]
                        );

                        rec.DataValueBytes = newDataVal;
                        rec.BlobEntryValueBytes = newBlobVal;

                        if (backupBlobPath != null && File.Exists(backupBlobPath))
                        {
                            try
                            {
                                File.Delete(backupBlobPath);
                            }
                            catch { }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error(
                            ex,
                            "Failed to write external blob and WAL metadata for resource {ResourceId}",
                            resourceId
                        );
                        if (blobReplaced)
                        {
                            try
                            {
                                if (backupBlobPath != null && File.Exists(backupBlobPath))
                                {
                                    File.Move(backupBlobPath, blobPath, overwrite: true);
                                }
                                else if (File.Exists(blobPath))
                                {
                                    File.Delete(blobPath);
                                }
                            }
                            catch (Exception rbEx)
                            {
                                Log.Error(
                                    rbEx,
                                    "Failed to restore blob {BlobPath} after WAL failure",
                                    blobPath
                                );
                            }
                        }

                        if (File.Exists(tempBlobPath))
                        {
                            try
                            {
                                File.Delete(tempBlobPath);
                            }
                            catch { }
                        }

                        _cachedRecords = null;
                        _cachedLevelDbSnapshot = null;
                        return false;
                    }
                }
                else
                {
                    try
                    {
                        using MemoryStream inlineValMs = new(updatedV8.Length + 8);
                        WriteVarint(inlineValMs, rec.IdbVersion);
                        inlineValMs.Write(updatedV8);
                        byte[] newInlineVal = inlineValMs.ToArray();

                        AppendWriteBatchToWal(levelDbDir, [(rec.RawUserKey, newInlineVal)]);
                        rec.DataValueBytes = newInlineVal;
                    }
                    catch (Exception ex)
                    {
                        Log.Error(
                            ex,
                            "Failed to write inline WAL metadata for resource {ResourceId}",
                            resourceId
                        );
                        _cachedRecords = null;
                        _cachedLevelDbSnapshot = null;
                        return false;
                    }
                }

                _cachedRecords = null;
                _cachedLevelDbSnapshot = null;
                byte[]? verified = ReadRawBntBytes(cacheRootPath, resourceId);
                return verified != null && verified.AsSpan().SequenceEqual(bntBytes);
            }
        }

        private static string GetBlobFilePath(string blobDir, byte databaseId, ulong blobNumber)
        {
            ulong folderByte = (blobNumber >> 8) & 0xFF;
            return Path.Combine(blobDir, $"{databaseId}", $"{folderByte:x2}", $"{blobNumber:x}");
        }

        private static byte[]? ReadUncompressedV8Payload(ResourceRecord rec, string blobDir)
        {
            byte[] rawV8;
            if (rec.IsExternalBlob)
            {
                string blobPath = GetBlobFilePath(blobDir, rec.DatabaseId, rec.BlobNumber);
                if (!File.Exists(blobPath))
                {
                    return null;
                }

                rawV8 = File.ReadAllBytes(blobPath);
            }
            else
            {
                int pos = 0;
                if (!TryReadVarint(rec.DataValueBytes, ref pos, out _))
                {
                    return null;
                }
                rawV8 = rec.DataValueBytes[pos..];
            }

            return rawV8.Length >= 3 && rawV8[0] == 0xFF && rawV8[1] == 0x11 && rawV8[2] == 0x02
                ? SnappyDecompress(rawV8.AsSpan(3))
                : rawV8;
        }

        private static byte[]? RebuildV8Payload(byte[] existingV8, ReadOnlySpan<byte> newBntBytes)
        {
            int bytesTagIdx = IndexOfBytes(existingV8, BytesFieldTag, 0);
            if (bytesTagIdx < 0)
            {
                return null;
            }

            int updatedAtIdx = IndexOfBytes(
                existingV8,
                UpdatedAtFieldTag,
                bytesTagIdx + BytesFieldTag.Length
            );
            if (updatedAtIdx < 0)
            {
                return null;
            }

            int dataTagIdx = IndexOfBytes(
                existingV8,
                DataFieldTag,
                updatedAtIdx + UpdatedAtFieldTag.Length
            );
            if (dataTagIdx < 0)
            {
                return null;
            }

            using MemoryStream ms = new(existingV8.Length + newBntBytes.Length);

            int prefixLen = bytesTagIdx + BytesFieldTag.Length;
            ms.Write(existingV8, 0, prefixLen);

            ms.WriteByte((byte)'I');
            WriteVarint(ms, (ulong)newBntBytes.Length << 1);

            int middleLen = dataTagIdx + DataFieldTag.Length - updatedAtIdx;
            ms.Write(existingV8, updatedAtIdx, middleLen);

            int origDataPos = dataTagIdx + DataFieldTag.Length;
            int trailerOffset = -1;
            if (
                TryReadVarint(existingV8, ref origDataPos, out ulong origBntLen)
                && origBntLen <= (ulong)(existingV8.Length - origDataPos)
            )
            {
                trailerOffset = origDataPos + (int)origBntLen;
            }

            WriteVarint(ms, (ulong)newBntBytes.Length);
            ms.Write(newBntBytes);
            if (trailerOffset >= 0 && trailerOffset < existingV8.Length)
            {
                WriteUpdatedTrailer(ms, existingV8, trailerOffset, ComputeFnv1a32(newBntBytes));
            }
            else if (trailerOffset < 0)
            {
                ms.Write(ObjectTrailer);
            }

            return ms.ToArray();
        }

        private static uint ComputeFnv1a32(ReadOnlySpan<byte> data)
        {
            uint hash = 2166136261u;
            for (int i = 0; i < data.Length; i++)
            {
                hash ^= data[i];
                hash *= 16777619u;
            }

            return hash;
        }

        private static void WriteUpdatedTrailer(
            MemoryStream ms,
            byte[] existingV8,
            int trailerOffset,
            uint newChecksum
        )
        {
            int checksumTagIdx = IndexOfBytes(existingV8, ChecksumFieldTag, trailerOffset);
            if (checksumTagIdx < 0)
            {
                ms.Write(existingV8, trailerOffset, existingV8.Length - trailerOffset);
                return;
            }

            int valuePos = checksumTagIdx + ChecksumFieldTag.Length;
            ms.Write(existingV8, trailerOffset, valuePos - trailerOffset);

            if (
                valuePos < existingV8.Length
                && existingV8[valuePos] == (byte)'N'
                && valuePos + 9 <= existingV8.Length
            )
            {
                valuePos += 9;
                ms.WriteByte((byte)'N');
                Span<byte> dblBytes = stackalloc byte[8];
                BinaryPrimitives.WriteDoubleLittleEndian(dblBytes, newChecksum);
                ms.Write(dblBytes);
            }
            else if (valuePos < existingV8.Length && existingV8[valuePos] == (byte)'I')
            {
                valuePos++;
                _ = TryReadVarint(existingV8, ref valuePos, out _);
                ms.WriteByte((byte)'N');
                Span<byte> dblBytes = stackalloc byte[8];
                BinaryPrimitives.WriteDoubleLittleEndian(dblBytes, newChecksum);
                ms.Write(dblBytes);
            }

            if (valuePos < existingV8.Length)
            {
                ms.Write(existingV8, valuePos, existingV8.Length - valuePos);
            }
        }

        private void EnsureIndexLoaded(string levelDbDir)
        {
            string snapshotKey = GetDirectorySnapshotKey(levelDbDir);
            if (
                _cachedRecords != null
                && string.Equals(_cachedLevelDbDir, levelDbDir, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_cachedLevelDbSnapshot, snapshotKey, StringComparison.Ordinal)
            )
            {
                return;
            }

            List<(ulong Seq, byte ValueType, byte[] UserKey, byte[] Value)> allEntries = [];
            string? latestLogFile = null;

            foreach (string file in Directory.GetFiles(levelDbDir).OrderBy(f => f))
            {
                string ext = Path.GetExtension(file);
                if (
                    ext.Equals(".ldb", StringComparison.OrdinalIgnoreCase)
                    || ext.Equals(".sst", StringComparison.OrdinalIgnoreCase)
                )
                {
                    try
                    {
                        ParseLdbFile(file, allEntries);
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Failed to parse LevelDB SSTable {File}", file);
                    }
                }
                else if (ext.Equals(".log", StringComparison.OrdinalIgnoreCase))
                {
                    latestLogFile = file;
                    try
                    {
                        ParseLogFile(file, allEntries);
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Failed to parse LevelDB WAL {File}", file);
                    }
                }
            }

            allEntries.Sort((a, b) => a.Seq.CompareTo(b.Seq));

            ulong maxSeq = allEntries.Count > 0 ? allEntries[^1].Seq : 1;
            Dictionary<
                (byte DbId, byte StoreId, string Key),
                (byte[] RawKey, byte[] Val)
            > dataMap = [];
            Dictionary<(byte DbId, byte StoreId, string Key), byte[]> blobMap = [];

            foreach ((_, byte vtype, byte[] ukey, byte[] val) in allEntries)
            {
                if (
                    ukey.Length >= 5
                    && ukey[0] == 0x00
                    && ukey[1] >= 1
                    && ukey[2] >= 1
                    && ukey[4] == 0x01
                )
                {
                    byte dbId = ukey[1];
                    byte storeId = ukey[2];
                    byte entryType = ukey[3];

                    if (entryType == ObjectStoreDataEntryType)
                    {
                        string? keyStr = DecodeIdbStringKey(ukey, 5);
                        if (keyStr != null)
                        {
                            (byte dbId, byte storeId, string keyStr) composite = (
                                dbId,
                                storeId,
                                keyStr
                            );
                            if (vtype == 1)
                            {
                                dataMap[composite] = (ukey, val);
                            }
                            else if (vtype == 0)
                            {
                                _ = dataMap.Remove(composite);
                            }
                        }
                    }
                    else if (entryType == BlobEntryType)
                    {
                        string? keyStr = DecodeIdbStringKey(ukey, 5);
                        if (keyStr != null)
                        {
                            (byte dbId, byte storeId, string keyStr) composite = (
                                dbId,
                                storeId,
                                keyStr
                            );
                            if (vtype == 1)
                            {
                                blobMap[composite] = val;
                            }
                            else if (vtype == 0)
                            {
                                _ = blobMap.Remove(composite);
                            }
                        }
                    }
                }
            }

            Dictionary<string, ResourceRecord> records = new(dataMap.Count, StringComparer.Ordinal);

            foreach (
                ((byte dbId, byte storeId, string keyStr), (byte[] rawKey, byte[] val)) in dataMap
            )
            {
                if (val.Length == 0)
                {
                    continue;
                }

                int pos = 0;
                if (!TryReadVarint(val, ref pos, out ulong idbVer))
                {
                    continue;
                }
                ReadOnlySpan<byte> rem = val.AsSpan(pos);

                bool isBlob = rem.Length >= 3 && rem[0] == 0xFF && rem[1] == 0x11 && rem[2] == 0x01;
                ulong blobNum = 0;
                byte[]? blobEntryVal = null;

                if (isBlob)
                {
                    if (
                        !blobMap.TryGetValue((dbId, storeId, keyStr), out blobEntryVal)
                        || blobEntryVal == null
                        || blobEntryVal.Length <= 1
                        || blobEntryVal[0] != 0x00
                    )
                    {
                        continue;
                    }

                    int bpos = 1;
                    if (!TryReadVarint(blobEntryVal, ref bpos, out blobNum) || blobNum == 0)
                    {
                        continue;
                    }
                }

                records[keyStr] = new ResourceRecord
                {
                    Key = keyStr,
                    RawUserKey = rawKey,
                    DatabaseId = dbId,
                    IdbVersion = idbVer,
                    IsExternalBlob = isBlob,
                    BlobNumber = blobNum,
                    DataValueBytes = val,
                    BlobEntryValueBytes = blobEntryVal,
                };
            }

            _cachedRecords = records;
            _cachedLevelDbDir = levelDbDir;
            _cachedLevelDbSnapshot = snapshotKey;
            _maxSequenceNumber = maxSeq;
            _activeLogFilePath = latestLogFile;
        }

        private void AppendWriteBatchToWal(
            string levelDbDir,
            IReadOnlyList<(byte[] UserKey, byte[] Value)> entries
        )
        {
            if (entries.Count == 0)
            {
                return;
            }

            string logPath = _activeLogFilePath
                ?? Directory.GetFiles(levelDbDir, "*.log").OrderBy(f => f).LastOrDefault()
                ?? Path.Combine(levelDbDir, "000012.log");

            ulong startSeq = _maxSequenceNumber + 1;
            _maxSequenceNumber += (ulong)entries.Count;

            using MemoryStream batchMs = new();
            Span<byte> hdr = stackalloc byte[12];
            BinaryPrimitives.WriteUInt64LittleEndian(hdr[..8], startSeq);
            BinaryPrimitives.WriteUInt32LittleEndian(hdr.Slice(8, 4), (uint)entries.Count);
            batchMs.Write(hdr);

            foreach ((byte[] ukey, byte[] val) in entries)
            {
                batchMs.WriteByte(1);
                WriteVarint(batchMs, (ulong)ukey.Length);
                batchMs.Write(ukey);
                WriteVarint(batchMs, (ulong)val.Length);
                batchMs.Write(val);
            }

            ReadOnlySpan<byte> payload = batchMs.ToArray();

            using FileStream fs = new(
                logPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.Read
            );
            if (fs.Length > 0)
            {
                byte[] existingLog = new byte[fs.Length];
                fs.ReadExactly(existingLog);
                int validLen = FindLastValidLogOffset(existingLog);
                if (validLen < existingLog.Length)
                {
                    Log.Warning(
                        "Truncating incomplete/corrupt LevelDB WAL tail in {LogPath} from {OldLen} to {ValidLen} bytes.",
                        logPath,
                        existingLog.Length,
                        validLen
                    );
                    fs.SetLength(validLen);
                }
                _ = fs.Seek(validLen, SeekOrigin.Begin);
            }
            else
            {
                _ = fs.Seek(0, SeekOrigin.End);
            }

            int offset = 0;
            bool isFirst = true;
            Span<byte> zeroPad = stackalloc byte[7];
            zeroPad.Clear();
            Span<byte> recHeader = stackalloc byte[7];

            while (offset < payload.Length)
            {
                int blockOffset = (int)(fs.Position % LogBlockSize);
                int blockRemaining = LogBlockSize - blockOffset;

                if (blockRemaining < 7)
                {
                    fs.Write(zeroPad[..blockRemaining]);
                    blockRemaining = LogBlockSize;
                }

                int maxChunk = blockRemaining - 7;
                int chunkLen = Math.Min(payload.Length - offset, maxChunk);
                bool isLast = (offset + chunkLen) == payload.Length;

                byte recordType =
                    (isFirst && isLast) ? (byte)1
                    : isFirst ? (byte)2
                    : isLast ? (byte)4
                    : (byte)3;

                ReadOnlySpan<byte> chunk = payload.Slice(offset, chunkLen);
                uint maskedCrc = ComputeMaskedCrc32C(recordType, chunk);

                BinaryPrimitives.WriteUInt32LittleEndian(recHeader[..4], maskedCrc);
                BinaryPrimitives.WriteUInt16LittleEndian(recHeader.Slice(4, 2), (ushort)chunkLen);
                recHeader[6] = recordType;

                fs.Write(recHeader);
                fs.Write(chunk);

                offset += chunkLen;
                isFirst = false;
            }

            fs.Flush(true);
        }

        private static readonly uint[] Crc32cTable = BuildCrc32cTable();

        private static uint[] BuildCrc32cTable()
        {
            uint[] table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint crc = i;
                for (int j = 0; j < 8; j++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0x82F63B78u : crc >> 1;
                }
                table[i] = crc;
            }
            return table;
        }

        private static uint ComputeMaskedCrc32C(byte recordType, ReadOnlySpan<byte> data)
        {
            uint crc = 0xFFFFFFFFu;
            crc = Crc32cTable[(crc ^ recordType) & 0xFF] ^ (crc >> 8);
            for (int i = 0; i < data.Length; i++)
            {
                crc = Crc32cTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            }
            crc ^= 0xFFFFFFFFu;
            return ((crc >> 15) | (crc << 17)) + 0xA282EAD8u;
        }

        private static void ParseLdbFile(
            string filePath,
            List<(ulong Seq, byte ValueType, byte[] UserKey, byte[] Value)> output
        )
        {
            byte[] data = File.ReadAllBytes(filePath);
            if (data.Length < 48)
            {
                return;
            }

            int footerStart = data.Length - 48;
            ulong magic = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(footerStart + 40, 8));
            if (magic != 0xDB4775248B80FB57UL)
            {
                return;
            }

            int pos = footerStart;
            if (
                !TryReadVarint(data, ref pos, out _)
                || !TryReadVarint(data, ref pos, out _)
                || !TryReadVarint(data, ref pos, out ulong indexOffset)
                || !TryReadVarint(data, ref pos, out ulong indexSize)
            )
            {
                return;
            }
            if (indexOffset > (ulong)footerStart || indexSize > (ulong)footerStart - indexOffset)
            {
                return;
            }

            byte[] indexBlock = ReadSstBlock(data, (int)indexOffset, (int)indexSize);
            foreach ((_, byte[] indexVal) in EnumerateSstBlockEntries(indexBlock))
            {
                int ipos = 0;
                if (
                    !TryReadVarint(indexVal, ref ipos, out ulong blockOffset)
                    || !TryReadVarint(indexVal, ref ipos, out ulong blockSize)
                )
                {
                    continue;
                }
                if (
                    blockOffset > (ulong)footerStart
                    || blockSize > (ulong)footerStart - blockOffset
                )
                {
                    continue;
                }

                byte[] dataBlock = ReadSstBlock(data, (int)blockOffset, (int)blockSize);
                foreach ((byte[] internalKey, byte[] val) in EnumerateSstBlockEntries(dataBlock))
                {
                    if (internalKey.Length < 8)
                    {
                        continue;
                    }

                    byte[] userKey = internalKey[..^8];
                    ulong seqAndType = BinaryPrimitives.ReadUInt64LittleEndian(
                        internalKey.AsSpan(internalKey.Length - 8, 8)
                    );
                    byte vtype = (byte)(seqAndType & 0xFF);
                    ulong seq = seqAndType >> 8;
                    output.Add((seq, vtype, userKey, val));
                }
            }
        }

        private static byte[] ReadSstBlock(byte[] fileData, int offset, int size)
        {
            if (offset < 0 || size < 0 || offset + size >= fileData.Length)
            {
                throw new InvalidDataException("SST block offset/size out of bounds.");
            }

            byte compressionType = fileData[offset + size];
            ReadOnlySpan<byte> raw = fileData.AsSpan(offset, size);
            return compressionType switch
            {
                0 => raw.ToArray(),
                1 => SnappyDecompress(raw),
                _ => throw new InvalidDataException(
                    $"Unsupported SST block compression type: {compressionType}"
                ),
            };
        }

        private static List<(byte[] Key, byte[] Value)> EnumerateSstBlockEntries(byte[] block)
        {
            List<(byte[] Key, byte[] Value)> result = [];
            if (block.Length < 4)
            {
                return result;
            }

            uint numRestarts = BinaryPrimitives.ReadUInt32LittleEndian(
                block.AsSpan(block.Length - 4, 4)
            );
            int limit = block.Length - (int)(4 * (numRestarts + 1));
            int pos = 0;
            byte[] prevKey = [];

            while (pos < limit)
            {
                if (
                    !TryReadVarint(block, ref pos, out ulong sharedRaw)
                    || !TryReadVarint(block, ref pos, out ulong nonSharedRaw)
                    || !TryReadVarint(block, ref pos, out ulong valLenRaw)
                )
                {
                    break;
                }

                if (
                    sharedRaw > (ulong)prevKey.Length
                    || nonSharedRaw > (ulong)(limit - pos)
                    || valLenRaw > (ulong)(limit - pos) - nonSharedRaw
                )
                {
                    break;
                }

                int shared = (int)sharedRaw;
                int nonShared = (int)nonSharedRaw;
                int valLen = (int)valLenRaw;

                byte[] key = new byte[shared + nonShared];
                if (shared > 0)
                {
                    Buffer.BlockCopy(prevKey, 0, key, 0, shared);
                }
                Buffer.BlockCopy(block, pos, key, shared, nonShared);
                pos += nonShared;

                byte[] val = new byte[valLen];
                Buffer.BlockCopy(block, pos, val, 0, valLen);
                pos += valLen;

                prevKey = key;
                result.Add((key, val));
            }

            return result;
        }

        private static int FindLastValidLogOffset(ReadOnlySpan<byte> data)
        {
            int pos = 0;
            int n = data.Length;
            int lastValidOffset = 0;
            bool inFragment = false;

            while (pos < n)
            {
                int blockRem = LogBlockSize - (pos % LogBlockSize);
                if (blockRem < 7)
                {
                    if (pos + blockRem > n)
                    {
                        break;
                    }
                    pos += blockRem;
                    if (!inFragment)
                    {
                        lastValidOffset = pos;
                    }
                    continue;
                }

                if (pos + 7 > n)
                {
                    break;
                }

                uint crc = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos, 4));
                ushort length = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos + 4, 2));
                byte rtype = data[pos + 6];

                if (crc == 0 && length == 0 && rtype == 0)
                {
                    int skip = Math.Min(blockRem, n - pos);
                    pos += skip;
                    if (!inFragment)
                    {
                        lastValidOffset = pos;
                    }
                    continue;
                }

                if (pos + 7 + length > n)
                {
                    break;
                }

                ReadOnlySpan<byte> chunk = data.Slice(pos + 7, length);
                uint expectedCrc = ComputeMaskedCrc32C(rtype, chunk);
                if (crc != expectedCrc)
                {
                    break;
                }

                pos += 7 + length;

                if (rtype == 1)
                {
                    if (inFragment)
                    {
                        break;
                    }
                    lastValidOffset = pos;
                }
                else if (rtype == 2)
                {
                    if (inFragment)
                    {
                        break;
                    }
                    inFragment = true;
                }
                else if (rtype == 3)
                {
                    if (!inFragment)
                    {
                        break;
                    }
                }
                else if (rtype == 4)
                {
                    if (!inFragment)
                    {
                        break;
                    }
                    inFragment = false;
                    lastValidOffset = pos;
                }
                else
                {
                    break;
                }
            }

            return lastValidOffset;
        }

        private static void ParseLogFile(
            string filePath,
            List<(ulong Seq, byte ValueType, byte[] UserKey, byte[] Value)> output
        )
        {
            byte[] data = File.ReadAllBytes(filePath);
            int pos = 0;
            int n = data.Length;
            using MemoryStream frag = new();
            bool inFragment = false;

            while (pos < n)
            {
                int blockRem = LogBlockSize - (pos % LogBlockSize);
                if (blockRem < 7)
                {
                    if (pos + blockRem > n)
                    {
                        break;
                    }
                    pos += blockRem;
                    continue;
                }

                if (pos + 7 > n)
                {
                    break;
                }

                uint crc = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos, 4));
                ushort length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 4, 2));
                byte rtype = data[pos + 6];

                if (crc == 0 && length == 0 && rtype == 0)
                {
                    pos += Math.Min(blockRem, n - pos);
                    continue;
                }

                pos += 7;
                if (pos + length > n)
                {
                    Log.Warning(
                        "Truncated LevelDB WAL record in {File} at offset {Offset}. Stopping WAL parse.",
                        filePath,
                        pos - 7
                    );
                    break;
                }

                ReadOnlySpan<byte> chunk = data.AsSpan(pos, length);
                pos += length;

                uint expectedCrc = ComputeMaskedCrc32C(rtype, chunk);
                if (crc != expectedCrc)
                {
                    Log.Warning(
                        "LevelDB WAL CRC32C mismatch in {File} at offset {Offset} (expected 0x{Expected:X8}, got 0x{Actual:X8}). Stopping WAL parse.",
                        filePath,
                        pos - length - 7,
                        expectedCrc,
                        crc
                    );
                    break;
                }

                if (rtype == 1)
                {
                    frag.SetLength(0);
                    frag.Write(chunk);
                    inFragment = false;
                }
                else if (rtype == 2)
                {
                    frag.SetLength(0);
                    frag.Write(chunk);
                    inFragment = true;
                    continue;
                }
                else if (rtype == 3)
                {
                    if (!inFragment)
                    {
                        Log.Warning(
                            "Orphaned LevelDB WAL middle fragment in {File}. Stopping WAL parse.",
                            filePath
                        );
                        break;
                    }
                    frag.Write(chunk);
                    continue;
                }
                else if (rtype == 4)
                {
                    if (!inFragment)
                    {
                        Log.Warning(
                            "Orphaned LevelDB WAL last fragment in {File}. Stopping WAL parse.",
                            filePath
                        );
                        break;
                    }
                    frag.Write(chunk);
                    inFragment = false;
                }
                else
                {
                    Log.Warning(
                        "Unknown LevelDB WAL record type {Type} in {File}. Stopping WAL parse.",
                        rtype,
                        filePath
                    );
                    break;
                }

                byte[] batch = frag.ToArray();
                if (batch.Length < 12)
                {
                    continue;
                }

                ulong baseSeq = BinaryPrimitives.ReadUInt64LittleEndian(batch.AsSpan(0, 8));
                uint count = BinaryPrimitives.ReadUInt32LittleEndian(batch.AsSpan(8, 4));
                int bpos = 12;

                for (uint i = 0; i < count && bpos < batch.Length; i++)
                {
                    byte vtype = batch[bpos++];
                    if (
                        !TryReadVarint(batch, ref bpos, out ulong klenRaw)
                        || klenRaw > (ulong)(batch.Length - bpos)
                    )
                    {
                        break;
                    }

                    int klen = (int)klenRaw;
                    byte[] ukey = batch.AsSpan(bpos, klen).ToArray();
                    bpos += klen;

                    byte[] val = [];
                    if (vtype == 1)
                    {
                        if (
                            !TryReadVarint(batch, ref bpos, out ulong vlenRaw)
                            || vlenRaw > (ulong)(batch.Length - bpos)
                        )
                        {
                            break;
                        }
                        int vlen = (int)vlenRaw;
                        val = batch.AsSpan(bpos, vlen).ToArray();
                        bpos += vlen;
                    }

                    output.Add((baseSeq + i, vtype, ukey, val));
                }
            }
        }

        private static byte[] SnappyDecompress(ReadOnlySpan<byte> compressed)
        {
            int pos = 0;
            if (!TryReadVarint(compressed, ref pos, out ulong rawLen))
            {
                throw new InvalidDataException("Invalid Snappy uncompressed length varint.");
            }
            if (rawLen > 64UL * 1024 * 1024)
            {
                throw new InvalidDataException($"Snappy uncompressed length too large: {rawLen}");
            }

            int uncompressedLen = (int)rawLen;
            byte[] output = new byte[uncompressedLen];
            int outPos = 0;

            while (pos < compressed.Length)
            {
                byte tag = compressed[pos++];
                int tagType = tag & 0x03;

                if (tagType == 0)
                {
                    int len = (tag >> 2) + 1;
                    if (len > 60)
                    {
                        int extraBytes = len - 60;
                        if (pos + extraBytes > compressed.Length)
                        {
                            throw new InvalidDataException("Truncated Snappy literal length.");
                        }

                        len = 0;
                        for (int i = 0; i < extraBytes; i++)
                        {
                            len |= compressed[pos++] << (8 * i);
                        }
                        len += 1;
                    }

                    if (len < 0 || pos + len > compressed.Length || outPos + len > output.Length)
                    {
                        throw new InvalidDataException("Snappy literal out of bounds.");
                    }

                    compressed.Slice(pos, len).CopyTo(output.AsSpan(outPos, len));
                    pos += len;
                    outPos += len;
                }
                else
                {
                    int len;
                    int offset;
                    if (tagType == 1)
                    {
                        if (pos >= compressed.Length)
                        {
                            throw new InvalidDataException("Truncated Snappy copy-1.");
                        }
                        len = ((tag >> 2) & 0x07) + 4;
                        offset = ((tag & 0xE0) << 3) | compressed[pos++];
                    }
                    else if (tagType == 2)
                    {
                        if (pos + 2 > compressed.Length)
                        {
                            throw new InvalidDataException("Truncated Snappy copy-2.");
                        }
                        len = (tag >> 2) + 1;
                        offset = compressed[pos] | (compressed[pos + 1] << 8);
                        pos += 2;
                    }
                    else
                    {
                        if (pos + 4 > compressed.Length)
                        {
                            throw new InvalidDataException("Truncated Snappy copy-4.");
                        }
                        len = (tag >> 2) + 1;
                        offset =
                            compressed[pos]
                            | (compressed[pos + 1] << 8)
                            | (compressed[pos + 2] << 16)
                            | (compressed[pos + 3] << 24);
                        pos += 4;
                    }

                    int copySrc = outPos - offset;
                    if (offset <= 0 || copySrc < 0 || outPos + len > output.Length)
                    {
                        throw new InvalidDataException("Snappy copy offset/length out of bounds.");
                    }

                    for (int i = 0; i < len; i++)
                    {
                        output[outPos++] = output[copySrc + i];
                    }
                }
            }

            return outPos != uncompressedLen
                ? throw new InvalidDataException(
                    $"Truncated Snappy stream: expected {uncompressedLen} bytes, decoded {outPos} bytes."
                )
                : output;
        }

        private static bool TryReadVarint(ReadOnlySpan<byte> buffer, ref int pos, out ulong result)
        {
            result = 0;
            int shift = 0;
            for (int i = 0; i < 10; i++)
            {
                if (pos >= buffer.Length)
                {
                    return false;
                }

                byte b = buffer[pos++];
                if (i == 9 && (b > 1))
                {
                    return false;
                }

                result |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    return true;
                }
                shift += 7;
            }

            return false;
        }

        private static void WriteVarint(Stream stream, ulong value)
        {
            while (true)
            {
                byte b = (byte)(value & 0x7F);
                value >>= 7;
                if (value != 0)
                {
                    stream.WriteByte((byte)(b | 0x80));
                }
                else
                {
                    stream.WriteByte(b);
                    break;
                }
            }
        }

        private static bool StartsWith(byte[] data, byte[] prefix)
        {
            if (data.Length < prefix.Length)
            {
                return false;
            }
            for (int i = 0; i < prefix.Length; i++)
            {
                if (data[i] != prefix[i])
                {
                    return false;
                }
            }
            return true;
        }

        private static string? DecodeIdbStringKey(byte[] ukey, int offset)
        {
            int pos = offset;
            if (!TryReadVarint(ukey, ref pos, out ulong charCountRaw) || charCountRaw == 0)
            {
                return null;
            }

            if (charCountRaw > int.MaxValue / 2)
            {
                return null;
            }

            int charCount = (int)charCountRaw;
            int byteLen = charCount * 2;
            return pos + byteLen > ukey.Length
                ? null
                : Encoding.BigEndianUnicode.GetString(ukey, pos, byteLen);
        }

        private static byte[] BuildUserKey(byte[] prefix, string key)
        {
            byte[] utf16Be = Encoding.BigEndianUnicode.GetBytes(key);
            using MemoryStream ms = new(prefix.Length + 4 + utf16Be.Length);
            ms.Write(prefix);
            WriteVarint(ms, (ulong)(utf16Be.Length / 2));
            ms.Write(utf16Be);
            return ms.ToArray();
        }

        private static int IndexOfBytes(byte[] haystack, byte[] needle, int startIndex)
        {
            int limit = haystack.Length - needle.Length;
            for (int i = startIndex; i <= limit; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool IsLevelDbLocked(string levelDbDir)
        {
            string lockPath = Path.Combine(levelDbDir, "LOCK");
            if (!File.Exists(lockPath))
            {
                return false;
            }

            try
            {
                using FileStream fs = new(
                    lockPath,
                    FileMode.Open,
                    FileAccess.ReadWrite,
                    FileShare.None
                );
                return false;
            }
            catch (IOException)
            {
                return true;
            }
            catch
            {
                return true;
            }
        }

        private static string GetDirectorySnapshotKey(string dirPath, string searchPattern = "*")
        {
            try
            {
                StringBuilder sb = new();
                foreach (
                    string file in Directory
                        .GetFiles(dirPath, searchPattern)
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                )
                {
                    FileInfo fi = new(file);
                    _ = sb.Append(fi.Name)
                        .Append('|')
                        .Append(fi.Length)
                        .Append('|')
                        .Append(fi.LastWriteTimeUtc.Ticks)
                        .Append(';');
                }
                return sb.ToString();
            }
            catch
            {
                return string.Empty;
            }
        }

        private void TryLoadPersistedBundleIndex(string cacheDataDir)
        {
            if (_persistedBundleIndexLoaded)
            {
                return;
            }
            _persistedBundleIndexLoaded = true;
            try
            {
                string indexPath = Path.Combine(
                    GetOriginalsCacheDataDir(),
                    BundleIndexCacheFileName
                );
                if (!File.Exists(indexPath))
                {
                    return;
                }
                string json = File.ReadAllText(indexPath, Encoding.UTF8);
                Dictionary<string, BundleIndexEntry>? map = JsonSerializer.Deserialize<
                    Dictionary<string, BundleIndexEntry>
                >(json);
                if (map == null || map.Count == 0)
                {
                    return;
                }
                foreach (KeyValuePair<string, BundleIndexEntry> kv in map)
                {
                    string fullPath = Path.Combine(cacheDataDir, kv.Key);
                    _bundleIndexCache[fullPath] = kv.Value;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to load persisted bundle index.");
            }
        }

        private void SavePersistedBundleIndex()
        {
            try
            {
                string dir = GetOriginalsCacheDataDir();
                _ = Directory.CreateDirectory(dir);
                Dictionary<string, BundleIndexEntry> byFileName = new(
                    StringComparer.OrdinalIgnoreCase
                );
                foreach (KeyValuePair<string, BundleIndexEntry> kv in _bundleIndexCache)
                {
                    string fileName = Path.GetFileName(kv.Key);
                    if (!string.IsNullOrEmpty(fileName))
                    {
                        byFileName[fileName] = kv.Value;
                    }
                }
                string json = JsonSerializer.Serialize(byFileName);
                WriteAllBytesAtomic(
                    Path.Combine(dir, BundleIndexCacheFileName),
                    Encoding.UTF8.GetBytes(json)
                );
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to save persisted bundle index.");
            }
        }

        private List<string> GetIndexedBundlePaths(
            string cacheDataDir,
            Func<BundleIndexEntry, bool> predicate
        )
        {
            lock (_syncLock)
            {
                _ = EnsureCacheDataBundlesIndexed(cacheDataDir);
                List<string> results = [];
                foreach (KeyValuePair<string, BundleIndexEntry> kv in _bundleIndexCache)
                {
                    if (predicate(kv.Value) && File.Exists(kv.Key))
                    {
                        results.Add(kv.Key);
                    }
                }
                return results;
            }
        }

        private (
            string? CorePath,
            string? GaragePath,
            string? HudPath
        ) EnsureCacheDataBundlesIndexed(string cacheDataDir)
        {
            lock (_syncLock)
            {
                string snapshotKey = GetDirectorySnapshotKey(cacheDataDir, "f_*");
                if (
                    string.Equals(
                        _cachedCacheDataDir,
                        cacheDataDir,
                        StringComparison.OrdinalIgnoreCase
                    )
                    && string.Equals(
                        _cachedCacheDataSnapshot,
                        snapshotKey,
                        StringComparison.Ordinal
                    )
                )
                {
                    return (_cachedCoreBundlePath, _cachedGarageBundlePath, _cachedHudBundlePath);
                }

                if (
                    !string.Equals(
                        _cachedCacheDataDir,
                        cacheDataDir,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    _bundleIndexCache.Clear();
                    _persistedBundleIndexLoaded = false;
                }

                TryLoadPersistedBundleIndex(cacheDataDir);

                HashSet<string> seenFiles = new(StringComparer.OrdinalIgnoreCase);
                List<(string Path, long Length, long Ticks)> uncachedFiles = [];

                foreach (string filePath in Directory.EnumerateFiles(cacheDataDir, "f_*"))
                {
                    string fileName = Path.GetFileName(filePath);
                    if (fileName.Contains('.'))
                    {
                        continue;
                    }
                    _ = seenFiles.Add(filePath);
                    FileInfo fi = new(filePath);
                    long len = fi.Length;
                    long ticks = fi.LastWriteTimeUtc.Ticks;

                    if (
                        !_bundleIndexCache.TryGetValue(filePath, out BundleIndexEntry? cached)
                        || cached.Length != len
                        || cached.LastWriteTicks != ticks
                    )
                    {
                        uncachedFiles.Add((filePath, len, ticks));
                    }
                }

                bool indexDirty = false;
                if (uncachedFiles.Count > 0)
                {
                    ConcurrentDictionary<string, BundleIndexEntry> scanned = new(
                        StringComparer.OrdinalIgnoreCase
                    );
                    _ = Parallel.ForEach(
                        uncachedFiles,
                        new ParallelOptions
                        {
                            MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount),
                        },
                        item =>
                        {
                            if (!TryReadZstdBundle(item.Path, out _, out string jsText))
                            {
                                return;
                            }

                            bool isCore = jsText.Contains(
                                "TankPaintMaterial",
                                StringComparison.Ordinal
                            );
                            bool isGarage = jsText.Contains(
                                "app-garage-tank-preview",
                                StringComparison.Ordinal
                            );
                            bool isHud =
                                !isCore
                                && jsText.Contains("app-inventory-panel", StringComparison.Ordinal)
                                && jsText.Contains("cooldownStartTime", StringComparison.Ordinal);
                            bool isBattleLighting =
                                jsText.Contains("flashDynamicLight", StringComparison.Ordinal)
                                && jsText.Contains("lightSources", StringComparison.Ordinal);
                            bool isBattleCore = jsText.Contains(
                                "[battlefield]\\x20Battle\\x20finished.",
                                StringComparison.Ordinal
                            );
                            bool isBattleRender =
                                jsText.Contains("pickupSoundResource", StringComparison.Ordinal)
                                && jsText.Contains("multiplyMatrices", StringComparison.Ordinal);
                            bool isBattleChat = jsText.Contains(
                                "app-battle-chat",
                                StringComparison.Ordinal
                            );
                            bool isLobbyChat =
                                jsText.Contains("app-chat-output", StringComparison.Ordinal)
                                && jsText.Contains("app-chat-view", StringComparison.Ordinal);

                            scanned[item.Path] = new BundleIndexEntry
                            {
                                Length = item.Length,
                                LastWriteTicks = item.Ticks,
                                IsCore = isCore,
                                IsGarage = isGarage,
                                IsHud = isHud,
                                IsBattleLighting = isBattleLighting,
                                IsBattleCore = isBattleCore,
                                IsBattleRender = isBattleRender,
                                IsBattleChat = isBattleChat,
                                IsLobbyChat = isLobbyChat,
                            };
                        }
                    );

                    foreach (KeyValuePair<string, BundleIndexEntry> kv in scanned)
                    {
                        _bundleIndexCache[kv.Key] = kv.Value;
                    }
                    indexDirty = true;

                    if (uncachedFiles.Count >= 8)
                    {
                        System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                            System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                        GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: true);
                    }
                }

                foreach (
                    string stale in _bundleIndexCache
                        .Keys.Where(k => !seenFiles.Contains(k))
                        .ToList()
                )
                {
                    _ = _bundleIndexCache.Remove(stale);
                    indexDirty = true;
                }

                string? corePath = null;
                string? garagePath = null;
                string? hudPath = null;
                foreach (KeyValuePair<string, BundleIndexEntry> kv in _bundleIndexCache)
                {
                    if (corePath == null && kv.Value.IsCore)
                    {
                        corePath = kv.Key;
                    }
                    if (garagePath == null && kv.Value.IsGarage)
                    {
                        garagePath = kv.Key;
                    }
                    if (hudPath == null && kv.Value.IsHud)
                    {
                        hudPath = kv.Key;
                    }
                }

                if (indexDirty)
                {
                    SavePersistedBundleIndex();
                }

                _cachedCacheDataDir = cacheDataDir;
                _cachedCacheDataSnapshot = snapshotKey;
                _cachedCoreBundlePath = corePath;
                _cachedGarageBundlePath = garagePath;
                _cachedHudBundlePath = hudPath;
                return (corePath, garagePath, hudPath);
            }
        }

        public (bool ShadersEnabled, bool SkinAnimationsEnabled) GetAppliedScriptStatus(
            string cacheRootPath
        )
        {
            if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
            {
                return (false, false);
            }

            string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
            if (!Directory.Exists(cacheDataDir))
            {
                return (false, false);
            }

            List<string> corePaths = GetIndexedBundlePaths(cacheDataDir, e => e.IsCore);
            bool shadersEnabled = false;
            bool skinAnimationsEnabled = false;
            foreach (string corePath in corePaths)
            {
                if (!TryReadZstdBundle(corePath, out _, out string coreJs))
                {
                    continue;
                }

                if (!coreJs.Contains("TankPaintMaterial", StringComparison.Ordinal))
                {
                    continue;
                }

                if (coreJs.Contains(ShadersStartMarker, StringComparison.Ordinal))
                {
                    shadersEnabled = true;
                }

                if (coreJs.Contains(SkinAnimStartMarker, StringComparison.Ordinal))
                {
                    skinAnimationsEnabled = true;
                }
            }
            return (shadersEnabled, skinAnimationsEnabled);
        }

        private const string AnimPaintMarker = "__tsAnimPaintV2";
        private static readonly byte[] ZstdMagic = [0x28, 0xB5, 0x2F, 0xFD];

        [GeneratedRegex(
            @"function\s+[A-Za-z0-9_$]+\((?<arg>[A-Za-z0-9_$]+)\)\{let\s+[A-Za-z0-9_$]+=\k<arg>\['image'\];return\{'width':"
        )]
        private static partial Regex YDollarRegex();

        private const string AnimPaintHelperJs =
            ";window.__tsAnimPaintV2=window.__tsAnimPaintV2||function(tex){try{if(!tex||tex.__tsChecked)return;var img=tex.image;if(!img)return;var w=img.width||0,h=img.height||0;if(w<3||h<2)return;tex.__tsChecked=1;var p=document.createElement('canvas');p.width=3;p.height=1;var px=p.getContext('2d');if(!px)return;px.drawImage(img,0,0,3,1,0,0,3,1);var d=px.getImageData(0,0,3,1).data;if(d[0]!==84||d[1]!==79||d[2]!==83)return;var cols=d[4]||1,rows=d[5]||1,fps=d[6]||24,nf=((d[8]<<8)|d[9])||(cols*rows);var fw=Math.floor(w/cols),fh=Math.floor(h/rows);if(fw<1||fh<1)return;var c=document.createElement('canvas');c.width=fw;c.height=fh;var ctx=c.getContext('2d');if(!ctx)return;function drawFrame(f){var col=f%cols,row=Math.floor(f/cols);ctx.clearRect(0,0,fw,fh);ctx.drawImage(img,col*fw,row*fh,fw,fh,0,0,fw,fh);if(f===0&&fh>1&&fw>=3){ctx.drawImage(img,0,1,3,1,0,0,3,1);}tex.needsUpdate=true;if(tex.source)tex.source.needsUpdate=true;}tex.image=c;if(tex.source)tex.source.data=c;drawFrame(0);tex.__tsCanvas=c;tex.__tsLast=0;var list=window.__tsAnimList||(window.__tsAnimList=[]);list.push({tex:tex,fps:fps,nf:nf,draw:drawFrame,canvas:c});if(!window.__tsAnimLoop){window.__tsAnimLoop=1;var tick=function(){var now=performance.now()*0.001,upd=0;for(var i=list.length-1;i>=0;i--){var it=list[i];if(!it.tex||it.tex.image!==it.canvas){list.splice(i,1);continue;}var f=Math.floor(now*it.fps)%it.nf;if(f!==it.tex.__tsLast){it.tex.__tsLast=f;it.draw(f);upd=1;}}if(upd&&window.__tsGarageStage){try{var gs=window.__tsGarageStage;if(gs.renderer&&gs.renderer.domElement&&gs.renderer.domElement.isConnected&&gs.scene&&gs.camera)gs.renderer.render(gs.scene,gs.camera);}catch(e){}}requestAnimationFrame(tick);};requestAnimationFrame(tick);}}catch(e){}};";

        public bool EnsureAnimatedPaintEnginePatched(string cacheRootPath)
        {
            lock (_cacheWriteLock)
            {
                if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
                {
                    return false;
                }

                string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
                if (!Directory.Exists(cacheDataDir))
                {
                    Log.Warning("HTML5 Cache_Data directory not found at {Dir}", cacheDataDir);
                    return false;
                }

                string originalsCacheDataDir = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Backups",
                    "Html5",
                    "Originals",
                    "Cache_Data"
                );

                bool anyCorePatchedOrReady = false;
                bool anyModified = false;

                foreach (string filePath in Directory.EnumerateFiles(cacheDataDir, "f_*"))
                {
                    string fileName = Path.GetFileName(filePath);
                    if (fileName.Contains('.'))
                    {
                        continue;
                    }

                    byte[] rawBytes;
                    try
                    {
                        using FileStream fs = new(
                            filePath,
                            FileMode.Open,
                            FileAccess.Read,
                            FileShare.ReadWrite
                        );
                        if (fs.Length < 4)
                        {
                            continue;
                        }

                        byte[] magic = new byte[4];
                        if (fs.Read(magic, 0, 4) != 4 || !magic.AsSpan().SequenceEqual(ZstdMagic))
                        {
                            continue;
                        }

                        fs.Position = 0;
                        rawBytes = new byte[fs.Length];
                        fs.ReadExactly(rawBytes);
                    }
                    catch
                    {
                        continue;
                    }

                    byte[] decompressed;
                    try
                    {
                        decompressed = DecompressZstdStream(rawBytes);
                    }
                    catch
                    {
                        continue;
                    }

                    string jsText = Encoding.UTF8.GetString(decompressed);
                    bool isCore = jsText.Contains("TankPaintMaterial", StringComparison.Ordinal);
                    bool isGarage = jsText.Contains(
                        "app-garage-tank-preview",
                        StringComparison.Ordinal
                    );

                    if (!isCore && !isGarage)
                    {
                        continue;
                    }

                    if (isCore)
                    {
                        if (jsText.Contains(AnimPaintMarker, StringComparison.Ordinal))
                        {
                            anyCorePatchedOrReady = true;
                        }
                    }

                    string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                    bool hadShaders = jsText.Contains(ShadersStartMarker, StringComparison.Ordinal);
                    string? existingShaderBlock = null;
                    if (hadShaders)
                    {
                        jsText = StripShadersBlock(jsText, out existingShaderBlock);
                    }

                    bool hasOldOrCurrentPatch =
                        jsText.Contains("__tsAnimPaint", StringComparison.Ordinal)
                        || jsText.Contains("f0=0x64,b0=0x64", StringComparison.Ordinal)
                        || jsText.Contains("__tsGarageStage", StringComparison.Ordinal);

                    if (hasOldOrCurrentPatch && File.Exists(backupFile))
                    {
                        bool coreUpToDate =
                            !isCore || jsText.Contains(AnimPaintMarker, StringComparison.Ordinal);
                        bool garageUpToDate =
                            !isGarage
                            || (
                                !jsText.Contains("f0=0x2710,b0=0x64", StringComparison.Ordinal)
                                && jsText.Contains("__tsGarageStage", StringComparison.Ordinal)
                            );
                        if (coreUpToDate && garageUpToDate)
                        {
                            continue;
                        }

                        try
                        {
                            byte[] origBytes = File.ReadAllBytes(backupFile);
                            if (
                                TryVerifyBackupManifest(
                                    originalsCacheDataDir,
                                    cacheDataDir,
                                    fileName,
                                    origBytes,
                                    out _
                                )
                            )
                            {
                                byte[] origDecompressed = DecompressZstdStream(origBytes);
                                string origJs = Encoding.UTF8.GetString(origDecompressed);
                                if (
                                    (
                                        isCore
                                        && origJs.Contains(
                                            "TankPaintMaterial",
                                            StringComparison.Ordinal
                                        )
                                    )
                                    || (
                                        isGarage
                                        && origJs.Contains(
                                            "app-garage-tank-preview",
                                            StringComparison.Ordinal
                                        )
                                    )
                                )
                                {
                                    jsText = origJs;
                                }
                            }
                        }
                        catch { }
                    }

                    string patchedJs = jsText;
                    bool fileNeedsWrite = false;

                    if (isCore && !patchedJs.Contains(AnimPaintMarker, StringComparison.Ordinal))
                    {
                        Match m = YDollarRegex().Match(patchedJs);
                        if (m.Success)
                        {
                            string argName = m.Groups["arg"].Value;
                            string hookCall =
                                $"{argName}&&window.{AnimPaintMarker}&&window.{AnimPaintMarker}({argName});";
                            int bracePos = m.Value.IndexOf('{');
                            string replacement =
                                AnimPaintHelperJs
                                + m.Value[..(bracePos + 1)]
                                + hookCall
                                + m.Value[(bracePos + 1)..];

                            patchedJs = string.Concat(
                                patchedJs.AsSpan(0, m.Index),
                                replacement,
                                patchedJs.AsSpan(m.Index + m.Length)
                            );
                            fileNeedsWrite = true;
                        }
                        else
                        {
                            Log.Warning(
                                "Could not locate Y$ material helper in HTML5 core bundle {File}",
                                fileName
                            );
                        }
                    }

                    if (isGarage)
                    {
                        if (patchedJs.Contains("f0=0x2710,b0=0x64", StringComparison.Ordinal))
                        {
                            patchedJs = patchedJs.Replace("f0=0x2710,b0=0x64", "f0=0x64,b0=0x64");
                            fileNeedsWrite = true;
                        }

                        if (!patchedJs.Contains("__tsGarageStage", StringComparison.Ordinal))
                        {
                            string nextJs = Regex.Replace(
                                patchedJs,
                                @"\['render'\]\(\)\{(?<guard>this\['shown'\]&&\()?this\['(?<fn>\$p\d+)'\]\(\),this\['renderer'\]\['render'\]\(this\['scene'\],this\['camera'\]\)(?<close>\))?;\}",
                                "['render'](){window.__tsGarageStage=this;${guard}this['${fn}'](),this['renderer']['render'](this['scene'],this['camera'])${close};}"
                            );
                            if (!string.Equals(nextJs, patchedJs, StringComparison.Ordinal))
                            {
                                patchedJs = nextJs;
                                fileNeedsWrite = true;
                            }
                        }
                    }

                    if (!fileNeedsWrite)
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(existingShaderBlock))
                    {
                        patchedJs = existingShaderBlock + patchedJs;
                    }

                    byte[] cleanBackupBytes = hadShaders
                        ? CompressZstdRaw(Encoding.UTF8.GetBytes(jsText))
                        : rawBytes;
                    bool saveCleanBackup = !HasOtherCustomPatches(
                        jsText,
                        BundlePatchFlags.Shaders
                            | BundlePatchFlags.AnimPaint
                            | BundlePatchFlags.GarageStage
                    );

                    try
                    {
                        WritePatchedZstdBundle(
                            cacheDataDir,
                            originalsCacheDataDir,
                            filePath,
                            fileName,
                            cleanBackupBytes,
                            rawBytes.Length,
                            patchedJs,
                            saveBackup: saveCleanBackup,
                            patchName: "AnimatedPaints",
                            cleanOriginalJsForFingerprint: jsText
                        );
                    }
                    catch (IOException ex)
                    {
                        Log.Warning(
                            ex,
                            "Aborted Animated Paints patch on {File} due to cache lock/IO error.",
                            fileName
                        );
                        return false;
                    }

                    if (isCore)
                    {
                        if (
                            TryReadZstdBundle(filePath, out _, out string verifyJs)
                            && verifyJs.Contains(AnimPaintMarker, StringComparison.Ordinal)
                        )
                        {
                            anyCorePatchedOrReady = true;
                        }
                    }
                    anyModified = true;
                    Log.Information(
                        "Patched HTML5 cached JS bundle {File} for Animated Paints.",
                        fileName
                    );
                }

                if (anyModified)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                }

                return anyCorePatchedOrReady;
            }
        }

        public bool RestoreAnimatedPaintEngine(string cacheRootPath)
        {
            lock (_cacheWriteLock)
            {
                if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
                {
                    return false;
                }

                string originalsCacheDataDir = GetOriginalsCacheDataDir();
                if (!Directory.Exists(originalsCacheDataDir))
                {
                    return false;
                }

                string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
                if (!Directory.Exists(cacheDataDir))
                {
                    return false;
                }

                try
                {
                    EnsureCacheUnlocked(cacheDataDir);
                }
                catch (IOException ex)
                {
                    Log.Warning(
                        ex,
                        "Cannot restore Animated Paints while ProTanki cache is locked."
                    );
                    return false;
                }

                List<string> targetBundles = GetIndexedBundlePaths(cacheDataDir, e =>
                    e.IsCore || e.IsGarage
                );

                bool restoredAny = false;
                foreach (string destPath in targetBundles)
                {
                    if (string.IsNullOrEmpty(destPath) || !File.Exists(destPath))
                    {
                        continue;
                    }

                    string fileName = Path.GetFileName(destPath);
                    string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                    if (!File.Exists(backupFile))
                    {
                        continue;
                    }

                    if (!TryReadZstdBundle(destPath, out byte[] currentBytes, out string currentJs))
                    {
                        continue;
                    }

                    bool hasAnimOrGaragePatch =
                        currentJs.Contains("__tsAnimPaint", StringComparison.Ordinal)
                        || currentJs.Contains("f0=0x64,b0=0x64", StringComparison.Ordinal)
                        || currentJs.Contains("__tsGarageStage", StringComparison.Ordinal);
                    if (!hasAnimOrGaragePatch)
                    {
                        continue;
                    }

                    if (
                        currentJs.Contains(ShadersStartMarker, StringComparison.Ordinal)
                        && TryReadZstdBundle(
                            backupFile,
                            out byte[] backupRawBytes,
                            out string backupJs
                        )
                        && TryVerifyBackupManifest(
                            originalsCacheDataDir,
                            cacheDataDir,
                            fileName,
                            backupRawBytes,
                            out string verifyErr
                        )
                    )
                    {
                        _ = StripShadersBlock(currentJs, out string? activeShaderBlock);
                        if (!string.IsNullOrEmpty(activeShaderBlock))
                        {
                            WritePatchedZstdBundle(
                                cacheDataDir,
                                originalsCacheDataDir,
                                destPath,
                                fileName,
                                currentBytes,
                                currentBytes.Length,
                                activeShaderBlock + StripShadersBlock(backupJs, out _),
                                saveBackup: false
                            );
                            restoredAny = true;
                            continue;
                        }
                    }

                    if (
                        TryRestoreVerifiedBackupAtomic(
                            cacheDataDir,
                            originalsCacheDataDir,
                            destPath,
                            fileName,
                            currentBytes.Length,
                            backupFile,
                            out _
                        )
                    )
                    {
                        restoredAny = true;
                    }
                }

                if (restoredAny)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                    Log.Information(
                        "Restored original HTML5 Cache_Data JS bundles for Animated Paints."
                    );
                    SyncShotDynamicLighting(cacheRootPath);
                    SyncOtherPlayerVisualFilters(cacheRootPath);
                    SyncMouseControlsWithoutFullscreen(cacheRootPath);
                    SyncTabRebind(cacheRootPath);
                }

                return restoredAny;
            }
        }

        private static string ComputeShortHash(string content)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(content));
            return Convert.ToHexString(hash, 0, 4).ToLowerInvariant();
        }

        private const string ShadersStartMarker = "/*__TS_SHADERS_START_V1__*/";
        private const string ShadersEndMarker = "/*__TS_SHADERS_END_V1__*/";
        private const string ShadersHashMarkerPrefix = "/*__TS_SHADERS_HASH:";
        private const string ShadersHashMarkerSuffix = "__*/";

        private const string SkinAnimStartMarker = "/*__TS_SKIN_ANIM_START_V1__*/";
        private const string SkinAnimEndMarker = "/*__TS_SKIN_ANIM_END_V1__*/";
        private const string SkinAnimHashMarkerPrefix = "/*__TS_SKIN_ANIM_HASH:";
        private const string SkinAnimHashMarkerSuffix = "__*/";

        public bool IsShadersEnabled(string cacheRootPath)
        {
            return GetAppliedScriptStatus(cacheRootPath).ShadersEnabled;
        }

        public (bool Success, string? ErrorMessage) ApplyShaders(
            string cacheRootPath,
            string toggleHotkey = "F8",
            Action<string>? onStatus = null
        )
        {
            lock (_cacheWriteLock)
            {
                if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
                {
                    return (false, "HTML5 cache root directory not found.");
                }

                string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
                if (!Directory.Exists(cacheDataDir))
                {
                    return (false, "HTML5 Cache_Data directory not found.");
                }

                try
                {
                    EnsureCacheUnlocked(cacheDataDir);
                }
                catch (IOException ex)
                {
                    return (false, ex.Message);
                }

                string? shaderBlock = LoadShaderScriptPayload(toggleHotkey);
                if (string.IsNullOrEmpty(shaderBlock))
                {
                    return (
                        false,
                        "ProTanki Pack script asset (Scripts/protanki_pack.js) not found."
                    );
                }

                string originalsCacheDataDir = GetOriginalsCacheDataDir();

                bool foundCoreBundle = false;
                bool anyModified = false;
                List<BundlePatchDiagnostic> diagnostics = [];

                List<string> corePaths = GetIndexedBundlePaths(cacheDataDir, e => e.IsCore);
                int coreTotal = corePaths.Count;
                int coreIndex = 0;
                foreach (string filePath in corePaths)
                {
                    coreIndex++;
                    string fileName = Path.GetFileName(filePath);
                    if (!TryReadZstdBundle(filePath, out byte[] rawBytes, out string jsText))
                    {
                        continue;
                    }

                    if (!jsText.Contains("TankPaintMaterial", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foundCoreBundle = true;
                    string cleanJs = StripShadersBlock(jsText, out string? existingBlock);
                    bool hadLegacySkinAnim = cleanJs.Contains(
                        SkinAnimStartMarker,
                        StringComparison.Ordinal
                    );
                    if (hadLegacySkinAnim)
                    {
                        cleanJs = StripSkinAnimBlock(cleanJs, out _);
                    }
                    string fingerprint = ComputeBuildFingerprint(cleanJs);

                    if (
                        !hadLegacySkinAnim
                        && string.Equals(existingBlock, shaderBlock, StringComparison.Ordinal)
                    )
                    {
                        diagnostics.Add(
                            new BundlePatchDiagnostic
                            {
                                FileName = fileName,
                                BundleKind = "Core",
                                Feature = "ProTankiPack",
                                Status = "AlreadyPatched",
                                BuildFingerprint = fingerprint,
                                MatchedHooks = ["TankPaintMaterial"],
                            }
                        );
                        continue;
                    }

                    onStatus?.Invoke($"Patching ProTanki Pack ({coreIndex}/{coreTotal}) — keep ProTanki closed...");
                    byte[] backupRawBytes = rawBytes;
                    string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                    if (
                        !File.Exists(backupFile)
                        && (!string.IsNullOrEmpty(existingBlock) || hadLegacySkinAnim)
                    )
                    {
                        backupRawBytes = CompressZstdRaw(Encoding.UTF8.GetBytes(cleanJs));
                    }

                    string patchedJs = shaderBlock + cleanJs;
                    try
                    {
                        WritePatchedZstdBundle(
                            cacheDataDir,
                            originalsCacheDataDir,
                            filePath,
                            fileName,
                            backupRawBytes,
                            rawBytes.Length,
                            patchedJs,
                            saveBackup: !HasOtherCustomPatches(
                                cleanJs,
                                BundlePatchFlags.Shaders | BundlePatchFlags.SkinAnimations
                            ),
                            patchName: "ProTankiPack",
                            cleanOriginalJsForFingerprint: cleanJs
                        );
                    }
                    catch (Exception ex) when (
                        ex is IOException or InvalidOperationException or InvalidDataException
                    )
                    {
                        if (anyModified)
                        {
                            ClearCodeCacheJs(rootDir);
                            InvalidateCache();
                        }
                        diagnostics.Add(
                            new BundlePatchDiagnostic
                            {
                                FileName = fileName,
                                BundleKind = "Core",
                                Feature = "ProTankiPack",
                                Status = "Failed",
                                BuildFingerprint = fingerprint,
                                Reason = ex.Message,
                            }
                        );
                        RecordAndSavePatchReport(cacheDataDir, diagnostics, replaceAll: true);
                        return (false, ex.Message);
                    }

                    anyModified = true;
                    diagnostics.Add(
                        new BundlePatchDiagnostic
                        {
                            FileName = fileName,
                            BundleKind = "Core",
                            Feature = "ProTankiPack",
                            Status = "Patched",
                            BuildFingerprint = fingerprint,
                            MatchedHooks = ["TankPaintMaterial"],
                        }
                    );
                    Log.Information("Applied ProTanki Pack to cached bundle {File}.", fileName);
                }

                if (anyModified)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                }

                if (!foundCoreBundle)
                {
                    diagnostics.Add(
                        new BundlePatchDiagnostic
                        {
                            FileName = "(none)",
                            BundleKind = "Core",
                            Feature = "ProTankiPack",
                            Status = "Failed",
                            Reason =
                                "Core 3D engine bundle (TankPaintMaterial) not found in Cache_Data.",
                            MissingSignatures = ["TankPaintMaterial"],
                        }
                    );
                    RecordAndSavePatchReport(cacheDataDir, diagnostics, replaceAll: true);
                    return (
                        false,
                        "Core 3D engine bundle not found in cache yet. Please launch ProTanki once to cache the game files."
                    );
                }

                onStatus?.Invoke("Patching garage hooks (keep ProTanki closed)...");
                ApplyGarageFeatureHooks(cacheRootPath, diagnostics);
                onStatus?.Invoke("Patching battle hooks (keep ProTanki closed)...");
                ApplyBattleFeatureHooks(cacheRootPath, diagnostics);
                onStatus?.Invoke("Patching Chat Translator (keep ProTanki closed)...");
                ApplyChatTranslatorHooks(cacheRootPath, diagnostics, onStatus);
                onStatus?.Invoke("Syncing Animated Paints (keep ProTanki closed)...");
                _ = EnsureAnimatedPaintEnginePatched(cacheRootPath);
                if (ChatService.IsAdminDevice)
                {
                    onStatus?.Invoke("Patching Live Swapper (keep ProTanki closed)...");
                    ApplyLiveSwapHooks(cacheRootPath, diagnostics);
                }
                else
                {
                    RestoreLiveSwapHooks(cacheRootPath);
                }
                RecordAndSavePatchReport(cacheDataDir, diagnostics, replaceAll: true);

                return (true, null);
            }
        }

        public (bool Success, string? ErrorMessage) RestoreDefaultShaders(string cacheRootPath)
        {
            lock (_cacheWriteLock)
            {
                if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
                {
                    return (true, null);
                }

                string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
                if (!Directory.Exists(cacheDataDir))
                {
                    return (true, null);
                }

                try
                {
                    EnsureCacheUnlocked(cacheDataDir);
                }
                catch (IOException ex)
                {
                    return (false, ex.Message);
                }

                string originalsCacheDataDir = GetOriginalsCacheDataDir();

                bool anyModified = false;

                foreach (string filePath in Directory.EnumerateFiles(cacheDataDir, "f_*"))
                {
                    string fileName = Path.GetFileName(filePath);
                    if (!TryReadZstdBundle(filePath, out byte[] rawBytes, out string jsText))
                    {
                        continue;
                    }

                    if (!jsText.Contains(ShadersStartMarker, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string strippedJs = StripShadersBlock(jsText, out _);
                    bool hasOtherPatches = HasOtherCustomPatches(
                        strippedJs,
                        BundlePatchFlags.Shaders
                    );
                    string strippedFingerprint = ComputeBuildFingerprint(strippedJs);

                    string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                    bool restoredFromBackup = false;

                    if (!hasOtherPatches && File.Exists(backupFile))
                    {
                        try
                        {
                            restoredFromBackup = TryRestoreVerifiedBackupAtomic(
                                cacheDataDir,
                                originalsCacheDataDir,
                                filePath,
                                fileName,
                                rawBytes.Length,
                                backupFile,
                                out _,
                                backupJs =>
                                    backupJs.Contains("TankPaintMaterial", StringComparison.Ordinal)
                                    && !backupJs.Contains(
                                        ShadersStartMarker,
                                        StringComparison.Ordinal
                                    ),
                                expectedBuildFingerprint: strippedFingerprint
                            );
                        }
                        catch (IOException ex)
                        {
                            return (false, ex.Message);
                        }
                        catch { }
                    }

                    if (!restoredFromBackup)
                    {
                        try
                        {
                            WritePatchedZstdBundle(
                                cacheDataDir,
                                originalsCacheDataDir,
                                filePath,
                                fileName,
                                rawBytes,
                                rawBytes.Length,
                                strippedJs,
                                saveBackup: false
                            );
                        }
                        catch (IOException ex)
                        {
                            return (false, ex.Message);
                        }
                    }

                    anyModified = true;
                    Log.Information("Removed ProTanki Pack from cached bundle {File}.", fileName);
                }

                if (anyModified)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                }

                RestoreGarageFeatureHooks(cacheRootPath);
                RestoreBattleFeatureHooks(cacheRootPath);
                RestoreChatTranslatorHooks(cacheRootPath);
                RestoreLiveSwapHooks(cacheRootPath);

                return (true, null);
            }
        }

        private static string StripShadersBlock(string jsText, out string? extractedBlock)
        {
            return StripMarkerBlock(
                jsText,
                ShadersStartMarker,
                ShadersEndMarker,
                out extractedBlock
            );
        }

        private static string StripSkinAnimBlock(string jsText, out string? extractedBlock)
        {
            return StripMarkerBlock(
                jsText,
                SkinAnimStartMarker,
                SkinAnimEndMarker,
                out extractedBlock
            );
        }

        private static string StripMarkerBlock(
            string jsText,
            string startMarker,
            string endMarker,
            out string? extractedBlock
        )
        {
            extractedBlock = null;
            int startIdx = jsText.IndexOf(startMarker, StringComparison.Ordinal);
            if (startIdx < 0)
            {
                return jsText;
            }

            int endIdx = jsText.IndexOf(endMarker, startIdx, StringComparison.Ordinal);
            if (endIdx < 0)
            {
                return jsText;
            }

            int blockEnd = endIdx + endMarker.Length;
            if (blockEnd < jsText.Length && jsText[blockEnd] == '\r')
            {
                blockEnd++;
            }
            if (blockEnd < jsText.Length && jsText[blockEnd] == '\n')
            {
                blockEnd++;
            }

            extractedBlock = jsText[startIdx..blockEnd];
            return string.Concat(jsText.AsSpan(0, startIdx), jsText.AsSpan(blockEnd));
        }

        public (bool Success, string? ErrorMessage) ApplySkinAnimations(
            string cacheRootPath,
            string toggleHotkey = "F9"
        )
        {
            lock (_cacheWriteLock)
            {
                if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
                {
                    return (false, "HTML5 cache root directory not found.");
                }

                string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
                if (!Directory.Exists(cacheDataDir))
                {
                    return (false, "HTML5 Cache_Data directory not found.");
                }

                try
                {
                    EnsureCacheUnlocked(cacheDataDir);
                }
                catch (IOException ex)
                {
                    return (false, ex.Message);
                }

                string? animBlock = LoadSkinAnimScriptPayload(toggleHotkey, out _);
                if (string.IsNullOrEmpty(animBlock))
                {
                    return (
                        false,
                        "Skin animations script asset (Scripts/protanki_skin_animations.js) not found."
                    );
                }

                string originalsCacheDataDir = GetOriginalsCacheDataDir();

                bool foundCoreBundle = false;
                bool anyModified = false;

                List<string> corePaths = GetIndexedBundlePaths(cacheDataDir, e => e.IsCore);
                foreach (string filePath in corePaths)
                {
                    string fileName = Path.GetFileName(filePath);
                    if (!TryReadZstdBundle(filePath, out byte[] rawBytes, out string jsText))
                    {
                        continue;
                    }

                    if (!jsText.Contains("TankPaintMaterial", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foundCoreBundle = true;
                    string cleanJs = StripSkinAnimBlock(jsText, out string? existingBlock);
                    if (string.Equals(existingBlock, animBlock, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    byte[] backupRawBytes = rawBytes;
                    string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                    if (!File.Exists(backupFile) && !string.IsNullOrEmpty(existingBlock))
                    {
                        backupRawBytes = CompressZstdRaw(Encoding.UTF8.GetBytes(cleanJs));
                    }

                    string patchedJs = animBlock + cleanJs;
                    try
                    {
                        WritePatchedZstdBundle(
                            cacheDataDir,
                            originalsCacheDataDir,
                            filePath,
                            fileName,
                            backupRawBytes,
                            rawBytes.Length,
                            patchedJs,
                            saveBackup: !HasOtherCustomPatches(
                                cleanJs,
                                BundlePatchFlags.SkinAnimations
                            ),
                            patchName: "SkinAnimations",
                            cleanOriginalJsForFingerprint: cleanJs
                        );
                    }
                    catch (IOException ex)
                    {
                        return (false, ex.Message);
                    }
                    anyModified = true;
                    Log.Information("Applied Skin Animations to cached bundle {File}.", fileName);
                }

                if (anyModified)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                }

                if (!foundCoreBundle)
                {
                    return (
                        false,
                        "Core 3D engine bundle not found in cache yet. Please launch ProTanki once to cache the game files."
                    );
                }

                return (true, null);
            }
        }

        public (bool Success, string? ErrorMessage) RestoreDefaultSkinAnimations(
            string cacheRootPath
        )
        {
            lock (_cacheWriteLock)
            {
                if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
                {
                    return (true, null);
                }

                string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
                if (!Directory.Exists(cacheDataDir))
                {
                    return (true, null);
                }

                try
                {
                    EnsureCacheUnlocked(cacheDataDir);
                }
                catch (IOException ex)
                {
                    return (false, ex.Message);
                }

                string originalsCacheDataDir = GetOriginalsCacheDataDir();

                bool anyModified = false;

                foreach (string filePath in Directory.EnumerateFiles(cacheDataDir, "f_*"))
                {
                    string fileName = Path.GetFileName(filePath);
                    if (!TryReadZstdBundle(filePath, out byte[] rawBytes, out string jsText))
                    {
                        continue;
                    }

                    if (!jsText.Contains(SkinAnimStartMarker, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string strippedJs = StripSkinAnimBlock(jsText, out _);
                    bool hasOtherPatches = HasOtherCustomPatches(
                        strippedJs,
                        BundlePatchFlags.SkinAnimations
                    );
                    string strippedFingerprint = ComputeBuildFingerprint(strippedJs);

                    string backupFile = Path.Combine(originalsCacheDataDir, fileName);
                    bool restoredFromBackup = false;

                    if (!hasOtherPatches && File.Exists(backupFile))
                    {
                        try
                        {
                            restoredFromBackup = TryRestoreVerifiedBackupAtomic(
                                cacheDataDir,
                                originalsCacheDataDir,
                                filePath,
                                fileName,
                                rawBytes.Length,
                                backupFile,
                                out _,
                                backupJs =>
                                    backupJs.Contains("TankPaintMaterial", StringComparison.Ordinal)
                                    && !backupJs.Contains(
                                        SkinAnimStartMarker,
                                        StringComparison.Ordinal
                                    ),
                                expectedBuildFingerprint: strippedFingerprint
                            );
                        }
                        catch (IOException ex)
                        {
                            return (false, ex.Message);
                        }
                        catch { }
                    }

                    if (!restoredFromBackup)
                    {
                        try
                        {
                            WritePatchedZstdBundle(
                                cacheDataDir,
                                originalsCacheDataDir,
                                filePath,
                                fileName,
                                rawBytes,
                                rawBytes.Length,
                                strippedJs,
                                saveBackup: false
                            );
                        }
                        catch (IOException ex)
                        {
                            return (false, ex.Message);
                        }
                    }

                    anyModified = true;
                    Log.Information(
                        "Removed HTML5 Skin Animations from cached bundle {File}.",
                        fileName
                    );
                }

                if (anyModified)
                {
                    ClearCodeCacheJs(rootDir);
                    InvalidateCache();
                }

                return (true, null);
            }
        }

        private static string? LoadSkinAnimScriptPayload(string toggleHotkey, out string hashMarker)
        {
            hashMarker = string.Empty;
            string scriptPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Scripts",
                "protanki_skin_animations.js"
            );
            if (!File.Exists(scriptPath))
            {
                return null;
            }

            string cleanKey = Core.Constants.NormalizeShaderHotkey(toggleHotkey);
            string encodedKey = JsonSerializer.Serialize(cleanKey);

            string script = File.ReadAllText(scriptPath, Encoding.UTF8)
                .Replace("'__TS_SKIN_ANIM_HOTKEY__'", encodedKey, StringComparison.Ordinal)
                .Replace("\"__TS_SKIN_ANIM_HOTKEY__\"", encodedKey, StringComparison.Ordinal);

            hashMarker =
                $"{SkinAnimHashMarkerPrefix}{ComputeShortHash(script)}{SkinAnimHashMarkerSuffix}";
            return $"{SkinAnimStartMarker}\n{hashMarker}\n{script}\n{SkinAnimEndMarker}\n";
        }

        public bool IsShadersUpdatePending(string cacheRootPath, string shaderHotkey)
        {
            if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
            {
                return false;
            }

            string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
            if (!Directory.Exists(cacheDataDir))
            {
                return false;
            }

            _ = LoadShaderScriptPayload(shaderHotkey, out string expectedShadersHash);
            if (string.IsNullOrEmpty(expectedShadersHash))
            {
                return false;
            }

            foreach (string corePath in GetIndexedBundlePaths(cacheDataDir, e => e.IsCore))
            {
                if (!TryReadZstdBundle(corePath, out _, out string coreJs))
                {
                    continue;
                }

                if (!coreJs.Contains("TankPaintMaterial", StringComparison.Ordinal))
                {
                    continue;
                }

                if (
                    coreJs.Contains(ShadersStartMarker, StringComparison.Ordinal)
                    && !coreJs.Contains(expectedShadersHash, StringComparison.Ordinal)
                )
                {
                    return true;
                }
            }

            return false;
        }

        public bool HasPendingHtml5Patches(
            string cacheRootPath,
            AppSettings settings,
            string shaderHotkey,
            string skinAnimHotkey = "F9"
        )
        {
            if (!TryResolveProTankiRoot(cacheRootPath, out string rootDir))
            {
                return false;
            }

            string cacheDataDir = Path.Combine(rootDir, "Cache", "Cache_Data");
            if (!Directory.Exists(cacheDataDir))
            {
                return false;
            }

            string? expectedShadersHash = null;
            if (settings.EnableProTankiPack)
            {
                _ = LoadShaderScriptPayload(shaderHotkey, out expectedShadersHash);
            }

            string? expectedSkinAnimHash = null;
            if (settings.EnableSkinAnimations)
            {
                _ = LoadSkinAnimScriptPayload(skinAnimHotkey, out expectedSkinAnimHash);
            }

            foreach (string corePath in GetIndexedBundlePaths(cacheDataDir, e => e.IsCore))
            {
                if (!TryReadZstdBundle(corePath, out _, out string coreJs))
                {
                    continue;
                }

                if (!coreJs.Contains("TankPaintMaterial", StringComparison.Ordinal))
                {
                    continue;
                }

                if (
                    settings.EnableProTankiPack
                    && !string.IsNullOrEmpty(expectedShadersHash)
                    && (
                        !coreJs.Contains(ShadersStartMarker, StringComparison.Ordinal)
                        || !coreJs.Contains(expectedShadersHash, StringComparison.Ordinal)
                        || coreJs.Contains(SkinAnimStartMarker, StringComparison.Ordinal)
                    )
                )
                {
                    return true;
                }

                if (
                    !settings.EnableProTankiPack
                    && settings.EnableSkinAnimations
                    && !string.IsNullOrEmpty(expectedSkinAnimHash)
                    && !coreJs.Contains(expectedSkinAnimHash, StringComparison.Ordinal)
                )
                {
                    return true;
                }

                if (
                    !settings.EnableProTankiPack
                    && !settings.EnableSkinAnimations
                    && coreJs.Contains(SkinAnimStartMarker, StringComparison.Ordinal)
                )
                {
                    return true;
                }
            }

            if (settings.EnableProTankiPack)
            {
                foreach (string garagePath in GetIndexedBundlePaths(cacheDataDir, e => e.IsGarage))
                {
                    if (!TryReadZstdBundle(garagePath, out _, out string garageJs))
                    {
                        continue;
                    }

                    if (!garageJs.Contains("app-garage-tank-preview", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (
                        !ContainsBattleListSortMarkers(garageJs)
                        && BattleSortItemsRegex().IsMatch(garageJs)
                    )
                    {
                        return true;
                    }
                }
            }

            foreach (
                string battlePath in GetIndexedBundlePaths(
                    cacheDataDir,
                    e => e.IsHud || e.IsBattleRender
                )
            )
            {
                if (!TryReadZstdBundle(battlePath, out _, out string jsText))
                {
                    continue;
                }

                if (jsText.Contains("'requestPointerLock'", StringComparison.Ordinal))
                {
                    bool hasMc = ContainsMouseNoFsMarkers(jsText);
                    if (settings.MouseControlsWithoutFullscreenHtml5 != hasMc)
                    {
                        return true;
                    }
                }

                if (IsTabRebindTargetBundle(jsText))
                {
                    bool hasTabRebind = ContainsTabRebindMarkers(jsText);
                    if (settings.EnableTabRebindHtml5 != hasTabRebind)
                    {
                        return true;
                    }

                    if (settings.EnableTabRebindHtml5)
                    {
                        string expectedSnippet = GetExpectedTabRebindMarkerSnippet(
                            settings.TabRebindKeyHtml5
                        );
                        if (!jsText.Contains(expectedSnippet, StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }
            }

            bool opfEnabled =
                settings.HideOtherPlayersSkinsHtml5 || settings.HideOtherPlayersShotEffectsHtml5;
            string expectedOpfFlags =
                $"hideSkins:{(settings.HideOtherPlayersSkinsHtml5 ? "true" : "false")},hideShots:{(settings.HideOtherPlayersShotEffectsHtml5 ? "true" : "false")}";

            foreach (
                string battlePath in GetIndexedBundlePaths(cacheDataDir, e => e.IsBattleRender)
            )
            {
                if (!TryReadZstdBundle(battlePath, out _, out string jsText))
                {
                    continue;
                }

                bool hasOpf = ContainsOtherPlayerFilterMarkers(jsText);
                if (
                    opfEnabled
                    && (
                        !hasOpf
                        || !jsText.Contains(expectedOpfFlags, StringComparison.Ordinal)
                        || !jsText.Contains(OpfSfxStart, StringComparison.Ordinal)
                    )
                )
                {
                    return true;
                }

                if (!opfEnabled && hasOpf)
                {
                    return true;
                }
            }

            bool slEnabled =
                !string.Equals(
                    settings.ShotDynamicLightingMode,
                    "Off",
                    StringComparison.OrdinalIgnoreCase
                )
                && settings.ActiveHtml5ShotLighting != null
                && settings.ActiveHtml5ShotLighting.Count > 0;

            foreach (
                string battlePath in GetIndexedBundlePaths(
                    cacheDataDir,
                    e => e.IsBattleLighting || e.IsHud || e.IsBattleRender
                )
            )
            {
                if (!TryReadZstdBundle(battlePath, out _, out string jsText))
                {
                    continue;
                }

                bool hasBattleMarker = ShotLightBattleMarkerRegex().IsMatch(jsText);
                if (slEnabled && !hasBattleMarker)
                {
                    _ = ApplyBattleShotLightingPatch(jsText, out bool canPatch);
                    if (canPatch)
                    {
                        return true;
                    }
                }
                else if (!slEnabled && hasBattleMarker)
                {
                    return true;
                }
            }

            foreach (string corePath in GetIndexedBundlePaths(cacheDataDir, e => e.IsCore))
            {
                if (!TryReadZstdBundle(corePath, out _, out string coreJs))
                {
                    continue;
                }

                bool hasCoreMarker = coreJs.Contains(ShotLightCoreMarker, StringComparison.Ordinal);
                if (slEnabled && !hasCoreMarker)
                {
                    _ = ApplyCoreShotLightingPatch(coreJs, out bool canPatch);
                    if (canPatch)
                    {
                        return true;
                    }
                }
                else if (!slEnabled && hasCoreMarker)
                {
                    return true;
                }
            }

            return false;
        }

        public void SyncAppliedScripts(
            string cacheRootPath,
            bool shadersEnabled,
            string shaderHotkey,
            bool skinAnimEnabled = false,
            string skinAnimHotkey = "F9",
            Action<string>? onStatus = null
        )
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

                string? expectedShadersHash = null;
                if (shadersEnabled)
                {
                    _ = LoadShaderScriptPayload(shaderHotkey, out expectedShadersHash);
                }
                string? expectedSkinAnimHash = null;
                if (skinAnimEnabled)
                {
                    _ = LoadSkinAnimScriptPayload(skinAnimHotkey, out expectedSkinAnimHash);
                }

                bool needsShadersUpdate = false;
                bool needsSkinAnimUpdate = false;
                bool needsSkinAnimRemoval = false;

                foreach (string corePath in GetIndexedBundlePaths(cacheDataDir, e => e.IsCore))
                {
                    if (!TryReadZstdBundle(corePath, out _, out string coreJs))
                    {
                        continue;
                    }

                    if (!coreJs.Contains("TankPaintMaterial", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (
                        expectedShadersHash != null
                        && (
                            !coreJs.Contains(expectedShadersHash, StringComparison.Ordinal)
                            || coreJs.Contains(SkinAnimStartMarker, StringComparison.Ordinal)
                        )
                    )
                    {
                        needsShadersUpdate = true;
                    }

                    if (
                        !shadersEnabled
                        && expectedSkinAnimHash != null
                        && !coreJs.Contains(expectedSkinAnimHash, StringComparison.Ordinal)
                    )
                    {
                        needsSkinAnimUpdate = true;
                    }

                    if (
                        !skinAnimEnabled
                        && !shadersEnabled
                        && coreJs.Contains(SkinAnimStartMarker, StringComparison.Ordinal)
                    )
                    {
                        needsSkinAnimRemoval = true;
                    }
                }

                bool appliedShadersThisRun = false;
                if (needsShadersUpdate)
                {
                    onStatus?.Invoke("Patching ProTanki Pack (keep ProTanki closed)...");
                    (bool ok, string? err) = ApplyShaders(cacheRootPath, shaderHotkey, onStatus);
                    if (ok)
                    {
                        appliedShadersThisRun = true;
                    }
                    else
                    {
                        Log.Warning("Auto-sync Shaders failed: {Error}", err);
                    }
                }

                if (needsSkinAnimUpdate)
                {
                    onStatus?.Invoke("Patching Skin Animations (keep ProTanki closed)...");
                    (bool ok, string? err) = ApplySkinAnimations(cacheRootPath, skinAnimHotkey);
                    if (!ok)
                    {
                        Log.Warning("Auto-sync Skin Animations failed: {Error}", err);
                    }
                }

                if (needsSkinAnimRemoval)
                {
                    onStatus?.Invoke("Cleaning up Skin Animations (keep ProTanki closed)...");
                    (bool ok, string? err) = RestoreDefaultSkinAnimations(cacheRootPath);
                    if (!ok)
                    {
                        Log.Warning("Auto-cleanup Skin Animations failed: {Error}", err);
                    }
                }

                if (!appliedShadersThisRun)
                {
                    if (shadersEnabled)
                    {
                        onStatus?.Invoke("Patching garage hooks (keep ProTanki closed)...");
                        ApplyGarageFeatureHooks(cacheRootPath);
                        onStatus?.Invoke("Patching battle hooks (keep ProTanki closed)...");
                        ApplyBattleFeatureHooks(cacheRootPath);
                        onStatus?.Invoke("Patching Chat Translator (keep ProTanki closed)...");
                        ApplyChatTranslatorHooks(cacheRootPath);
                        if (ChatService.IsAdminDevice)
                        {
                            onStatus?.Invoke("Patching Live Swapper (keep ProTanki closed)...");
                            ApplyLiveSwapHooks(cacheRootPath);
                        }
                        else
                        {
                            RestoreLiveSwapHooks(cacheRootPath);
                        }
                    }
                }
                onStatus?.Invoke("Syncing Shot Lighting (keep ProTanki closed)...");
                SyncShotDynamicLighting(cacheRootPath);
                onStatus?.Invoke("Syncing player visual filters (keep ProTanki closed)...");
                SyncOtherPlayerVisualFilters(cacheRootPath);
                onStatus?.Invoke("Syncing mouse controls (keep ProTanki closed)...");
                SyncMouseControlsWithoutFullscreen(cacheRootPath);
                onStatus?.Invoke("Syncing TAB key rebind (keep ProTanki closed)...");
                SyncTabRebind(cacheRootPath);
                onStatus?.Invoke("Syncing map ambient music (keep ProTanki closed)...");
                SyncMapAmbient(cacheRootPath);
            }
        }

        private string GetPackIpcToken()
        {
            ISettingsService? svc = settingsService
                ?? App.ServiceProvider?.GetService(typeof(ISettingsService)) as ISettingsService;
            return svc?.Load().PackIpcToken ?? string.Empty;
        }

        private static string LoadScriptModule(string fileName)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts", fileName);
            if (!File.Exists(path))
            {
                Log.Warning("Script module not found: {Path}", path);
                return string.Empty;
            }

            return File.ReadAllText(path, Encoding.UTF8);
        }

        private string? LoadShaderScriptPayload(string toggleHotkey)
        {
            return LoadShaderScriptPayload(toggleHotkey, out _);
        }

        private string? LoadShaderScriptPayload(string toggleHotkey, out string hashMarker)
        {
            hashMarker = string.Empty;
            string scriptsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Scripts");
            string scriptPath = Path.Combine(scriptsDir, "protanki_pack.js");
            if (!File.Exists(scriptPath))
            {
                return null;
            }

            string cleanKey = Core.Constants.NormalizeShaderHotkey(toggleHotkey);
            string encodedKey = JsonSerializer.Serialize(cleanKey);
            string encodedIpcToken = JsonSerializer.Serialize(GetPackIpcToken());
            bool isAdmin = ChatService.IsAdminDevice;
            bool allowReplay = IsBattleReplayAllowed;
            AppSettings? appSettings = settingsService?.Load();
            bool isBanned =
                appSettings?.LastKnownBanActive == true
                && !(
                    appSettings.LastKnownBanIsTemporary
                    && DateTimeOffset.TryParse(
                        appSettings.LastKnownBanExpiresAtUtc,
                        out DateTimeOffset banExp
                    )
                    && banExp <= DateTimeOffset.UtcNow
                );

            string scriptsSnapshot = GetDirectorySnapshotKey(scriptsDir, "*.js");
            string cacheKey =
                $"{encodedKey}|{encodedIpcToken}|{isAdmin}|{allowReplay}|{isBanned}|{scriptsSnapshot}";

            lock (_payloadCacheLock)
            {
                if (
                    _cachedShaderPayload != null
                    && string.Equals(_cachedShaderPayloadKey, cacheKey, StringComparison.Ordinal)
                )
                {
                    hashMarker = _cachedShaderHashMarker;
                    return _cachedShaderPayload;
                }
            }

            string animModuleJs = LoadScriptModule("protanki_skin_animations.js");

            string script = File.ReadAllText(scriptPath, Encoding.UTF8)
                .Replace(
                    "/*__TS_BAN_GUARD_MODULE__*/",
                    LoadScriptModule("BanGuard.js"),
                    StringComparison.Ordinal
                )
                .Replace("/*__TS_SKIN_ANIM_MODULE__*/", animModuleJs, StringComparison.Ordinal)
                .Replace(
                    "/*__TS_COMBO_MGR_MODULE__*/",
                    LoadScriptModule("ComboManager.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_AUTO_EQUIP_MODULE__*/",
                    LoadScriptModule("AutoEquip.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_FAV_PAINTS_MODULE__*/",
                    LoadScriptModule("FavoritePaints.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_SUPPLY_TIMERS_MODULE__*/",
                    isAdmin ? LoadScriptModule("SupplyTimers.js") : string.Empty,
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_AUTOMATION_MODULE__*/",
                    LoadScriptModule("Automation.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_BATTLE_HISTORY_MODULE__*/",
                    LoadScriptModule("BattleHistory.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_CHAT_HISTORY_MODULE__*/",
                    LoadScriptModule("ChatHistory.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_CHAT_TRANSLATOR_MODULE__*/",
                    LoadScriptModule("ChatTranslator.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_BATTLE_SORT_MODULE__*/",
                    LoadScriptModule("BattleListSort.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_BATTLE_FILTER_MODULE__*/",
                    LoadScriptModule("BattleListFilter.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_BATTLE_PRESETS_MODULE__*/",
                    LoadScriptModule("BattleCreatePresets.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_BATTLE_LINK_MODULE__*/",
                    LoadScriptModule("BattleLinkCopy.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_BATTLE_REPLAY_MODULE__*/",
                    allowReplay ? LoadScriptModule("BattleReplay.js") : string.Empty,
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_PROFILE_VIEWER_MODULE__*/",
                    LoadScriptModule("ProfileViewer.js"),
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_DESKTOP_SWAPPER_MODULE__*/",
                    isAdmin ? LoadScriptModule("DesktopSwapper.js") : string.Empty,
                    StringComparison.Ordinal
                )
                .Replace(
                    "/*__TS_VOICE_CHAT_MODULE__*/",
                    LoadScriptModule("VoiceChat.js"),
                    StringComparison.Ordinal
                )
                .Replace("'__TS_SHADER_HOTKEY__'", encodedKey, StringComparison.Ordinal)
                .Replace("\"__TS_SHADER_HOTKEY__\"", encodedKey, StringComparison.Ordinal)
                .Replace("'__TS_IPC_TOKEN__'", encodedIpcToken, StringComparison.Ordinal)
                .Replace("\"__TS_IPC_TOKEN__\"", encodedIpcToken, StringComparison.Ordinal)
                .Replace("'__TS_IS_ADMIN__'", isAdmin ? "\"1\"" : "\"0\"", StringComparison.Ordinal)
                .Replace(
                    "\"__TS_IS_ADMIN__\"",
                    isAdmin ? "\"1\"" : "\"0\"",
                    StringComparison.Ordinal
                )
                .Replace("'__TS_IS_PREMIUM__'", allowReplay ? "\"1\"" : "\"0\"", StringComparison.Ordinal)
                .Replace(
                    "\"__TS_IS_PREMIUM__\"",
                    allowReplay ? "\"1\"" : "\"0\"",
                    StringComparison.Ordinal
                )
                .Replace("'__TS_BANNED__'", isBanned ? "\"1\"" : "\"0\"", StringComparison.Ordinal)
                .Replace("\"__TS_BANNED__\"", isBanned ? "\"1\"" : "\"0\"", StringComparison.Ordinal);

            hashMarker =
                $"{ShadersHashMarkerPrefix}{ComputeShortHash(script)}{ShadersHashMarkerSuffix}";
            string fullPayload =
                $"{ShadersStartMarker}\n{hashMarker}\n{script}\n{ShadersEndMarker}\n";

            lock (_payloadCacheLock)
            {
                _cachedShaderPayloadKey = cacheKey;
                _cachedShaderPayload = fullPayload;
                _cachedShaderHashMarker = hashMarker;
            }

            return fullPayload;
        }

        private static byte[] CompressZstdRaw(byte[] uncompressed)
        {
            using Compressor compressor = new(3);
            return compressor.Wrap(uncompressed).ToArray();
        }

        private static bool TryReadZstdBundle(
            string filePath,
            out byte[] rawBytes,
            out string jsText
        )
        {
            rawBytes = [];
            jsText = string.Empty;

            string fileName = Path.GetFileName(filePath);
            if (fileName.Contains('.'))
            {
                return false;
            }

            try
            {
                using FileStream fs = new(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite
                );
                if (fs.Length < 4)
                {
                    return false;
                }

                byte[] magic = new byte[4];
                if (fs.Read(magic, 0, 4) != 4 || !magic.AsSpan().SequenceEqual(ZstdMagic))
                {
                    return false;
                }

                fs.Position = 0;
                rawBytes = new byte[fs.Length];
                fs.ReadExactly(rawBytes);

                byte[] decompressed = DecompressZstdStream(rawBytes);
                jsText = Encoding.UTF8.GetString(decompressed);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string GetOriginalsCacheDataDir()
        {
            return Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Backups",
                "Html5",
                "Originals",
                "Cache_Data"
            );
        }

        private static string GetPatchReportPath()
        {
            return Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Backups",
                "Html5",
                LastPatchReportFileName
            );
        }

        internal static string ComputeCacheIdentityHash(string cacheDataDir)
        {
            string normalized = Path.GetFullPath(cacheDataDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .ToUpperInvariant();
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
            return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
        }

        internal static string ComputeSha256Hex(byte[] data)
        {
            return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        }

        internal static string ComputeBuildFingerprint(string cleanJs)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(cleanJs));
            return Convert.ToHexString(hash, 0, 6).ToLowerInvariant();
        }

        internal static void EnsureCacheUnlocked(string cacheDataDir, string? targetFilePath = null)
        {
            if (
                TryResolveProTankiRoot(cacheDataDir, out string rootDir)
                && FileHelper.IsCacheFileLocked(rootDir)
            )
            {
                throw new IOException(
                    "ProTanki client is running or cache files are locked. Close ProTanki before patching."
                );
            }

            if (FileHelper.IsCacheFileLocked(cacheDataDir))
            {
                throw new IOException(
                    "HTML5 Cache_Data directory is locked. Close ProTanki before patching."
                );
            }

            if (
                !string.IsNullOrEmpty(targetFilePath)
                && File.Exists(targetFilePath)
                && FileHelper.IsFileLocked(targetFilePath)
            )
            {
                throw new IOException(
                    $"Cache bundle '{Path.GetFileName(targetFilePath)}' is currently locked by another process."
                );
            }

            string data1Path = Path.Combine(cacheDataDir, "data_1");
            if (File.Exists(data1Path) && FileHelper.IsFileLocked(data1Path))
            {
                throw new IOException(
                    "Cache index 'data_1' is currently locked by another process."
                );
            }
        }

        private static void WriteFileFlushed(string path, byte[] bytes)
        {
            using FileStream fs = new(
                path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                65536,
                FileOptions.WriteThrough
            );
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(flushToDisk: true);
        }

        internal static void WriteAllBytesAtomic(string targetPath, byte[] bytes)
        {
            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir))
            {
                _ = Directory.CreateDirectory(dir);
            }

            string tempPath = $"{targetPath}.ts.tmp.{Guid.NewGuid():N}";
            try
            {
                WriteFileFlushed(tempPath, bytes);
                File.Move(tempPath, targetPath, overwrite: true);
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

        private static CacheBackupManifest LoadBackupManifestLocked(string originalsCacheDataDir)
        {
            string manifestPath = Path.Combine(originalsCacheDataDir, BackupManifestFileName);
            if (!File.Exists(manifestPath))
            {
                return new CacheBackupManifest();
            }

            try
            {
                string json = File.ReadAllText(manifestPath, Encoding.UTF8);
                CacheBackupManifest? manifest = JsonSerializer.Deserialize<CacheBackupManifest>(
                    json,
                    DiagnosticJsonOptions
                );
                if (manifest != null)
                {
                    manifest.Entries = new Dictionary<string, CacheBackupEntry>(
                        manifest.Entries ?? [],
                        StringComparer.OrdinalIgnoreCase
                    );
                    return manifest;
                }
            }
            catch (Exception ex)
            {
                Log.Warning(
                    ex,
                    "Could not parse backup manifest at {Path}; recreating manifest.",
                    manifestPath
                );
            }

            return new CacheBackupManifest();
        }

        internal static void SaveBackupAndManifest(
            string originalsCacheDataDir,
            string cacheDataDir,
            string fileName,
            byte[] origRawBytes,
            string patchName,
            string? cleanOriginalJsForFingerprint = null,
            bool overwriteExistingBackup = false
        )
        {
            _ = Directory.CreateDirectory(originalsCacheDataDir);
            string backupFile = Path.Combine(originalsCacheDataDir, fileName);

            string fingerprintJs = cleanOriginalJsForFingerprint ?? string.Empty;
            if (string.IsNullOrEmpty(fingerprintJs))
            {
                try
                {
                    fingerprintJs = Encoding.UTF8.GetString(DecompressZstdStream(origRawBytes));
                }
                catch
                {
                    fingerprintJs = string.Empty;
                }
            }

            string incomingFingerprint = string.IsNullOrEmpty(fingerprintJs)
                ? string.Empty
                : ComputeBuildFingerprint(fingerprintJs);

            lock (ManifestFileSync)
            {
                CacheBackupManifest manifest = LoadBackupManifestLocked(originalsCacheDataDir);
                bool fingerprintChanged =
                    manifest.Entries.TryGetValue(fileName, out CacheBackupEntry? entry)
                    && !string.IsNullOrEmpty(entry.BuildFingerprint)
                    && !string.IsNullOrEmpty(incomingFingerprint)
                    && !string.Equals(
                        entry.BuildFingerprint,
                        incomingFingerprint,
                        StringComparison.Ordinal
                    );

                bool shouldWriteBackup =
                    !File.Exists(backupFile) || overwriteExistingBackup || fingerprintChanged;
                if (shouldWriteBackup)
                {
                    WriteAllBytesAtomic(backupFile, origRawBytes);
                }

                string data1Backup = Path.Combine(originalsCacheDataDir, "data_1");
                string data1Src = Path.Combine(cacheDataDir, "data_1");
                if (File.Exists(data1Src) && (!File.Exists(data1Backup) || fingerprintChanged))
                {
                    WriteAllBytesAtomic(data1Backup, File.ReadAllBytes(data1Src));
                }

                byte[] manifestBackupBytes = File.Exists(backupFile)
                    ? File.ReadAllBytes(backupFile)
                    : origRawBytes;
                if (
                    string.IsNullOrEmpty(incomingFingerprint)
                    || (!shouldWriteBackup && entry == null && File.Exists(backupFile))
                )
                {
                    try
                    {
                        string existingJs = Encoding.UTF8.GetString(
                            DecompressZstdStream(manifestBackupBytes)
                        );
                        incomingFingerprint = ComputeBuildFingerprint(existingJs);
                    }
                    catch
                    {
                        incomingFingerprint = string.Empty;
                    }
                }

                if (entry == null || shouldWriteBackup)
                {
                    entry = new CacheBackupEntry
                    {
                        FileName = fileName,
                        CacheIdentityHash = ComputeCacheIdentityHash(cacheDataDir),
                        OriginalSha256 = ComputeSha256Hex(manifestBackupBytes),
                        OriginalSize = manifestBackupBytes.Length,
                        BuildFingerprint = incomingFingerprint,
                        PatchSet = [],
                        TimestampUtc = DateTime.UtcNow,
                    };
                    manifest.Entries[fileName] = entry;
                }

                if (
                    !string.IsNullOrWhiteSpace(patchName)
                    && !entry.PatchSet.Contains(patchName, StringComparer.OrdinalIgnoreCase)
                )
                {
                    entry.PatchSet.Add(patchName);
                }

                string manifestPath = Path.Combine(originalsCacheDataDir, BackupManifestFileName);
                WriteAllBytesAtomic(
                    manifestPath,
                    Encoding.UTF8.GetBytes(
                        JsonSerializer.Serialize(manifest, DiagnosticJsonOptions)
                    )
                );
            }
        }

        internal static bool TryVerifyBackupManifest(
            string originalsCacheDataDir,
            string cacheDataDir,
            string fileName,
            byte[] backupBytes,
            out string reason,
            string? expectedBuildFingerprint = null
        )
        {
            string manifestPath = Path.Combine(originalsCacheDataDir, BackupManifestFileName);
            if (!File.Exists(manifestPath))
            {
                reason = "Missing backup manifest.json (legacy filename-only backup).";
                return false;
            }

            lock (ManifestFileSync)
            {
                CacheBackupManifest manifest = LoadBackupManifestLocked(originalsCacheDataDir);
                if (!manifest.Entries.TryGetValue(fileName, out CacheBackupEntry? entry))
                {
                    reason = $"Backup manifest has no entry for '{fileName}'.";
                    return false;
                }

                string expectedIdentity = ComputeCacheIdentityHash(cacheDataDir);
                if (
                    !string.Equals(
                        entry.CacheIdentityHash,
                        expectedIdentity,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    reason =
                        $"Backup cache identity '{entry.CacheIdentityHash}' does not match active cache '{expectedIdentity}'.";
                    return false;
                }

                string actualSha = ComputeSha256Hex(backupBytes);
                if (
                    !string.Equals(
                        entry.OriginalSha256,
                        actualSha,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    reason = $"Backup SHA-256 mismatch for '{fileName}'.";
                    return false;
                }

                if (
                    !string.IsNullOrEmpty(expectedBuildFingerprint)
                    && !string.IsNullOrEmpty(entry.BuildFingerprint)
                    && !string.Equals(
                        entry.BuildFingerprint,
                        expectedBuildFingerprint,
                        StringComparison.Ordinal
                    )
                )
                {
                    reason =
                        $"Backup build fingerprint '{entry.BuildFingerprint}' does not match current bundle '{expectedBuildFingerprint}'.";
                    return false;
                }
            }

            reason = string.Empty;
            return true;
        }

        internal static bool TryRestoreVerifiedBackupAtomic(
            string cacheDataDir,
            string originalsCacheDataDir,
            string destPath,
            string fileName,
            int currentDiskSize,
            string backupFile,
            out string backupJs,
            Func<string, bool>? validateBackupJs = null,
            string? expectedBuildFingerprint = null
        )
        {
            backupJs = string.Empty;
            if (!File.Exists(backupFile))
            {
                return false;
            }

            if (!TryReadZstdBundle(backupFile, out byte[] backupBytes, out backupJs))
            {
                return false;
            }

            if (validateBackupJs != null && !validateBackupJs(backupJs))
            {
                return false;
            }

            if (
                !TryVerifyBackupManifest(
                    originalsCacheDataDir,
                    cacheDataDir,
                    fileName,
                    backupBytes,
                    out string reason,
                    expectedBuildFingerprint
                )
            )
            {
                Log.Warning(
                    "Refusing unverified backup restore for {File}: {Reason} Falling back to marker stripping.",
                    fileName,
                    reason
                );
                return false;
            }

            EnsureCacheUnlocked(cacheDataDir, destPath);

            string data1Path = Path.Combine(cacheDataDir, "data_1");
            byte[]? prevTargetBytes = File.Exists(destPath) ? File.ReadAllBytes(destPath) : null;
            byte[]? origData1 = null;
            byte[]? updatedData1 = null;
            bool updateData1 = backupBytes.Length != currentDiskSize && File.Exists(data1Path);
            if (updateData1)
            {
                origData1 = File.ReadAllBytes(data1Path);
                if (
                    !TryComputeUpdatedData1Bytes(
                        origData1,
                        fileName,
                        backupBytes.Length,
                        out updatedData1,
                        expectedCurrentSize: currentDiskSize
                    )
                )
                {
                    Log.Warning(
                        "Could not locate valid data_1 EntryStore record for '{File}' (size {Cur} -> {Next}); refusing backup restore to avoid cache corruption.",
                        fileName,
                        currentDiskSize,
                        backupBytes.Length
                    );
                    return false;
                }
            }

            string bundleTempPath = $"{destPath}.ts.tmp.{Guid.NewGuid():N}";
            string? data1TempPath = updateData1 ? $"{data1Path}.ts.tmp.{Guid.NewGuid():N}" : null;

            try
            {
                WriteFileFlushed(bundleTempPath, backupBytes);
                if (updateData1 && data1TempPath != null && updatedData1 != null)
                {
                    WriteFileFlushed(data1TempPath, updatedData1);
                }

                File.Move(bundleTempPath, destPath, overwrite: true);
                if (new FileInfo(destPath).Length != backupBytes.Length)
                {
                    throw new IOException(
                        $"Restored bundle size verification failed for {fileName}."
                    );
                }

                if (updateData1 && data1TempPath != null && updatedData1 != null)
                {
                    File.Move(data1TempPath, data1Path, overwrite: true);
                    if (new FileInfo(data1Path).Length != updatedData1.Length)
                    {
                        throw new IOException(
                            $"Restored data_1 size verification failed for {fileName}."
                        );
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Atomic backup restore failed for {File}; rolling back.", fileName);
                try
                {
                    if (prevTargetBytes != null)
                    {
                        WriteAllBytesAtomic(destPath, prevTargetBytes);
                    }
                }
                catch { }
                try
                {
                    if (updateData1 && origData1 != null)
                    {
                        WriteAllBytesAtomic(data1Path, origData1);
                    }
                }
                catch { }
                throw;
            }
            finally
            {
                try
                {
                    if (File.Exists(bundleTempPath))
                    {
                        File.Delete(bundleTempPath);
                    }
                }
                catch { }
                try
                {
                    if (data1TempPath != null && File.Exists(data1TempPath))
                    {
                        File.Delete(data1TempPath);
                    }
                }
                catch { }
            }
        }

        internal void RecordAndSavePatchReport(
            string cacheDataDir,
            IReadOnlyList<BundlePatchDiagnostic> entries,
            bool replaceAll = false
        )
        {
            if (entries.Count == 0 && !replaceAll)
            {
                return;
            }

            string cacheIdentity = ComputeCacheIdentityHash(cacheDataDir);
            string reportPath = GetPatchReportPath();

            lock (ManifestFileSync)
            {
                PatchRunReport report = new()
                {
                    TimestampUtc = DateTime.UtcNow,
                    CacheIdentityHash = cacheIdentity,
                    Entries = [],
                };

                if (!replaceAll && File.Exists(reportPath))
                {
                    try
                    {
                        PatchRunReport? existing = JsonSerializer.Deserialize<PatchRunReport>(
                            File.ReadAllText(reportPath, Encoding.UTF8),
                            DiagnosticJsonOptions
                        );
                        if (
                            existing != null
                            && string.Equals(
                                existing.CacheIdentityHash,
                                cacheIdentity,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            report.Entries.AddRange(existing.Entries);
                        }
                    }
                    catch { }
                }

                foreach (BundlePatchDiagnostic item in entries)
                {
                    _ = report.Entries.RemoveAll(e =>
                        string.Equals(e.FileName, item.FileName, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(
                            e.Feature,
                            item.Feature,
                            StringComparison.OrdinalIgnoreCase
                        )
                    );
                    report.Entries.Add(item);
                }

                LastPatchReport = report;
                try
                {
                    WriteAllBytesAtomic(
                        reportPath,
                        Encoding.UTF8.GetBytes(
                            JsonSerializer.Serialize(report, DiagnosticJsonOptions)
                        )
                    );
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Could not persist HTML5 patch diagnostic report.");
                }
            }

            foreach (BundlePatchDiagnostic item in entries)
            {
                if (
                    string.Equals(item.Status, "Failed", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Status, "Skipped", StringComparison.OrdinalIgnoreCase)
                )
                {
                    Log.Warning(
                        "HTML5 patch diagnostic [{Feature}] on {File} ({Kind}, build {Fingerprint}): {Status} - {Reason} (missing: {Missing})",
                        item.Feature,
                        item.FileName,
                        item.BundleKind,
                        item.BuildFingerprint,
                        item.Status,
                        item.Reason ?? "n/a",
                        item.MissingSignatures.Count > 0
                            ? string.Join(", ", item.MissingSignatures)
                            : "none"
                    );
                }
            }
        }

        private static void WritePatchedZstdBundle(
            string cacheDataDir,
            string originalsCacheDataDir,
            string filePath,
            string fileName,
            byte[] origRawBytes,
            int currentDiskSize,
            string patchedJs,
            bool saveBackup = true,
            string patchName = "unknown",
            string? cleanOriginalJsForFingerprint = null
        )
        {
            EnsureCacheUnlocked(cacheDataDir, filePath);

            const int MaxDecompressedBundleBytes = 64 * 1024 * 1024;
            byte[] patchedUtf8 = Encoding.UTF8.GetBytes(patchedJs);
            if (patchedUtf8.Length > MaxDecompressedBundleBytes)
            {
                throw new InvalidDataException(
                    $"Patched bundle '{fileName}' exceeds 64 MiB decompressed limit ({patchedUtf8.Length} bytes)."
                );
            }

            byte[] recompressed = CompressZstdForCache(
                patchedUtf8,
                currentDiskSize,
                out bool exactSizeMatched
            );

            if (recompressed.Length < 4 || !recompressed.AsSpan(0, 4).SequenceEqual(ZstdMagic))
            {
                throw new InvalidDataException($"Invalid Zstd frame generated for {fileName}.");
            }

            string data1Path = Path.Combine(cacheDataDir, "data_1");
            byte[]? prevTargetBytes = File.Exists(filePath) ? File.ReadAllBytes(filePath) : null;
            byte[]? origData1 = null;
            byte[]? updatedData1 = null;
            bool updateData1 =
                (!exactSizeMatched || recompressed.Length != currentDiskSize)
                && File.Exists(data1Path);
            if (updateData1)
            {
                origData1 = File.ReadAllBytes(data1Path);
                if (
                    !TryComputeUpdatedData1Bytes(
                        origData1,
                        fileName,
                        recompressed.Length,
                        out updatedData1,
                        expectedCurrentSize: currentDiskSize
                    )
                )
                {
                    throw new InvalidOperationException(
                        $"Could not locate valid data_1 EntryStore record for '{fileName}' (size {currentDiskSize} -> {recompressed.Length})."
                    );
                }
            }

            if (saveBackup)
            {
                SaveBackupAndManifest(
                    originalsCacheDataDir,
                    cacheDataDir,
                    fileName,
                    origRawBytes,
                    patchName,
                    cleanOriginalJsForFingerprint
                );
            }

            string bundleTempPath = $"{filePath}.ts.tmp.{Guid.NewGuid():N}";
            string? data1TempPath = updateData1 ? $"{data1Path}.ts.tmp.{Guid.NewGuid():N}" : null;

            try
            {
                WriteFileFlushed(bundleTempPath, recompressed);
                if (updateData1 && data1TempPath != null && updatedData1 != null)
                {
                    WriteFileFlushed(data1TempPath, updatedData1);
                }

                File.Move(bundleTempPath, filePath, overwrite: true);
                if (new FileInfo(filePath).Length != recompressed.Length)
                {
                    throw new IOException(
                        $"Patched bundle size verification failed for {fileName}."
                    );
                }

                if (updateData1 && data1TempPath != null && updatedData1 != null)
                {
                    File.Move(data1TempPath, data1Path, overwrite: true);
                    if (new FileInfo(data1Path).Length != updatedData1.Length)
                    {
                        throw new IOException(
                            $"Updated data_1 size verification failed for {fileName}."
                        );
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Atomic bundle write failed for {File}; rolling back.", fileName);
                try
                {
                    if (prevTargetBytes != null)
                    {
                        WriteAllBytesAtomic(filePath, prevTargetBytes);
                    }
                }
                catch { }
                try
                {
                    if (updateData1 && origData1 != null)
                    {
                        WriteAllBytesAtomic(data1Path, origData1);
                    }
                }
                catch { }
                throw;
            }
            finally
            {
                try
                {
                    if (File.Exists(bundleTempPath))
                    {
                        File.Delete(bundleTempPath);
                    }
                }
                catch { }
                try
                {
                    if (data1TempPath != null && File.Exists(data1TempPath))
                    {
                        File.Delete(data1TempPath);
                    }
                }
                catch { }
            }
        }

        private static bool TryResolveProTankiRoot(string cacheRootPath, out string rootDir)
        {
            rootDir = string.Empty;
            if (string.IsNullOrWhiteSpace(cacheRootPath))
            {
                return false;
            }

            string trimmed = cacheRootPath
                .Trim()
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (Directory.Exists(Path.Combine(trimmed, "Cache", "Cache_Data")))
            {
                rootDir = trimmed;
                return true;
            }

            string? parent = Directory.GetParent(trimmed)?.FullName;
            if (
                !string.IsNullOrEmpty(parent)
                && Directory.Exists(Path.Combine(parent, "Cache", "Cache_Data"))
            )
            {
                rootDir = parent;
                return true;
            }

            return false;
        }

        private static byte[] DecompressZstdStream(byte[] compressed)
        {
            const int maxDecompressedBytes = 64 * 1024 * 1024;
            using MemoryStream input = new(compressed);
            using DecompressionStream ds = new(input);
            using MemoryStream output = new();
            byte[] buffer = new byte[81920];
            int totalRead = 0;
            int read;
            while ((read = ds.Read(buffer, 0, buffer.Length)) > 0)
            {
                totalRead += read;
                if (totalRead > maxDecompressedBytes)
                {
                    throw new InvalidDataException(
                        "Zstd decompressed stream exceeds maximum allowed size."
                    );
                }
                output.Write(buffer, 0, read);
            }
            return output.ToArray();
        }

        private static byte[] CompressZstdForCache(
            byte[] uncompressed,
            int targetSize,
            out bool exactSizeMatched
        )
        {
            byte[] compressed;
            using (Compressor compressor = new(3))
            {
                compressed = compressor.Wrap(uncompressed).ToArray();
            }

            if (compressed.Length > targetSize && compressed.Length <= (int)(targetSize * 1.15))
            {
                using Compressor tighter = new(7);
                byte[] candidate = tighter.Wrap(uncompressed).ToArray();
                if (candidate.Length <= targetSize)
                {
                    compressed = candidate;
                }
            }

            if (compressed.Length == targetSize)
            {
                exactSizeMatched = true;
                return compressed;
            }

            if (compressed.Length + 8 <= targetSize)
            {
                int padPayloadLen = targetSize - compressed.Length - 8;
                byte[] padded = new byte[targetSize];
                Buffer.BlockCopy(compressed, 0, padded, 0, compressed.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(
                    padded.AsSpan(compressed.Length, 4),
                    0x184D2A50u
                );
                BinaryPrimitives.WriteUInt32LittleEndian(
                    padded.AsSpan(compressed.Length + 4, 4),
                    (uint)padPayloadLen
                );
                exactSizeMatched = true;
                return padded;
            }

            exactSizeMatched = false;
            return compressed;
        }

        private static bool TryComputeUpdatedData1Bytes(
            byte[] origData,
            string fileName,
            int newSize,
            out byte[] updatedData,
            int expectedCurrentSize = -1
        )
        {
            updatedData = [];
            if (!fileName.StartsWith("f_", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!uint.TryParse(fileName.AsSpan(2), NumberStyles.HexNumber, null, out uint fileNum))
            {
                return false;
            }

            uint targetAddr = 0x80000000u | fileNum;
            const int headerSize = 8192;
            const int blockSize = 256;
            const int entrySize = 96;
            const uint blockFileMagic = 0xC104CAC3u;
            const int allocationMapOffset = 80;

            bool checkAllocationBitmap =
                origData.Length >= headerSize
                && BinaryPrimitives.ReadUInt32LittleEndian(origData.AsSpan(0, 4)) == blockFileMagic
                && BinaryPrimitives.ReadInt32LittleEndian(origData.AsSpan(12, 4)) == blockSize;

            for (int off = headerSize; off + entrySize <= origData.Length; off += blockSize)
            {
                if (checkAllocationBitmap)
                {
                    int blockIdx = (off - headerSize) / blockSize;
                    int mapByteIdx = allocationMapOffset + (blockIdx >> 3);
                    if (
                        mapByteIdx < headerSize
                        && (origData[mapByteIdx] & (1 << (blockIdx & 7))) == 0
                    )
                    {
                        continue;
                    }
                }

                int state = BinaryPrimitives.ReadInt32LittleEndian(origData.AsSpan(off + 20, 4));
                if (state != 0)
                {
                    continue;
                }

                uint existingSelfHash = BinaryPrimitives.ReadUInt32LittleEndian(
                    origData.AsSpan(off + 92, 4)
                );
                if (existingSelfHash != ComputeSuperFastHash(origData.AsSpan(off, 92)))
                {
                    continue;
                }

                for (int stream = 0; stream < 4; stream++)
                {
                    uint addr = BinaryPrimitives.ReadUInt32LittleEndian(
                        origData.AsSpan(off + ((14 + stream) * 4), 4)
                    );
                    if (addr == targetAddr)
                    {
                        if (expectedCurrentSize >= 0)
                        {
                            int existingSize = BinaryPrimitives.ReadInt32LittleEndian(
                                origData.AsSpan(off + ((10 + stream) * 4), 4)
                            );
                            if (existingSize != expectedCurrentSize)
                            {
                                continue;
                            }
                        }

                        updatedData = (byte[])origData.Clone();
                        BinaryPrimitives.WriteInt32LittleEndian(
                            updatedData.AsSpan(off + ((10 + stream) * 4), 4),
                            newSize
                        );
                        uint hash = ComputeSuperFastHash(updatedData.AsSpan(off, 92));
                        BinaryPrimitives.WriteUInt32LittleEndian(
                            updatedData.AsSpan(off + (23 * 4), 4),
                            hash
                        );
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool UpdateData1FileSize(string data1Path, string fileName, int newSize)
        {
            byte[] data = File.ReadAllBytes(data1Path);
            if (TryComputeUpdatedData1Bytes(data, fileName, newSize, out byte[] updatedData))
            {
                WriteAllBytesAtomic(data1Path, updatedData);
                return true;
            }
            return false;
        }

        private static uint ComputeSuperFastHash(ReadOnlySpan<byte> data)
        {
            if (data.Length == 0)
            {
                return 0;
            }

            uint hash = (uint)data.Length;
            int rem = data.Length & 3;
            int len = data.Length >> 2;
            int pos = 0;

            for (; len > 0; len--)
            {
                hash += BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos, 2));
                uint tmp =
                    (uint)(BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos + 2, 2)) << 11)
                    ^ hash;
                hash = (hash << 16) ^ tmp;
                hash += hash >> 11;
                pos += 4;
            }

            switch (rem)
            {
                case 3:
                    hash += BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos, 2));
                    hash ^= hash << 16;
                    hash ^= (uint)(sbyte)data[pos + 2] << 18;
                    hash += hash >> 11;
                    break;
                case 2:
                    hash += BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos, 2));
                    hash ^= hash << 11;
                    hash += hash >> 17;
                    break;
                case 1:
                    hash += (uint)(sbyte)data[pos];
                    hash ^= hash << 10;
                    hash += hash >> 1;
                    break;
            }

            hash ^= hash << 3;
            hash += hash >> 5;
            hash ^= hash << 4;
            hash += hash >> 17;
            hash ^= hash << 25;
            hash += hash >> 6;
            return hash;
        }

        internal static void ClearCodeCacheJs(string rootDir)
        {
            string codeCacheJsDir = Path.Combine(rootDir, "Code Cache", "js");
            if (!Directory.Exists(codeCacheJsDir))
            {
                return;
            }

            foreach (string file in Directory.EnumerateFiles(codeCacheJsDir))
            {
                string name = Path.GetFileName(file);
                if (name.Equals("index", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    File.Delete(file);
                }
                catch { }
            }
        }
    }
}
