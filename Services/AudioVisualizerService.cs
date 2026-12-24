using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PlayerTvPC.Services
{
    /// <summary>
    /// Analizador de espectro real: captura en modo "loopback" lo que suena por la salida de audio
    /// predeterminada de Windows (WASAPI), calcula una FFT y la reparte en bandas logarítmicas
    /// (graves a la izquierda, agudos a la derecha). Sin audio, las barras bajan: no hay simulación.
    /// </summary>
    public class AudioVisualizerService : IDisposable
    {
        private const int FftSize = 2048;
        private const double MinFrequency = 40;
        private const double MaxFrequency = 16000;
        private const double FloorDb = -72;   // por debajo se considera silencio
        private const double CeilingDb = -6;  // nivel que llena la barra

        private readonly double[] _currentHeights;
        private readonly float[] _ring = new float[FftSize];
        private readonly object _ringLock = new();
        private int _ringPos;
        private long _lastAudioTicks;

        private readonly double[] _window = new double[FftSize];
        private readonly Complex[] _fftBuffer = new Complex[FftSize];
        private readonly int[] _bandStart;
        private readonly int[] _bandEnd;

        private Thread? _captureThread;
        private volatile bool _stopRequested;
        private volatile bool _isCapturing;
        private int _sampleRate = 48000;
        private bool _isDisposed;

        /// <summary>true si la captura del audio del sistema está activa.</summary>
        public bool IsCapturing => _isCapturing;

        public AudioVisualizerService(int barCount = 88)
        {
            _currentHeights = new double[barCount];
            _bandStart = new int[barCount];
            _bandEnd = new int[barCount];

            for (int i = 0; i < FftSize; i++)
            {
                _window[i] = 0.5 * (1 - Math.Cos(2 * Math.PI * i / (FftSize - 1))); // ventana de Hann
            }

            _captureThread = new Thread(CaptureLoop) { IsBackground = true, Name = "AudioVisualizerLoopback" };
            _captureThread.Start();
        }

        /// <summary>
        /// Alturas (0..1) de cada barra a partir del audio realmente reproducido.
        /// Con <paramref name="isAudioPlaying"/> en false las barras caen a la base.
        /// </summary>
        public double[] UpdateSpectrum(bool isAudioPlaying)
        {
            int count = _currentHeights.Length;
            bool hasRecentAudio = _isCapturing && Environment.TickCount64 - Interlocked.Read(ref _lastAudioTicks) < 400;

            if (!isAudioPlaying || !hasRecentAudio)
            {
                for (int i = 0; i < count; i++) _currentHeights[i] *= 0.82;
                return _currentHeights;
            }

            // Copiar las últimas FftSize muestras en orden cronológico, con ventana
            lock (_ringLock)
            {
                for (int i = 0; i < FftSize; i++)
                {
                    float s = _ring[(_ringPos + i) % FftSize];
                    _fftBuffer[i] = new Complex(s * _window[i], 0);
                }
            }

            Fft(_fftBuffer);
            EnsureBands();

            for (int b = 0; b < count; b++)
            {
                double peak = 0;
                for (int k = _bandStart[b]; k <= _bandEnd[b]; k++)
                {
                    double mag = _fftBuffer[k].Magnitude;
                    if (mag > peak) peak = mag;
                }

                // Magnitud normalizada → dB → 0..1
                double db = 20 * Math.Log10(peak * 2 / FftSize + 1e-12);
                double target = Math.Clamp((db - FloorDb) / (CeilingDb - FloorDb), 0, 1);

                // Subida rápida y caída suave para que se lea bien a 60 FPS
                double cur = _currentHeights[b];
                _currentHeights[b] = target > cur ? cur + (target - cur) * 0.6 : cur + (target - cur) * 0.18;
            }

            return _currentHeights;
        }

        private int _bandsForRate;

        /// <summary>Reparte los bins de la FFT en bandas logarítmicas según la frecuencia de muestreo real.</summary>
        private void EnsureBands()
        {
            if (_bandsForRate == _sampleRate) return;
            _bandsForRate = _sampleRate;

            int count = _currentHeights.Length;
            double binHz = (double)_sampleRate / FftSize;
            double maxFreq = Math.Min(MaxFrequency, _sampleRate / 2.0 - binHz);
            for (int b = 0; b < count; b++)
            {
                double f0 = MinFrequency * Math.Pow(maxFreq / MinFrequency, (double)b / count);
                double f1 = MinFrequency * Math.Pow(maxFreq / MinFrequency, (double)(b + 1) / count);
                int k0 = Math.Max(1, (int)Math.Floor(f0 / binHz));
                int k1 = Math.Max(k0, (int)Math.Floor(f1 / binHz));
                _bandStart[b] = k0;
                _bandEnd[b] = Math.Min(k1, FftSize / 2 - 1);
            }
        }

        /// <summary>FFT radix-2 iterativa in-place.</summary>
        private static void Fft(Complex[] data)
        {
            int n = data.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) (data[i], data[j]) = (data[j], data[i]);
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = -2 * Math.PI / len;
                var wLen = new Complex(Math.Cos(angle), Math.Sin(angle));
                for (int i = 0; i < n; i += len)
                {
                    var w = Complex.One;
                    for (int k = 0; k < len / 2; k++)
                    {
                        var u = data[i + k];
                        var v = data[i + k + len / 2] * w;
                        data[i + k] = u + v;
                        data[i + k + len / 2] = u - v;
                        w *= wLen;
                    }
                }
            }
        }

        // ------------------------------------------------------------ Captura WASAPI loopback

        private void CaptureLoop()
        {
            // Reintentar si el dispositivo de salida cambia o desaparece (auriculares, HDMI...)
            while (!_stopRequested)
            {
                try
                {
                    RunCaptureSession();
                }
                catch (Exception ex)
                {
                    App.LogInfo("AudioVisualizer", $"Captura de audio interrumpida: {ex.Message}");
                }
                _isCapturing = false;
                for (int i = 0; i < 20 && !_stopRequested; i++) Thread.Sleep(100);
            }
        }

        private void RunCaptureSession()
        {
            IMMDeviceEnumerator? enumerator = null;
            IMMDevice? device = null;
            IAudioClient? client = null;
            IAudioCaptureClient? capture = null;
            IntPtr formatPtr = IntPtr.Zero;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out device));

                var iid = typeof(IAudioClient).GUID;
                Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var clientObj));
                client = (IAudioClient)clientObj;

                Marshal.ThrowExceptionForHR(client.GetMixFormat(out formatPtr));
                var format = ReadFormat(formatPtr);
                _sampleRate = format.SampleRate;

                const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
                Marshal.ThrowExceptionForHR(client.Initialize(0 /* compartido */, AUDCLNT_STREAMFLAGS_LOOPBACK, 2_000_000 /* 200 ms */, 0, formatPtr, IntPtr.Zero));

                var captureIid = typeof(IAudioCaptureClient).GUID;
                Marshal.ThrowExceptionForHR(client.GetService(ref captureIid, out var captureObj));
                capture = (IAudioCaptureClient)captureObj;

                Marshal.ThrowExceptionForHR(client.Start());
                _isCapturing = true;

                while (!_stopRequested)
                {
                    Thread.Sleep(10);
                    Marshal.ThrowExceptionForHR(capture.GetNextPacketSize(out int packetFrames));
                    while (packetFrames > 0 && !_stopRequested)
                    {
                        Marshal.ThrowExceptionForHR(capture.GetBuffer(out IntPtr data, out int frames, out int flags, out _, out _));
                        bool silent = (flags & 0x2 /* AUDCLNT_BUFFERFLAGS_SILENT */) != 0;
                        if (!silent && frames > 0)
                        {
                            AppendFrames(data, frames, format);
                        }
                        Marshal.ThrowExceptionForHR(capture.ReleaseBuffer(frames));
                        Marshal.ThrowExceptionForHR(capture.GetNextPacketSize(out packetFrames));
                    }
                }

                client.Stop();
            }
            finally
            {
                _isCapturing = false;
                if (formatPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(formatPtr);
                ReleaseCom(capture);
                ReleaseCom(client);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        private void AppendFrames(IntPtr data, int frames, MixFormat format)
        {
            int channels = Math.Max(1, format.Channels);
            bool anySignal = false;

            lock (_ringLock)
            {
                for (int f = 0; f < frames; f++)
                {
                    // Mezcla a mono promediando los canales
                    float sum = 0;
                    for (int c = 0; c < channels; c++)
                    {
                        int offset = (f * channels + c) * format.BytesPerSample;
                        sum += format.IsFloat
                            ? BitConverter.Int32BitsToSingle(Marshal.ReadInt32(data, offset))
                            : format.BytesPerSample == 2
                                ? Marshal.ReadInt16(data, offset) / 32768f
                                : Marshal.ReadInt32(data, offset) / 2147483648f;
                    }
                    float mono = sum / channels;
                    if (Math.Abs(mono) > 1e-5f) anySignal = true;

                    _ring[_ringPos] = mono;
                    _ringPos = (_ringPos + 1) % FftSize;
                }
            }

            if (anySignal) Interlocked.Exchange(ref _lastAudioTicks, Environment.TickCount64);
        }

        private readonly record struct MixFormat(int Channels, int SampleRate, int BytesPerSample, bool IsFloat);

        private static MixFormat ReadFormat(IntPtr ptr)
        {
            // WAVEFORMATEX: wFormatTag(2) nChannels(2) nSamplesPerSec(4) nAvgBytesPerSec(4) nBlockAlign(2) wBitsPerSample(2) cbSize(2)
            ushort tag = (ushort)Marshal.ReadInt16(ptr, 0);
            int channels = Marshal.ReadInt16(ptr, 2);
            int rate = Marshal.ReadInt32(ptr, 4);
            int bits = Marshal.ReadInt16(ptr, 14);
            bool isFloat = tag == 3; // WAVE_FORMAT_IEEE_FLOAT

            if (tag == 0xFFFE) // WAVE_FORMAT_EXTENSIBLE: SubFormat en el desplazamiento 24
            {
                var subFormat = Marshal.PtrToStructure<Guid>(ptr + 24);
                isFloat = subFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
            }

            return new MixFormat(channels, rate, Math.Max(2, bits / 8), isFloat);
        }

        private static void ReleaseCom(object? o)
        {
            if (o != null && Marshal.IsComObject(o))
            {
                try { Marshal.ReleaseComObject(o); } catch { }
            }
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;
            _stopRequested = true;
            try { _captureThread?.Join(500); } catch { }
            _captureThread = null;
            GC.SuppressFinalize(this);
        }

        #region Win32 CoreAudio COM Interop
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice device);
            int RegisterEndpointNotificationCallback(IntPtr client);
            int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid id, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
            int OpenPropertyStore(int stgmAccess, out IntPtr properties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            int GetState(out int state);
        }

        [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr audioSessionGuid);
            int GetBufferSize(out int bufferFrames);
            int GetStreamLatency(out long latency);
            int GetCurrentPadding(out int paddingFrames);
            int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
            int GetMixFormat(out IntPtr deviceFormat);
            int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
            int Start();
            int Stop();
            int Reset();
            int SetEventHandle(IntPtr eventHandle);
            int GetService(ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }

        [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            int GetBuffer(out IntPtr data, out int numFramesToRead, out int flags, out long devicePosition, out long qpcPosition);
            int ReleaseBuffer(int numFramesRead);
            int GetNextPacketSize(out int numFramesInNextPacket);
        }
        #endregion
    }
}
