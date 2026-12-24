using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Imaging;
using PlayerTvPC.Services;

namespace PlayerTvPC.Models
{
    public class MusicAlbum
    {
        public string Title { get; set; } = "Álbum Desconocido";
        public string Artist { get; set; } = "Artista Desconocido";
        public int Year { get; set; } = 0;
        public string YearStr => Year > 0 ? Year.ToString() : string.Empty;

        private BitmapSource? _coverArt;
        public BitmapSource? CoverArt
        {
            get => _coverArt;
            set
            {
                _coverArt = value;
                _thumbnail = null;
            }
        }

        private string? _coverArtPath;
        public string? CoverArtPath
        {
            get => _coverArtPath;
            set
            {
                _coverArtPath = value;
                _thumbnail = null;
            }
        }

        private BitmapSource? _thumbnail;
        public BitmapSource? Thumbnail
        {
            get
            {
                if (_thumbnail != null) return _thumbnail;
                _thumbnail = CoverArt ?? MusicThumbnailCache.GetThumbnail(CoverArtPath, 160);
                return _thumbnail;
            }
        }

        public bool HasCoverArt => CoverArt != null || !string.IsNullOrWhiteSpace(CoverArtPath);

        public List<MusicTrack> Tracks { get; set; } = new();

        public int TrackCount => Tracks.Count;
        public string TrackCountStr => $"{TrackCount} {(TrackCount == 1 ? "canción" : "canciones")}";

        public string Subtitle => string.IsNullOrWhiteSpace(YearStr) 
            ? $"{Artist} • {TrackCountStr}" 
            : $"{Artist} • {YearStr} • {TrackCountStr}";

        private TimeSpan? _totalDuration;
        public TimeSpan TotalDuration
        {
            get
            {
                if (!_totalDuration.HasValue)
                {
                    _totalDuration = TimeSpan.FromSeconds(Tracks.Sum(t => t.Duration.TotalSeconds));
                }
                return _totalDuration.Value;
            }
            set => _totalDuration = value;
        }
        public string TotalDurationStr
        {
            get
            {
                var td = TotalDuration;
                if (td.TotalHours >= 1)
                    return $"{(int)td.TotalHours} h {td.Minutes} min";
                return $"{td.Minutes} min {td.Seconds} s";
            }
        }

        public override string ToString() => $"{Title} - {Artist}";
    }
}
