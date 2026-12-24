using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using PlayerTvPC.Services.Common;

namespace PlayerTvPC.Services
{
    /// <summary>
    /// Proveedor de miniaturas y carátulas de audio con almacenamiento en caché LRU acotado.
    /// Evita fugas de memoria o retención desmedida de BitmapSource en colecciones grandes de música.
    /// </summary>
    public static class MusicThumbnailCache
    {
        // Capacidad acotada a 300 miniaturas activas en memoria RAM con desalojo automático LRU
        private static readonly LruCache<string, BitmapSource?> _cache = new(300, StringComparer.OrdinalIgnoreCase);

        public static BitmapSource? GetThumbnail(string? path, int decodeWidth = 160)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;

            string key = $"{path}_{decodeWidth}";
            if (_cache.TryGet(key, out var cached)) return cached;

            if (!File.Exists(path))
            {
                _cache.Set(key, null);
                return null;
            }

            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = stream;
                bmp.DecodePixelWidth = decodeWidth;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.EndInit();
                bmp.Freeze();

                _cache.Set(key, bmp);
                return bmp;
            }
            catch
            {
                _cache.Set(key, null);
                return null;
            }
        }

        public static void PreloadThumbnailAsync(string? path, int decodeWidth = 160)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string key = $"{path}_{decodeWidth}";
            if (_cache.TryGet(key, out _)) return;

            Task.Run(() =>
            {
                try { GetThumbnail(path, decodeWidth); } catch { }
            });
        }

        public static void Clear()
        {
            _cache.Clear();
        }

        public static int Count => _cache.Count;
        public static int Capacity => _cache.Capacity;
    }
}
