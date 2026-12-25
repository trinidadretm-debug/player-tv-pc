using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using PlayerTvPC.Models;
using PlayerTvPC.Services;
using PlayerTvPC.Services.Common;

namespace PlayerTvPC
{
    /// <summary>Mezclas automáticas de música y cuenta de escuchas.</summary>
    public partial class MainWindow
    {
        private const long CountPlayAfterMs = 30_000;

        private MusicStatsStore? _musicStats;
        private Dictionary<string, DateTime> _musicAddedDates = new();
        private List<MusicTrack>? _musicAddedDatesSource;
        private long _musicPlayStartTicks;
        private bool _musicPlayCounted;

        private MusicStatsStore MusicStats => _musicStats ??= new MusicStatsStore(Path.Combine(AppPaths.DataDir, "music_stats.json"));

        /// <summary>Una escucha cuenta a los 30 segundos, o a la mitad si la canción es más corta.</summary>
        private void TrackMusicPlay(long positionMs, long lengthMs)
        {
            if (_musicPlayCounted || _currentMusicTrack == null) return;
            long needed = Math.Min(CountPlayAfterMs, lengthMs / 2);
            // El reloj descarta los avisos de tiempo atrasados de la canción anterior y los saltos en la barra
            if (positionMs < needed || Environment.TickCount64 - _musicPlayStartTicks < needed) return;
            _musicPlayCounted = true;
            _ = MusicStats.AddPlay(_currentMusicTrack.FilePath, DateTime.Now);
        }

        private void RefreshMusicMixes()
        {
            if (PnlHomeSearchHeader.Visibility == Visibility.Visible) return;
            var mixes = MusicMixes.Build(_allMusicTracks, MusicStats.Snapshot(), _musicAddedDates, RecentTrackPaths, DateTime.Now);
            ItemsHomeMixes.ItemsSource = mixes;
            PnlHomeMixes.Visibility = mixes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private async Task LoadMusicAddedDatesAsync()
        {
            var tracks = _allMusicTracks;
            if (ReferenceEquals(_musicAddedDatesSource, tracks) || tracks.Count == 0) return;
            _musicAddedDatesSource = tracks;
            try
            {
                var files = tracks.Select(t => t.FilePath).ToList();
                string cache = Path.Combine(AppPaths.DataDir, "music_added.json");
                var dates = await Task.Run(() => new MusicAddedDates(cache).Resolve(files));
                if (!ReferenceEquals(_allMusicTracks, tracks)) return;
                _musicAddedDates = dates;
                RefreshMusicMixes();
            }
            catch (Exception ex)
            {
                App.LogCrash("LoadMusicAddedDates", ex);
            }
        }

        private void HomeMix_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is MusicMix mix) ShowMixDetail(mix);
        }

        private void ShowMixDetail(MusicMix mix)
        {
            _albumParentArtist = null;
            TxtMusicBackFromDetail.Text = "Volver a la Biblioteca";
            _currentDetailContext = mix;
            TxtDetailBadge.Text = "MEZCLA";
            TxtDetailTitle.Text = mix.Name;
            TxtDetailSubtitle.Text = $"{mix.CountStr}  •  {mix.Description}";
            ImgDetailBigCover.Source = MusicThumbnailCache.GetThumbnail(mix.Tracks.FirstOrDefault(t => !string.IsNullOrEmpty(t.CoverArtPath))?.CoverArtPath, 300);
            for (int i = 0; i < mix.Tracks.Count; i++) mix.Tracks[i].DisplayIndex = i + 1;
            LstDetailTracks.ItemsSource = mix.Tracks;
            PnlArtistAlbumsSection.Visibility = Visibility.Collapsed;
            SwitchMusicView("detail");
        }
    }
}
