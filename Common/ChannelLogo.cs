using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PlayerTvPC.Common
{
    /// <summary>
    /// Carga logos de canales quitando sus márgenes vacíos, para que todos llenen por igual
    /// el mismo espacio. El logo conserva su fondo original.
    /// </summary>
    public static class ChannelLogo
    {
        private const int DecodeWidth = 240;
        private const byte VisibleAlpha = 16;
        private const int MaxCachedLogos = 2000;
        private const byte WhiteLevel = 225;
        private const double DarkLevel = 60;
        private const int MaxDarkPercent = 45;
        private const int MaxCleanWidth = 400;
        private const int MarginDivisor = 30;
        // Fondo blanco para los logos oscuros y transparentes
        private const int PlateRed = 0xFF;
        private const int PlateGreen = 0xFF;
        private const int PlateBlue = 0xFF;

        private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, ImageSource?> CleanCache = new(StringComparer.Ordinal);
        private static readonly HttpClient LogoClient = CreateLogoClient();
        private static readonly SemaphoreSlim DownloadGate = new(8);
        private static readonly SemaphoreSlim WikimediaGate = new(1);
        private const int WikimediaPauseMs = 250;
        private const string WikimediaUserAgent = "PlayerTvPC/1.1 (Windows IPTV player; channel logos)";
        private static readonly TimeSpan MaxRetryWait = TimeSpan.FromSeconds(15);
        // Copia en disco: cada logo se descarga una sola vez, no en cada arranque
        private static readonly string DiskCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC", "cache", "logos");
        private const int SvgThumbnailWidth = 500;
        private static readonly Regex WikimediaSvg = new(
            @"^https?://upload\.wikimedia\.org/wikipedia/(?<project>[^/]+)/(?<hash>[0-9a-f]/[0-9a-f]{2})/(?<file>[^/?#]+\.svg)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static HttpClient CreateLogoClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            // Varias webs de emisoras rechazan peticiones sin User-Agent de navegador
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120.0.0.0 Safari/537.36");
            return client;
        }

        /// <summary>Como Url, para la lista de emisoras.</summary>
        public static readonly DependencyProperty CleanUrlProperty = DependencyProperty.RegisterAttached(
            "CleanUrl", typeof(string), typeof(ChannelLogo), new PropertyMetadata(null, OnCleanUrlChanged));

        public static string? GetCleanUrl(DependencyObject d) => (string?)d.GetValue(CleanUrlProperty);
        public static void SetCleanUrl(DependencyObject d, string? value) => d.SetValue(CleanUrlProperty, value);

        private static async void OnCleanUrlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Image img) return;
            string? url = e.NewValue as string;
            img.Source = null;
            if (string.IsNullOrWhiteSpace(url)) return;

            if (!CleanCache.TryGetValue(url, out var source))
            {
                source = await Task.Run(() => DownloadCleanAsync(url));
                // Un fallo puede ser pasajero: solo se recuerda lo que sí cargó
                if (source != null)
                {
                    if (CleanCache.Count >= MaxCachedLogos) CleanCache.Clear();
                    CleanCache[url] = source;
                }
            }
            // La fila pudo reciclarse para otra emisora mientras se descargaba
            if (GetCleanUrl(img) == url) img.Source = source;
        }

        private static async Task<ImageSource?> DownloadCleanAsync(string url)
        {
            try
            {
                var data = await DownloadBytesAsync(url);
                return data == null ? null : CleanFromBytes(data);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Decodifica un logo a su resolución real (solo reduce los muy grandes) y lo prepara.</summary>
        public static BitmapSource? CleanFromBytes(byte[] data)
        {
            using var stream = new MemoryStream(data);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = stream;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();

            BitmapSource source = bmp;
            if (bmp.PixelWidth > MaxCleanWidth)
            {
                double scale = (double)MaxCleanWidth / bmp.PixelWidth;
                source = new TransformedBitmap(bmp, new ScaleTransform(scale, scale));
                source.Freeze();
            }
            return PrepareLogo(source);
        }

        public static readonly DependencyProperty UrlProperty = DependencyProperty.RegisterAttached(
            "Url", typeof(string), typeof(ChannelLogo), new PropertyMetadata(null, OnUrlChanged));

        public static string? GetUrl(DependencyObject d) => (string?)d.GetValue(UrlProperty);
        public static void SetUrl(DependencyObject d, string? value) => d.SetValue(UrlProperty, value);

        private static void OnUrlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Image img) ApplyLogo(img, e.NewValue as string);
        }

        /// <summary>Muestra el logo en la imagen; una respuesta tardía de otro canal se descarta.</summary>
        public static void Load(Image img, string? url) => SetUrl(img, url);

        private static async void ApplyLogo(Image img, string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                img.Source = null;
                return;
            }

            if (Cache.TryGetValue(url, out var cached))
            {
                img.Source = cached;
                return;
            }

            img.Source = null;
            var source = await Task.Run(() => DownloadLogoAsync(url));

            // Un fallo puede ser pasajero (límite de peticiones): solo se recuerda lo que sí cargó
            if (source != null)
            {
                if (Cache.Count >= MaxCachedLogos) Cache.Clear();
                Cache[url] = source;
            }
            // La fila pudo reciclarse para otro canal mientras se descargaba
            if (GetUrl(img) == url) img.Source = source;
        }

        /// <summary>Descarga y prepara un logo de canal (lo recorta, sin tocar su fondo).</summary>
        public static async Task<BitmapSource?> DownloadLogoAsync(string url)
        {
            try
            {
                var data = await DownloadBytesAsync(url);
                if (data == null) return null;

                using var stream = new MemoryStream(data);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = stream;
                bmp.DecodePixelWidth = DecodeWidth;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return PrepareLogo(bmp);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Un logo oscuro sobre fondo transparente no se vería en la interfaz: se le pone fondo blanco.</summary>
        public static BitmapSource EnsureVisibleOnDark(BitmapSource source)
        {
            try
            {
                var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                int stride = bgra.PixelWidth * 4;
                var pixels = new byte[stride * bgra.PixelHeight];
                bgra.CopyPixels(pixels, stride, 0);
                if (!TryPlaceDarkLogoOnWhite(pixels)) return source;

                var plated = BitmapSource.Create(bgra.PixelWidth, bgra.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
                plated.Freeze();
                return plated;
            }
            catch
            {
                return source;
            }
        }

        /// <returns>true si el logo tenía transparencia y era mayormente oscuro; entonces queda sobre blanco, opaco.</returns>
        public static bool TryPlaceDarkLogoOnWhite(byte[] bgra)
        {
            int visible = 0, dark = 0, transparent = 0;
            for (int i = 0; i < bgra.Length; i += 4)
            {
                if (bgra[i + 3] < VisibleAlpha)
                {
                    transparent++;
                    continue;
                }
                visible++;
                if (bgra[i] * 0.114 + bgra[i + 1] * 0.587 + bgra[i + 2] * 0.299 < DarkLevel) dark++;
            }
            if (visible == 0 || transparent == 0 || dark * 100 <= visible * MaxDarkPercent) return false;

            for (int i = 0; i < bgra.Length; i += 4)
            {
                int alpha = bgra[i + 3];
                bgra[i] = (byte)((bgra[i] * alpha + PlateBlue * (255 - alpha)) / 255);
                bgra[i + 1] = (byte)((bgra[i + 1] * alpha + PlateGreen * (255 - alpha)) / 255);
                bgra[i + 2] = (byte)((bgra[i + 2] * alpha + PlateRed * (255 - alpha)) / 255);
                bgra[i + 3] = 255;
            }
            return true;
        }

        /// <summary>WPF no muestra SVG: los de Wikimedia se piden en la versión PNG que genera el propio sitio.</summary>
        public static string NormalizeLogoUrl(string url)
        {
            var match = WikimediaSvg.Match(url);
            if (!match.Success) return url;
            string file = match.Groups["file"].Value;
            return $"https://upload.wikimedia.org/wikipedia/{match.Groups["project"].Value}/thumb/{match.Groups["hash"].Value}/{file}/{SvgThumbnailWidth}px-{file}.png";
        }

        private static async Task<byte[]?> DownloadBytesAsync(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
            if (uri.IsFile) return File.Exists(uri.LocalPath) ? await File.ReadAllBytesAsync(uri.LocalPath) : null;

            string cacheFile = Path.Combine(DiskCacheDir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))));
            try
            {
                if (File.Exists(cacheFile)) return await File.ReadAllBytesAsync(cacheFile);
            }
            catch (IOException) { }

            bool isWikimedia = uri.Host.EndsWith("wikimedia.org", StringComparison.OrdinalIgnoreCase);
            var gate = isWikimedia ? WikimediaGate : DownloadGate;
            await gate.WaitAsync();
            try
            {
                string target = NormalizeLogoUrl(url);
                for (int attempt = 0; ; attempt++)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, target);
                    // Wikimedia pide que cada programa se identifique; a un navegador genérico le limita mucho más
                    if (isWikimedia) request.Headers.TryAddWithoutValidation("User-Agent", WikimediaUserAgent);

                    using var response = await LogoClient.SendAsync(request);
                    if (response.IsSuccessStatusCode)
                    {
                        // Una página de aviso con código 200 no es un logo y no debe quedar guardada como tal
                        if (response.Content.Headers.ContentType?.MediaType == "text/html") return null;
                        var data = await response.Content.ReadAsByteArrayAsync();
                        SaveToDiskCache(cacheFile, data);
                        if (isWikimedia) await Task.Delay(WikimediaPauseMs);
                        return data;
                    }
                    if (response.StatusCode != HttpStatusCode.TooManyRequests || attempt >= 3) return null;

                    var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 * (attempt + 1));
                    await Task.Delay(wait > MaxRetryWait ? MaxRetryWait : wait);
                }
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                gate.Release();
            }
        }

        private static void SaveToDiskCache(string file, byte[] data)
        {
            try
            {
                Directory.CreateDirectory(DiskCacheDir);
                File.WriteAllBytes(file, data);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Recorta los márgenes transparentes; si no hay nada que recortar devuelve la misma imagen.</summary>
        public static BitmapSource? Trim(BitmapSource source)
        {
            try
            {
                var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                int width = bgra.PixelWidth;
                int height = bgra.PixelHeight;
                int stride = width * 4;
                var pixels = new byte[stride * height];
                bgra.CopyPixels(pixels, stride, 0);

                var bounds = FindContentBounds(pixels, width, height);
                if (bounds == null) return Frozen(source);

                var rect = bounds.Value;
                if (rect.Width == width && rect.Height == height) return Frozen(source);

                var cropped = new CroppedBitmap(bgra, rect);
                cropped.Freeze();
                return cropped;
            }
            catch
            {
                return Frozen(source);
            }
        }

        private static BitmapSource Frozen(BitmapSource source)
        {
            if (source.CanFreeze && !source.IsFrozen) source.Freeze();
            return source;
        }

        /// <summary>Deja el logo listo para mostrarlo: sin márgenes vacíos y visible sobre la interfaz oscura.</summary>
        public static BitmapSource? PrepareLogo(BitmapSource source)
        {
            var trimmed = Trim(source);
            return trimmed == null ? null : EnsureVisibleOnDark(trimmed);
        }

        /// <summary>Rectángulo con los píxeles visibles (BGRA de 32 bits); null si la imagen es del todo transparente.</summary>
        public static Int32Rect? FindContentBounds(byte[] bgraPixels, int width, int height)
        {
            var alphaBounds = Bounds(bgraPixels, width, height, ignoreWhite: false);
            if (alphaBounds == null) return null;

            // Un logo totalmente blanco sobre transparente se recorta solo por la transparencia
            var bounds = Bounds(bgraPixels, width, height, ignoreWhite: true) ?? alphaBounds.Value;

            // Un pequeño margen para que el dibujo no quede pegado al borde del fondo
            int pad = Math.Min(width, height) / MarginDivisor;
            int left = Math.Max(0, bounds.X - pad);
            int top = Math.Max(0, bounds.Y - pad);
            int right = Math.Min(width, bounds.X + bounds.Width + pad);
            int bottom = Math.Min(height, bounds.Y + bounds.Height + pad);
            return new Int32Rect(left, top, right - left, bottom - top);
        }

        private static Int32Rect? Bounds(byte[] bgra, int width, int height, bool ignoreWhite)
        {
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    if (bgra[i + 3] < VisibleAlpha) continue;
                    if (ignoreWhite && bgra[i] >= WhiteLevel && bgra[i + 1] >= WhiteLevel && bgra[i + 2] >= WhiteLevel) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            return maxX < 0 ? null : new Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }
    }
}
