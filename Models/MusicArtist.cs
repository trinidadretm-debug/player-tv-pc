using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media.Imaging;
using PlayerTvPC.Services;

namespace PlayerTvPC.Models
{
    public class MusicArtist : INotifyPropertyChanged
    {
        private string _name = "Artista Desconocido";
        private BitmapSource? _coverArt;
        private string? _coverArtPath;

        public string Name
        {
            get => _name;
            set
            {
                if (_name != value)
                {
                    _name = value;
                    OnPropertyChanged();
                }
            }
        }

        private BitmapSource? _thumbnail;

        public BitmapSource? CoverArt
        {
            get => _coverArt;
            set
            {
                _coverArt = value;
                _thumbnail = null;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Thumbnail));
                OnPropertyChanged(nameof(HasCoverArt));
            }
        }

        public string? CoverArtPath
        {
            get => _coverArtPath;
            set
            {
                if (_coverArtPath != value)
                {
                    _coverArtPath = value;
                    _thumbnail = null;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(Thumbnail));
                    OnPropertyChanged(nameof(HasCoverArt));
                }
            }
        }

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

        public List<MusicAlbum> Albums { get; set; } = new();
        public List<MusicTrack> Tracks { get; set; } = new();

        public int AlbumCount => Albums.Count;
        public int TrackCount => Tracks.Count;

        public string InfoStr => $"{AlbumCount} {(AlbumCount == 1 ? "álbum" : "álbumes")} • {TrackCount} {(TrackCount == 1 ? "canción" : "canciones")}";

        public event PropertyChangedEventHandler? PropertyChanged;

        public void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            if (Application.Current?.Dispatcher != null && !Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.InvokeAsync(() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName)));
            }
            else
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        public override string ToString() => Name;
    }
}
