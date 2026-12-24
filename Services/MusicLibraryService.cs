using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class MusicLibraryService
    {
        private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3", ".flac", ".m4a", ".wav", ".aac", ".wma", ".ogg"
        };

        private readonly string _cacheDir;
        private readonly string _coversDir;
        private readonly string _settingsFile;
        private readonly string _cacheFile;

        public string ActiveMusicFolder { get; private set; } = string.Empty;
        public List<MusicTrack> AllTracks { get; private set; } = new();
        public List<MusicAlbum> Albums { get; private set; } = new();
        public List<MusicArtist> Artists { get; private set; } = new();
        public List<MusicFolder> Folders { get; private set; } = new();

        public MusicLibraryService()
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PlayerTvPC", "Music");
            _cacheDir = appData;
            _coversDir = Path.Combine(appData, "Covers");
            _settingsFile = Path.Combine(appData, "music_settings.json");
            _cacheFile = Path.Combine(appData, "music_library_cache.json");

            try
            {
                Directory.CreateDirectory(_cacheDir);
                Directory.CreateDirectory(_coversDir);
                LoadSettings();
            }
            catch { }
        }

        public void SetActiveMusicFolder(string path)
        {
            ActiveMusicFolder = path;
            SaveSettings();
        }

        private void LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsFile))
                {
                    string json = File.ReadAllText(_settingsFile);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("ActiveMusicFolder", out var prop))
                    {
                        ActiveMusicFolder = prop.GetString() ?? string.Empty;
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicLibraryService.LoadSettings", ex);
            }

            // Si aún no hay carpeta configurada, usar la carpeta de Música del usuario por defecto
            if (string.IsNullOrWhiteSpace(ActiveMusicFolder) || !Directory.Exists(ActiveMusicFolder))
            {
                string myMusic = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
                if (Directory.Exists(myMusic))
                {
                    ActiveMusicFolder = myMusic;
                }
            }
        }

        private void SaveSettings()
        {
            try
            {
                var dict = new Dictionary<string, string>
                {
                    ["ActiveMusicFolder"] = ActiveMusicFolder
                };
                string json = JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true });
                Common.SafeFile.WriteAllText(_settingsFile, json);
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicLibraryService.SaveSettings", ex);
            }
        }

        public async Task<List<MusicTrack>> LoadLibraryAsync()
        {
            try
            {
                var cached = await Task.Run(() => LoadCache());
                if (cached.Count > 0)
                {
                    AllTracks = cached;
                    BuildGroupings();
                    return cached;
                }
                return await ScanMusicLibraryAsync();
            }
            catch (Exception ex)
            {
                App.LogCrash("LoadLibraryAsync", ex);
                return new List<MusicTrack>();
            }
        }

        public async Task<List<MusicTrack>> ScanMusicLibraryAsync(string? folderPath = null, IProgress<string>? progress = null)
        {
            string targetFolder = folderPath ?? ActiveMusicFolder;
            if (string.IsNullOrWhiteSpace(targetFolder))
            {
                return new List<MusicTrack>();
            }

            // Normalizar unidades de disco como "D:" a "D:\"
            if (targetFolder.Length == 2 && targetFolder[1] == ':')
            {
                targetFolder += "\\";
            }

            if (!Directory.Exists(targetFolder))
            {
                return new List<MusicTrack>();
            }

            SetActiveMusicFolder(targetFolder);

            return await Task.Run(() =>
            {
                var tracks = new List<MusicTrack>();
                try
                {
                    progress?.Report("Cargando índice anterior...");

                    // 1. Cargar caché previo
                    var cachedTracks = LoadCache();
                    var cacheDict = new Dictionary<string, MusicTrack>(StringComparer.OrdinalIgnoreCase);
                    foreach (var c in cachedTracks)
                    {
                        if (!string.IsNullOrEmpty(c.FilePath))
                        {
                            cacheDict[c.FilePath] = c;
                        }
                    }

                    // 2. Enumerar archivos de música de forma rápida y ultra-ligera
                    progress?.Report($"Explorando {targetFolder}...");
                    var allFiles = EnumerateMusicFilesSafe(targetFolder, progress);

                    int total = allFiles.Count;
                    var tracksBag = new ConcurrentBag<MusicTrack>();
                    var folderCoverCache = new ConcurrentDictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                    int processed = 0;
                    long lastReportTicks = Environment.TickCount64;

                    // 3. Procesamiento multi-hilo en paralelo ultra-rápido (8x - 16x más veloz)
                    int maxDegree = Math.Clamp(Environment.ProcessorCount, 2, 16);
                    Parallel.ForEach(allFiles, new ParallelOptions { MaxDegreeOfParallelism = maxDegree }, file =>
                    {
                        int cur = Interlocked.Increment(ref processed);

                        if (cacheDict.TryGetValue(file, out var cached))
                        {
                            if (cached.Duration <= TimeSpan.Zero)
                            {
                                cached.Duration = Mp3MetadataReader.DetectAudioDurationFromFile(file);
                            }
                            if (cached.TrackNumber == 0)
                            {
                                Mp3MetadataReader.ExtractTrackNumberFromFileName(cached);
                            }
                            tracksBag.Add(cached);
                        }
                        else
                        {
                            try
                            {
                                var newTrack = Mp3MetadataReader.ReadTrackMetadata(file, _coversDir, folderCoverCache);
                                tracksBag.Add(newTrack);
                            }
                            catch { }
                        }

                        if (progress != null && (cur % 50 == 0 || cur == total))
                        {
                            long now = Environment.TickCount64;
                            if (now - lastReportTicks >= 120 || cur == total)
                            {
                                lastReportTicks = now;
                                progress.Report($"Indexando {cur} de {total} ({(cur * 100 / total)}%)...");
                            }
                        }
                    });

                    progress?.Report("Organizando biblioteca...");

                    // Ordenar pistas de forma coherente
                    tracks = tracksBag
                        .OrderBy(t => t.Artist)
                        .ThenBy(t => t.Album)
                        .ThenBy(t => t.TrackNumber)
                        .ThenBy(t => t.Title)
                        .ToList();

                    // 4. Guardar caché actualizado
                    SaveCache(tracks);

                    AllTracks = tracks;
                    BuildGroupings();

                    progress?.Report($"{tracks.Count} canciones listas");
                }
                catch (Exception ex)
                {
                    App.LogCrash("ScanMusicLibraryAsync", ex);
                }

                return tracks;
            });
        }

        private List<string> EnumerateMusicFilesSafe(string rootDir, IProgress<string>? progress = null)
        {
            var result = new List<string>();
            var skippedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "$RECYCLE.BIN", "System Volume Information", "Windows", "Windows.old", "Program Files",
                "Program Files (x86)", "AppData", "Application Data", "Local", "Roaming", "LocalLow",
                "node_modules", ".git", ".vs", "Recovery", "MSOCache", "Config.Msi", "ProgramData",
                "OneDrive", "Steam", "Epic Games", "Origin", "Ubisoft", "Riot Games", ".dotnet",
                ".nuget", "Packages", "venv", ".cache", "Temp", "tmp"
            };

            var queue = new Queue<string>();
            queue.Enqueue(rootDir);

            int maxFiles = 150000;
            int dirsScanned = 0;
            long lastReportTicks = Environment.TickCount64;

            while (queue.Count > 0 && result.Count < maxFiles)
            {
                string currentDir = queue.Dequeue();
                dirsScanned++;

                try
                {
                    // 1. Obtener archivos usando Directory.EnumerateFiles directo (sin instanciar FileInfo pesado)
                    try
                    {
                        foreach (string file in Directory.EnumerateFiles(currentDir))
                        {
                            string ext = Path.GetExtension(file);
                            if (SupportedExtensions.Contains(ext))
                            {
                                result.Add(file);
                                if (result.Count >= maxFiles) break;
                            }
                        }
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (PathTooLongException) { }
                    catch (Exception) { }

                    if (result.Count >= maxFiles) break;

                    if (progress != null)
                    {
                        long now = Environment.TickCount64;
                        if (now - lastReportTicks >= 200)
                        {
                            lastReportTicks = now;
                            string dirName = Path.GetFileName(currentDir);
                            if (string.IsNullOrEmpty(dirName)) dirName = currentDir;
                            progress.Report($"Buscando en {dirName}... ({result.Count} encontradas)");
                        }
                    }

                    // 2. Encolar subcarpetas accesibles evitando junctions y carpetas pesadas
                    try
                    {
                        foreach (string subDir in Directory.EnumerateDirectories(currentDir))
                        {
                            try
                            {
                                string name = Path.GetFileName(subDir);
                                if (skippedDirs.Contains(name))
                                    continue;

                                var di = new DirectoryInfo(subDir);
                                if (!di.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                                    !di.Attributes.HasFlag(FileAttributes.System))
                                {
                                    queue.Enqueue(subDir);
                                }
                            }
                            catch { }
                        }
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (Exception) { }
                }
                catch (UnauthorizedAccessException) { }
                catch (PathTooLongException) { }
                catch (Exception) { }
            }

            return result;
        }

        public void BuildGroupings()
        {
            // 1. Deducir y normalizar artista y álbum desde carpetas para cualquier pista con etiquetas incompletas o débiles
            foreach (var t in AllTracks)
            {
                Mp3MetadataReader.DeduceFromFolderHierarchy(t);
            }

            // Un solo artista por persona o grupo: las colaboraciones van con su intérprete principal
            var primaryOfRaw = MusicArtistNames.ResolvePrimaryArtists(AllTracks.Select(t => t.Artist));
            var primaryOfTrack = new Dictionary<MusicTrack, string>(AllTracks.Count);
            foreach (var t in AllTracks)
            {
                primaryOfTrack[t] = primaryOfRaw[t.Artist ?? string.Empty];
                t.Artist = MusicArtistNames.CleanForDisplay(t.Artist);
                t.Album = MusicArtistNames.CleanForDisplay(t.Album);
            }

            // 2. Agrupar por Álbum
            Albums = AllTracks
                .GroupBy(t => new { Album = MusicArtistNames.Key(t.Album), Artist = MusicArtistNames.Key(primaryOfTrack[t]) })
                .Select(g => new MusicAlbum
                {
                    Title = g.GroupBy(t => t.Album).OrderByDescending(s => s.Count()).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key,
                    Artist = primaryOfTrack[g.First()],
                    Year = g.Max(t => t.Year),
                    CoverArtPath = g.FirstOrDefault(t => !string.IsNullOrEmpty(t.CoverArtPath))?.CoverArtPath,
                    Tracks = g.OrderBy(t => t.TrackNumber).ThenBy(t => t.Title).ToList()
                })
                .OrderBy(a => a.Title)
                .ToList();

            // 3. Pre-indexar álbumes por artista en un Lookup O(1) para máxima velocidad
            var albumsByArtist = Albums.ToLookup(a => MusicArtistNames.Key(a.Artist));

            // 4. Agrupar por Artista vinculando sus álbumes correspondientes
            Artists = AllTracks
                .GroupBy(t => MusicArtistNames.Key(primaryOfTrack[t]))
                .Select(g =>
                {
                    string artistName = primaryOfTrack[g.First()];

                    // Álbumes del más reciente al más antiguo; los que no tienen año, al final por título
                    var artistAlbums = albumsByArtist[g.Key]
                        .OrderByDescending(a => a.Year)
                        .ThenBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase)
                        .ToList();
                    var artistTracks = artistAlbums.SelectMany(a => a.Tracks).ToList();

                    // Revisar si ya tenemos foto descargada de artista desde el proveedor en línea
                    string? artistPhoto = ArtistMetadataOnlineService.Instance.GetCachedArtistCover(artistName);

                    string? cover = artistPhoto
                                 ?? artistAlbums.FirstOrDefault(a => !string.IsNullOrEmpty(a.CoverArtPath))?.CoverArtPath
                                 ?? g.FirstOrDefault(t => !string.IsNullOrEmpty(t.CoverArtPath))?.CoverArtPath;

                    return new MusicArtist
                    {
                        Name = artistName,
                        CoverArtPath = cover,
                        Tracks = artistTracks,
                        Albums = artistAlbums
                    };
                })
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            // Agrupar por Carpetas
            Folders = AllTracks
                .GroupBy(t => t.DirectoryPath, StringComparer.OrdinalIgnoreCase)
                .Select(g => new MusicFolder
                {
                    FolderPath = g.Key,
                    FolderName = Path.GetFileName(g.Key),
                    Tracks = g.OrderBy(t => t.FileName).ToList()
                })
                .OrderBy(f => f.FolderName)
                .ToList();

            // Pre-cargar en memoria RAM las primeras portadas en hilo secundario (0 ms al abrir la vista)
            Task.Run(() =>
            {
                try
                {
                    foreach (var a in Albums.Take(50))
                    {
                        if (!string.IsNullOrEmpty(a.CoverArtPath))
                        {
                            MusicThumbnailCache.PreloadThumbnailAsync(a.CoverArtPath, 160);
                        }
                    }
                }
                catch { }
            });
        }

        private List<MusicTrack> LoadCache()
        {
            try
            {
                if (File.Exists(_cacheFile))
                {
                    string json = File.ReadAllText(_cacheFile);
                    var list = JsonSerializer.Deserialize<List<CachedTrackDto>>(json);
                    if (list != null)
                    {
                        return list.Select(dto => new MusicTrack
                        {
                            Id = dto.Id ?? Guid.NewGuid().ToString("N"),
                            FilePath = dto.FilePath,
                            FileName = dto.FileName,
                            DirectoryPath = dto.DirectoryPath,
                            FolderName = dto.FolderName,
                            Title = dto.Title?.Trim('\0', '\uFEFF', ' ') ?? "Desconocido",
                            Artist = dto.Artist?.Trim('\0', '\uFEFF', ' ') ?? "Artista Desconocido",
                            Album = dto.Album?.Trim('\0', '\uFEFF', ' ') ?? "Álbum Desconocido",
                            Genre = dto.Genre?.Trim('\0', '\uFEFF', ' ') ?? "General",
                            Year = dto.Year,
                            TrackNumber = dto.TrackNumber,
                            Duration = TimeSpan.FromSeconds(dto.DurationSeconds),
                            CoverArtPath = dto.CoverArtPath
                        }).ToList();
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicLibraryService.LoadCache", ex);
            }
            return new List<MusicTrack>();
        }

        private void SaveCache(List<MusicTrack> tracks)
        {
            try
            {
                var dtoList = tracks.Select(t => new CachedTrackDto
                {
                    Id = t.Id,
                    FilePath = t.FilePath,
                    FileName = t.FileName,
                    DirectoryPath = t.DirectoryPath,
                    FolderName = t.FolderName,
                    Title = t.Title,
                    Artist = t.Artist,
                    Album = t.Album,
                    Genre = t.Genre,
                    Year = t.Year,
                    TrackNumber = t.TrackNumber,
                    DurationSeconds = t.Duration.TotalSeconds,
                    CoverArtPath = t.CoverArtPath
                }).ToList();

                string json = JsonSerializer.Serialize(dtoList, new JsonSerializerOptions { WriteIndented = false });
                Common.SafeFile.WriteAllText(_cacheFile, json);
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicLibraryService.SaveCache", ex);
            }
        }

        private class CachedTrackDto
        {
            public string? Id { get; set; }
            public string FilePath { get; set; } = string.Empty;
            public string FileName { get; set; } = string.Empty;
            public string DirectoryPath { get; set; } = string.Empty;
            public string FolderName { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public string Artist { get; set; } = string.Empty;
            public string Album { get; set; } = string.Empty;
            public string Genre { get; set; } = string.Empty;
            public int Year { get; set; }
            public int TrackNumber { get; set; }
            public double DurationSeconds { get; set; }
            public string? CoverArtPath { get; set; }
        }
    }
}
