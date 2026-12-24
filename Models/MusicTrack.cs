using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PlayerTvPC.Services;

namespace PlayerTvPC.Models
{
    public class MusicTrack : INotifyPropertyChanged
    {
        private static readonly SolidColorBrush _greenBrush = new SolidColorBrush(Color.FromRgb(29, 185, 84));
        private static readonly SolidColorBrush _whiteBrush = Brushes.White;
        private static readonly SolidColorBrush _mutedBrush = new SolidColorBrush(Color.FromRgb(160, 174, 192));

        static MusicTrack()
        {
            _greenBrush.Freeze();
            _whiteBrush.Freeze();
            _mutedBrush.Freeze();
        }

        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string FilePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string DirectoryPath { get; set; } = string.Empty;
        public string FolderName { get; set; } = string.Empty;

        public string Title { get; set; } = "Desconocido";
        public string Artist { get; set; } = "Artista Desconocido";
        public string Album { get; set; } = "Álbum Desconocido";
        public string Genre { get; set; } = "General";
        public int Year { get; set; } = 0;
        
        private int _trackNumber = 0;
        public int TrackNumber
        {
            get
            {
                if (_trackNumber <= 0 && (!string.IsNullOrEmpty(FileName) || !string.IsNullOrEmpty(FilePath)))
                {
                    Services.Mp3MetadataReader.ExtractTrackNumberFromFileName(this);
                }
                return _trackNumber;
            }
            set => _trackNumber = value;
        }

        private int _displayIndex = 0;
        public int DisplayIndex
        {
            get => _displayIndex;
            set
            {
                if (_displayIndex != value)
                {
                    _displayIndex = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TrackNumberStr));
                }
            }
        }

        private TimeSpan _duration = TimeSpan.Zero;
        public TimeSpan Duration
        {
            get => _duration;
            set
            {
                if (_duration != value)
                {
                    _duration = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DurationStr));
                }
            }
        }

        public string DurationStr
        {
            get
            {
                if (_duration <= TimeSpan.Zero)
                {
                    if (!string.IsNullOrEmpty(FilePath))
                    {
                        ResolveDurationAsync();
                    }
                    return "--:--";
                }
                return _duration.TotalHours >= 1 
                    ? _duration.ToString(@"h\:mm\:ss") 
                    : _duration.ToString(@"m\:ss");
            }
        }

        private bool _isResolvingDuration = false;
        private void ResolveDurationAsync()
        {
            if (_isResolvingDuration || string.IsNullOrEmpty(FilePath)) return;
            _isResolvingDuration = true;
            Task.Run(() =>
            {
                try
                {
                    if (File.Exists(FilePath))
                    {
                        var dur = Services.Mp3MetadataReader.DetectAudioDurationFromFile(FilePath);
                        if (dur > TimeSpan.Zero)
                        {
                            Duration = dur;
                        }
                    }
                }
                catch { }
                finally
                {
                    _isResolvingDuration = false;
                }
            });
        }

        public string YearStr => Year > 0 ? Year.ToString() : string.Empty;
        public string TrackNumberStr
        {
            get
            {
                int num = TrackNumber;
                if (num > 0) return num.ToString();
                if (_displayIndex > 0) return _displayIndex.ToString();
                return "-";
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

        private BitmapSource? _thumbnail;
        public BitmapSource? Thumbnail
        {
            get
            {
                if (_thumbnail != null) return _thumbnail;
                _thumbnail = CoverArt ?? MusicThumbnailCache.GetThumbnail(CoverArtPath, 48);
                return _thumbnail;
            }
        }
        public bool HasCoverArt => CoverArt != null || !string.IsNullOrWhiteSpace(CoverArtPath);

        public Brush TitleBrush => IsActive ? _greenBrush : _whiteBrush;
        public Brush NumberBrush => IsActive ? _greenBrush : _mutedBrush;
        public Brush DurationBrush => IsActive ? _greenBrush : _mutedBrush;
        public Visibility EqualizerVisibility => IsPlaying ? Visibility.Visible : Visibility.Collapsed;
        public Visibility TrackNumberVisibility => IsPlaying ? Visibility.Collapsed : Visibility.Visible;

        private bool _isActive = false;
        public bool IsActive
        {
            get => _isActive;
            set
            {
                if (_isActive != value)
                {
                    _isActive = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TitleBrush));
                    OnPropertyChanged(nameof(NumberBrush));
                    OnPropertyChanged(nameof(DurationBrush));
                }
            }
        }

        private bool _isPlaying = false;
        public bool IsPlaying
        {
            get => _isPlaying;
            set
            {
                if (_isPlaying != value)
                {
                    _isPlaying = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(EqualizerVisibility));
                    OnPropertyChanged(nameof(TrackNumberVisibility));
                }
            }
        }

        private bool _isFavorite = false;
        public bool IsFavorite
        {
            get => _isFavorite;
            set
            {
                if (_isFavorite != value)
                {
                    _isFavorite = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FavIcon));
                    OnPropertyChanged(nameof(FavBrush));
                }
            }
        }

        private bool _isInPlaylist = false;
        public bool IsInPlaylist
        {
            get => _isInPlaylist;
            set
            {
                if (_isInPlaylist != value)
                {
                    _isInPlaylist = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FavIcon));
                    OnPropertyChanged(nameof(FavBrush));
                }
            }
        }

        // El corazón se rellena si la canción está en Favoritas o en cualquier otra lista
        public bool HasHeart => IsFavorite || IsInPlaylist;
        public string FavIcon => HasHeart ? "♥" : "♡";
        public Brush FavBrush => HasHeart ? _greenBrush : _mutedBrush;

        private bool _isSelected = false;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public override string ToString() => $"{Artist} - {Title}";
    }
}
