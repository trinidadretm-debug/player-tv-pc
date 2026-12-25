using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PlayerTvPC.Services
{
    public class VideoProgress
    {
        public string VideoUrl { get; set; } = "";
        public long PositionMs { get; set; }
        public long LengthMs { get; set; }
        public DateTime WatchedAt { get; set; }
    }

    /// <summary>Minuto en el que se dejó cada vídeo, para continuar viéndolo.</summary>
    public class VideoProgressStore
    {
        private const long MinLengthMs = 2 * 60 * 1000;   // los clips cortos siempre empiezan de cero
        private const long MinPositionMs = 30 * 1000;
        private const double FinishedFraction = 0.95;     // el resto suelen ser los créditos
        private const int MaxEntries = 300;

        private readonly string _path;
        private readonly object _lock = new();
        private readonly List<VideoProgress> _entries = new();
        private readonly bool _canSave = true;

        public VideoProgressStore(string path)
        {
            _path = path;
            try
            {
                if (File.Exists(path))
                {
                    _entries = JsonSerializer.Deserialize<List<VideoProgress>>(File.ReadAllText(path)) ?? new();
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("VideoProgressStore.Load", ex);
                _canSave = Common.SafeFile.KeepUnreadableCopy(path);
            }
        }

        public VideoProgress? Get(string videoUrl)
        {
            lock (_lock) return _entries.FirstOrDefault(e => VideoLibraryService.IsSameUrl(e.VideoUrl, videoUrl));
        }

        /// <summary>Lo que se dejó a medias, de lo más reciente a lo más antiguo.</summary>
        public List<VideoProgress> Recent()
        {
            lock (_lock) return _entries.OrderByDescending(e => e.WatchedAt).ToList();
        }

        /// <summary>Anota la posición. Si apenas se empezó o ya se terminó, el vídeo deja de estar a medias.</summary>
        /// <returns>el progreso guardado, o null si no queda nada que continuar</returns>
        public VideoProgress? Set(string videoUrl, long positionMs, long lengthMs)
        {
            if (string.IsNullOrWhiteSpace(videoUrl)) return null;
            bool resumable = lengthMs >= MinLengthMs && positionMs >= MinPositionMs && positionMs < lengthMs * FinishedFraction;
            lock (_lock)
            {
                int removed = _entries.RemoveAll(e => VideoLibraryService.IsSameUrl(e.VideoUrl, videoUrl));
                VideoProgress? entry = null;
                if (resumable)
                {
                    entry = new VideoProgress { VideoUrl = videoUrl, PositionMs = positionMs, LengthMs = lengthMs, WatchedAt = DateTime.Now };
                    _entries.Insert(0, entry);
                    if (_entries.Count > MaxEntries) _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
                }
                if (entry != null || removed > 0) Save();
                return entry;
            }
        }

        public void Clear(string videoUrl) => Set(videoUrl, 0, 0);

        private void Save()
        {
            if (!_canSave) return;
            try
            {
                Common.SafeFile.WriteAllText(_path, JsonSerializer.Serialize(_entries));
            }
            catch (Exception ex)
            {
                App.LogCrash("VideoProgressStore.Save", ex);
            }
        }
    }
}
