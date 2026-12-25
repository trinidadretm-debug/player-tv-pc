using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class VideoLibraryService
    {
        private readonly List<VideoItem> _allVideos = new();
        private readonly List<VideoItem> _history = new();
        private readonly HashSet<string> _favoriteIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly string _storageDir;
        private readonly string _favoritesPath;
        private readonly string _historyPath;
        private readonly string _customVideosPath;
        private bool _isLoaded = false;
        // true solo cuando los archivos se leyeron sin error: hasta entonces no se guarda nada
        private volatile bool _isLibraryReady = false;
        // Los favoritos tienen su propio archivo: no dependen de que la biblioteca se haya podido leer
        private volatile bool _isFavoritesReady = false;
        private volatile bool _isHistoryReady = false;
        // Los guardados van en serie: dos a la vez se pisaban el archivo temporal y podían perder la biblioteca
        private readonly object _favoritesSaveLock = new();
        private readonly object _historySaveLock = new();
        private readonly object _librarySaveLock = new();

        private readonly VideoProgressStore _progress;

        public event Action? LibraryChanged;

        /// <param name="storageDir">Carpeta de datos; por defecto %LOCALAPPDATA%\PlayerTvPC\Videos (los tests usan una temporal)</param>
        public VideoLibraryService(string? storageDir = null)
        {
            _storageDir = storageDir ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PlayerTvPC",
                "Videos"
            );
            Directory.CreateDirectory(_storageDir);

            _favoritesPath = Path.Combine(_storageDir, "videos_favorites.json");
            _historyPath = Path.Combine(_storageDir, "videos_history.json");
            _customVideosPath = Path.Combine(_storageDir, "custom_videos.json");
            _progress = new VideoProgressStore(Path.Combine(_storageDir, "videos_progress.json"));
        }

        public async Task LoadLibraryAsync()
        {
            if (_isLoaded) return;
            _isLoaded = true;

            await Task.Run(() =>
            {
                try
                {
                    LoadFavorites();
                    LoadHistory();

                    var initialVideos = GetCuratedCatalog();
                    var loadedVideos = LoadCustomVideos();
                    bool readOk = loadedVideos != null;
                    var customVideos = loadedVideos ?? new List<VideoItem>();

                    lock (_allVideos)
                    {
                        _allVideos.Clear();
                        _allVideos.AddRange(initialVideos);

                        // Cargar vídeos personalizados guardados si no existen
                        foreach (var cv in customVideos)
                        {
                            // Id estable entre sesiones (antes dependía de string.GetHashCode, que cambia en cada ejecución)
                            if (cv.IsLocalFile) cv.Id = MakeLocalId(cv.VideoUrl);

                            if (!_allVideos.Any(v => v.VideoUrl.Equals(cv.VideoUrl, StringComparison.OrdinalIgnoreCase)))
                            {
                                _allVideos.Add(cv);
                            }
                        }

                        // Un favorito que salió de la biblioteca pero sigue en el historial vuelve a ella
                        lock (_history)
                        {
                            foreach (var h in _history)
                            {
                                if (IsStoredFavorite(h) && !_allVideos.Any(v => IsSameVideo(v, h)))
                                {
                                    _allVideos.Add(h);
                                }
                            }

                            // Aplicar estado de favoritos (el historial guarda su propia copia, que puede estar desfasada)
                            foreach (var v in _allVideos.Concat(_history))
                            {
                                v.IsFavorite = IsStoredFavorite(v);
                            }

                            foreach (var p in _progress.Recent()) ShowProgress(p.VideoUrl, p);
                        }
                    }
                    _isLibraryReady = readOk;
                }
                catch (Exception ex)
                {
                    App.LogCrash("VideoLibraryService_Load", ex);
                }
            });

            LibraryChanged?.Invoke();
        }

        public List<VideoItem> GetFilteredVideos(string query, string category, bool favoritesOnly, bool historyOnly)
        {
            lock (_allVideos)
            {
                IEnumerable<VideoItem> result;

                if (historyOnly)
                {
                    lock (_history)
                    {
                        result = _history.ToList();
                    }
                }
                else
                {
                    result = _allVideos;
                }

                if (favoritesOnly)
                {
                    result = result.Where(v => v.IsFavorite);
                }

                // Filtro por grupo: la carpeta del vídeo (o su categoría, para datos antiguos)
                if (!string.IsNullOrWhiteSpace(category) && !category.Equals("Todos", StringComparison.OrdinalIgnoreCase) && !category.StartsWith("⭐") && !category.StartsWith("🕒"))
                {
                    result = result.Where(v => v.ChannelTitle.Equals(category, StringComparison.OrdinalIgnoreCase) ||
                                               v.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
                }

                // Búsqueda sin distinguir tildes ni mayúsculas; todas las palabras deben aparecer
                // en el título, la carpeta, la categoría o la ruta ("fantasmas 2001" encuentra "13 fantasmas (2001)")
                if (!string.IsNullOrWhiteSpace(query))
                {
                    var words = Common.TextSearch.Words(query);
                    result = result.Where(v => Common.TextSearch.Matches(words, v.Title, v.ChannelTitle, v.Category, v.VideoUrl));
                }

                return result.ToList();
            }
        }

        /// <summary>Grupos reales de la biblioteca (carpetas y enlaces web) con su número de vídeos, de mayor a menor.</summary>
        public List<(string Name, int Count)> GetLibraryGroups()
        {
            lock (_allVideos)
            {
                return _allVideos
                    .Where(v => !string.IsNullOrWhiteSpace(v.ChannelTitle))
                    .GroupBy(v => v.ChannelTitle, StringComparer.OrdinalIgnoreCase)
                    .Select(g => (g.First().ChannelTitle, g.Count()))
                    .OrderByDescending(g => g.Item2)
                    .ThenBy(g => g.Item1, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
        }

        /// <summary>
        /// Siguientes vídeos: primero los de la misma carpeta a continuación del actual (orden natural,
        /// para series y sagas), luego el resto de esa carpeta y por último el resto de la biblioteca.
        /// </summary>
        public List<VideoItem> GetRelatedVideos(VideoItem current, int max)
        {
            var natural = StringComparer.Create(System.Globalization.CultureInfo.CurrentCulture,
                System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.NumericOrdering);
            lock (_allVideos)
            {
                var sameFolder = _allVideos
                    .Where(v => v.ChannelTitle.Equals(current.ChannelTitle, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(v => v.Title, natural)
                    .ToList();
                int idx = sameFolder.FindIndex(v => v.VideoUrl.Equals(current.VideoUrl, StringComparison.OrdinalIgnoreCase));
                var ordered = idx >= 0
                    ? sameFolder.Skip(idx + 1).Concat(sameFolder.Take(idx))
                    : sameFolder.AsEnumerable();

                return ordered
                    .Concat(_allVideos.Where(v => !v.ChannelTitle.Equals(current.ChannelTitle, StringComparison.OrdinalIgnoreCase)))
                    .Where(v => !v.VideoUrl.Equals(current.VideoUrl, StringComparison.OrdinalIgnoreCase))
                    .Take(max)
                    .ToList();
            }
        }

        /// <summary>
        /// Completa la ficha de un enlace web con los datos reales de la página (título, canal, miniatura, duración).
        /// Un título escrito por el usuario se respeta; solo se reemplazan los provisionales.
        /// </summary>
        public void UpdateWebVideoInfo(VideoItem video, WebVideoInfo info)
        {
            if (video == null || info == null) return;

            bool placeholderTitle = string.IsNullOrWhiteSpace(video.Title) ||
                                    video.Title.Equals(video.VideoUrl, StringComparison.OrdinalIgnoreCase) ||
                                    video.Title.StartsWith("Vídeo Online (", StringComparison.Ordinal);
            if (placeholderTitle && !string.IsNullOrWhiteSpace(info.Title)) video.Title = info.Title;

            video.Description = string.IsNullOrWhiteSpace(info.Uploader)
                ? $"Enlace: {video.VideoUrl}"
                : $"Canal: {info.Uploader}\nEnlace: {video.VideoUrl}";

            if (info.IsLive) video.DurationStr = "EN VIVO";
            else if (info.DurationSeconds > 0)
            {
                var ts = TimeSpan.FromSeconds(info.DurationSeconds);
                video.DurationSeconds = ts.TotalSeconds;
                video.DurationStr = FormatDuration(ts);
            }

            if (!string.IsNullOrWhiteSpace(info.ThumbnailUrl) && video.ThumbnailUrl != info.ThumbnailUrl)
            {
                video.ThumbnailUrl = info.ThumbnailUrl;
                video.ResetThumbnail();
            }

            SaveCustomVideos();
            LibraryChanged?.Invoke();
        }

        internal static string FormatDuration(TimeSpan ts) =>
            ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}:{ts:mm\\:ss}" : ts.ToString(@"m\:ss");

        /// <summary>Guarda la duración real leída por el reproductor.</summary>
        public void UpdateDuration(VideoItem video, long lengthMs)
        {
            if (video == null || lengthMs <= 0) return;
            var ts = TimeSpan.FromMilliseconds(lengthMs);
            string text = FormatDuration(ts);
            if (video.DurationStr == text) return;
            video.DurationSeconds = ts.TotalSeconds;
            video.DurationStr = text;
            SaveCustomVideos();
        }

        /// <summary>Quita un vídeo de la biblioteca (no borra el archivo del disco).</summary>
        public void RemoveVideo(VideoItem video)
        {
            if (video == null) return;
            lock (_allVideos)
            {
                _allVideos.RemoveAll(v => v.VideoUrl.Equals(video.VideoUrl, StringComparison.OrdinalIgnoreCase));
            }
            lock (_history)
            {
                _history.RemoveAll(v => v.VideoUrl.Equals(video.VideoUrl, StringComparison.OrdinalIgnoreCase));
            }
            _progress.Clear(video.VideoUrl);
            SaveCustomVideos();
            SaveHistory();
            LibraryChanged?.Invoke();
        }

        public static string MakeLocalId(string path) => "local_" + Common.HashHelper.GetDeterministicHash(path);

        /// <summary>Crea la ficha de un archivo local con datos reales (tamaño, fecha, carpeta).</summary>
        public static VideoItem CreateLocalVideoItem(string file)
        {
            var fi = new FileInfo(file);
            string parentFolder = Path.GetFileName(Path.GetDirectoryName(file) ?? "");
            if (string.IsNullOrWhiteSpace(parentFolder)) parentFolder = "Disco " + Path.GetPathRoot(file);

            string fileNameNoExt = Path.GetFileNameWithoutExtension(file);
            string resBadge = "HD";
            string fnUpper = fileNameNoExt.ToUpperInvariant();
            if (fnUpper.Contains("4K") || fnUpper.Contains("2160P") || fnUpper.Contains("UHD")) resBadge = "4K UHD";
            else if (fnUpper.Contains("1080P") || fnUpper.Contains("FHD")) resBadge = "1080p";
            else if (fnUpper.Contains("720P")) resBadge = "720p";

            return new VideoItem
            {
                Id = MakeLocalId(file),
                Title = fileNameNoExt,
                Description = $"Ruta: {file}\nTamaño: {(fi.Length / (1024.0 * 1024.0)):0.#} MB | Modificado: {fi.LastWriteTime:dd/MM/yyyy HH:mm}",
                VideoUrl = file,
                ThumbnailUrl = "",
                ChannelTitle = parentFolder,
                ChannelAvatarUrl = "",
                DurationStr = "Local",
                DurationSeconds = 0,
                ViewsStr = $"{(fi.Length / (1024.0 * 1024.0)):0.#} MB",
                Category = "Mis Vídeos",
                PublishedAtStr = fi.LastWriteTime.ToString("dd/MM/yyyy"),
                ResolutionBadge = resBadge,
                IsLocalFile = true,
                Likes = 0
            };
        }

        public void ToggleFavorite(VideoItem video)
        {
            if (video == null) return;
            bool isFavorite = !video.IsFavorite;
            video.IsFavorite = isFavorite;

            lock (_favoriteIds)
            {
                if (isFavorite)
                {
                    _favoriteIds.Add(video.Id);
                    if (!string.IsNullOrEmpty(video.VideoUrl)) _favoriteIds.Add(video.VideoUrl);
                }
                else
                {
                    // Quitar también las claves guardadas con otra ruta del mismo archivo (X:\... y \\SERVIDOR\recurso\...)
                    string? key = GetPortablePathKey(video.VideoUrl);
                    _favoriteIds.RemoveWhere(id =>
                        id.Equals(video.Id, StringComparison.OrdinalIgnoreCase) ||
                        id.Equals(video.VideoUrl, StringComparison.OrdinalIgnoreCase) ||
                        (key != null && key.Equals(GetPortablePathKey(id), StringComparison.OrdinalIgnoreCase)));
                }
            }

            // La biblioteca y el historial pueden tener objetos distintos del mismo vídeo
            lock (_allVideos)
            lock (_history)
            {
                foreach (var v in _allVideos.Concat(_history))
                {
                    if (IsSameVideo(v, video)) v.IsFavorite = isFavorite;
                }
            }

            // Sin LibraryChanged: la tarjeta se actualiza sola (INotifyPropertyChanged) y así la lista no salta arriba
            SaveFavorites();
        }

        /// <summary>
        /// Ruta sin su raíz, para reconocer un archivo aunque cambie la forma de llegar a él:
        /// X:\Pelis\a.mkv y \\SERVIDOR\recurso\Pelis\a.mkv dan la misma clave. Null si no es una ruta (enlaces, ids).
        /// </summary>
        private static string? GetPortablePathKey(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return null;
            string relative = path.Substring(Path.GetPathRoot(path)!.Length).TrimStart('\\', '/');
            return relative.Length > 0 ? relative : null;
        }

        private static bool IsSameVideo(VideoItem a, VideoItem b) => IsSameUrl(a.VideoUrl, b.VideoUrl);

        internal static bool IsSameUrl(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            string? key = GetPortablePathKey(a);
            return key != null && key.Equals(GetPortablePathKey(b), StringComparison.OrdinalIgnoreCase);
        }

        // --- Continuar viendo ---
        public VideoProgress? GetProgress(VideoItem video) => _progress.Get(video.VideoUrl);

        public void SaveProgress(VideoItem video, long positionMs, long lengthMs) =>
            ShowProgress(video.VideoUrl, _progress.Set(video.VideoUrl, positionMs, lengthMs));

        public void ClearProgress(VideoItem video)
        {
            _progress.Clear(video.VideoUrl);
            ShowProgress(video.VideoUrl, null);
        }

        /// <summary>Vídeos a medias que siguen en la biblioteca o en el historial, del más reciente al más antiguo.</summary>
        public List<VideoItem> GetContinueWatching(int max)
        {
            lock (_allVideos)
            lock (_history)
            {
                return _progress.Recent()
                    .Select(p => _allVideos.Concat(_history).FirstOrDefault(v => IsSameUrl(v.VideoUrl, p.VideoUrl)))
                    .OfType<VideoItem>()
                    .Take(max)
                    .ToList();
            }
        }

        // La biblioteca y el historial pueden tener objetos distintos del mismo vídeo
        private void ShowProgress(string videoUrl, VideoProgress? progress)
        {
            lock (_allVideos)
            lock (_history)
            {
                foreach (var v in _allVideos.Concat(_history))
                {
                    if (IsSameUrl(v.VideoUrl, videoUrl)) v.SetProgress(progress?.PositionMs ?? 0, progress?.LengthMs ?? 0);
                }
            }
        }

        private bool IsStoredFavorite(VideoItem video)
        {
            lock (_favoriteIds)
            {
                if (_favoriteIds.Contains(video.Id) || _favoriteIds.Contains(video.VideoUrl)) return true;
                string? key = GetPortablePathKey(video.VideoUrl);
                return key != null && _favoriteIds.Any(id => key.Equals(GetPortablePathKey(id), StringComparison.OrdinalIgnoreCase));
            }
        }

        public void AddToHistory(VideoItem video)
        {
            if (video == null) return;
            lock (_history)
            {
                _history.RemoveAll(v => v.VideoUrl.Equals(video.VideoUrl, StringComparison.OrdinalIgnoreCase));
                _history.Insert(0, video);
                if (_history.Count > 60)
                {
                    _history.RemoveAt(_history.Count - 1);
                }
            }
            SaveHistory();
        }

        public void AddCustomVideo(VideoItem video)
        {
            if (video == null) return;
            if (IsStoredFavorite(video)) video.IsFavorite = true;
            lock (_allVideos)
            {
                _allVideos.RemoveAll(v => v.VideoUrl.Equals(video.VideoUrl, StringComparison.OrdinalIgnoreCase));
                _allVideos.Insert(0, video);
            }
            SaveCustomVideos();
            LibraryChanged?.Invoke();
        }

        public async Task<int> ScanFolderOrDriveAsync(string rootPath, IProgress<int>? progress = null, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                int addedCount = 0;
                try
                {
                    if (!Directory.Exists(rootPath)) return 0;

                    var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ".mp4", ".mkv", ".avi", ".mov", ".webm", ".ts", ".flv", ".wmv", ".m4v", ".3gp", ".vob", ".ogv", ".divx", ".mpg", ".mpeg"
                    };

                    // Mantener vídeos ya escaneados: conjunto rápido O(1) para omitir vídeos ya existentes
                    var knownUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    lock (_allVideos)
                    {
                        foreach (var v in _allVideos)
                        {
                            if (!string.IsNullOrWhiteSpace(v.VideoUrl))
                            {
                                knownUrls.Add(v.VideoUrl);
                            }
                        }
                    }

                    var dirs = new Stack<string>();
                    dirs.Push(rootPath);

                    var newItems = new List<VideoItem>();

                    while (dirs.Count > 0)
                    {
                        if (ct.IsCancellationRequested) break;
                        string currentDir = dirs.Pop();

                        var dirName = Path.GetFileName(currentDir);
                        if (!string.IsNullOrEmpty(dirName))
                        {
                            if (dirName.StartsWith("$") || dirName.StartsWith(".") ||
                                dirName.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) ||
                                dirName.Equals("Windows", StringComparison.OrdinalIgnoreCase) ||
                                dirName.Equals("ProgramData", StringComparison.OrdinalIgnoreCase) ||
                                dirName.Equals("Program Files", StringComparison.OrdinalIgnoreCase) ||
                                dirName.Equals("Program Files (x86)", StringComparison.OrdinalIgnoreCase) ||
                                dirName.Equals("AppData", StringComparison.OrdinalIgnoreCase) ||
                                dirName.Equals("node_modules", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            // Carpetas enlazadas (junctions) pueden crear bucles infinitos
                            try
                            {
                                if (new DirectoryInfo(currentDir).Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                            }
                            catch { continue; }
                        }

                        try
                        {
                            foreach (var sub in Directory.EnumerateDirectories(currentDir))
                            {
                                dirs.Push(sub);
                            }
                        }
                        catch { /* Ignorar carpetas sin permisos de acceso */ }

                        try
                        {
                            foreach (var file in Directory.EnumerateFiles(currentDir))
                            {
                                if (ct.IsCancellationRequested) break;
                                string ext = Path.GetExtension(file);
                                if (!extensions.Contains(ext)) continue;

                                // Si el vídeo ya existe en la biblioteca, NO se reescanea ni se duplica
                                if (knownUrls.Contains(file)) continue;

                                try
                                {
                                    var fi = new FileInfo(file);
                                    if (fi.Length < 1024 * 1024) continue; // Ignorar ficheros menores a 1 MB

                                    newItems.Add(CreateLocalVideoItem(file));
                                    knownUrls.Add(file);
                                    addedCount++;
                                    progress?.Report(addedCount);
                                }
                                catch { }
                            }
                        }
                        catch { /* Ignorar ficheros sin permisos */ }
                    }

                    if (newItems.Count > 0)
                    {
                        lock (_allVideos)
                        {
                            var existingSet = new HashSet<string>(_allVideos.Select(v => v.VideoUrl), StringComparer.OrdinalIgnoreCase);
                            foreach (var it in newItems)
                            {
                                if (existingSet.Add(it.VideoUrl))
                                {
                                    it.IsFavorite = IsStoredFavorite(it);
                                    _allVideos.Add(it);
                                }
                            }
                        }
                        SaveCustomVideos();
                    }
                }
                catch (Exception ex)
                {
                    App.LogCrash("ScanFolderOrDriveAsync", ex);
                }

                return addedCount;
            });
        }

        public async Task ScanLocalVideosAsync()
        {
            var myVideos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (Directory.Exists(myVideos))
            {
                await ScanFolderOrDriveAsync(myVideos);
                LibraryChanged?.Invoke();
            }
        }

        private void LoadFavorites()
        {
            try
            {
                if (File.Exists(_favoritesPath))
                {
                    var json = File.ReadAllText(_favoritesPath);
                    var ids = JsonSerializer.Deserialize<List<string>>(json);
                    if (ids != null)
                    {
                        lock (_favoriteIds)
                        {
                            foreach (var id in ids) _favoriteIds.Add(id);
                        }
                    }
                }
                _isFavoritesReady = true;
            }
            catch (Exception ex)
            {
                // Archivo ilegible: no se marca como listo para no sobrescribir los favoritos guardados
                App.LogCrash("VideoLibraryService.LoadFavorites", ex);
            }
        }

        private void SaveFavorites()
        {
            if (!_isFavoritesReady)
            {
                App.LogInfo("VideoLibraryService.SaveFavorites", "Omitido: los favoritos no se pudieron leer");
                return;
            }

            _ = Task.Run(() =>
            {
                try
                {
                    // En serie y con la lista más reciente: un guardado anterior no puede pisar a uno posterior
                    lock (_favoritesSaveLock)
                    {
                        List<string> snapshot;
                        lock (_favoriteIds)
                        {
                            snapshot = _favoriteIds.ToList();
                        }
                        var json = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true });
                        Common.SafeFile.WriteAllText(_favoritesPath, json);
                    }
                }
                catch (Exception ex)
                {
                    App.LogCrash("VideoLibraryService.SaveFavorites", ex);
                }
            });
        }

        private void LoadHistory()
        {
            try
            {
                if (File.Exists(_historyPath))
                {
                    var json = File.ReadAllText(_historyPath);
                    var list = JsonSerializer.Deserialize<List<VideoItem>>(json);
                    if (list != null)
                    {
                        lock (_history)
                        {
                            _history.Clear();
                            _history.AddRange(list.Where(v => !IsDemoVideo(v)));
                        }
                    }
                }
                _isHistoryReady = true;
            }
            catch (Exception ex)
            {
                App.LogCrash("VideoLibraryService.LoadHistory", ex);
            }
        }

        private void SaveHistory()
        {
            if (!_isHistoryReady) return;

            _ = Task.Run(() =>
            {
                try
                {
                    lock (_historySaveLock)
                    {
                        List<VideoItem> snapshot;
                        lock (_history)
                        {
                            snapshot = _history.ToList();
                        }
                        Common.SafeFile.WriteAllText(_historyPath, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
                    }
                }
                catch (Exception ex)
                {
                    App.LogCrash("VideoLibraryService.SaveHistory", ex);
                }
            });
        }

        /// <returns>null si el archivo existe pero no se pudo leer (en ese caso no se debe guardar encima)</returns>
        private List<VideoItem>? LoadCustomVideos()
        {
            try
            {
                if (File.Exists(_customVideosPath))
                {
                    var json = File.ReadAllText(_customVideosPath);
                    var list = JsonSerializer.Deserialize<List<VideoItem>>(json);
                    if (list != null)
                    {
                        var items = list.Where(v => !IsDemoVideo(v)).ToList();
                        foreach (var it in items)
                        {
                            // Quitar imágenes de stock de versiones anteriores (no corresponden al vídeo)
                            if (it.ThumbnailUrl != null && it.ThumbnailUrl.Contains("images.unsplash.com"))
                            {
                                it.ThumbnailUrl = "";
                            }
                            if (it.ChannelAvatarUrl != null && it.ChannelAvatarUrl.Contains("images.unsplash.com"))
                            {
                                it.ChannelAvatarUrl = "";
                            }
                        }
                        return items;
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("VideoLibraryService.LoadCustomVideos", ex);
                return null;
            }
            return new List<VideoItem>();
        }

        private static bool IsDemoVideo(VideoItem v)
        {
            if (v == null) return true;
            if (v.Id != null && v.Id.StartsWith("yt_")) return true;
            if (v.VideoUrl != null && v.VideoUrl.Contains("gtv-videos-bucket/sample", StringComparison.OrdinalIgnoreCase)) return true;
            // Restos de pruebas automáticas que antes se guardaban en la biblioteca real
            if (v.VideoUrl != null && Uri.TryCreate(v.VideoUrl, UriKind.Absolute, out var uri) &&
                (uri.Host.Equals("test.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("example.com", StringComparison.OrdinalIgnoreCase)))
                return true;
            return false;
        }

        public void SaveCustomVideos()
        {
            // Nunca guardar antes de haber leído el archivo: se sobrescribiría la biblioteca real con una lista parcial o vacía
            if (!_isLibraryReady) return;

            _ = Task.Run(() =>
            {
                try
                {
                    lock (_librarySaveLock)
                    {
                        List<VideoItem> custom;
                        lock (_allVideos)
                        {
                            custom = _allVideos.Where(v => (v.IsLocalFile || !string.IsNullOrWhiteSpace(v.VideoUrl)) && !IsDemoVideo(v)).ToList();
                        }
                        Common.SafeFile.WriteAllText(_customVideosPath, JsonSerializer.Serialize(custom, new JsonSerializerOptions { WriteIndented = true }));
                    }
                }
                catch (Exception ex)
                {
                    App.LogCrash("SaveCustomVideos", ex);
                }
            });
        }

        private static List<VideoItem> GetCuratedCatalog()
        {
            // Sin vídeos demo estáticos: la biblioteca inicia limpia para archivos y carpetas del usuario
            return new List<VideoItem>();
        }
    }
}
