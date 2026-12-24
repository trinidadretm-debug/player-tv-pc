using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class ArtistMetadataOnlineService
    {
        private static readonly HttpClient _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        private readonly string _artistCoversDir;
        private readonly string _cacheFilePath;
        private readonly ConcurrentDictionary<string, string> _artistCoverCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _failedOrPendingArtists = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _lockObj = new();
        private CancellationTokenSource? _enrichmentCts;
        private bool _isEnriching = false;
        public bool IsEnriching => _isEnriching;

        public static ArtistMetadataOnlineService Instance { get; } = new ArtistMetadataOnlineService();

        static ArtistMetadataOnlineService()
        {
            try
            {
                _httpClient.DefaultRequestHeaders.Add("User-Agent", "PlayerTvPC/1.0 (Windows NT 10.0; Win64; x64) ModernMedia/1.0");
                _httpClient.DefaultRequestHeaders.Add("Accept", "application/json");
            }
            catch { }
        }

        public ArtistMetadataOnlineService()
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC", "Music");
            _artistCoversDir = Path.Combine(appData, "ArtistCovers");
            _cacheFilePath = Path.Combine(appData, "artist_metadata_cache.json");

            try
            {
                Directory.CreateDirectory(_artistCoversDir);
                LoadCacheFile();
            }
            catch (Exception ex)
            {
                App.LogCrash("ArtistMetadataOnlineService.Init", ex);
            }
        }

        private void LoadCacheFile()
        {
            try
            {
                if (File.Exists(_cacheFilePath))
                {
                    string json = File.ReadAllText(_cacheFilePath);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    if (dict != null)
                    {
                        foreach (var kv in dict)
                        {
                            if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                            {
                                if (File.Exists(kv.Value))
                                {
                                    _artistCoverCache[kv.Key] = kv.Value;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("ArtistMetadataOnlineService.LoadCacheFile", ex);
            }
        }

        private void SaveCacheFile()
        {
            try
            {
                lock (_lockObj)
                {
                    var dict = _artistCoverCache.ToDictionary(k => k.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);
                    string json = JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = false });
                    Common.SafeFile.WriteAllText(_cacheFilePath, json);
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("ArtistMetadataOnlineService.SaveCacheFile", ex);
            }
        }

        public string? GetCachedArtistCover(string artistName)
        {
            if (string.IsNullOrWhiteSpace(artistName)) return null;

            if (_artistCoverCache.TryGetValue(artistName, out var path) && File.Exists(path))
            {
                return path;
            }

            // Verificar si ya existe en disco por nombre de archivo sanitizado
            string candidate = Path.Combine(_artistCoversDir, SanitizeFileName(artistName) + ".jpg");
            if (File.Exists(candidate))
            {
                _artistCoverCache[artistName] = candidate;
                return candidate;
            }

            return null;
        }

        public async Task<string?> FetchAndCacheArtistImageAsync(string artistName, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(artistName)) return null;
            artistName = artistName.Trim();

            // Filtrar nombres débiles o no válidos
            if (Mp3MetadataReader.IsWeakArtist(artistName, null, null))
                return null;

            // 1. Revisar caché local existente
            var existing = GetCachedArtistCover(artistName);
            if (!string.IsNullOrEmpty(existing))
                return existing;

            lock (_failedOrPendingArtists)
            {
                if (_failedOrPendingArtists.Contains(artistName))
                    return null;
                _failedOrPendingArtists.Add(artistName);
            }

            string cleanName = CleanArtistNameForSearch(artistName);
            if (string.IsNullOrWhiteSpace(cleanName))
                return null;

            string? imageUrl = null;
            bool networkFailed = false;

            // 2. Intentar con Proveedor 1: Deezer API (Gratuito, sin API key, fotos de artistas oficiales en alta resolución)
            try
            {
                imageUrl = await QueryDeezerArtistPictureAsync(cleanName, ct);
            }
            catch { networkFailed = true; }

            // 3. Si Deezer no encontró, intentar con Proveedor 2: iTunes API
            if (string.IsNullOrEmpty(imageUrl))
            {
                try
                {
                    imageUrl = await QueryItunesArtistPictureAsync(cleanName, ct);
                }
                catch { networkFailed = true; }
            }

            if (string.IsNullOrEmpty(imageUrl))
            {
                if (networkFailed) AllowRetry(artistName);
                return null;
            }

            // 4. Descargar imagen y guardarla en la carpeta local de ArtistCovers
            try
            {
                byte[] imgBytes = await _httpClient.GetByteArrayAsync(imageUrl, ct);
                if (imgBytes != null && imgBytes.Length > 2048) // Mayor a 2KB para evitar imágenes vacías
                {
                    string targetFile = Path.Combine(_artistCoversDir, SanitizeFileName(artistName) + ".jpg");
                    await File.WriteAllBytesAsync(targetFile, imgBytes, ct);

                    _artistCoverCache[artistName] = targetFile;
                    SaveCacheFile();
                    return targetFile;
                }
            }
            catch { AllowRetry(artistName); }

            return null;
        }

        // Un corte de red o una búsqueda cancelada no significa que el artista no tenga foto
        private void AllowRetry(string artistName)
        {
            lock (_failedOrPendingArtists)
            {
                _failedOrPendingArtists.Remove(artistName);
            }
        }

        private async Task<string?> QueryDeezerArtistPictureAsync(string artistName, CancellationToken ct)
        {
            string url = $"https://api.deezer.com/search/artist?q={Uri.EscapeDataString(artistName)}&limit=3";
            using var response = await _httpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            string json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.GetArrayLength() == 0)
                return null;

            // Buscar coincidencia cercana o tomar el primer resultado
            JsonElement bestMatch = data[0];
            foreach (var item in data.EnumerateArray())
            {
                if (item.TryGetProperty("name", out var nameProp))
                {
                    string? rName = nameProp.GetString();
                    if (!string.IsNullOrEmpty(rName) && rName.Equals(artistName, StringComparison.OrdinalIgnoreCase))
                    {
                        bestMatch = item;
                        break;
                    }
                }
            }

            // Preferir picture_big (500x500) o picture_medium (250x250) o picture_xl
            if (bestMatch.TryGetProperty("picture_big", out var picBig) && !string.IsNullOrWhiteSpace(picBig.GetString()))
                return picBig.GetString();

            if (bestMatch.TryGetProperty("picture_medium", out var picMed) && !string.IsNullOrWhiteSpace(picMed.GetString()))
                return picMed.GetString();

            if (bestMatch.TryGetProperty("picture_xl", out var picXl) && !string.IsNullOrWhiteSpace(picXl.GetString()))
                return picXl.GetString();

            if (bestMatch.TryGetProperty("picture", out var pic) && !string.IsNullOrWhiteSpace(pic.GetString()))
                return pic.GetString();

            return null;
        }

        private async Task<string?> QueryItunesArtistPictureAsync(string artistName, CancellationToken ct)
        {
            string url = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(artistName)}&entity=musicArtist&limit=1";
            using var response = await _httpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            string json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
                return null;

            // Si se desea carátula de álbum representativo del artista desde iTunes:
            string albumUrl = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(artistName)}&entity=album&limit=1";
            using var albumResponse = await _httpClient.GetAsync(albumUrl, ct);
            if (albumResponse.IsSuccessStatusCode)
            {
                string albumJson = await albumResponse.Content.ReadAsStringAsync(ct);
                using var albumDoc = JsonDocument.Parse(albumJson);
                if (albumDoc.RootElement.TryGetProperty("results", out var albumResults) && albumResults.GetArrayLength() > 0)
                {
                    var firstAlbum = albumResults[0];
                    if (firstAlbum.TryGetProperty("artworkUrl100", out var art))
                    {
                        string? artUrl = art.GetString();
                        if (!string.IsNullOrEmpty(artUrl))
                        {
                            // Reemplazar 100x100 por 600x600 para alta calidad
                            return artUrl.Replace("100x100bb.jpg", "600x600bb.jpg");
                        }
                    }
                }
            }

            return null;
        }

        public void QueueArtistEnrichment(IEnumerable<MusicArtist> artists)
        {
            if (artists == null) return;

            var list = artists.ToList();
            if (list.Count == 0) return;

            // Cancelar cualquier enriquecimiento previo que esté en marcha
            try
            {
                _enrichmentCts?.Cancel();
                _enrichmentCts?.Dispose();
            }
            catch { }

            _enrichmentCts = new CancellationTokenSource();
            var ct = _enrichmentCts.Token;

            Task.Run(async () =>
            {
                try
                {
                    _isEnriching = true;

                    // Primero: aplicar portadas locales ya en caché
                    foreach (var artist in list)
                    {
                        if (ct.IsCancellationRequested) return;

                        var cached = GetCachedArtistCover(artist.Name);
                        if (!string.IsNullOrEmpty(cached))
                        {
                            artist.CoverArtPath = cached;
                        }
                    }

                    // Segundo: descargar en segundo plano para aquellos que no tienen foto de artista
                    // Dar prioridad a los primeros de la lista (visibles en Inicio / Carrusel)
                    foreach (var artist in list)
                    {
                        if (ct.IsCancellationRequested) return;

                        if (Mp3MetadataReader.IsWeakArtist(artist.Name, null, null))
                            continue;

                        // Si ya tiene una foto descargada de artista, omitir
                        var existing = GetCachedArtistCover(artist.Name);
                        if (!string.IsNullOrEmpty(existing))
                        {
                            if (artist.CoverArtPath != existing)
                                artist.CoverArtPath = existing;
                            continue;
                        }

                        // Descargar foto oficial desde el proveedor en línea
                        string? localPath = await FetchAndCacheArtistImageAsync(artist.Name, ct);
                        if (!string.IsNullOrEmpty(localPath))
                        {
                            artist.CoverArtPath = localPath;
                        }

                        // Pequeña pausa de 150ms para no saturar la red y mantener la UI al 100% fluida
                        await Task.Delay(150, ct);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    App.LogCrash("QueueArtistEnrichment", ex);
                }
                finally
                {
                    _isEnriching = false;
                }
            }, ct);
        }

        private static string CleanArtistNameForSearch(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;

            // Eliminar [FREE], (Remix), etc.
            string clean = name;
            int idx = clean.IndexOf('[');
            if (idx >= 0)
            {
                int endIdx = clean.IndexOf(']', idx);
                if (endIdx > idx) clean = clean.Remove(idx, endIdx - idx + 1);
            }

            clean = clean.Trim();
            return clean;
        }

        private static string SanitizeFileName(string name)
        {
            var invalidChars = Path.GetInvalidFileNameChars();
            var clean = new string(name.Select(ch => invalidChars.Contains(ch) ? '_' : ch).ToArray());
            if (clean.Length > 60) clean = clean.Substring(0, 60);
            return clean.Trim();
        }
    }
}
