using Serilog;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace TextureSwapper.Services
{
    public readonly record struct DesktopMicPcmFrame(byte[] Buffer, int Length);

    public sealed class DesktopMicDeviceInfo
    {
        public string DeviceId { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
    }

    public sealed class DesktopMicCaptureSession : IDisposable
    {
        private const int DataFlowCapture = 1; // eCapture
        private const int RoleConsole = 0;
        private const int RoleCommunications = 2;
        private const int DeviceStateActive = 1;
        private const int ClsCtxAll = 23;
        private const int ShareModeShared = 0;
        private const int StreamFlagsEventCallback = 0x00040000;
        private const uint BufferFlagSilent = 0x2;
        private const int TargetChunkMs = 20;

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);

            [PreserveSig]
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        }

        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out uint pcDevices);

            [PreserveSig]
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(
                ref Guid iid,
                int dwClsCtx,
                IntPtr pActivationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface
            );

            [PreserveSig]
            int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);

            [PreserveSig]
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        }

        [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig]
            int GetCount(out uint cProps);

            [PreserveSig]
            int GetAt(uint iProp, out PropertyKey pkey);

            [PreserveSig]
            int GetValue(ref PropertyKey key, out PropVariant pv);
        }

        [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig]
            int Initialize(
                int shareMode,
                int streamFlags,
                long hnsBufferDuration,
                long hnsPeriodicity,
                IntPtr pFormat,
                IntPtr audioSessionGuid
            );

            [PreserveSig]
            int GetBufferSize(out uint pNumBufferFrames);

            [PreserveSig]
            int GetStreamLatency(out long phnsLatency);

            [PreserveSig]
            int GetCurrentPadding(out uint pNumPaddingFrames);

            [PreserveSig]
            int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);

            [PreserveSig]
            int GetMixFormat(out IntPtr ppDeviceFormat);

            [PreserveSig]
            int GetDevicePeriod(out long phnsDefault, out long phnsMin);

            [PreserveSig]
            int Start();

            [PreserveSig]
            int Stop();

            [PreserveSig]
            int Reset();

            [PreserveSig]
            int SetEventHandle(IntPtr eventHandle);

            [PreserveSig]
            int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            [PreserveSig]
            int GetBuffer(
                out IntPtr ppData,
                out uint pNumFramesToRead,
                out uint pdwFlags,
                out ulong pu64DevicePosition,
                out ulong pu64QPCPosition
            );

            [PreserveSig]
            int ReleaseBuffer(uint numFramesRead);

            [PreserveSig]
            int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PropVariant
        {
            [FieldOffset(0)]
            public ushort vt;

            [FieldOffset(8)]
            public IntPtr pwszVal;
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant pvar);

        private static readonly PropertyKey PkeyDeviceFriendlyName = new()
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 14,
        };

        private static readonly Guid IidAudioClient = typeof(IAudioClient).GUID;
        private static readonly Guid IidAudioCaptureClient = typeof(IAudioCaptureClient).GUID;

        private readonly Channel<DesktopMicPcmFrame> _channel = Channel.CreateBounded<DesktopMicPcmFrame>(
            new BoundedChannelOptions(16)
            {
                SingleReader = true,
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.DropOldest,
            },
            static dropped =>
            {
                if (dropped.Buffer != null)
                {
                    ArrayPool<byte>.Shared.Return(dropped.Buffer);
                }
            }
        );

        private readonly Lock _stateLock = new();
        private readonly AutoResetEvent _dataEvent = new(false);
        private readonly ManualResetEventSlim _stopEvent = new(false);
        private Thread? _pumpThread;
        private volatile bool _disposed;
        private readonly string? _deviceId;
        private readonly TaskCompletionSource<(bool Ok, int SampleRate, string? DeviceName, string? Error)> _ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int SampleRate { get; private set; } = 48000;
        public int Channels => 1;
        public string DeviceName { get; private set; } = string.Empty;
        public ChannelReader<DesktopMicPcmFrame> Reader => _channel.Reader;

        private DesktopMicCaptureSession(string? deviceId)
        {
            _deviceId = deviceId;
        }

        public static List<DesktopMicDeviceInfo> ListInputDevices()
        {
            List<DesktopMicDeviceInfo> result = [];
            try
            {
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                int hr = enumerator.EnumAudioEndpoints(
                    DataFlowCapture,
                    DeviceStateActive,
                    out IMMDeviceCollection? collection
                );
                if (hr != 0 || collection == null)
                {
                    return result;
                }

                _ = collection.GetCount(out uint count);
                for (uint i = 0; i < count; i++)
                {
                    if (collection.Item(i, out IMMDevice? dev) != 0 || dev == null)
                    {
                        continue;
                    }

                    try
                    {
                        if (dev.GetId(out string id) != 0 || string.IsNullOrWhiteSpace(id))
                        {
                            continue;
                        }

                        string label = TryGetFriendlyName(dev) ?? $"Microphone {i + 1}";
                        result.Add(
                            new DesktopMicDeviceInfo
                            {
                                DeviceId = id,
                                Label = label,
                            }
                        );
                    }
                    finally
                    {
                        _ = Marshal.ReleaseComObject(dev);
                    }
                }

                _ = Marshal.ReleaseComObject(collection);
                _ = Marshal.ReleaseComObject(enumerator);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to enumerate WASAPI microphone devices.");
            }
            return result;
        }

        private static string? TryGetFriendlyName(IMMDevice dev)
        {
            try
            {
                if (dev.OpenPropertyStore(0, out IPropertyStore? store) != 0 || store == null)
                {
                    return null;
                }

                try
                {
                    PropertyKey key = PkeyDeviceFriendlyName;
                    if (store.GetValue(ref key, out PropVariant pv) == 0)
                    {
                        try
                        {
                            if (pv.vt == 31 && pv.pwszVal != IntPtr.Zero) // VT_LPWSTR
                            {
                                return Marshal.PtrToStringUni(pv.pwszVal)?.Trim();
                            }
                        }
                        finally
                        {
                            _ = PropVariantClear(ref pv);
                        }
                    }
                }
                finally
                {
                    _ = Marshal.ReleaseComObject(store);
                }
            }
            catch { }
            return null;
        }

        public static bool TryOpen(
            string? deviceId,
            out DesktopMicCaptureSession? session,
            out string? error
        )
        {
            session = null;
            error = null;

            DesktopMicCaptureSession candidate = new(
                string.IsNullOrWhiteSpace(deviceId) ? null : deviceId.Trim()
            );
            candidate._pumpThread = new Thread(candidate.CaptureThreadMain)
            {
                IsBackground = true,
                Name = "TS-WasapiMicPump",
                Priority = ThreadPriority.AboveNormal,
            };
            candidate._pumpThread.SetApartmentState(ApartmentState.MTA);
            candidate._pumpThread.Start();

            if (!candidate._ready.Task.Wait(3000))
            {
                candidate.Dispose();
                error = "Timed out opening Windows WASAPI microphone.";
                return false;
            }

            (bool ok, int sampleRate, string? deviceName, string? err) = candidate._ready.Task.Result;
            if (!ok)
            {
                candidate.Dispose();
                error = err ?? "Failed to open Windows WASAPI microphone.";
                return false;
            }

            candidate.SampleRate = sampleRate;
            candidate.DeviceName = deviceName ?? string.Empty;
            session = candidate;
            return true;
        }

        private void CaptureThreadMain()
        {
            IMMDeviceEnumerator? enumerator = null;
            IMMDevice? device = null;
            IAudioClient? client = null;
            IAudioCaptureClient? capture = null;
            IntPtr fmtPtr = IntPtr.Zero;
            bool started = false;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                int hr = -1;

                if (!string.IsNullOrWhiteSpace(_deviceId))
                {
                    hr = enumerator.GetDevice(_deviceId, out device);
                    if (hr != 0 || device == null)
                    {
                        device = null;
                        hr = -1;
                    }
                }

                if (device == null)
                {
                    hr = enumerator.GetDefaultAudioEndpoint(
                        DataFlowCapture,
                        RoleCommunications,
                        out device
                    );
                    if (hr != 0 || device == null)
                    {
                        hr = enumerator.GetDefaultAudioEndpoint(
                            DataFlowCapture,
                            RoleConsole,
                            out device
                        );
                    }
                }

                if (hr != 0 || device == null)
                {
                    _ = _ready.TrySetResult((false, 0, null, "No active Windows microphone found."));
                    return;
                }

                Guid iidClient = IidAudioClient;
                hr = device.Activate(ref iidClient, ClsCtxAll, IntPtr.Zero, out object clientObj);
                if (hr != 0 || clientObj == null)
                {
                    _ = _ready.TrySetResult(
                        (false, 0, null, $"Failed to activate WASAPI audio client (0x{hr:X8}).")
                    );
                    return;
                }
                client = (IAudioClient)clientObj;

                hr = client.GetMixFormat(out fmtPtr);
                if (hr != 0 || fmtPtr == IntPtr.Zero)
                {
                    _ = _ready.TrySetResult(
                        (false, 0, null, $"Failed to read WASAPI mix format (0x{hr:X8}).")
                    );
                    return;
                }

                ushort formatTag = (ushort)Marshal.ReadInt16(fmtPtr, 0);
                ushort channels = (ushort)Marshal.ReadInt16(fmtPtr, 2);
                int sampleRate = Marshal.ReadInt32(fmtPtr, 4);
                ushort bitsPerSample = (ushort)Marshal.ReadInt16(fmtPtr, 14);
                ushort cbSize = (ushort)Marshal.ReadInt16(fmtPtr, 16);
                int subFormatTag = cbSize >= 22 ? Marshal.ReadInt32(fmtPtr, 24) : 0;
                bool isFloat =
                    bitsPerSample == 32 && (formatTag == 3 || subFormatTag == 3);
                bool isPcm16 =
                    bitsPerSample == 16 && (formatTag == 1 || subFormatTag == 1);
                bool isPcm32 =
                    bitsPerSample == 32 && (formatTag == 1 || subFormatTag == 1);

                if (channels == 0 || sampleRate <= 0 || (!isFloat && !isPcm16 && !isPcm32))
                {
                    _ = _ready.TrySetResult(
                        (
                            false,
                            0,
                            null,
                            $"Unsupported WASAPI format (tag=0x{formatTag:X}, ch={channels}, sr={sampleRate}, bits={bitsPerSample})."
                        )
                    );
                    return;
                }

                string? friendly = TryGetFriendlyName(device);
                hr = client.Initialize(
                    ShareModeShared,
                    StreamFlagsEventCallback,
                    2_000_000, // 200 ms shared buffer
                    0,
                    fmtPtr,
                    IntPtr.Zero
                );
                bool eventDriven = true;
                if (hr != 0)
                {
                    // Fallback to polling mode if event callback isn't supported by driver
                    eventDriven = false;
                    hr = client.Initialize(ShareModeShared, 0, 2_000_000, 0, fmtPtr, IntPtr.Zero);
                }

                if (hr != 0)
                {
                    _ = _ready.TrySetResult(
                        (false, 0, null, $"WASAPI Initialize failed (0x{hr:X8}).")
                    );
                    return;
                }

                if (eventDriven)
                {
                    hr = client.SetEventHandle(_dataEvent.SafeWaitHandle.DangerousGetHandle());
                    if (hr != 0)
                    {
                        eventDriven = false;
                    }
                }

                Guid iidCap = IidAudioCaptureClient;
                hr = client.GetService(ref iidCap, out object capObj);
                if (hr != 0 || capObj == null)
                {
                    _ = _ready.TrySetResult(
                        (false, 0, null, $"WASAPI GetService failed (0x{hr:X8}).")
                    );
                    return;
                }
                capture = (IAudioCaptureClient)capObj;

                hr = client.Start();
                if (hr != 0)
                {
                    _ = _ready.TrySetResult((false, 0, null, $"WASAPI Start failed (0x{hr:X8})."));
                    return;
                }
                started = true;

                Log.Information(
                    "WASAPI mic opened: '{Name}' rate={Rate}Hz ch={Ch} bits={Bits} float={IsFloat} event={Event}",
                    friendly ?? "default",
                    sampleRate,
                    channels,
                    bitsPerSample,
                    isFloat,
                    eventDriven
                );
                _ = _ready.TrySetResult((true, sampleRate, friendly, null));

                int chunkSamples = Math.Max(160, sampleRate * TargetChunkMs / 1000);
                int chunkBytes = chunkSamples * 2;
                byte[] outChunk = new byte[chunkBytes];
                int outPos = 0;
                int chunkCount = 0;
                int maxPeak = 0;
                float[]? fBuf = null;
                short[]? s16Buf = null;
                int[]? s32Buf = null;
                // 1-pole DC blocker state (removes cheap USB/laptop mic DC bias)
                float dcPrevX = 0f;
                float dcPrevY = 0f;
                WaitHandle[] waits = [_dataEvent, _stopEvent.WaitHandle];

                while (!_disposed)
                {
                    if (eventDriven)
                    {
                        int sig = WaitHandle.WaitAny(waits, 100);
                        if (sig == 1 || _disposed)
                        {
                            break;
                        }
                    }
                    else
                    {
                        if (_stopEvent.Wait(15) || _disposed)
                        {
                            break;
                        }
                    }

                    if (capture.GetNextPacketSize(out uint packetFrames) != 0)
                    {
                        continue;
                    }

                    while (packetFrames > 0 && !_disposed)
                    {
                        if (
                            capture.GetBuffer(
                                out IntPtr dataPtr,
                                out uint framesRead,
                                out uint flags,
                                out _,
                                out _
                            ) != 0
                        )
                        {
                            break;
                        }

                        try
                        {
                            bool isSilent = (flags & BufferFlagSilent) != 0 || dataPtr == IntPtr.Zero;
                            int frameCount = (int)framesRead;
                            int totalSamples = frameCount * channels;

                            if (!isSilent && totalSamples > 0)
                            {
                                if (isFloat)
                                {
                                    if (fBuf == null || fBuf.Length < totalSamples)
                                    {
                                        fBuf = new float[totalSamples];
                                    }
                                    Marshal.Copy(dataPtr, fBuf, 0, totalSamples);
                                }
                                else if (isPcm16)
                                {
                                    if (s16Buf == null || s16Buf.Length < totalSamples)
                                    {
                                        s16Buf = new short[totalSamples];
                                    }
                                    Marshal.Copy(dataPtr, s16Buf, 0, totalSamples);
                                }
                                else if (isPcm32)
                                {
                                    if (s32Buf == null || s32Buf.Length < totalSamples)
                                    {
                                        s32Buf = new int[totalSamples];
                                    }
                                    Marshal.Copy(dataPtr, s32Buf, 0, totalSamples);
                                }
                            }

                            for (int f = 0; f < frameCount; f++)
                            {
                                float sampleF;
                                if (isSilent)
                                {
                                    sampleF = 0f;
                                }
                                else if (isFloat && fBuf != null)
                                {
                                    float acc = 0f;
                                    int baseIdx = f * channels;
                                    for (int c = 0; c < channels; c++)
                                    {
                                        acc += fBuf[baseIdx + c];
                                    }
                                    sampleF = acc / channels;
                                }
                                else if (isPcm16 && s16Buf != null)
                                {
                                    int acc = 0;
                                    int baseIdx = f * channels;
                                    for (int c = 0; c < channels; c++)
                                    {
                                        acc += s16Buf[baseIdx + c];
                                    }
                                    sampleF = (acc / (float)channels) / 32768f;
                                }
                                else if (isPcm32 && s32Buf != null)
                                {
                                    double acc = 0;
                                    int baseIdx = f * channels;
                                    for (int c = 0; c < channels; c++)
                                    {
                                        acc += s32Buf[baseIdx + c];
                                    }
                                    sampleF = (float)(acc / channels / 2147483648.0);
                                }
                                else
                                {
                                    sampleF = 0f;
                                }

                                // 1-pole DC blocker
                                float dcOut = sampleF - dcPrevX + 0.995f * dcPrevY;
                                dcPrevX = sampleF;
                                dcPrevY = dcOut;
                                if (!float.IsFinite(dcOut))
                                {
                                    dcPrevX = 0f;
                                    dcPrevY = 0f;
                                    dcOut = 0f;
                                }

                                float clamped = Math.Clamp(dcOut, -1f, 1f);
                                short mono = (short)Math.Round(clamped * 32767f);

                                int amp = Math.Abs((int)mono);
                                if (amp > maxPeak)
                                {
                                    maxPeak = amp;
                                }

                                outChunk[outPos++] = (byte)(mono & 0xFF);
                                outChunk[outPos++] = (byte)((mono >> 8) & 0xFF);

                                if (outPos >= chunkBytes)
                                {
                                    byte[] pooled = ArrayPool<byte>.Shared.Rent(chunkBytes);
                                    Buffer.BlockCopy(outChunk, 0, pooled, 0, chunkBytes);
                                    if (!_channel.Writer.TryWrite(new DesktopMicPcmFrame(pooled, chunkBytes)))
                                    {
                                        ArrayPool<byte>.Shared.Return(pooled);
                                    }
                                    outPos = 0;
                                    chunkCount++;
                                    if (chunkCount == 1 || chunkCount % 250 == 0)
                                    {
                                        Log.Information(
                                            "WASAPI mic PCM active: chunks={Chunks}, bytes={Bytes}, peak={Peak}/32768",
                                            chunkCount,
                                            chunkBytes,
                                            maxPeak
                                        );
                                        maxPeak = 0;
                                    }
                                }
                            }
                        }
                        finally
                        {
                            _ = capture.ReleaseBuffer(framesRead);
                        }

                        if (capture.GetNextPacketSize(out packetFrames) != 0)
                        {
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "WASAPI mic capture error.");
                _ = _ready.TrySetResult((false, 0, null, ex.Message));
            }
            finally
            {
                _ = _channel.Writer.TryComplete();
                if (started && client != null)
                {
                    try
                    {
                        _ = client.Stop();
                    }
                    catch { }
                }
                if (fmtPtr != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(fmtPtr);
                }
                if (capture != null)
                {
                    _ = Marshal.ReleaseComObject(capture);
                }
                if (client != null)
                {
                    _ = Marshal.ReleaseComObject(client);
                }
                if (device != null)
                {
                    _ = Marshal.ReleaseComObject(device);
                }
                if (enumerator != null)
                {
                    _ = Marshal.ReleaseComObject(enumerator);
                }
            }
        }

        public void Dispose()
        {
            lock (_stateLock)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
            }

            _stopEvent.Set();
            _ = _channel.Writer.TryComplete();

            try
            {
                _ = (_pumpThread?.Join(800));
            }
            catch { }

            while (_channel.Reader.TryRead(out DesktopMicPcmFrame leftover))
            {
                if (leftover.Buffer != null)
                {
                    ArrayPool<byte>.Shared.Return(leftover.Buffer);
                }
            }

            _dataEvent.Dispose();
            _stopEvent.Dispose();
        }
    }
}
