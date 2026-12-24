using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public static class VideoThumbnailService
    {
        // Capacidad acotada a 250 miniaturas activas en memoria RAM con desalojo automático LRU
        private static readonly Common.LruCache<string, ImageSource?> _memoryCache = new(250, StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, bool> _pendingLoads = new(StringComparer.OrdinalIgnoreCase);
        private static readonly SemaphoreSlim _throttler = new(4, 4);
        private static readonly string _thumbCacheDir;
        private static readonly BitmapSource[] _staticPlaceholders;

        [ComImport]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage([In, MarshalAs(UnmanagedType.Struct)] SIZE size, [In] int flags, [Out] out IntPtr phbm);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;
            public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private static readonly Guid IShellItemImageFactoryGuid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
        private const int SIIGBF_BIGGERSIZEOK = 0x00000001;

        // 10 paletas cinematográficas ricas para portadas instantáneas
        private static readonly (Color c1, Color c2, Color accent, string tag)[] CinematicPalettes = new[]
        {
            (Color.FromRgb(22, 10, 42), Color.FromRgb(8, 5, 18), Color.FromRgb(147, 51, 234), "NEON"),
            (Color.FromRgb(38, 12, 18), Color.FromRgb(14, 5, 8), Color.FromRgb(239, 68, 68), "ACTION"),
            (Color.FromRgb(8, 28, 36), Color.FromRgb(4, 14, 18), Color.FromRgb(6, 182, 212), "SCIFI"),
            (Color.FromRgb(10, 32, 24), Color.FromRgb(4, 16, 12), Color.FromRgb(16, 185, 129), "THRILLER"),
            (Color.FromRgb(42, 24, 8), Color.FromRgb(18, 10, 4), Color.FromRgb(245, 158, 11), "DRAMA"),
            (Color.FromRgb(14, 22, 46), Color.FromRgb(6, 10, 24), Color.FromRgb(59, 130, 246), "ADVENTURE"),
            (Color.FromRgb(36, 10, 36), Color.FromRgb(16, 4, 18), Color.FromRgb(217, 70, 239), "FANTASY"),
            (Color.FromRgb(24, 24, 28), Color.FromRgb(10, 10, 12), Color.FromRgb(156, 163, 175), "CLASSIC"),
            (Color.FromRgb(32, 18, 10), Color.FromRgb(14, 8, 4), Color.FromRgb(251, 113, 133), "ROMANCE"),
            (Color.FromRgb(12, 30, 38), Color.FromRgb(6, 16, 22), Color.FromRgb(20, 184, 166), "DOCS")
        };

        static VideoThumbnailService()
        {
            try
            {
                _thumbCacheDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PlayerTvPC",
                    "cache",
                    "videothumbs"
                );
                if (!Directory.Exists(_thumbCacheDir))
                {
                    Directory.CreateDirectory(_thumbCacheDir);
                }
            }
            catch
            {
                _thumbCacheDir = Path.GetTempPath();
            }

            // Pre-generar placeholders congelados en memoria (0 ms de coste durante navegación de listas)
            _staticPlaceholders = new BitmapSource[CinematicPalettes.Length];
            for (int i = 0; i < CinematicPalettes.Length; i++)
            {
                _staticPlaceholders[i] = CreateStaticFrozenPlaceholder(i, 320, 180);
            }
        }

        private static BitmapSource CreateStaticFrozenPlaceholder(int paletteIndex, int width, int height)
        {
            try
            {
                var palette = CinematicPalettes[paletteIndex % CinematicPalettes.Length];
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    var bg = new LinearGradientBrush(
                        palette.c1,
                        palette.c2,
                        new Point(0, 0),
                        new Point(1, 1));
                    dc.DrawRectangle(bg, null, new Rect(0, 0, width, height));

                    var sheenBrush = new LinearGradientBrush(
                        Color.FromArgb(35, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255),
                        new Point(0, 0),
                        new Point(0, 0.5));
                    dc.DrawRectangle(sheenBrush, null, new Rect(0, 0, width, height * 0.5));

                    var accentGlow = new RadialGradientBrush(
                        Color.FromArgb(40, palette.accent.R, palette.accent.G, palette.accent.B),
                        Color.FromArgb(0, 0, 0, 0))
                    {
                        Center = new Point(0.5, 0.5),
                        RadiusX = 0.5,
                        RadiusY = 0.5
                    };
                    dc.DrawRectangle(accentGlow, null, new Rect(0, 0, width, height));

                    var typeface = new Typeface(new FontFamily("Segoe UI Emoji, Segoe UI Symbol, Arial"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                    var ftIcon = new FormattedText(
                        "▶",
                        System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        28,
                        new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)),
                        1.0);
                    dc.DrawText(ftIcon, new Point((width - ftIcon.Width) / 2.0, (height - ftIcon.Height) / 2.0));
                }

                var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                return rtb;
            }
            catch
            {
                var fallback = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, null, new byte[] { 24, 24, 24, 0 }, 4);
                fallback.Freeze();
                return fallback;
            }
        }

        /// <summary>
        /// Obtiene de forma instantánea y en nanosegundos la miniatura (0 ms, sin I/O en UI thread).
        /// </summary>
        public static ImageSource GetImmediateThumbnail(VideoItem item, int width = 320, int height = 180)
        {
            if (item == null) return _staticPlaceholders[0];

            string key = string.IsNullOrWhiteSpace(item.VideoUrl) ? item.Id : item.VideoUrl;

            // 1. Memoria RAM inmediata (0 ms)
            if (_memoryCache.TryGet(key, out var cached) && cached != null)
            {
                return cached;
            }

            // 2. Retorno instantáneo de placeholder congelado pre-renderizado (0.0001 ms, 0 I/O de disco)
            int paletteIndex = Math.Abs((item.Title ?? "V").GetHashCode()) % _staticPlaceholders.Length;
            return _staticPlaceholders[paletteIndex];
        }

        /// <summary>
        /// Encola la extracción o carga en disco del fotograma real en hilos secundarios.
        /// </summary>
        public static void QueueThumbnailLoad(VideoItem item, Action<ImageSource> onLoaded)
        {
            if (item == null) return;
            string key = string.IsNullOrWhiteSpace(item.VideoUrl) ? item.Id : item.VideoUrl;
            if (string.IsNullOrWhiteSpace(key)) return;

            // Evitar extracciones duplicadas si ya está en curso
            if (!_pendingLoads.TryAdd(key, true)) return;

            string diskCachePath = GetDiskCachePath(key);

            Task.Run(async () =>
            {
                await _throttler.WaitAsync();
                try
                {
                    bool isLocal = item.IsLocalFile || File.Exists(item.VideoUrl);

                    // 0. Escena de la película ya tomada antes
                    string scenePath = GetDiskCachePath(key + SceneSuffix);
                    if (isLocal && File.Exists(scenePath))
                    {
                        var sceneBmp = LoadBitmapFromDisk(scenePath, ThumbDecodeWidth);
                        if (sceneBmp != null)
                        {
                            _memoryCache.Set(key, sceneBmp);
                            Application.Current?.Dispatcher?.InvokeAsync(() => onLoaded(sceneBmp));
                            return;
                        }
                    }

                    // 1. Revisar si ya existe en disco
                    if (File.Exists(diskCachePath))
                    {
                        var diskBmp = LoadBitmapFromDisk(diskCachePath, ThumbDecodeWidth);
                        if (diskBmp != null)
                        {
                            diskBmp.Freeze();
                            _memoryCache.Set(key, diskBmp);
                            Application.Current?.Dispatcher?.InvokeAsync(() => onLoaded(diskBmp));
                            // Una carátula real se respeta; un fotograma inicial se cambia por una escena
                            if (isLocal && FindAdjacentCoverImage(item.VideoUrl, 32) == null) QueueSceneUpgrade(item, key, onLoaded);
                            return;
                        }
                    }

                    // 2. Si es archivo local, buscar carátula adyacente o extraer con Windows Shell
                    if (item.IsLocalFile || File.Exists(item.VideoUrl))
                    {
                        // Carátula local adyacente (.jpg, .png, etc.)
                        var adjacent = FindAdjacentCoverImage(item.VideoUrl, 320);
                        if (adjacent != null)
                        {
                            SaveBitmapToDisk(adjacent, diskCachePath);
                            adjacent.Freeze();
                            _memoryCache.Set(key, adjacent);
                            Application.Current?.Dispatcher?.InvokeAsync(() => onLoaded(adjacent));
                            return;
                        }

                        // Extracción de fotograma real con Windows Shell
                        var shellThumb = ExtractWindowsVideoThumbnail(item.VideoUrl, 320, 180);
                        if (shellThumb != null)
                        {
                            SaveBitmapToDisk(shellThumb, diskCachePath);
                            shellThumb.Freeze();
                            _memoryCache.Set(key, shellThumb);
                            Application.Current?.Dispatcher?.InvokeAsync(() => onLoaded(shellThumb));
                            QueueSceneUpgrade(item, key, onLoaded);
                            return;
                        }
                        QueueSceneUpgrade(item, key, onLoaded);
                    }
                    else
                    {
                        // Se descarga completa antes de decodificar: una imagen aún descargándose no se puede congelar
                        foreach (var url in WebThumbnailCandidates(item.ThumbnailUrl, item.VideoUrl))
                        {
                            try
                            {
                                var data = await _webClient.GetByteArrayAsync(url);
                                File.WriteAllBytes(diskCachePath, data);
                                var bmp = LoadBitmapFromDisk(diskCachePath, ThumbDecodeWidth);
                                if (bmp == null) continue;

                                _memoryCache.Set(key, bmp);
                                Application.Current?.Dispatcher?.InvokeAsync(() => onLoaded(bmp));
                                return;
                            }
                            catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException or UriFormatException)
                            {
                                // Se prueba la siguiente imagen
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    _throttler.Release();
                    _pendingLoads.TryRemove(key, out _);
                }
            });
        }

        // --- Escena de la película (en vez de los logos de los primeros segundos) ---
        private const int ThumbDecodeWidth = 480;
        private const string SceneSuffix = "#scene";
        private const string NoSceneMarkerSuffix = ".none";
        private const int SceneSkipFrames = 5;
        private const int SceneMaxFrames = 120;
        private const double SceneMinBrightness = 25;
        private static readonly int[] SceneStartSeconds = { 300, 60 };
        private static readonly TimeSpan SceneTimeout = TimeSpan.FromSeconds(20);

        // Una película a la vez: abrir muchas juntas saturaría el disco o la red
        private static readonly SemaphoreSlim _sceneGate = new(1, 1);
        private static readonly ConcurrentDictionary<string, bool> _pendingScenes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Lazy<LibVLCSharp.Shared.LibVLC> _sceneVlc = new(() =>
            new LibVLCSharp.Shared.LibVLC("--no-audio", "--no-video-title-show", "--no-sub-autodetect-file", "--no-stats", "--quiet"));

        private static void QueueSceneUpgrade(VideoItem item, string key, Action<ImageSource> onLoaded)
        {
            string scenePath = GetDiskCachePath(key + SceneSuffix);
            if (File.Exists(scenePath + NoSceneMarkerSuffix)) return;
            if (!_pendingScenes.TryAdd(key, true)) return;

            _ = Task.Run(async () =>
            {
                await _sceneGate.WaitAsync();
                try
                {
                    BitmapSource? scene = null;
                    string tempPath = scenePath + ".tmp";
                    foreach (int seconds in SceneStartSeconds)
                    {
                        if (await CaptureInChildProcessAsync(item.VideoUrl, seconds, tempPath))
                        {
                            scene = LoadBitmapFromDisk(tempPath, ThumbDecodeWidth);
                            if (scene != null)
                            {
                                File.Move(tempPath, scenePath, true);
                                break;
                            }
                        }
                    }

                    if (scene == null)
                    {
                        // Sin escena (vídeo muy corto o dañado): no se reintenta en cada arranque
                        File.WriteAllBytes(scenePath + NoSceneMarkerSuffix, Array.Empty<byte>());
                        return;
                    }

                    _memoryCache.Set(key, scene);
                    Application.Current?.Dispatcher?.InvokeAsync(() => onLoaded(scene));
                }
                catch (Exception ex)
                {
                    App.LogCrash("VideoThumbnailService.Scene", ex);
                }
                finally
                {
                    _sceneGate.Release();
                    _pendingScenes.TryRemove(key, out _);
                }
            });
        }

        /// <summary>
        /// La captura usa memoria nativa de LibVLC: se hace en otro proceso de la propia app,
        /// para que un archivo problemático nunca pueda cerrar el reproductor.
        /// </summary>
        private static async Task<bool> CaptureInChildProcessAsync(string videoPath, int seconds, string outputPath)
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;

            var info = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add(App.CaptureFrameArgument);
            info.ArgumentList.Add(videoPath);
            info.ArgumentList.Add(seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            info.ArgumentList.Add(outputPath);

            using var process = System.Diagnostics.Process.Start(info);
            if (process == null) return false;

            using var timeout = new CancellationTokenSource(SceneTimeout + TimeSpan.FromSeconds(15));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch (InvalidOperationException) { }
                return false;
            }
            return process.ExitCode == 0 && File.Exists(outputPath);
        }

        /// <summary>Entrada del proceso de captura; devuelve el código de salida.</summary>
        public static int CaptureFrameToFile(string videoPath, int seconds, string outputPath)
        {
            var frame = Task.Run(() => CaptureFrameAsync(videoPath, seconds)).GetAwaiter().GetResult();
            if (frame == null) return 1;
            SaveBitmapToDisk(frame, outputPath);
            return File.Exists(outputPath) ? 0 : 1;
        }

        /// <summary>Decodifica el vídeo sin mostrarlo ni sonar y copia un fotograma con imagen, evitando negros.</summary>
        private static async Task<BitmapSource?> CaptureFrameAsync(string path, int startSeconds)
        {
            var done = new TaskCompletionSource<BitmapSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
            IntPtr buffer = IntPtr.Zero;
            uint width = 0, height = 0, pitch = 0;
            int frames = 0;

            LibVLCSharp.Shared.MediaPlayer.LibVLCVideoFormatCb format = (ref IntPtr opaque, IntPtr chroma, ref uint w, ref uint h, ref uint pitches, ref uint lines) =>
            {
                Marshal.Copy(new[] { (byte)'R', (byte)'V', (byte)'3', (byte)'2' }, 0, chroma, 4);
                if (w == 0 || h == 0) return 0;

                // Conserva la proporción de la película
                h = (uint)Math.Max(2, Math.Round(h * (double)ThumbDecodeWidth / w)) & ~1u;
                w = ThumbDecodeWidth;
                // VLC puede escribir más allá del alto visible: filas alineadas y memoria de sobra
                pitches = (w * 4 + 63) & ~63u;
                lines = (h + 31) & ~31u;
                width = w;
                height = h;
                pitch = pitches;
                if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal((int)(pitches * (lines + 32)));
                return 1;
            };
            LibVLCSharp.Shared.MediaPlayer.LibVLCVideoLockCb lockFrame = (opaque, planes) =>
            {
                Marshal.WriteIntPtr(planes, buffer);
                return IntPtr.Zero;
            };
            LibVLCSharp.Shared.MediaPlayer.LibVLCVideoDisplayCb display = (opaque, picture) =>
            {
                if (done.Task.IsCompleted || ++frames <= SceneSkipFrames) return;

                int stride = (int)pitch;
                var pixels = new byte[stride * (int)height];
                Marshal.Copy(buffer, pixels, 0, pixels.Length);
                if (frames < SceneMaxFrames && AverageBrightness(pixels) < SceneMinBrightness) return;

                var bmp = BitmapSource.Create((int)width, (int)height, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
                bmp.Freeze();
                done.TrySetResult(bmp);
            };

            using var media = new LibVLCSharp.Shared.Media(_sceneVlc.Value, path, LibVLCSharp.Shared.FromType.FromPath);
            media.AddOption($":start-time={startSeconds}");
            media.AddOption(":no-audio");

            var player = new LibVLCSharp.Shared.MediaPlayer(_sceneVlc.Value);
            try
            {
                player.SetVideoFormatCallbacks(format, null);
                player.SetVideoCallbacks(lockFrame, null, display);
                player.EndReached += (_, _) => done.TrySetResult(null);
                player.EncounteredError += (_, _) => done.TrySetResult(null);
                player.Play(media);

                var finished = await Task.WhenAny(done.Task, Task.Delay(SceneTimeout));
                return finished == done.Task ? await done.Task : null;
            }
            finally
            {
                player.Stop();
                player.Dispose();
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                GC.KeepAlive(format);
                GC.KeepAlive(lockFrame);
                GC.KeepAlive(display);
            }
        }

        internal static double AverageBrightness(byte[] bgrx)
        {
            if (bgrx.Length < 4) return 0;
            long total = 0;
            int samples = 0;
            for (int i = 0; i + 2 < bgrx.Length; i += 64)
            {
                total += (bgrx[i] * 114 + bgrx[i + 1] * 587 + bgrx[i + 2] * 299) / 1000;
                samples++;
            }
            return (double)total / samples;
        }

        private static readonly System.Net.Http.HttpClient _webClient = CreateWebClient();

        private static System.Net.Http.HttpClient CreateWebClient()
        {
            var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120.0.0.0 Safari/537.36");
            return client;
        }

        /// <summary>Imágenes a probar en orden: la guardada y, en YouTube, la que existe para todo vídeo aunque no tenga alta resolución.</summary>
        internal static List<string> WebThumbnailCandidates(string? thumbnailUrl, string? videoUrl)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(thumbnailUrl) &&
                !thumbnailUrl.Contains("photo-1574375927938-d5a98e8ffe85", StringComparison.OrdinalIgnoreCase) &&
                (thumbnailUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                 thumbnailUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                candidates.Add(thumbnailUrl);
            }

            var youTube = System.Text.RegularExpressions.Regex.Match(videoUrl ?? string.Empty,
                @"(?:youtu\.be/|youtube\.com/(?:watch\?(?:.*&)?v=|shorts/|embed/|live/))([\w-]{11})",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (youTube.Success)
            {
                candidates.Add($"https://i.ytimg.com/vi/{youTube.Groups[1].Value}/hqdefault.jpg");
            }
            return candidates;
        }

        private static string GetDeterministicHash(string input)
        {
            return Common.HashHelper.GetDeterministicHash(input);
        }

        private static string GetDiskCachePath(string key)
        {
            string safeName = GetDeterministicHash(key) + ".jpg";
            return Path.Combine(_thumbCacheDir, safeName);
        }

        private static BitmapImage? LoadBitmapFromDisk(string filePath, int decodeWidth)
        {
            try
            {
                if (!File.Exists(filePath)) return null;
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = stream;
                bmp.DecodePixelWidth = decodeWidth;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        private static void SaveBitmapToDisk(BitmapSource bmp, string filePath)
        {
            try
            {
                var encoder = new JpegBitmapEncoder { QualityLevel = 85 };
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
                encoder.Save(fs);
            }
            catch { }
        }

        private static BitmapSource? FindAdjacentCoverImage(string videoPath, int decodeWidth)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return null;

                string? dir = Path.GetDirectoryName(videoPath);
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;

                string baseName = Path.GetFileNameWithoutExtension(videoPath);

                string[] candidates = new[]
                {
                    Path.Combine(dir, baseName + ".jpg"),
                    Path.Combine(dir, baseName + ".png"),
                    Path.Combine(dir, baseName + ".jpeg"),
                    Path.Combine(dir, baseName + ".webp"),
                    Path.Combine(dir, "poster.jpg"),
                    Path.Combine(dir, "cover.jpg"),
                    Path.Combine(dir, "folder.jpg"),
                    Path.Combine(dir, "poster.png"),
                    Path.Combine(dir, "cover.png")
                };

                foreach (var c in candidates)
                {
                    if (File.Exists(c))
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.UriSource = new Uri(c);
                        bmp.DecodePixelWidth = decodeWidth;
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.EndInit();
                        bmp.Freeze();
                        return bmp;
                    }
                }
            }
            catch { }
            return null;
        }

        private static BitmapSource? ExtractWindowsVideoThumbnail(string filePath, int width, int height)
        {
            try
            {
                if (!File.Exists(filePath)) return null;

                int hr = SHCreateItemFromParsingName(filePath, IntPtr.Zero, IShellItemImageFactoryGuid, out var factory);
                if (hr == 0 && factory != null)
                {
                    try
                    {
                        hr = factory.GetImage(new SIZE(width, height), SIIGBF_BIGGERSIZEOK, out IntPtr hBitmap);
                        if (hr == 0 && hBitmap != IntPtr.Zero)
                        {
                            try
                            {
                                var bs = Imaging.CreateBitmapSourceFromHBitmap(
                                    hBitmap,
                                    IntPtr.Zero,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromEmptyOptions());
                                bs.Freeze();
                                return bs;
                            }
                            finally
                            {
                                DeleteObject(hBitmap);
                            }
                        }
                    }
                    finally
                    {
                        try { Marshal.ReleaseComObject(factory); } catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        private static BitmapSource CreateCinematicPlaceholder(string title, string category, string resolution, int width, int height)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                string displayTitle = string.IsNullOrWhiteSpace(title) ? "Vídeo" : title.Trim();
                int hash = Math.Abs(displayTitle.GetHashCode());
                var palette = CinematicPalettes[hash % CinematicPalettes.Length];

                // 1. Fondo degradado cinematográfico
                var bg = new LinearGradientBrush(
                    palette.c1,
                    palette.c2,
                    new Point(0, 0),
                    new Point(1, 1));
                dc.DrawRectangle(bg, null, new Rect(0, 0, width, height));

                // 2. Patrón de brillo superior sutil
                var sheenBrush = new LinearGradientBrush(
                    Color.FromArgb(35, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255),
                    new Point(0, 0),
                    new Point(0, 0.5));
                dc.DrawRectangle(sheenBrush, null, new Rect(0, 0, width, height * 0.5));

                // 3. Efecto viñeta y resplandor de acento temático
                var accentGlow = new RadialGradientBrush(
                    Color.FromArgb(50, palette.accent.R, palette.accent.G, palette.accent.B),
                    Color.FromArgb(0, 0, 0, 0))
                {
                    Center = new Point(0.5, 0.4),
                    RadiusX = 0.5,
                    RadiusY = 0.5
                };
                dc.DrawRectangle(accentGlow, null, new Rect(0, 0, width, height));

                // 4. Icono cinematográfico según categoría
                string icon = "🎬";
                string catUpper = (category ?? "").ToUpperInvariant();
                if (catUpper.Contains("MÚSICA") || catUpper.Contains("CLIP")) icon = "🎵";
                else if (catUpper.Contains("TRAILER") || catUpper.Contains("CINE")) icon = "🍿";
                else if (catUpper.Contains("DOCUMENTAL") || catUpper.Contains("NATURALEZA")) icon = "🌍";
                else if (catUpper.Contains("TECNOLOGÍA")) icon = "⚡";
                else
                {
                    string[] icons = new[] { "🎬", "🎥", "🍿", "🎞️", "📽️", "📺" };
                    icon = icons[hash % icons.Length];
                }

                var formattedIcon = new FormattedText(
                    icon,
                    System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Emoji"),
                    34,
                    Brushes.White,
                    1.0);
                dc.DrawText(formattedIcon, new Point((width - formattedIcon.Width) / 2, (height / 2.0) - 28));

                // 5. Barra de acento de color distintivo
                var accentBrush = new SolidColorBrush(palette.accent);
                dc.DrawRoundedRectangle(accentBrush, null, new Rect((width - 48) / 2.0, (height / 2.0) + 14, 48, 3), 1.5, 1.5);

                // 6. Título centrado con tipografía elegante
                string shortTitle = displayTitle;
                if (shortTitle.Length > 28) shortTitle = shortTitle.Substring(0, 26) + "...";
                var formattedTitle = new FormattedText(
                    shortTitle,
                    System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    12,
                    new SolidColorBrush(Color.FromRgb(240, 240, 240)),
                    1.0);
                dc.DrawText(formattedTitle, new Point((width - formattedTitle.Width) / 2, height - 34));

                // 7. Badge de categoría en la esquina superior derecha
                string tag = !string.IsNullOrWhiteSpace(palette.tag) ? palette.tag : "CINEMA";
                var formattedTag = new FormattedText(
                    tag,
                    System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal),
                    8,
                    new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)),
                    1.0);
                dc.DrawText(formattedTag, new Point(width - formattedTag.Width - 10, 8));
            }

            var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static void ClearCache()
        {
            _memoryCache.Clear();
            _pendingLoads.Clear();
        }
    }
}
