using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PlayerTvPC.Models
{
    public class VideoItem : INotifyPropertyChanged
    {
        private bool _isFavorite;
        private int _likes;
        private bool _isLiked;

        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string VideoUrl { get; set; } = "";
        public string ThumbnailUrl { get; set; } = "";
        public string ChannelTitle { get; set; } = "";
        public string ChannelAvatarUrl { get; set; } = "";
        private string _durationStr = "";
        public string DurationStr
        {
            get => _durationStr;
            set
            {
                if (_durationStr != value)
                {
                    _durationStr = value;
                    OnPropertyChanged();
                }
            }
        }
        public double DurationSeconds { get; set; } = 0;
        public string ViewsStr { get; set; } = "";
        public string Category { get; set; } = "General";
        public string PublishedAtStr { get; set; } = "";
        public string ResolutionBadge { get; set; } = "HD";
        public bool IsLive { get; set; } = false;
        public bool IsLocalFile { get; set; } = false;

        /// <summary>Parte ya vista (0 a 1); 0 si no está a medias.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public double WatchedFraction { get; private set; }

        /// <summary>"Quedan 35 min", para la fila Continuar viendo.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string RemainingStr { get; private set; } = "";

        public void SetProgress(long positionMs, long lengthMs)
        {
            WatchedFraction = lengthMs > 0 ? Math.Clamp((double)positionMs / lengthMs, 0, 1) : 0;
            var left = TimeSpan.FromMilliseconds(Math.Max(0, lengthMs - positionMs));
            RemainingStr = WatchedFraction <= 0 ? ""
                : left.TotalHours >= 1 ? $"Quedan {(int)left.TotalHours} h {left.Minutes} min"
                : $"Quedan {Math.Max(1, (int)Math.Round(left.TotalMinutes))} min";
            OnPropertyChanged(nameof(WatchedFraction));
            OnPropertyChanged(nameof(RemainingStr));
        }

        private System.Windows.Media.ImageSource? _thumbnailSource;
        private bool _isThumbnailQueued = false;

        [System.Text.Json.Serialization.JsonIgnore]
        public System.Windows.Media.ImageSource? ThumbnailSource
        {
            get
            {
                if (_thumbnailSource == null)
                {
                    _thumbnailSource = Services.VideoThumbnailService.GetImmediateThumbnail(this);

                    if (!_isThumbnailQueued)
                    {
                        _isThumbnailQueued = true;
                        Services.VideoThumbnailService.QueueThumbnailLoad(this, (newThumb) =>
                        {
                            _thumbnailSource = newThumb;
                            OnPropertyChanged(nameof(ThumbnailSource));
                        });
                    }
                }
                return _thumbnailSource;
            }
            set
            {
                _thumbnailSource = value;
                OnPropertyChanged();
            }
        }

        /// <summary>Vuelve a cargar la miniatura (p. ej. cuando se obtiene la de la página web).</summary>
        public void ResetThumbnail()
        {
            _thumbnailSource = null;
            _isThumbnailQueued = false;
            OnPropertyChanged(nameof(ThumbnailSource));
        }

        public int Likes
        {
            get => _likes;
            set
            {
                if (_likes != value)
                {
                    _likes = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(LikesStr));
                }
            }
        }

        public bool IsLiked
        {
            get => _isLiked;
            set
            {
                if (_isLiked != value)
                {
                    _isLiked = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(LikeButtonText));
                }
            }
        }

        public string LikeButtonText => IsLiked ? $"👍 {LikesStr} (Te gusta)" : $"👍 {LikesStr}";

        public string LikesStr
        {
            get
            {
                if (_likes >= 1000000) return $"{(_likes / 1000000.0):0.#} M";
                if (_likes >= 1000) return $"{(_likes / 1000.0):0.#} K";
                return _likes.ToString("N0");
            }
        }

        public bool IsFavorite
        {
            get => _isFavorite;
            set
            {
                if (_isFavorite != value)
                {
                    _isFavorite = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(StarIcon));
                    OnPropertyChanged(nameof(StarColor));
                }
            }
        }

        public string StarIcon => IsFavorite ? "★" : "☆";
        public string StarColor => IsFavorite ? "#FFBE0B" : "#FFFFFF";

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
