using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace PlayerTvPC.Services
{
    public class MusicPlayStats
    {
        public int Plays { get; set; }
        public DateTime LastPlayed { get; set; }
    }

    /// <summary>Veces que se ha escuchado cada canción y cuándo fue la última.</summary>
    public class MusicStatsStore
    {
        private readonly string _path;
        private readonly object _lock = new();
        private readonly object _saveLock = new();
        private readonly Dictionary<string, MusicPlayStats> _stats = new(StringComparer.OrdinalIgnoreCase);
        private readonly bool _canSave = true;

        public MusicStatsStore(string path)
        {
            _path = path;
            try
            {
                if (File.Exists(path))
                {
                    var saved = JsonSerializer.Deserialize<Dictionary<string, MusicPlayStats>>(File.ReadAllText(path)) ?? new();
                    foreach (var pair in saved) _stats[pair.Key] = pair.Value;
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicStatsStore.Load", ex);
                _canSave = Common.SafeFile.KeepUnreadableCopy(path);
            }
        }

        public Dictionary<string, MusicPlayStats> Snapshot()
        {
            lock (_lock) return new Dictionary<string, MusicPlayStats>(_stats, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Suma una escucha y la guarda sin frenar la reproducción.</summary>
        public Task AddPlay(string path, DateTime when)
        {
            lock (_lock)
            {
                int plays = _stats.TryGetValue(path, out var previous) ? previous.Plays : 0;
                _stats[path] = new MusicPlayStats { Plays = plays + 1, LastPlayed = when };
            }
            return Task.Run(Save);
        }

        private void Save()
        {
            if (!_canSave) return;
            try
            {
                // La foto se toma dentro del cerrojo de guardado: así nunca queda en disco una más vieja
                lock (_saveLock) Common.SafeFile.WriteAllText(_path, JsonSerializer.Serialize(Snapshot()));
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicStatsStore.Save", ex);
            }
        }
    }

    /// <summary>
    /// Fecha en que cada canción llegó al disco. Leerla de miles de archivos es lento,
    /// así que se guarda y solo se consultan los archivos nuevos.
    /// </summary>
    public class MusicAddedDates
    {
        private readonly string _path;

        public MusicAddedDates(string path) => _path = path;

        public Dictionary<string, DateTime> Resolve(IReadOnlyCollection<string> files)
        {
            var known = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(_path))
                {
                    foreach (var pair in JsonSerializer.Deserialize<Dictionary<string, DateTime>>(File.ReadAllText(_path)) ?? new()) known[pair.Key] = pair.Value;
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicAddedDates.Load", ex); // se puede volver a calcular entero
            }

            var result = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                if (known.TryGetValue(file, out var date)) result[file] = date;
                else missing.Add(file);
            }
            if (missing.Count == 0) return result;

            // Al recorrer la carpeta, Windows ya entrega la fecha: mucho más rápido que preguntar archivo por archivo
            foreach (var folder in missing.GroupBy(f => Path.GetDirectoryName(f) ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (!Directory.Exists(folder.Key)) continue;
                    foreach (var info in new DirectoryInfo(folder.Key).EnumerateFiles())
                    {
                        if (missing.Contains(info.FullName)) result[info.FullName] = info.CreationTime;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }

            try
            {
                Common.SafeFile.WriteAllText(_path, JsonSerializer.Serialize(result));
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicAddedDates.Save", ex);
            }
            return result;
        }
    }
}
